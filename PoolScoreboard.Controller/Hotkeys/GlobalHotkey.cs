using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Hotkeys;

/// <summary>What a global hotkey does. Named rather than pre-bound to a command, so the mapping can be tested.</summary>
public enum GlobalHotkeyAction
{
    HomePoint,
    AwayPoint,
    Undo,
    ToggleShooter,
    NewRack,
    StartShotClock,
    ExtendShotClock,
    PauseShotClock
}

/// <summary>One system-wide shortcut: the id Windows reports back, its chord, and the action it runs.</summary>
public sealed record GlobalHotkey(int Id, Key Key, ModifierKeys Modifiers, GlobalHotkeyAction Action);

/// <summary>
/// The shortcuts that work while OBS has focus, which is where the operator's hands are not: the window's own keys
/// need the Controller focused, and during a stream it never is.
/// </summary>
public static class GlobalHotkeys
{
    /// <summary>
    /// One chord per action, all Ctrl+Shift+letter. Deliberately not the bare Q/P/A/Space/N/T/E the window uses: those
    /// are ours only while the Controller has focus, and registering them system-wide would take the letters and the
    /// spacebar from every other program for the length of a match — OBS's own text boxes included.
    /// <para>
    /// And deliberately not Ctrl+Alt either, which is what this started as: on any non-US layout AltGr *is*
    /// Ctrl+Alt, so a Ctrl+Alt+Q chord would swallow the @ a German keyboard types with AltGr+Q (and the € on AltGr+E)
    /// for every program on the machine. Ctrl+Shift types nothing on its own, so no character is taken from anyone.
    /// The cost is the other direction: Ctrl+Shift+letter is a real app shortcut in some programs (Ctrl+Shift+P in an
    /// editor, Ctrl+Shift+T for a browser's reopened tab), and those would fire here while a match is running.
    /// </para>
    /// </summary>
    public static IReadOnlyList<GlobalHotkey> Default { get; } = new GlobalHotkey[]
    {
        new(1, Key.Q, ChordModifiers, GlobalHotkeyAction.HomePoint),
        new(2, Key.P, ChordModifiers, GlobalHotkeyAction.AwayPoint),
        new(3, Key.A, ChordModifiers, GlobalHotkeyAction.Undo),
        new(4, Key.Space, ChordModifiers, GlobalHotkeyAction.ToggleShooter),
        new(5, Key.N, ChordModifiers, GlobalHotkeyAction.NewRack),
        new(6, Key.T, ChordModifiers, GlobalHotkeyAction.StartShotClock),
        new(7, Key.E, ChordModifiers, GlobalHotkeyAction.ExtendShotClock),
        new(8, Key.H, ChordModifiers, GlobalHotkeyAction.PauseShotClock)
    };

    /// <summary>The one modifier set every chord uses, named once so the rule is stated in one place.</summary>
    public const ModifierKeys ChordModifiers = ModifierKeys.Control | ModifierKeys.Shift;

    /// <summary>What one action runs on when the profile holds nothing usable for it.</summary>
    public static GlobalHotkey DefaultFor(GlobalHotkeyAction action) =>
        Default.First(hotkey => hotkey.Action == action);

    /// <summary>
    /// The chords to register: each action's saved chord where the profile holds one this build can use, and its own
    /// default otherwise.
    /// <para>
    /// Nothing in the file can leave an action unreachable. A chord this build cannot parse, one for an action it no
    /// longer has, and a chord another action already took all leave that one action on its default — a key the
    /// operator changed and forgot about is a better failure than one that answers nothing. A hand-edited file is the
    /// only way to reach the last of those, and Windows would refuse the second registration anyway.
    /// </para>
    /// </summary>
    public static IReadOnlyList<GlobalHotkey> Chart(IEnumerable<HotkeyChord>? saved)
    {
        var entries = (saved ?? Enumerable.Empty<HotkeyChord>()).ToList();
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var chart = new List<GlobalHotkey>(Default.Count);

        foreach (var fallback in Default)
        {
            var hotkey = fallback;

            if (entries.FirstOrDefault(entry =>
                    string.Equals(entry.Action, fallback.Action.ToString(), StringComparison.OrdinalIgnoreCase))
                is { } entry
                && HotkeyChordText.TryParse(entry.Chord, out var modifiers, out var key, out _))
            {
                hotkey = fallback with { Key = key, Modifiers = modifiers };
            }

            // The later of two actions on one chord goes back to its own default rather than being registered twice.
            if (!claimed.Add(HotkeyChordText.Format(hotkey.Modifiers, hotkey.Key)))
                hotkey = fallback;

            chart.Add(hotkey);
        }

        return chart;
    }

    /// <summary>
    /// The command a hotkey runs — the same one its key and its button run, so a chord can never do something the
    /// window cannot.
    /// </summary>
    public static IRelayCommand CommandFor(GameViewModel viewModel, GlobalHotkeyAction action) => action switch
    {
        GlobalHotkeyAction.HomePoint => viewModel.AddHomePointCommand,
        GlobalHotkeyAction.AwayPoint => viewModel.AddAwayPointCommand,
        GlobalHotkeyAction.Undo => viewModel.UndoLastActionCommand,
        GlobalHotkeyAction.ToggleShooter => viewModel.ToggleCurrentShooterCommand,
        GlobalHotkeyAction.NewRack => viewModel.NewRackCommand,
        GlobalHotkeyAction.StartShotClock => viewModel.StartShotClockCommand,
        GlobalHotkeyAction.ExtendShotClock => viewModel.ExtendShotClockCommand,
        GlobalHotkeyAction.PauseShotClock => viewModel.PauseShotClockCommand,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "No command is mapped to this hotkey.")
    };
}
