using System.IO;

namespace PoolScoreboard.Setup;

/// <summary>
/// The copy of this exe a removal hands its work to in %TEMP%, because a running exe cannot delete the folder it runs
/// from. One copy per hand-off: a single fixed name is one file two removals started together both write, and the
/// second failed with a file-in-use error naming a file the operator never asked about.
/// </summary>
internal static class TempCopy
{
    internal const string FolderName = "PoolScoreboard Setup";

    /// <summary>
    /// Copies <paramref name="self" /> into <paramref name="folder" /> under a name only <paramref name="owner" />
    /// has, and answers with the path. The copies earlier hand-offs left behind are cleared on the way: a finished one
    /// is only moved aside at its next start, so its file stays until the machine reboots — and one that cannot be
    /// deleted is another removal in progress, which is exactly what a copy of its own is for.
    /// </summary>
    internal static string Prepare(string folder, string self, int owner)
    {
        Directory.CreateDirectory(folder);

        var name = Path.GetFileNameWithoutExtension(Installer.UninstallerFileName);
        var copy = Path.Combine(folder, $"{name} {owner}.exe");
        File.Copy(self, copy, overwrite: true);

        foreach (var earlier in Directory.EnumerateFiles(folder, "*.exe"))
        {
            if (string.Equals(earlier, copy, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                File.Delete(earlier);
            }
            catch (IOException)
            {
                // In use: a removal is running it, and its folder is its own business.
            }
            catch (UnauthorizedAccessException)
            {
                // Not ours to take away; the next hand-off tries again.
            }
        }

        return copy;
    }
}
