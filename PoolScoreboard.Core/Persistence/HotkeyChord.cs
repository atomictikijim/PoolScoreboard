namespace PoolScoreboard.Core.Persistence;

/// <summary>
/// One global shortcut's chord as the profile remembers it: the action it runs, by name, and the chord it runs on, as
/// text — <c>Ctrl+Shift+Q</c>.
/// <para>
/// Text rather than a key code because Core holds no idea of a keyboard. The Controller parses it, and a chord this
/// build cannot use — one from another version, or a hand edit — leaves that one action on its default rather than
/// making the whole profile unreadable.
/// </para>
/// </summary>
public class HotkeyChord
{
    /// <summary>The action's name as the code spells it, so a later build can read a file this one wrote.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>The chord, as <c>Ctrl+Shift+Q</c> or <c>Ctrl+Space</c>.</summary>
    public string Chord { get; set; } = string.Empty;
}
