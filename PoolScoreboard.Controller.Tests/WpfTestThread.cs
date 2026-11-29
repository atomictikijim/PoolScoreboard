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
    /// How long work may wait for its turn, as distinct from how long it may then take. Every window fact in this
    /// assembly queues on one dispatcher while xunit runs the classes in parallel, so a fact near the back of the queue
    /// waits for every window ahead of it — and the 20 s deadline used to cover that wait as well as the work, which is
    /// how one fact whose own work takes milliseconds failed a full-suite run with "the WPF test thread did not run its
    /// work within 20s". The wait is bounded at two minutes rather than left open, because a thread wedged by an earlier
    /// fact never gets to this work at all and every fact queued behind it has to fail in a bounded time instead of
    /// holding the run open.
    /// </summary>
    private static readonly TimeSpan QueueAllowance = TimeSpan.FromMinutes(2);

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
            started.Set();
            return action();
        });

        if (!started.Wait(QueueAllowance))
            throw new InvalidOperationException(
                $"the WPF test thread never got to this work within {QueueAllowance.TotalMinutes:0} minutes, so an earlier fact is holding it");

        started.Dispose();

        if (!operation.Task.Wait(timeout))
            throw new InvalidOperationException(
                $"the work on the WPF test thread did not finish within {timeout.TotalSeconds:0}s");

        // Rethrows the work's own exception rather than an AggregateException around it.
        return operation.Task;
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
