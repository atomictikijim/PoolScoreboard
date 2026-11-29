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
    /// Work that starts and never finishes is still the thing that fails, and it says so without running on the shared
    /// thread. It used to sleep on the dispatcher and time out there, which marked the whole queue overdue while its
    /// sleep ran — a fact that fails its neighbours is worse than no fact at all, and one of them did fail beside it.
    /// The deadline branch is asked through <see cref="WpfTestThread.AwaitWork" /> instead: the same code a wedged
    /// <c>Show()</c> reaches, with nothing of it on the dispatcher.
    /// </summary>
    [Fact]
    public void WorkThatStartsAndNeverFinishesFailsItsWaitAndMarksTheQueueOverdue()
    {
        var marked = false;
        var waited = Stopwatch.StartNew();

        var finished = WpfTestThread.AwaitWork(
            Task.Delay(TimeSpan.FromSeconds(30)),
            TimeSpan.FromMilliseconds(100),
            () => marked = true);

        Assert.False(finished, "the deadline let work through that had not finished");
        Assert.True(marked, "the overdue work was not marked, so nothing tells the facts queued behind it to give up");
        Assert.True(
            waited.Elapsed < TimeSpan.FromSeconds(2),
            $"the deadline waited for work that never finished ({waited.Elapsed.TotalSeconds:0.0}s), which is the fault it exists to prevent");
    }

    /// <summary>
    /// And nothing beside it is turned away. This is the leak the old wedging fact caused: it timed out on the shared
    /// thread, which marks the queue overdue, and a window fact running at the same moment was failed by it. The work
    /// queued here is asked for straight after the deadline fails — while that work, in the shape this replaced, is
    /// still on the dispatcher — because the mark is cleared when the work it was about finishes, and waiting for that
    /// is what made the first version of this fact pass against the leak.
    /// </summary>
    [Fact]
    public void ADeadlineThatFailsInOneFactDoesNotTurnAwayTheWorkBesideIt()
    {
        var marked = false;

        var finished = WpfTestThread.AwaitWork(
            Task.Delay(TimeSpan.FromSeconds(30)),
            TimeSpan.FromMilliseconds(100),
            () => marked = true);

        Assert.False(finished, "the deadline let work through that had not finished");
        Assert.True(marked, "the failed deadline did not mark the queue");

        var ran = WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));

        Assert.True(ran, "work queued after another fact's deadline failed was turned away as if the queue were wedged");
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
                () => new WpfTestThread.QueueState(TimeSpan.FromSeconds(45), Running: false, Overdue: false),
                TimeSpan.FromSeconds(20)));

        Assert.Contains("has started no work for", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The case that matters most, and the one the twenty-second limit got wrong: the fact ahead has been running longer
    /// than that limit — the flag picker is allowed thirty seconds — but it is in flight and inside its own budget, so
    /// it is slow rather than stuck and the queue behind it must keep waiting. Failing here would report one slow fact
    /// as a broken suite.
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
            () => new WpfTestThread.QueueState(TimeSpan.FromSeconds(45), Running: true, Overdue: false),
            TimeSpan.FromSeconds(20));

        await releasing;
        Assert.True(started.IsSet, "the work's turn never arrived");
    }

    /// <summary>
    /// And work that has overrun the budget of the fact that asked for it is a wedge: the waiter fails at once instead
    /// of sitting out its own turn behind a queue that has stopped.
    /// </summary>
    [Fact]
    public void AQueueRunningWorkPastItsDeadlineFailsTheWaitAtOnce()
    {
        using var never = new ManualResetEventSlim();
        var waited = Stopwatch.StartNew();

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.WaitForTurn(
                never,
                () => new WpfTestThread.QueueState(TimeSpan.FromSeconds(1), Running: true, Overdue: true),
                TimeSpan.FromSeconds(20)));

        Assert.Contains("past its own deadline", failure.Message, StringComparison.Ordinal);
        Assert.True(
            waited.Elapsed < TimeSpan.FromSeconds(5),
            $"the overdue queue was waited on for {waited.Elapsed.TotalSeconds:0.0}s");
    }

    /// <summary>
    /// The bookkeeping the rule rests on, asked of the real thread: work inside the dispatcher is reported as running
    /// and not overdue, and stops being reported as running once it finishes. Without this a slow fact and a wedged one
    /// look the same to every fact behind them.
    /// </summary>
    [Fact]
    public async Task WorkInFlightIsReportedAsRunningAndNotOverdue()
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
        Assert.False(WpfTestThread.State().Overdue, "work inside its budget was reported as overdue");

        await slow;

        Assert.False(WpfTestThread.State().Running, "the thread still reports work in flight after it finished");
    }
}
