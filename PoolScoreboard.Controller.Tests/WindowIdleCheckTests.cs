using System.IO;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The unbounded <see cref="WpfTestThread.Invoke" /> is the one call the idle check stands down for: a fact that shows a
/// window on it does not fail when it leaves something behind — it silently loses the check, and the next fact pays.
/// <para>
/// This used to read <c>*WindowTests.cs</c>, which is a filename rather than a fact that shows a window. The four
/// <c>*WindowShots.cs</c> files hold window facts of their own, so a call added to one of them passed unseen, and a new
/// screen's facts in <c>FlagPickerTests.cs</c> would have escaped the guard entirely. The claim is now the stronger one
/// it always meant — the unbounded call belongs to the harness's own tests, which pipeline on purpose, and to nothing
/// else — and it is read from every source in the project, so no name can put a file outside it.
/// </para>
/// <para>
/// It matches the qualified call only, so a file that writes <c>using static …WpfTestThread;</c> and then <c>Invoke</c>
/// would pass unseen — which is deliberate: the scan is worth keeping because it is one pattern with one meaning, and a
/// fact that hides its call that way is doing so on purpose.
/// </para>
/// </summary>
public sealed class WindowIdleCheckTests
{
    /// <summary>The unbounded call. A call to <c>InvokeWithin</c> does not match it, and neither does a comment.</summary>
    private static readonly Regex Unbounded = new(@"WpfTestThread\.Invoke\s*\(", RegexOptions.Compiled);

    /// <summary>The harness's own tests: the one file allowed the call, because pipelining two calls is what it proves.</summary>
    private const string Harness = "WpfTestThreadTests.cs";

    [Fact]
    public void OnlyTheHarnesssOwnTestsCallTheUnboundedCall()
    {
        var sources = RepositorySources
            .Files("PoolScoreboard.Controller.Tests", "*.cs")
            .Select(file => (File: Path.GetFileName(file), Text: RepositorySources.Text(file), Path: file))
            .ToArray();

        // A scan that found nothing would pass for the wrong reason, which is the failure this guard is meant to avoid.
        Assert.True(sources.Length > 0, "no test sources were found under PoolScoreboard.Controller.Tests");

        // The sources the guard was widened for: a scan that stopped seeing these would be back to the old hole while
        // still reporting green.
        Assert.True(
            sources.Any(entry => entry.File.EndsWith("WindowShots.cs", StringComparison.Ordinal)),
            "the scan does not see the *WindowShots.cs sources, which hold window facts of their own");

        var offenders = sources
            .Where(entry => !string.Equals(entry.File, Harness, StringComparison.Ordinal))
            .SelectMany(entry => Unbounded.Matches(entry.Text)
                .Select(match => $"{RepositorySources.Relative(entry.Path)}:{LineOf(entry.Text, match.Index)}"))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"these test sources call the unbounded WpfTestThread.Invoke, which the harness's own tests have to themselves: a fact on it gets no idle check, so a leftover of theirs is reported against the next fact: {string.Join(", ", offenders)}");

        // And the one exemption is not stale: the file it names still makes the call it is exempted for.
        var harness = sources.Where(entry => string.Equals(entry.File, Harness, StringComparison.Ordinal)).ToArray();

        Assert.True(harness.Length == 1, $"{Harness} was not found under PoolScoreboard.Controller.Tests, so this guard's one exemption names nothing");
        Assert.True(
            Unbounded.IsMatch(harness[0].Text),
            $"{Harness} no longer calls the unbounded WpfTestThread.Invoke, so the exemption this guard grants is stale");
    }

    /// <summary>The 1-based line a character offset falls on, so the failure names the call and not just the file.</summary>
    private static int LineOf(string text, int offset) =>
        text.Take(offset).Count(character => character == '\n') + 1;
}
