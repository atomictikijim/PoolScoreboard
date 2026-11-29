using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// No window fact calls the unbounded <see cref="WpfTestThread.Invoke" />, because that is the one call the idle check
/// stands down for: an unbounded call may be one of two a fact is pipelining, and inside the queue a pipelined sibling
/// cannot be told from a leftover. A window fact on it therefore does not fail — it silently loses the check, and the
/// next fact pays for what it left behind.
/// <para>
/// History, Records and Help had ten, four and one of those calls, found by reading the code rather than by a failing
/// test, which is what this guard is for. It reads the sources the way <see cref="WindowFloorTests" /> reads the markup:
/// what a fact calls is a declarative line, and running the facts is what would have to happen to see the difference.
/// </para>
/// <para>
/// It matches the qualified call only, so a file that writes <c>using static …WpfTestThread;</c> and then <c>Invoke</c>
/// would pass unseen — which is deliberate: the scan is worth keeping because it is one pattern with one meaning, and a
/// fact that hides its call that way is doing so on purpose.
/// </para>
/// </summary>
public sealed class WindowIdleCheckTests
{
    /// <summary>The unbounded call. <c>InvokeWithin(</c> does not match it, and neither does a comment.</summary>
    private static readonly Regex Unbounded = new(@"WpfTestThread\.Invoke\s*\(", RegexOptions.Compiled);

    [Fact]
    public void NoWindowFactCallsTheUnboundedCall()
    {
        var facts = RepositorySources
            .Files("PoolScoreboard.Controller.Tests", "*WindowTests.cs")
            .Select(file => (File: file, Text: RepositorySources.Text(file)))
            .ToArray();

        // A scan that found nothing would pass for the wrong reason, which is the failure this guard is meant to avoid.
        Assert.True(facts.Length > 0, "no window test sources were found under PoolScoreboard.Controller.Tests");

        var unbounded = facts
            .SelectMany(entry => Unbounded.Matches(entry.Text)
                .Select(match => $"{RepositorySources.Relative(entry.File)}:{LineOf(entry.Text, match.Index)}"))
            .ToArray();

        Assert.True(
            unbounded.Length == 0,
            $"these window facts call the unbounded WpfTestThread.Invoke, so they get no idle check and a leftover of theirs is reported against the next fact: {string.Join(", ", unbounded)}");
    }

    /// <summary>The 1-based line a character offset falls on, so the failure names the call and not just the file.</summary>
    private static int LineOf(string text, int offset) =>
        text.Take(offset).Count(character => character == '\n') + 1;
}
