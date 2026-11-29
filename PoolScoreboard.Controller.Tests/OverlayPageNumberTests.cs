using System.IO;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The overlay page's own numbers: the shooter's ring, the seam's line and the bar's rim at 3px, 3px and 1px, and the
/// wait before the stale cue at four seconds.
/// <para>
/// Nothing else reads them. `OverlayHttpTests` drives the routes and the payloads, and
/// `tools/verify-live.ps1 -Scenario rim-look` reads pixels along the bar, so a width could change in the stylesheet
/// without either noticing — and UAT's OL-3 to OL-6 ask an operator to look for a ring, a seam line and a rim that only
/// exist at these widths, while SC-16 asks them to time the cue. The declarations are read rather than rendered: this
/// holds what the page says, which is the part that gets edited.
/// </para>
/// </summary>
public sealed class OverlayPageNumberTests
{
    private static readonly string Scoreboard = Path.Combine("PoolScoreboard.Overlay", "Assets", "Scoreboard");

    private static readonly string Css = RepositorySources.TextAt(Path.Combine(Scoreboard, "scoreboard.css"));

    private static readonly string Script = RepositorySources.TextAt(Path.Combine(Scoreboard, "scoreboard.js"));

    [Fact]
    public void TheShootersRingIsThreePointsWideOnEitherSide()
    {
        Assert.Contains("border: 3px solid var(--accent-home);", Rule(".shooter-glow .side-home.active::before"));
        Assert.Contains("border: 3px solid var(--accent-away);", Rule(".shooter-glow .side-away.active::before"));
    }

    [Fact]
    public void TheSeamLineIsThreePointsWide() =>
        Assert.Contains("width: 3px;", Rule(".center.glow-home::before"));

    [Fact]
    public void TheBarsRimIsOnePointWide() =>
        Assert.Contains("inset 0 1px 0", Rule(".pill::after"));

    [Fact]
    public void TheStaleCueWaitsFourSeconds() =>
        Assert.Contains("const STALE_AFTER_MS = 4000;", Script);

    /// <summary>The declarations of the block whose selector begins at <paramref name="selector"/>.</summary>
    private static string Rule(string selector)
    {
        var start = Css.IndexOf(selector, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the overlay's stylesheet has no rule for {selector}");

        var open = Css.IndexOf('{', start);
        Assert.True(open >= 0, $"{selector} opens no block in the overlay's stylesheet");

        var close = Css.IndexOf('}', open);
        Assert.True(close > open, $"{selector} never closes its block in the overlay's stylesheet");

        return Css[(open + 1)..close];
    }
}
