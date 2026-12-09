using System.IO;
using System.Windows.Input;
using PoolScoreboard.Controller.Hotkeys;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The chords are the operator's to move. Ctrl+Shift was chosen so AltGr keeps typing the characters it types, and the
/// price was recorded with it: another program's own Ctrl+Shift+letter shortcut scores a point mid-match. A per-action
/// chord in the profile removes that price without touching the AltGr rule — and the rules that made Ctrl+Shift safe in
/// the first place have to survive the screen that moves them, or the fix would undo the reason.
/// </summary>
public sealed class HotkeyChordTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-chord-tests", Guid.NewGuid().ToString("n"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("Ctrl+Shift+Q", "Ctrl+Shift+Q")]
    [InlineData("ctrl + shift + a", "Ctrl+Shift+A")]
    [InlineData("Shift+Ctrl+Space", "Ctrl+Shift+Space")]
    [InlineData("CTRL+SHIFT+N", "Ctrl+Shift+N")]
    public void AChordTextReadsBackAsTheOneChordItNames(string text, string expected)
    {
        Assert.True(HotkeyChordText.TryParse(text, out var modifiers, out var key, out var problem), problem);
        Assert.Equal(expected, HotkeyChordText.Format(modifiers, key));
    }

    /// <summary>
    /// Every refusal is a rule that was there before the chords could be moved: Alt is what AltGr types with, the
    /// Windows key is the system's, a bare key or Shift+letter is taken from other programs, and a chord ends in one of
    /// the keys the window's own shortcuts use.
    /// </summary>
    [Theory]
    [InlineData("Ctrl+Alt+Q")]
    [InlineData("AltGr+Q")]
    [InlineData("Win+Q")]
    [InlineData("Windows+Q")]
    [InlineData("Q")]
    [InlineData("Shift+Q")]
    [InlineData("Ctrl+Z")]
    [InlineData("Ctrl+C")]
    [InlineData("Ctrl+V")]
    [InlineData("Ctrl+Space")]
    [InlineData("Ctrl+F1")]
    [InlineData("Ctrl+Q+P")]
    [InlineData("Ctrl+")]
    [InlineData("")]
    public void AChordThatWouldTakeSomethingElseIsRefused(string text)
    {
        Assert.False(HotkeyChordText.TryParse(text, out _, out _, out var problem));
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }

    [Fact]
    public void TheRefusalOfAltNamesTheCharactersItWouldTake()
    {
        Assert.False(HotkeyChordText.TryParse("Ctrl+Alt+Q", out _, out _, out var problem));

        // The reason, not just the word no: an operator who does not know why Alt is refused has no way to know the
        // rule is not arbitrary.
        Assert.Contains("AltGr", problem!);
    }

    /// <summary>
    /// The reason the screen offers no Ctrl-only chord, said where a test can hold it: Ctrl+Z, Ctrl+C and Ctrl+V are undo,
    /// copy and paste in nearly every program, so a match holding them would take those from OBS and from everything else
    /// on the machine — worse than the Ctrl+Shift collision the key picker exists to fix.
    /// </summary>
    [Fact]
    public void CtrlOnItsOwnIsRefusedBecauseItIsUndoCopyAndPaste()
    {
        Assert.False(HotkeyChordText.TryParse("Ctrl+Z", out _, out _, out var problem));
        Assert.Contains("copy", problem!);
        Assert.Contains("Ctrl+Shift", problem!);
    }

    /// <summary>
    /// And a profile from the build that did offer it does not take those keys either: the chord is unused and that action
    /// is back on its own, so the rule holds for the file as well as for the screen.
    /// </summary>
    [Fact]
    public void ACtrlOnlyChordInASavedProfileLeavesThatActionOnItsDefault()
    {
        var chart = GlobalHotkeys.Chart(new[]
        {
            new HotkeyChord { Action = "Undo", Chord = "Ctrl+Z" },
            new HotkeyChord { Action = "NewRack", Chord = "Ctrl+V" }
        });

        Assert.All(chart, hotkey => Assert.Equal(GlobalHotkeys.DefaultFor(hotkey.Action), hotkey));
    }

    [Fact]
    public void ASavedChordReplacesThatActionsDefaultAndLeavesTheRestAlone()
    {
        var chart = GlobalHotkeys.Chart(new[]
        {
            new HotkeyChord { Action = "HomePoint", Chord = "Ctrl+Shift+Z" }
        });

        Assert.Equal(new GlobalHotkey(1, Key.Z, GlobalHotkeys.ChordModifiers, GlobalHotkeyAction.HomePoint),
            chart.Single(hotkey => hotkey.Action == GlobalHotkeyAction.HomePoint));

        // Every other action still answers, on the chord it shipped with.
        Assert.Equal(GlobalHotkeys.Default.Count, chart.Count);
        Assert.All(
            chart.Where(hotkey => hotkey.Action != GlobalHotkeyAction.HomePoint),
            hotkey => Assert.Equal(GlobalHotkeys.DefaultFor(hotkey.Action), hotkey));
    }

    /// <summary>
    /// Nothing a file can say leaves an action unreachable: this build reads a chord it can parse and otherwise keeps
    /// that action's own chord. A profile written by another build, or edited by hand, is the way here.
    /// </summary>
    [Fact]
    public void AChordThisBuildCannotUseLeavesThatActionOnItsDefault()
    {
        var chart = GlobalHotkeys.Chart(new[]
        {
            new HotkeyChord { Action = "HomePoint", Chord = "Ctrl+Alt+Q" },
            new HotkeyChord { Action = "AwayPoint", Chord = "Ctrl+F1" },
            new HotkeyChord { Action = "Undo", Chord = "banana" },
            new HotkeyChord { Action = "NewRack", Chord = "" },
            new HotkeyChord { Action = "AnActionThisBuildLost", Chord = "Ctrl+Shift+Z" }
        });

        Assert.Equal(GlobalHotkeys.Default.Count, chart.Count);
        Assert.All(chart, hotkey => Assert.Equal(GlobalHotkeys.DefaultFor(hotkey.Action), hotkey));
    }

    [Fact]
    public void TwoActionsOnOneChordLeaveTheLaterOnItsDefault()
    {
        var chart = GlobalHotkeys.Chart(new[]
        {
            new HotkeyChord { Action = "HomePoint", Chord = "Ctrl+Shift+Z" },
            new HotkeyChord { Action = "AwayPoint", Chord = "Ctrl+Shift+Z" }
        });

        Assert.Equal(Key.Z, chart.Single(hotkey => hotkey.Action == GlobalHotkeyAction.HomePoint).Key);
        Assert.Equal(GlobalHotkeys.DefaultFor(GlobalHotkeyAction.AwayPoint),
            chart.Single(hotkey => hotkey.Action == GlobalHotkeyAction.AwayPoint));
    }

    [Fact]
    public void NoProfileAtAllIsTheChordsItShippedWith() => Assert.Equal(GlobalHotkeys.Default, GlobalHotkeys.Chart(null));

    /// <summary>
    /// The screen's own refusal: two rows on one chord, named, because Windows would take only the first registration
    /// and the second action would silently answer nothing.
    /// </summary>
    [Fact]
    public void TwoRowsOnOneChordAreRefusedNamingBothActions()
    {
        var chosen = GlobalHotkeys.Default.ToArray();
        chosen[1] = chosen[1] with { Key = Key.Q };

        Assert.False(HotkeyChordSettings.TryCompose(chosen, out _, out var problem));
        Assert.Contains("Home point", problem!);
        Assert.Contains("Away point", problem!);
        Assert.Contains("Ctrl+Shift+Q", problem!);
    }

    [Fact]
    public void TheChordsInUseReadBackAsTheProfileText()
    {
        var settings = HotkeyChordSettings.FromProfile(new OperatorProfile
        {
            Hotkeys = new List<HotkeyChord> { new() { Action = "Undo", Chord = "Ctrl+Shift+Z" } }
        });

        var saved = settings.ToProfile();

        Assert.Equal(Enum.GetValues<GlobalHotkeyAction>().Length, saved.Count);
        Assert.Contains(saved, entry => entry.Action == "Undo" && entry.Chord == "Ctrl+Shift+Z");
        Assert.Contains(saved, entry => entry.Action == "HomePoint" && entry.Chord == "Ctrl+Shift+Q");
    }

    /// <summary>
    /// The half a chart cannot prove on its own: a moved chord survives being written to <c>settings.json</c> and read
    /// back, ids and all, so the next launch registers the chord the operator set rather than the default again.
    /// </summary>
    [Fact]
    public void TheSavedProfileKeepsTheChords()
    {
        var store = new OperatorSettingsStore(_root);
        var profile = OperatorProfile.Capture(new GameState());
        profile.Hotkeys = HotkeyChordSettings.FromProfile(new OperatorProfile
        {
            Hotkeys = new List<HotkeyChord> { new() { Action = "ExtendShotClock", Chord = "Ctrl+Shift+Y" } }
        }).ToProfile();

        Assert.True(store.TrySave(profile, homeIconDataUri: null, awayIconDataUri: null));

        var loaded = store.Load();
        Assert.NotNull(loaded);

        var chords = HotkeyChordSettings.FromProfile(loaded.Profile);
        Assert.Equal(
            new GlobalHotkey(7, Key.Y, GlobalHotkeys.ChordModifiers, GlobalHotkeyAction.ExtendShotClock),
            chords.ChordOf(GlobalHotkeyAction.ExtendShotClock));
    }

    /// <summary>
    /// A chord moved while a match is running is the point of the whole change: the action's id is already registered
    /// with the old key, so the old chord has to go back before the new one can be held.
    /// </summary>
    [Fact]
    public void AChordChangedMidMatchIsRegisteredAndTheOldOneTakenBack()
    {
        var registration = new FakeRegistration();
        var chords = new HotkeyChordSettings();
        using var session = new GlobalHotkeySession(registration, chords.Chords);
        session.Attach(new IntPtr(4242));
        session.SetActive(true);

        chords.Changed += (_, _) => session.SetChords(chords.Chords);

        chords.Apply(GlobalHotkeys.Default
            .Select(hotkey => hotkey.Action == GlobalHotkeyAction.Undo ? hotkey with { Key = Key.Z } : hotkey)
            .ToArray());

        Assert.DoesNotContain(session.Registered, hotkey => hotkey.Action == GlobalHotkeyAction.Undo && hotkey.Key == Key.A);
        Assert.Contains(registration.Unregistered, hotkey => hotkey.Action == GlobalHotkeyAction.Undo && hotkey.Key == Key.A);
        Assert.Equal(Key.Z, session.HotkeyFor(3)?.Key);
        Assert.Equal(GlobalHotkeys.Default.Count, session.Registered.Count);
    }

    private sealed class FakeRegistration : IHotkeyRegistration
    {
        public List<GlobalHotkey> Unregistered { get; } = new();

        public bool TryRegister(IntPtr window, GlobalHotkey hotkey) => true;

        public void Unregister(IntPtr window, GlobalHotkey hotkey) => Unregistered.Add(hotkey);
    }
}
