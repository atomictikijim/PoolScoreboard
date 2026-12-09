using System.IO;
using System.Text.Json;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>What reading a backup file came to.</summary>
internal enum BackupReadStatus
{
    /// <summary>A backup this build can import.</summary>
    Ok,

    /// <summary>Nothing at that path.</summary>
    Missing,

    /// <summary>Not a backup, or a file that cannot be read — the detail says which.</summary>
    Unreadable,

    /// <summary>A backup another build wrote; this one can neither read it nor write its own shape over it.</summary>
    OtherVersion,

    /// <summary>A sound file that holds nothing to put back.</summary>
    Empty
}

/// <summary>What <see cref="BackupStore.Read"/> found, and the sentence to show the operator when it is not <see cref="BackupReadStatus.Ok"/>.</summary>
internal sealed record BackupRead(BackupReadStatus Status, BackupBundle? Bundle, string Detail)
{
    public static BackupRead Ok(BackupBundle bundle) => new(BackupReadStatus.Ok, bundle, string.Empty);
}

/// <summary>
/// The one file an export writes and an import reads. It lives where the operator puts it rather than under
/// <c>%AppData%</c> — a backup that never leaves the folder it backs up is no defence against a rebuild — and it is
/// written through <see cref="DurableFile"/> like everything else, so a crash mid-export leaves no half file where
/// the operator expects a season.
/// <para>
/// Reading refuses in the same two ways the other stores do: a file that cannot be parsed is unreadable, and one
/// another version wrote is refused rather than read as though it were this build's shape.
/// </para>
/// </summary>
internal sealed class BackupStore
{
    /// <summary>
    /// The name offered in the save dialog: the day it was taken, so a second export the same evening does not
    /// silently replace the first without the operator seeing the name.
    /// </summary>
    public static string SuggestFileName(DateTimeOffset now) =>
        $"poolscoreboard-backup-{now.LocalDateTime:yyyy-MM-dd}.json";

    public bool TryWrite(string path, BackupBundle bundle, out string detail)
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);

            DurableFile.WriteAllText(path, JsonSerializer.Serialize(bundle, PersistenceJson.Options));
            detail = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            detail = $"The backup could not be written: {exception.Message}";
            return false;
        }
    }

    public BackupRead Read(string path)
    {
        if (!File.Exists(path))
            return new BackupRead(BackupReadStatus.Missing, null, $"There is no file at {path}.");

        BackupBundle? bundle;
        try
        {
            bundle = JsonSerializer.Deserialize<BackupBundle>(File.ReadAllText(path), PersistenceJson.Options);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new BackupRead(BackupReadStatus.Unreadable, null, $"That file is not a backup: {exception.Message}");
        }

        if (bundle is null)
            return new BackupRead(BackupReadStatus.Unreadable, null, "That file is not a backup: it holds nothing.");

        if (!bundle.IsFromThisVersion)
        {
            return new BackupRead(
                BackupReadStatus.OtherVersion,
                null,
                $"That backup is version {bundle.FileVersion}; this build imports version {BackupBundle.Version}. " +
                "It was left as it is — update the app to import it.");
        }

        return bundle.HasAnything
            ? BackupRead.Ok(bundle)
            : new BackupRead(BackupReadStatus.Empty, null, "That backup holds no look, players or matches to import.");
    }
}
