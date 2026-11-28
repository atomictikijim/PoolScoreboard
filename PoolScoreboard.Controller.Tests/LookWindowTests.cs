using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The colour column read off the real window rather than off its markup: <see cref="LookWindow" /> is built on the
/// shared WPF thread (see <see cref="WpfTestThread" />) against the app's own theme, shown off the visible desktop so
/// its tree lays out, and the headings and rows are read back with their positions and their fonts.
/// <para>
/// The source-reading tests in <see cref="LookScreenTests" /> can prove which labels the markup names and in what
/// order it names them; they cannot prove the window lays out that way. A group separator that renders at a different
/// height from the other one is two right orders and an uneven screen, which is exactly the defect a margin typo
/// leaves behind.
/// </para>
/// </summary>
public sealed class LookWindowTests
{
    /// <summary>The colour column as it should read, section heading and group headings included.</summary>
    private static readonly string[] Column =
    [
        "COLOR THEME",
        "HOME",
        "Home Background",
        "Home Accent",
        "Home Text",
        "Home Light",
        "AWAY",
        "Away Background",
        "Away Accent",
        "Away Text",
        "Away Light",
        "CENTRE BAND",
        "Centre Background",
        "Centre Text",
    ];

    [Fact]
    public void TheColourColumnReadsAsTheThreeGroupsWithTheSameGapAtBothSeams()
    {
        var column = ReadColumn();

        // Order, top to bottom, as the window really draws it — the order alone is what a row moved back into the
        // other side's block breaks.
        Assert.Equal(Column, column.Select(entry => entry.Text).ToArray());

        var top = column.ToDictionary(entry => entry.Text, entry => entry.Top);

        // Down a group the rows are one pitch apart; across a seam there is a heading's room as well. Both seams have
        // to measure the same, which is what the last row of a group losing its bottom margin used to break.
        var rowPitch = top["Home Accent"] - top["Home Background"];
        var firstSeam = top["AWAY"] - top["Home Light"];
        var secondSeam = top["CENTRE BAND"] - top["Away Light"];

        Assert.True(rowPitch > 1, $"the rows are {rowPitch} apart, so the column never laid out");

        // Half a pixel of room for the layout's own rounding: the two seams measure 41.4 and 41.3 here, and a row
        // that loses its margin is 8px out rather than a fraction of one.
        Assert.True(
            Math.Abs(firstSeam - secondSeam) <= 0.5,
            $"one seam is {firstSeam} and the other is {secondSeam} apart, so the groups are spaced differently");
        Assert.True(
            firstSeam > rowPitch,
            $"a seam is {firstSeam} and a row is {rowPitch} apart, so the groups are not held apart from the rows");
    }

    [Fact]
    public void TheGroupHeadingsAreSetAsSubGroupsUnderTheSectionHeading()
    {
        var column = ReadColumn().ToDictionary(entry => entry.Text);

        // COLOR THEME heads the column; the three groups sit under it, which is why they are the smaller and heavier
        // of the two styles — the difference that keeps them from reading as three more sections.
        Assert.Equal(12, column["COLOR THEME"].FontSize, precision: 0);
        Assert.Equal(FontWeights.Normal, column["COLOR THEME"].FontWeight);

        foreach (var heading in new[] { "HOME", "AWAY", "CENTRE BAND" })
        {
            Assert.Equal(11, column[heading].FontSize, precision: 0);
            Assert.Equal(FontWeights.SemiBold, column[heading].FontWeight);
        }
    }

    /// <summary>
    /// Shows the window well off the visible desktop and hands back the colour column in the order the window draws
    /// it, with the top of each label relative to the window and the font it ended up with.
    /// </summary>
    private static Entry[] ReadColumn() => WpfTestThread.InvokeWithin(
        () =>
        {
            var window = new LookWindow
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -20000,
                Top = -20000,
            };

            try
            {
                // Showing it is what loads the tree: the group headings come from a template that only runs once the
                // window has a handle, and the labels are bindings until then.
                window.Show();
                window.UpdateLayout();

                // Measured by the row's own box rather than by the text inside it: a heading's 11px line is shorter
                // than a row's 14px one, so their tops would differ by more than the space between them.
                return TextBlocks(window)
                    .Where(block => Column.Contains(block.Text))
                    .Select(block => new Entry(
                        block.Text,
                        TopOf(RowOf(block), window),
                        block.FontSize,
                        block.FontWeight))
                    .OrderBy(entry => entry.Top)
                    .ToArray();
            }
            finally
            {
                window.Close();
            }
        },
        TimeSpan.FromSeconds(20));

    /// <summary>The colour column's own child the text sits in: a row's box, or a heading's ContentControl.</summary>
    private static DependencyObject RowOf(TextBlock block)
    {
        DependencyObject node = block;
        while (VisualTreeHelper.GetParent(node) is { } parent && parent is not StackPanel)
            node = parent;

        return node;
    }

    private static double TopOf(DependencyObject element, Window window) =>
        Math.Round(((FrameworkElement)element).TransformToAncestor(window).Transform(new Point(0, 0)).Y, 1);

    /// <summary>Every TextBlock the window has drawn, its templates' contents included.</summary>
    private static IEnumerable<TextBlock> TextBlocks(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is TextBlock block)
                yield return block;

            foreach (var nested in TextBlocks(child))
                yield return nested;
        }
    }

    private sealed record Entry(string Text, double Top, double FontSize, FontWeight FontWeight);
}
