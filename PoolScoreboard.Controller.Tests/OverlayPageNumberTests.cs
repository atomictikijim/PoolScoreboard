using System.IO;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The overlay page's own numbers: the shooter's ring, the seam's line and the bar's rim at 3px, 3px and 1px, the shot
/// clock's last five seconds, and the wait before the stale cue at four seconds.
/// <para>
/// Nothing else reads them. `OverlayHttpTests` drives the routes and the payloads, and
/// `tools/verify-live.ps1 -Scenario rim-look` reads pixels along the bar, so a width could change in the stylesheet
/// without either noticing — and UAT's OL-3 to OL-6 ask an operator to look for a ring, a seam line and a rim that only
/// exist at these widths, while SC-16 asks them to time the cue. The declarations are read rather than rendered: this
/// holds what the page says, which is the part that gets edited.
/// </para>
/// <para>
/// The rule is found by its selector, not by the first place its name appears: the stylesheet's comments name rules as
/// they explain them, so a search from the name would land in prose and read the next block it came to. Comments come
/// out first, each rule's selector list is compared whole, and every rule that names the selector is read together —
/// the seam's line is written in two blocks, its geometry in the shared rule and the side's own colour in the side's,
/// and what it is drawn with is what those blocks add up to.
/// </para>
/// </summary>
public sealed class OverlayPageNumberTests
{
    private static readonly string Scoreboard = Path.Combine("PoolScoreboard.Overlay", "Assets", "Scoreboard");

    private static readonly Lazy<string> Stylesheet = new(() =>
        WithoutComments(RepositorySources.TextAt(Path.Combine(Scoreboard, "scoreboard.css"))));

    private static readonly string Script = RepositorySources.TextAt(Path.Combine(Scoreboard, "scoreboard.js"));

    private static readonly Regex Rule = new(@"(?<selectors>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex Runs = new(@"\s+", RegexOptions.Compiled);

    [Fact]
    public void TheShootersRingIsThreePointsWideOnEitherSide()
    {
        Assert.Contains("border: 3px solid var(--accent-home);", Declarations(".shooter-glow .side-home.active::before"));
        Assert.Contains("border: 3px solid var(--accent-away);", Declarations(".shooter-glow .side-away.active::before"));
    }

    [Fact]
    public void TheSeamLineIsThreePointsWide() =>
        Assert.Contains("width: 3px;", Declarations(".center.glow-home::before"));

    [Fact]
    public void TheBarsRimIsOnePointWide() =>
        Assert.Contains("inset 0 1px 0", Declarations(".pill::after"));

    [Fact]
    public void TheShotClockTurnsRedInItsLastFiveSeconds() =>
        Assert.Contains("remaining <= 5000", Script);

    /// <summary>
    /// Both pages mark a dead stream after the same wait, and each holds its own copy of it: the cue-ball page runs its
    /// own stream, so a page that waited longer would sit frozen next to a scoreboard that had already said so, which in
    /// one scene reads as two faults rather than one.
    /// </summary>
    [Fact]
    public void TheStaleCueWaitsFourSecondsOnBothPages()
    {
        Assert.Contains("const STALE_AFTER_MS = 4000;", Script);
        Assert.Contains(
            "const STALE_AFTER_MS = 4000;",
            RepositorySources.TextAt(Path.Combine("PoolScoreboard.Overlay", "Assets", "CueBall", "cueball.js")));
    }

    /// <summary>The declarations of the one rule whose selector list holds <paramref name="selector"/>.</summary>
    private static string Declarations(string selector)
    {
        var matches = Rule.Matches(Stylesheet.Value)
            .Where(rule => rule.Groups["selectors"].Value
                .Split(',')
                .Select(each => Runs.Replace(each, " ").Trim())
                .Contains(selector, StringComparer.Ordinal))
            .Select(rule => rule.Groups["body"].Value)
            .ToList();

        Assert.True(matches.Count > 0, $"the overlay's stylesheet has no rule for {selector}");

        return string.Join("\n", matches);
    }

    private static string WithoutComments(string css) =>
        Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
}
