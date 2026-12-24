using System.IO;
using System.Text;
using System.Text.Json;
using PoolScoreboard.Controller.Diagnostics;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Exercises <see cref="OperatorSettingsStore"/> against a throwaway folder: real files, no WPF. The
/// store takes its root folder as a constructor argument, so nothing here touches the operator's own
/// <c>%AppData%</c> settings.
/// </summary>
public sealed class OperatorSettingsStoreTests : IDisposable
{
    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x11, 0x22 };

    private static readonly byte[] SvgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");

    /// <summary>The artwork a file from another version names, distinct from anything this build writes.</summary>
    private static readonly byte[] FuturePngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0xAA, 0xBB };

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-store-tests", Guid.NewGuid().ToString("n"));

    private string SettingsPath => Path.Combine(_root, "settings.json");

    private string IconsFolder => Path.Combine(_root, "icons");

    private string CorruptSettingsPath => Path.Combine(_root, "settings.corrupt.json");

    private string NewerSettingsPath => Path.Combine(_root, "settings.newer.json");

    private string NewerIconsFolder => Path.Combine(_root, "settings.newer.icons");

    private OperatorSettingsStore Store => new(_root);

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

    private static OperatorProfile Profile() => new()
    {
        ColorTheme = new ColorTheme
        {
            HomeBackground = "#123456",
            AwayBackground = "#654321",
            HomeAccent = "#abcdef",
            AwayAccent = "#fedcba",
            HomeText = "#ffffff",
            AwayText = "#111111",
            CenterBackground = "#400000",
            CenterText = "#ffddaa",
            HomeLight = "#ffb066",
            AwayLight = "#66b0ff"
        },
        ScoreboardStyle = new ScoreboardStyle
        {
            CornerRoundness = 30,
            GradientAngleDegrees = 315,
            GradientDepthPercent = 20,
            OverallScale = 130,
            GlossyFinish = false,
            EndCapStyle = EndCapStyle.Hidden,
            ShooterIndicatorStyle = ShooterIndicatorStyle.Both
        },
        Visibility = new ScoreboardVisibility
        {
            ScoreBarVisible = false,
            BallTrackerVisible = true,
            WinnerBannerVisible = false
        },
        HomePlayer = new PlayerProfile { Name = "Alice", TeamName = "Blue Cuers", RaceToTarget = 7 },
        AwayPlayer = new PlayerProfile { Name = "Bob", TeamName = "Red Rackers", RaceToTarget = 5 }
    };

    private static string DataUri(string mime, byte[] bytes) => EndCapIconData.ToDataUri(mime, bytes);

    private JsonElement Json() => JsonDocument.Parse(File.ReadAllText(SettingsPath)).RootElement;

    private static JsonElement Json(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement;

    private int Version(string path) => Json(path).GetProperty("version").GetInt32();

    /// <summary>A settings file as the next build would write it: a profile, and artwork, this one must not rewrite.</summary>
    private void WriteFutureSettings()
    {
        Directory.CreateDirectory(IconsFolder);
        File.WriteAllBytes(Path.Combine(IconsFolder, "home.png"), FuturePngBytes);
        File.WriteAllText(
            SettingsPath,
            "{\"version\":2,\"profile\":{\"homePlayer\":{\"name\":\"From a newer build\"}}," +
            "\"homeIcon\":{\"file\":\"home.png\",\"mime\":\"image/png\"}}");
    }

    private string[] IconFiles(string side) =>
        Directory.Exists(IconsFolder)
            ? Directory.GetFiles(IconsFolder, side + ".*").Select(Path.GetFileName).OfType<string>().ToArray()
            : Array.Empty<string>();

    [Fact]
    public void SaveThenLoad_RoundTripsSettingsAndBothIcons()
    {
        var profile = Profile();
        var homeIcon = DataUri("image/png", PngBytes);
        var awayIcon = DataUri("image/svg+xml", SvgBytes);

        Store.Save(profile, homeIcon, awayIcon);

        var loaded = Store.Load();
        Assert.NotNull(loaded);

        var restored = loaded!.Profile;
        Assert.Equal("#123456", restored.ColorTheme.HomeBackground);
        Assert.Equal("#654321", restored.ColorTheme.AwayBackground);
        Assert.Equal("#abcdef", restored.ColorTheme.HomeAccent);
        Assert.Equal("#fedcba", restored.ColorTheme.AwayAccent);
        Assert.Equal("#ffffff", restored.ColorTheme.HomeText);
        Assert.Equal("#111111", restored.ColorTheme.AwayText);
        Assert.Equal("#400000", restored.ColorTheme.CenterBackground);
        Assert.Equal("#ffddaa", restored.ColorTheme.CenterText);
        Assert.Equal("#ffb066", restored.ColorTheme.HomeLight);
        Assert.Equal("#66b0ff", restored.ColorTheme.AwayLight);

        Assert.Equal(30, restored.ScoreboardStyle.CornerRoundness);
        Assert.Equal(315, restored.ScoreboardStyle.GradientAngleDegrees);
        Assert.Equal(20, restored.ScoreboardStyle.GradientDepthPercent);
        Assert.Equal(130, restored.ScoreboardStyle.OverallScale);
        Assert.False(restored.ScoreboardStyle.GlossyFinish);
        Assert.Equal(EndCapStyle.Hidden, restored.ScoreboardStyle.EndCapStyle);
        Assert.Equal(ShooterIndicatorStyle.Both, restored.ScoreboardStyle.ShooterIndicatorStyle);

        Assert.False(restored.Visibility.ScoreBarVisible);
        Assert.True(restored.Visibility.BallTrackerVisible);
        Assert.False(restored.Visibility.WinnerBannerVisible);

        Assert.Equal("Alice", restored.HomePlayer.Name);
        Assert.Equal("Blue Cuers", restored.HomePlayer.TeamName);
        Assert.Equal(7, restored.HomePlayer.RaceToTarget);
        Assert.Equal("Bob", restored.AwayPlayer.Name);
        Assert.Equal("Red Rackers", restored.AwayPlayer.TeamName);
        Assert.Equal(5, restored.AwayPlayer.RaceToTarget);

        Assert.Equal(homeIcon, loaded.HomeIconDataUri);
        Assert.Equal(awayIcon, loaded.AwayIconDataUri);
    }

    [Fact]
    public void SaveThenLoad_KeepsTheMatchSetupChoices()
    {
        var profile = Profile();
        profile.GameType = GameType.EightBall;
        profile.RaceToMode = RaceToMode.Split;
        profile.ShotClockSeconds = 35;
        profile.ShotClockExtensionSeconds = 25;

        Store.Save(profile, homeIconDataUri: null, awayIconDataUri: null);

        var restored = Store.Load()!.Profile;
        Assert.Equal(GameType.EightBall, restored.GameType);
        Assert.Equal(RaceToMode.Split, restored.RaceToMode);
        Assert.Equal(35, restored.ShotClockSeconds);
        Assert.Equal(25, restored.ShotClockExtensionSeconds);

        var saved = Json().GetProperty("profile");
        Assert.Equal("EightBall", saved.GetProperty("gameType").GetString());
        Assert.Equal("Split", saved.GetProperty("raceToMode").GetString());
        Assert.Equal(35, saved.GetProperty("shotClockSeconds").GetInt32());
        Assert.Equal(25, saved.GetProperty("shotClockExtensionSeconds").GetInt32());
    }

    [Fact]
    public void AProfileWrittenBeforeTheSetupWasSaved_OpensOnTheSetupDefaults()
    {
        // The fields are additive, so the file version did not move and an older file has none of them.
        Directory.CreateDirectory(_root);
        File.WriteAllText(SettingsPath, "{\"version\":1,\"profile\":{\"homePlayer\":{\"name\":\"Alice\"}}}");

        var profile = Store.Load()!.Profile;

        Assert.Equal(GameType.NineBall, profile.GameType);
        Assert.Equal(RaceToMode.Single, profile.RaceToMode);
        Assert.Equal(GameState.DefaultShotClockSeconds, profile.ShotClockSeconds);
        Assert.Equal(GameState.DefaultShotClockExtensionSeconds, profile.ShotClockExtensionSeconds);
    }

    [Fact]
    public void SaveThenLoad_KeepsTheOverlayPortTheOperatorChose()
    {
        var profile = Profile();
        profile.OverlayPort = 51241;

        Store.Save(profile, homeIconDataUri: null, awayIconDataUri: null);

        var loaded = Store.Load();

        Assert.NotNull(loaded);
        Assert.Equal(51241, loaded!.Profile.OverlayPort);
        Assert.Equal(51241, Json().GetProperty("profile").GetProperty("overlayPort").GetInt32());
    }

    [Fact]
    public void Load_WithoutASavedPort_GivesThePortTheAppHasAlwaysUsed()
    {
        // A settings file written before the port was a setting holds no overlayPort at all.
        Directory.CreateDirectory(_root);
        File.WriteAllText(SettingsPath, "{\"version\":1,\"profile\":{\"homePlayer\":{\"name\":\"Alice\"}}}");

        var loaded = Store.Load();

        Assert.NotNull(loaded);
        Assert.Equal(OperatorProfile.DefaultOverlayPort, loaded!.Profile.OverlayPort);
    }

    [Fact]
    public void Save_WritesIconsAsFilesAndKeepsTheirBytesOutOfTheJson()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        Assert.Equal(PngBytes, File.ReadAllBytes(Path.Combine(IconsFolder, "home.png")));
        Assert.Empty(IconFiles("away"));

        var json = File.ReadAllText(SettingsPath);
        Assert.Contains("home.png", json);
        Assert.DoesNotContain("base64", json);
        Assert.DoesNotContain(Convert.ToBase64String(PngBytes), json);
    }

    [Fact]
    public void Save_SvgIcon_KeepsItsMimeAcrossTheRoundTrip()
    {
        var svgIcon = DataUri("image/svg+xml", SvgBytes);

        Store.Save(Profile(), svgIcon, awayIconDataUri: null);

        Assert.Equal(new[] { "home.svg" }, IconFiles("home"));
        Assert.Equal(svgIcon, Store.Load()!.HomeIconDataUri);
    }

    [Fact]
    public void Save_SecondTimeWithTheSameIcon_DoesNotRewriteTheFile()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);
        var path = Path.Combine(IconsFolder, "home.png");
        var firstWrite = File.GetLastWriteTimeUtc(path);

        Thread.Sleep(30);
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        Assert.Equal(firstWrite, File.GetLastWriteTimeUtc(path));
        Assert.Equal(PngBytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void Save_WithANewIconMime_ReplacesTheOldFileInsteadOfLeavingBoth()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);
        Store.Save(Profile(), DataUri("image/svg+xml", SvgBytes), awayIconDataUri: null);

        Assert.Equal(new[] { "home.svg" }, IconFiles("home"));
        Assert.Equal(DataUri("image/svg+xml", SvgBytes), Store.Load()!.HomeIconDataUri);
    }

    [Fact]
    public void Save_ClearingAnIcon_RemovesTheFileAndRecordsNothing()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), DataUri("image/png", PngBytes));

        Store.Save(Profile(), homeIconDataUri: null, awayIconDataUri: null);

        Assert.Empty(IconFiles("home"));
        Assert.Empty(IconFiles("away"));
        Assert.Equal(JsonValueKind.Null, Json().GetProperty("homeIcon").ValueKind);
        Assert.Null(Store.Load()!.HomeIconDataUri);
        Assert.Null(Store.Load()!.AwayIconDataUri);
    }

    [Fact]
    public void Save_UnusableIconData_IsTreatedAsNoIcon()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        Store.Save(Profile(), "data:image/png;base64,!!!not base64!!!", awayIconDataUri: null);

        Assert.Empty(IconFiles("home"));
        Assert.Null(Store.Load()!.HomeIconDataUri);
        Assert.Equal("Alice", Store.Load()!.Profile.HomePlayer.Name);
    }

    [Fact]
    public void Save_LeavesNoTemporaryFileBehind_ForTheSettingsOrTheIconItNames()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        Assert.False(File.Exists(SettingsPath + ".tmp"));
        Assert.True(File.Exists(SettingsPath));

        // The icon is written through the same helper, so it cannot be published half written either.
        var icon = System.IO.Path.Combine(IconsFolder, Assert.Single(IconFiles("home")));
        Assert.False(File.Exists(icon + ".tmp"));
        Assert.Equal(PngBytes, File.ReadAllBytes(icon));
    }

    [Fact]
    public void Load_WithNoSettingsFile_ReturnsNull()
    {
        Assert.Null(Store.Load());
    }

    [Fact]
    public void Load_WithUnreadableJson_KeepsTheFileAsideAndSaysWhyInTheLog()
    {
        Directory.CreateDirectory(_root);
        const string original = "{ this is not json";
        File.WriteAllText(SettingsPath, original);

        var text = CaptureLog(() => Assert.Null(Store.Load()));

        Assert.False(File.Exists(SettingsPath));                 // out of the way, so the next save starts fresh
        Assert.Equal(original, File.ReadAllText(CorruptSettingsPath));
        Assert.Contains("Could not read the operator settings", text);
        Assert.Contains("settings.corrupt.json", text);
    }

    [Fact]
    public void Load_ASecondUnreadableFile_ReplacesTheEarlierCorruptCopy()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(SettingsPath, "{ first");
        Store.Load();
        File.WriteAllText(SettingsPath, "{ second");

        Store.Load();

        Assert.Equal("{ second", File.ReadAllText(CorruptSettingsPath));
    }

    [Fact]
    public void Load_WhenTheFileCannotBeMovedAside_StillFallsBackWithoutThrowing()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(SettingsPath, "{ this is not json");

        // Held with no sharing, the way an antivirus scanner or another process would: it cannot be read
        // and cannot be moved, and neither failure may escape.
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var text = CaptureLog(() => Assert.Null(Store.Load()));
            Assert.Contains("Could not read the operator settings", text);
            Assert.DoesNotContain("kept as", text);
        }

        Assert.False(File.Exists(CorruptSettingsPath));
    }

    [Fact]
    public void TrySave_ReportsAndLogsAFailureInsteadOfThrowing_WhenTheFileCannotBeWritten()
    {
        // A directory where settings.json should be: opening the file fails the way a locked or
        // read-only path does.
        Directory.CreateDirectory(SettingsPath);

        var text = CaptureLog(() => Assert.False(Store.TrySave(Profile(), homeIconDataUri: null, awayIconDataUri: null)));

        Assert.Contains("Could not write the operator settings", text);
    }

    /// <summary>Runs the action with the log attached and returns what the file holds afterwards.</summary>
    private string CaptureLog(Action action)
    {
        var logPath = Path.Combine(_root, "controller.log");
        using (var log = new TraceLogFile(logPath))
        {
            log.Attach();
            action();
        }

        return File.ReadAllText(logPath);
    }

    /// <summary>
    /// A file this build will not use is kept rather than left for the next save to replace: a settings file with no
    /// profile in it is one the app cannot apply, and saving over it would end the operator's setup silently.
    /// </summary>
    [Fact]
    public void Load_WithNoProfileInTheFile_ReturnsNull_AndKeepsTheFileAside()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(SettingsPath, "{\"version\":1}");

        Assert.Null(Store.Load());

        Assert.False(File.Exists(SettingsPath));
        Assert.Equal("{\"version\":1}", File.ReadAllText(CorruptSettingsPath));
    }

    /// <summary>
    /// The file has carried a version since it was first written, and this build never read it: a settings file from a
    /// newer build was read as though it were ours, and the next save rewrote it without whatever that build added.
    /// It is now refused, and the save that follows keeps it instead of writing over it.
    /// </summary>
    [Fact]
    public void SettingsFromAnotherVersionAreKeptBeforeASaveOverwritesThem()
    {
        WriteFutureSettings();
        var store = Store;
        Assert.Null(store.Load());

        store.Save(Profile(), homeIconDataUri: null, awayIconDataUri: null);

        Assert.Equal(2, Version(NewerSettingsPath));
        Assert.Contains("From a newer build", File.ReadAllText(NewerSettingsPath));
        Assert.Equal(1, Version(SettingsPath));
        Assert.Equal("Alice", store.Load()!.Profile.HomePlayer.Name);
    }

    /// <summary>
    /// A save here does not follow a read, so the keeping has to end the refusal: a second save would otherwise move
    /// this build's own settings onto the preserved copy.
    /// </summary>
    [Fact]
    public void TheKeptSettingsAreLeftAloneByTheSaveAfterIt()
    {
        WriteFutureSettings();
        var store = Store;
        Assert.Null(store.Load());

        store.Save(Profile(), homeIconDataUri: null, awayIconDataUri: null);
        var second = Profile();
        second.HomePlayer.Name = "Carol";
        store.Save(second, homeIconDataUri: null, awayIconDataUri: null);

        Assert.Equal(2, Version(NewerSettingsPath));
        Assert.Equal("Carol", store.Load()!.Profile.HomePlayer.Name);
    }

    /// <summary>
    /// A refused file that cannot be kept is not written over either: the save reports failure and the newer settings
    /// stay exactly where that build left them.
    /// </summary>
    [Fact]
    public void NothingIsSavedWhenTheRefusedSettingsCannotBeKept()
    {
        WriteFutureSettings();
        Directory.CreateDirectory(NewerSettingsPath);

        var store = Store;
        Assert.Null(store.Load());

        var text = CaptureLog(() => Assert.False(store.TrySave(Profile(), homeIconDataUri: null, awayIconDataUri: null)));

        Assert.Contains("Could not write the operator settings", text);
        Assert.Equal(2, Version(SettingsPath));
    }

    /// <summary>
    /// The kept file names its own artwork, and the next save writes <c>home.*</c> — so the icon has to be kept with it,
    /// or the preserved settings point at this build's picture.
    /// </summary>
    [Fact]
    public void TheKeptSettingsKeepTheirArtwork()
    {
        WriteFutureSettings();
        var store = Store;
        Assert.Null(store.Load());

        store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        Assert.Equal(FuturePngBytes, File.ReadAllBytes(Path.Combine(NewerIconsFolder, "home.png")));
        Assert.Equal(PngBytes, File.ReadAllBytes(Path.Combine(IconsFolder, "home.png")));
    }

    /// <summary>
    /// A read that finds a file this build can use ends the refusal, so the next save writes over that file rather than
    /// treating it as the one it could not read.
    /// </summary>
    [Fact]
    public void Load_EndsTheRefusalWhenTheFileBecomesOneThisBuildCanRead()
    {
        WriteFutureSettings();
        var store = Store;
        Assert.Null(store.Load());

        // The newer build replaced its own file with one this build understands.
        File.WriteAllText(SettingsPath, "{\"version\":1,\"profile\":{\"homePlayer\":{\"name\":\"Alice\"}}}");
        Assert.NotNull(store.Load());

        store.Save(Profile(), homeIconDataUri: null, awayIconDataUri: null);
        Assert.False(File.Exists(NewerSettingsPath));
    }

    [Fact]
    public void Load_MissingIconFile_StillRestoresTheRestOfTheProfile()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);
        File.Delete(Path.Combine(IconsFolder, "home.png"));

        var loaded = Store.Load();

        Assert.NotNull(loaded);
        Assert.Null(loaded!.HomeIconDataUri);
        Assert.Equal("Alice", loaded.Profile.HomePlayer.Name);
        Assert.Equal(7, loaded.Profile.HomePlayer.RaceToTarget);
    }

    [Fact]
    public void Load_IgnoresAnIconPathThatWouldEscapeTheIconsFolder()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        // A hand-edited file must not be able to make the app read artwork from somewhere else.
        var outside = Path.Combine(Path.GetDirectoryName(_root)!, "escape.png");
        File.WriteAllBytes(outside, PngBytes);
        try
        {
            File.WriteAllText(SettingsPath, File.ReadAllText(SettingsPath).Replace("home.png", "../escape.png"));

            var loaded = Store.Load();

            Assert.Null(loaded!.HomeIconDataUri);
            Assert.Equal("Alice", loaded.Profile.HomePlayer.Name);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void Load_IgnoresAnIconWhoseMimeIsNotAnImage()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);

        File.WriteAllText(
            SettingsPath,
            File.ReadAllText(SettingsPath).Replace("\"image/png\"", "\"text/html\""));

        Assert.Null(Store.Load()!.HomeIconDataUri);
    }

    [Fact]
    public void Save_OverwritesThePreviousProfile()
    {
        var first = Profile();
        Store.Save(first, DataUri("image/png", PngBytes), awayIconDataUri: null);

        var second = Profile();
        second.HomePlayer.Name = "Carol";
        second.ColorTheme.HomeBackground = "#000000";
        second.Visibility.WinnerBannerVisible = true;

        Store.Save(second, awayIconDataUri: null, homeIconDataUri: null);

        var loaded = Store.Load()!.Profile;
        Assert.Equal("Carol", loaded.HomePlayer.Name);
        Assert.Equal("#000000", loaded.ColorTheme.HomeBackground);
        Assert.True(loaded.Visibility.WinnerBannerVisible);
    }

    [Fact]
    public void Save_ThenApplyTo_WritesTheProfileIntoAGameManager()
    {
        Store.Save(Profile(), DataUri("image/png", PngBytes), awayIconDataUri: null);
        var loaded = Store.Load()!;

        var manager = new GameManager();
        loaded.Profile.ApplyTo(manager, loaded.HomeIconDataUri, loaded.AwayIconDataUri);

        var state = manager.GetStateSnapshot();
        Assert.Equal("#123456", state.ColorTheme.HomeBackground);
        Assert.Equal(EndCapStyle.Hidden, state.ScoreboardStyle.EndCapStyle);
        Assert.False(state.Visibility.ScoreBarVisible);
        Assert.Equal("Alice", state.Player1.Name);
        Assert.Equal(7, state.Player1.RaceToTarget);
        Assert.Equal(DataUri("image/png", PngBytes), state.Player1.EndCapIcon);
        Assert.Equal("Bob", state.Player2.Name);
        Assert.Null(state.Player2.EndCapIcon);
    }
}
