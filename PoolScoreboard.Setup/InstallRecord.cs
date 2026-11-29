using System.IO;
using System.Text.Json;

namespace PoolScoreboard.Setup;

/// <summary>
/// What this install laid down, written beside the app as <c>install.json</c>: which version, where, and which of
/// the two shortcuts the operator asked for. The uninstaller reads it rather than guessing, so a shortcut unticked
/// at install time is never something it goes looking for.
/// </summary>
/// <remarks>
/// The properties are public because <see cref="JsonSerializer"/> reads and writes public members only; the type
/// itself stays internal, so this is how the manifest is shaped, not a contract for anything outside the setup.
/// </remarks>
internal sealed class InstallRecord
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Version { get; set; } = string.Empty;

    public string InstallDirectory { get; set; } = string.Empty;

    public bool DesktopShortcut { get; set; }

    public bool StartMenuShortcut { get; set; }

    public DateTimeOffset InstalledAt { get; set; }

    internal void Write(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));

    /// <summary>
    /// The manifest a folder holds, or null when there is none to read. An unreadable one is null for the same
    /// reason: the uninstaller's job is to remove the app and its entries, and refusing to run because a one-line
    /// file was truncated would leave the operator with a folder only they could delete.
    /// </summary>
    internal static InstallRecord? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
