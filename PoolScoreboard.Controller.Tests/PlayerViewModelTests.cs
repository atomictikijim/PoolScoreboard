using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Models;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// One side's setup fields on their own: what the shared setup cell binds to is a <see cref="PlayerViewModel"/>, so the
/// two things it does beyond holding text — a saved player filling the whole side, and clearing the end-cap icon — are
/// driven here rather than through the window.
/// <para>
/// What matters is *how many* edits these are. Picking a saved player changes four fields at once but is one edit, so it
/// reaches <see cref="GameManager"/> once; a picker whose list is rebuilt clears its selection, which must not read as
/// an edit at all; and a side restored from the saved profile is already in state, so it must not write itself back on
/// construction. Each of those is a number the test can count.
/// </para>
/// </summary>
public sealed class PlayerViewModelTests
{
    private const string Icon = "data:image/png;base64,iVBORw0KGgo=";

    [Fact]
    public void PickingASavedPlayerFillsEveryFieldAndWritesTheSideOnce()
    {
        var game = new GameManager();
        var writes = 0;
        var lookedUp = new List<string?>();
        var side = new PlayerViewModel(
            game,
            isHome: true,
            persist: () => writes++,
            loadSavedPlayerIcon: id =>
            {
                lookedUp.Add(id);
                return Icon;
            });

        side.SavedPlayer = new SavedPlayerOption("entry-1", "Alice", "Blue Cuers", 7);

        Assert.Equal("Alice", side.PlayerName);
        Assert.Equal("Blue Cuers", side.TeamName);
        Assert.Equal(7, side.RaceToTarget);
        Assert.Equal(Icon, side.EndCapIconDataUri);

        // What the live view and the overlay read, and what the match starting from here carries.
        var onTheBoard = game.GetStateSnapshot().Player1;
        Assert.Equal("Alice", onTheBoard.Name);
        Assert.Equal("Blue Cuers", onTheBoard.TeamName);
        Assert.Equal(7, onTheBoard.RaceToTarget);
        Assert.Equal(Icon, onTheBoard.EndCapIcon);

        // One pick: the roster's icon is looked up for the entry picked, and the profile is saved once.
        Assert.Equal(new[] { "entry-1" }, lookedUp);
        Assert.Equal(1, writes);
    }

    [Fact]
    public void ClearingTheEndCapIconTakesItOutOfTheSideAndTheBoard()
    {
        var game = new GameManager();
        var side = new PlayerViewModel(game, isHome: false, loadSavedPlayerIcon: _ => Icon);
        side.SavedPlayer = new SavedPlayerOption("entry-2", "Bob", string.Empty, 5);
        Assert.Equal(Icon, game.GetStateSnapshot().Player2.EndCapIcon);

        side.ClearIconCommand.Execute(null);

        Assert.Null(side.EndCapIconDataUri);
        Assert.Null(game.GetStateSnapshot().Player2.EndCapIcon);

        // The other side is none of this side's business, even though one template draws both.
        Assert.Null(game.GetStateSnapshot().Player1.EndCapIcon);
    }

    [Fact]
    public void ClearingThePickersSelectionIsNotAnEdit()
    {
        var game = new GameManager();
        var writes = 0;
        var side = new PlayerViewModel(game, isHome: true, persist: () => writes++, loadSavedPlayerIcon: _ => Icon);
        side.SavedPlayer = new SavedPlayerOption("entry-3", "Alice", "Blue Cuers", 7);
        var afterPick = writes;

        // RefreshSavedPlayers empties both sides' pickers before it rebuilds the list. A cleared selection must not
        // empty the fields it filled, and must not rewrite a side the operator has already set up — so the pick is
        // made here first: clearing a picker that was never picked never reaches this rule at all.
        side.SavedPlayer = null;

        Assert.Null(side.SavedPlayer);
        Assert.Equal("Alice", side.PlayerName);
        Assert.Equal("Blue Cuers", side.TeamName);
        Assert.Equal(7, side.RaceToTarget);
        Assert.Equal(afterPick, writes);
        Assert.Equal("Alice", game.GetStateSnapshot().Player1.Name);
    }

    [Fact]
    public void ARestoredSideSeedsItsFieldsWithoutWritingThemBack()
    {
        var game = new GameManager();
        var writes = 0;

        var side = new PlayerViewModel(
            game,
            isHome: true,
            restored: new Player { Name = "Alice", TeamName = "Blue Cuers", RaceToTarget = 7, EndCapIcon = Icon },
            persist: () => writes++);

        Assert.Equal("Alice", side.PlayerName);
        Assert.Equal("Blue Cuers", side.TeamName);
        Assert.Equal(7, side.RaceToTarget);
        Assert.Equal(Icon, side.EndCapIconDataUri);

        // Those values came out of the profile the app had already applied to GameManager, so building the side is
        // not an edit of it — and none of them is pushed back as one.
        Assert.Equal(0, writes);
        Assert.Equal(string.Empty, game.GetStateSnapshot().Player1.Name);
    }
}
