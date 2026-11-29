using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static PoolScoreboard.Controller.Tests.LookWindowSurface;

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
    /// <summary>
    /// The smallest a control can be drawn and still be used: seven hex characters, or a drag across a slider's range.
    /// </summary>
    private const double UsableWidth = 60;

    /// <summary>A colour as the profile stores it, and so the longest value a hex box has to show.</summary>
    private const string LongestHexValue = "#ffffff";

    /// <summary>
    /// The two columns and their rows, named by the labels the screen gives them: the colour column's eleven, and the
    /// style column's five slider rows — the check box and the two pickers beneath them stretch with the column and
    /// have no fixed part to lose.
    /// </summary>
    private static readonly (string Heading, string[] Rows)[] Columns =
    [
        (LookColumn.SectionHeading, LookColumn.Labels),
        ("SCOREBOARD STYLE", ["Roundness", "Skew", "Scale", "Light Angle", "Light Depth"]),
    ];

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
    /// At the minimum width the description under LOOK runs out of room on one line and wraps, which makes the header
    /// taller — and nothing else on the window notices, because the row above the column is sized to whatever the
    /// header needs. Three things have to hold there: the wrapped text still fits the width of the window, the row the
    /// header is laid out in is tall enough for it, and the header still ends above the column's own row. Each is
    /// measured at the line that actually clips or overlaps — the window's edge, the row's slot, the panel's top —
    /// rather than at the group below, because a header row a line short clips its text while that text still ends
    /// above HOME.
    /// </summary>
    [Fact]
    public void TheHeaderWrapsAboveTheFirstGroupAtTheMinimumWidth()
    {
        var measured = InWindow(window =>
        {
            window.Width = window.MinWidth;
            window.UpdateLayout();

            var description = TextBlocks(window)
                .First(block => block.Text.StartsWith("How the score bar looks", StringComparison.Ordinal));

            // The box the header's row laid out, and that row: the StackPanel grows to whatever its text needs, so the
            // box alone can never show a line clipped — the row that holds it is what is too short. Found from the
            // text rather than by type, since the window is full of StackPanels.
            var box = (FrameworkElement)VisualTreeHelper.GetParent(description)!;
            var row = ((Grid)VisualTreeHelper.GetParent(box)!).RowDefinitions[Grid.GetRow(box)];
            var group = (FrameworkElement)RowOf(
                TextBlocks(window).First(block => block.Text == LookColumn.Headings[0]));
            var panel = Ancestors(group).OfType<ScrollViewer>().First();

            var drawn = Bounds(description, window);
            var framed = Bounds(box, window);
            var panelTop = Bounds(panel, window).Top;
            var problems = new List<string>();

            // A description that stopped wrapping runs off the right of the window, where the scroller — which never
            // goes sideways — cannot reach it.
            if (drawn.Right > framed.Right + 0.5)
                problems.Add($"the header runs to {Math.Round(drawn.Right)} of a {Math.Round(framed.Right)} wide window, so it is clipped rather than wrapped");

            // The row above the panel is Auto, so a taller header pushes the column down rather than being given less
            // room than it needs; a row of its own is what clips the wrapped lines instead.
            if (framed.Height > row.ActualHeight + 0.5)
                problems.Add($"the header is {Math.Round(framed.Height)} tall in a {Math.Round(row.ActualHeight)} tall row, so the wrapped lines are clipped");

            // And the box has to stay above the column, which is the neighbouring row rather than HOME: the panel
            // starts where the header's row ends, 16px of margin below it.
            if (framed.Bottom > panelTop + 0.5)
                problems.Add($"the header ends {Math.Round(framed.Bottom)} down, past the {Math.Round(panelTop)} where the panel that scrolls {LookColumn.Headings[0]} starts");

            return new HeaderMeasure(window.MinWidth, problems.ToArray());
        });

        Assert.True(
            measured.Problems.Length == 0,
            $"at the {measured.Width:0} wide minimum: {string.Join("; ", measured.Problems)}");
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

    [Fact]
    public void EveryColourRowIsInsideThePanelThatScrollsItAtEitherWidth()
    {
        var measured = MeasureColumnReach();

        foreach (var column in measured)
        {
            // Every row inside the panel that scrolls it, in that panel's own coordinates, which scrolling does not
            // move. The scroller's range is exactly that panel's height, so a row inside it is on screen while the
            // column fits the view and one drag away once it does not; a row past its end is the case the three
            // headings could have caused, reachable by no drag at all. Asserted before the lay-out check below,
            // because a column with no scroller at all would otherwise be described as a window that never laid out.
            Assert.True(
                column.Problems.Length == 0,
                $"{column.Where}: in a {Math.Round(column.ViewportHeight)} tall view of a {Math.Round(column.ExtentHeight)} tall panel: {string.Join("; ", column.Problems)}");

            // With every row inside its panel, a view that never laid out would still pass the check above: the first
            // row collapsed and the column inside it.
            Assert.True(
                column.ViewportHeight > 200,
                $"{column.Where}: the column's visible part is {column.ViewportHeight} tall, so the window never laid out");
        }
    }

    /// <summary>
    /// Where each colour row's box sits inside the panel that scrolls it, and whether there is still such a panel —
    /// measured twice, because the axes meet: narrowing to the minimum wraps the header, which shortens the view the
    /// column has to fit in without making the column any shorter.
    /// </summary>
    private static ReachMeasure[] MeasureColumnReach() => InWindow(window =>
        {
            var labels = TextBlocks(window)
                .Where(block => LookColumn.InDrawnOrder.Contains(block.Text))
                .ToArray();

            // Found from a row rather than by type: every TextBox in the column has a ScrollViewer of its own inside
            // its template, so the first one in the tree is not the one that moves the column.
            var scroller = Ancestors(labels[0]).OfType<ScrollViewer>().FirstOrDefault();
            if (scroller is null || scroller.Content is not FrameworkElement content)
                return new[] { new ReachMeasure("the window", 0, 0, new[] { "the colour column is no longer inside a scroll viewer" }) };

            ReachMeasure At(string where)
            {
                var problems = labels
                    .Select(label => (label.Text, Box: (FrameworkElement)RowOf(label)))
                    .Select(row => (row.Text, Bottom: row.Box.TransformToAncestor(content)
                        .TransformBounds(new Rect(new Point(0, 0), row.Box.RenderSize)).Bottom))
                    .Where(row => row.Bottom > scroller.ExtentHeight + 0.5)
                    .Select(row =>
                        $"{row.Text} ends {Math.Round(row.Bottom)} down a {Math.Round(scroller.ExtentHeight)} tall panel")
                    .ToArray();

                return new ReachMeasure(where, scroller.ViewportHeight, scroller.ExtentHeight, problems);
            }

            var asOpened = At("as it opens");

            window.Width = window.MinWidth;
            window.UpdateLayout();

            return new[] { asOpened, At($"at its {window.MinWidth:0} wide minimum") };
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
    public void BothColumnsFitTheWindowsWidthAtItsMinimum()
    {
        var measured = InWindow(window =>
        {
            // Without a minimum the window can be dragged narrower than a row's fixed parts already need, and the
            // scroller never goes sideways, so a clipped swatch or slider is gone rather than a drag away.
            if (window.MinWidth <= 0)
                return new WidthMeasure(0, new[] { "the look window has no minimum width" });

            window.Width = window.MinWidth;
            window.UpdateLayout();

            var labels = TextBlocks(window).ToArray();
            var problems = new List<string>();

            // Both columns, because neither scrolls sideways. Rows and the controls laid out in them are what can be
            // clipped — a row is a label, two gaps and a control, so the control is the part that goes first — while
            // the check box and the two pickers below the sliders stretch with the column and cannot be.
            foreach (var (heading, rowLabels) in Columns)
            {
                // The column is the heading's own parent, and it is what a row has to fit: the window is wide enough
                // for a row's fixed parts long before the column is, and a grid paints an overflowing row over the
                // spacer rather than clipping it, so only the column's edge tells the truth.
                var column = (FrameworkElement)VisualTreeHelper.GetParent(
                    labels.First(block => block.Text == heading))!;
                var columnBounds = Bounds(column, window);

                foreach (var rowLabel in rowLabels)
                {
                    var row = (FrameworkElement)RowOf(labels.First(block => block.Text == rowLabel));

                    // The row's own box, then the controls in it: only the innermost of them shows which of them is
                    // the one that does not fit, while the row's label is what the wider controls beside it push past
                    // the edge and so has nothing of its own to report.
                    foreach (var element in new[] { row }.Concat(
                                 ((Panel)row).Children.OfType<FrameworkElement>()
                                     .Where(child => child is TextBox or Slider or Button)))
                    {
                        var bounds = Bounds(element, window);

                        if (bounds.Left < columnBounds.Left - 0.5 || bounds.Right > columnBounds.Right + 0.5)
                        {
                            problems.Add(
                                $"{rowLabel}: {PartOf(element)} runs to {Math.Round(bounds.Right)} of a {Math.Round(columnBounds.Right)} wide {heading} column");
                        }

                        // Fitting is not enough on its own: a hex box squeezed to nothing is not clipped, and cannot
                        // be read or pasted into either, and a slider a few pixels wide cannot be dragged.
                        if (element is TextBox or Slider && element.ActualWidth < UsableWidth)
                        {
                            problems.Add($"{rowLabel}: {PartOf(element)} is only {Math.Round(element.ActualWidth)} wide");
                        }
                    }
                }
            }

            return new WidthMeasure(window.MinWidth, problems.ToArray());
        });

        Assert.True(
            measured.Problems.Length == 0,
            $"at the {measured.Minimum} wide minimum: {string.Join("; ", measured.Problems)}");
    }

    /// <summary>
    /// The text inside the cells, which the width check above cannot see: it measures rows and the controls laid out in
    /// them, and a label is neither. A fixed cell plus a <see cref="TextBlock" /> that lays its whole line out whatever
    /// it is given is a row that fits its column with a label clipped, or painted over the 8px gap and the hex box
    /// beside it — and the hex box's 60px floor is a floor on the box, not on the seven characters it has to show.
    /// </summary>
    [Fact]
    public void TheRowLabelsAndHexValuesFitTheirCellsAtTheMinimumWidth()
    {
        var measured = InWindow(window =>
        {
            window.Width = window.MinWidth;
            window.UpdateLayout();

            var labels = TextBlocks(window).ToArray();
            var problems = new List<string>();

            // Both columns, because both give their labels a fixed cell: 128px of a colour row, 90px of a style one.
            foreach (var rowLabel in Columns.SelectMany(column => column.Rows))
            {
                var label = labels.First(block => block.Text == rowLabel);
                var row = (Grid)RowOf(label);
                var cell = row.ColumnDefinitions[Grid.GetColumn(label)].ActualWidth;

                if (TextWidth(label) > cell + 0.5)
                {
                    problems.Add(
                        $"{rowLabel}: the label needs {Math.Round(TextWidth(label))} of its {Math.Round(cell)} wide cell");
                }

                // The colour rows' hex boxes, measured against what the box itself leaves the text: a border and
                // padding that grow eat the characters without the box's own width changing. The value measured is
                // a full colour rather than the bound one, because the window is built here with no view model and
                // every box is empty — what a hex box has to show is the seven characters the profile stores.
                foreach (var box in row.Children.OfType<TextBox>())
                {
                    var area = ContentWidth(box);
                    var text = TextWidth(LongestHexValue, box);

                    if (text > area + 0.5)
                        problems.Add($"{rowLabel}: {LongestHexValue} needs {Math.Round(text)} of the {Math.Round(area)} its hex box leaves it");
                }
            }

            return new WidthMeasure(window.MinWidth, problems.ToArray());
        });

        Assert.True(
            measured.Problems.Length == 0,
            $"at the {measured.Minimum:0} wide minimum: {string.Join("; ", measured.Problems)}");
    }

    /// <summary>
    /// The window dragged short, which nothing had done: the scroller takes whatever height is left, so a short window
    /// gives the column a small view of a panel that is no shorter. Two heights, each doing work the other cannot: the
    /// window as it opens, where the view already holds the whole panel and scrolling has nothing to prove, and the
    /// shortest it allows, where it holds six of the eleven rows and the whole style column. Measured at 560 wide too,
    /// because the wrapped header is tallest there and leaves the scroller least. At each, scrolled to its end, the
    /// panel has to bring Centre Text into a view at least as tall as that row, and the Close button has to be laid
    /// out at all.
    /// </summary>
    [Fact]
    public void TheCentreRowsAndTheCloseButtonStayReachableAtEveryHeightTheWindowAllows()
    {
        var problems = InWindow(window =>
        {
            // Without a floor the window can be dragged until no centre row fits whole, which no scroll position can
            // put back.
            if (window.MinHeight <= 0)
                return new[] { "the look window has no minimum height" };

            var found = new List<string>();
            var content = (FrameworkElement)window.Content;
            var close = Descendants(content).OfType<Button>().First(button => button.Content as string == "Close");

            foreach (var height in new[] { window.Height, window.MinHeight })
            {
                window.Width = window.MinWidth;
                window.Height = height;
                window.UpdateLayout();

                var centre = (FrameworkElement)RowOf(TextBlocks(window).First(block => block.Text == "Centre Text"));
                var scroller = Ancestors(centre).OfType<ScrollViewer>().First();

                // Scrolled to its end, not merely inside the extent: a panel whose bar is hidden still holds every row
                // and can show none of the bottom ones, which is reach no extent check can see.
                scroller.ScrollToEnd();
                window.UpdateLayout();

                var reached = centre.TransformToAncestor(scroller)
                    .TransformBounds(new Rect(new Point(0, 0), centre.RenderSize)).Bottom;

                // And the view has to be tall enough for the row, not merely scrolled to its end: a panel squeezed to
                // nothing puts its last row at 0, which would pass the comparison below while showing nothing at all.
                if (scroller.ViewportHeight < centre.ActualHeight + 0.5)
                {
                    found.Add(
                        $"{height:0} tall: the view is {Math.Round(scroller.ViewportHeight)} tall and the centre row needs {Math.Round(centre.ActualHeight)}, so no scroll can show it whole");
                }
                else if (reached > scroller.ViewportHeight + 0.5)
                {
                    found.Add(
                        $"{height:0} tall: Centre Text ends {Math.Round(reached)} down a {Math.Round(scroller.ViewportHeight)} tall view of a {Math.Round(scroller.ExtentHeight)} tall panel, so scrolling does not reach it");
                }

                // The footer's own bounds are not measured: it is the grid's last row, so Close ends on the content's
                // bottom edge at every height, and a bounds comparison could only ever catch a transform. What a short
                // window can take away is the row itself, which is what this asks about.
                if (close.ActualHeight <= 0)
                    found.Add($"{height:0} tall: the Close button has no height, so its row is not laid out");
            }

            return found.ToArray();
        });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// What the floor holds before anything is scrolled, which the reach guard cannot see: that one asks whether the
    /// panel can be scrolled to its last row, not whether a window nobody has touched shows a useful part of the
    /// column. Two things the window's own comment claims a 540 floor buys, and the reasons 420 and 480 were turned
    /// down: six whole colour rows from the top, and the style column's last control in view. The rows are counted as
    /// the ones carrying a hex box and the control is the lowest one in the style column, so both are found rather than
    /// named and a row added to the screen is measured without this being told about it.
    /// </summary>
    [Fact]
    public void TheFloorShowsSixWholeColourRowsAndTheStyleColumnsLastControl()
    {
        var problems = InWindow(window =>
        {
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.UpdateLayout();

            var found = new List<string>();
            var blocks = TextBlocks(window).ToArray();
            var labels = blocks.Where(block => LookColumn.InDrawnOrder.Contains(block.Text)).ToArray();
            var scroller = Ancestors(labels[0]).OfType<ScrollViewer>().First();
            var panel = (FrameworkElement)scroller.Content;

            // From the top, where the window opens: scrolled to its end it shows the last rows, which says nothing
            // about how much of the column a short window gives up front.
            scroller.ScrollToTop();
            window.UpdateLayout();

            // The colour rows are the rows that carry a hex box — the section heading and the three group headings
            // have none, which is what keeps the headings out of the count.
            var rows = labels
                .Select(label => (label.Text, Box: (FrameworkElement)RowOf(label)))
                .Where(row => row.Box is Panel parent && parent.Children.OfType<TextBox>().Any())
                .Select(row => (row.Text, Top: Bounds(row.Box, panel).Top, Bottom: Bounds(row.Box, panel).Bottom))
                .OrderBy(row => row.Top)
                .ToArray();

            var view = scroller.ViewportHeight;
            var whole = rows.Where(row => row.Top >= -0.5 && row.Bottom <= view + 0.5).ToArray();

            if (whole.Length != 6)
            {
                found.Add(
                    $"the {Math.Round(view)} tall view at the floor holds {whole.Length} whole colour rows, where the window's comment says six ({string.Join(", ", whole.Select(row => row.Text))})");
            }
            else if (rows.Length > 6 && rows[6].Top < view - 0.5)
            {
                // Six whole is half the claim: the sixth has to end in the gap, not be followed by the top of the
                // seventh — a fold through a row is what 480 did to a swatch.
                found.Add(
                    $"the seventh row, {rows[6].Text}, starts {Math.Round(rows[6].Top)} down the {Math.Round(view)} tall view, so the fold cuts a row rather than landing in the gap after one");
            }

            // The style column's last control: the lowest one, found rather than named, because which control is last
            // is the markup's to change. The five sliders, the gloss box and the two pickers are all of them.
            var column = (FrameworkElement)VisualTreeHelper.GetParent(
                blocks.First(block => block.Text == Columns[1].Heading))!;
            var last = Descendants(column)
                .Where(element => element is Slider or CheckBox or ComboBox)
                .MaxBy(element => Bounds(element, panel).Bottom);

            if (last is null)
                found.Add("the style column has no control in it, so the window never laid out");
            else if (Bounds(last, panel).Bottom > view + 0.5)
                found.Add(
                    $"the style column's last control ends {Math.Round(Bounds(last, panel).Bottom)} down the {Math.Round(view)} tall view, so it is cut off at the floor");

            return found.ToArray();
        });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The style column's five readouts, in the last 44px cell of their rows: the one part of a style row nothing had
    /// measured, and the part with the least room to lose, its cell being the tightest the value text has to fit. Each slider is
    /// pushed to its own ends rather than to values written here — the longest readout is not always the maximum, since
    /// skew's is its -12° with the minus sign — so nothing restates a range the window can change into. Bound to a view
    /// model, because with none every readout is empty and measuring one would be the vacuous 0 the hex boxes had.
    /// </summary>
    [Fact]
    public void TheStyleReadoutsFitTheirCellAtTheMinimumWidth()
    {
        var viewModel = ThrowawayLookViewModel.Create();

        var measured = InWindow(
            window =>
            {
                window.Width = window.MinWidth;
                window.UpdateLayout();

                var labels = TextBlocks(window).ToArray();
                var problems = new List<string>();

                foreach (var rowLabel in Columns[1].Rows)
                {
                    var label = labels.First(block => block.Text == rowLabel);
                    var row = (Grid)RowOf(label);
                    var readout = row.Children.OfType<TextBlock>().Single(block => block != label);
                    var slider = row.Children.OfType<Slider>().Single();
                    var cell = row.ColumnDefinitions[Grid.GetColumn(readout)].ActualWidth;

                    // Both ends, because either can be the longer string, and the reading has to hold for both.
                    foreach (var end in new[] { slider.Minimum, slider.Maximum })
                    {
                        slider.Value = end;
                        window.UpdateLayout();

                        var needed = TextWidth(readout);

                        if (string.IsNullOrEmpty(readout.Text))
                        {
                            problems.Add($"{rowLabel}: the readout shows nothing at {end}");
                        }
                        else if (needed > cell + 0.5)
                        {
                            problems.Add(
                                $"{rowLabel}: '{readout.Text}' needs {Math.Round(needed)} of its {Math.Round(cell)} wide cell");
                        }
                    }
                }

                return new WidthMeasure(window.MinWidth, problems.ToArray());
            },
            window => window.DataContext = viewModel);

        Assert.True(
            measured.Problems.Length == 0,
            $"at the {measured.Minimum:0} wide minimum: {string.Join("; ", measured.Problems)}");
    }

    /// <summary>How much room a label's text needs, unwrapped and untrimmed.</summary>
    private static double TextWidth(TextBlock block) => TextWidth(
        block.Text, block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch, block.FontSize, block);

    /// <summary>How much room a value needs in a text box, at the font that box draws it in.</summary>
    private static double TextWidth(string text, TextBox box) => TextWidth(
        text, box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch, box.FontSize, box);

    private static double TextWidth(
        string text, FontFamily family, FontStyle style, FontWeight weight, FontStretch stretch, double size, Visual dpiFrom) =>
        new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(family, style, weight, stretch),
            size,
            Brushes.Black,
            VisualTreeHelper.GetDpi(dpiFrom).PixelsPerDip).WidthIncludingTrailingWhitespace;

    /// <summary>The room a text box leaves its text, inside its border and its padding: the content host is the width
    /// of the box inside the border, and the padding is taken out of the host's own content rather than its size.</summary>
    private static double ContentWidth(TextBox box) =>
        box.Template.FindName("PART_ContentHost", box) is Control host
            ? host.ActualWidth - host.Padding.Left - host.Padding.Right
            : 0;

    /// <summary>Which part of a row a control is, for the test's message.</summary>
    private static string PartOf(FrameworkElement element) => element switch
    {
        Grid => "row",
        TextBox => "hex box",
        Slider => "slider",
        Button => "swatch",
        _ => "control",
    };

    private static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(new Point(0, 0), element.RenderSize));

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

    private sealed record Entry(string Text, double Top, double FontSize, FontWeight FontWeight);

    private sealed record ReachMeasure(string Where, double ViewportHeight, double ExtentHeight, string[] Problems);

    private sealed record WidthMeasure(double Minimum, string[] Problems);

    private sealed record HeaderMeasure(double Width, string[] Problems);
}
