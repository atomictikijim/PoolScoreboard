using System.Windows.Input;

namespace PoolScoreboard.Controller.Hotkeys;

/// <summary>One choice in the chord screen's modifier picker: the modifiers the chord carries, and how they read.</summary>
public sealed record HotkeyModifier(ModifierKeys Value, string Label);

/// <summary>One choice in the chord screen's key picker.</summary>
public sealed record HotkeyKey(Key Value, string Label);

/// <summary>
/// A chord as the profile writes it — <c>Ctrl+Shift+Q</c> — and the rules that stop this screen from giving away the
/// reasons the chords were Ctrl+Shift in the first place.
/// <para>
/// Alt never appears: on a non-US layout AltGr *is* Ctrl+Alt, so an Alt chord would type the characters AltGr makes —
/// the <c>@</c> on a German keyboard — for every program on the machine. The Windows key never appears either: it
/// belongs to the system. Every chord carries Ctrl, because a bare key registered system-wide is taken from every other
/// program for the length of a match, and Shift+letter types a capital. What is left is Ctrl+letter, Ctrl+Space and
/// Ctrl+Shift+letter: no character is taken from anyone, which is what makes a chord safe to hold.
/// </para>
/// </summary>
internal static class HotkeyChordText
{
    /// <summary>
    /// The modifiers an operator may put on a chord, in the order the picker shows them: Ctrl alone, which is what an
    /// operator moves to when some program already owns the Ctrl+Shift form, and Ctrl+Shift, which is the default.
    /// </summary>
    public static IReadOnlyList<HotkeyModifier> ModifierChoices { get; } = new[]
    {
        new HotkeyModifier(ModifierKeys.Control, "Ctrl"),
        new HotkeyModifier(ModifierKeys.Control | ModifierKeys.Shift, "Ctrl+Shift")
    };

    /// <summary>The keys a chord may end with: the letters the window's own keys already use, and the spacebar.</summary>
    public static IReadOnlyList<HotkeyKey> KeyChoices { get; } =
        Enumerable.Range(0, 26)
            .Select(offset => new HotkeyKey((Key)((int)Key.A + offset), ((char)('A' + offset)).ToString()))
            .Append(new HotkeyKey(Key.Space, "Space"))
            .ToArray();

    /// <summary>The chord as the profile writes it, modifiers first in one order so two spellings are one chord.</summary>
    public static string Format(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>(4);

        if (modifiers.HasFlag(ModifierKeys.Control))
            parts.Add("Ctrl");

        if (modifiers.HasFlag(ModifierKeys.Shift))
            parts.Add("Shift");

        if (modifiers.HasFlag(ModifierKeys.Alt))
            parts.Add("Alt");

        if (modifiers.HasFlag(ModifierKeys.Windows))
            parts.Add("Win");

        parts.Add(key == Key.Space ? "Space" : key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>
    /// Reads a chord, or says why it is not one: a word this app has no key for, two keys, no key, or a chord that would
    /// take something from another program. The words are matched without case, so <c>ctrl + shift + q</c> is the chord
    /// <c>Ctrl+Shift+Q</c>.
    /// </summary>
    public static bool TryParse(string? text, out ModifierKeys modifiers, out Key key, out string? problem)
    {
        modifiers = 0;
        key = Key.None;
        problem = null;

        var parts = (text ?? string.Empty)
            .Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            problem = "A chord is a key in front of Ctrl, such as Ctrl+Shift+Q.";
            return false;
        }

        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    modifiers |= ModifierKeys.Control;
                    continue;
                case "shift":
                    modifiers |= ModifierKeys.Shift;
                    continue;
                case "alt" or "altgr":
                    problem = "Alt is not used: it is what AltGr types the extra characters with on a non-US keyboard, "
                        + "and a chord would take them from every program on the machine.";
                    return false;
                case "win" or "windows":
                    problem = "The Windows key belongs to the system, so a chord cannot use it.";
                    return false;
            }

            if (key != Key.None)
            {
                problem = $"'{text}' names two keys.";
                return false;
            }

            if (!TryKey(part, out key))
            {
                problem = $"'{part}' is not a key a chord can use. Use A to Z or Space.";
                return false;
            }
        }

        if (key == Key.None)
        {
            problem = $"'{text}' names no key.";
            return false;
        }

        if (!modifiers.HasFlag(ModifierKeys.Control))
        {
            problem = "A chord needs Ctrl. A bare key is taken from every other program while a match runs, and "
                + "Shift with a letter only types a capital.";
            return false;
        }

        return true;
    }

    private static bool TryKey(string part, out Key key)
    {
        key = Key.None;

        if (!Enum.TryParse(part, ignoreCase: true, out Key parsed))
            return false;

        if (parsed is < Key.A or > Key.Z && parsed != Key.Space)
            return false;

        key = parsed;
        return true;
    }
}
