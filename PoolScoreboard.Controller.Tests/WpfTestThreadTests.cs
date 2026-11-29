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
    /// The fact at the centre of this: work that outlives the deadline of the fact that asked for it fails <em>that</em>
    /// fact and nobody else. Asked end to end on the real thread, because the fault was a queue-wide verdict — the work
    /// that expired a deadline kept running, and the fact queued behind it was turned away instantly instead of waiting
    /// the half-second until the thread came back. It is still running here when the second fact asks for its turn.
    /// </summary>
    [Fact]
    public void AFactThatOutlivesItsOwnDeadlineFailsOnlyTheFactThatAsked()
    {
        var inside = new ManualResetEventSlim();

        var failure = Assert.Throws<InvalidOperationException>(() => WpfTestThread.InvokeWithin(
            () =>
            {
                inside.Set();
                Thread.Sleep(600);
                return true;
            },
            TimeSpan.FromMilliseconds(100)));

        Assert.Contains("did not finish within", failure.Message, StringComparison.Ordinal);
        Assert.True(inside.IsSet, "the work never started, so this fact proved nothing about a wedge");

        // Straight after, while that work is still on the thread: this has to wait for its turn and then run.
        var waited = Stopwatch.StartNew();
        var ran = WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));

        Assert.True(ran, "the fact behind a deadline that expired was turned away by it");
        Assert.True(
            waited.ElapsedMilliseconds >= 200,
            $"the work ran in {waited.ElapsedMilliseconds} ms, so it was not queued behind the wedge this fact is about");
    }

    /// <summary>
    /// Work that starts and never finishes is still the thing that fails, and it says so without running on the shared
    /// thread: the deadline branch is a plain wait, so a test can ask it with a <see cref="Task.Delay" /> and nothing on
    /// the dispatcher. A test that has to wedge the thread to prove a wedge is a test that fails its neighbours.
    /// </summary>
    [Fact]
    public void WorkThatStartsAndNeverFinishesFailsItsOwnWait()
    {
        var waited = Stopwatch.StartNew();

        var finished = WpfTestThread.AwaitWork(
            Task.Delay(TimeSpan.FromSeconds(30)),
            TimeSpan.FromMilliseconds(100));

        Assert.False(finished, "the deadline let work through that had not finished");
        Assert.True(
            waited.Elapsed < TimeSpan.FromSeconds(2),
            $"the deadline waited for work that never finished ({waited.Elapsed.TotalSeconds:0.0}s), which is the fault it exists to prevent");
    }

    /// <summary>
    /// A queue that has started nothing, with nothing in flight, is stalled: no amount of waiting will reach this work.
    /// </summary>
    [Fact]
    public void AQueueThatStartsNothingIsCalledStalled()
    {
        using var started = new ManualResetEventSlim();

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.WaitForTurn(
                started,
                () => new WpfTestThread.QueueState(TimeSpan.FromSeconds(45), Running: false),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromSeconds(120)));

        Assert.Contains("has started no work for", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The case the twenty-second limit got wrong: the fact ahead has been running longer than that limit — the flag
    /// picker is allowed thirty seconds — but it is in flight, so it is slow rather than stuck and the queue behind it
    /// must keep waiting. Failing here would report one slow fact as a broken suite.
    /// </summary>
    [Fact]
    public async Task AQueueBusyWithWorkInsideItsBudgetIsWaitedOn()
    {
        using var started = new ManualResetEventSlim();
        var releasing = Task.Run(() =>
        {
            Thread.Sleep(400);
            started.Set();
        });

        // Forty-five seconds since anything started, and something is still running: the slow fact is doing its work.
        WpfTestThread.WaitForTurn(
            started,
            () => new WpfTestThread.QueueState(TimeSpan.FromSeconds(45), Running: true),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(120));

        await releasing;
        Assert.True(started.IsSet, "the work's turn never arrived");
    }

    /// <summary>
    /// And work that never comes back is still bounded, on the waiter's own clock rather than on a verdict about the
    /// queue: this fact gives up only when <em>its</em> turn has not arrived within its turn limit, and not a moment
    /// sooner however long the work ahead has been running. A turn limit that fired at the stall limit would be the old
    /// queue-wide verdict by another name.
    /// </summary>
    [Fact]
    public void AQueueGivesUpOnTheWaitersOwnClockWhenTheWorkAheadNeverReturns()
    {
        using var never = new ManualResetEventSlim();
        var waited = Stopwatch.StartNew();

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.WaitForTurn(
                never,
                () => new WpfTestThread.QueueState(TimeSpan.FromMinutes(5), Running: true),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromMilliseconds(300)));

        waited.Stop();

        Assert.Contains("gave this fact no turn within", failure.Message, StringComparison.Ordinal);
        Assert.True(
            waited.Elapsed >= TimeSpan.FromMilliseconds(250),
            $"the wait gave up after {waited.ElapsedMilliseconds} ms, which is the work ahead being condemned by time alone rather than this fact's own turn running out");
    }

    /// <summary>
    /// The bookkeeping the rule rests on, asked of the real thread: work inside the dispatcher is reported as running,
    /// and stops being reported as running once it finishes. Without this a slow fact and a stalled queue look the same
    /// to every fact behind them.
    /// </summary>
    [Fact]
    public async Task WorkInFlightIsReportedAsRunning()
    {
        // Another fact may still be finishing work it gave up on; a quiet thread is what this fact is measuring from.
        var quiet = DateTime.UtcNow.AddSeconds(10);
        while (WpfTestThread.State().Running && DateTime.UtcNow < quiet)
            Thread.Sleep(50);

        var inside = new ManualResetEventSlim();

        // InvokeWithin, not Invoke: the bookkeeping is the deadline path's, which is the one a slow fact goes through.
        var slow = Task.Run(() => WpfTestThread.InvokeWithin(
            () =>
            {
                inside.Set();
                Thread.Sleep(600);
                return true;
            },
            TimeSpan.FromSeconds(30)));

        Assert.True(inside.Wait(TimeSpan.FromSeconds(10)), "the slow work never started");

        Assert.True(
            WpfTestThread.State().Running,
            "work inside the dispatcher is not reported as running, so a slow fact looks like a stalled queue");

        await slow;

        Assert.False(WpfTestThread.State().Running, "the thread still reports work in flight after it finished");
    }
}
