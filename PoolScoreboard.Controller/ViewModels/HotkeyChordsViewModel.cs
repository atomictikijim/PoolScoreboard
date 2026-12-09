using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoolScoreboard.Controller.Hotkeys;

namespace PoolScoreboard.Controller.ViewModels;

/// <summary>
/// The global chords screen: one row per action, each its own key, and a status line that says what happened — including
/// the refusal when two rows land on one chord.
/// <para>
/// Only the key moves. Every chord is Ctrl+Shift and that key, because the alternatives are the problem: Ctrl on its own
/// is undo, copy and paste in nearly every program, so a Ctrl-only chord would take those from OBS and everything else
/// for the length of a match — worse than the Ctrl+Shift collision the key picker is here to fix.
/// </para>
/// <para>
/// A change reaches the session and the profile as it is made, like the look window's colours: there is no draft to
/// accept, so there is nothing to lose by closing it, and nothing for a Save button to do. A refused change leaves the
/// chords as they were, so a row left on somebody else's chord cannot leave a shortcut answering nothing.
/// </para>
/// </summary>
internal sealed partial class HotkeyChordsViewModel : ObservableObject
{
    private readonly HotkeyChordSettings _settings;
    private readonly Action? _persist;

    internal HotkeyChordsViewModel(HotkeyChordSettings settings, Action? persist = null)
    {
        _settings = settings;
        _persist = persist;

        // One row per action in the order the chords are declared in, which is the order the window's own keys read
        // in — so the screen and the Help page list them the same way.
        foreach (var action in Enum.GetValues<GlobalHotkeyAction>())
            Rows.Add(new HotkeyChordRow(settings.ChordOf(action), Apply));

        // One line, because the window's own paragraph above the rows already says what the chords are and why Ctrl on
        // its own is missing: a footer that repeated it would be four lines of the same thing under the table.
        Status = "Changes are saved as you make them.";
    }

    public IReadOnlyList<HotkeyKey> KeyChoices => HotkeyChordText.KeyChoices;

    public ObservableCollection<HotkeyChordRow> Rows { get; } = new();

    /// <summary>What the last change did, or why it was refused, in the operator's words rather than a dialog's.</summary>
    [ObservableProperty]
    private string? status;

    /// <summary>Every row back to the chord it shipped with, applied at once.</summary>
    [RelayCommand]
    private void ResetChords()
    {
        foreach (var row in Rows)
            row.ResetToDefault();

        Apply();
    }

    private void Apply()
    {
        var chosen = Rows.Select(row => row.ToHotkey()).ToArray();

        if (!HotkeyChordSettings.TryCompose(chosen, out var chords, out var problem))
        {
            Status = problem;
            return;
        }

        _settings.Apply(chords);
        _persist?.Invoke();
        Status = "Saved. These chords are in use now.";
    }
}

/// <summary>
/// One action's row: what it does, the chord it is on, and the key picker that sets it. The chord line is the row's own
/// text rather than something the operator works out from the picker, and it follows the picker as it changes.
/// </summary>
internal sealed partial class HotkeyChordRow : ObservableObject
{
    private readonly Action _changed;
    private bool _ready;

    internal HotkeyChordRow(GlobalHotkey hotkey, Action changed)
    {
        Action = hotkey.Action;
        Label = HotkeyChordSettings.Label(hotkey.Action);
        _changed = changed;

        // The field rather than the property: building a row is not a change the operator made, and a write through
        // the setter would save the profile once per action every time the screen opens.
        selectedKey = HotkeyChordText.KeyChoices.First(choice => choice.Value == hotkey.Key);

        // From here every row is a row an operator is looking at, so a change through a picker is theirs to save.
        _ready = true;
    }

    public GlobalHotkeyAction Action { get; }

    public string Label { get; }

    [ObservableProperty]
    private HotkeyKey selectedKey;

    /// <summary>The chord this row is on, as the profile writes it: Ctrl+Shift and the key picked here.</summary>
    public string ChordText => HotkeyChordText.Format(GlobalHotkeys.ChordModifiers, SelectedKey.Value);

    partial void OnSelectedKeyChanged(HotkeyKey value) => Rechord();

    internal GlobalHotkey ToHotkey() =>
        new(GlobalHotkeys.DefaultFor(Action).Id, SelectedKey.Value, GlobalHotkeys.ChordModifiers, Action);

    /// <summary>Back to the key it shipped with, without telling the screen — RESET reports once, for all eight.</summary>
    internal void ResetToDefault()
    {
        _ready = false;
        try
        {
            SelectedKey = HotkeyChordText.KeyChoices.First(choice => choice.Value == GlobalHotkeys.DefaultFor(Action).Key);
        }
        finally
        {
            _ready = true;
        }
    }

    private void Rechord()
    {
        OnPropertyChanged(nameof(ChordText));

        if (_ready)
            _changed();
    }
}
