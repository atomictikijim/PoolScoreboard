using System.Diagnostics;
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
    /// How long the queue may go without starting anything before it is called stalled. This is about progress, not a
    /// per-fact allowance: a fact near the back of a busy queue may wait a while, so long as the facts ahead of it keep
    /// starting and finishing. A thread wedged in <c>Show()</c> starts nothing at all, so every fact behind it fails
    /// within this — where a flat allowance turned one wedge into a fact failing every two minutes.
    /// </summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(20);

    /// <summary>When the dispatcher last started a piece of work, which is what tells a waiting fact that the queue
    /// is moving under it.</summary>
    private static long _lastStarted = Stopwatch.GetTimestamp();

    /// <summary>How many pieces of work are inside the dispatcher right now.</summary>
    private static int _running;

    /// <summary>
    /// Set when a fact's own deadline expires while its work is still running — which is the only evidence of a wedge a
    /// waiter can get, since a fact that is merely slow looks the same from outside until its budget runs out. While
    /// this is set, every fact queued behind throws at once instead of waiting out its own turn.
    /// </summary>
    private static volatile bool _overdue;

    /// <summary>What a waiting fact can see of the queue.</summary>
    internal readonly record struct QueueState(TimeSpan SinceLastStart, bool Running, bool Overdue);

    internal static QueueState State() => new(
        Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastStarted)),
        Volatile.Read(ref _running) > 0,
        _overdue);

    private static void MarkStarted()
    {
        Interlocked.Increment(ref _running);
        Interlocked.Exchange(ref _lastStarted, Stopwatch.GetTimestamp());
    }

    private static void MarkFinished()
    {
        if (Interlocked.Decrement(ref _running) == 0)
            _overdue = false;
    }

    /// <summary>Runs <paramref name="action"/> on the UI thread and waits for it to finish.</summary>
    internal static T Invoke<T>(Func<T> action) => Thread.Value.Invoke(action);

    /// <summary>The same, for work that hands nothing back.</summary>
    internal static void Invoke(Action action) => Thread.Value.Invoke(action);

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread, but never waits longer than <paramref name="timeout"/>: a UI
    /// thread wedged in <c>Show()</c> must fail the test that asked, not hold the run open behind it.
    /// </summary>
    internal static T InvokeWithin<T>(Func<T> action, TimeSpan timeout) =>
        Queued(action, timeout).GetAwaiter().GetResult();

    /// <summary>The same, for work that hands nothing back.</summary>
    internal static void InvokeWithin(Action action, TimeSpan timeout) =>
        Queued(
            () =>
            {
                action();
                return true;
            },
            timeout).GetAwaiter().GetResult();

    /// <summary>
    /// Waits in two parts, because the two waits are about different faults: first for a turn, which is the queue's
    /// business and bounded only by <see cref="QueueAllowance" />, then for the work, which is where a UI thread wedged
    /// in <c>Show()</c> shows up and which is the only wait <paramref name="timeout" /> is spent on.
    /// </summary>
    private static Task<T> Queued<T>(Func<T> action, TimeSpan timeout)
    {
        var started = new ManualResetEventSlim();
        var operation = Thread.Value.InvokeAsync(() =>
        {
            MarkStarted();
            started.Set();

            try
            {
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

        if (!AwaitWork(operation.Task, timeout, () => _overdue = true))
            throw new InvalidOperationException(
                $"the work on the WPF test thread did not finish within {timeout.TotalSeconds:0}s");

        // Rethrows the work's own exception rather than an AggregateException around it.
        return operation.Task;
    }

    /// <summary>
    /// Waits for work that has already started, and reports a deadline that expired before it finished — the branch a
    /// wedged <c>Show()</c> takes, which marks the queue overdue so everything behind it gives up at once.
    /// </summary>
    /// <remarks>
    /// A function of its own so that branch can be asked without running anything on the shared thread: a fact that
    /// wedged the dispatcher on purpose would mark the queue overdue for every fact running beside it, which is a
    /// failure it caused rather than found.
    /// </remarks>
    /// <returns>Whether the work finished in time.</returns>
    internal static bool AwaitWork(Task work, TimeSpan timeout, Action onOverdue)
    {
        if (work.Wait(timeout))
            return true;

        onOverdue();
        return false;
    }

    /// <summary>
    /// Waits for the work's turn, and gives up only when the queue is demonstrably not moving: nothing in flight and
    /// nothing started for <see cref="StallLimit" />, or work still running past the deadline of the fact that asked for
    /// it. A fact that is merely slow — the flag picker is allowed half a minute — is in flight and inside its budget,
    /// so it is waited on rather than being treated as a wedge.
    /// </summary>
    internal static void WaitForTurn(ManualResetEventSlim started) => WaitForTurn(started, State, StallLimit);

    /// <summary>
    /// The same question with the queue's state and the limit handed in, so every case can be asked without wedging
    /// the shared thread the rest of the suite is using.
    /// </summary>
    internal static void WaitForTurn(ManualResetEventSlim started, Func<QueueState> queue, TimeSpan limit)
    {
        var slice = TimeSpan.FromMilliseconds(100);

        while (!started.Wait(slice))
        {
            var state = queue();

            if (state.Overdue)
                throw new InvalidOperationException(
                    "the WPF test thread is still running work past its own deadline, so it is wedged rather than busy");

            // Busy and not overdue is slow, not stuck: the fact ahead has a budget of its own and has not spent it.
            if (!state.Running && state.SinceLastStart > limit)
                throw new InvalidOperationException(
                    $"the WPF test thread has started no work for {state.SinceLastStart.TotalSeconds:0.0}s (limit {limit.TotalSeconds:0}s), so an earlier fact is holding it");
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
