using System.IO;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>
/// The one folder everything the Controller persists lives in — the profile, roster, presets, the match in progress,
/// the history, the end-cap icons and the log — so an operator can find, back up or hand over the lot in one place.
/// </summary>
/// <remarks>
/// <c>APPDATA</c> is honoured when the process was started with one, because
/// <see cref="Environment.GetFolderPath" /> on .NET asks the shell for the roaming folder and ignores that variable
/// altogether: a launch that names its own data folder — the packaging check starts the app on a temp one, and a copy
/// run from a USB stick could too — would otherwise quietly write into the operator's. With nothing set the two
/// resolve to the same folder, so the only launch whose data moves is one that asked for it.
/// </remarks>
internal static class AppDataFolder
{
    internal static string Root => Path.Combine(
        Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } named
            ? named
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PoolScoreboard");
}
