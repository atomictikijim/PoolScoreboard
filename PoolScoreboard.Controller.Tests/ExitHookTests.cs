using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The run's tally is only worth keeping if something prints it, and the one moment a passing run's output reaches a CI
/// log is the test host's exit. The subscription cannot be asked of the runtime — <see cref="AppDomain.ProcessExit" />
/// has no public accessor — so the claim is split in two, which is also how it can be decided: the initializer's own
/// body is read for the subscription, and the writer it hands the runtime is asked what it writes.
/// <para>
/// The body has to be read because the line is one nothing in this process ever calls: deleting it leaves every fact
/// green, the summary silent, and no other test able to tell — which is why this guard exists rather than trusting the
/// table to keep appearing.
/// </para>
/// </summary>
public sealed class ExitHookTests
{
    /// <summary>The attribute, rather than the method's name, so renaming the initializer does not quietly retire the
    /// guard.</summary>
    private const string Marker = "[ModuleInitializer]";

    [Fact]
    public void TheRunSummaryIsPrintedWhenTheHostExits()
    {
        var source = RepositorySources.Text(
            RepositorySources.Files("PoolScoreboard.Controller.Tests", "WpfTestThread.cs").Single());

        var install = source.IndexOf(Marker, StringComparison.Ordinal);
        Assert.True(
            install >= 0,
            "WpfTestThread has no [ModuleInitializer], so nothing prints the run's summary when the test host exits and CI has only the ordinary pass line");

        var body = BodyAfter(source, install);

        // The whole subscription, handler included: a handler that prints nothing is silent at exit as surely as no
        // handler at all, which is why the writer it names is asked on its own below.
        Assert.Contains(
            "AppDomain.CurrentDomain.ProcessExit += WriteCallSummaryAtExit",
            body,
            StringComparison.Ordinal);

        // And the branch the CI job depends on: the table it wants on the run page is written to a file the environment
        // names, so deleting that branch would empty the page while every fact here stayed green.
        var handler = source.IndexOf("WriteCallSummaryAtExit(object? sender", StringComparison.Ordinal);
        Assert.True(handler >= 0, "WpfTestThread has no WriteCallSummaryAtExit(object?, EventArgs) for the exit hook to name");

        Assert.Contains(
            "Environment.GetEnvironmentVariable(SummaryFileVariable)",
            BodyAfter(source, handler),
            StringComparison.Ordinal);

        // The middle reading, on the same argument as the subscription above: it is one line in a long method and only a
        // run that reaches the hundredth call ever shows a count there, so the fact that runs the writer cannot hold it
        // — it may sit before that call, and a filtered run never gets there at all. Its capture and its counted branch
        // are held in the source instead, so deleting either is caught wherever the writer's own fact happens to run.
        Assert.Contains("if (order == MidRunCall)", source, StringComparison.Ordinal);
        Assert.Contains("mid-run at call {MidRunCall}: handles", source, StringComparison.Ordinal);

        // The reading the last turn leaves, which is the one that separates "a fact left something behind" from "the host
        // released less on its way out": every turn writes it, so the value the exit hook reads back is the last turn's.
        Assert.Contains("RecordBeforeShutdown(after);", source, StringComparison.Ordinal);
        Assert.Contains("before shutdown: handles", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// The file half, run: the table is written where the job named it, in a folder that may not exist yet, so the run
    /// page has the same numbers the log does.
    /// </summary>
    [Fact]
    public void TheSummaryIsWrittenToTheFileTheJobNames()
    {
        var folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "queue-summary.md");

        try
        {
            WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));
            WpfTestThread.WriteCallSummaryFile(path);

            var written = File.ReadAllText(path);

            Assert.Contains("wpf test thread:", written, StringComparison.Ordinal);
            Assert.Contains(nameof(TheSummaryIsWrittenToTheFileTheJobNames), written, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// And the half that can be run: the writer the runtime will call prints the table this suite is recording, in the
    /// shape the log shows — the header line first, one row per caller under it.
    /// </summary>
    [Fact]
    public void TheWriterPrintsTheRunsTable()
    {
        // A call of its own, so the table is not empty whichever fact runs first.
        WpfTestThread.InvokeWithin(() => true, TimeSpan.FromSeconds(20));

        var written = new StringWriter();
        WpfTestThread.WriteCallSummary(written);

        var text = written.ToString();

        Assert.Contains("wpf test thread:", text, StringComparison.Ordinal);
        Assert.Contains(nameof(TheWriterPrintsTheRunsTable), text, StringComparison.Ordinal);
        Assert.Contains("idle checks", text, StringComparison.Ordinal);

        // The counts a leaked window or bitmap would move, and their start taken before any fact showed one — a baseline
        // of zero is a line that claims a run's growth from nothing rather than from the process.
        Assert.Contains("GDI objects", text, StringComparison.Ordinal);

        var resources = text.Split('\n').FirstOrDefault(entry => entry.Contains("handles ", StringComparison.Ordinal));
        Assert.NotNull(resources);

        // And the thread count beside them: an attempt that ends sixty-six handles higher with no caller holding them is
        // what extra threads would look like, so the row has to say how many the run started and ended with.
        Assert.Matches(@", threads (\d+|n/a) -> (\d+|n/a)$", resources.TrimEnd());

        // The reading taken while the suite is still going, which is the one that separates a surplus existing during the
        // run from one accruing as the host shuts down. A run that made enough calls to reach the fixed point has to
        // report the count; a filtered run that never got there says so instead of reporting a zero.
        var midRun = text.Split('\n').FirstOrDefault(entry => entry.Contains("mid-run at call", StringComparison.Ordinal));
        Assert.NotNull(midRun);

        var calls = int.Parse(
            Regex.Match(text, @"wpf test thread: (\d+) calls").Groups[1].Value,
            CultureInfo.InvariantCulture);

        // The last turn's reading, which this fact can hold directly: it makes a call of its own, so a turn has finished
        // by the time it writes the summary.
        var beforeShutdown = text.Split('\n').FirstOrDefault(entry => entry.Contains("before shutdown:", StringComparison.Ordinal));
        Assert.NotNull(beforeShutdown);
        Assert.Matches(
            @"before shutdown: handles (\d+|n/a) \([-+]?\d+\), GDI objects (\d+|n/a), threads (\d+|n/a)$",
            beforeShutdown!.TrimEnd());

        if (calls >= WpfTestThread.MidRunCall)
        {
            Assert.Matches(
                $"mid-run at call {WpfTestThread.MidRunCall}: handles \\d+ \\([-+]\\d+\\), GDI objects (\\d+|n/a), threads (\\d+|n/a)$",
                midRun!.TrimEnd());
        }

        var counts = Regex.Match(resources, @"handles (\d+) -> (\d+)");
        Assert.True(counts.Success, $"the table's handle counts are not in the shape the run page shows: {resources}");
        Assert.True(
            int.Parse(counts.Groups[1].Value, CultureInfo.InvariantCulture) > 0,
            $"the table's handle count starts at zero, so the run's baseline was never taken: {resources}");

        // And the same two numbers per caller, which is what turns "the run grew by 490" into "this fact grew by 490".
        Deltas(RowFor(text, nameof(TheWriterPrintsTheRunsTable)));
    }

    /// <summary>
    /// The per-caller columns, run: what a call opens inside its own turn is charged to the fact that asked for it, so a
    /// run's growth can be read back to its cause rather than to the queue as a whole.
    /// <para>
    /// Kernel handles rather than windows, because a window is not one: three blank <c>Window</c>s shown and closed cost
    /// exactly nothing in this column — an HWND is a USER object, which neither <c>HandleCount</c> nor
    /// <c>GR_GDIOBJECTS</c> counts, and the theme was already loaded. A mutex is a kernel handle by definition, so this
    /// asks the measurement, not WPF's caching.
    /// </para>
    /// </summary>
    [Fact]
    public void TheCallersRowIsChargedForWhatItsWorkOpens()
    {
        var opened = new List<Mutex>();

        try
        {
            WpfTestThread.InvokeWithin(
                () =>
                {
                    for (var count = 0; count < 12; count++)
                        opened.Add(new Mutex());
                },
                TimeSpan.FromSeconds(20));

            var written = new StringWriter();
            WpfTestThread.WriteCallSummary(written);

            var (handles, _) = Deltas(RowFor(written.ToString(), nameof(TheCallersRowIsChargedForWhatItsWorkOpens)));

            Assert.True(
                handles > 0,
                $"a call that opened {opened.Count} kernel handles was charged {handles}, so the columns are not measuring the work they sit beside");
        }
        finally
        {
            foreach (var handle in opened)
                handle.Dispose();
        }
    }

    /// <summary>
    /// How many handles a repaint of a window the run has already painted may add. The first paint of a process pays for its
    /// window and its render target — measured at about 250 and 70 handles — and every paint after that came back at 0, 0
    /// and 2. The bound is the order of magnitude between the two rather than the measurement: a per-paint leak of the first
    /// paint's size fails here, and the few handles another class's window can hand back mid-turn do not.
    /// </summary>
    private const int RepaintGrowthLimit = 25;

    /// <summary>
    /// The other half of reading a big row: a repaint of a window the run has already shown costs the process nothing.
    /// <para>
    /// That is what makes a large number in the caller column first-paint cost rather than a leak — and it is exactly the
    /// reading that would explain a real per-paint leak away, so the claim is held by a fact instead of by the note in the
    /// log. Two repaints rather than one, because the suite runs its other classes in parallel and a single turn can catch
    /// a few handles another class let go; a leak holds them in both, which is why the smaller of the two is compared.
    /// </para>
    /// </summary>
    [Fact]
    public void RepaintingAWindowCostsTheProcessNothing()
    {
        const string Fact = nameof(RepaintingAWindowCostsTheProcessNothing);
        const string Second = Fact + "-second";
        const string Third = Fact + "-third";

        var folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard-tests", Guid.NewGuid().ToString("N"));
        Window? painted = null;

        Directory.CreateDirectory(folder);

        try
        {
            WpfTestThread.InvokeWithin(
                () =>
                {
                    painted = new Window
                    {
                        Width = 400,
                        Height = 300,
                        Background = Brushes.White,
                        Content = new TextBlock { Text = "painted twice" },
                    };

                    painted.WindowStartupLocation = WindowStartupLocation.Manual;
                    painted.ShowActivated = false;
                    painted.ShowInTaskbar = false;
                    painted.Left = -20000;
                    painted.Top = -20000;
                    painted.Show();
                    painted.UpdateLayout();

                    WindowImage.Save(painted, Path.Combine(folder, "first.png"));
                },
                WpfTestThread.WindowBudget,
                Fact + "-first");

            WpfTestThread.InvokeWithin(
                () => WindowImage.Save(painted!, Path.Combine(folder, "second.png")),
                WpfTestThread.WindowBudget,
                Second);

            WpfTestThread.InvokeWithin(
                () => WindowImage.Save(painted!, Path.Combine(folder, "third.png")),
                WpfTestThread.WindowBudget,
                Third);

            var written = new StringWriter();
            WpfTestThread.WriteCallSummary(written);

            var text = written.ToString();
            var again = Deltas(RowFor(text, Second)).Handles;
            var onceMore = Deltas(RowFor(text, Third)).Handles;

            Assert.True(
                Math.Min(again, onceMore) <= RepaintGrowthLimit,
                $"repainting a window the run had already painted grew the process by {again} and {onceMore} handles, so a paint is holding handles of its own rather than the first paint paying for the process once");
        }
        finally
        {
            if (painted is not null)
            {
                try
                {
                    WpfTestThread.InvokeWithin(
                        () => painted.Close(),
                        WpfTestThread.WindowBudget,
                        Fact + "-close");
                }
                catch (InvalidOperationException)
                {
                    // The window was already gone: a close that had nothing to close is not this fact's failure.
                }
            }

            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The table's row for one caller, which the caller named as its own call's work.</summary>
    private static string RowFor(string text, string caller) =>
        text.Split('\n').FirstOrDefault(entry => entry.Contains(caller, StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"the table has no row for {caller}:{Environment.NewLine}{text}");

    /// <summary>
    /// The last two columns of a caller's row: what its own turns cost the process. Counted rather than matched at the
    /// end of the line — deleting the two columns leaves <c>checks</c> and <c>excused</c> standing where they were, and a
    /// regex for "two numbers at the end" reads those and calls them handles, which is how the first version of this
    /// guard passed against a table with no resource columns at all.
    /// </summary>
    private static (int Handles, int Gdi) Deltas(string row)
    {
        // No field of a row contains a space — a caller's name is a method name and the times carry their unit — so the
        // columns are its whitespace-separated words: a name and the nine numbers under the header.
        var columns = Regex.Split(row.Trim(), @"\s+");

        Assert.True(
            columns.Length == 10,
            $"a caller's row has {columns.Length} columns where the table has ten, so a column has gone missing: {row}");

        return (int.Parse(columns[8], CultureInfo.InvariantCulture), int.Parse(columns[9], CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The method's own body: from the first brace after the attribute to the one that closes it, counted rather than
    /// searched for, so a line that merely follows the method cannot stand in for what it does.
    /// </summary>
    private static string BodyAfter(string source, int index)
    {
        var open = source.IndexOf('{', index);
        Assert.True(open >= 0, "the [ModuleInitializer] method has no body to read");

        var depth = 0;

        for (var cursor = open; cursor < source.Length; cursor++)
        {
            if (source[cursor] == '{')
                depth++;
            else if (source[cursor] == '}' && --depth == 0)
                return source[open..(cursor + 1)];
        }

        throw new InvalidOperationException("the [ModuleInitializer] method's body is never closed");
    }
}
