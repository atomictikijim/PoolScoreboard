using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoolScoreboard.Controller.Hotkeys;

namespace PoolScoreboard.Controller.ViewModels;

/// <summary>
/// The global chords screen: one row per action, each its own modifiers and key, and a status line that says what
/// happened — including the refusal when two rows land on one chord.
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

        Status = "Each chord works while a match is running, whatever has the focus. Changes are saved as you make them.";
    }

    public IReadOnlyList<HotkeyModifier> ModifierChoices => HotkeyChordText.ModifierChoices;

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
/// One action's row: what it does, the chord it is on, and the two pickers that set it. The chord line is the row's own
/// text rather than something the operator works out from the pickers, and it follows them as they change.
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

        // The fields rather than the properties: building a row is not a change the operator made, and a write through
        // the setters would save the profile once per action every time the screen opens.
        selectedModifier = HotkeyChordText.ModifierChoices.First(choice => choice.Value == hotkey.Modifiers);
        selectedKey = HotkeyChordText.KeyChoices.First(choice => choice.Value == hotkey.Key);

        // From here every row is a row an operator is looking at, so a change through a picker is theirs to save.
        _ready = true;
    }

    public GlobalHotkeyAction Action { get; }

    public string Label { get; }

    [ObservableProperty]
    private HotkeyModifier selectedModifier;

    [ObservableProperty]
    private HotkeyKey selectedKey;

    /// <summary>The chord this row is on, as the profile writes it.</summary>
    public string ChordText => HotkeyChordText.Format(SelectedModifier.Value, SelectedKey.Value);

    partial void OnSelectedModifierChanged(HotkeyModifier value) => Rechord();

    partial void OnSelectedKeyChanged(HotkeyKey value) => Rechord();

    internal GlobalHotkey ToHotkey() =>
        new(GlobalHotkeys.DefaultFor(Action).Id, SelectedKey.Value, SelectedModifier.Value, Action);

    /// <summary>Back to the chord it shipped with, without telling the screen — RESET reports once, for all eight.</summary>
    internal void ResetToDefault()
    {
        var fallback = GlobalHotkeys.DefaultFor(Action);

        _ready = false;
        try
        {
            SelectedModifier = HotkeyChordText.ModifierChoices.First(choice => choice.Value == fallback.Modifiers);
            SelectedKey = HotkeyChordText.KeyChoices.First(choice => choice.Value == fallback.Key);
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
