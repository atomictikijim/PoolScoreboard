using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A relaunch restores the match in progress with nothing said, which is right after a crash and confusing eight hours
/// later: the live view then reads like a match somebody just set up. One line on that screen says where the match came
/// from and what to press to leave it, and it goes when the match does.
/// </summary>
public sealed class ResumeNoticeTests
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-resume-tests", Guid.NewGuid().ToString("n"));

    /// <summary>The hour the match began, in the machine's own offset the way the manager stamps it.</summary>
    private static readonly DateTimeOffset Evening = DateTimeOffset.Now.Date.AddHours(21).AddMinutes(14);

    [Fact]
    public void AResumedMatchSaysWhenItStartedAndHowToLeaveIt()
    {
        var viewModel = Relaunch();

        Assert.True(viewModel.ShowResumeNotice);
        Assert.Equal("Resumed the match from 21:14 — RESET to start fresh.", viewModel.ResumeNotice);
    }

    /// <summary>
    /// The ordinary case: a screen whose own START MATCH began the match has nothing to explain, so the line is absent
    /// rather than showing a time for something this session did.
    /// </summary>
    [Fact]
    public void AMatchSetUpInThisSessionSaysNothing()
    {
        var viewModel = BuildViewModel(new GameManager());
        viewModel.StartMatchCommand.Execute(null);

        Assert.False(viewModel.ShowResumeNotice);
        Assert.Null(viewModel.ResumeNotice);
    }

    /// <summary>
    /// A file written before the start was recorded resumes with no time, so the line names an earlier session instead of
    /// inventing the hour it was read at.
    /// </summary>
    [Fact]
    public void AResumedMatchWithNoRecordedStartIsNamedAsAnEarlierSession()
    {
        var viewModel = Relaunch(withStart: false);

        Assert.True(viewModel.ShowResumeNotice);
        Assert.Equal("Resumed a match from an earlier session — RESET to start fresh.", viewModel.ResumeNotice);
    }

    /// <summary>
    /// RESET is the way out the line names, so it is also what takes the line away: it has said its one thing and the
    /// match it was about is gone.
    /// </summary>
    [Fact]
    public void ResettingTheMatchTakesTheLineAway()
    {
        var viewModel = Relaunch();
        Assert.True(viewModel.ShowResumeNotice);

        viewModel.ResetMatchCommand.Execute(null);

        Assert.False(viewModel.ShowResumeNotice);
    }

    /// <summary>
    /// A point is not an answer to the line: the match the file brought back is still the one being played, so a burst of
    /// scoring mid-rack must not take away the only thing that says where it came from.
    /// </summary>
    [Fact]
    public void ScoringAPointLeavesTheLineUp()
    {
        var viewModel = Relaunch();

        viewModel.AddHomePointCommand.Execute(null);
        viewModel.AddAwayPointCommand.Execute(null);

        Assert.True(viewModel.ShowResumeNotice);
    }

    /// <summary>
    /// The line is on the live screen and not only in the view model: the window draws it with the sentence that was
    /// written, and a window over a match this session started draws nothing there — the second half is what a binding
    /// to the wrong flag, or a row hidden for the wrong reason, would fail.
    /// </summary>
    [Fact]
    public void TheLineIsOnTheLiveScreenOnlyWhileThereIsOne()
    {
        var resumed = Relaunch();
        var fresh = BuildViewModel(new GameManager());
        fresh.StartMatchCommand.Execute(null);

        var shown = WindowSurface.InWindow(
            () => LiveScreenSurface.Window(resumed),
            window => Notice(window) is { IsVisible: true } notice && notice.Text == resumed.ResumeNotice
                ? []
                : new[] { "the live screen is not showing the resume line the view model has" });

        Assert.True(shown.Length == 0, string.Join("; ", shown));

        var hidden = WindowSurface.InWindow(
            () => LiveScreenSurface.Window(fresh),
            window => Notice(window) is { IsVisible: true }
                ? new[] { "the live screen shows a resume line for a match this session started" }
                : []);

        Assert.True(hidden.Length == 0, string.Join("; ", hidden));
    }

    private static TextBlock? Notice(Window window) =>
        WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .FirstOrDefault(block => AutomationProperties.GetAutomationId(block) == "ResumeNoticeText");

    /// <summary>
    /// A match played at 21:14, as App leaves it on the next launch: the players the profile restored, then the saved
    /// match. <paramref name="withStart" /> is false for a file written before the start was recorded.
    /// </summary>
    private GameViewModel Relaunch(bool withStart = true)
    {
        var played = new GameManager(() => Evening);
        played.SetPlayerDetails(isHome: true, "Home", string.Empty, 5, endCapIcon: null);
        played.SetPlayerDetails(isHome: false, "Away", string.Empty, 5, endCapIcon: null);
        played.InitializeGame(GameType.EightBall, RaceToMode.Single);
        played.AddPoint(isPlayer1: true);
        played.AddPoint(isPlayer1: false);

        var saved = ResumableMatch.Capture(played.GetStateSnapshot());
        Assert.NotNull(saved);

        if (!withStart)
            saved.StartedAt = null;

        var relaunched = new GameManager();
        relaunched.SetPlayerDetails(isHome: true, "Home", string.Empty, 5, endCapIcon: null);
        relaunched.SetPlayerDetails(isHome: false, "Away", string.Empty, 5, endCapIcon: null);
        relaunched.RestoreMatch(saved);

        return BuildViewModel(relaunched);
    }

    private GameViewModel BuildViewModel(GameManager manager) =>
        new(manager, persist: null, overlaySession: null, new PlayerRosterStore(_root), dispatcher: null, owner: null,
            new MatchHistoryStore(_root), presetStore: new SetupPresetStore(_root));
}
