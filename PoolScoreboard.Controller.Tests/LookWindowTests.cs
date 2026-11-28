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
    public void EveryColourRowIsInsideThePanelThatScrollsIt()
    {
        var column = MeasureColumnReach();

        // A row past the end of the panel comes first, because a column with no scroller at all would otherwise be
        // described as a window that never laid out.

        // Every row inside the panel that scrolls it, in that panel's own coordinates, which scrolling does not move.
        // The scroller's range is exactly that panel's height, so a row inside it is on screen while the column fits
        // the view — 536 of it seen through 570 today — and one drag away once it does not; a row past its end is the
        // case the three headings could have caused, reachable by no drag at all.
        Assert.True(
            column.Problems.Length == 0,
            $"in a {Math.Round(column.ViewportHeight)} tall view of a {Math.Round(column.ExtentHeight)} tall panel: {string.Join("; ", column.Problems)}");

        // With every row inside its panel, a view that never laid out would still pass the check above: the first row
        // collapsed and the column inside it.
        Assert.True(
            column.ViewportHeight > 200,
            $"the column's visible part is {column.ViewportHeight} tall, so the window never laid out");
    }

    /// <summary>
    /// Where each colour row's box sits inside the panel that scrolls it, and whether there is still such a panel.
    /// </summary>
    private static ReachMeasure MeasureColumnReach() => InWindow(window =>
        {
            var labels = TextBlocks(window)
                .Where(block => LookColumn.InDrawnOrder.Contains(block.Text))
                .ToArray();

            // Found from a row rather than by type: every TextBox in the column has a ScrollViewer of its own inside
            // its template, so the first one in the tree is not the one that moves the column.
            var scroller = Ancestors(labels[0]).OfType<ScrollViewer>().FirstOrDefault();
            if (scroller is null || scroller.Content is not FrameworkElement content)
                return new ReachMeasure(0, 0, new[] { "the colour column is no longer inside a scroll viewer" });

            var problems = labels
                .Select(label => (label.Text, Box: (FrameworkElement)RowOf(label)))
                .Select(row => (row.Text, Bottom: row.Box.TransformToAncestor(content)
                    .TransformBounds(new Rect(new Point(0, 0), row.Box.RenderSize)).Bottom))
                .Where(row => row.Bottom > scroller.ExtentHeight + 0.5)
                .Select(row =>
                    $"{row.Text} ends {Math.Round(row.Bottom)} down a {Math.Round(scroller.ExtentHeight)} tall panel")
                .ToArray();

            return new ReachMeasure(scroller.ViewportHeight, scroller.ExtentHeight, problems);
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

    [Fact]
    public void EveryColourRowFitsTheWindowsWidthAtItsMinimum()
    {
        var measured = InWindow(window =>
        {
            // Without a minimum the window can be dragged narrower than a row's label, gaps and swatch already need,
            // and the scroller never goes sideways, so a clipped swatch is gone rather than a drag away.
            if (window.MinWidth <= 0)
                return new WidthMeasure(0, 0, new[] { "the look window has no minimum width" });

            window.Width = window.MinWidth;
            window.UpdateLayout();

            var labels = TextBlocks(window)
                .Where(block => LookColumn.InDrawnOrder.Contains(block.Text))
                .ToArray();
            var scroller = Ancestors(labels[0]).OfType<ScrollViewer>().First();
            var content = (FrameworkElement)scroller.Content;

            // The colour column itself, which is what a row has to fit: the window is wide enough for the row's fixed
            // parts long before the column is, and a grid does not clip its children, so a narrow column paints them
            // over the spacer and the style column rather than losing them.
            var colourColumn = (FrameworkElement)VisualTreeHelper.GetParent(RowOf(labels[0]))!;
            var columnBounds = colourColumn.TransformToAncestor(content)
                .TransformBounds(new Rect(new Point(0, 0), colourColumn.RenderSize));

            var problems = new List<string>();
            foreach (var label in labels)
            {
                var row = (FrameworkElement)RowOf(label);

                // The row's box first, then the hex box and swatch inside it: only the innermost of them shows which
                // of the three is the one that does not fit.
                foreach (var element in new FrameworkElement[] { row }
                             .Concat(Descendants(row).OfType<TextBox>())
                             .Concat(Descendants(row).OfType<Button>()))
                {
                    var bounds = element.TransformToAncestor(content)
                        .TransformBounds(new Rect(new Point(0, 0), element.RenderSize));

                    if (bounds.Left < columnBounds.Left - 0.5 || bounds.Right > columnBounds.Right + 0.5)
                    {
                        problems.Add(
                            $"{label.Text}'s {PartOf(element)} runs to {Math.Round(bounds.Right)} of a {Math.Round(columnBounds.Right)} wide column");
                    }

                    // Fit is not enough on its own: a hex box squeezed to nothing is not clipped, and cannot be read
                    // or pasted into either. Seven characters and the style's 16px of padding need roughly this.
                    if (element is TextBox && element.ActualWidth < 60)
                    {
                        problems.Add($"{label.Text}'s hex box is only {Math.Round(element.ActualWidth)} wide");
                    }
                }
            }

            return new WidthMeasure(window.MinWidth, columnBounds.Width, problems.ToArray());
        });

        Assert.True(
            measured.Problems.Length == 0,
            $"at the {measured.Minimum} wide minimum, a column {Math.Round(measured.ColumnWidth)} wide: {string.Join("; ", measured.Problems)}");
    }

    private static string PartOf(FrameworkElement element) => element switch
    {
        TextBox => "hex box",
        Button => "swatch",
        _ => "row",
    };

    /// <summary>Every visual descendant of <paramref name="root"/>, templates' contents included.</summary>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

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

    private sealed record ReachMeasure(double ViewportHeight, double ExtentHeight, string[] Problems);

    private sealed record WidthMeasure(double Minimum, double ColumnWidth, string[] Problems);
}
