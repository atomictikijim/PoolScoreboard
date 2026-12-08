using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace PoolScoreboard.Setup;

/// <summary>
/// What an install lays down and an uninstall takes away, named once here so the two cannot disagree. Everything
/// it touches arrives as a parameter — the folders, the payload, the shortcut writer, the uninstall entry — so each
/// rule can be asked in a test against a temp folder and a recording fake rather than this machine's real install.
/// </summary>
internal static class Installer
{
    internal const string ProductName = "PoolScoreboard";

    /// <summary>The file name the Controller's single-file publish produces.</summary>
    internal const string AppFileName = "PoolScoreboard.Controller.exe";

    /// <summary>The copy of this exe an install leaves behind; Settings → Apps runs it with <c>--uninstall</c>.</summary>
    internal const string UninstallerFileName = "Uninstall PoolScoreboard.exe";

    internal const string ManifestFileName = "install.json";

    internal static InstallRecord Install(
        InstallLocations locations,
        bool desktopShortcut,
        bool startMenuShortcut,
        Stream payload,
        string installerPath,
        IShortcutWriter shortcuts,
        IUninstallRegistration registration,
        string version,
        DateTimeOffset installedAt)
    {
        RefuseIfRunning(locations, uninstalling: false);
        RefuseIfBeingUninstalled(locations);

        // Whether this run creates the folder is what a failure later has to undo: a folder it made holds only what it
        // wrote, while one that was already there is an install the operator can still run.
        var madeTheFolder = !Directory.Exists(locations.InstallDirectory);

        try
        {
            Directory.CreateDirectory(locations.InstallDirectory);
            Extract(payload, locations);

            // The uninstaller is this exe, copied in: running a setup exe from its own install folder is what
            // "uninstall" means, and one file cannot get out of step with itself the way two builds could.
            File.Copy(installerPath, locations.UninstallerPath, overwrite: true);

            var record = new InstallRecord
            {
                Version = version,
                InstallDirectory = locations.InstallDirectory,
                DesktopShortcut = desktopShortcut,
                StartMenuShortcut = startMenuShortcut,
                InstalledAt = installedAt
            };
            record.Write(locations.ManifestPath);

            // Both shortcuts are decided every time rather than only created, so re-running setup with a box unticked
            // removes the shortcut the earlier install made instead of leaving one the operator has just said no to.
            ApplyShortcut(shortcuts, locations, locations.DesktopShortcutPath, desktopShortcut);
            ApplyShortcut(shortcuts, locations, locations.StartMenuShortcutPath, startMenuShortcut);

            registration.Write(record);
            return record;
        }
        catch
        {
            RollBack(locations, shortcuts, registration, madeTheFolder);
            throw;
        }
    }

    /// <summary>
    /// Takes an install back when a step after the files fails — a shortcut the shell refuses, an entry the registry
    /// refuses. Left as it was, the files sat on disk with nothing listing them and no uninstaller to remove them,
    /// which is a folder the operator can neither see nor get rid of. A folder this run made goes whole, with the
    /// shortcuts and the entry that named it; one that was there before is left alone, being a working install, and
    /// the failure is reported as it came.
    /// </summary>
    private static void RollBack(
        InstallLocations locations,
        IShortcutWriter shortcuts,
        IUninstallRegistration registration,
        bool madeTheFolder)
    {
        if (!madeTheFolder)
            return;

        try
        {
            shortcuts.Delete(locations.DesktopShortcutPath);
            shortcuts.Delete(locations.StartMenuShortcutPath);
            registration.Delete();

            if (Directory.Exists(locations.InstallDirectory))
                Directory.Delete(locations.InstallDirectory, recursive: true);
        }
        catch (Exception undone) when (undone is IOException or UnauthorizedAccessException)
        {
            // The failure being reported is the one worth the operator's attention; a rollback that cannot finish
            // leaves the half install where it stands rather than replacing that sentence with a second one.
            Trace.TraceWarning($"Could not take back the failed install in {locations.InstallDirectory}: {undone.Message}");
        }
    }

