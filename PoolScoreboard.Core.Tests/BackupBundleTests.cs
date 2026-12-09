using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Core.Tests;

/// <summary>
/// The file a backup is: what it holds, how much of each list fits, and what an import reads back out of it.
/// The rules live in Core so they are asked here; the Controller only owns the disk and the two dialogs.
/// </summary>
public sealed class BackupBundleTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 21, 30, 0, TimeSpan.FromHours(1));

    private static readonly string HomeIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 1, 2, 3 });
    private static readonly string AwayIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 4, 5, 6 });
    private static readonly string AliceIcon = EndCapIconData.ToDataUri("image/png", new byte[] { 7, 8, 9 });

    [Fact]
    public void Capture_HoldsTheLookThePlayersWithTheirArtworkAndTheMatches()
    {
        var profile = new OperatorProfile
        {
            OverlayPort = 52000,
            HomePlayer = new PlayerProfile { Name = "Alice", TeamName = "Team A", RaceToTarget = 7 }
        };
        var players = new List<RosterEntry>
        {
            new() { Id = "alice", Name = "Alice", TeamName = "Team A", RaceToTarget = 7 }
        };
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "Bob", At));

        var bundle = BackupBundle.Capture(profile, HomeIcon, AwayIcon, players, _ => AliceIcon, archive, At);

        Assert.Equal(BackupBundle.Version, bundle.FileVersion);
        Assert.True(bundle.IsFromThisVersion);
        Assert.True(bundle.HasAnything);
        Assert.Equal(At, bundle.WrittenAt);
        Assert.Same(profile, bundle.Profile);
        Assert.Equal(HomeIcon, bundle.HomeIcon);
        Assert.Equal(AwayIcon, bundle.AwayIcon);
        Assert.Equal("alice", Assert.Single(bundle.Players).Id);
        Assert.Equal(AliceIcon, bundle.Players[0].Icon);
        Assert.Equal("Alice", Assert.Single(bundle.Matches).HomeName);
    }

    /// <summary>
    /// The caps are the files' own — 200 matches and 100 players — so a backup is never bigger than the folder it was
    /// taken from, and the newest of each list is what survives.
    /// </summary>
    [Fact]
    public void Capture_StopsAtTheCapsTheFilesThemselvesUse()
    {
        var players = Enumerable.Range(0, PlayerRoster.MaxEntries + 20)
            .Select(index => new RosterEntry { Id = $"p{index}", Name = $"Player {index}" })
            .ToList();
        var archive = new MatchArchive();
        for (var index = 0; index < MatchArchive.MaxRecords + 50; index++)
            archive.Matches.Add(Record("Home", "Away", At.AddMinutes(index), matchId: $"m{index}"));

        var bundle = BackupBundle.Capture(null, null, null, players, _ => null, archive, At);

        Assert.Equal(PlayerRoster.MaxEntries, bundle.Players.Count);
        Assert.Equal("p0", bundle.Players[0].Id);
        Assert.Equal(MatchArchive.MaxRecords, bundle.Matches.Count);
        Assert.Equal("m0", bundle.Matches[0].MatchId);
    }

    [Fact]
    public void ReadRoster_DropsTheEntriesThatCannotNameAPlayerAndTrimsTheRest()
    {
        var bundle = new BackupBundle();
        bundle.Players.Add(new BackupPlayer { Id = "a", Name = "  Alice  ", TeamName = " Team A " });
        bundle.Players.Add(new BackupPlayer { Id = "b", Name = "   " });
        bundle.Players.Add(new BackupPlayer { Id = "  ", Name = "Bob" });

        var roster = bundle.ReadRoster();

        var entry = Assert.Single(roster.Players);
        Assert.Equal("a", entry.Id);
        Assert.Equal("Alice", entry.Name);
        Assert.Equal("Team A", entry.TeamName);
    }

    [Fact]
    public void ReadRoster_StopsAtTheRostersOwnCap()
    {
        var bundle = new BackupBundle();
        for (var index = 0; index < PlayerRoster.MaxEntries + 5; index++)
            bundle.Players.Add(new BackupPlayer { Id = $"p{index}", Name = $"Player {index}" });

        Assert.Equal(PlayerRoster.MaxEntries, bundle.ReadRoster().Players.Count);
    }

    /// <summary>
    /// A backup's matches become this build's archive shape rather than the file's, so what an import writes is a
    /// file this build can read on its next launch.
    /// </summary>
    [Fact]
    public void ReadArchive_IsThisBuildsVersionAndKeepsTheOrder()
    {
        var bundle = new BackupBundle();
        bundle.Matches.Add(Record("Newer", "Other", At.AddMinutes(10)));
        bundle.Matches.Add(Record("Older", "Other", At));

        var archive = bundle.ReadArchive();

        Assert.Equal(MatchArchive.Version, archive.FileVersion);
        Assert.Equal("Newer", archive.Matches[0].HomeName);
        Assert.Equal("Older", archive.Matches[1].HomeName);
    }

    [Fact]
    public void AnEmptyBundleSaysSo_AndOneFromAnotherVersionIsNotThisBuilds()
    {
        var empty = new BackupBundle();

        Assert.False(empty.HasAnything);
        Assert.Equal("nothing", empty.Summary());
        Assert.True(empty.IsFromThisVersion);

        var newer = new BackupBundle { FileVersion = BackupBundle.Version + 1 };

        Assert.False(newer.IsFromThisVersion);
    }

    /// <summary>The sentence the import's status line uses, built from the same three lists it counts.</summary>
    [Fact]
    public void Summary_NamesWhatTheFileHolds()
    {
        var bundle = new BackupBundle { Profile = new OperatorProfile() };
        Assert.Equal("the look", bundle.Summary());

        bundle.Players.Add(new BackupPlayer { Id = "a", Name = "Alice" });
        Assert.Equal("the look and 1 saved player", bundle.Summary());

        bundle.Matches.Add(Record("Alice", "Bob", At));
        Assert.Equal("the look, 1 saved player and 1 match", bundle.Summary());

        bundle.Players.Add(new BackupPlayer { Id = "b", Name = "Bob" });
        bundle.Matches.Add(Record("Bob", "Alice", At.AddMinutes(5)));
        Assert.Equal("the look, 2 saved players and 2 matches", bundle.Summary());

        var historyOnly = new BackupBundle();
        historyOnly.Matches.Add(Record("Alice", "Bob", At));
        Assert.Equal("1 match", historyOnly.Summary());
    }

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
}
