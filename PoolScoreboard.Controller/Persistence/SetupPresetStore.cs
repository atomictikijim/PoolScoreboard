using System.Diagnostics;
using System.IO;
using System.Text.Json;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>
/// The saved setups, kept as <c>presets.json</c> under <c>%AppData%\PoolScoreboard</c> — read at startup into the
/// picker on Match Setup, and rewritten whole after a save or a delete through <see cref="DurableFile"/>, so a crash
/// mid-write leaves the previous presets rather than a truncated file.
/// <para>
/// Read-modify-write, so the two writers (save and delete) take a lock: there is one writer by construction, but a
/// double-clicked button is enough to overlap them.
/// </para>
/// <para>
/// A file this build will not read is never quietly replaced. One it cannot parse is moved to
/// <c>presets.corrupt.json</c> as it is read; one another version wrote is left where that version left it, and is
/// kept as <c>presets.newer.json</c> at the moment a save would otherwise write over it.
/// </para>
/// </summary>
internal sealed class SetupPresetStore
{
    private readonly object _sync = new();

    /// <summary>
    /// Set by <see cref="Load"/> when the file it read was written by another version, and read by
    /// <see cref="TrySave"/> to keep that file before writing. Every save here is a read-modify-write under
    /// <see cref="_sync"/>, so the read that sets this is the one the save is about, and the next read clears it.
    /// </summary>
    private bool _refusedNewerPresets;

    public SetupPresetStore(string? rootFolder = null)
    {
        RootFolder = rootFolder ?? AppDataFolder.Root;
        PresetsPath = Path.Combine(RootFolder, "presets.json");
    }

    public string RootFolder { get; }

    public string PresetsPath { get; }

    /// <summary>
    /// Where a preset list that could not be read is kept, so the next save cannot destroy the only copy of the
    /// operator's venues.
    /// </summary>
    public string CorruptPresetsPath => Path.Combine(
        Path.GetDirectoryName(PresetsPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(PresetsPath) + ".corrupt.json");

    /// <summary>
    /// Where a preset list written by another version is kept when a save is about to replace it, so a build that
    /// cannot read a venue is not the thing that deletes it.
    /// </summary>
    public string NewerPresetsPath => Path.Combine(
        Path.GetDirectoryName(PresetsPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(PresetsPath) + ".newer.json");

    /// <summary>
    /// The saved presets, or an empty library when nothing has been saved yet, when the file cannot be used, or when it
    /// was written by another version. Empty rather than throwing because a broken preset file must not stop a match
    /// being set up by hand; the log says what happened.
    /// <para>
    /// An empty library is also what the next save would write, which is why a file refused for its version is
    /// remembered: <see cref="TrySave"/> keeps it as <see cref="NewerPresetsPath"/> before that write.
    /// </para>
    /// </summary>
    public PresetLibrary Load()
    {
        _refusedNewerPresets = false;

        try
        {
            if (!File.Exists(PresetsPath))
                return new PresetLibrary();

            var library = JsonSerializer.Deserialize<PresetLibrary>(File.ReadAllText(PresetsPath), PersistenceJson.Options);
            if (library is null)
                return new PresetLibrary();

            if (library.FileVersion != PresetLibrary.Version)
            {
                // Left in place: it may be a sound file from a newer build, and this one can neither read it nor
                // overwrite it with a list it does not understand.
                _refusedNewerPresets = true;
                Trace.TraceWarning(
                    $"The saved presets are version {library.FileVersion}; this build reads version " +
                    $"{PresetLibrary.Version} and did not read them. They will be kept as " +
                    $"{Path.GetFileName(NewerPresetsPath)} if a preset is saved.");
                return new PresetLibrary();
            }

            // A hand-edited file could name no list at all.
            library.Presets ??= new();
            return library;
        }
        catch (Exception exception) when (exception is IOException
                                             or UnauthorizedAccessException
                                             or JsonException)
        {
            var preserved = PreserveUnreadableFile();
            Trace.TraceWarning(
                $"Could not read the setup presets: {exception.Message}" +
                (preserved ? $" The file was kept as {Path.GetFileName(CorruptPresetsPath)} for recovery." : string.Empty));
            return new PresetLibrary();
        }
    }

    /// <summary>
    /// Saves <paramref name="preset"/> under its name — replacing the entry that name already holds — and returns the
    /// stored preset, or null when it could not be stored (a blank name, a full library, a file that cannot be written).
    /// Never throws: this runs from a button press, where a locked or full disk must not take the app down.
    /// </summary>
    public SetupPreset? TryUpsert(SetupPreset preset)
    {
        lock (_sync)
        {
            var library = Load();
            var stored = library.Upsert(preset);
            if (stored is null)
                return null;

            return TrySave(library) ? stored : null;
        }
    }

    /// <summary>
    /// Removes the preset saved under <paramref name="name"/> and rewrites the rest, returning false when the library
    /// held no such preset or could not be written.
    /// </summary>
    public bool TryDelete(string? name)
    {
        lock (_sync)
        {
            var library = Load();
            return library.Forget(name) && TrySave(library);
        }
    }

    /// <summary>
    /// Rewrites the whole library, through the temporary file <see cref="DurableFile"/> uses. Returns false, and writes
    /// nothing, when the file this build read and refused cannot be kept first.
    /// </summary>
    public bool TrySave(PresetLibrary library)
    {
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(RootFolder);

                // The library handed here was built from what Load returned, which is empty for a refused file:
                // writing it would be the save that deletes presets this build could not even read.
                if (_refusedNewerPresets && !KeepRefusedLibrary())
                    return false;

                DurableFile.WriteAllText(PresetsPath, JsonSerializer.Serialize(library, PersistenceJson.Options));
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Could not write the setup presets: {exception.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// Moves a preset list this build refused for its version aside as <c>presets.newer.json</c>, replacing an older
    /// preserved copy, so the save that follows can write without destroying it. False when it cannot be moved, and the
    /// caller then writes nothing: a venue this build cannot read is worth more than the one that would take its place.
    /// </summary>
    private bool KeepRefusedLibrary()
    {
        try
        {
            if (!File.Exists(PresetsPath))
                return true;

            File.Move(PresetsPath, NewerPresetsPath, overwrite: true);
            Trace.TraceWarning(
                $"The saved presets were written by another version; they were kept as " +
                $"{Path.GetFileName(NewerPresetsPath)} before this build saved over them.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(
                $"Could not keep the saved presets written by another version, so nothing was saved: " +
                exception.Message);
            return false;
        }
    }

    /// <summary>
    /// Moves a file that could not be read aside as <c>presets.corrupt.json</c>, replacing an older rejected copy. A file
    /// that cannot be moved — still held by whatever made the read fail — is left where it is.
    /// </summary>
    private bool PreserveUnreadableFile()
    {
        try
        {
            if (!File.Exists(PresetsPath))
                return false;

            File.Move(PresetsPath, CorruptPresetsPath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
