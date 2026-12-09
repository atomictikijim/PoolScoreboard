using Microsoft.Win32;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>
/// The two file choices a backup makes, behind an interface so the window can be driven in a test without opening a
/// system dialog — a dialog is the one part of this feature no unit test can press.
/// </summary>
internal interface IBackupFilePicker
{
    /// <summary>Where to write a new backup, or null when the operator cancelled.</summary>
    string? AskWhereToSave(string suggestedFileName);

    /// <summary>Which backup to read, or null when the operator cancelled.</summary>
    string? AskWhichToOpen();
}

internal sealed class BackupFilePicker : IBackupFilePicker
{
    private const string Filter = "PoolScoreboard backup (*.json)|*.json|All files (*.*)|*.*";

    public string? AskWhereToSave(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export a PoolScoreboard backup",
            FileName = suggestedFileName,
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            Filter = Filter
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskWhichToOpen()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import a PoolScoreboard backup",
            DefaultExt = ".json",
            CheckFileExists = true,
            Filter = Filter
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
