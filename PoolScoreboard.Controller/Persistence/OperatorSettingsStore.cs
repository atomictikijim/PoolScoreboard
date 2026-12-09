using System.Diagnostics;
using System.IO;
using System.Text.Json;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>
/// Reads and writes the operator profile under <c>%AppData%\PoolScoreboard</c>.
/// End-cap icons are kept as files next to the JSON rather than inline: an icon is up to 1.5 MB of
/// base64, and the settings file is rewritten whenever the operator tweaks a colour or a name.
/// </summary>
internal sealed class OperatorSettingsStore
{
    private const string IconsFolderName = "icons";

    /// <summary>
    /// The shape of <c>settings.json</c>. The file has carried this number since it was first written; this build is
    /// the first to read it, so a file from a newer one is refused instead of being read as though it were ours and
    /// then rewritten without the fields that build added.
    /// </summary>
    private const int Version = 1;

    private readonly string _iconsFolder;

    /// <summary>
    /// Set by <see cref="Load"/> when the file it read was written by another version, and read by <see cref="Save"/> to
    /// keep that file and its artwork before writing. The save does not follow a read — the debounce timer writes
    /// straight through — so <see cref="KeepRefusedSettings"/> ends the refusal itself.
    /// </summary>
    private bool _refusedNewerSettings;

    public OperatorSettingsStore(string? rootFolder = null)
    {
        RootFolder = rootFolder ?? AppDataFolder.Root;
        _iconsFolder = Path.Combine(RootFolder, IconsFolderName);
        SettingsPath = Path.Combine(RootFolder, "settings.json");
    }

    public string RootFolder { get; }

    public string SettingsPath { get; }

