using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Core.Tests;

/// <summary>
/// What an import does with the two lists a backup carries: it adds, it never takes away. A rebuild restores a
/// season, but the evening played since the export was taken is still this machine's and must survive, which is why
/// both lists merge rather than replace and why "already here" has to be decided the same way the files decide it.
/// </summary>
public sealed class BackupMergeTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 21, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Merge_AddsTheMatchesTheArchiveDoesNotHold_AndNewestFirst()
    {
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "Bob", At.AddMinutes(20), "m1"));

        var added = archive.Merge(new[]
        {
            Record("Alice", "Bob", At.AddMinutes(20), "m1"),
            Record("Carol", "Dave", At.AddMinutes(5), "m2")
        });

        Assert.Equal(1, added);
        Assert.Equal(2, archive.Matches.Count);
        Assert.Equal("m1", archive.Matches[0].MatchId);
        Assert.Equal("m2", archive.Matches[1].MatchId);
    }

    /// <summary>
    /// A hand-made record has no id, and two unknown matches in one history beat a silently missing win: it is
    /// recognised by the time and both names it does have, and filed when those say it is not already here.
    /// </summary>
    [Fact]
    public void Merge_RecognisesARecordWithNoIdByItsTimeAndNames()
    {
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "Bob", At));

        Assert.Equal(0, archive.Merge(new[] { Record("alice", "BOB", At) }));
        Assert.Equal(1, archive.Merge(new[] { Record("Alice", "Bob", At.AddMinutes(1)) }));
    }

    [Fact]
    public void Merge_KeepsTheNewestAndDropsTheOldestAtTheCap()
    {
        var archive = new MatchArchive();
        for (var index = 0; index < MatchArchive.MaxRecords; index++)
            archive.Matches.Add(Record("Home", "Away", At.AddMinutes(index), $"held{index}"));

        var added = archive.Merge(new[]
        {
            Record("Newest", "Away", At.AddDays(1), "newest"),
            Record("Oldest", "Away", At.AddDays(-1), "oldest")
        });

        Assert.Equal(2, added);
        Assert.Equal(MatchArchive.MaxRecords, archive.Matches.Count);
        Assert.Equal("newest", archive.Matches[0].MatchId);
        Assert.DoesNotContain(archive.Matches, match => match.MatchId == "held0");
    }

    [Fact]
    public void Merge_ReturnsZeroForNoMatches_SoNoFileIsRewrittenForNothing()
    {
        var archive = new MatchArchive();

        Assert.Equal(0, archive.Merge(null));
        Assert.Equal(0, archive.Merge(Array.Empty<MatchRecord>()));
        Assert.Empty(archive.Matches);
    }

    [Fact]
    public void RosterMerge_AddsTheMissingNamesAtTheFrontInTheImportOrder()
    {
        var roster = new PlayerRoster();
        roster.Remember("Alice", "Team A", 7, "alice");

        var added = roster.Merge(new[]
        {
            new RosterEntry { Id = "bob", Name = "Bob", RaceToTarget = 5 },
            new RosterEntry { Id = "carol", Name = "Carol", TeamName = " Team C ", RaceToTarget = 9 },
            new RosterEntry { Id = "alice2", Name = "alice" }
        });

        Assert.Equal(2, added);
        Assert.Equal(new[] { "Bob", "Carol", "Alice" }, roster.Players.Select(player => player.Name));
        Assert.Equal("Team C", roster.Players[1].TeamName);
    }

    /// <summary>
    /// The player already on this machine keeps their entry and their artwork: the id is the key the icon file is
    /// named after, so taking the import's id would leave the saved icon behind with nothing pointing at it.
    /// </summary>
    [Fact]
    public void RosterMerge_LeavesTheEntryAlreadyHereUntouched()
    {
        var roster = new PlayerRoster();
        roster.Remember("Alice", string.Empty, 7, "local-alice");

        var added = roster.Merge(new[] { new RosterEntry { Id = "other-alice", Name = "ALICE", TeamName = "Other" } });

        Assert.Equal(0, added);
        var entry = Assert.Single(roster.Players);
        Assert.Equal("local-alice", entry.Id);
        Assert.Equal(string.Empty, entry.TeamName);
    }

    [Fact]
    public void RosterMerge_DropsWhatCannotNameAPlayer_AndStopsAtTheCap()
    {
        var roster = new PlayerRoster();

        Assert.Equal(0, roster.Merge(new[]
        {
            new RosterEntry { Id = "a", Name = "  " },
            new RosterEntry { Id = " ", Name = "Bob" }
        }));

        var many = Enumerable.Range(0, PlayerRoster.MaxEntries + 10)
            .Select(index => new RosterEntry { Id = $"p{index}", Name = $"Player {index}" })
            .ToList();

        Assert.Equal(PlayerRoster.MaxEntries + 10, roster.Merge(many));
        Assert.Equal(PlayerRoster.MaxEntries, roster.Players.Count);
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
