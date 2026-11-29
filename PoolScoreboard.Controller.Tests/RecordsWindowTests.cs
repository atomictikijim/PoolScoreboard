using System.IO;
using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Reads the records window the way an operator reads it: built on the shared WPF thread against the app's theme
/// (see <see cref="WpfTestThread"/>), shown off the visible desktop so its bindings resolve, and the table and the
/// head-to-head panel read back through the named controls. What the counts are is <c>MatchArchiveTests</c>' job;
/// what this checks is that the window shows them and follows the two picks.
/// </summary>
public sealed class RecordsWindowTests
{
    /// <summary>
    /// The width <c>RecordsWindow.xaml</c>'s comment records at the 740 floor (measured 123.6), per scaling: 124 at the
    /// 125% it was measured at, and 122 at 100%, where the frame leaves the content two points narrower. The name column
    /// is derived from the row's declarations, but not so that a different number could take these ones' place.
    /// </summary>
    private static readonly Dictionary<double, double> NameAtTheFloor = new() { [1.0] = 122, [1.25] = 124 };

    private static readonly DateTimeOffset At = new(2026, 11, 27, 21, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void ShowsEveryNameThatPlayed_WithItsMatchesWonLostAndRate()
    {
        using var folder = new TempFolder();

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(40)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At.AddMinutes(20)));
        archive.Matches.Add(Record("Alice", "Carol", homeWon: false, At));
        Assert.True(folder.Store.TrySave(archive));

        var (rows, placeholderVisible) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var list = (ItemsControl)window.FindName("RecordsList");
                var placeholder = (TextBlock)window.FindName("NoRecordsText");

