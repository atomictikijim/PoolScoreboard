using System.Diagnostics;
using System.Runtime.CompilerServices;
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
    /// How long the thread is given to answer a probe queued behind whatever a fact left, which is the check that a
    /// window fact closed the door behind it. Short next to any budget here, and only ever paid when something is wrong.
    /// </summary>
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);

    /// <summary>When the dispatcher last started a piece of work, which is what tells a waiting fact that the queue
    /// is moving under it.</summary>
    private static long _lastStarted = Stopwatch.GetTimestamp();

    /// <summary>How many pieces of work are inside the dispatcher right now.</summary>
    private static int _running;

    /// <summary>What that work is, for a failure that has to name it: the method that asked for it.</summary>
    private static string? _current;

    /// <summary>When that work started, so a message can say how long it has been in there.</summary>
    private static long _runningSince = Stopwatch.GetTimestamp();

    /// <summary>
    /// The last piece of work seen, kept after it finishes: work that a probe finds still queued has no name of its own
    /// by the time the probe returns, and the one before it is the answer.
    /// </summary>
    private static string? _lastWork;

    /// <summary>What a waiting fact can see of the queue, with the work's name when there is work to name.</summary>
    internal readonly record struct QueueState(
        TimeSpan SinceLastStart,
        bool Running,
        string? RunningWork,
        TimeSpan RunningFor);

    internal static QueueState State()
    {
        var running = Volatile.Read(ref _running) > 0;

        return new QueueState(
            Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastStarted)),
            running,
            running ? _current : null,
            running ? Stopwatch.GetElapsedTime(Interlocked.Read(ref _runningSince)) : TimeSpan.Zero);
    }

    private static void MarkStarted(string? work)
    {
        Interlocked.Increment(ref _running);
        Interlocked.Exchange(ref _lastStarted, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _runningSince, Stopwatch.GetTimestamp());

        // The last write wins, which is right for one thread doing one thing at a time.
        _current = work;
    }

    private static void MarkFinished()
    {
        Interlocked.Exchange(ref _lastWork, _current);

        if (Interlocked.Decrement(ref _running) == 0)
            _current = null;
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
    /// <c>Show()</c> shows up and which is the only wait <paramref name="timeout" /> is spent on.
    /// </summary>
    /// <param name="timeout">The budget for the work once it starts; null for none, as the two original calls had.</param>
    /// <param name="work">The calling method, which every message about this work names.</param>
    private static Task<T> Queued<T>(Func<T> action, TimeSpan? timeout, string? work)
    {
        var started = new ManualResetEventSlim();
        var operation = Thread.Value.InvokeAsync(() =>
        {
            MarkStarted(work);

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
                MarkFinished();
            }
        });

        try
        {
            WaitForTurn(started);
        }
        finally
        {
            started.Dispose();
        }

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
        if (operation.Task.Status == TaskStatus.RanToCompletion)
            ExpectIdle(work);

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
    internal static void ExpectIdle(string? after = null) => ExpectIdle(after, State, Probe);

    /// <summary>
    /// The same check with the queue's state and the probe handed in, so both of its failures can be asked without
    /// leaving work on the thread the rest of the suite is using.
    /// </summary>
    internal static void ExpectIdle(string? after, Func<QueueState> queue, Func<bool> drain)
    {
        // Nested: a fact's work calling back in has that fact's own work in flight, which is not a leftover.
        if (Thread.Value.CheckAccess())
            return;

        var state = queue();

        if (state.Running)
            throw new InvalidOperationException(
                $"the work of {state.RunningWork ?? "an unnamed fact"} is still inside the WPF test thread {state.RunningFor.TotalSeconds:0.0}s after {after ?? "this fact"} finished, so a fact is leaving work behind under the ones that follow it");

        if (drain())
            return;

        var stuck = queue();

        throw new InvalidOperationException(
            $"the WPF test thread did not answer for {DrainLimit.TotalSeconds:0}s after {after ?? "this fact"} finished, so the work of {stuck.RunningWork ?? _lastWork ?? "an unnamed fact"} is holding it");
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
        WaitForTurn(started, State, StallLimit, TurnLimit);

    /// <summary>
    /// The same question with the queue's state and both limits handed in, so every case can be asked without wedging
    /// the shared thread the rest of the suite is using. Both failures name the work holding the thread, since the fact
    /// that is told is never the fact that is holding it.
    /// </summary>
    internal static void WaitForTurn(
        ManualResetEventSlim started,
        Func<QueueState> queue,
        TimeSpan stallLimit,
        TimeSpan turnLimit)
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
                    $"the WPF test thread has started no work for {state.SinceLastStart.TotalSeconds:0.0}s (limit {stallLimit.TotalSeconds:0}s), so an earlier fact is holding it; the last work seen was \"{_lastWork ?? "none"}\"");

            if (waiting.Elapsed > turnLimit)
                throw new InvalidOperationException(
                    $"the WPF test thread gave this fact no turn within {turnLimit.TotalSeconds:0}s, so the work of \"{holder}\" is holding it ({state.RunningFor.TotalSeconds:0.0}s inside)");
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
