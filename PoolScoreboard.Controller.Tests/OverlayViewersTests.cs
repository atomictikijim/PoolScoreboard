using System.IO;
using System.Windows.Threading;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The top bar's line about who is watching. A serving overlay says nothing about whether a browser source is
/// listening, so the window counts the pages connected to each stream and shows both numbers; a page connecting changes
/// no game state, which is why the update has to come from the session rather than from the usual state event.
/// <para>
/// Driven through <see cref="IOverlaySession"/>, so no port is bound and no stream is opened. The count itself is proved
/// against the real endpoints in <c>OverlayViewerTests</c>; what is proved here is the line the operator reads, and that
/// a count arriving on a Kestrel thread reaches a WPF-bound property on the window's own thread.
/// </para>
/// </summary>
public sealed class OverlayViewersTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-viewer-tests", Guid.NewGuid().ToString("n"));

    private GameViewModel BuildViewModel(
        GameManager manager,
        IOverlaySession? session,
        Dispatcher? dispatcher = null) =>
        new(manager, persist: null, overlaySession: session, new PlayerRosterStore(_root), dispatcher, owner: null);

    [Fact]
    public void BothNumbersAreShownWhileBothPagesAreConnected()
    {
        var session = new FakeOverlaySession { IsRunning = true, ScoreboardViewers = 1, CueBallViewers = 1 };
        var viewModel = BuildViewModel(new GameManager(), session);

        Assert.True(viewModel.ShowOverlayViewers);
        Assert.False(viewModel.OverlayViewersMissing);
        Assert.Equal("OBS: scoreboard 1 · cue ball 1", viewModel.OverlayViewersText);
    }

    /// <summary>
    /// One number missing is still a page the operator has to go and look at, so the line stays and is marked: the
    /// score bar and the cue-ball dot are different sources, and only one of them being connected is not success.
    /// </summary>
    [Fact]
    public void OneMissingPageIsNamedAndMarked()
    {
        var session = new FakeOverlaySession { IsRunning = true, ScoreboardViewers = 1, CueBallViewers = 0 };
        var viewModel = BuildViewModel(new GameManager(), session);

        Assert.True(viewModel.OverlayViewersMissing);
        Assert.Equal("OBS: scoreboard 1 · cue ball 0", viewModel.OverlayViewersText);
    }

    /// <summary>
    /// Nothing connected is its own sentence rather than "0 and 0": it is the case an operator has to act on, and the
    /// line reads as the instruction it is.
    /// </summary>
    [Fact]
    public void NothingConnectedSaysSo()
    {
        var session = new FakeOverlaySession { IsRunning = true };
        var viewModel = BuildViewModel(new GameManager(), session);

        Assert.True(viewModel.OverlayViewersMissing);
        Assert.Equal("OBS: no overlay pages connected", viewModel.OverlayViewersText);
    }

    /// <summary>
    /// A page connecting is announced, and the line follows it. Nothing else in the app raises an event for it — the
    /// game state has not changed — so a missing subscription here would leave the top bar saying what it said when the
    /// window opened.
    /// </summary>
    [Fact]
    public void AConnectingPageUpdatesTheLineWithoutAGameStateChange()
    {
        var session = new FakeOverlaySession { IsRunning = true };
        var viewModel = BuildViewModel(new GameManager(), session);

        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal("OBS: no overlay pages connected", viewModel.OverlayViewersText);

        session.SetViewers(1, 1);

        Assert.Equal("OBS: scoreboard 1 · cue ball 1", viewModel.OverlayViewersText);
        Assert.False(viewModel.OverlayViewersMissing);
        Assert.Contains(nameof(GameViewModel.OverlayViewersText), changed);
    }

    /// <summary>
    /// And the line is not shown when it has nothing to add: without a session (a test's shape, and a window with no
    /// host behind it) and while the banner is up, where the reason the overlay is off is the more useful sentence.
    /// </summary>
    [Fact]
    public void TheLineIsHiddenWithoutASessionAndWhileTheOverlayIsOff()
    {
        var withoutSession = BuildViewModel(new GameManager(), session: null);
        Assert.False(withoutSession.ShowOverlayViewers);

        var offline = BuildViewModel(
            new GameManager(),
            new FakeOverlaySession { IsRunning = false, FailureReason = "The overlay could not start on 127.0.0.1:51234." });
        Assert.True(offline.OverlayIsOffline);
        Assert.False(offline.ShowOverlayViewers);

        var serving = BuildViewModel(new GameManager(), new FakeOverlaySession { IsRunning = true });
        Assert.True(serving.ShowOverlayViewers);
    }

    /// <summary>
    /// The counts change on a Kestrel thread, and the line is WPF-bound state, so the update has to be posted to the
    /// window's dispatcher. A real dispatcher on its own thread is the only way to see that happen.
    /// </summary>
    [Fact]
    public void ACountFromAnotherThreadReachesTheWindowsDispatcher()
    {
        var (dispatcher, dispatcherThreadId, thread) = StartDispatcherThread();
        try
        {
            var session = new FakeOverlaySession { IsRunning = true };
            var viewModel = BuildViewModel(new GameManager(), session, dispatcher);

            int? updatedOnThread = null;
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(GameViewModel.OverlayViewersText))
                    updatedOnThread = Environment.CurrentManagedThreadId;
            };

            // The fake raises from this thread while the dispatcher owns another, which is the real shape of it.
            session.ReportViewers(2, 1);

            // The update is queued at Normal priority, so this idle-priority call is the barrier that proves it ran.
            dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            Assert.Equal("OBS: scoreboard 2 · cue ball 1", viewModel.OverlayViewersText);
            Assert.Equal(dispatcherThreadId, updatedOnThread);
        }
        finally
        {
            dispatcher.InvokeShutdown();
            thread.Join(TimeSpan.FromSeconds(5));
        }
    }

    private static (Dispatcher Dispatcher, int ThreadId, Thread Thread) StartDispatcherThread()
    {
        Dispatcher? dispatcher = null;
        var threadId = 0;
        using var ready = new ManualResetEventSlim();

        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            threadId = Environment.CurrentManagedThreadId;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Overlay viewers test UI thread"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(ready.Wait(TimeSpan.FromSeconds(10)), "the test dispatcher never started");
        return (dispatcher!, threadId, thread);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not worth failing a passing test over.
        }
    }

    /// <summary>
    /// Stands in for <see cref="OverlayHostSession"/>: the counts are set and announced on demand, which is what the
    /// real one does from a Kestrel thread.
    /// </summary>
    private sealed class FakeOverlaySession : IOverlaySession
    {
        public bool IsRunning { get; set; }

        public int Port { get; set; } = 51234;

        public string? FailureReason { get; set; }

        public int ScoreboardViewers { get; set; }

        public int CueBallViewers { get; set; }

        public event EventHandler? Stopped
        {
            add { }
            remove { }
        }

        public event EventHandler? ViewersChanged;

        public void SetPort(int port) => Port = port;

        public bool Start(GameManager gameManager) => IsRunning;

        public void SetViewers(int scoreboard, int cueBall) => ReportViewers(scoreboard, cueBall);

        public void ReportViewers(int scoreboard, int cueBall)
        {
            ScoreboardViewers = scoreboard;
            CueBallViewers = cueBall;
            ViewersChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