    internal static void Uninstall(
        InstallLocations locations,
        IShortcutWriter shortcuts,
        IUninstallRegistration registration,
        bool deleteUserData)
    {
        // Before the first thing is removed, not after: the entry and the shortcuts go first and the folder last, so
        // a copy that is running would leave a half-removed install — listed nowhere, with no uninstaller to run
        // again and a folder nobody can delete until the app is closed.
        RefuseIfRunning(locations, uninstalling: true);

        // The registration goes first: a removal that failed halfway and still listed itself in Settings → Apps is
        // worse than a folder left behind, because only one of the two can be seen and fixed by the operator.
        registration.Delete();
        shortcuts.Delete(locations.DesktopShortcutPath);
        shortcuts.Delete(locations.StartMenuShortcutPath);

        if (Directory.Exists(locations.InstallDirectory))
            Directory.Delete(locations.InstallDirectory, recursive: true);

        // Saved settings, presets, end-cap icons and match history are the operator's, not the install's: an
        // uninstall that quietly destroyed a season's results would be the worse mistake of the two.
        if (deleteUserData && Directory.Exists(locations.UserDataDirectory))
            Directory.Delete(locations.UserDataDirectory, recursive: true);
    }

    private static void ApplyShortcut(
        IShortcutWriter shortcuts,
        InstallLocations locations,
        string shortcutPath,
        bool wanted)
    {
        if (wanted)
        {
            shortcuts.Create(shortcutPath, new ShortcutTarget(
                locations.AppPath,
                locations.InstallDirectory,
                $"{ProductName} — the match scoreboard and the OBS overlay it serves"));
        }
        else
        {
            shortcuts.Delete(shortcutPath);
        }
    }

    /// <summary>
    /// Unpacks the published app into the install folder. The payload is the Controller's single-file publish, so
    /// this is one exe at the archive's root; a folder or a nameless entry would mean the packaging changed, and the
    /// app file having to be there is what makes a payload that carries nothing a failed install rather than an
    /// empty folder with a shortcut pointing into it.
    /// </summary>
    private static void Extract(Stream payload, InstallLocations locations)
    {
        using var archive = new ZipArchive(payload, ZipArchiveMode.Read);
        var extracted = 0;

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            entry.ExtractToFile(Path.Combine(locations.InstallDirectory, Path.GetFileName(entry.Name)), overwrite: true);
            extracted++;
        }

        if (extracted == 0 || !File.Exists(locations.AppPath))
            throw new InvalidOperationException(
                $"The app packed into this setup does not contain {AppFileName}, so there would be nothing to install.");
    }

    /// <summary>
    /// Refuses to touch an install whose app is up. Replacing or removing a copy that is running fails with a
    /// file-in-use error that says nothing about the cause, and in a removal it fails <em>after</em> the Settings
    /// entry and the shortcuts have gone — so the lock is asked about first, and asked before anything is changed.
    /// </summary>
    /// <remarks>
    /// The process list is deliberately not used: it names no folder, and a scoreboard running from another install
    /// has nothing to do with this one. The lock is about the exact file being replaced or deleted, which is what
    /// <see cref="IsLocked" /> reads.
    /// </remarks>
    internal static void RefuseIfRunning(InstallLocations locations, bool uninstalling)
    {
        if (IsLocked(locations.AppPath))
        {
            var then = uninstalling
                ? "Close it, then try again — it will not remove a copy that is in use."
                : "Close it, then run setup again — it will not replace a copy that is in use.";

            throw new InvalidOperationException($"{ProductName} is running from {locations.InstallDirectory}. {then}");
        }
    }

    /// <summary>
    /// Refuses to replace an install while its own uninstaller is still running: a removal runs that file, and an
    /// install copies over it before it writes anything else, so the copy used to fail with a file-in-use error that
    /// named the file rather than the removal. An uninstall does not ask, being run from that very file.
    /// </summary>
    internal static void RefuseIfBeingUninstalled(InstallLocations locations)
    {
        if (!IsLocked(locations.UninstallerPath))
            return;

        throw new InvalidOperationException(
            $"{ProductName} is being uninstalled from {locations.InstallDirectory}. "
            + "Wait for that to finish, then run setup again.");
    }

    /// <summary>
    /// Whether the file at <paramref name="path" /> is in use: a mapped image cannot be opened for writing, which is
    /// the one fact the copy about to happen and the removal about to happen both depend on. A path this account may
    /// not write is not a file in use, and the change that follows says so in its own words rather than this check
    /// guessing.
    /// </summary>
    private static bool IsLocked(string path)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
