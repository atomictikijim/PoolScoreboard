using System.IO;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// An export and an import, over the three files that hold what the operator has built up: <c>settings.json</c> with
/// both sides' artwork, <c>roster.json</c> with one icon per player, and <c>history.json</c>. Everything here runs in
/// throwaway folders, so no run touches the folder this project must never touch.
/// <para>
/// The facts are about what survives the trip and what an import does to a folder that already holds something: a
/// rebuild must come back with the look, the saved players and their artwork and the season, and an import must not
/// take away the evening played after the export was taken.
/// </para>
/// </summary>
public sealed class BackupServiceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 21, 30, 0, TimeSpan.FromHours(1));

    private static readonly string HomeIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 1, 2, 3 });
    private static readonly string AwayIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 4, 5, 6 });
    private static readonly string AliceIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 7, 8, 9 });

    [Fact]
    public void AFolderRestoredFromTheFileHasTheLookThePlayersTheirArtworkAndTheMatchesBack()
    {
        using var source = new TempFolder();
        using var target = new TempFolder();

        var profile = Look();
        var roster = new PlayerRoster();
        var alice = roster.Remember("Alice", "Team A", 7, "alice")!;
        roster.Remember("Bob", string.Empty, 5, "bob");

        var rosterStore = new PlayerRosterStore(source.Path);
        rosterStore.SetIcon(alice.Id, AliceIcon);
        Assert.True(rosterStore.TrySave(roster));

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "Bob", At));
        Assert.True(new MatchHistoryStore(source.Path).TrySave(archive));

        var backup = Path.Combine(source.Path, "out", "backup.json");
        Assert.True(
            new BackupService(source.Path).TryExport(new BackupLook(profile, HomeIcon, AwayIcon), backup, out var exported),
            exported);
        Assert.Contains("the look", exported);
        Assert.Contains("2 saved players", exported);
        Assert.Contains("1 match", exported);

        var restored = new BackupService(target.Path).TryImport(backup, out var status);

        Assert.NotNull(restored);
        Assert.Equal(2, restored!.PlayersAdded);
        Assert.Equal(1, restored.MatchesAdded);
        Assert.Contains("2 new saved players", status);
        Assert.Contains("1 new match", status);

        // Read the restored folder back with fresh stores, which is what the next launch does.
        var settings = new OperatorSettingsStore(target.Path).Load();
        Assert.NotNull(settings);
        Assert.Equal(52100, settings!.Profile.OverlayPort);
        Assert.Equal("Alice", settings.Profile.HomePlayer.Name);
        Assert.Equal("Team A", settings.Profile.HomePlayer.TeamName);
        Assert.Equal(7, settings.Profile.HomePlayer.RaceToTarget);
        Assert.Equal(HomeIcon, settings.HomeIconDataUri);
        Assert.Equal(AwayIcon, settings.AwayIconDataUri);

        var restoredRoster = new PlayerRosterStore(target.Path);
        var players = restoredRoster.Load();
        Assert.Equal(2, players.Players.Count);
        var restoredAlice = players.Players.Single(player => player.Name == "Alice");
        Assert.Equal(AliceIcon, restoredRoster.LoadIcon(restoredAlice.Id));

        var restoredHistory = new MatchHistoryStore(target.Path).Load();
        Assert.Equal("Alice", Assert.Single(restoredHistory.Matches).HomeName);
    }

    /// <summary>
    /// An import adds, so a match and a player recorded after the export was taken are still there afterwards — and
    /// the player already on this machine keeps the id its artwork is filed under.
    /// </summary>
    [Fact]
    public void AnImportKeepsTheMatchAndThePlayerThisFolderAlreadyHolds()
    {
        using var source = new TempFolder();
        using var target = new TempFolder();

        var backup = Path.Combine(source.Path, "backup.json");
        Assert.True(
            new BackupService(source.Path).TryExport(new BackupLook(Look(), null, null), backup, out _),
            "the export did not write");

        // The backup's own player is added by hand and then exported, so the same file holds one player and one match.
        var sourceRoster = new PlayerRoster();
        sourceRoster.Remember("Alice", string.Empty, 5, "alice-backup");
        Assert.True(new PlayerRosterStore(source.Path).TrySave(sourceRoster));
        var sourceHistory = new MatchArchive();
        sourceHistory.Matches.Add(Record("Alice", "Bob", At));
        Assert.True(new MatchHistoryStore(source.Path).TrySave(sourceHistory));
        Assert.True(
            new BackupService(source.Path).TryExport(new BackupLook(Look(), null, null), backup, out _),
            "the second export did not write");

        // What this machine has since the export: Alice under its own id, and a later match.
        var localRoster = new PlayerRoster();
        localRoster.Remember("Alice", "Local Team", 9, "alice-local");
        Assert.True(new PlayerRosterStore(target.Path).TrySave(localRoster));
        var localHistory = new MatchArchive();
        localHistory.Matches.Add(Record("Alice", "Carol", At.AddDays(1), "since-the-export"));
        Assert.True(new MatchHistoryStore(target.Path).TrySave(localHistory));

        var restored = new BackupService(target.Path).TryImport(backup, out var status);

        Assert.NotNull(restored);
        Assert.Equal(0, restored!.PlayersAdded);
        Assert.Equal(1, restored.MatchesAdded);
        Assert.Contains("1 new match", status);

        var rosterAfter = new PlayerRosterStore(target.Path).Load();
        var alice = Assert.Single(rosterAfter.Players);
        Assert.Equal("alice-local", alice.Id);
        Assert.Equal("Local Team", alice.TeamName);

        var historyAfter = new MatchHistoryStore(target.Path).Load();
        Assert.Equal(2, historyAfter.Matches.Count);
        Assert.Equal("since-the-export", historyAfter.Matches[0].MatchId);
    }

    /// <summary>
    /// The second import of one file puts the look back again — it is one choice, so it is written again — and adds
    /// no player and no match, which is what says the merge decided it by the same rules the files do.
    /// </summary>
    [Fact]
    public void ImportingTheSameFileTwiceAddsNoPlayersOrMatches()
    {
        using var source = new TempFolder();
        using var target = new TempFolder();

        var roster = new PlayerRoster();
        roster.Remember("Alice", string.Empty, 5, "alice");
        Assert.True(new PlayerRosterStore(source.Path).TrySave(roster));
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "Bob", At, "one-match"));
        Assert.True(new MatchHistoryStore(source.Path).TrySave(archive));

        var backup = Path.Combine(source.Path, "backup.json");
        Assert.True(new BackupService(source.Path).TryExport(new BackupLook(Look(), null, null), backup, out _));

        var service = new BackupService(target.Path);
        Assert.NotNull(service.TryImport(backup, out _));
        var second = service.TryImport(backup, out var status);

        Assert.NotNull(second);
        Assert.Equal(0, second!.PlayersAdded);
        Assert.Equal(0, second.MatchesAdded);
        Assert.Contains("Imported the look", status);
    }

    [Fact]
    public void ABackupFromAnotherVersionIsRefusedAndNothingIsWritten()
    {
        using var target = new TempFolder();
        var backup = Path.Combine(target.Path, "from-the-future.json");
        File.WriteAllText(backup, $$"""{ "fileVersion": {{BackupBundle.Version + 1}}, "profile": { "overlayPort": 52001 } }""");

        var restored = new BackupService(target.Path).TryImport(backup, out var status);

        Assert.Null(restored);
        Assert.Contains("version 2", status);
        Assert.False(File.Exists(Path.Combine(target.Path, "settings.json")));
        Assert.False(File.Exists(Path.Combine(target.Path, "roster.json")));
        Assert.False(File.Exists(Path.Combine(target.Path, "history.json")));
    }

    [Fact]
    public void AFileThatIsNotABackupIsRefusedAndNothingIsWritten()
    {
        using var target = new TempFolder();
        var notABackup = Path.Combine(target.Path, "notes.json");
        File.WriteAllText(notABackup, "this is not a backup");

        Assert.Null(new BackupService(target.Path).TryImport(notABackup, out var status));
        Assert.Contains("not a backup", status);
        Assert.False(File.Exists(Path.Combine(target.Path, "settings.json")));

        var missing = Path.Combine(target.Path, "gone.json");
        Assert.Null(new BackupService(target.Path).TryImport(missing, out var missingStatus));
        Assert.Contains("no file", missingStatus);
    }

    [Fact]
    public void ABackupThatHoldsNothingIsRefusedWithItsOwnAnswer()
    {
        using var target = new TempFolder();
        var empty = Path.Combine(target.Path, "empty.json");
        File.WriteAllText(empty, $$"""{ "fileVersion": {{BackupBundle.Version}} }""");

        Assert.Null(new BackupService(target.Path).TryImport(empty, out var status));
        Assert.Contains("holds no look", status);
    }

    /// <summary>The name the save dialog offers is the day it was taken, so a second export is visibly a second file.</summary>
    [Fact]
    public void TheOfferedFileNameIsTheDayItWasTaken()
    {
        Assert.Equal(
            "poolscoreboard-backup-2026-12-09.json",
            BackupStore.SuggestFileName(new DateTimeOffset(2026, 12, 9, 23, 50, 0, TimeSpan.FromHours(1))));
    }

    private static OperatorProfile Look() => new()
    {
        OverlayPort = 52100,
        HomePlayer = new PlayerProfile { Name = "Alice", TeamName = "Team A", RaceToTarget = 7 },
        AwayPlayer = new PlayerProfile { Name = "Bob", TeamName = "Team B", RaceToTarget = 5 }
    };

    private static MatchRecord Record(string home, string away, DateTimeOffset completedAt, string matchId = "") => new()
    {
        MatchId = matchId,
        CompletedAt = completedAt,
        GameType = GameType.EightBall,
        RaceToMode = RaceToMode.Single,
        HomeName = home,
        AwayName = away,
        HomeRaceTo = 5,
        AwayRaceTo = 5
    };

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "poolscoreboard-backup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // A leftover folder under the system temp folder is not worth failing a passing test over.
            }
        }
    }
}
