namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The LOOK window's COLOR THEME column as data: its section heading, then each group's heading and the rows under it,
/// in the order the window draws them.
/// <para>
/// More than one test describes this column — the sweep that keeps the theming labels off Match Setup, the guard that
/// the three headings are one definition, and the real-window test that measures the layout — and a copy of the list in
/// each is a copy that can drift. What the tests prove about the column stays separate: naming and one definition are
/// read from the markup, order and spacing from the window itself.
/// </para>
/// </summary>
internal static class LookColumn
{
    internal const string SectionHeading = "COLOR THEME";

    /// <summary>Each group's heading and the colour rows it heads, group by group.</summary>
    internal static readonly (string Heading, string[] Labels)[] Groups =
    [
        ("HOME", new[] { "Home Background", "Home Accent", "Home Text", "Home Light" }),
        ("AWAY", new[] { "Away Background", "Away Accent", "Away Text", "Away Light" }),
        ("CENTRE BAND", new[] { "Centre Background", "Centre Text" }),
    ];

    /// <summary>Every colour row, group by group.</summary>
    internal static string[] Labels => Groups.SelectMany(group => group.Labels).ToArray();

    /// <summary>Every group heading, in the order they are drawn.</summary>
    internal static string[] Headings => Groups.Select(group => group.Heading).ToArray();

    /// <summary>The column as the window draws it: the section heading, then each group's heading and its rows.</summary>
    internal static string[] InDrawnOrder =>
        [SectionHeading, .. Groups.SelectMany(group => new[] { group.Heading }.Concat(group.Labels))];
}
