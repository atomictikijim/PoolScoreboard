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

    private static void MarkStarted() => Interlocked.Exchange(ref _lastStarted, Stopwatch.GetTimestamp());

    private static TimeSpan SinceLastStart() => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastStarted));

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
            return action();
        });

        try
        {
            WaitForTurn(started);
        }
        finally
        {
            started.Dispose();
        }

        if (!operation.Task.Wait(timeout))
            throw new InvalidOperationException(
                $"the work on the WPF test thread did not finish within {timeout.TotalSeconds:0}s");

        // Rethrows the work's own exception rather than an AggregateException around it.
        return operation.Task;
    }

    /// <summary>
    /// Waits for the work's turn — and no longer than the queue can go without starting anything, because a queue that
    /// has stopped moving is not going to reach this work at all.
    /// </summary>
    internal static void WaitForTurn(ManualResetEventSlim started) => WaitForTurn(started, SinceLastStart, StallLimit);

    /// <summary>
    /// The same question with the progress and the limit handed in, so it can be asked of a stalled queue without
    /// wedging the shared thread the rest of the suite is using.
    /// </summary>
    internal static void WaitForTurn(ManualResetEventSlim started, Func<TimeSpan> sinceProgress, TimeSpan limit)
    {
        var slice = TimeSpan.FromMilliseconds(100);

        while (!started.Wait(slice))
        {
            var stalled = sinceProgress();

            if (stalled > limit)
                throw new InvalidOperationException(
                    $"the WPF test thread has started no work for {stalled.TotalSeconds:0.0}s (limit {limit.TotalSeconds:0}s), so an earlier fact is holding it");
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
