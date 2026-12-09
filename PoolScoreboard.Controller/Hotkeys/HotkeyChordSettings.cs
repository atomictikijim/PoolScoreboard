using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Hotkeys;

/// <summary>
/// The chords in force: what the window registers, what the chord screen writes, and what the profile saves. One object
/// rather than three copies, so a chord changed on that screen is the one the next registration uses and the one that
/// reaches <c>settings.json</c>.
/// <para>
/// <c>App</c> owns it: it builds one from the profile it read at startup, hands it to the window, and writes it into the
/// profile it saves — the same way the overlay port is owned, since neither belongs in the game state a snapshot holds.
/// </para>
/// </summary>
internal sealed class HotkeyChordSettings
{
    private IReadOnlyList<GlobalHotkey> _chords = GlobalHotkeys.Default;

    /// <summary>The chords to register, one per action.</summary>
    public IReadOnlyList<GlobalHotkey> Chords => _chords;

    /// <summary>
    /// Raised when the chords change, so the session can take the old ones back and register the new ones. Without it a
    /// chord an operator has just fixed would only work from the next launch, which is exactly the moment they are not
    /// having the problem.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>The chords a saved profile asks for, with the defaults standing in for anything it cannot use.</summary>
    public static HotkeyChordSettings FromProfile(OperatorProfile? profile) =>
        new() { _chords = GlobalHotkeys.Chart(profile?.Hotkeys) };

    public GlobalHotkey ChordOf(GlobalHotkeyAction action) => _chords.First(hotkey => hotkey.Action == action);

    public void Apply(IReadOnlyList<GlobalHotkey> chords)
    {
        _chords = chords;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the profile is saved with: one entry per action, the chord as the text the parser reads.</summary>
    public List<HotkeyChord> ToProfile() => _chords
        .Select(hotkey => new HotkeyChord
        {
            Action = hotkey.Action.ToString(),
            Chord = HotkeyChordText.Format(hotkey.Modifiers, hotkey.Key)
        })
        .ToList();

    /// <summary>
    /// Builds the chart the chord screen's rows describe, or says why it is not one: every action once, and no two of
    /// them on the same chord. The refusal names both actions, because "that chord is taken" leaves the operator
    /// hunting for the row that holds it.
    /// </summary>
    public static bool TryCompose(
        IReadOnlyList<GlobalHotkey> chosen,
        out IReadOnlyList<GlobalHotkey> chords,
        out string? problem)
    {
        chords = chosen;
        problem = null;

        foreach (var action in Enum.GetValues<GlobalHotkeyAction>())
        {
            if (!chosen.Any(hotkey => hotkey.Action == action))
            {
                problem = $"{Label(action)} has no chord.";
                return false;
            }
        }

        var byChord = new Dictionary<string, GlobalHotkeyAction>(StringComparer.OrdinalIgnoreCase);
        foreach (var hotkey in chosen)
        {
            var text = HotkeyChordText.Format(hotkey.Modifiers, hotkey.Key);

            if (!HotkeyChordText.TryParse(text, out _, out _, out var refused))
            {
                problem = $"{Label(hotkey.Action)}: {refused}";
                return false;
            }

            if (byChord.TryGetValue(text, out var holder))
            {
                problem = $"{Label(holder)} and {Label(hotkey.Action)} are both on {text}. Pick a different key for one of them.";
                return false;
            }

            byChord.Add(text, hotkey.Action);
        }

        return true;
    }

    /// <summary>How an action reads on screen: its own name, spaced out — <c>Home point</c>, <c>Start shot clock</c>.</summary>
    public static string Label(GlobalHotkeyAction action)
    {
        var name = action.ToString();
        var label = new System.Text.StringBuilder(name.Length + 4);

        for (var index = 0; index < name.Length; index++)
        {
            if (index > 0 && char.IsUpper(name[index]))
                label.Append(' ');

            label.Append(index == 0 ? name[index] : char.ToLowerInvariant(name[index]));
        }

        return label.ToString();
    }
}
