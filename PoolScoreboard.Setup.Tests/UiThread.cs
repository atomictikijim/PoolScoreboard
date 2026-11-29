using System.Windows;
using System.Windows.Threading;

namespace PoolScoreboard.Setup.Tests;

/// <summary>
/// The one WPF UI thread this project's tests use: WPF allows a single <see cref="Application"/> per process, and a
/// window needs one to exist before <see cref="Window.Show" /> will return. Calls are bounded, so a UI thread that
/// stalls in <c>Show()</c> fails the test that asked rather than holding the run open.
/// </summary>
internal static class UiThread
{
    private static readonly Lazy<Dispatcher> Thread = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static T Invoke<T>(Func<T> action, TimeSpan timeout)
    {
        var operation = Thread.Value.InvokeAsync(action);

        if (Task.WhenAny(operation.Task, Task.Delay(timeout)).GetAwaiter().GetResult() != operation.Task)
            throw new InvalidOperationException($"the WPF test thread did not run its work within {timeout.TotalSeconds:0}s");

        return operation.Task.GetAwaiter().GetResult();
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
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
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
            Name = "setup-test-ui"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();

        if (startupFailure is not null)
            throw new InvalidOperationException("Could not start the WPF thread these tests need.", startupFailure);

        return dispatcher!;
    }
}
