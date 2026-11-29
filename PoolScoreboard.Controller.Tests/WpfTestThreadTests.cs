using System.Diagnostics;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The shared UI thread's deadlines. The one that failed a full-suite run said "the WPF test thread did not run its
/// work within 20s" for a fact whose own work takes milliseconds, because it measured the wait behind every other
/// window fact as if it were the fact's own: eleven classes queue on this one dispatcher while xunit runs them in
/// parallel, and on a loaded machine the back of that queue is over twenty seconds away.
/// </summary>
public sealed class WpfTestThreadTests
{
    /// <summary>
    /// A fact that waits its turn is not blamed for the wait. Another piece of work holds the thread asleep, long
    /// enough that a deadline about the queue would trip, and the work asked for afterwards — with a deadline far
    /// shorter than its wait — still runs.
    /// </summary>
    [Fact]
    public async Task WorkThatWaitsItsTurnIsNotBlamedForTheWait()
    {
        var holding = new ManualResetEventSlim();
        var ahead = Task.Run(() => WpfTestThread.Invoke(() =>
        {
            holding.Set();
            Thread.Sleep(600);
        }));

        Assert.True(holding.Wait(TimeSpan.FromSeconds(10)), "the work ahead of this fact never started");

        try
        {
            var waited = Stopwatch.StartNew();
            var ran = WpfTestThread.InvokeWithin(() => true, TimeSpan.FromMilliseconds(100));
            waited.Stop();

            Assert.True(ran, "the work was never run");

            // The wait has to have really happened, or this fact would pass without proving anything about whose
            // deadline is whose.
            Assert.True(
                waited.ElapsedMilliseconds >= 300,
                $"this fact's work was not queued behind the one ahead of it, so the wait it is about never happened ({waited.ElapsedMilliseconds} ms)");
        }
        finally
        {
            await ahead;
            holding.Dispose();
        }
    }

    /// <summary>
    /// And work that starts and never finishes is still the thing that fails: a UI thread wedged in <c>Show()</c> has
    /// to fail the fact that asked it rather than hold the run open.
    /// </summary>
    [Fact]
    public void WorkThatStartsAndNeverFinishesIsTheFaultItReports()
    {
        var started = Stopwatch.StartNew();

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.InvokeWithin(
                () =>
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                    return true;
                },
                TimeSpan.FromMilliseconds(200)));

        Assert.Contains("did not finish within", failure.Message, StringComparison.Ordinal);
        Assert.True(
            started.Elapsed < TimeSpan.FromSeconds(2),
            $"the deadline waited for work that never finished ({started.Elapsed.TotalSeconds:0.0}s), which is the fault it exists to prevent");
    }
}
