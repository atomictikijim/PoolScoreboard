using System.IO;

namespace PoolScoreboard.Core.Persistence;

/// <summary>
/// The one folder everything the Controller persists lives in — the profile, roster, presets, the match in progress,
/// the history, the end-cap icons and the log — so an operator can find, back up or hand over the lot in one place.
/// </summary>
/// <remarks>
/// It lives in Core rather than in the app because two programs need to agree about it: the Controller writes there,
/// and the setup's uninstaller offers to delete it. Two copies of this rule would eventually disagree, and the
/// disagreement would be an uninstall that says it removed the saved data and did not.
/// <para>
/// <c>APPDATA</c> is honoured when the process was started with one, because
/// <see cref="Environment.GetFolderPath" /> on .NET asks the shell for the roaming folder and ignores that variable
/// altogether: a launch that names its own data folder — the packaging check starts the app on a temp one — would
/// otherwise quietly write into the operator's. With nothing set the two resolve to the same folder, so the only
/// launch whose data moves is one that asked for it.
/// </para>
/// </remarks>
public static class AppDataFolder
{
    internal const string FolderName = "PoolScoreboard";

    /// <summary>The folder for this process.</summary>
    public static string Root => RootFor(
        Environment.GetEnvironmentVariable("APPDATA"),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>
    /// The rule itself, with both candidate folders handed in — so it can be asked for every case without changing
    /// this process's environment, which the rest of a parallel test run would see.
    /// </summary>
    /// <param name="appDataVariable">
    /// What <c>APPDATA</c> holds, or null or empty when the process was started without one. An empty variable is how
    /// a launcher clears one, and means no override rather than a folder called nothing.
    /// </param>
    /// <param name="shellFolder">The shell's roaming folder, which a normal launch uses.</param>
    public static string RootFor(string? appDataVariable, string shellFolder) => Path.Combine(
        string.IsNullOrEmpty(appDataVariable) ? shellFolder : appDataVariable,
        FolderName);
}
