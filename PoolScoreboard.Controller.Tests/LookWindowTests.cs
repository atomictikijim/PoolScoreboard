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
    [Fact]
    public void TheColourColumnReadsAsTheThreeGroupsWithTheSameGapAtBothSeams()
    {
        var column = ReadColumn();

        // Order, top to bottom, as the window really draws it — the order alone is what a row moved back into the
        // other side's block breaks.
        Assert.Equal(LookColumn.InDrawnOrder, column.Select(entry => entry.Text).ToArray());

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
        Assert.Equal(12, column[LookColumn.SectionHeading].FontSize, precision: 0);
        Assert.Equal(FontWeights.Normal, column[LookColumn.SectionHeading].FontWeight);

        foreach (var heading in LookColumn.Headings)
        {
            Assert.Equal(11, column[heading].FontSize, precision: 0);
            Assert.Equal(FontWeights.SemiBold, column[heading].FontWeight);
        }
    }

    /// <summary>
    /// The colour column in the order the window draws it, with the top of each label relative to the window and the
    /// font it ended up with.
    /// </summary>
    private static Entry[] ReadColumn() => InWindow(window =>
        // Measured by the row's own box rather than by the text inside it: a heading's 11px line is shorter than a
        // row's 14px one, so their tops would differ by more than the space between them.
        TextBlocks(window)
            .Where(block => LookColumn.InDrawnOrder.Contains(block.Text))
            .Select(block => new Entry(
                block.Text,
                TopOf(RowOf(block), window),
                block.FontSize,
                block.FontWeight))
            .OrderBy(entry => entry.Top)
            .ToArray());

    /// <summary>
    /// Builds the window well off the visible desktop, shows it so its tree loads and its templates run, and hands it
    /// to <paramref name="read"/> a layout later.
    /// </summary>
    private static T InWindow<T>(Func<LookWindow, T> read) => WpfTestThread.InvokeWithin(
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
                return read(window);
            }
            finally
            {
                window.Close();
            }
        },
        TimeSpan.FromSeconds(20));

    [Fact]
    public void EveryColourRowIsInsideTheWindowOrReachableByScrolling()
    {
        var measured = MeasureReach();

        // A view that never laid out would let every row "fit": the first row collapsed and the column still inside it.
        Assert.True(
            measured.ViewportHeight > 200,
            $"the column's visible part is {measured.ViewportHeight} tall, so the window never laid out");

        // The three group headings went in above rows that were already near the bottom of a 760-tall window, so what
        // the eleven colour rows need is proof they can be reached at all — whether the column fits in the view as it
        // opens or the scroller has to move it up.
        Assert.True(
            measured.Unreachable.Length == 0,
            $"in a {Math.Round(measured.ViewportHeight)} tall view of {Math.Round(measured.ExtentHeight)}, with the column ending at {Math.Round(measured.ColumnBottom)}: {string.Join("; ", measured.Unreachable)}");
    }

    /// <summary>
    /// Each of the column's rows as an operator would reach it: the row's box brought to the top of the visible part,
    /// or as close as the content allows, and measured again there.
    /// </summary>
    private static ReachMeasure MeasureReach() => InWindow(window =>
        {
            var labels = TextBlocks(window)
                .Where(block => LookColumn.InDrawnOrder.Contains(block.Text))
                .ToArray();

            // Found from a row rather than by type: every TextBox in the column has a ScrollViewer of its own inside
            // its template, so the first one in the tree is not the one that moves the column.
            var scroller = Ancestors(labels[0]).OfType<ScrollViewer>().First();
            var content = (FrameworkElement)scroller.Content;

            var unreachable = new List<string>();
            var lowest = 0.0;

            foreach (var label in labels)
            {
                var row = (FrameworkElement)RowOf(label);
                var inContent = row.TransformToAncestor(content)
                    .TransformBounds(new Rect(new Point(0, 0), row.RenderSize));
                lowest = Math.Max(lowest, inContent.Bottom);

                // Cut off rather than scrolled to: the panel would have to be as tall as the column for the end of it
                // to be reachable, which is what a column that outgrew its scroller in a fixed-height box looks like.
                if (inContent.Bottom > scroller.ExtentHeight + 0.5)
                {
                    unreachable.Add(
                        $"{label.Text} ends {Math.Round(inContent.Bottom)} down a {Math.Round(scroller.ExtentHeight)} tall panel");
                    continue;
                }

                scroller.ScrollToVerticalOffset(Math.Min(inContent.Top, scroller.ScrollableHeight));
                window.UpdateLayout();

                var inView = row.TransformToAncestor(scroller)
                    .TransformBounds(new Rect(new Point(0, 0), row.RenderSize));

                if (inView.Top < -0.5 || inView.Bottom > scroller.ViewportHeight + 0.5)
                {
                    unreachable.Add(
                        $"{label.Text} sits {Math.Round(inView.Top)}..{Math.Round(inView.Bottom)} of a {Math.Round(scroller.ViewportHeight)} tall view");
                }
            }

            return new ReachMeasure(scroller.ViewportHeight, scroller.ExtentHeight, lowest, unreachable.ToArray());
        });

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

    /// <summary>The element's visual ancestors, nearest first.</summary>
    private static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element);
             parent is not null;
             parent = VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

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

    private sealed record ReachMeasure(
        double ViewportHeight,
        double ExtentHeight,
        double ColumnBottom,
        string[] Unreachable);
}
