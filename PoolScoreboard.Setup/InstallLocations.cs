using System.IO;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Setup;

/// <summary>
/// Every place an install writes, worked out once so the setup, the uninstaller and their tests agree about them —
/// and so a test can point the whole lot at a throwaway tree instead of the machine's real folders.
/// </summary>
/// <remarks>
/// A per-user install: the app goes under <c>%LocalAppData%\Programs</c> and the uninstall entry under
/// <c>HKEY_CURRENT_USER</c>, so setup never asks for an administrator password. Saved data stays where the app has
/// always kept it, <c>%AppData%\PoolScoreboard</c>, whichever folder the app itself is installed into.
/// </remarks>
internal sealed class InstallLocations
{
    internal InstallLocations(
        string installDirectory,
        string desktopShortcutPath,
        string startMenuShortcutPath,
        string userDataDirectory)
    {
        InstallDirectory = installDirectory;
        DesktopShortcutPath = desktopShortcutPath;
        StartMenuShortcutPath = startMenuShortcutPath;
        UserDataDirectory = userDataDirectory;
    }

    internal string InstallDirectory { get; }

    internal string AppPath => Path.Combine(InstallDirectory, Installer.AppFileName);

    internal string UninstallerPath => Path.Combine(InstallDirectory, Installer.UninstallerFileName);

    internal string ManifestPath => Path.Combine(InstallDirectory, Installer.ManifestFileName);

    /// <summary>
    /// Resolved through the shell's own folders rather than by path arithmetic, because a desktop redirected into
    /// OneDrive is the normal case on Windows and <c>%UserProfile%\Desktop</c> is then not where the icons are.
    /// </summary>
    internal string DesktopShortcutPath { get; }

    internal string StartMenuShortcutPath { get; }

    internal string UserDataDirectory { get; }

    /// <summary>Where setup puts the app when nothing else is asked for.</summary>
    internal static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        Installer.ProductName);

    internal static InstallLocations Default => For(DefaultDirectory);

    /// <summary>
    /// Where the copy at <paramref name="exePath" /> was installed: the manifest beside it names the folder, and a
    /// folder holding the app is one even without its manifest. Anything else answers with the default — the download
    /// in a Downloads folder, or a copy of the uninstaller dragged onto the desktop, is not an install, and must not be
    /// able to make its own folder the thing an uninstall deletes.
    /// </summary>
    internal static string InstalledAt(string exePath)
    {
        if (Path.GetDirectoryName(exePath) is not { Length: > 0 } folder)
            return DefaultDirectory;

        if (InstallRecord.Read(Path.Combine(folder, Installer.ManifestFileName)) is { InstallDirectory.Length: > 0 } record)
            return record.InstallDirectory;

        return File.Exists(Path.Combine(folder, Installer.AppFileName)) ? folder : DefaultDirectory;
    }

    /// <summary>
    /// The folder an install goes in when the operator names a parent rather than a folder: the app's own folder
    /// inside it, so a removal can never take the chosen folder — and everything else kept there — with it. The
    /// form's Change… button and <c>--dir</c> both name the parent, which is why the rule is written once.
    /// </summary>
    internal static string InstallFolderIn(string parent) => Path.Combine(parent, Installer.ProductName);

    /// <summary>
    /// True when the copy at <paramref name="exePath" /> sits in the folder it was installed into, which is what makes
    /// it the uninstaller: the folder <see cref="InstalledAt" /> answers with is the one it runs from. A download, or
    /// a copy dragged out of an install, answers with the default folder and so is not one.
    /// </summary>
    internal static bool RunsFromAnInstall(string exePath) =>
        Path.GetDirectoryName(exePath) is { Length: > 0 } folder
        && string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(InstalledAt(exePath))),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
            StringComparison.OrdinalIgnoreCase);

    internal static InstallLocations For(string installDirectory) => new(
        installDirectory,
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            $"{Installer.ProductName}.lnk"),
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            $"{Installer.ProductName}.lnk"),
        // The app's own rule, from Core, so the folder an uninstall offers to delete is the folder the app wrote to
        // even when the process was started with its own %APPDATA%.
        AppDataFolder.Root);
}
