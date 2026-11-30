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
    /// The pool the handle count is read at has one size across attempts, which is the whole reason the count is
    /// comparable: a thread is about twenty-six kernel handles, and the pool's size at any turn used to be whatever the
    /// suite's blocking had made it — eighteen at one turn, forty-one at another, which reads as a hundred and fifty
    /// handles of leak that no fact owns. The floor is what holds them, so it is the floor this asks about, and then
    /// the process, because a floor set is not a thread created.
    /// </summary>
    [Fact]
    public void ThePoolIsHeldAtTheSizeTheCountIsReadAt()
    {
        ThreadPool.GetMinThreads(out var worker, out _);

        Assert.True(
            worker >= WpfTestThread.PoolThreads,
            $"the pool's floor is {worker} threads, below the {WpfTestThread.PoolThreads} the handle count is read at");

        using var process = Process.GetCurrentProcess();

        Assert.True(
            process.Threads.Count >= WpfTestThread.PoolThreads,
            $"the process holds {process.Threads.Count} threads, fewer than the {WpfTestThread.PoolThreads} the warm-up leaves it with, so the count is still read at whatever size the suite happened to make");
    }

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
    /// The one fact that holds the deadline branch, and it holds it as the queue's behaviour rather than the runtime's:
    /// work that outlives the budget of the fact that asked for it fails <em>that</em> fact — naming the budget it was
    /// given — and nobody else. Asked end to end on the real thread, because the fault was a queue-wide verdict: the
    /// work kept running and the fact queued behind it was turned away instead of waiting the half-second until the
    /// thread came back. It is still running here when the second fact asks for its turn, which is the whole point.
    /// A fact that waited on the task itself would be asking `Task.Wait` what it does; this asks the queue.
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

        Assert.Contains("within 0.1s", failure.Message, StringComparison.Ordinal);
        Assert.True(inside.IsSet, "the work never started, so this fact proved nothing about a wedge");

        // Straight after, while that work is still on the thread: it is what stands in the way, and this has to wait for
        // its turn and then run. Asked of the state rather than a stopwatch, which on a loaded machine can say the wrong
        // thing about a 600 ms gap.
        Assert.True(
            WpfTestThread.State().Running,
            "the work that overran its deadline had already finished, so nothing was in this fact's way");

        var ran = WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));
        Assert.True(ran, "the fact behind a deadline that expired was turned away by it");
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
                () => new WpfTestThread.QueueState(
                    TimeSpan.FromSeconds(45),
                    Running: false,
                    RunningWork: null,
                    RunningFor: TimeSpan.Zero),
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
            () => new WpfTestThread.QueueState(
                TimeSpan.FromSeconds(45),
                Running: true,
                RunningWork: "AQueueBusyWithWorkInsideItsBudgetIsWaitedOn",
                RunningFor: TimeSpan.FromSeconds(45)),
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
                () => new WpfTestThread.QueueState(
                    TimeSpan.FromMinutes(5),
                    Running: true,
                    RunningWork: "EveryTileOnScreenIsDrawnAndAScrollFillsTheNextScreenful",
                    RunningFor: TimeSpan.FromSeconds(94)),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromMilliseconds(300)));

        waited.Stop();

        Assert.Contains("gave this fact no turn within", failure.Message, StringComparison.Ordinal);

        // The fact told is never the fact holding the thread, so the message has to name the one that is.
        Assert.Contains("EveryTileOnScreenIsDrawnAndAScrollFillsTheNextScreenful", failure.Message, StringComparison.Ordinal);
        Assert.Contains("94.0s inside", failure.Message, StringComparison.Ordinal);
        Assert.True(
            waited.Elapsed >= TimeSpan.FromMilliseconds(250),
            $"the wait gave up after {waited.ElapsedMilliseconds} ms, which is the work ahead being condemned by time alone rather than this fact's own turn running out");
    }

    /// <summary>
    /// And a fact that leaves work on the thread is named by the check that finds it. This is what a window fact gets
    /// from its last call into the shared thread: work still inside it is reported against the fact that put it there,
    /// instead of surfacing as a turn that never arrived for whoever runs next. The name is the calling method's.
    /// </summary>
    [Fact]
    public async Task WorkLeftOnTheThreadIsNamedByTheCheckThatFindsIt()
    {
        var inside = new ManualResetEventSlim();

        var leftover = Task.Run(() => WpfTestThread.Invoke(() =>
        {
            inside.Set();
            Thread.Sleep(400);
        }));

        Assert.True(inside.Wait(TimeSpan.FromSeconds(10)), "the work never started");

        var failure = Assert.Throws<InvalidOperationException>(() => WpfTestThread.ExpectIdle("the window was closed"));

        Assert.Contains("is still inside the WPF test thread", failure.Message, StringComparison.Ordinal);
        Assert.Contains(
            nameof(WorkLeftOnTheThreadIsNamedByTheCheckThatFindsIt),
            failure.Message,
            StringComparison.Ordinal);

        await leftover;
    }

    /// <summary>
    /// The pattern that used to fail: a fact with one call in flight on a pool thread and a second queued behind it. The
    /// first call's idle check could run after the second had been granted its turn, and named that work as a leftover —
    /// about one run in four, which is why it took a loop to find. Fifty rounds of it, so a regression shows up as a
    /// failure here rather than as a flake in the suite.
    /// </summary>
    [Fact]
    public async Task AQueuedCallAheadOfAnotherIsNotBlamedForIt()
    {
        for (var round = 0; round < 50; round++)
        {
            using var holding = new ManualResetEventSlim();

            var ahead = Task.Run(() => WpfTestThread.Invoke(() =>
            {
                holding.Set();
                Thread.Sleep(20);
            }));

            Assert.True(holding.Wait(TimeSpan.FromSeconds(10)), "the work ahead of this fact never started");
            Assert.True(WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20)), "the work behind it never ran");

            await ahead;
        }
    }

    /// <summary>
    /// The check is the queue's, not the test's: <see cref="WpfTestThread.Invoke" /> and
    /// <see cref="WpfTestThread.InvokeWithin" /> have to make it themselves when the work returns, or a window fact that
    /// leaves something behind says nothing and the fact after it pays. The two ways the check can fail are asked
    /// directly, so what is left is that it is made at all — counted, rather than raced. An earlier version left work
    /// parked on the thread for six seconds to catch the check in the act, which is a fact that holds the dispatcher and
    /// depends on which of two things the thread does first.
    /// <para>
    /// The count is this fact's own, opened for it, because eleven classes queue on this thread while xunit runs them
    /// in parallel: the process-wide count this used to read moved whenever another class made a bounded call, so the
    /// fact failed on arithmetic about work it never asked for.
    /// </para>
    /// </summary>
    [Fact]
    public void TheQueueMakesTheIdleCheckAfterItsCall()
    {
        using var checks = WpfTestThread.CountIdleChecks();

        WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));
        Assert.Equal(1, checks.Count);

        WpfTestThread.Invoke(() => true);

        // Only the bounded call checks: an unbounded one may be pipelined, so it stands down by design.
        Assert.Equal(1, checks.Count);

        // The budgeted wrapper a fact uses when it shows its own window is a bounded call too, which is what gives
        // History, Records and Help the idle check.
        WpfTestThread.WithWindowBudget(() => true);
        Assert.Equal(2, checks.Count);
    }

    /// <summary>
    /// And the count is per fact, which is what makes the fact above deterministic: a bounded call made by another
    /// class is a check, but not this fact's, so it cannot move this fact's arithmetic. The call is made on a thread
    /// whose execution context was suppressed, which is what another fact's thread is — a thread started normally, like
    /// a task, captures this fact's context and would count here.
    /// </summary>
    [Fact]
    public void AnotherFactsChecksDoNotMoveThisFactsCount()
    {
        using var checks = WpfTestThread.CountIdleChecks();
        Thread other;

        using (ExecutionContext.SuppressFlow())
        {
            other = new Thread(() => WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20)));
            other.Start();
        }

        other.Join();

        Assert.Equal(0, checks.Count);
    }

    /// <summary>
    /// Work that took its place in the queue after this fact's call is a later fact's, not this fact's leftover: the
    /// check a fact makes on its own thread can meet the next fact's work, which has already been granted the turn.
    /// Asked with the state handed in, because staging that race on the real thread would be a fact leaning on which of
    /// two threads gets there first — the same trap the counted fact above avoids.
    /// </summary>
    [Fact]
    public void WorkQueuedAfterTheCallIsNotBlamedForIt()
    {
        // Place 1 is this fact's call; the work found inside the thread took place at 2, after it.
        WpfTestThread.ExpectIdle(
            nameof(WorkQueuedAfterTheCallIsNotBlamedForIt),
            () => new WpfTestThread.QueueState(
                TimeSpan.FromSeconds(1),
                Running: true,
                RunningWork: "TheNextFactsWindow",
                RunningFor: TimeSpan.Zero,
                RunningOrder: 2),
            () => true,
            mine: 1);

        // And the courtesy is not "never blame anything": work already in the queue when this call was is the leftover
        // the check exists for, and it is still reported.
        var failure = Assert.Throws<InvalidOperationException>(() => WpfTestThread.ExpectIdle(
            nameof(WorkQueuedAfterTheCallIsNotBlamedForIt),
            () => new WpfTestThread.QueueState(
                TimeSpan.FromSeconds(1),
                Running: true,
                RunningWork: "ALeftover",
                RunningFor: TimeSpan.FromMilliseconds(200),
                RunningOrder: 1),
            () => true,
            mine: 2));

        Assert.Contains("ALeftover", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The drain's half of the same question: the probe can be held up by work that arrived while it waited, so the
    /// queue is read again when it gives up and that newer work is left to its own fact rather than reported here.
    /// </summary>
    [Fact]
    public void WorkThatArrivesDuringTheProbeIsNotBlamedForIt()
    {
        var sampled = 0;

        WpfTestThread.ExpectIdle(
            nameof(WorkThatArrivesDuringTheProbeIsNotBlamedForIt),
            () => Interlocked.Increment(ref sampled) == 1
                ? new WpfTestThread.QueueState(TimeSpan.FromSeconds(1), Running: false, RunningWork: null, RunningFor: TimeSpan.Zero)
                : new WpfTestThread.QueueState(
                    TimeSpan.FromSeconds(1),
                    Running: true,
                    RunningWork: "TheNextFactsWindow",
                    RunningFor: TimeSpan.Zero,
                    RunningOrder: 2),
            () => false,
            mine: 1);
    }

    /// <summary>
    /// One wedge is reported once, and the facts behind it pay the grace rather than the turn limit each. Asked with
    /// the wedge handed in, so no fact has to wedge anything: a turn limit of thirty seconds and a wedge already
    /// reported means the failure comes at the grace, naming the work the earlier fact failed on.
    /// </summary>
    [Fact]
    public void AWedgeAnotherFactReportedCostsTheGraceAndNoMore()
    {
        using var never = new ManualResetEventSlim();
        var waited = Stopwatch.StartNew();

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.WaitForTurn(
                never,
                () => new WpfTestThread.QueueState(
                    TimeSpan.FromMinutes(5),
                    Running: true,
                    RunningWork: "AFactThatOutlivesItsOwnDeadlineFailsOnlyTheFactThatAsked",
                    RunningFor: TimeSpan.FromMinutes(2)),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromSeconds(30),
                wedge: "AFactThatOutlivesItsOwnDeadlineFailsOnlyTheFactThatAsked"));

        waited.Stop();

        Assert.Contains("is still wedged in", failure.Message, StringComparison.Ordinal);
        Assert.Contains("AFactThatOutlivesItsOwnDeadlineFailsOnlyTheFactThatAsked", failure.Message, StringComparison.Ordinal);
        Assert.True(
            waited.Elapsed < TimeSpan.FromSeconds(10),
            $"the fact behind a reported wedge waited {waited.Elapsed.TotalSeconds:0.0}s, which is the turn limit it was meant to be spared");
    }

    /// <summary>
    /// The other failure the same check can make, asked without a wedge: the thread that answers nothing is named by the
    /// last work seen in it, because the work still queued has no name of its own until it starts — and a run that stops
    /// answering never lets it start.
    /// </summary>
    [Fact]
    public void TheCheckNamesAThreadThatStopsAnswering()
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.ExpectIdle(
                "the window was closed",
                () => new WpfTestThread.QueueState(TimeSpan.FromMinutes(5), Running: false, RunningWork: null, RunningFor: TimeSpan.Zero),
                () => false));

        Assert.Contains("did not answer for 5s", failure.Message, StringComparison.Ordinal);
        Assert.Contains("the window was closed", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the first: work still on the thread is named, with how long it has been in there. This is the message a
    /// window fact that left a window's work behind gives the fact after it.
    /// </summary>
    [Fact]
    public void TheCheckNamesWorkStillOnTheThread()
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            WpfTestThread.ExpectIdle(
                "LookWindowTests finished",
                () => new WpfTestThread.QueueState(
                    TimeSpan.FromSeconds(1),
                    Running: true,
                    RunningWork: "LookWindowTests.EveryColourRowIsDrawn",
                    RunningFor: TimeSpan.FromSeconds(12.4)),
                () => true));

        Assert.Contains("LookWindowTests.EveryColourRowIsDrawn", failure.Message, StringComparison.Ordinal);
        Assert.Contains("12.4s after LookWindowTests finished", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The run's tally is the evidence the limits are set from, so it has to be about the calls that were really made:
    /// this fact's calls appear by its own name, with the wait behind another fact's work and the time its own work held
    /// the dispatcher both recorded, one idle check for the one bounded call, and nothing excused. The row is what a CI
    /// log prints when the host exits, so it has to be readable from the same tally the summary is built from.
    /// </summary>
    [Fact]
    public async Task TheCallSummaryReportsTheFactsWaitWorkAndCheck()
    {
        using var holding = new ManualResetEventSlim();

        var ahead = Task.Run(() => WpfTestThread.Invoke(() =>
        {
            holding.Set();
            Thread.Sleep(100);
        }));

        Assert.True(holding.Wait(TimeSpan.FromSeconds(10)), "the work ahead of this fact never started");

        WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));
        await ahead;

        var (calls, checks, excused, longestWait, longestHeld) =
            WpfTestThread.Tallied(nameof(TheCallSummaryReportsTheFactsWaitWorkAndCheck));

        // Two calls, one check: the work ahead is unbounded, and an unbounded call stands down by design.
        Assert.Equal(2, calls);
        Assert.Equal(1, checks);
        Assert.Equal(0, excused);

        Assert.True(
            longestWait >= TimeSpan.FromMilliseconds(50),
            $"the longest wait was {longestWait.TotalMilliseconds:0} ms, but this fact's call was queued behind 100 ms of work, so the wait is not being recorded");

        Assert.True(
            longestHeld >= TimeSpan.FromMilliseconds(90),
            $"the longest time inside the dispatcher was {longestHeld.TotalMilliseconds:0} ms, but one of these calls slept for 100, so the work is not being recorded");

        var summary = WpfTestThread.CallSummary();
        Assert.Contains(nameof(TheCallSummaryReportsTheFactsWaitWorkAndCheck), summary, StringComparison.Ordinal);
        Assert.Contains("idle checks", summary, StringComparison.Ordinal);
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
