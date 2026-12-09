using System.Diagnostics;
using System.IO;
using System.Text.Json;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Persistence;

/// <summary>
/// The match in progress, kept as <c>match.json</c> under <c>%AppData%\PoolScoreboard</c> so a crash or a
/// forced restart mid-match doesn't cost the scores. It is small — a few numbers and a ball list — which is
/// what lets it be rewritten after every change, unlike the profile next to it, whose icon files are up to
/// 1.5 MB.
/// </summary>
internal sealed class MatchStateStore : IMatchSnapshotStore
{
    /// <summary>
    /// Serializes saves and deletes against each other. The debounce timer and <c>OnExit</c> can both reach this
    /// store at once — a point scored just before the app closes — and two writers sharing one temporary file
    /// would race: one moves it while the other is still writing, and the loser's snapshot is lost.
    /// </summary>
    private readonly object _sync = new();

    /// <summary>
    /// Set by <see cref="Load"/> when the snapshot it read was written by another version, and read by
    /// <see cref="TrySave"/> and <see cref="Delete"/> so neither removes a file this build could not read. Unlike
    /// the history, a save here does not follow a read — the autosave writes straight from its timer — so
    /// <see cref="KeepRefusedMatch"/> ends the refusal itself.
    /// </summary>
    private bool _refusedNewerMatch;

    public MatchStateStore(string? rootFolder = null)
    {
        RootFolder = rootFolder ?? AppDataFolder.Root;
        MatchPath = Path.Combine(RootFolder, "match.json");
    }

    public string RootFolder { get; }

    public string MatchPath { get; }

    /// <summary>
    /// Where a match file that could not be read is kept, so a later save cannot destroy the only copy of a
    /// match that was still in progress.
    /// </summary>
    public string CorruptMatchPath => Path.Combine(
        Path.GetDirectoryName(MatchPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(MatchPath) + ".corrupt" + Path.GetExtension(MatchPath));

    /// <summary>
    /// Where a snapshot written by another version is kept when a save or a delete is about to remove it, so a build
    /// that cannot resume a match is not the thing that ends it.
    /// </summary>
    public string NewerMatchPath => Path.Combine(
        Path.GetDirectoryName(MatchPath) ?? string.Empty,
        Path.GetFileNameWithoutExtension(MatchPath) + ".newer" + Path.GetExtension(MatchPath));

    /// <summary>
    /// Returns null when no match was saved, or when the file can't be used. A file refused for its version is
    /// remembered, because the next save or delete of this build would otherwise write over it or remove it.
    /// </summary>
    public ResumableMatch? Load()
    {
        _refusedNewerMatch = false;

        try
        {
            if (!File.Exists(MatchPath))
                return null;

            var match = JsonSerializer.Deserialize<ResumableMatch>(File.ReadAllText(MatchPath), PersistenceJson.Options);
            if (match == null)
                return null;

            if (match.FileVersion != ResumableMatch.Version)
            {
                // Left where it is rather than moved aside: it may be a sound match written by a newer build,
                // and this one can neither read it nor overwrite it with a snapshot it doesn't understand.
                _refusedNewerMatch = true;
                Trace.TraceWarning(
                    $"The saved match is version {match.FileVersion}; this build reads version " +
                    $"{ResumableMatch.Version} and did not resume it. It will be kept as " +
                    $"{Path.GetFileName(NewerMatchPath)} if this build saves or clears the match.");
                return null;
            }

            return match;
        }
        catch (Exception exception) when (exception is IOException
                                             or UnauthorizedAccessException
                                             or JsonException)
        {
            // Startup must not be blocked by an unreadable or hand-edited file, but it must not be silent
            // either — and the next save must not be the only place this file ends up.
            var preserved = PreserveUnreadableFile();
            Trace.TraceWarning(
                $"Could not read the saved match: {exception.Message}" +
                (preserved ? $" The file was kept as {Path.GetFileName(CorruptMatchPath)} for recovery." : string.Empty));
            return null;
        }
    }

    /// <summary>
    /// Saves, but never throws: this runs from the debounce timer and again from <c>OnExit</c>, where a locked
    /// or full disk must not take the app down mid-match. Returns whether it wrote; a failure is logged,
    /// because the previous snapshot staying in place is otherwise indistinguishable from a successful save. A
    /// snapshot this build refused is kept first, and nothing is written when it cannot be kept.
    /// </summary>
    public bool TrySave(ResumableMatch match)
    {
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(RootFolder);

                if (_refusedNewerMatch && !KeepRefusedMatch())
                    return false;

                // Write then move, flushed to the disk first (see DurableFile): a crash mid-save leaves the
                // previous snapshot intact rather than a truncated file, and a power cut cannot publish a file
                // whose contents were still in the OS cache.
                DurableFile.WriteAllText(MatchPath, JsonSerializer.Serialize(match, PersistenceJson.Options));
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Could not write the saved match: {exception.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// Removes the snapshot when the state is back at setup, so a finished or reset match is not resumed on
    /// the next launch. Safe when there is no file, and a failure only costs a stale resume, not a session. A
    /// snapshot written by another version it refused to read is kept aside rather than deleted: a reset at setup
    /// is not a reason to throw away a match a newer build saved.
    /// </summary>
    public void Delete()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(MatchPath))
                    return;

                if (_refusedNewerMatch && !KeepRefusedMatch())
                    return;

                File.Delete(MatchPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Could not delete the saved match: {exception.Message}");
            }
        }
    }

    /// <summary>
    /// Moves a snapshot this build refused for its version aside as <c>match.newer.json</c>, replacing an older
    /// preserved copy, and ends the refusal. False when it cannot be moved, and the caller then writes and deletes
    /// nothing: a match this build cannot resume is worth more than the one that would take its place.
    /// </summary>
    private bool KeepRefusedMatch()
    {
        try
        {
            if (!File.Exists(MatchPath))
                return true;

            File.Move(MatchPath, NewerMatchPath, overwrite: true);
            _refusedNewerMatch = false;
            Trace.TraceWarning(
                $"The saved match was written by another version; it was kept as " +
                $"{Path.GetFileName(NewerMatchPath)} before this build removed it.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(
                $"Could not keep the saved match written by another version, so nothing was written: " +
                exception.Message);
            return false;
        }
    }

    /// <summary>
    /// Moves a file that could not be read aside as <c>match.corrupt.json</c>, replacing an older rejected
    /// copy. A file that cannot be moved — still held by whatever made the read fail — is left where it is.
    /// </summary>
    private bool PreserveUnreadableFile()
    {
        try
        {
            if (!File.Exists(MatchPath))
                return false;

            File.Move(MatchPath, CorruptMatchPath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
