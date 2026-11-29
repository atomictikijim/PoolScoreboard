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

    private sealed class RecordingRegistration : IUninstallRegistration
    {
        internal InstallRecord? Written { get; private set; }

        internal bool Deleted { get; private set; }

        public void Write(InstallRecord record) => Written = record;

        public void Delete() => Deleted = true;
    }
}
