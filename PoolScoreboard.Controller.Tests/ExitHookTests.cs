using System.IO;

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

        Assert.Contains(
            "AppDomain.CurrentDomain.ProcessExit += WriteCallSummaryAtExit",
            body,
            StringComparison.Ordinal);

        // A handler that prints nothing is silent at exit as surely as no handler at all, so the name is only half: the
        // writer itself is asked below.
        Assert.True(
            body.Contains("WriteCallSummaryAtExit", StringComparison.Ordinal),
            "the [ModuleInitializer] subscribes to ProcessExit but not to the run summary: " + body.Trim());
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
