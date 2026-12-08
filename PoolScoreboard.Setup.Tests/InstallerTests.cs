using System.IO;
using System.IO.Compression;

namespace PoolScoreboard.Setup.Tests;

/// <summary>
/// The install's rules, asked against a throwaway tree: what an install lays down, what an uninstall takes away, and
/// which of those it must never touch. The folders are temp ones and the shortcut writer and uninstall entry are
/// recording fakes, so nothing here writes this machine's real Programs folder, desktop, Start menu or registry.
/// </summary>
public sealed class InstallerTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 11, 29, 20, 30, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "PoolScoreboard.Setup.Tests",
        Guid.NewGuid().ToString("n"));

    private readonly RecordingShortcuts _shortcuts = new();

    private readonly RecordingRegistration _registration = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private InstallLocations Locations => new(
        Path.Combine(_root, "Programs", "PoolScoreboard"),
        Path.Combine(_root, "Desktop", "PoolScoreboard.lnk"),
        Path.Combine(_root, "Start Menu", "PoolScoreboard.lnk"),
        Path.Combine(_root, "AppData", "PoolScoreboard"));

    [Fact]
    public void AnInstallLaysDownTheAppTheUninstallerAndTheShortcutsItWasAskedFor()
    {
        var installer = WriteInstaller();

        var record = Installer.Install(
            Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        Assert.True(File.Exists(Locations.AppPath), "the app was not written");
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(Locations.AppPath));
        Assert.True(File.Exists(Locations.UninstallerPath), "no uninstaller was left behind");
        Assert.Equal(new[] { Locations.DesktopShortcutPath, Locations.StartMenuShortcutPath }, _shortcuts.Created);
        Assert.Equal("9.9.9", _registration.Written?.Version);
        Assert.Equal(Locations.InstallDirectory, _registration.Written?.InstallDirectory);
        Assert.Equal("9.9.9", InstallRecord.Read(Locations.ManifestPath)?.Version);
        Assert.Equal(At, record.InstalledAt);
    }

    /// <summary>
    /// Re-running setup is how an operator untick a shortcut they allowed before, so the install has to remove one
    /// it no longer wants rather than only decline to make a second.
    /// </summary>
    [Fact]
    public void AnInstallWithAShortcutUntickedRemovesTheOneAnEarlierInstallMade()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        var record = Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        Assert.Equal(new[] { Locations.StartMenuShortcutPath }, _shortcuts.Deleted);
        Assert.False(record.StartMenuShortcut);
        Assert.True(record.DesktopShortcut);
        // The desktop shortcut asked for both times, the Start menu one only by the first install.
        Assert.Equal(3, _shortcuts.Created.Count);
        Assert.Equal(Locations.DesktopShortcutPath, _shortcuts.Created[^1]);
    }

    [Fact]
    public void UninstallingRemovesItsFilesAndEntriesButKeepsTheOperatorsSavedData()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        var history = Path.Combine(Locations.UserDataDirectory, "history.json");
        Directory.CreateDirectory(Locations.UserDataDirectory);
        File.WriteAllText(history, "[]");

        Installer.Uninstall(Locations, _shortcuts, _registration, deleteUserData: false);

        Assert.False(Directory.Exists(Locations.InstallDirectory), "the install folder is still there");
        Assert.Contains(Locations.DesktopShortcutPath, _shortcuts.Deleted);
        Assert.Contains(Locations.StartMenuShortcutPath, _shortcuts.Deleted);
        Assert.True(_registration.Deleted, "the Settings → Apps entry was not removed");
        Assert.True(File.Exists(history), "the operator's saved history was deleted without being asked");
    }

    [Fact]
    public void UninstallingCanRemoveTheSavedDataWhenTheOperatorAsks()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        Directory.CreateDirectory(Locations.UserDataDirectory);
        File.WriteAllText(Path.Combine(Locations.UserDataDirectory, "settings.json"), "{}");

        Installer.Uninstall(Locations, _shortcuts, _registration, deleteUserData: true);

        Assert.False(Directory.Exists(Locations.UserDataDirectory), "the saved data is still there after asking for it to go");
    }

    /// <summary>
    /// A removal is a sequence, and the folder comes last: with the app running, the only thing that would fail is
    /// the delete, so an uninstall that started anyway would leave the install unlisted, unshortcutted and still on
    /// disk with nothing left to run. It has to refuse before the first thing is removed.
    /// </summary>
    [Fact]
    public void AnUninstallOfARunningCopyIsRefusedBeforeAnythingIsRemoved()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        // A mapped image cannot be opened for writing; this is that from the uninstaller's side.
        using (new FileStream(Locations.AppPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var refused = Assert.Throws<InvalidOperationException>(() =>
                Installer.Uninstall(Locations, _shortcuts, _registration, deleteUserData: false));

            Assert.Contains("Close it", refused.Message);
        }

        Assert.False(_registration.Deleted, "the Settings entry was removed before the running copy was noticed");
        Assert.Empty(_shortcuts.Deleted);
        Assert.True(Directory.Exists(Locations.InstallDirectory), "the install folder went while the app was running");
        Assert.True(File.Exists(Locations.AppPath));

        // And once it is closed, the same uninstall goes through: the refusal is about state, not a broken removal.
        Installer.Uninstall(Locations, _shortcuts, _registration, deleteUserData: false);
        Assert.True(_registration.Deleted);
        Assert.False(Directory.Exists(Locations.InstallDirectory));
    }

    /// <summary>
    /// The one failure worth naming rather than discovering later: a payload that carries no app would install an
    /// empty folder, write a shortcut into it, and leave an uninstall entry for something that cannot start.
    /// </summary>
    /// <summary>
    /// What the copy Settings → Apps runs should treat as "the install it is removing": its own folder when that is
    /// an install, and never the folder it merely happens to sit in — a copy dragged onto the desktop must not make
    /// the desktop the thing an uninstall deletes.
    /// </summary>
    [Fact]
    public void AnInstalledCopyNamesItsOwnFolderButAStrayCopyDoesNot()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        // Beside the manifest, holding nothing else of its own.
        var strayFolder = Path.Combine(_root, "Desktop");
        Assert.Equal(Locations.InstallDirectory, InstallLocations.InstalledAt(Locations.UninstallerPath));

        // The folder is the install even if the manifest went missing, because the app is what makes it one.
        File.Delete(Locations.ManifestPath);
        Assert.Equal(Locations.InstallDirectory, InstallLocations.InstalledAt(Locations.UninstallerPath));

        // A copy somewhere else answers with the default: its own folder is not an install to delete.
        Assert.Equal(InstallLocations.DefaultDirectory, InstallLocations.InstalledAt(Path.Combine(strayFolder, "PoolScoreboard Setup.exe")));
    }

    [Fact]
    public void APayloadWithoutTheAppIsRefusedRatherThanInstallingAnEmptyFolder()
    {
        var installer = WriteInstaller();

        using var wrong = new MemoryStream();
        using (var archive = new ZipArchive(wrong, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = new StreamWriter(archive.CreateEntry("something-else.txt").Open());
            entry.Write("not the app");
        }

        wrong.Position = 0;

        var refused = Assert.Throws<InvalidOperationException>(() =>
            Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, wrong, installer,
                _shortcuts, _registration, "9.9.9", At));

        Assert.Contains(Installer.AppFileName, refused.Message);
        Assert.Empty(_shortcuts.Created);
        Assert.Null(_registration.Written);
    }

    /// <summary>
    /// The writer the install really uses, once: a fake cannot show that the shell accepts the link this code
    /// builds, which is the only part of a shortcut's correctness a test can hold.
    /// </summary>
    [Fact]
    public void TheShellWritesAndDeletesAShortcut()
    {
        var path = Path.Combine(_root, "Desktop", "PoolScoreboard.lnk");
        var app = Path.Combine(_root, "Programs", "PoolScoreboard", Installer.AppFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(app)!);
        File.WriteAllBytes(app, new byte[] { 0 });

        var writer = new ShellShortcutWriter();
        writer.Create(path, new ShortcutTarget(app, Path.GetDirectoryName(app)!, "PoolScoreboard"));

        Assert.True(File.Exists(path), "the shell wrote no shortcut");

        writer.Delete(path);
        Assert.False(File.Exists(path), "the shortcut was not deleted");
    }

    /// <summary>
    /// Double-clicking the copy an install leaves behind is how an operator uninstalls without opening Settings, and
    /// it names no switch at all: the folder the copy sits in is what has to say it is that install's uninstaller.
    /// Read as an install it did the worst thing available — extracted over the app, then failed copying its own
    /// running image onto itself, with the files already replaced.
    /// </summary>
    [Fact]
    public void ADoubleClickedCopyInAnInstallFolderIsThatInstallsUninstaller()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        var resolved = Launch.Resolve(SetupOptions.Parse([]), Locations.UninstallerPath);

        Assert.True(resolved.Uninstall, "a double-clicked uninstaller was read as an install, so it would install over itself");
        Assert.Equal(Locations.InstallDirectory, resolved.Directory);
        Assert.False(resolved.DirectoryGiven, "the folder came from the copy itself, not from --dir");
        Assert.False(resolved.Quiet, "a double-click shows the uninstall form");

        // The %TEMP% copy the removal hands its work to is not in an install folder, so it is the switch that makes
        // that launch an uninstall — and it has to name the folder it was handed.
        var handedOff = Launch.Resolve(
            SetupOptions.Parse(["--uninstall", "--handed-off", $"--dir={Locations.InstallDirectory}"]),
            Path.Combine(Path.GetTempPath(), "PoolScoreboard Setup", Installer.UninstallerFileName));

        Assert.True(handedOff.Uninstall);
        Assert.Equal(Locations.InstallDirectory, handedOff.Directory);
    }

    /// <summary>
    /// The other half of the rule, and the reason it asks where the copy runs from rather than what its file is
    /// called: the download installs, and a copy of the uninstaller dragged out of an install must not be able to
    /// make the folder it landed in the thing a removal deletes.
    /// </summary>
    [Fact]
    public void ACopyOutsideAnInstallFolderIsStillTheDownloadThatInstalls()
    {
        var installer = WriteInstaller();

        var downloaded = Launch.Resolve(SetupOptions.Parse([]), installer);
        Assert.False(downloaded.Uninstall, "the download was read as an uninstaller, so it would not install anything");

        var desktop = Path.Combine(_root, "Elsewhere", Installer.UninstallerFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(desktop)!);
        File.Copy(installer, desktop);

        var stray = Launch.Resolve(SetupOptions.Parse([]), desktop);
        Assert.False(stray.Uninstall, "an uninstaller copy outside an install was read as one");
    }

    /// <summary>
    /// A switch is the operator saying what they meant, so it outranks the folder: <c>--install</c> in an install
    /// folder still installs, which is the repair path for an install whose own copy is the thing that broke.
    /// </summary>
    [Fact]
    public void ASwitchOfItsOwnOutranksTheFolderItRunsFrom()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        var install = Launch.Resolve(SetupOptions.Parse(["--install"]), Locations.UninstallerPath);

        Assert.False(install.Uninstall, "--install was overruled by the folder the copy runs from");
        Assert.Equal(InstallLocations.DefaultDirectory, install.Directory);

        // --dir names the parent for an uninstall too, the same rule the install applies, so both ends of a removal
        // agree about the folder without the operator writing the product folder into the switch.
        var elsewhere = Path.Combine(_root, "apps", "Elsewhere");
        var uninstall = Launch.Resolve(
            SetupOptions.Parse(["--uninstall", $"--dir={elsewhere}"]), Locations.UninstallerPath);

        Assert.True(uninstall.Uninstall);
        Assert.Equal(InstallLocations.InstallFolderIn(elsewhere), uninstall.Directory);
    }

    /// <summary>
    /// A removal runs the folder's own uninstaller, and an install copies over that same file before it writes
    /// anything else — so a reinstall landing mid-removal failed copying it, in a sentence about a file in use that
    /// never named the removal. The answer has to be a sentence, and it has to come before the extract, so a reinstall
    /// that cannot finish replaces nothing.
    /// </summary>
    [Fact]
    public void AReinstallWhileTheUninstallerIsRunningSaysSoRatherThanFailingToCopy()
    {
        var installer = WriteInstaller();
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        var record = _registration.Written;

        // A mapped image cannot be opened for writing; this is that from the reinstall's side.
        using (new FileStream(Locations.UninstallerPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var refused = Assert.Throws<InvalidOperationException>(() =>
                Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
                    _shortcuts, _registration, "9.9.9", At));

            Assert.Contains("being uninstalled", refused.Message);
            Assert.Contains("Wait for that to finish", refused.Message);
        }

        // The refusal came before anything was replaced: same app, no shortcuts made, no entry written.
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(Locations.AppPath));
        Assert.Empty(_shortcuts.Created);
        Assert.Same(record, _registration.Written);

        // And once the removal is not running, the same install goes through: the refusal is about state.
        Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);
        Assert.Equal("9.9.9", _registration.Written?.Version);
    }

    /// <summary>
    /// <c>--dir</c> names the folder to install under, which is the rule the form's Change… button applies: the app
    /// gets its own folder inside it. Without that, the folder an uninstall deletes recursively is whatever the
    /// operator pointed the switch at — including the other things they keep there.
    /// </summary>
    [Fact]
    public void ADirectorySwitchInstallsIntoAProductFolderOfItsOwn()
    {
        var installer = WriteInstaller();
        var parent = Path.Combine(_root, "Apps");
        Directory.CreateDirectory(parent);
        var neighbour = Path.Combine(parent, "season-notes.txt");
        File.WriteAllText(neighbour, "not the app's to delete");

        // The switch's meaning is settled where it is read, so everything downstream — the window, the hand-off, a
        // removal — already has a folder rather than a parent it has to remember to rewrite.
        var chosen = SetupOptions.Parse([$"--dir={parent}"]);
        var appFolder = Path.Combine(parent, Installer.ProductName);
        Assert.Equal(appFolder, chosen.Directory);

        Installer.Install(chosen.Locations, chosen.DesktopShortcut, chosen.StartMenuShortcut, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);

        // Naming the same parent to uninstall removes the app's folder, and the neighbour beside it stays.
        var removal = Launch.Resolve(SetupOptions.Parse(["--uninstall", $"--dir={parent}"]), installer);
        Assert.Equal(appFolder, removal.Locations.InstallDirectory);

        Installer.Uninstall(removal.Locations, _shortcuts, _registration, deleteUserData: false);

        Assert.False(Directory.Exists(appFolder), "the app's own folder is still there after an uninstall");
        Assert.True(File.Exists(neighbour), "the uninstall deleted the folder --dir named, not only the app's folder in it");

        // The %TEMP% copy is handed the install folder itself, so it must not get a second product folder appended.
        var handedOff = Launch.Resolve(
            SetupOptions.Parse(["--uninstall", "--handed-off", $"--dir={appFolder}"]),
            Path.Combine(Path.GetTempPath(), "PoolScoreboard Setup", Installer.UninstallerFileName));

        Assert.Equal(appFolder, handedOff.Directory);
    }

    /// <summary>
    /// A removal hands its work to a copy of itself in %TEMP% and exits, a running exe being unable to delete the
    /// folder it is in. One fixed name meant two removals started together both wrote the same file, and the second
    /// died on a file in use that the operator never asked about — so each hand-off gets a copy of its own, and neither
    /// takes the other's away: a copy is only a file until its own process starts.
    /// </summary>
    [Fact]
    public void TwoRemovalsInProgressEachGetATempCopyOfTheirOwn()
    {
        var self = WriteInstaller();
        var folder = Path.Combine(_root, "temp", TempCopy.FolderName);

        var first = TempCopy.Prepare(folder, self, owner: 100);
        var second = TempCopy.Prepare(folder, self, owner: 200);

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first), "a hand-off removed the copy another one had just made for itself");
        Assert.True(File.Exists(second), "the second hand-off got no copy of its own");
        Assert.Equal(File.ReadAllText(self), File.ReadAllText(second));
    }

    /// <summary>
    /// A copy that never ran is 146 MB of nothing in %TEMP%: no process behind it, nothing listing it, and nothing
    /// that would ever come and take it away. Starting it is therefore the copy's own business, and a start that
    /// fails takes the copy back — whether the launcher refused or answered with no process at all.
    /// </summary>
    [Fact]
    public void ACopyThatCouldNotBeStartedIsTakenAway()
    {
        var self = WriteInstaller();
        var folder = Path.Combine(_root, "temp", TempCopy.FolderName);

        var refused = TempCopy.Prepare(folder, self, owner: 100);
        Assert.Throws<IOException>(() =>
            TempCopy.Start(refused, "--uninstall", _ => throw new IOException("the copy could not be started")));
        Assert.False(File.Exists(refused), "a copy that could not be started was left in %TEMP%");

        var none = TempCopy.Prepare(folder, self, owner: 200);
        Assert.Throws<InvalidOperationException>(() => TempCopy.Start(none, "--uninstall", _ => null));
        Assert.False(File.Exists(none), "a start that answered with no process left its copy in %TEMP%");
    }

    /// <summary>
    /// A copy outlives the removal it runs and cannot delete itself, so a removal that ended without taking it away
    /// used to leave it until the machine rebooted. The next hand-off clears by age — a copy is only a file between
    /// being made and its own start, so a fresh one belongs to a removal that has not started it yet — and one a day
    /// old cannot be a removal still going.
    /// </summary>
    [Fact]
    public void AStaleCopyIsClearedByTheNextHandOffButAFreshOneAndARunningOneAreNot()
    {
        var self = WriteInstaller();
        var folder = Path.Combine(_root, "temp", TempCopy.FolderName);

        var fresh = TempCopy.Prepare(folder, self, owner: 100);
        var stale = TempCopy.Prepare(folder, self, owner: 200);
        var running = TempCopy.Prepare(folder, self, owner: 300);

        var twoDaysAgo = DateTime.UtcNow - TimeSpan.FromDays(2);
        File.SetLastWriteTimeUtc(stale, twoDaysAgo);
        File.SetLastWriteTimeUtc(running, twoDaysAgo);

        using (new FileStream(running, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var next = TempCopy.Prepare(folder, self, owner: 400);

            Assert.True(File.Exists(fresh), "a copy another hand-off had only just made was cleared under it");
            Assert.False(File.Exists(stale), "a copy an earlier removal left behind was never cleared");
            Assert.True(File.Exists(running), "a copy another removal was still running was cleared under it");
            Assert.True(File.Exists(next));
        }

        // Stamped with when the hand-off happened, so tomorrow's launch clears it and today's does not.
        Assert.True(
            Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(fresh)).TotalMinutes) < 1,
            "the copy is not stamped with when it was made, so its age is the setup exe's own");
    }

    /// <summary>
    /// An install is a sequence, and the shortcuts and the Settings entry come last: with the shell refusing one, the
    /// files were already on disk and nothing listed them — a folder the operator could neither see nor remove. A run
    /// that made the folder takes it away again and still reports what went wrong, while a failed reinstall leaves the
    /// working install it was replacing exactly as it was.
    /// </summary>
    [Fact]
    public void AFailedShortcutTakesBackTheFilesTheInstallHadAlreadyWritten()
    {
        var installer = WriteInstaller();
        var refusing = new RefusingShortcuts();

        var failure = Assert.Throws<IOException>(() =>
            Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
                refusing, _registration, "9.9.9", At));

        Assert.Equal(RefusingShortcuts.Message, failure.Message);
        Assert.False(Directory.Exists(Locations.InstallDirectory), "a failed install left its files behind");
        Assert.Contains(Locations.DesktopShortcutPath, refusing.Deleted);
        Assert.Contains(Locations.StartMenuShortcutPath, refusing.Deleted);
        Assert.Null(_registration.Written);
        Assert.True(_registration.Deleted, "the entry the failed install may have made was not taken back");

        // The same failure over an install that is already there removes nothing: that folder is the operator's app.
        Installer.Install(Locations, desktopShortcut: false, startMenuShortcut: false, Payload(), installer,
            _shortcuts, _registration, "9.9.9", At);
        var working = _registration.Written;
        var over = new RefusingShortcuts();

        Assert.Throws<IOException>(() =>
            Installer.Install(Locations, desktopShortcut: true, startMenuShortcut: true, Payload(), installer,
                over, _registration, "9.9.9", At));

        Assert.True(File.Exists(Locations.AppPath), "a failed reinstall took the working app away with it");
        Assert.True(File.Exists(Locations.UninstallerPath));
        Assert.Empty(over.Deleted);
        Assert.Same(working, _registration.Written);
    }

    private string WriteInstaller()
    {
        var installer = Path.Combine(_root, "download", "PoolScoreboard.Setup.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(installer)!);
        File.WriteAllText(installer, "setup exe");
        return installer;
    }

    private static MemoryStream Payload()
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry(Installer.AppFileName).Open();
            entry.Write(new byte[] { 1, 2, 3, 4 });
        }

        stream.Position = 0;
        return stream;
    }

    private sealed class RecordingShortcuts : IShortcutWriter
    {
        internal List<string> Created { get; } = [];

        internal List<string> Deleted { get; } = [];

        public void Create(string shortcutPath, ShortcutTarget target) => Created.Add(shortcutPath);

        public void Delete(string shortcutPath) => Deleted.Add(shortcutPath);
    }

    /// <summary>A desktop the shell will not write to: the late step that fails after the files are down.</summary>
    private sealed class RefusingShortcuts : IShortcutWriter
    {
        internal const string Message = "the shell refused the shortcut";

        internal List<string> Deleted { get; } = [];

        public void Create(string shortcutPath, ShortcutTarget target) => throw new IOException(Message);

        public void Delete(string shortcutPath) => Deleted.Add(shortcutPath);
    }

    private sealed class RecordingRegistration : IUninstallRegistration
    {
        internal InstallRecord? Written { get; private set; }

        internal bool Deleted { get; private set; }

        public void Write(InstallRecord record) => Written = record;

        public void Delete() => Deleted = true;
    }
}
