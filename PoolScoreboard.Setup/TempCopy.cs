using System.IO;

namespace PoolScoreboard.Setup;

/// <summary>
/// The copy of this exe a removal hands its work to in %TEMP%, because a running exe cannot delete the folder it runs
/// from. One copy per hand-off: a single fixed name is one file two removals started together both write, and the
/// second failed with a file-in-use error naming a file the operator never asked about.
/// </summary>
/// <remarks>
/// Nothing here clears the copies earlier hand-offs left behind, though the folder collects them until the machine
/// reboots. A copy is only a file between this returning and its own <c>Process.Start</c>, so a second hand-off
/// sweeping the folder in that gap would delete the copy of a removal that was about to run it — the same collision,
/// moved a step later. Each copy instead moves itself aside at the next start, once its folder is really gone.
/// </remarks>
internal static class TempCopy
{
    internal const string FolderName = "PoolScoreboard Setup";

    /// <summary>
    /// Copies <paramref name="self" /> into <paramref name="folder" /> under a name only <paramref name="owner" />
    /// has, and answers with the path.
    /// </summary>
    internal static string Prepare(string folder, string self, int owner)
    {
        Directory.CreateDirectory(folder);

        var name = Path.GetFileNameWithoutExtension(Installer.UninstallerFileName);
        var copy = Path.Combine(folder, $"{name} {owner}.exe");
        File.Copy(self, copy, overwrite: true);

        return copy;
    }
}