    /// <summary>
    /// Where a settings file that could not be read is kept, so the next save cannot destroy the setup the
    /// operator had.
    /// </summary>
    public string CorruptSettingsPath => Path.Combine(
        Path.GetDirectoryName(SettingsPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(SettingsPath) + ".corrupt" + Path.GetExtension(SettingsPath));

    /// <summary>
    /// Where settings written by another version are kept when a save is about to replace them, so a build that cannot
    /// read the operator's setup is not the thing that deletes it.
    /// </summary>
    public string NewerSettingsPath => Path.Combine(
        Path.GetDirectoryName(SettingsPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(SettingsPath) + ".newer" + Path.GetExtension(SettingsPath));

    /// <summary>
    /// Where the artwork a refused settings file names is kept, under the names it refers to. Outside <c>icons\</c> on
    /// purpose: the next save writes <c>home.*</c> and <c>away.*</c> there and would otherwise replace it.
    /// </summary>
    public string NewerIconsFolder => Path.Combine(
        Path.GetDirectoryName(SettingsPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(SettingsPath) + ".newer.icons");

    public sealed record LoadedProfile(OperatorProfile Profile, string? HomeIconDataUri, string? AwayIconDataUri);

    /// <summary>
    /// Returns null when nothing has been saved yet, or when the file can't be used. A file refused for its version is
    /// remembered, because the next save would otherwise rewrite it in this build's shape; one that holds no profile
    /// is kept aside like a file that cannot be parsed.
    /// </summary>
    public LoadedProfile? Load()
    {
        _refusedNewerSettings = false;

        try
        {
            if (!File.Exists(SettingsPath))
                return null;

            var settings = JsonSerializer.Deserialize<PersistedSettings>(File.ReadAllText(SettingsPath), PersistenceJson.Options);
            if (settings is null)
                return null;

            if (settings.Version != Version)
            {
                // Left where it is: it may be a sound profile written by a newer build, and this one can neither read
                // it nor overwrite it with settings the operator never made.
                _refusedNewerSettings = true;
                Trace.TraceWarning(
                    $"The operator settings are version {settings.Version}; this build reads version {Version} and did not " +
                    $"read them. They will be kept as {Path.GetFileName(NewerSettingsPath)} if the app saves.");
                return null;
            }

            if (settings.Profile is null)
            {
                // A file with nothing to apply is one this build will not use, and the next save would replace it.
                var kept = PreserveUnreadableFile();
                Trace.TraceWarning(
                    "The operator settings hold no profile and were not used." +
                    (kept ? $" The file was kept as {Path.GetFileName(CorruptSettingsPath)} for recovery." : string.Empty));
                return null;
            }

            return new LoadedProfile(
                settings.Profile,
                ReadIcon(settings.HomeIcon),
                ReadIcon(settings.AwayIcon));
        }
        catch (Exception exception) when (exception is IOException
                                             or UnauthorizedAccessException
                                             or JsonException)
        {
            // Startup must not be blocked by an unreadable or hand-edited file, but it must not be silent
            // either, and the next save must not be the only place this file ends up.
            var preserved = PreserveUnreadableFile();
            Trace.TraceWarning(
                $"Could not read the operator settings: {exception.Message}" +
                (preserved ? $" The file was kept as {Path.GetFileName(CorruptSettingsPath)} for recovery." : string.Empty));
            return null;
        }
    }

    /// <summary>
    /// Moves a file that could not be read aside as <c>settings.corrupt.json</c>, replacing an older rejected
    /// copy. The operator's setup stays recoverable and the next save writes a fresh settings.json instead of
    /// overwriting the only copy of what they had. A file that cannot be moved — still held by whatever made
    /// the read fail — is left where it is; the warning already says the read failed.
    /// </summary>
    private bool PreserveUnreadableFile()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return false;

            File.Move(SettingsPath, CorruptSettingsPath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Moves settings this build refused for their version aside as <c>settings.newer.json</c>, with the artwork they
    /// name under <see cref="NewerIconsFolder"/>, replacing an older preserved copy, and ends the refusal. False when the
    /// file cannot be moved, and the caller then writes nothing.
    /// </summary>
    private bool KeepRefusedSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                File.Move(SettingsPath, NewerSettingsPath, overwrite: true);

            KeepRefusedIcons();
            _refusedNewerSettings = false;
            Trace.TraceWarning(
                $"The operator settings were written by another version; they were kept as " +
                $"{Path.GetFileName(NewerSettingsPath)} before this build saved over them.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(
                $"Could not keep the operator settings written by another version, so nothing was saved: " +
                exception.Message);
            return false;
        }
    }

    /// <summary>
    /// Moves each side's artwork out of <c>icons\</c> into <see cref="NewerIconsFolder"/>, keeping the names the preserved
    /// file refers to. Each file is moved independently: one that cannot be moved stays for the usual replacement
    /// instead of aborting the rest.
    /// </summary>
    private void KeepRefusedIcons()
    {
        try
        {
            if (!Directory.Exists(_iconsFolder))
                return;

            var files = Directory.GetFiles(_iconsFolder, "home.*")
                .Concat(Directory.GetFiles(_iconsFolder, "away.*"))
                .ToArray();
            if (files.Length == 0)
                return;

            Directory.CreateDirectory(NewerIconsFolder);

            foreach (var file in files)
            {
                try
                {
                    File.Move(file, Path.Combine(NewerIconsFolder, Path.GetFileName(file)), overwrite: true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Left behind deliberately: still better than skipping the whole save over one file.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The icons folder itself could not be read; the settings file was still kept.
        }
    }

    /// <summary>
    /// Saves, but never throws: this runs from the debounce timer, while the window is closing and again
    /// from <c>OnExit</c>, where a locked or full disk must not take the app down or skip the exit. Returns
    /// whether it wrote; a failure is logged, because the old file staying in place is otherwise
    /// indistinguishable from a successful save.
    /// </summary>
    public bool TrySave(OperatorProfile profile, string? homeIconDataUri, string? awayIconDataUri)
    {
        try
        {
            Save(profile, homeIconDataUri, awayIconDataUri);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Could not write the operator settings: {exception.Message}");
            return false;
        }
    }

    public void Save(OperatorProfile profile, string? homeIconDataUri, string? awayIconDataUri)
    {
        Directory.CreateDirectory(_iconsFolder);

        // Settings this build refused are kept before anything is written over them or their artwork is replaced.
        // Nothing is written when they cannot be kept: the operator's setup is worth more than this save.
        if (_refusedNewerSettings && !KeepRefusedSettings())
            throw new IOException(
                $"The settings written by another version could not be kept as {Path.GetFileName(NewerSettingsPath)}.");

        var settings = new PersistedSettings
        {
            Profile = profile,
            HomeIcon = WriteIcon("home", homeIconDataUri),
            AwayIcon = WriteIcon("away", awayIconDataUri)
        };

        // Write then move, flushed to the disk first (see DurableFile), so a crash mid-save leaves the previous
        // settings intact rather than a truncated file, and a power cut cannot publish a half-written profile.
        DurableFile.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, PersistenceJson.Options));
    }

    /// <summary>
    /// Writes this side's icon and returns what the settings file should record. A null/unusable
    /// data URI means the operator cleared the icon, so the cached file goes too. The new bytes are
    /// written before the old file is pruned: an unreadable icon must never destroy a good one that
    /// was already saved.
    /// </summary>
    private PersistedIcon? WriteIcon(string side, string? dataUri)
    {
        if (!EndCapIconData.TryParse(dataUri, out var mime, out var bytes))
        {
            DeleteIcons(side);
            return null;
        }

        var fileName = side + EndCapIconData.ExtensionFor(mime);
        var path = Path.Combine(_iconsFolder, fileName);

        // Through DurableFile like the JSON beside it: an icon the settings file names is either the previous
        // image or the new one, never a half-written file after a power cut.
        if (!HasSameBytes(path, bytes))
            DurableFile.WriteAllBytes(path, bytes);

        DeleteIcons(side, keep: fileName);
        return new PersistedIcon { File = fileName, Mime = mime };
    }

    private void DeleteIcons(string side, string? keep = null)
    {
        foreach (var existing in Directory.EnumerateFiles(_iconsFolder, side + ".*"))
        {
            if (string.Equals(Path.GetFileName(existing), keep, StringComparison.OrdinalIgnoreCase))
                continue;

            File.Delete(existing);
        }
    }

    private static bool HasSameBytes(string path, byte[] bytes)
    {
        try
        {
            return File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Unreadable is treated as "different": rewriting it is the next best attempt.
            return false;
        }
    }

    private string? ReadIcon(PersistedIcon? icon)
    {
        // GetFileName keeps a hand-edited settings file from pointing outside the icons folder, and
        // the mime is re-validated because it is echoed straight into a data URI.
        if (icon == null || string.IsNullOrEmpty(icon.File) || !EndCapIconData.IsSupportedMime(icon.Mime))
            return null;

        try
        {
            var path = Path.Combine(_iconsFolder, Path.GetFileName(icon.File));
            if (!File.Exists(path))
                return null;

            return EndCapIconData.ToDataUri(icon.Mime, File.ReadAllBytes(path));
        }
        catch (IOException)
        {
            return null;
        }
    }

    private sealed class PersistedSettings
    {
        public int Version { get; set; } = OperatorSettingsStore.Version;
        public OperatorProfile? Profile { get; set; }
        public PersistedIcon? HomeIcon { get; set; }
        public PersistedIcon? AwayIcon { get; set; }
    }

    private sealed class PersistedIcon
    {
        public string File { get; set; } = string.Empty;
        public string Mime { get; set; } = string.Empty;
    }
}
