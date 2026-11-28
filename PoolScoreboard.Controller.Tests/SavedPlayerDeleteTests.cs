using System.IO;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The Delete button the shared picker cell carries, driven through the view model rather than clicked: it asks
/// <see cref="PlayerRoster.Forget" /> to drop the entry, writes the roster back, and then rebuilds both pickers.
/// <para>
/// The rebuild is the part worth pinning. It has to replace the list items wholesale, so it empties both sides'
/// selections first — and a cleared selection must not read as an edit, or deleting one saved player would rewrite (or
/// blank) the two sides the operator had already set up. It must reach the file too: the entry has to be gone from
/// <c>roster.json</c>, not just from the list on screen.
/// </para>
/// </summary>
public sealed class SavedPlayerDeleteTests : IDisposable
{
    private const string Icon = "data:image/png;base64,iVBORw0KGgo=";

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-delete-tests", Guid.NewGuid().ToString("n"));

    [Fact]
    public void DeletingASavedPlayerDropsItFromTheListAndFromTheFile()
    {
        SeedRoster();
        var viewModel = BuildViewModel(new GameManager());

        viewModel.ForgetSavedPlayerCommand.Execute(Alice(viewModel));

        Assert.DoesNotContain(viewModel.SavedPlayers, option => option.Id == "alice-id");
        Assert.Contains(viewModel.SavedPlayers, option => option.Id == "bob-id");

        // The file the next launch reads, not only the list in memory.
        var reloaded = new PlayerRosterStore(_root).Load();
        Assert.Equal(new[] { "Bob" }, reloaded.Players.Select(player => player.Name).ToArray());
    }

    [Fact]
    public void TheRebuildClearsBothPicksAndLeavesWhatTheyFilledOnTheSidesAndTheBoard()
    {
        SeedRoster();
        var manager = new GameManager();
        var saves = 0;
        var viewModel = BuildViewModel(manager, () => saves++);
        viewModel.HomePlayer!.SavedPlayer = Alice(viewModel);
        viewModel.AwayPlayer!.SavedPlayer = Bob(viewModel);
        viewModel.AwayPlayer.EndCapIconDataUri = Icon;
        var afterThePicks = saves;

        viewModel.ForgetSavedPlayerCommand.Execute(Alice(viewModel));

        // Both pickers are emptied by the rebuild: their items were just replaced, and a stale selection would fill
        // the fields again when the new ones arrive.
        Assert.Null(viewModel.HomePlayer.SavedPlayer);
        Assert.Null(viewModel.AwayPlayer.SavedPlayer);

        // ...but a cleared pick is not an edit: what the picks filled is still there, and nothing was saved again.
        Assert.Equal("Alice", viewModel.HomePlayer.PlayerName);
        Assert.Equal("Blue Cuers", viewModel.HomePlayer.TeamName);
        Assert.Equal(7, viewModel.HomePlayer.RaceToTarget);
        Assert.Equal("Bob", viewModel.AwayPlayer.PlayerName);
        Assert.Equal(Icon, viewModel.AwayPlayer.EndCapIconDataUri);
        Assert.Equal(afterThePicks, saves);

        // And the board still names them: dropping a roster entry is not dropping the players from the match.
        var onTheBoard = manager.GetStateSnapshot();
        Assert.Equal("Alice", onTheBoard.Player1.Name);
        Assert.Equal("Bob", onTheBoard.Player2.Name);
        Assert.Equal(Icon, onTheBoard.Player2.EndCapIcon);
    }

    [Fact]
    public void DeletingASavedPlayerPrunesTheirArtworkAndLeavesTheOtherPlayersAlone()
    {
        SeedRosterWithArtwork();
        Assert.Equal(new[] { "roster-alice-id.png", "roster-bob-id.png" }, IconFiles());
        var viewModel = BuildViewModel(new GameManager());

        viewModel.ForgetSavedPlayerCommand.Execute(Alice(viewModel));

        // The forgotten player's file goes with their entry: the save runs against the shortened roster, so
        // nothing is left in icons/ for a name the picker no longer offers.
        Assert.Equal(new[] { "roster-bob-id.png" }, IconFiles());

        // Bob's artwork is untouched, and the store the next launch builds still hands it back.
        var reloaded = new PlayerRosterStore(_root);
        var players = reloaded.Load().Players;
        Assert.Equal(new[] { "Bob" }, players.Select(player => player.Name).ToArray());
        Assert.Null(reloaded.LoadIcon("alice-id"));
        Assert.Equal(Icon, reloaded.LoadIcon("bob-id"));
    }

    [Fact]
    public void DeletingWithNothingPickedLeavesTheRosterAndThePicksAlone()
    {
        SeedRoster();
        var viewModel = BuildViewModel(new GameManager());
        viewModel.AwayPlayer!.SavedPlayer = Bob(viewModel);

        // The button sits beside the picker, so with no entry picked it is pressed with a null parameter.
        viewModel.ForgetSavedPlayerCommand.Execute(null);

        Assert.Equal(2, viewModel.SavedPlayers.Count);
        Assert.Equal(2, new PlayerRosterStore(_root).Load().Players.Count);

        // A press that had nothing to delete must not rebuild the list and take the other side's pick with it.
        Assert.Equal("bob-id", viewModel.AwayPlayer.SavedPlayer?.Id);
        Assert.Equal("Bob", viewModel.AwayPlayer.PlayerName);
    }

    private GameViewModel BuildViewModel(GameManager manager, Action? persist = null) =>
        new(manager, persist, overlaySession: null, new PlayerRosterStore(_root), dispatcher: null, owner: null,
            new MatchHistoryStore(_root), presetStore: new SetupPresetStore(_root));

    /// <summary>Two saved players on disk, as a second night of the same venue would leave them.</summary>
    private void SeedRoster()
    {
        var roster = new PlayerRoster();
        roster.Players.Add(new RosterEntry { Id = "alice-id", Name = "Alice", TeamName = "Blue Cuers", RaceToTarget = 7 });
        roster.Players.Add(new RosterEntry { Id = "bob-id", Name = "Bob", TeamName = "Red Rackers", RaceToTarget = 5 });
        Assert.True(new PlayerRosterStore(_root).TrySave(roster));
    }

    /// <summary><see cref="SeedRoster" />, plus the end-cap artwork both players had picked in the app.</summary>
    private void SeedRosterWithArtwork()
    {
        SeedRoster();
        var store = new PlayerRosterStore(_root);
        var roster = store.Load();
        store.SetIcon("alice-id", Icon);
        store.SetIcon("bob-id", Icon);
        Assert.True(store.TrySave(roster));
    }

    private string[] IconFiles() =>
        Directory.Exists(Path.Combine(_root, "icons"))
            ? Directory.GetFiles(Path.Combine(_root, "icons")).Select(Path.GetFileName).OfType<string>().OrderBy(n => n).ToArray()
            : Array.Empty<string>();

    private static SavedPlayerOption Alice(GameViewModel viewModel) =>
        viewModel.SavedPlayers.Single(option => option.Id == "alice-id");

    private static SavedPlayerOption Bob(GameViewModel viewModel) =>
        viewModel.SavedPlayers.Single(option => option.Id == "bob-id");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file still held open by the test's own store: the temp folder is the OS's to sweep.
        }
    }
}
