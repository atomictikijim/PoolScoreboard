using System.IO;
using System.Text.Json;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Exercises <see cref="MatchStateStore"/> against a throwaway folder: real files, no WPF, and nothing near the
/// operator's own <c>%AppData%</c>.
/// </summary>
public sealed class MatchStateStoreTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-match-tests", Guid.NewGuid().ToString("n"));

    private string MatchPath => Path.Combine(_root, "match.json");

    private string CorruptMatchPath => Path.Combine(_root, "match.corrupt.json");

    private string NewerMatchPath => Path.Combine(_root, "match.newer.json");

    private MatchStateStore Store => new(_root);

    [Fact]
    public void Load_ReturnsNullWhenNothingWasSaved()
    {
        Assert.Null(Store.Load());
    }

    [Fact]
    public void SaveThenLoad_KeepsTheMatch()
    {
        var match = new ResumableMatch
        {
            GameType = GameType.EightBall,
            RaceToMode = RaceToMode.Split,
            HomeScore = 3,
            AwayScore = 2,
            HomeIsCurrentShooter = false,
            HomeBallGroup = BallGroup.Solids,
            AwayBallGroup = BallGroup.Stripes,
            PocketedBalls = new List<int> { 1, 9 }
        };

        Assert.True(Store.TrySave(match));

        var loaded = Store.Load();
        Assert.NotNull(loaded);
        Assert.Equal(GameType.EightBall, loaded.GameType);
        Assert.Equal(RaceToMode.Split, loaded.RaceToMode);
        Assert.Equal(3, loaded.HomeScore);
        Assert.Equal(2, loaded.AwayScore);
        Assert.False(loaded.HomeIsCurrentShooter);
        Assert.Equal(BallGroup.Solids, loaded.HomeBallGroup);
        Assert.Equal(BallGroup.Stripes, loaded.AwayBallGroup);
        Assert.Equal(new[] { 1, 9 }, loaded.PocketedBalls);

        // The write goes through a temporary file, so a crash mid-save cannot truncate the previous snapshot.
        Assert.False(File.Exists(MatchPath + ".tmp"));
    }

    [Fact]
    public void TrySave_LeavesTheWholeSnapshotOnDisk_SoAFreshReadLoadsIt()
    {
        var match = new ResumableMatch
        {
            GameType = GameType.EightBall,
            RaceToMode = RaceToMode.Split,
            HomeScore = 4,
            AwayScore = 3,
            PocketedBalls = Enumerable.Range(1, 15).ToList()
        };

        Assert.True(Store.TrySave(match));

        // Read the published file through a handle of its own, with no sharing: what a machine that lost power
        // has to find is a name pointing at every byte the serializer produced, not at an empty or short file.
        var expected = JsonSerializer.Serialize(match, PersistenceJson.Options);
        using (var stream = new FileStream(MatchPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(expected), (int)stream.Length);

            using var reader = new StreamReader(stream);
            var reloaded = JsonSerializer.Deserialize<ResumableMatch>(reader.ReadToEnd(), PersistenceJson.Options);
            Assert.NotNull(reloaded);
            Assert.Equal(match.HomeScore, reloaded.HomeScore);
            Assert.Equal(match.PocketedBalls, reloaded.PocketedBalls);
        }

        Assert.NotNull(Store.Load());
        Assert.False(File.Exists(MatchPath + ".tmp"));
    }

    [Fact]
    public void SaveThenLoad_KeepsTheShotClockShape()
    {
        var deadline = new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.FromHours(-5));

        Assert.True(Store.TrySave(new ResumableMatch
        {
            HomeScore = 2,
            ShotClockEndsAt = deadline,
            HomeShotClockExtensionUsed = true
        }));
        var running = Store.Load()!;
        Assert.Equal(deadline, running.ShotClockEndsAt);
        Assert.False(running.ShotClockArmed);
        Assert.Null(running.ShotClockPausedRemaining);
        Assert.True(running.HomeShotClockExtensionUsed);
        Assert.False(running.AwayShotClockExtensionUsed);

        Assert.True(Store.TrySave(new ResumableMatch
        {
            HomeScore = 2,
            ShotClockPausedRemaining = TimeSpan.FromSeconds(17.5),
            AwayShotClockExtensionUsed = true
        }));
        var paused = Store.Load()!;
        Assert.Null(paused.ShotClockEndsAt);
        Assert.Equal(TimeSpan.FromSeconds(17.5), paused.ShotClockPausedRemaining);
        Assert.True(paused.AwayShotClockExtensionUsed);

        Assert.True(Store.TrySave(new ResumableMatch { HomeScore = 2, ShotClockArmed = true }));
        var armed = Store.Load()!;
        Assert.True(armed.ShotClockArmed);
        Assert.Null(armed.ShotClockEndsAt);
        Assert.Null(armed.ShotClockPausedRemaining);
    }

    [Fact]
    public void Delete_RemovesTheSavedMatch_AndIsSafeWhenThereIsNone()
    {
        Assert.True(Store.TrySave(new ResumableMatch { HomeScore = 1 }));

        Store.Delete();

        Assert.False(File.Exists(MatchPath));
        Assert.Null(Store.Load());

        Store.Delete();
    }

    [Fact]
    public void Load_KeepsAnUnreadableMatchAside()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(MatchPath, "{ not json");

        Assert.Null(Store.Load());

        Assert.False(File.Exists(MatchPath));
        Assert.Equal("{ not json", File.ReadAllText(CorruptMatchPath));
    }

    [Fact]
    public void Load_IgnoresAMatchWrittenByAnotherVersion_AndLeavesItInPlace()
    {
        Directory.CreateDirectory(_root);
        var future = new ResumableMatch { FileVersion = ResumableMatch.Version + 1, HomeScore = 5 };
        File.WriteAllText(MatchPath, JsonSerializer.Serialize(future, PersistenceJson.Options));

        Assert.Null(Store.Load());

        // Not moved aside: a newer build may be the one that can read it. A read alone never moves it.
        Assert.True(File.Exists(MatchPath));
        Assert.False(File.Exists(NewerMatchPath));
    }

    /// <summary>
    /// A refused file reads as no match at all, and the autosave then writes a fresh snapshot over it — so the file
    /// that was refused has to be kept, or a downgrade ends the match a newer build was in the middle of.
    /// </summary>
    [Fact]
    public void TrySave_KeepsAFutureMatchBeforeItSavesOverIt()
    {
        WriteFutureMatch();
        var store = Store;
        Assert.Null(store.Load());

        Assert.True(store.TrySave(new ResumableMatch { HomeScore = 1 }));

        var kept = ReadMatch(NewerMatchPath);
        Assert.Equal(ResumableMatch.Version + 1, kept.FileVersion);
        Assert.Equal(5, kept.HomeScore);
        Assert.Equal(1, store.Load()!.HomeScore);
    }

    /// <summary>
    /// The autosave writes straight from its timer without reading first, so the save that kept the file is what has
    /// to end the refusal — otherwise the next save moves this build's own snapshot onto the preserved copy.
    /// </summary>
    [Fact]
    public void TrySave_KeepsTheFutureMatchOnce_SoALaterSaveLeavesItAlone()
    {
        WriteFutureMatch();
        var store = Store;
        Assert.Null(store.Load());

        Assert.True(store.TrySave(new ResumableMatch { HomeScore = 1 }));
        Assert.True(store.TrySave(new ResumableMatch { HomeScore = 2 }));

        Assert.Equal(ResumableMatch.Version + 1, ReadMatch(NewerMatchPath).FileVersion);
        Assert.Equal(2, store.Load()!.HomeScore);
    }

    /// <summary>
    /// A refused snapshot that cannot be moved aside is not written over either. A folder where the preserved copy
    /// would go is what makes the move fail: a file held open would fail the write too and pass without the guard.
    /// </summary>
    [Fact]
    public void TrySave_WritesNothingWhenTheRefusedMatchCannotBeKept()
    {
        WriteFutureMatch();
        Directory.CreateDirectory(NewerMatchPath);

        var store = Store;
        Assert.Null(store.Load());

        Assert.False(store.TrySave(new ResumableMatch { HomeScore = 1 }));

        var still = ReadMatch(MatchPath);
        Assert.Equal(ResumableMatch.Version + 1, still.FileVersion);
        Assert.Equal(5, still.HomeScore);
    }

    /// <summary>
    /// The reset that clears the file at setup reaches a refused one too, because the state is at setup the whole time
    /// a refused snapshot is waiting to be resumed — and deleting it is the same loss the save would have been.
    /// </summary>
    [Fact]
    public void Delete_KeepsAFutureMatchRatherThanRemovingIt()
    {
        WriteFutureMatch();
        var store = Store;
        Assert.Null(store.Load());

        store.Delete();

        Assert.False(File.Exists(MatchPath));
        Assert.Equal(5, ReadMatch(NewerMatchPath).HomeScore);
        Assert.Null(Store.Load());
    }

    /// <summary>
    /// A read that finds a file this build can use ends the refusal, so the next save writes over that file rather
    /// than treating it as the one it could not read.
    /// </summary>
    [Fact]
    public void Load_EndsTheRefusalWhenTheFileBecomesOneThisBuildCanRead()
    {
        WriteFutureMatch();

        var store = Store;
        Assert.Null(store.Load());

        // The newer build replaced its own file with one this build understands.
        File.WriteAllText(MatchPath, JsonSerializer.Serialize(new ResumableMatch { HomeScore = 3 }, PersistenceJson.Options));
        Assert.NotNull(store.Load());

        Assert.True(store.TrySave(new ResumableMatch { HomeScore = 4 }));
        Assert.False(File.Exists(NewerMatchPath));
    }

    /// <summary>A snapshot as the next build would write it: a match this one must neither resume nor overwrite.</summary>
    private void WriteFutureMatch()
    {
        Directory.CreateDirectory(_root);
        var future = new ResumableMatch { FileVersion = ResumableMatch.Version + 1, HomeScore = 5, AwayScore = 4 };
        File.WriteAllText(MatchPath, JsonSerializer.Serialize(future, PersistenceJson.Options));
    }

    private static ResumableMatch ReadMatch(string path) =>
        JsonSerializer.Deserialize<ResumableMatch>(File.ReadAllText(path), PersistenceJson.Options)!;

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
