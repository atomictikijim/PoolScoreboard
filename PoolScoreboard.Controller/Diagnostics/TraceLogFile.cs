using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace PoolScoreboard.Controller.Diagnostics;

/// <summary>
/// Appends everything written to <see cref="Trace"/> to a log file, so a warning raised while the app is
/// shutting down — when there is no window left to show it in — can still be read afterwards. The file is
/// opened, appended to and closed per line rather than held open, so the log stays readable by any tool
/// while the app is running and no handle survives a crash.
/// </summary>
public sealed class TraceLogFile : TraceListener
{
    /// <summary>
    /// Roughly a year of warnings for this app: the cap exists so an install that runs for months cannot
    /// accumulate an unbounded file, not to bound any realistic session.
    /// </summary>
    public const long DefaultRotateBeyondBytes = 1 << 20;

    /// <summary>
    /// How long a rotated log is kept. A week's worth, because a fault is often noticed a few sessions after
    /// it happened and one previous run was not enough to find it in; an install that runs daily then holds
    /// about seven small files rather than growing a collection for ever.
    /// </summary>
    public static readonly TimeSpan DefaultRetentionAge = TimeSpan.FromDays(7);

    private readonly object _gate = new();
    private readonly string _logPath;
    private readonly long _rotateBeyondBytes;
    private readonly TimeSpan _retentionAge;
    private bool _disposed;

    /// <summary>
    /// Trace raises a warning as two calls — the "source Warning: id :" prefix through <see cref="Write"/>,
    /// then the message through <see cref="WriteLine"/>. Holding the prefix keeps that one line in the log
    /// instead of a stray half-line above every warning. Bounded, because nothing promises a <c>Write</c>
    /// will be followed by a <c>WriteLine</c>: past this length the prefix is written out on its own rather
    /// than accumulating for the life of the process or gluing itself to an unrelated later line.
    /// </summary>
    private const int PendingFlushLength = 512;

    private string _pending = string.Empty;

    public TraceLogFile(
        string logPath,
        long rotateBeyondBytes = DefaultRotateBeyondBytes,
        TimeSpan? retentionAge = null)
    {
        _logPath = logPath;
        _rotateBeyondBytes = rotateBeyondBytes;
        _retentionAge = retentionAge ?? DefaultRetentionAge;
    }

    /// <summary>
    /// Forgets the runs past their age, rotates an oversized log out of the way, then starts listening. A log
    /// that cannot be opened never stops the app from starting: diagnostics must not be the reason startup
    /// fails, so the listener just goes quiet.
    /// </summary>
    public void Attach()
    {
        ForgetOlderRuns();
        RotateIfTooLarge();

        try
        {
            var folder = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The per-line writes will fail and stay quiet; nothing else to do here.
        }

        Trace.Listeners.Add(this);
        WriteLine("--- Controller started ---");
    }

    public override void Write(string? message)
    {
        if (message == null)
            return;

        lock (_gate)
        {
            if (_disposed)
                return;

            _pending += message;
            if (_pending.Length >= PendingFlushLength)
            {
                var held = _pending;
                _pending = string.Empty;
                Append(held);
            }
        }
    }

    public override void WriteLine(string? message)
    {
        // Trace serialises listener calls, but this class does not rely on it: rotation and two app
        // instances can share the file, and an append interleaved mid-line would be unreadable.
        lock (_gate)
        {
            if (_disposed)
                return;

            var line = _pending + message;
            _pending = string.Empty;
            Append(line);
        }
    }

    /// <summary>Writes one timestamped line. Callers hold <see cref="_gate"/>.</summary>
    private void Append(string line)
    {
        try
        {
            using var stream = new FileStream(
                _logPath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete);
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write($"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing a log line must not take the app down mid-stream.
        }
    }

    /// <summary>
    /// Moves an oversized log aside under a name that says when it was last written
    /// (<c>controller.2026-12-09-191412.log</c>), so it joins the earlier runs instead of replacing the only
    /// one kept. If the move fails the current log is appended to and simply stays large — the alternative is
    /// losing it.
    /// </summary>
    private void RotateIfTooLarge()
    {
        try
        {
            var file = new FileInfo(_logPath);
            if (!file.Exists || file.Length <= _rotateBeyondBytes)
                return;

            File.Move(_logPath, RotatedPathFor(file.LastWriteTime));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Appending to the big log beats both losing it and refusing to start.
        }
    }

    /// <summary>
    /// The name a log rotated out now would take: its own last write, to the second, with a counter only if a
    /// run that ended in that same second is already filed. Two sessions inside one second is what a test
    /// does, not what an operator does, but a name that overwrote its neighbour would lose a run silently.
    /// </summary>
    private string RotatedPathFor(DateTime lastWritten)
    {
        var folder = Path.GetDirectoryName(_logPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(_logPath);
        var extension = Path.GetExtension(_logPath);
        var stamp = lastWritten.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);

        var path = Path.Combine(folder, $"{stem}.{stamp}{extension}");
        for (var copy = 2; File.Exists(path); copy++)
            path = Path.Combine(folder, $"{stem}.{stamp}-{copy}{extension}");

        return path;
    }

    /// <summary>
    /// Deletes rotated logs whose last write is older than the retention age, so an install that has run for
    /// months holds a week of sessions rather than all of them. The files are matched by name rather than
    /// listed in a manifest, which is also what retires the single <c>controller.old.log</c> that earlier
    /// builds left behind. A delete that fails leaves the file in place: the folder growing is the lesser
    /// fault, and startup must not fail over it.
    /// </summary>
    private void ForgetOlderRuns()
    {
        try
        {
            var folder = Path.GetDirectoryName(_logPath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return;

            var pattern = $"{Path.GetFileNameWithoutExtension(_logPath)}.*{Path.GetExtension(_logPath)}";
            var oldestKept = DateTime.UtcNow - _retentionAge;

            foreach (var path in Directory.GetFiles(folder, pattern))
            {
                if (File.GetLastWriteTimeUtc(path) < oldestKept)
                    File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The logs the operator already has are worth more than a tidy folder.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Removed before taking _gate on purpose: Trace holds its own global lock while calling a
            // listener, so both paths take the same locks in the same order and cannot deadlock.
            Trace.Listeners.Remove(this);

            lock (_gate)
            {
                // A prefix with no line after it is dropped: half a warning is worse than none.
                _pending = string.Empty;
                _disposed = true;
            }
        }

        base.Dispose(disposing);
    }
}
