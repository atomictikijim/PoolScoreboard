using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one WPF UI thread these tests use. Its courtesy to callers is in two parts: how long work may queue, and how
/// long it may then run. WPF allows a single <see cref="Application"/> per process, and a window needs
/// one for the brushes and styles the app's markup references, so the Help window and the leftover test's window are
/// both shown here — on the thread that has shown windows on CI without trouble.
/// <para>
/// It used to be one thread per test. The leftover test's own fresh STA thread, with no <see cref="Application"/>,
/// stalled inside <see cref="Window.Show"/> twice on a CI agent, long enough to blow a fifteen-second deadline and
/// leave nothing behind but "no window". Calls here stay bounded for the same reason: a UI thread wedged in
/// <c>Show()</c> fails the test that asked it, instead of holding the run open behind it.
/// </para>
/// <para>
/// And only the test that asked it. There used to be a queue-wide "overdue" verdict, set when one fact's deadline
/// expired, which failed every fact queued behind it on the spot — including ones that would have run as soon as the
/// work returned, since a <c>Show()</c> has not necessarily died for having outlived one fact's budget. Now each fact
/// carries its own bound and its own clock: the requester fails at its budget, and a fact behind it waits for a turn —
/// which it gets when the work returns, or gives up on only once its own wait has run out.
/// </para>
/// <para>
/// Every message names the work it is about, because a queue with one thread in it fails somewhere other than the
/// fault: the fact told "no turn within 120s" is not the fact holding the thread, and the name is the only thing that
/// says which one is. The name is the calling method's — <c>[CallerMemberName]</c> — so the fact is named without
/// being asked to describe itself.
/// </para>
/// <para>
/// A wedge is told once and then costs the grace, not the turn limit. One fact sitting out its whole turn limit proves
/// the thread is not coming back; the facts behind it are not the ones to prove it again, so they wait
/// <see cref="WedgeGrace"/> for the thread to recover and then fail at once, naming the work the first fact failed on.
/// The wedge is forgotten the moment the thread goes idle, so a <c>Show()</c> that was merely very slow costs the
/// grace and nothing else.
/// </para>
/// </summary>
internal static class WpfTestThread
{
    /// <summary>
    /// The app's own theme, so a window's StaticResource lookups resolve as they do at runtime. Relative on purpose: a
    /// full <c>pack://</c> URI is only parsed once WPF has registered that scheme, and this field is created before any
    /// WPF type has been touched.
    /// </summary>
    private static readonly Uri ThemeUri = new(
        "/PoolScoreboard.Controller;component/Themes/Default.xaml",
        UriKind.Relative);

