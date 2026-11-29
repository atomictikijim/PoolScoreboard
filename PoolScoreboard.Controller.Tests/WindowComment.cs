using System.Globalization;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A window's header comment read as text: <see cref="WindowSurface" /> holds the layout, and this holds the prose to it.
/// <para>
/// The numbers those comments explain themselves with — the star's width at the floor, the heading's start, the columns
/// it all comes from — were the first thing to drift in this review: they were the old floor's numbers for a while, and
/// nothing failed until the floor moved. A comment is documentation, so no measurement can reach it, and reading it is
/// the only way a claim edited on its own is caught before the prose and the layout describe two different windows.
/// </para>
/// </summary>
internal static class WindowComment
{
    /// <summary>
    /// The comments above the window's root element, which is where these screens explain the numbers their facts hold.
    /// Everything from the root onwards is markup, and is held by the facts that build the window.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// When the markup has no root <c>Window</c>. The whole file is not a header: read as one it would put every
    /// attribute in the document in front of <see cref="Numbers" />, which passes itself off as a quoted number rather
    /// than failing where the file is wrong.
    /// </exception>
    internal static string Header(string markupFile)
    {
        var markup = RepositorySources.TextAt($"PoolScoreboard.Controller/{markupFile}");

        return markup.IndexOf("<Window", StringComparison.Ordinal) switch
        {
            < 0 => throw new InvalidOperationException(
                $"the {markupFile} markup has no <Window root, so the comment above it cannot be found"),
            0 => string.Empty,
            var root => markup[..root],
        };
    }

    /// <summary>Every number the comment quotes, as a set to test a number a fact holds against.</summary>
    internal static IReadOnlySet<double> Numbers(string header) =>
        Number.Matches(header)
            .Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture))
            .ToHashSet();

    /// <summary>
    /// The numbers the comment claims its floor comes to — "110 at the 660 floor", "124 wide at the 740 floor", "477 at
    /// that floor" — so the claim itself is compared with the fact that holds it, rather than only whether the number
    /// appears somewhere in the prose.
    /// </summary>
    internal static IReadOnlySet<double> AtTheFloor(string header) =>
        FloorClaim.Matches(header)
            .Select(match => double.Parse(match.Groups["width"].Value, CultureInfo.InvariantCulture))
            .ToHashSet();

    /// <summary>A number, not a digit inside one: the 8 of "8-point" counts, and the 82 does not.</summary>
    private static readonly Regex Number = new(@"(?<![\d.])\d+(?:\.\d+)?(?![\d.])", RegexOptions.Compiled);

    /// <summary>The two ways these comments put a width against a floor: "110 at the 660 floor" and "477 at that floor".</summary>
    private static readonly Regex FloorClaim = new(
        @"(?<width>\d+(?:\.\d+)?)\s+(?:wide\s+)?at\s+(?:the\s+\d+|that)\s+floor",
        RegexOptions.Compiled);
}
