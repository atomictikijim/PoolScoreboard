using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Every window fact runs its work through a budgeted call, because that is the only call the idle check is made on.
/// The check is what catches a fact that leaves work on the shared WPF thread — a window left open on a timer, work
/// queued and never awaited — and it cannot be made on the unbounded <see cref="WpfTestThread.Invoke" />, where a
/// pipelined sibling and a leftover look the same. So an unbounded call in a window fact is not a style point: the fact
/// silently loses the check, and the loss shows up as the next fact's failure.
/// <para>
/// History, Records and Help each had ten, four and one of those calls, which is why this guard exists: the gap was
/// found by reading the code, not by a failing test. It reads the sources rather than running them,
/// the way <see cref="WindowFloorTests" /> reads the markup — what a fact calls is a declarative line, and the facts
/// themselves are what would have to run to see the difference.
/// </para>
/// </summary>
public sealed class WindowIdleCheckTests
{
    /// <summary>
    /// The ways a window fact gets its work onto the shared thread. Each one ends in a budgeted call, and so earns the
    /// idle check: <see cref="WpfTestThread.WithWindowBudget" /> for a screen that places its own window,
    /// <see cref="WpfTestThread.InvokeWithin" /> written out by hand, and <see cref="WindowSurface.InWindow" /> —
    /// directly, or through <see cref="LookWindowSurface" /> — for the screens that go through the shared surface.
    /// </summary>
    private static readonly string[] BudgetedCalls =
        ["WithWindowBudget(", "InvokeWithin(", "WindowSurface.InWindow(", "LookWindowSurface"];

    /// <summary>The unbounded call. <c>InvokeWithin(</c> does not match it, and neither does a comment.</summary>
    private static readonly Regex Unbounded = new(@"WpfTestThread\.Invoke\s*\(", RegexOptions.Compiled);

    [Fact]
    public void EveryWindowFactUsesABudgetedCall()
    {
        var facts = RepositorySources
            .Files("PoolScoreboard.Controller.Tests", "*WindowTests.cs")
            .ToArray();

        // A scan that found nothing would pass for the wrong reason, which is the failure this guard is meant to avoid.
        Assert.True(facts.Length > 0, "no window test sources were found under PoolScoreboard.Controller.Tests");

        var unbounded = facts
            .SelectMany(file => Unbounded.Matches(RepositorySources.Text(file))
                .Select(match => $"{RepositorySources.Relative(file)}:{LineOf(RepositorySources.Text(file), match.Index)}"))
            .ToArray();

        Assert.True(
            unbounded.Length == 0,
            $"these window facts call the unbounded WpfTestThread.Invoke, so they get no idle check and a leftover of theirs is reported against the next fact: {string.Join(", ", unbounded)}");

        // The scan has to be looking at real window facts: a file nobody shows a window in is not this guard's business,
        // and one that shows a window by a route not listed here would be checked by nothing at all.
        var unrouted = facts
            .Where(file => !BudgetedCalls.Any(call => RepositorySources.Text(file).Contains(call, StringComparison.Ordinal)))
            .Select(RepositorySources.Relative)
            .ToArray();

        Assert.True(
            unrouted.Length == 0,
            $"these window facts reach the shared thread by no budgeted call this guard knows ({string.Join(", ", BudgetedCalls)}), so add the new way here: {string.Join(", ", unrouted)}");
    }

    /// <summary>The 1-based line a character offset falls on, so the failure names the call and not just the file.</summary>
    private static int LineOf(string text, int offset) =>
        text.Take(offset).Count(character => character == '\n') + 1;
}
