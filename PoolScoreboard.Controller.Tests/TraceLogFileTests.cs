using System.Diagnostics;
using System.Globalization;
using System.IO;
using PoolScoreboard.Controller.Diagnostics;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Real files in a throwaway folder, like the other persistence tests: the point of this listener is the
/// file on disk, so asserting against a mock would prove nothing.
/// </summary>
public sealed class TraceLogFileTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-trace-tests", Guid.NewGuid().ToString("n"));

    private string LogPath => Path.Combine(_root, "controller.log");

    /// <summary>The logs a rotation filed beside the current one: the dated names this build writes.</summary>
    private string[] RotatedLogs() => Directory.Exists(_root)
        ? Directory.GetFiles(_root, "controller.*.log")
        : Array.Empty<string>();

    [Fact]
    public void Attach_WritesTraceOutputToTheLogFile()
    {
        using (var log = new TraceLogFile(LogPath))
        {
            log.Attach();
            Trace.TraceWarning("Overlay host did not stop within 2s; shutting down anyway.");
        }

        var text = File.ReadAllText(LogPath);

        Assert.Contains("Overlay host did not stop within 2s", text);
        Assert.Contains("Controller started", text);
    }

    [Fact]
    public void Attach_LeavesTheLogReadableWhileItIsStillAttached()
    {
        using (var log = new TraceLogFile(LogPath))
        {
            log.Attach();
            Trace.TraceWarning("readable while running");

            // The ordinary reader a person or tool would use: FileShare.Read, which fails against a held
            // writer. This is the whole point of appending per line.
            var lines = File.ReadAllLines(LogPath);
            // Exactly one line, and it carries Trace's "source Warning: id :" prefix: the prefix and the
            // message are merged, not a stray half-line above every warning.
            var warning = Assert.Single(lines.Where(line => line.Contains("readable while running")));
            Assert.Contains("Warning:", warning);
            Assert.StartsWith("20", warning);
        }
    }

    [Fact]
    public void WriteWithoutALineBreak_IsFlushedInsteadOfHeldForever()
    {
        var fragment = new string('z', 600);

        using (var log = new TraceLogFile(LogPath))
        {
            log.Attach();
            log.Write(fragment);

            // A Write with no WriteLine behind it still has to reach the file rather than sitting in memory.
            Assert.Contains(fragment, File.ReadAllText(LogPath));

            Trace.TraceWarning("later warning");
        }

        // And the flushed fragment must not glue itself onto the next warning.
        var warning = File.ReadAllLines(LogPath).Single(line => line.Contains("later warning"));
        Assert.DoesNotContain("zzz", warning);
    }

    [Fact]
    public void Attach_AppendsToAnExistingLogRatherThanReplacingIt()
    {
        using (var first = new TraceLogFile(LogPath))
        {
            first.Attach();
            Trace.TraceWarning("first session warning");
        }

        using (var second = new TraceLogFile(LogPath))
        {
            second.Attach();
            Trace.TraceWarning("second session warning");
        }

        var text = File.ReadAllText(LogPath);

        Assert.Contains("first session warning", text);
        Assert.Contains("second session warning", text);
    }

    [Fact]
    public void Dispose_StopsListeningAndReleasesTheFile()
    {
        var log = new TraceLogFile(LogPath);
        log.Attach();
        Assert.Contains(log, Listeners());

        log.Dispose();

        Assert.DoesNotContain(log, Listeners());
                    // Deleting the file proves no handle is left holding it.
        File.Delete(LogPath);
        Assert.False(File.Exists(LogPath));
    }

    [Fact]
    public void Attach_StaysQuietWhenTheLogCannotBeOpened()
    {
        // A directory where the file should be: opening the stream fails, listening still succeeds.
        Directory.CreateDirectory(LogPath);

        using (var log = new TraceLogFile(LogPath))
        {
            log.Attach();
            Assert.Contains(log, Listeners());
            Trace.TraceWarning("this line has nowhere to go");
        }

        Assert.True(Directory.Exists(LogPath));
    }

    [Fact]
    public void Attach_RotatesAnOversizedLogToADatedFile()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(LogPath, new string('x', 200) + "old session tail");

        using (var log = new TraceLogFile(LogPath, rotateBeyondBytes: 64))
        {
            log.Attach();
            Trace.TraceWarning("new session warning");
        }

        var rotated = Assert.Single(RotatedLogs());
        Assert.Contains("old session tail", File.ReadAllText(rotated));
        var current = File.ReadAllText(LogPath);
        Assert.Contains("new session warning", current);
        Assert.DoesNotContain("old session tail", current);
    }

    [Fact]
    public void Attach_NamesARotatedLogAfterTheRunThatWroteIt()
    {
        // The name is what tells an operator which session a file is when the folder holds a week of them.
        Directory.CreateDirectory(_root);
        File.WriteAllText(LogPath, new string('x', 200) + "old session tail");
        File.SetLastWriteTime(LogPath, new DateTime(2026, 12, 3, 19, 14, 12, DateTimeKind.Local));

        using (var log = new TraceLogFile(LogPath, rotateBeyondBytes: 64))
            log.Attach();

        var rotated = Assert.Single(RotatedLogs());
        Assert.Equal("controller.2026-12-03-191412.log", Path.GetFileName(rotated));
    }

    [Fact]
    public void Attach_KeepsASecondRunThatEndedInTheSameSecond()
    {
        // Two sessions can end inside one second, and a name that overwrote its neighbour would lose a run
        // without saying so: the second rotation has to take the next free name.
        //
        // Recent, not a fixed date: the sweep that runs before the second rotation deletes rotated logs older than a
        // week, so a pinned instant goes stale and takes the first filing with it once the calendar moves on.
        Directory.CreateDirectory(_root);
        var lastWritten = DateTime.Now.AddMinutes(-5);
        lastWritten = lastWritten.AddTicks(-(lastWritten.Ticks % TimeSpan.TicksPerSecond));
        var stamp = lastWritten.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);

        File.WriteAllText(LogPath, new string('x', 200) + "first session tail");
        File.SetLastWriteTime(LogPath, lastWritten);
        using (var first = new TraceLogFile(LogPath, rotateBeyondBytes: 64))
            first.Attach();

        File.WriteAllText(LogPath, new string('y', 200) + "second session tail");
        File.SetLastWriteTime(LogPath, lastWritten);
        using (var second = new TraceLogFile(LogPath, rotateBeyondBytes: 64))
            second.Attach();

        Assert.Equal(2, RotatedLogs().Length);

        var firstFiling = File.ReadAllText(Path.Combine(_root, $"controller.{stamp}.log"));
        Assert.Contains("first session tail", firstFiling);
        Assert.DoesNotContain("second session tail", firstFiling);

        var secondFiling = File.ReadAllText(Path.Combine(_root, $"controller.{stamp}-2.log"));
        Assert.Contains("second session tail", secondFiling);
    }

    [Fact]
    public void Attach_KeepsAnEarlierRotationRatherThanReplacingIt()
    {
        // The whole point of the change: a fault noticed three sessions later can still be read.
        Directory.CreateDirectory(_root);
        File.WriteAllText(LogPath, new string('x', 200) + "first session tail");

        using (var first = new TraceLogFile(LogPath, rotateBeyondBytes: 32))
        {
            first.Attach();
            Trace.TraceWarning("second session warning");
        }

        // The second session's log is over the cap too, so the next start rotates that one as well.
        using (var second = new TraceLogFile(LogPath, rotateBeyondBytes: 32))
        {
            second.Attach();
            Trace.TraceWarning("third session warning");
        }

        var rotated = RotatedLogs();
        Assert.Equal(2, rotated.Length);
        var kept = string.Concat(rotated.Select(File.ReadAllText));
        Assert.Contains("first session tail", kept);
        Assert.Contains("second session warning", kept);
        Assert.DoesNotContain("third session warning", kept);
    }

    [Fact]
    public void Attach_DropsRotatedLogsPastTheRetentionAgeAndKeepsTheYoungerOnes()
    {
        // The default age is used on purpose: a week is the number the docs quote.
        Directory.CreateDirectory(_root);
        var now = DateTime.UtcNow;
        var sixDaysOld = Path.Combine(_root, "controller.2026-12-04-101010.log");
        var yesterday = Path.Combine(_root, "controller.2026-12-09-181818.log");
        var lastMonth = Path.Combine(_root, "controller.2026-11-01-090909.log");
        var earlierBuild = Path.Combine(_root, "controller.old.log");

        foreach (var path in new[] { sixDaysOld, yesterday, lastMonth, earlierBuild })
            File.WriteAllText(path, Path.GetFileName(path));

        File.SetLastWriteTimeUtc(sixDaysOld, now.AddDays(-6));
        File.SetLastWriteTimeUtc(yesterday, now.AddDays(-1));
        File.SetLastWriteTimeUtc(lastMonth, now.AddDays(-30));
        File.SetLastWriteTimeUtc(earlierBuild, now.AddDays(-30));

        using (var log = new TraceLogFile(LogPath))
            log.Attach();

        Assert.True(File.Exists(sixDaysOld));
        Assert.True(File.Exists(yesterday));
        Assert.False(File.Exists(lastMonth));
        Assert.False(File.Exists(earlierBuild));
    }

    [Fact]
    public void Attach_LeavesALogUnderTheCapInPlace()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(LogPath, "small session tail");

        using (var log = new TraceLogFile(LogPath, rotateBeyondBytes: 64))
            log.Attach();

        Assert.Contains("small session tail", File.ReadAllText(LogPath));
        Assert.Empty(RotatedLogs());
    }

    /// <summary><see cref="TraceListenerCollection"/> is not generic, so the assertions need this.</summary>
    private static IEnumerable<TraceListener> Listeners() => Trace.Listeners.Cast<TraceListener>();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
