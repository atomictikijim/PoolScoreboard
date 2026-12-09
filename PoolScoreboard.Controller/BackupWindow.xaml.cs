using System.Windows;
using PoolScoreboard.Controller.Persistence;

namespace PoolScoreboard.Controller;

/// <summary>
/// The one screen a backup is taken or put back from: two file choices and a status line, since a dialog box for a
/// result would be a second window to close for a sentence. The work behind both buttons lives in
/// <see cref="BackupService"/>, so this window only supplies the look, the paths and somewhere to say what happened.
/// </summary>
public partial class BackupWindow : Window
{
    private readonly BackupService _service;
    private readonly IBackupFilePicker _picker;
    private readonly Func<BackupLook> _look;

    internal BackupWindow(BackupService service, IBackupFilePicker picker, Func<BackupLook> look)
    {
        InitializeComponent();
        _service = service;
        _picker = picker;
        _look = look;
    }

    /// <summary>
    /// What an import put back, or null when nothing was imported — cancelled, refused, or nothing new. The caller
    /// applies it once the window has closed: this one can reach the files but not the game state.
    /// </summary>
    internal BackupRestore? Restored { get; private set; }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var path = _picker.AskWhereToSave(BackupStore.SuggestFileName(DateTimeOffset.Now));
        if (path is null)
            return;

        _service.TryExport(_look(), path, out var status);
        StatusText.Text = status;
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var path = _picker.AskWhichToOpen();
        if (path is null)
            return;

        Restored = _service.TryImport(path, out var status);
        StatusText.Text = status;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
