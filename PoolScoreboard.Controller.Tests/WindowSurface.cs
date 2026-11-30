using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A real window from one of the app's screens, built off the visible desktop on the shared WPF thread: what the
/// layout guards measure. One copy of the placement, the single <see cref="Window.Show" /> and the close, so a guard of
/// any screen is made the same way, and the tree walk every one of them reads.
/// </summary>
internal static class WindowSurface
{
    /// <summary>
    /// The width a table's name column needs before a name can be read: about fifteen characters of the 13px text the
    /// rows use. Shared so a fact and a render cannot disagree about what counts as readable.
    /// </summary>
    internal const double ReadableNameWidth = 100;

    /// <summary>
    /// How much clear space a cell owes its neighbour before the two read as one word: the margin these rows set, less
    /// what sub-pixel layout can take.
    /// </summary>
    internal const double MinimumGutter = 6;

    /// <summary>
    /// Builds the window, shows it so its tree loads and its templates run, and hands it to <paramref name="read" /> a
    /// layout later. <paramref name="prepare" /> runs before it is shown, where a binding has to be in place by the
    /// time the tree loads.
    /// </summary>
    internal static T InWindow<TWindow, T>(
        Func<TWindow> make,
        Func<TWindow, T> read,
        Action<TWindow>? prepare = null,
        [CallerMemberName] string? fact = null)
        where TWindow : Window =>
        WpfTestThread.InvokeWithin(
            () =>
            {
                var window = make();
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.ShowActivated = false;
                window.ShowInTaskbar = false;
                window.Left = -20000;
                window.Top = -20000;

                prepare?.Invoke(window);

                try
                {
                    // Showing it is what loads the tree: a window's templates and bindings only run once it has a
                    // handle.
                    window.Show();
                    window.UpdateLayout();
                    return read(window);
                }
                finally
                {
                    window.Close();
                }
            },
            // The one budget, the same one a screen that shows its own window gets: it bounds a wedge rather than
            // measuring a screen, so the slowest of them — the flag picker, about three seconds — and the quickest
            // are owed the same number, and one constant says what that is.
            WpfTestThread.WindowBudget,
            // Named for the fact rather than for this method, so the wait and work the queue records at the end of a run
            // are the fact's: a row per screen measured, not one row for every window in the suite.
            fact);