                return (list.Items.Cast<PlayerRecordRow>().ToArray(), placeholder.Visibility == Visibility.Visible);
            }
            finally
            {
                window.Close();
            }
        });

        // Most wins first, then most matches — Alice played three and won one, and leads a three-way tie on wins.
        Assert.Equal(new[] { "Alice", "Bob", "Carol" }, rows.Select(row => row.Name));
        Assert.Equal((3, 1, 2), (rows[0].Played, rows[0].Won, rows[0].Lost));
        Assert.Equal("33%", rows[0].Rate);
        Assert.Equal("50%", rows[1].Rate);
        Assert.Equal("100%", rows[2].Rate);
        Assert.False(placeholderVisible);
    }

    [Fact]
    public void TheHeadToHeadPanelFollowsTheTwoPickedNames()
    {
        using var folder = new TempFolder();

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(40)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At.AddMinutes(20)));
        archive.Matches.Add(Record("Alice", "Carol", homeWon: true, At.AddMinutes(10)));
        Assert.True(folder.Store.TrySave(archive));

        var (openingTitle, openingDetail, pickedTitle, pickedDetail, sameNameTitle) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var title = (TextBlock)window.FindName("HeadToHeadTitleText");
                var detail = (TextBlock)window.FindName("HeadToHeadDetailText");

                // The two who have won the most are picked when it opens, so the panel says something at once.
                var opening = (title.Text, detail.Text);

                window.SecondPlayer = "Carol";
                window.UpdateLayout();
                var againstCarol = (title.Text, detail.Text);

                window.SecondPlayer = "Alice";
                window.UpdateLayout();

                return (opening.Item1, opening.Item2, againstCarol.Item1, againstCarol.Item2, title.Text);
            }
            finally
            {
                window.Close();
            }
        });

        // Alice won two of the three they played; the newest of those was Bob's win. The date is formatted in the
        // machine's own time zone, so the expectation is built the same way rather than from a fixed string.
        var lastAgainstBob = At.AddMinutes(40).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        var lastAgainstCarol = At.AddMinutes(10).ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        Assert.Equal("Alice 1 – 1 Bob", openingTitle);
        Assert.Equal($"2 matches · last played {lastAgainstBob}, Bob 2 – 1 Alice", openingDetail);

        Assert.Equal("Alice 1 – 0 Carol", pickedTitle);
        Assert.Equal($"1 match · last played {lastAgainstCarol}, Alice 2 – 1 Carol", pickedDetail);

        // The same name twice is not a pairing: the archive refuses it, and the panel says so rather than
        // counting a player against themselves.
        Assert.Equal("Pick two different players.", sameNameTitle);
    }

    [Fact]
    public void AnEmptyHistorySaysSo_WithoutAskingForPicksItCannotOffer()
    {
        using var folder = new TempFolder();

        var (rowCount, placeholderVisible, placeholderText, titleText, detailText) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var placeholder = (TextBlock)window.FindName("NoRecordsText");
                var title = (TextBlock)window.FindName("HeadToHeadTitleText");

                return (
                    ((ItemsControl)window.FindName("RecordsList")).Items.Count,
                    placeholder.Visibility == Visibility.Visible,
                    placeholder.Text,
                    title.Text,
                    ((TextBlock)window.FindName("HeadToHeadDetailText")).Text);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Equal(0, rowCount);
        Assert.True(placeholderVisible);
        Assert.Contains("No matches recorded yet", placeholderText);

        // Telling an operator to pick two names from an empty list is advice they cannot follow.
        Assert.Equal("No two players to compare yet.", titleText);
        Assert.Equal("Nothing recorded yet.", detailText);
    }

    [Fact]
    public void OneNameOnItsOwn_IsStillNotAPairingToPick()
    {
        using var folder = new TempFolder();

        // A side the operator never named occupies the record but is not a player, so this history holds one name.
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alice", "   ", homeWon: true, At));
        Assert.True(folder.Store.TrySave(archive));

        var (rowCount, titleText, detailText) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                return (
                    ((ItemsControl)window.FindName("RecordsList")).Items.Count,
                    ((TextBlock)window.FindName("HeadToHeadTitleText")).Text,
                    ((TextBlock)window.FindName("HeadToHeadDetailText")).Text);
            }
            finally
            {
                window.Close();
            }
        });

        // One name is a row and nothing to pick against, so the panel says what is missing rather than asking.
        Assert.Equal(1, rowCount);
        Assert.Equal("No two players to compare yet.", titleText);
        Assert.Equal("One more player and there is something to compare.", detailText);
    }

    /// <summary>
    /// The window dragged short, which nothing had checked: the head-to-head panel sits in the star row and has no
    /// scroller of its own, so a short window clips its last line off instead of offering it.
    /// </summary>
    [Fact]
    public void TheHeadToHeadPanelStaysInAShortWindow()
    {
        using var folder = new TempFolder();

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(40)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At));
        Assert.True(folder.Store.TrySave(archive));

        var problems = WindowSurface.InWindow(
            () => new RecordsWindow(folder.Store),
            window => WindowSurface.AtItsFloor(window, "records", atFloor =>
            {
                var content = (FrameworkElement)atFloor.Content;

                // The panel's border, not the text inside it: measured on the text, a window that clips the border and
                // both lines still passes.
                var detail = (FrameworkElement)atFloor.FindName("HeadToHeadDetailText");
                var panel = WindowSurface.Ancestors(detail).OfType<Border>().First();
                var panelBottom = WindowSurface.Bounds(panel, content).Bottom;

                return panelBottom > content.ActualHeight + 0.5
                    ? new[] { $"the head-to-head panel ends {Math.Round(panelBottom)} down the window's {Math.Round(content.ActualHeight)} tall content, so its last line is cut off" }
                    : [];
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The window narrowed, which nothing had checked, and then narrowed further than the pickers' edge asks: the table's
    /// name column is the star, and the four count columns beside it plus the 330-point head-to-head panel took so much
    /// that at the 420 first set the names had 10 points — one character — with the pickers' 354 still inside the window.
    /// What is asked here is that a name can be read: 100 points, about fifteen characters at 13px, that the seeded
    /// eighteen-character name is still whole rather than ending in an ellipsis, and the count beside it 6 points clear
    /// rather than running into it — "Longname 3" reads as one name. The clear space is a
    /// spacer column between them, so it is measured in the layout and not in the data: a short name in the same cell
    /// has the same 6 points beside it. The column itself is held to the 124 the header comment quotes, so the comment
    /// cannot outlive the layout it describes.
    /// </summary>
    [Fact]
    public void TheRecordTableKeepsAReadableNameInANarrowWindow()
    {
        using var folder = new TempFolder();

        // One match, so the row measured is the name written here: eighteen characters needing 119.8 of the 123.6.
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bartholomew Longer", "Alexandra Longna", homeWon: true, At));
        Assert.True(folder.Store.TrySave(archive));

        var problems = WindowSurface.InWindow(
            () => new RecordsWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "records", atNarrowest =>
            {
                var list = (ItemsControl)atNarrowest.FindName("RecordsList");
                var row = list.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                if (row is null)
                    return new[] { "the table has no row to measure, so nothing was laid out" };

                // The player's own name in that row, found by the text the row was given.
                var name = ((PlayerRecordRow)list.Items[0]).Name;
                var cell = WindowSurface.TextBlocks(row).First(block => block.Text == name);

                var problems = new List<string>();

                if (cell.ActualWidth < WindowSurface.ReadableNameWidth)
                    problems.Add($"the name column gets {Math.Round(cell.ActualWidth)} points, under the {WindowSurface.ReadableNameWidth} a fifteen-character name needs at 13px");

                // The name column is what the row's fixed columns leave, derived from the markup rather than written down:
                // the eight-point spacer and the four 50-point counts, pinned as the list they are so a count cut by six
                // fails here rather than quietly widening the name.
                var rowGrid = (Grid)cell.Parent;
                var (declared, rowMismatch) = WindowSurface.DeclaredColumns(rowGrid, "row", RowColumns, "the spacer and four 50-point counts");
                if (rowMismatch is not null)
                    problems.Add(rowMismatch);

                // The name gives way to the window's own row as well: the table is the star beside a 24-point gap and the
                // 330-point head-to-head panel, so those declarations are pinned the same way and the width is what both
                // grids leave.
                // Found by its shape rather than by a width: three columns, the table's star then two fixed ones.
                var outer = WindowSurface.Ancestors(rowGrid)
                    .OfType<Grid>()
                    .FirstOrDefault(grid => grid.ColumnDefinitions.Count == 3
                        && grid.ColumnDefinitions.Skip(1).All(column => column.Width.IsAbsolute));

                if (outer is null)
                {
                    problems.Add("the table is not beside a gap and a fixed panel, so the name column's remainder cannot be derived");
                    return problems.ToArray();
                }

                var (outerDeclared, windowMismatch) = WindowSurface.DeclaredColumns(outer, "window", WindowColumns, "the 24-point gap and the 330-point panel");
                if (windowMismatch is not null)
                    problems.Add(windowMismatch);

                var expected = outer.ActualWidth - outerDeclared.Sum() - declared.Sum();

                if (Math.Abs(cell.ActualWidth - expected) > 0.5)
                    problems.Add($"the name column is {Math.Round(cell.ActualWidth)}, where the row's own columns leave {Math.Round(expected)}");

                // The floor's content width is pinned at each scaling that was measured, so the comment's numbers are
                // asked by arithmetic on the machine at hand: one whose frame stops leaving 684 or 686 fails here rather
                // than passing on a derivation that quietly follows the narrower content.
                var content = (FrameworkElement)atNarrowest.Content;
                var scale = WindowSurface.Scale(atNarrowest);

                if (WindowSurface.ContentAtFloor(atNarrowest, atNarrowest.MinWidth) is { } pinnedContent
                    && Math.Abs(content.ActualWidth - pinnedContent) > 0.5)
                    problems.Add($"the floor's content is {Math.Round(content.ActualWidth)}, not the {pinnedContent} a {scale:0.##} scaling leaves from {atNarrowest.MinWidth}, so the comment's numbers were measured on a different frame");

                // The derivation is not allowed to land on a quieter number: a floor that stops giving the 124 the comment
                // records fails here rather than passing on whatever it does give.
                if (NameAtTheFloor.TryGetValue(scale, out var recordedName) && Math.Round(expected) != recordedName)
                    problems.Add($"the floor's columns leave {Math.Round(expected)} for the name, not the {recordedName} its comment records at {scale:0.##} scaling");

                // Readable is not the same as on screen: the cell trims, so a width change can steal characters without
                // moving a box.
                if (WindowSurface.Ellipsised(cell) is { } trimmed)
                    problems.Add(trimmed);

                // And room after it: column 2 of the row is the PLAYED count, and the two boxes must not meet. Both are
                // read as boxes, so the gap is the layout's whatever the row is called.
                var count = WindowSurface.TextBlocks(row).First(block => Grid.GetColumn(block) == 2);
                var nameRight = WindowSurface.Bounds(cell, content).Right;
                var countLeft = WindowSurface.Bounds(count, content).Left;

                if (countLeft - nameRight < WindowSurface.MinimumGutter)
                    problems.Add($"the name cell ends {Math.Round(nameRight)} across and the PLAYED cell starts {Math.Round(countLeft)}, so a name that fills it reads as one word with the count");

                // The cell trims, so a name the column cannot hold ends in an ellipsis: the tip is how the operator reads
                // the rest of it.
                if (cell.ToolTip as string != cell.Text)
                    problems.Add($"'{cell.Text}' can end in an ellipsis and its tip says '{cell.ToolTip as string ?? "nothing"}', so the rest of the name cannot be read");

                return problems.ToArray();
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// Records' columns are declared twice too, and its case is the wider one: a count cell narrowed in the header alone leaves every row's cells exactly where they were.
    /// </summary>
    [Fact]
    public void TheRecordRowsUseTheSameColumnsAsTheHeader()
    {
        using var folder = new TempFolder();
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alexandra Longname", "Bartholomew Longer", homeWon: true, At));
        Assert.True(folder.Store.TrySave(archive));
        var problems = WindowSurface.InWindow(
            () => new RecordsWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "records", atNarrowest =>
                WindowSurface.ColumnsOutOfLine(atNarrowest, "RecordsList", "NAME", (PlayerRecordRow item) => item.Name)));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The header comment's numbers held to the ones the facts above measure: <c>RecordsWindow.xaml</c> explains the
    /// window with 124 at its 740 floor, and with the four 50-point counts, the 8-point spacer, the 330-point panel and
    /// its 24 gap its grids declare. A comment edited on its own is how this review started — it carried the old floor's
    /// numbers and nothing failed — so the prose is read here rather than trusted.
    /// </summary>
    [Fact]
    public void TheHeaderCommentQuotesTheNumbersItsFactsHold()
    {
        var header = WindowComment.Header("RecordsWindow.xaml");

        var held = new[] { NameAtTheFloor[1.25] }.Concat(RowColumns).Concat(WindowColumns).ToArray();
        var quoted = WindowComment.Numbers(header);

        var unquoted = held.Distinct().Where(number => !quoted.Contains(number)).ToArray();
        Assert.True(
            unquoted.Length == 0,
            $"the header comment no longer quotes {string.Join(", ", unquoted)}, which the window's facts hold");

        // The other direction: a claim the comment makes has to be one a fact holds, so an edited number fails even if
        // the original is still quoted elsewhere in the prose. There has to be a claim at all, too: reworded out of the
        // shape a claim is read from, the set comes back empty and would pass this for the wrong reason.
        var claimed = WindowComment.AtTheFloor(header);
        Assert.True(
            claimed.Count > 0,
            "the header comment puts no width against a floor, so the numbers it explains itself with were not checked");

        var unheld = claimed.Where(number => !held.Contains(number)).ToArray();
        Assert.True(
            unheld.Length == 0,
            $"the header comment claims {string.Join(", ", unheld)} at its floor, which no fact holds");
    }

    /// <summary>Records' table declares its columns in the row template: the spacer and the four 50-point counts.</summary>
    private static readonly double[] RowColumns = [8, 50, 50, 50, 50];

    /// <summary>
    /// The window's row outside the table: the gap beside it and the 330-point head-to-head panel, which the name
    /// column's remainder is also measured against.
    /// </summary>
    private static readonly double[] WindowColumns = [24, 330];

    private static RecordsWindow CreateWindow(MatchHistoryStore store) =>
        new(store)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = -20000,
            Top = -20000
        };

    private static MatchRecord Record(string home, string away, bool homeWon, DateTimeOffset when) => new()
    {
        MatchId = Guid.NewGuid().ToString("n"),
        CompletedAt = when,
        GameType = GameType.EightBall,
        RaceToMode = RaceToMode.Split,
        HomeName = home,
        HomeTeamName = "Team H",
        HomeRaceTo = 2,
        HomeScore = homeWon ? 2 : 1,
        AwayName = away,
        AwayTeamName = "Team A",
        AwayRaceTo = 2,
        AwayScore = homeWon ? 1 : 2,
        HomeWon = homeWon
    };

    private sealed class TempFolder : IDisposable
    {
        public TempFolder() =>
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "poolscoreboard-records-window-tests", Guid.NewGuid().ToString("n"));

        public string Path { get; }

        public MatchHistoryStore Store => new(Path);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder is not worth failing a passing test over.
            }
        }
    }
}