    private static readonly Lazy<Dispatcher> Thread = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// How long the queue may go without starting anything before it is called stalled: a thread wedged in
    /// <c>Show()</c> starts nothing at all, so a fact behind it learns that within this rather than never.
    /// </summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long a fact will wait for its own turn before deciding the work ahead of it is wedged. This is its own clock,
    /// not a verdict about anyone else: work in flight is waited on however long its requester's budget was, because a
    /// deadline that expired says the requester gave up, not that the thread will never come back.
    /// </summary>
    private static readonly TimeSpan TurnLimit = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How long a fact waits for a thread another fact has already reported wedged — long enough for a slow
    /// <c>Show()</c> to come back, short enough that a run does not pay the turn limit once per fact behind it.
    /// </summary>
    private static readonly TimeSpan WedgeGrace = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long the thread is given to answer a probe queued behind whatever a fact left, which is the check that a
    /// window fact closed the door behind it.
    /// </summary>
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);

    /// <summary>When the dispatcher last started a piece of work, which is what tells a waiting fact that the queue
    /// is moving under it.</summary>
    private static long _lastStarted = Stopwatch.GetTimestamp();

    /// <summary>
    /// The place each call took in the queue, taken as it enqueues. A check compares its own call's place with the work
    /// it finds running: work that was queued later belongs to a fact that has still to make its own check.
    /// </summary>
    private static long _queued;

    /// <summary>How many pieces of work are inside the dispatcher right now.</summary>
    private static int _running;

    /// <summary>
    /// The idle check count the calling fact is keeping, if any. Ambient rather than one number for the process:
    /// eleven classes queue on this one thread while xunit runs them in parallel, so a shared count tells a fact that a
    /// check was made, not that <em>its own</em> call made one — another class's bounded call moves the number between
    /// the fact's calls, and the fact fails on arithmetic about work it never asked for.
    /// </summary>
    private static readonly AsyncLocal<IdleCheckCount?> Counting = new();

    /// <summary>
    /// Counts the idle checks made while it is alive, so a fact can show that the queue makes them at all: the check's
    /// two failures are asked directly elsewhere, and what is left to pin is the call site, which a count pins without
    /// needing work to be in flight at the right instant. One per fact, disposed by the fact that opened it, because
    /// the count has to be this fact's own for the fact to be able to read it.
    /// </summary>
    internal sealed class IdleCheckCount : IDisposable
    {
        private readonly IdleCheckCount? _outer = Counting.Value;
        private int _count;

        internal IdleCheckCount() => Counting.Value = this;

        /// <summary>The checks this fact's own calls have made.</summary>
        internal int Count => Volatile.Read(ref _count);

        internal void Increment() => Interlocked.Increment(ref _count);

        /// <summary>Only the innermost count is replaced, so a scope disposed out of order cannot take an inner one
        /// with it.</summary>
        public void Dispose()
        {
            if (ReferenceEquals(Counting.Value, this))
                Counting.Value = _outer;
        }
    }

    /// <summary>Starts a count of the idle checks the calling fact makes, which the fact disposes.</summary>
    internal static IdleCheckCount CountIdleChecks() => new();

    /// <summary>
    /// The work inside the dispatcher, name, place and start together in one object: a reader on another thread gets
    /// them all or none, so no message can name one fact's work and quote another's clock or place. Swapped by
    /// <see cref="MarkStarted"/> and cleared by <see cref="MarkFinished"/>, both on the dispatcher.
    /// </summary>
    private static Work? _current;

    /// <summary>The last work seen, kept after it finishes: work that a probe finds still queued has no name of its
    /// own by the time the probe returns, and the one before it is the answer.</summary>
    private static Work? _lastWork;

    /// <summary>
    /// The work an earlier fact reported as wedged, or null. Set by the fact whose turn ran out and cleared the moment
    /// the thread goes idle again, so it only ever describes a wedge still in progress.
    /// </summary>
    private static string? _wedge;

    /// <summary>One piece of work as a reader outside the dispatcher sees it: name, place and start, published whole.</summary>
    private sealed class Work(string? name, long order)
    {
        internal string? Name { get; } = name;

        /// <summary>The place this work took in the queue, which says whether it can be an earlier call's leftover.
        /// </summary>
        internal long Order { get; } = order;

        internal long StartedAt { get; } = Stopwatch.GetTimestamp();
    }

    /// <summary>What a waiting fact can see of the queue, with the work's name when there is work to name.</summary>
    internal readonly record struct QueueState(
        TimeSpan SinceLastStart,
        bool Running,
        string? RunningWork,
        TimeSpan RunningFor,
        long RunningOrder = 0);

    internal static QueueState State()
    {
        var sinceStart = Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastStarted));

        // The count says whether anything is in flight; the record says what. Between the decrement and the clear a
        // reader can see the count at zero with a name still standing, which only ever costs a message its precision.
        if (Volatile.Read(ref _running) == 0)
            return new QueueState(sinceStart, false, null, TimeSpan.Zero);

        var work = Volatile.Read(ref _current);

        return work is null
            ? new QueueState(sinceStart, true, null, TimeSpan.Zero)
            : new QueueState(sinceStart, true, work.Name, Stopwatch.GetElapsedTime(work.StartedAt), work.Order);
    }

    /// <summary>The work an earlier fact gave up on, while it is still holding the thread.</summary>
    internal static string? Wedge => Volatile.Read(ref _wedge);

    private static void MarkStarted(string? work, long order)
    {
        Interlocked.Exchange(ref _current, new Work(work, order));
        Interlocked.Increment(ref _running);
        Interlocked.Exchange(ref _lastStarted, Stopwatch.GetTimestamp());
    }

    private static void MarkFinished()
    {
        if (Volatile.Read(ref _current) is { } finished)
            Interlocked.Exchange(ref _lastWork, finished);

        if (Interlocked.Decrement(ref _running) == 0)
        {
            Interlocked.Exchange(ref _current, null);
            Volatile.Write(ref _wedge, null);
        }
    }

    /// <summary>Runs <paramref name="action"/> on the UI thread and waits for it to finish.</summary>
    internal static T Invoke<T>(Func<T> action, [CallerMemberName] string? work = null) =>
        Queued(action, null, work).GetAwaiter().GetResult();

    /// <summary>The same, for work that hands nothing back.</summary>
    internal static void Invoke(Action action, [CallerMemberName] string? work = null) =>
        Queued(
            () =>
            {
                action();
                return true;
            },
            null,
            work).GetAwaiter().GetResult();

    /// <summary>
    /// The budget a window is given to show, lay out and be read back. One number for every screen, well over what the
    /// slowest of them takes, because the point of a budget here is to bound a wedge rather than to measure.
    /// </summary>
    internal static readonly TimeSpan WindowBudget = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs <paramref name="work"/> on the UI thread with <see cref="WindowBudget"/> — the calls a fact makes to show its
    /// own window, place it and read it back, which is the same job <see cref="WindowSurface.InWindow" /> does for the
    /// screens that go through it. A budgeted call is what earns the idle check, so a fact that builds its own window
    /// this way is checked for leftovers just like the ones that do not.
    /// </summary>
    internal static T WithWindowBudget<T>(Func<T> work, [CallerMemberName] string? name = null) =>
        InvokeWithin(work, WindowBudget, name);

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread, but never waits longer than <paramref name="timeout"/>: a UI
    /// thread wedged in <c>Show()</c> must fail the test that asked, not hold the run open behind it.
    /// </summary>
    internal static T InvokeWithin<T>(Func<T> action, TimeSpan timeout, [CallerMemberName] string? work = null) =>
        Queued(action, timeout, work).GetAwaiter().GetResult();

    /// <summary>The same, for work that hands nothing back.</summary>
    internal static void InvokeWithin(Action action, TimeSpan timeout, [CallerMemberName] string? work = null) =>
        Queued(
            () =>
            {
                action();
                return true;
            },
            timeout,
            work).GetAwaiter().GetResult();

    /// <summary>
    /// Waits in two parts, because the two waits are about different faults: first for a turn, which is the queue's
    /// business and bounded only by <see cref="TurnLimit" />, then for the work, which is where a UI thread wedged in
    /// <c>Show()</c> shows up and which is the only wait <paramref name="timeout" /> is spent on. The idle check that
    /// follows is what makes a fact answerable for what it leaves on the thread.
    /// </summary>
    /// <param name="timeout">The budget for the work once it starts; null for none, as the two original calls had.</param>
    /// <param name="work">The calling method, which every message about this work names.</param>
    private static Task<T> Queued<T>(Func<T> action, TimeSpan? timeout, string? work)
    {
        var started = new ManualResetEventSlim();
        var tally = TallyFor(work);

        // This call's place in the queue, taken before it waits for a turn: the idle check compares it with the work it
        // finds running, since work queued after this call is a later fact's rather than this one's leftover.
        var order = Interlocked.Increment(ref _queued);

        var operation = Thread.Value.InvokeAsync(() =>
        {
            MarkStarted(work, order);
            var held = Stopwatch.StartNew();

            // What the process held as this call began, so whatever the call adds is charged to the fact that asked for
            // it: inside its own turn, its work is the only thing making windows.
            var before = TryResources();

            try
            {
                // Inside the try: a caller that has given up disposes this event, and a work that starts after that
                // would otherwise throw here before the counter was ever decremented — leaving a phantom in flight
                // that every later fact would be told about.
                started.Set();
                return action();
            }
            finally
            {
                var after = TryResources();

                MarkFinished();
                RecordHeld(tally, held.Elapsed);
                RecordResources(tally, after, before);

                // The one fixed point mid-run, taken at the end of a turn so it is the same kind of reading as the one at
                // exit. Its place in the queue rather than a fact's name is what fixes it: every attempt asks the same
                // question about the same amount of work done, whatever order xunit ran the facts in.
                if (order == MidRunCall)
                    CaptureMidRun(after);

                // Every turn rewrites this, so what survives the suite is the reading the last turn left behind: the count
                // immediately before the host begins to shut down, which the count the exit hook reports can be compared
                // against. The turns run one at a time on the dispatcher, so the last write is the last turn's.
                RecordBeforeShutdown(after);
            }
        });

        var queued = Stopwatch.StartNew();

        try
        {
            WaitForTurn(started);
        }
        finally
        {
            queued.Stop();
            started.Dispose();
        }

        RecordWait(tally, queued.Elapsed);

        if (timeout is { } budget)
        {
            if (!operation.Task.Wait(budget))
                throw new InvalidOperationException(
                    $"the work of {work ?? "an unnamed fact"} on the WPF test thread did not finish within {budget.TotalSeconds:0.0#}s");
        }
        else
        {
            // No budget: these two calls wait as long as the work takes, as they always have. A fault is left on the
            // task for the caller's GetResult to rethrow unwrapped.
            try
            {
                operation.Task.Wait();
            }
            catch (AggregateException)
            {
            }
        }

        // The fact's own work is done, so the thread should be idle behind it: work still in there, or a queue that will
        // not answer, belongs to a fact that left it there — and this is where that gets named, rather than in the next
        // fact's turn wait. Only completed work is asked: a work that threw is its own fact's failure, not a leftover.
        // Only a bounded call checks. A bounded call is the last thing its fact puts on the thread, so the thread has to be
        // idle behind it; an unbounded call can be one of two a fact is pipelining, and the ends cannot be told apart from
        // inside the queue — the pitfall this caused is below.
        //
        // `|| Volatile.Read(ref _waiting) == 0` was tried as the way to tell them apart, and it fails in the one direction
        // nobody looks: the waiting flag lags its own work. By the time the first call's check runs on its own thread, the
        // second call may already have been granted its turn and dropped the flag, so the check names the second call's
        // work as a leftover of the first. That was the flake: `WorkThatWaitsItsTurnIsNotBlamedForTheWait`, failing about
        // one run in four with 0.0s on the clock.
        if (timeout is not null && operation.Task.Status == TaskStatus.RanToCompletion)
            ExpectIdle(work, State, Probe, order);

        // Rethrows the work's own exception rather than an AggregateException around it.
        return operation.Task;
    }

    /// <summary>
    /// Fails when the thread is not idle after <paramref name="after"/> finished: work still inside it, named, or a
    /// queue that does not answer a background probe within <see cref="DrainLimit" />.
    /// <para>
    /// This is the check every window fact gets for free, from the last call it makes into this thread: a window left
    /// open on a timer, or work queued and never awaited, would otherwise show up as the next fact's problem — and the
    /// next fact would be the one reported.
    /// </para>
    /// </summary>
    internal static void ExpectIdle(string? after = null) => ExpectIdle(after, State, Probe, long.MaxValue);

    /// <summary>
    /// The same check with the queue's state and the probe handed in, so both of its failures can be asked without
    /// leaving work on the thread the rest of the suite is using.
    /// </summary>
    internal static void ExpectIdle(string? after, Func<QueueState> queue, Func<bool> drain) =>
        ExpectIdle(after, queue, drain, long.MaxValue);

    /// <summary>
    /// The check itself, told the place in the queue <paramref name="mine" /> took so it can leave a later fact's work
    /// alone. <see cref="long.MaxValue" /> blames whatever it finds, which is what a caller that queued nothing wants.
    /// </summary>
    internal static void ExpectIdle(string? after, Func<QueueState> queue, Func<bool> drain, long mine)
    {
        // Nested: a fact's work calling back in has that fact's own work in flight, which is not a leftover.
        if (Thread.Value.CheckAccess())
            return;

        Counting.Value?.Increment();

        // The check belongs to the call that has just finished, so its name is the row the run's tally adds to — when
        // there is a row, which there is not for a fact asking the check directly with a name it made up.
        var tally = after is not null && Tallies.TryGetValue(after, out var found) ? found : null;

        if (tally is not null)
            Interlocked.Increment(ref tally.Checks);

        var state = queue();

        if (state.Running)
        {
            // Work that took its place in the queue after this call is not this call's leftover: eleven classes queue
            // on this one thread, so the work inside it right now may be a fact that has still to make its own check.
            // Leaving it to that fact is the same reasoning that keeps a pipelined sibling out of the unbounded call's
            // way, met from the other end of the queue. What it does not reach is a second call a fact posts from
            // inside its own bounded one, which would be numbered later than the check: that is a pipeline, the
            // unbounded Invoke is the call for it, and WindowIdleCheckTests keeps window facts off the queue after
            // their last bounded call. Everything left ahead of the check is still blamed, which is the case the check
            // exists for.
            if (state.RunningOrder > mine)
            {
                if (tally is not null)
                    Interlocked.Increment(ref tally.Excused);

                return;
            }

            throw new InvalidOperationException(
                $"the work of {state.RunningWork ?? "an unnamed fact"} is still inside the WPF test thread {state.RunningFor.TotalSeconds:0.0}s after {after ?? "this fact"} finished, so a fact is leaving work behind under the ones that follow it");
        }

        if (drain())
            return;

        var stuck = queue();

        // The probe can be held up by work that arrived while it waited, which is that fact's business as surely as the
        // work above: the thread is answering it, so there is nothing here to report.
        if (stuck.Running && stuck.RunningOrder > mine)
        {
            if (tally is not null)
                Interlocked.Increment(ref tally.Excused);

            return;
        }

        throw new InvalidOperationException(
            $"the WPF test thread did not answer for {DrainLimit.TotalSeconds:0}s after {after ?? "this fact"} finished, so the work of {stuck.RunningWork ?? Volatile.Read(ref _lastWork)?.Name ?? "an unnamed fact"} is holding it");
    }

    /// <summary>
    /// What each caller has asked of this thread: how long it waited for a turn, how long its work then held the
    /// dispatcher, and how many of its calls were followed by the idle check and how many of those excused work that
    /// arrived later. These are the numbers the three limits are chosen from, so they are printed when the run ends
    /// rather than kept for a debugger: "are twenty and a hundred and twenty seconds still right, and is the leftover
    /// check still doing work?" is asked of a CI log, weeks after the machine it was measured on is gone.
    /// </summary>
    private static readonly ConcurrentDictionary<string, CallTally> Tallies = new(StringComparer.Ordinal);

    /// <summary>One caller's totals. Written on both its own thread and the dispatcher's, so every field is read and
    /// written through <see cref="Interlocked" />.</summary>
    private sealed class CallTally
    {
        internal long Calls;
        internal long Waited;
        internal long LongestWait;
        internal long Held;
        internal long LongestHeld;
        internal long Checks;
        internal long Excused;

        /// <summary>What this caller's own turns added to the process's handles and GDI objects, which is the only number
        /// that says which fact a run's growth belongs to.</summary>
        internal long Handles;
        internal long GdiObjects;
    }

    /// <summary>The row for <paramref name="work" />, counting the call it is being asked about.</summary>
    private static CallTally TallyFor(string? work)
    {
        var tally = Tallies.GetOrAdd(work ?? "an unnamed caller", static _ => new CallTally());
        Interlocked.Increment(ref tally.Calls);

        return tally;
    }

    private static void RecordWait(CallTally tally, TimeSpan waited)
    {
        Interlocked.Add(ref tally.Waited, waited.Ticks);
        KeepLongest(ref tally.LongestWait, waited.Ticks);
    }

    /// <summary>The resource growth across this call's own turn, added to the caller it belongs to.</summary>
    private static void RecordResources(CallTally tally, ProcessResources after, ProcessResources before)
    {
        Interlocked.Add(ref tally.Handles, after.Handles - before.Handles);
        Interlocked.Add(ref tally.GdiObjects, after.GdiObjects - before.GdiObjects);
    }

    /// <summary>Records the count as the last turn ended, replacing whatever the turn before it left.</summary>
    private static void RecordBeforeShutdown(ProcessResources resources)
    {
        Volatile.Write(ref _beforeShutdownHandles, resources.Handles);
        Volatile.Write(ref _beforeShutdownGdi, resources.GdiObjects);
        Volatile.Write(ref _beforeShutdownThreads, resources.Threads);
        Volatile.Write(ref _beforeShutdownTaken, 1);
    }

    /// <summary>Records the middle reading, from the one turn allowed to take it.</summary>
    private static void CaptureMidRun(ProcessResources resources)
    {
        Volatile.Write(ref _midRunHandles, resources.Handles);
        Volatile.Write(ref _midRunGdi, resources.GdiObjects);
        Volatile.Write(ref _midRunThreads, resources.Threads);
        Volatile.Write(ref _midRunTaken, 1);
    }

    /// <summary>The work and the bookkeeping after it: the dispatcher is this caller's until the call returns.</summary>
    private static void RecordHeld(CallTally tally, TimeSpan held)
    {
        Interlocked.Add(ref tally.Held, held.Ticks);
        KeepLongest(ref tally.LongestHeld, held.Ticks);
    }

    /// <summary>The largest value seen, without losing one another thread wrote between this thread's read and its
    /// write.</summary>
    private static void KeepLongest(ref long field, long value)
    {
        long seen;

        while (value > (seen = Interlocked.Read(ref field)) &&
               Interlocked.CompareExchange(ref field, value, seen) != seen)
        {
        }
    }

    /// <summary>
    /// The call whose turn ends the run's middle reading. The suite makes about 165 calls, so this is three-fifths of
    /// the way in — far enough that the first window and the first render target are behind it — and a filtered run that
    /// never reaches it says so rather than reporting a count it does not have.
    /// </summary>
    internal const int MidRunCall = 100;

    /// <summary>
    /// The thread count the run's handle reading is taken at. Measured over five dispatches, an attempt that began with
    /// nineteen threads began at 409 to 413 handles and one that began with twenty-seven began at 601 to 653 — about
    /// twenty-six kernel handles a thread, before a single fact had run — and the pool's own size at any reading was
    /// whatever the suite's blocking had made it: eighteen at one turn, forty-one at another. That is the whole of the
    /// fifty to a hundred and fifty handles one attempt lands away from its neighbours, and it is not a leak, so the
    /// pool is filled to one size before the first fact runs. The reading then carries the same thread term in every
    /// attempt, and what moves across the loop is what the facts left behind, which is what the climb check asks about.
    /// </summary>
    internal const int PoolThreads = 44;

    /// <summary>How many handles, GDI objects and threads this process is holding.</summary>
    internal readonly record struct ProcessResources(int Handles, int GdiObjects, int Threads);

    /// <summary>Handle, GDI-object and thread counts taken as the thread starts, before any fact has shown a window.</summary>
    private static int _baselineHandles;
    private static int _baselineGdi;
    private static int _baselineThreads;

    /// <summary>The middle reading, taken once by the turn of <see cref="MidRunCall" />, and whether it was taken at
    /// all: a filtered run never gets there and must not report a zero as a count.</summary>
    private static int _midRunTaken;
    private static int _midRunHandles;
    private static int _midRunGdi;
    private static int _midRunThreads;

    /// <summary>The reading the last finished turn left, and whether any turn finished at all.</summary>
    private static int _beforeShutdownTaken;
    private static int _beforeShutdownHandles;
    private static int _beforeShutdownGdi;
    private static int _beforeShutdownThreads;

    /// <summary>
    /// The process's resource counts now. A window or a bitmap a fact forgets to release is otherwise invisible — the
    /// next fact simply runs — so the run's growth is printed as a number instead, from a baseline taken before the
    /// first window.
    /// </summary>
    internal static ProcessResources Resources()
    {
        using var process = Process.GetCurrentProcess();

        return new ProcessResources(process.HandleCount, GdiObjects(), process.Threads.Count);
    }

    /// <summary>
    /// <see cref="Resources" />, or unreadable counts rather than an exception: this is asked on every call now, and on
    /// the way out of the process as well, where a throw would cost the whole table.
    /// </summary>
    private static ProcessResources TryResources()
    {
        try
        {
            return Resources();
        }
        catch
        {
            return new ProcessResources(-1, -1, -1);
        }
    }

    /// <summary>user32's count of this process's GDI objects, or -1 where the call is not available.</summary>
    private static int GdiObjects()
    {
        try
        {
            return (int)GetGuiResources(GetCurrentProcess(), 0);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return -1;
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    private static string Delta(long value) => value > 0 ? $"+{value}" : value.ToString();

    private static string Count(int value) => value < 0 ? "n/a" : value.ToString();

    /// <summary>What the run has recorded for one caller, for a fact that wants to hold the tally itself.</summary>
    internal static (long Calls, long Checks, long Excused, TimeSpan LongestWait, TimeSpan LongestHeld) Tallied(string work) =>
        Tallies.TryGetValue(work, out var tally)
            ? (Interlocked.Read(ref tally.Calls), Interlocked.Read(ref tally.Checks), Interlocked.Read(ref tally.Excused),
                TimeSpan.FromTicks(Interlocked.Read(ref tally.LongestWait)), TimeSpan.FromTicks(Interlocked.Read(ref tally.LongestHeld)))
            : (0, 0, 0, TimeSpan.Zero, TimeSpan.Zero);

    /// <summary>
    /// The run's tally, one row per caller, or an empty string when nothing was asked of the thread. Every row is
    /// named by the fact that made the call, because the name the queue already carries is the caller's.
    /// </summary>
    internal static string CallSummary()
    {
        var tallies = Tallies.ToArray();

        if (tallies.Length == 0)
            return string.Empty;

        long calls = 0, checks = 0, excused = 0, longestWait = 0, longestHeld = 0;

        foreach (var (_, tally) in tallies)
        {
            calls += Interlocked.Read(ref tally.Calls);
            checks += Interlocked.Read(ref tally.Checks);
            excused += Interlocked.Read(ref tally.Excused);
            longestWait = Math.Max(longestWait, Interlocked.Read(ref tally.LongestWait));
            longestHeld = Math.Max(longestHeld, Interlocked.Read(ref tally.LongestHeld));
        }

        var summary = new StringBuilder();

        summary.AppendLine(
            $"wpf test thread: {calls} calls from {tallies.Length} callers, {checks} idle checks ({excused} excused while later work held the thread)");
        summary.AppendLine(
            $"  slowest wait {Seconds(longestWait)} of {StallLimit.TotalSeconds:0}s (stall) and {TurnLimit.TotalSeconds:0}s (turn); slowest work {Seconds(longestHeld)} of {WindowBudget.TotalSeconds:0}s (window budget)");

        // A window or a bitmap a fact forgets to release has no other symptom: the run just gets heavier. The baseline
        // is taken as the thread starts, so what this line reports is the run's own growth, not what WPF held to begin
        // with. Unreadable counts are printed as n/a rather than failing the summary on the way out.
        // Threads sit on the same line because they are the candidate the per-caller columns cannot rule out: an attempt
        // that ends sixty-six handles high belongs to no caller, and a thread is one handle plus its own bookkeeping, so
        // a run that left twenty more of them behind would read as exactly that.
        var started = new ProcessResources(
            Volatile.Read(ref _baselineHandles),
            Volatile.Read(ref _baselineGdi),
            Volatile.Read(ref _baselineThreads));
        var current = TryResources();

        summary.AppendLine(
            $"  handles {Count(started.Handles)} -> {Count(current.Handles)} ({Delta(current.Handles - started.Handles)}), GDI objects {Count(started.GdiObjects)} -> {Count(current.GdiObjects)}, threads {Count(started.Threads)} -> {Count(current.Threads)}");

        // What the process held while the suite was still going, which is the reading the exit count cannot give: a run
        // that ends high because something was left behind shows it here too, and one that ends high because the host
        // released less on its way out does not.
        if (Volatile.Read(ref _midRunTaken) == 0)
        {
            summary.AppendLine(
                $"  mid-run at call {MidRunCall}: not reached, so this run says nothing about the count while it was still going");
        }
        else
        {
            var middle = Volatile.Read(ref _midRunHandles);

            summary.AppendLine(
                $"  mid-run at call {MidRunCall}: handles {Count(middle)} ({Delta(middle - started.Handles)}), GDI objects {Count(Volatile.Read(ref _midRunGdi))}, threads {Count(Volatile.Read(ref _midRunThreads))}");
        }

        // And the count as the last turn ended, which is the only reading the exit hook's own count can be told apart
        // from: whatever separates that one from this one happened while the host was shutting down, not while a fact ran.
        if (Volatile.Read(ref _beforeShutdownTaken) == 0)
        {
            summary.AppendLine("  before shutdown: not taken, because no turn finished in this run");
        }
        else
        {
            var last = Volatile.Read(ref _beforeShutdownHandles);

            summary.AppendLine(
                $"  before shutdown: handles {Count(last)} ({Delta(last - started.Handles)}), GDI objects {Count(Volatile.Read(ref _beforeShutdownGdi))}, threads {Count(Volatile.Read(ref _beforeShutdownThreads))}");
        }
        // As wide as the longest name in this run, so no fact is shortened to a prefix a reader has to guess at.
        var nameWidth = tallies.Max(entry => entry.Key.Length);

        summary.AppendLine(
            $"  {"caller".PadRight(nameWidth)}  calls    wait  wait max   inside  inside max  checks  excused {"handles",8} {"GDI",8}");

        // Biggest handle growth first: the row that answers "which fact did it" has to be the one at the top, not one of
        // fifty a reader has to compare by hand. The timing columns keep their order below it.
        foreach (var (name, tally) in tallies
                     .OrderByDescending(entry => Interlocked.Read(ref entry.Value.Handles))
                     .ThenByDescending(entry => Interlocked.Read(ref entry.Value.LongestWait))
                     .ThenByDescending(entry => Interlocked.Read(ref entry.Value.LongestHeld)))
        {
            summary.AppendLine(
                $"  {name.PadRight(nameWidth)} {Interlocked.Read(ref tally.Calls),5} {Seconds(Interlocked.Read(ref tally.Waited)),7} {Seconds(Interlocked.Read(ref tally.LongestWait)),9} {Seconds(Interlocked.Read(ref tally.Held)),8} {Seconds(Interlocked.Read(ref tally.LongestHeld)),11} {Interlocked.Read(ref tally.Checks),7} {Interlocked.Read(ref tally.Excused),8} {Delta(Interlocked.Read(ref tally.Handles)),8} {Delta(Interlocked.Read(ref tally.GdiObjects)),8}");
        }

        return summary.ToString();
    }

    private static string Seconds(long ticks) => $"{TimeSpan.FromTicks(ticks).TotalSeconds:0.00}s";

    /// <summary>
    /// Writes the run's tally when the test host ends. A module initializer rather than a fixture, because the numbers
    /// are the process's: xunit has no assembly-level hook here, and the run's own output is the one place a CI log can
    /// carry them. Printing nothing when no call was made keeps a filtered run of another suite quiet.
    /// <para>
    /// The subscription is one line in a method nothing in this process ever calls, so deleting it would leave every
    /// fact green and CI silent. <see cref="ExitHookTests" /> reads this body to hold the line there, and asks the writer
    /// below what it writes.
    /// </para>
    /// </summary>
    [ModuleInitializer]
    internal static void ReportCallsAtExit()
    {
        HoldThePoolStill();
        AppDomain.CurrentDomain.ProcessExit += WriteCallSummaryAtExit;
    }

    /// <summary>
    /// Fills the thread pool to <see cref="PoolThreads" /> and leaves it there, so the count this run reports has the
    /// same thread term as the attempt before it. The floor is what keeps the threads: a pool that warms up on demand
    /// retires what it grew once the suite stops blocking, which is exactly the drift the reading was picking up.
    /// <para>
    /// Bounded at both ends, because a diagnostic that can hang the suite it measures is worse than the number it was
    /// bought for: the work items wait on one event that is set whether or not all of them started.
    /// </para>
    /// </summary>
    private static void HoldThePoolStill()
    {
        ThreadPool.GetMinThreads(out var worker, out var completion);

        if (worker < PoolThreads)
            ThreadPool.SetMinThreads(PoolThreads, Math.Max(completion, PoolThreads));

        using var release = new ManualResetEventSlim();
        using var started = new CountdownEvent(PoolThreads);

        for (var i = 0; i < PoolThreads; i++)
            ThreadPool.QueueUserWorkItem(_ =>
            {
                started.Signal();
                release.Wait(TimeSpan.FromSeconds(30));
            });

        started.Wait(TimeSpan.FromSeconds(15));
        release.Set();
    }

    /// <summary>
    /// The variable a CI job sets to name a file for the table, so the run page can show the numbers instead of the log
    /// at line 900. Named like the LOOK shots' `LOOK_SHOT_DIR`: a plain name the workflow sets per step.
    /// </summary>
    internal const string SummaryFileVariable = "QUEUE_SUMMARY";

    /// <summary>The handler the runtime calls once, on the way out; nothing here invokes it before then.</summary>
    private static void WriteCallSummaryAtExit(object? sender, EventArgs e)
    {
        try
        {
            // The file first: the console is the one that can be closed already, and a table nobody can see is worth less
            // than one the run page still gets.
            if (Environment.GetEnvironmentVariable(SummaryFileVariable) is { Length: > 0 } path)
                WriteCallSummaryFile(path);

            WriteCallSummary(Console.Out);
        }
        catch
        {
            // The host is already on its way out; a diagnostic is not worth an unhandled exception on the way.
        }
    }

    /// <summary>The table written to the file a CI job named, in its own folder if that does not exist yet.</summary>
    internal static void WriteCallSummaryFile(string path)
    {
        var summary = CallSummary();

        if (summary.Length == 0)
            return;

        if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
            Directory.CreateDirectory(directory);

        File.WriteAllText(path, summary);
    }

    /// <summary>What the exit handler carries: the table, or nothing at all when no call was made, so a filtered run of
    /// another suite writes no header.</summary>
    internal static void WriteCallSummary(TextWriter output)
    {
        var summary = CallSummary();

        if (summary.Length > 0)
            output.WriteLine(summary);
    }

    /// <summary>
    /// Queued behind everything else at Background priority, so anything a fact left waits in front of it. Nothing here
    /// is counted as work, or the check would find itself; a thread wedged above it never answers at all.
    /// </summary>
    private static bool Probe() =>
        Thread.Value.InvokeAsync(() => true, DispatcherPriority.Background).Task.Wait(DrainLimit);

    /// <summary>
    /// Waits for the work's turn on two clocks of its own, both about this fact rather than about anyone else: the
    /// queue has started nothing for <see cref="StallLimit" /> while nothing is in flight (nothing is coming), or the
    /// wait itself has run past <see cref="TurnLimit" /> (work is in flight and may yet return, but not before this
    /// fact is better off failing). A fact that is merely slow — the flag picker is allowed half a minute — is in
    /// flight, so it is waited on; so is the work left behind by a fact whose own deadline expired.
    /// </summary>
    internal static void WaitForTurn(ManualResetEventSlim started) =>
        WaitForTurn(started, State, StallLimit, TurnLimit, Wedge, culprit => Volatile.Write(ref _wedge, culprit));

    /// <summary>
    /// The same question with the queue's state, both limits and the wedge handed in, so every case can be asked
    /// without wedging the shared thread the rest of the suite is using.
    /// </summary>
    /// <param name="wedge">
    /// The work an earlier fact already reported as wedged, or null. A fact behind one of those waits
    /// <see cref="WedgeGrace" /> for the thread to come back and then fails at once, rather than spending the whole turn
    /// limit proving what has already been proved.
    /// </param>
    /// <param name="onWedged">Called with the work holding the thread when this fact's own turn limit ran out.</param>
    internal static void WaitForTurn(
        ManualResetEventSlim started,
        Func<QueueState> queue,
        TimeSpan stallLimit,
        TimeSpan turnLimit,
        string? wedge = null,
        Action<string>? onWedged = null)
    {
        var slice = TimeSpan.FromMilliseconds(100);
        var waiting = Stopwatch.StartNew();

        while (!started.Wait(slice))
        {
            var state = queue();
            var holder = state.RunningWork ?? "an unnamed fact";

            // Nothing in flight and nothing started: nothing is going to arrive, whoever is to blame.
            if (!state.Running && state.SinceLastStart > stallLimit)
                throw new InvalidOperationException(
                    $"the WPF test thread has started no work for {state.SinceLastStart.TotalSeconds:0.0}s (limit {stallLimit.TotalSeconds:0}s), so an earlier fact is holding it; the last work seen was \"{Volatile.Read(ref _lastWork)?.Name ?? "none"}\"");

            // A wedge another fact has already reported: the thread gets its grace and then this fact stops paying for
            // it. The name is the earlier fact's evidence, not a guess of this one's.
            if (wedge is not null && waiting.Elapsed > WedgeGrace)
                throw new InvalidOperationException(
                    $"the WPF test thread is still wedged in \"{wedge}\", which an earlier fact reported after waiting {turnLimit.TotalSeconds:0}s, so this fact's work cannot run (waited {waiting.Elapsed.TotalSeconds:0.0}s of a {WedgeGrace.TotalSeconds:0}s grace)");

            if (waiting.Elapsed > turnLimit)
            {
                onWedged?.Invoke(holder);

                throw new InvalidOperationException(
                    $"the WPF test thread gave this fact no turn within {turnLimit.TotalSeconds:0}s, so the work of \"{holder}\" is holding it ({state.RunningFor.TotalSeconds:0.0}s inside)");
            }
        }
    }

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        Exception? startupFailure = null;
        using var ready = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            try
            {
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ThemeUri });
                dispatcher = Dispatcher.CurrentDispatcher;

                // Before the first fact asks for anything: what the run adds is counted from here.
                var resources = Resources();
                Volatile.Write(ref _baselineHandles, resources.Handles);
                Volatile.Write(ref _baselineGdi, resources.GdiObjects);
                Volatile.Write(ref _baselineThreads, resources.Threads);
            }
            catch (Exception exception)
            {
                startupFailure = exception;
            }
            finally
            {
                ready.Set();
            }

            if (startupFailure is null)
                Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "wpf-test-thread",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();

        if (startupFailure is not null)
            throw new InvalidOperationException("Could not start the WPF thread these tests need.", startupFailure);

        return dispatcher!;
    }
}