    /// <summary>Every element the window has drawn, its templates' contents included, nearest ancestor first.</summary>
    internal static IEnumerable<FrameworkElement> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is FrameworkElement element)
                yield return element;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    /// <summary>Every <see cref="TextBlock" /> among them.</summary>
    internal static IEnumerable<TextBlock> TextBlocks(DependencyObject root) => Descendants(root).OfType<TextBlock>();

    /// <summary>The element's visual ancestors, nearest first.</summary>
    internal static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element);
             parent is not null;
             parent = VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    /// <summary>
    /// The footer button every screen has, found by its caption rather than by a name — Close on the five that dismiss
    /// a result, Cancel on the flag picker.
    /// </summary>
    internal static Button? FooterButton(Window window, string caption) =>
        Descendants((DependencyObject)window.Content)
            .OfType<Button>()
            .FirstOrDefault(button => button.Content as string == caption);

    /// <summary>
    /// Puts the window at its own minimum size and asks the two things every screen owes a window dragged short: a floor
    /// at all, and a Close button that was laid out. <paramref name="measure" /> is whatever that screen would otherwise
    /// lose, measured at the floor.
    /// </summary>
    internal static string[] AtItsFloor(
        Window window,
        string name,
        Func<Window, string[]>? measure = null,
        string footer = "Close")
    {
        // Without a floor the window can be dragged until the screen's last content is gone, and no scroll position
        // brings back what has no height to be drawn in.
        if (window.MinHeight <= 0)
            return new[] { $"the {name} window has no minimum height" };

        window.Height = window.MinHeight;
        window.UpdateLayout();

        var problems = new List<string>();

        if (measure is not null)
            problems.AddRange(measure(window));

        // The footer is the grid's last row, so what a short window takes from it is the row itself.
        var button = FooterButton(window, footer);
        if (button is null)
            problems.Add($"the window has no {footer} button");
        else if (button.ActualHeight <= 0)
            problems.Add($"the {footer} button has no height, so its row is not laid out");

        return problems.ToArray();
    }

    /// <summary>
    /// Sets the window to its own minimum width and asks that it has one. <paramref name="measure" /> is what that
    /// screen would otherwise lose at that width.
    /// </summary>
    internal static string[] AtItsNarrowest(Window window, string name, Func<Window, string[]>? measure = null)
    {
        // Without one the window can be narrowed until a row's last control is drawn past the edge, where no scroll
        // position brings it back.
        if (window.MinWidth <= 0)
            return new[] { $"the {name} window has no minimum width" };

        window.Width = window.MinWidth;
        window.UpdateLayout();

        return measure?.Invoke(window) ?? [];
    }

    /// <summary>The scaling this window is drawn at, to the two decimals the width pins are keyed on.</summary>
    internal static double Scale(Window window) => Math.Round(VisualTreeHelper.GetDpi(window).PixelsPerDip, 2);

    /// <summary>
    /// The content width a window set to <paramref name="floor" /> should give at the scaling it is drawn at, or null at
    /// a scaling nobody has measured.
    /// <para>
    /// A window's non-client area is sized in device pixels by the OS and handed back in DIPs, so the same
    /// <c>MinWidth</c> leaves two machines two client widths: 660 gives 604 at 100% and 606 at 125%, and 740 gives 684
    /// and 686. That pair — 56 points of frame and margin at 100%, 54 at 125% — is the whole of what was measured, and
    /// pinning it is what lets a column comment's numbers be checked by arithmetic wherever the suite runs, rather than
    /// only on the machine they were taken on.
    /// </para>
    /// </summary>
    internal static double? ContentAtFloor(Window window, double floor) =>
        Scale(window) switch
        {
            >= 0.99 and < 1.01 => floor - 56,
            >= 1.24 and < 1.26 => floor - 54,
            _ => null,
        };

    /// <summary>
    /// Everything a narrow window can cut. A control or a line drawn past either edge of the content, because a grid
    /// paints a row too wide for it over its neighbours rather than losing it; a text box whose line is wider than the
    /// window; and what <see cref="OverlongWords" /> finds in the same blocks.
    /// </summary>
    internal static string[] Clipped(Window window)
    {
        var content = (FrameworkElement)window.Content;
        var width = content.ActualWidth;

        var elements = Descendants(content).Where(element => element.IsVisible).ToArray();
        var texts = TextBlocksIn(elements);

        var controls = elements
            .Where(element => element is Button or ComboBox or TextBox or Slider)
            .SelectMany(control => PastTheEdge($"'{Describe(control)}'", Bounds(control, content), width));

        var lines = texts
            .SelectMany(text => PastTheEdge($"the line starting '{Excerpt(text.Text)}'", Bounds(text, content), width));

        return [.. controls, .. lines, .. OverlongWordsIn(texts)];
    }

    /// <summary>
    /// The message for each edge of the content a box crosses, or none when it is inside both. Both are asked because a
    /// box laid out left of the content is off the window as surely as one past its right edge — the live screen's
    /// footer sits flush at 0, the side the sweep had called contained without asking.
    /// </summary>
    private static IEnumerable<string> PastTheEdge(string caption, Rect box, double width)
    {
        if (box.Right > width + 0.5)
            yield return $"{caption} ends {Math.Round(box.Right)} across the window's {Math.Round(width)} wide content";

        if (box.Left < -0.5)
            yield return $"{caption} starts {Math.Round(box.Left)} across the window's {Math.Round(width)} wide content";
    }

    /// <summary>
    /// Words too long for the box that wraps them. Wrapping breaks between words and not inside one, so such a word is
    /// painted past its block without ever making it wider — the one fault neither a control's bounds nor a line's width
    /// can show, since the block is exactly as wide as its column and the overrun happens inside it. Text that trims on
    /// purpose is left alone: it is meant to end in an ellipsis.
    /// <para>
    /// <see cref="Clipped" /> asks this of blocks it has already collected. A screen asks it directly when a narrow
    /// column is not the question: a word with no break in it arrives with the text — a URL, a path, a data URI — and
    /// would be cut in the middle whatever the window's width.
    /// </para>
    /// </summary>
    internal static string[] OverlongWords(DependencyObject root) => OverlongWordsIn(TextBlocksIn(Descendants(root)));

    private static TextBlock[] TextBlocksIn(IEnumerable<FrameworkElement> elements) =>
        elements
            .OfType<TextBlock>()
            .Where(text => text.IsVisible && !string.IsNullOrWhiteSpace(text.Text))
            .ToArray();

    private static string[] OverlongWordsIn(IEnumerable<TextBlock> texts) =>
        texts
            .Where(text => text.TextTrimming == TextTrimming.None)
            .SelectMany(text => LongestWord(text) is { } word ? new[] { (text, word) } : [])
            .Where(entry => entry.word.Width > entry.text.ActualWidth + 0.5)
            .Select(entry => $"'{entry.word.Word}' needs {Math.Round(entry.word.Width)} of the {Math.Round(entry.text.ActualWidth)} its box gives")
            .ToArray();

    /// <summary>The widest word in the text, measured at the block's own font — wrapping can break between words but not inside one.</summary>
    private static (string Word, double Width)? LongestWord(TextBlock text) =>
        text.Text
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => (Word: word, Width: Measure(word, text)))
            .OrderByDescending(word => word.Width)
            .FirstOrDefault();

    /// <summary>The width the block's whole text needs at its own font, whatever box it has been given.</summary>
    internal static double TextWidth(TextBlock text) => Measure(text.Text, text);

    private static double Measure(string word, TextBlock text) =>
        new FormattedText(
            word,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
            text.FontSize,
            Brushes.Black,
            VisualTreeHelper.GetDpi(text).PixelsPerDip)
        .WidthIncludingTrailingWhitespace;

    /// <summary>
    /// The absolute columns a grid declares, in order, checked against the list the window's comment describes. The star
    /// columns are not in it — they are the remainder these leave — so this list is the part of a width change that can
    /// pass unseen.
    /// <para>
    /// A table declares its columns twice, across the header and in the template every row is built from, so the caller
    /// hands both grids the one list it holds for that table: two copies of <c>130, 8, 82</c> in a test could drift
    /// apart as surely as the markup could.
    /// </para>
    /// </summary>
    /// <param name="subject">Which grid is being read, worded as the fact reports it: <c>row</c>, <c>header</c> or <c>window</c>.</param>
    /// <param name="declared">The columns the markup declares, as the caller's one list for that grid.</param>
    /// <param name="what">What the numbers are, for the message — "the 24-point gap and the 330-point panel".</param>
    /// <returns>The grid's absolute columns, and the problem to report when they are a different list.</returns>
    internal static (double[] Columns, string? Mismatch) DeclaredColumns(
        Grid grid,
        string subject,
        double[] declared,
        string what)
    {
        var actual = grid.ColumnDefinitions
            .Where(column => column.Width.IsAbsolute)
            .Select(column => column.Width.Value)
            .ToArray();

        return (actual, actual.SequenceEqual(declared)
            ? null
            : $"the {subject}'s fixed columns are {string.Join(", ", actual)}, not {what} the comment describes");
    }

    /// <summary>
    /// A table is one set of columns declared twice — across the header and in the template every row is built from — so
    /// the two lists must be the same list. Found from the window rather than handed two grids, because that walk is the
    /// same on every screen that declares a table: the list by name, its first row, the heading the header starts with,
    /// and the cell holding the name that row was given.
    /// <para>
    /// Compared as declarations, not as laid-out widths: a row's grid sits inside a padded border, where equal columns
    /// would measure differently and a real drift hide behind the padding. A header over the wrong column is the one
    /// fault of a width change a picture cannot show — it still looks like a table.
    /// </para>
    /// </summary>
    internal static string[] ColumnsOutOfLine<TItem>(Window window, string list, string firstHeading, Func<TItem, string> nameOf)
        where TItem : class
    {
        if (window.FindName(list) is not ItemsControl rows)
            return [$"the window has no {list} list, so there is no table to compare"];

        if (rows.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement row)
            return ["the table has no row to measure, so nothing was laid out"];

        var header = (Grid)TextBlocks((FrameworkElement)window.Content).First(block => block.Text == firstHeading).Parent;
        var cells = (Grid)TextBlocks(row).First(block => block.Text == nameOf((TItem)rows.Items[0])).Parent;

        if (header.ColumnDefinitions.Count != cells.ColumnDefinitions.Count)
            return
            [
                $"the header declares {header.ColumnDefinitions.Count} columns and a row {cells.ColumnDefinitions.Count}, so one of the two was added to on its own"
            ];

        var labels = header.Children
            .OfType<TextBlock>()
            .GroupBy(Grid.GetColumn)
            .ToDictionary(group => group.Key, group => group.First().Text);

        for (var column = 0; column < header.ColumnDefinitions.Count; column++)
        {
            var head = header.ColumnDefinitions[column].Width;
            var cell = cells.ColumnDefinitions[column].Width;

            if (head != cell)
                return
                [
                    $"{(labels.TryGetValue(column, out var label) ? $"the {label} column" : $"column {column}, which has no heading")} is Width=\"{Declared(head)}\" in the header and Width=\"{Declared(cell)}\" in the rows, so the header sits over a different part of the row"
                ];
        }

        return [];
    }

    private static string Declared(GridLength width) =>
        width.IsStar ? (width.Value == 1 ? "*" : $"{width.Value}*")
        : width.IsAuto ? "Auto"
        : $"{width.Value}";

    private static string Excerpt(string text) => text.Length <= 24 ? text : text[..24] + "…";

    private static string Describe(FrameworkElement control) => control switch
    {
        Button button => button.Content as string ?? "(button)",
        ComboBox => "(picker)",
        TextBox => "(box)",
        Slider => "(slider)",
        _ => control.GetType().Name,
    };

    /// <summary>
    /// Whether a cell is showing its text in full. A cell that trims on purpose ends in an ellipsis once its text needs
    /// more room than the column gives — the one loss a readable column can suffer without any box moving, which is why
    /// "at least 100 points" is not the same claim as "the name is still on screen".
    /// </summary>
    internal static string? Ellipsised(TextBlock cell) => Overflow(cell, cell.ActualWidth, "its column");

    /// <summary>
    /// Whether a block's text fits the room it was given. A trimming cell stays the width of its column and ends in an
    /// ellipsis; one that does not trim is arranged as wide as its text wants, so its own width can never show the loss —
    /// it is <paramref name="room" />, the box it sits in, that has to be asked.
    /// </summary>
    internal static string? Overflow(TextBlock text, double room, string where)
    {
        var needed = TextWidth(text);

        return needed > room + 0.5
            ? $"'{text.Text}' needs {Math.Round(needed)} points and {where} gives {Math.Round(room)}, so it {(text.TextTrimming == TextTrimming.None ? "is painted past it" : "ends in an ellipsis")}"
            : null;
    }

    /// <summary>The element's box in another element's coordinates.</summary>
    internal static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(new Point(0, 0), element.RenderSize));
}
