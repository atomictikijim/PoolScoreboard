using System.IO;
using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The window itself: two buttons and a status line. The files are the service's business and are asked in
/// <see cref="BackupServiceTests"/>; what this holds is the wiring an operator presses — the path the dialog returns is
/// the file written, and the sentence the window shows is the one the service gave it.
/// <para>
/// The two dialogs are the one part of this feature no test can press, so they sit behind
/// <see cref="IBackupFilePicker"/>; everything else runs on the shared WPF thread against the app's theme.
/// </para>
/// </summary>
public sealed class BackupWindowTests
{
    [Fact]
    public void ExportWritesTheFileTheDialogChose_AndImportPutsItBack()
    {
        using var source = new TempFolder();
        using var target = new TempFolder();
        var backup = Path.Combine(source.Path, "backup.json");
        var profile = new OperatorProfile { OverlayPort = 52400 };

        var (exported, imported, restored) = WpfTestThread.WithWindowBudget(() =>
        {
            var exportStatus = ShowAndPress(
                new BackupService(source.Path),
                new FakePicker(save: backup, open: null),
                profile,
                "ExportButton");

            var importWindow = CreateWindow(
                new BackupService(target.Path),
                new FakePicker(save: null, open: backup),
                profile);
            string importStatus;
            BackupRestore? restore;
            try
            {
                importWindow.Show();
                importWindow.UpdateLayout();
                Click(importWindow, "ImportButton");
                importStatus = Status(importWindow);
                restore = importWindow.Restored;
            }
            finally
            {
                importWindow.Close();
            }

            return (exportStatus, importStatus, restore);
        });

        Assert.True(File.Exists(backup), "the export wrote no file");
        Assert.Contains("Exported the look", exported);
        Assert.NotNull(restored);
        Assert.Contains("Imported the look", imported);
        Assert.Equal(52400, new OperatorSettingsStore(target.Path).Load()!.Profile.OverlayPort);
    }

    /// <summary>A cancelled dialog writes nothing and says nothing — the window keeps its opening line.</summary>
    [Fact]
    public void ACancelledDialogLeavesTheFolderAndTheStatusLineAsTheyWere()
    {
        using var target = new TempFolder();

        var status = WpfTestThread.WithWindowBudget(() =>
            ShowAndPress(new BackupService(target.Path), new FakePicker(save: null, open: null), new OperatorProfile(), "ImportButton"));

        Assert.Contains("Choose Export", status);
        Assert.False(File.Exists(Path.Combine(target.Path, "settings.json")));
    }

    private static string ShowAndPress(BackupService service, IBackupFilePicker picker, OperatorProfile profile, string button)
    {
        var window = CreateWindow(service, picker, profile);

        try
        {
            window.Show();
            window.UpdateLayout();
            Click(window, button);
            return Status(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static BackupWindow CreateWindow(BackupService service, IBackupFilePicker picker, OperatorProfile profile) =>
        new(service, picker, () => new BackupLook(profile, null, null));

    private static void Click(BackupWindow window, string button) =>
        ((Button)window.FindName(button)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string Status(BackupWindow window) => ((TextBlock)window.FindName("StatusText")).Text;

    private sealed class FakePicker : IBackupFilePicker
    {
        private readonly string? _save;
        private readonly string? _open;

        public FakePicker(string? save, string? open)
        {
            _save = save;
            _open = open;
        }

        public string? AskWhereToSave(string suggestedFileName) => _save;

        public string? AskWhichToOpen() => _open;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "poolscoreboard-backup-window-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // A leftover folder under the system temp folder is not worth failing a passing test over.
            }
        }
    }
}
