using System.Diagnostics;
using System.IO;

namespace PoolScoreboard.Setup;

/// <summary>
/// The copy of this exe a removal hands its work to in %TEMP%, because a running exe cannot delete the folder it runs
/// from. One copy per hand-off: a single fixed name is one file two removals started together both write, and the
/// second failed with a file-in-use error naming a file the operator never asked about.
/// </summary>
/// <remarks>
/// The copies earlier hand-offs leave are cleared by age, not by "not running": a copy is only a file between this
/// returning and its own <see cref="Start" />, so sweeping everything unlocked would take away another removal's copy
/// in that gap, and a lock says nothing for the same reason. Each copy is stamped with the moment it was made, and one
/// a day old cannot be a removal that is still going — so the next hand-off takes it away, which is the way out for a
/// removal that ended without doing so.
/// </remarks>
internal static class TempCopy
{
    internal const string FolderName = "PoolScoreboard Setup";

    /// <summary>
    /// How long a copy is given before a later hand-off may take it away. A removal runs for seconds, so anything a day
    /// old is a copy whose own removal ended without clearing up.
    /// </summary>
    private static readonly TimeSpan WorthKeeping = TimeSpan.FromDays(1);

    /// <summary>Where the copies go: one folder, so the next hand-off can find the ones to clear.</summary>
    internal static string Folder => Path.Combine(Path.GetTempPath(), FolderName);

    /// <summary>
    /// Copies <paramref name="self" /> into <paramref name="folder" /> under a name only <paramref name="owner" />
    /// has, and answers with the path.
    /// </summary>
    internal static string Prepare(string folder, string self, int owner)
    {
        Directory.CreateDirectory(folder);
        ClearEarlier(folder, DateTime.UtcNow - WorthKeeping);

        var name = Path.GetFileNameWithoutExtension(Installer.UninstallerFileName);
        var copy = Path.Combine(folder, $"{name} {owner}.exe");
        File.Copy(self, copy, overwrite: true);

        // A copy carries the setup exe's own timestamps, and the download in a Downloads folder can be days old: the
        // age this file is judged by has to be when the hand-off happened, not when the build was made.
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow);
        return copy;
    }

    /// <summary>
    /// Starts the copy that does the removal, with <paramref name="starter" /> handed the command line — which is how a
    /// test asks what happens when it cannot start — and takes the copy away again if it does not: one that never ran
    /// is 146 MB of nothing in %TEMP%, with no process behind it and nothing that would ever come for it.
    /// </summary>
    internal static void Start(string copy, string arguments, Func<ProcessStartInfo, Process?> starter)
    {
        try
        {
            var started = starter(new ProcessStartInfo(copy, arguments) { UseShellExecute = false })
                ?? throw new InvalidOperationException("The uninstaller could not be started.");

            started.Dispose();
        }
        catch
        {
            Discard(copy);
            throw;
        }
    }

    /// <summary>
    /// Takes a copy away and says nothing when it cannot: the failure it is being taken away for is the one worth
    /// reporting, and a copy in use is another removal still running it.
    /// </summary>
    private static void Discard(string copy)
    {
        try
        {
            File.Delete(copy);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void ClearEarlier(string folder, DateTime cutoff)
    {
        foreach (var earlier in Directory.EnumerateFiles(folder, "*.exe"))
        {
            if (File.GetLastWriteTimeUtc(earlier) >= cutoff)
                continue;

            Discard(earlier);
        }
    }
}
