using System.IO;
using System.Text.Json;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Exercises <see cref="MatchHistoryStore"/> against a throwaway folder: real files, no WPF, and nothing near the
/// operator's own <c>%AppData%</c>.
/// </summary>
public sealed class MatchHistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset CompletedAt = new(2026, 11, 27, 21, 30, 0, TimeSpan.FromHours(1));

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-history-tests", Guid.NewGuid().ToString("n"));

    private string HistoryPath => Path.Combine(_root, "history.json");

    private string CorruptHistoryPath => Path.Combine(_root, "history.corrupt.json");

    private string NewerHistoryPath => Path.Combine(_root, "history.newer.json");

    private MatchHistoryStore Store => new(_root);

    [Fact]
    public void Load_ReturnsAnEmptyHistoryWhenNothingWasPlayed()
    {
        var archive = Store.Load();

        Assert.Empty(archive.Matches);
        Assert.False(File.Exists(HistoryPath));
    }

    [Fact]
    public void TryArchive_WritesTheFinishedMatch()
    {
        var record = Store.TryArchive(FinishedState(), CompletedAt);

        Assert.NotNull(record);
        Assert.True(File.Exists(HistoryPath));

        var loaded = Store.Load();
        var saved = Assert.Single(loaded.Matches);
        Assert.Equal("Home", saved.HomeName);
        Assert.Equal("Away", saved.AwayName);
        Assert.Equal(2, saved.HomeScore);
        Assert.Equal(0, saved.AwayScore);
        Assert.True(saved.HomeWon);
        Assert.Equal(CompletedAt, saved.CompletedAt);

        // The write goes through a temporary file, so a crash mid-save cannot truncate the previous history.
        Assert.False(File.Exists(HistoryPath + ".tmp"));
    }

    [Fact]
    public void TryArchive_KeepsEarlierMatches_NewestFirst()
    {
        Store.TryArchive(FinishedState(homeWins: true), CompletedAt);
        Store.TryArchive(FinishedState(homeWins: false), CompletedAt.AddMinutes(30));

        var loaded = Store.Load();

        Assert.Equal(2, loaded.Matches.Count);
        Assert.False(loaded.Matches[0].HomeWon);
        Assert.True(loaded.Matches[1].HomeWon);
    }

    [Fact]
    public void TryArchive_WritesNothingWhileTheMatchIsStillBeingPlayed()
    {
        var manager = new GameManager();
        manager.SetPlayerDetails(isHome: true, "Home", "", 3, null);
        manager.SetPlayerDetails(isHome: false, "Away", "", 3, null);
        manager.InitializeGame(GameType.TenBall, RaceToMode.Single);
        manager.AddPoint(isPlayer1: true);

        Assert.Null(Store.TryArchive(manager.GetStateSnapshot(), CompletedAt));

        // Nothing to record must not leave an empty history behind for the next read to trust.
        Assert.False(File.Exists(HistoryPath));
        Assert.Empty(Store.Load().Matches);
    }

    [Fact]
    public void TryArchive_LeavesTheWholeHistoryOnDisk_SoAFreshReadLoadsIt()
    {
        Assert.NotNull(Store.TryArchive(FinishedState(), CompletedAt));

        // Read the published file through a handle of its own, with no sharing: what a machine that lost power
        // has to find is a name pointing at every byte the serializer produced, not at an empty or short file.
        var expected = JsonSerializer.Serialize(Store.Load(), PersistenceJson.Options);
        using (var stream = new FileStream(HistoryPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(expected), (int)stream.Length);

            using var reader = new StreamReader(stream);
            var reloaded = JsonSerializer.Deserialize<MatchArchive>(reader.ReadToEnd(), PersistenceJson.Options);
            Assert.NotNull(reloaded);
            Assert.Single(reloaded.Matches);
        }
    }

    [Fact]
    public void TryArchive_DropsTheOldestMatchOnceTheHistoryIsFull()
    {
        var full = new MatchArchive
        {
            Matches = Enumerable
                .Range(0, MatchArchive.MaxRecords)
                .Select(index => new MatchRecord { HomeName = $"Old {index}" })
                .ToList()
        };
        Assert.True(Store.TrySave(full));

        var record = Store.TryArchive(FinishedState(), CompletedAt);

        Assert.NotNull(record);
        var loaded = Store.Load();
        Assert.Equal(MatchArchive.MaxRecords, loaded.Matches.Count);
        Assert.Equal("Home", loaded.Matches[0].HomeName);
        Assert.DoesNotContain(loaded.Matches, match => match.HomeName == $"Old {MatchArchive.MaxRecords - 1}");
    }

    [Fact]
    public void Load_KeepsAnUnreadableHistoryAside()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(HistoryPath, "{ not json");

        Assert.Empty(Store.Load().Matches);

        Assert.False(File.Exists(HistoryPath));
        Assert.Equal("{ not json", File.ReadAllText(CorruptHistoryPath));
    }

    [Fact]
    public void Load_IgnoresAHistoryWrittenByAnotherVersion_AndLeavesItInPlace()
    {
        Directory.CreateDirectory(_root);
        var future = new MatchArchive { FileVersion = MatchArchive.Version + 1 };
        future.Matches.Add(new MatchRecord { HomeName = "Home" });
        File.WriteAllText(HistoryPath, JsonSerializer.Serialize(future, PersistenceJson.Options));

        Assert.Empty(Store.Load().Matches);

        // Not moved aside: a newer build may be the one that can read it. Reading alone never moves it.
        Assert.True(File.Exists(HistoryPath));
        Assert.False(File.Exists(NewerHistoryPath));
    }

    /// <summary>
    /// A refused file reads as an empty archive, and an empty archive is what the next save writes — so the file
    /// that was refused has to be kept, or the first match filed after a downgrade deletes the season.
    /// </summary>
    [Fact]
    public void TryArchive_KeepsAFutureHistoryBeforeItSavesOverIt()
    {
        WriteFutureHistory();

        Assert.NotNull(Store.TryArchive(FinishedState(), CompletedAt));

        // Whole, under its own name, with the version that refused it still on it.
        var kept = Read(NewerHistoryPath);
        Assert.Equal(MatchArchive.Version + 1, kept.FileVersion);
        Assert.Equal(new[] { "Alice", "Bob" }, kept.Matches.Select(match => match.HomeName));

        // And what history.json holds now is this build's own: the one match it just filed.
        Assert.Equal("Home", Assert.Single(Store.Load().Matches).HomeName);
    }

    /// <summary>
    /// The preserved copy is not taken by the save after it: that save reads a history this build wrote, so there
    /// is nothing to refuse — and a refusal left standing would move this build's own file onto the kept one.
    /// </summary>
    [Fact]
    public void TryArchive_KeepsTheFutureHistoryOnce_SoALaterSaveLeavesItAlone()
    {
        WriteFutureHistory();

        // One store, the way the app holds one: the save that kept the file has to end the refusal, or the next
        // save moves this build's own history onto the preserved copy.
        var store = Store;
        Assert.NotNull(store.TryArchive(FinishedState(homeWins: true), CompletedAt));
        Assert.NotNull(store.TryArchive(FinishedState(homeWins: false), CompletedAt.AddMinutes(5)));

        Assert.Equal(MatchArchive.Version + 1, Read(NewerHistoryPath).FileVersion);
        Assert.Equal(2, store.Load().Matches.Count);
    }

    /// <summary>
    /// A refused history that cannot be moved aside is not written over either: the match is not filed, and the file
    /// stays exactly where the newer build left it. A folder where the preserved copy would go is what makes the move
    /// fail here — a file held open would fail the write as well, which would pass without the guard.
    /// </summary>
    [Fact]
    public void TryArchive_WritesNothingWhenTheRefusedHistoryCannotBeKept()
    {
        WriteFutureHistory();
        Directory.CreateDirectory(NewerHistoryPath);

        Assert.Null(Store.TryArchive(FinishedState(), CompletedAt));

        // Still the newer history, whole, and still the two matches it held.
        var still = Read(HistoryPath);
        Assert.Equal(MatchArchive.Version + 1, still.FileVersion);
        Assert.Equal(2, still.Matches.Count);
    }

    [Fact]
    public void TryArchive_DoesNotRecordTheSameMatchTwice()
    {
        var state = FinishedState();

        Assert.NotNull(Store.TryArchive(state, CompletedAt));

        // The winner stays in state, so a later change (or a relaunch that restores the match) arrives with it.
        Assert.Null(Store.TryArchive(state, CompletedAt.AddMinutes(2)));
        Assert.Single(Store.Load().Matches);

        // The rule is on the file, not in the caller's memory: a fresh store sees the same one record.
        Assert.Single(new MatchHistoryStore(_root).Load().Matches);
    }

    [Fact]
    public void TryDelete_RemovesThatMatchAndKeepsTheRest()
    {
        var newest = Store.TryArchive(FinishedState(homeWins: true), CompletedAt);
        Store.TryArchive(FinishedState(homeWins: false), CompletedAt.AddMinutes(10));

        Assert.True(Store.TryDelete(newest!.MatchId));

        var kept = Assert.Single(Store.Load().Matches);
        Assert.False(kept.HomeWon);

        // A fresh instance reads the removal back: it is on the file, not just in the caller.
        Assert.Single(new MatchHistoryStore(_root).Load().Matches);
    }

    [Fact]
    public void TryDelete_ReportsFalseForAMatchItDoesNotHold()
    {
        Store.TryArchive(FinishedState(), CompletedAt);

        Assert.False(Store.TryDelete("not-a-match"));
        Assert.False(Store.TryDelete(null));
        Assert.False(Store.TryDelete(string.Empty));
        Assert.Single(Store.Load().Matches);
    }

    [Fact]
    public void TryDelete_OnAnEmptyFolder_LeavesNoFile()
    {
        // Nothing to remove means nothing to write: a History window opened before any match was saved should not
        // create the file just because the store was asked.
        Assert.False(Store.TryDelete("not-a-match"));
        Assert.False(File.Exists(Path.Combine(_root, "history.json")));
    }

    /// <summary>A real 8-ball match played to its target, so the state carries a winner the way the app's does.</summary>
    /// <summary>
    /// The start is written with the rest of the record, so a length read back after a restart is the length the match
    /// was played at — not a number that only existed in the process that saved it.
    /// </summary>
    [Fact]
    public void TryArchive_KeepsTheMatchesLength()
    {
        var state = FinishedState();
        state.MatchStartedAt = CompletedAt.AddMinutes(-47);

        Assert.NotNull(Store.TryArchive(state, CompletedAt));

        var saved = Assert.Single(Store.Load().Matches);
        Assert.Equal(CompletedAt.AddMinutes(-47), saved.StartedAt);
        Assert.Equal(TimeSpan.FromMinutes(47), saved.Duration);
    }

    /// <summary>
    /// A history written before matches carried a start still loads, and its matches read as unknown length rather
    /// than as zero-minute games. This is why the field is additive instead of a version bump: a bumped file would be
    /// refused here, and the next save would overwrite the matches it could not read.
    /// </summary>
    [Fact]
    public void AHistoryWrittenBeforeMatchesHadALength_StillLoads()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(HistoryPath, """
            {
              "fileVersion": 1,
              "matches": [
                {
                  "matchId": "old-one",
                  "completedAt": "2026-11-27T21:30:00+01:00",
                  "homeName": "Alice",
                  "awayName": "Bob",
                  "homeWon": true
                }
              ]
            }
            """);

        var archive = Store.Load();

        var saved = Assert.Single(archive.Matches);
        Assert.Equal("Alice", saved.HomeName);
        Assert.Null(saved.StartedAt);
        Assert.Null(saved.Duration);
        Assert.Equal(0, archive.TimedMatches);
        Assert.Equal(TimeSpan.Zero, archive.TotalDuration);
    }

    /// <summary>A history as the next build would write it: two matches this one must not read or overwrite.</summary>
    private void WriteFutureHistory()
    {
        Directory.CreateDirectory(_root);
        var future = new MatchArchive { FileVersion = MatchArchive.Version + 1 };
        future.Matches.Add(new MatchRecord { HomeName = "Alice" });
        future.Matches.Add(new MatchRecord { HomeName = "Bob" });
        File.WriteAllText(HistoryPath, JsonSerializer.Serialize(future, PersistenceJson.Options));
    }

    private static MatchArchive Read(string path) =>
        JsonSerializer.Deserialize<MatchArchive>(File.ReadAllText(path), PersistenceJson.Options)!;

    private static GameState FinishedState(bool homeWins = true)
    {
        var manager = new GameManager();
        manager.SetPlayerDetails(isHome: true, "Home", "Team H", 2, null);
        manager.SetPlayerDetails(isHome: false, "Away", "Team A", 2, null);
        manager.InitializeGame(GameType.EightBall, RaceToMode.Split);

        while (manager.GetStateSnapshot().Winner is null)
            manager.AddPoint(isPlayer1: homeWins);

        return manager.GetStateSnapshot();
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
}
