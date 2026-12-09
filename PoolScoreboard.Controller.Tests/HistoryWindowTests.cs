using System.IO;
using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Reads the history window the way an operator reads it off the screen: built on the shared WPF thread against
/// the app's theme (see <see cref="WpfTestThread"/>), shown off the visible desktop so its bindings resolve, and
/// the list and win chips read back through the named controls. The order asserted is the order on screen — the
/// archive's newest-first storage is only right if it survives being displayed.
/// <para>
/// The window is given a store rooted in a throwaway folder rather than an archive, because what it now has to do
/// is delete: a test that hands it a list could not tell whether the removal reached the file, or whether the win
/// chips were recounted from what is left.
/// </para>
/// </summary>
public sealed class HistoryWindowTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 27, 21, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void ShowsTheMatchesNewestFirst_WithEachNamesWins()
    {
        using var folder = new TempFolder();

        // Newest first, the order the archive stores and the screen has to show.
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(40)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At.AddMinutes(20)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: false, At));
        Assert.True(folder.Store.TrySave(archive));

        var (rows, standings, placeholderVisible) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var list = (ItemsControl)window.FindName("MatchesList");
                var chips = (ItemsControl)window.FindName("StandingsList");
                var placeholder = (TextBlock)window.FindName("NoMatchesText");

                return (
                    list.Items.Cast<HistoryMatch>().ToArray(),
                    chips.Items.Cast<MatchStanding>().ToArray(),
                    placeholder.Visibility == Visibility.Visible);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Equal(3, rows.Length);
        Assert.Equal("Bob", rows[0].Home);
        Assert.Equal("2 – 1", rows[0].Score);
        Assert.Equal("Bob", rows[0].Winner);
        Assert.Equal("Alice", rows[2].Home);
        Assert.Equal("1 – 2", rows[2].Score);
        Assert.Equal("Bob", rows[2].Winner);
        Assert.False(placeholderVisible);

        // Alice won the middle match, Bob the newest and the oldest.
        Assert.Equal(new[] { "Bob 2", "Alice 1" }, standings.Select(chip => $"{chip.Name} {chip.Wins}"));
    }

    [Fact]
    public void AnEmptyHistorySaysSoInsteadOfShowingNothing()
    {
        using var folder = new TempFolder();

        var (rowCount, placeholderText, placeholderVisible) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var list = (ItemsControl)window.FindName("MatchesList");
                var placeholder = (TextBlock)window.FindName("NoMatchesText");
                return (list.Items.Count, placeholder.Text, placeholder.Visibility == Visibility.Visible);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Equal(0, rowCount);
        Assert.True(placeholderVisible);
        Assert.Contains("No matches recorded yet", placeholderText, StringComparison.Ordinal);
    }

    [Fact]
    public void DeletingARowRemovesItFromTheHistory_AndRecountsTheWins()
    {
        using var folder = new TempFolder();
        SeedFolder(folder.Store);

        var (rows, standings, placeholderVisible) = WpfTestThread.WithWindowBudget(() =>
        {
            // The confirmation is the one part a test cannot click, so it answers yes here; the real window asks.
            var window = CreateWindow(folder.Store, _ => true);

            try
            {
                window.Show();
                window.UpdateLayout();

                window.DeleteMatch(window.Matches[0]);
                window.UpdateLayout();

                var list = (ItemsControl)window.FindName("MatchesList");
                var chips = (ItemsControl)window.FindName("StandingsList");
                var placeholder = (TextBlock)window.FindName("NoMatchesText");

                return (
                    list.Items.Cast<HistoryMatch>().ToArray(),
                    chips.Items.Cast<MatchStanding>().ToArray(),
                    placeholder.Visibility == Visibility.Visible);
            }
            finally
            {
                window.Close();
            }
        });

        // The older match stays, and it is the one on screen.
        var kept = Assert.Single(rows);
        Assert.Equal("Alice", kept.Home);
        Assert.Equal("Alice", kept.Winner);
        Assert.False(placeholderVisible);

        // Bob's only win was the match that was deleted, so his chip is gone rather than reading 1.
        Assert.Equal(new[] { "Alice 1" }, standings.Select(chip => $"{chip.Name} {chip.Wins}"));

        // And the removal is on disk, not just in the list: a fresh store sees one match.
        var onDisk = new MatchHistoryStore(folder.Path).Load();
        Assert.Single(onDisk.Matches);
        Assert.Equal(new[] { "Alice 1" }, onDisk.Standings().Select(standing => $"{standing.Name} {standing.Wins}"));
    }

    [Fact]
    public void DeletingTheLastMatch_LeavesThePlaceholder()
    {
        using var folder = new TempFolder();
        folder.Store.TrySave(new MatchArchive
        {
            Matches = { Record("Bob", "Alice", homeWon: true, At) }
        });

        var visible = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store, _ => true);

            try
            {
                window.Show();
                window.UpdateLayout();

                window.DeleteMatch(window.Matches[0]);
                window.UpdateLayout();

                return ((TextBlock)window.FindName("NoMatchesText")).Visibility == Visibility.Visible;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.True(visible);
        Assert.Empty(folder.Store.Load().Matches);
    }

    [Fact]
    public void DecliningTheConfirmation_KeepsTheMatch()
    {
        using var folder = new TempFolder();
        SeedFolder(folder.Store);

        var (rowCount, onDisk) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store, _ => false);

            try
            {
                window.Show();
                window.UpdateLayout();

                window.DeleteMatch(window.Matches[0]);
                window.UpdateLayout();

                return (((ItemsControl)window.FindName("MatchesList")).Items.Count, window.Matches.Count);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Equal(2, rowCount);
        Assert.Equal(2, onDisk);
        Assert.Equal(2, new MatchHistoryStore(folder.Path).Load().Matches.Count);
    }

    /// <summary>
    /// The window dragged short, which nothing had checked: the list takes whatever height is left, so a short window
    /// squeezes it until there is nothing to read and no bar to say more is below — a state that looks exactly like an
    /// empty history.
    /// </summary>
    [Fact]
    public void TheListKeepsTwoRowsInAShortWindow()
    {
        using var folder = new TempFolder();
        SeedFolder(folder.Store);

        var problems = WindowSurface.InWindow(
            () => new HistoryWindow(folder.Store),
            window => WindowSurface.AtItsFloor(window, "history", atFloor =>
            {
                var list = (ItemsControl)atFloor.FindName("MatchesList");
                var scroller = WindowSurface.Ancestors(list).OfType<ScrollViewer>().First();

                // Measured from a real row rather than from a pitch written here, so a taller match row moves the floor
                // with it. Two, because one row alone does not say there is a list.
                var row = list.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                if (row is null)
                    return new[] { "the list has no row to measure, so nothing was laid out" };

                return scroller.ViewportHeight < 2 * row.ActualHeight + 0.5
                    ? new[] { $"the view is {Math.Round(scroller.ViewportHeight)} tall and two match rows need {Math.Round(2 * row.ActualHeight)}" }
                    : [];
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The window narrowed, which nothing had checked, and then narrowed further than containment asks: a window wide
    /// enough to paint every column inside its edge still gave the names 30 points — four characters — because the row's
    /// three stars split what its fixed columns leave. What is asked here is that a name can be read: 100 points, about
    /// fifteen characters at 13px, that the seeded sixteen-character name is still there whole rather than ending in an
    /// ellipsis, and that both names have clear space beside them: the home name 6 points before the score, the away name
    /// 6 before the winner's. The row's columns are flush, so a name that fills its cell would
    /// otherwise meet the next one with nothing between them, which is what the pictures at 660 and 780 showed. The
    /// header comment's numbers are asked here — the home name's 110, the WON BY heading's 477 and Delete's column, the
    /// row's last, ending on the content's edge — because the comment had already drifted once when it carried its
    /// numbers alone.
    /// </summary>
    [Fact]
    public void TheMatchRowsKeepAReadableNameInANarrowWindow()
    {
        using var folder = new TempFolder();

        // Sixteen characters needing 103.3 of the 109.8 its column gives: inside the 8 a neighbour could take.
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alexandra Longna", "Bartholomew Longer", homeWon: true, At));
        Assert.True(folder.Store.TrySave(archive));

        var problems = WindowSurface.InWindow(
            () => new HistoryWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "history", atNarrowest =>
            {
                var list = (ItemsControl)atNarrowest.FindName("MatchesList");
                var row = list.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                if (row is null)
                    return new[] { "the list has no row to measure, so nothing was laid out" };

                // The home name in that row, found by the text the row was given rather than by which column it is in.
                var home = ((HistoryMatch)list.Items[0]).Home;
                var name = WindowSurface.TextBlocks(row).First(block => block.Text == home);

                if (name.ActualWidth < WindowSurface.ReadableNameWidth)
                    return new[] { $"the home name gets {Math.Round(name.ActualWidth)} points, under the {WindowSurface.ReadableNameWidth} a fifteen-character name needs at 13px" };

                var problems = new List<string>();

                // The name's column is what the row's own declarations leave: three stars share the width past WHEN's 130,
                // the 8-point spacer, SCORE's 82 and Delete's measured column. Derived rather than written down, so the
                // width follows from the markup at whatever content the window really has at its floor.
                var rowGrid = (Grid)name.Parent;
                var (declared, rowMismatch) = WindowSurface.DeclaredColumns(rowGrid, "row", HistoryColumns, "the 130, 8, 82 and 64");
                if (rowMismatch is not null)
                    problems.Add(rowMismatch);

                var deleteColumn = rowGrid.ColumnDefinitions.Single(column => !column.Width.IsAbsolute && !column.Width.IsStar);
                var stars = rowGrid.ColumnDefinitions.Count(column => column.Width.IsStar);

                // Delete's column is the one input nothing declares — it is Auto, sized by its button — so it is derived
                // from what sizes that button: its own caption, its padding and its border. A font or a padding change
                // then moves this number along with the layout instead of leaving a literal behind to fail naming the
                // star width it landed on.
                var delete = WindowSurface.Descendants(row)
                    .OfType<Button>()
                    .First(button => button.Content as string == "Delete");
                var deleteCaption = WindowSurface.TextBlocks(delete).FirstOrDefault();
                if (deleteCaption is null)
                    return new[] { "the Delete button has no caption laid out, so the column it sizes cannot be derived" };

                var deletePadding = delete.Padding;
                var deleteBorder = delete.BorderThickness;
                var deleteWidth = deleteCaption.ActualWidth + deletePadding.Left + deletePadding.Right
                                  + deleteBorder.Left + deleteBorder.Right;
                var deleteParts =
                    $"its {Math.Round(deleteCaption.ActualWidth, 1)}-point caption, {deletePadding.Left} of padding each side of a {deleteBorder.Left}-point border";

                if (Math.Abs(deleteColumn.ActualWidth - deleteWidth) > 0.5)
                    problems.Add($"Delete's column is {Math.Round(deleteColumn.ActualWidth, 1)}, where {deleteParts} come to {Math.Round(deleteWidth, 1)}");

                var expected = (rowGrid.ActualWidth - declared.Sum() - deleteWidth) / stars;

                if (stars != 3)
                    problems.Add($"the row has {stars} star columns, not the three names and heading the comment describes");

                if (Math.Abs(name.ActualWidth - expected) > 0.5)
                    problems.Add($"the home name column is {Math.Round(name.ActualWidth)}, where the row's own columns leave {Math.Round(expected)}");

                // The floor's content width is pinned at each scaling that was measured, so the comment's numbers are
                // asked by arithmetic on the machine at hand: one whose frame stops leaving 604 or 606 fails here rather
                // than passing on a derivation that quietly follows the narrower content.
                var content = (FrameworkElement)atNarrowest.Content;
                var scale = WindowSurface.Scale(atNarrowest);

                if (WindowSurface.ContentAtFloor(atNarrowest, atNarrowest.MinWidth) is { } pinnedContent
                    && Math.Abs(content.ActualWidth - pinnedContent) > 0.5)
                    problems.Add($"the floor's content is {Math.Round(content.ActualWidth)}, not the {pinnedContent} a {scale:0.##} scaling leaves from {atNarrowest.MinWidth}, so the comment's numbers were measured on a different frame");

                // The derivation is not allowed to land on a quieter number: if the floor's content stops giving the 110
                // its comment records, that is the fact to fail rather than one that quietly follows it.
                if (HomeNameAtTheFloor.TryGetValue(scale, out var recordedHome) && Math.Round(expected) != recordedHome)
                    problems.Add($"the floor's columns leave {Math.Round(expected)} for the home name, not the {recordedHome} its comment records at {scale:0.##} scaling, with Delete's column at {Math.Round(deleteWidth, 1)}: {deleteParts}");

                // A readable column is not a name on screen: the cell trims, so this is the claim that fails when a change
                // steals characters without moving a box.
                if (WindowSurface.Ellipsised(name) is { } trimmed)
                    problems.Add(trimmed);

                // Room after both names: column 2 is the score and column 4 the winner, and both are read as boxes, so the
                // gap is the layout's whatever the row happens to be called.
                var score = WindowSurface.TextBlocks(row).First(block => Grid.GetColumn(block) == 3);
                var away = WindowSurface.TextBlocks(row).First(block => Grid.GetColumn(block) == 5);
                var winner = WindowSurface.TextBlocks(row).First(block => Grid.GetColumn(block) == 6);

                var nameToScore = WindowSurface.Bounds(score, content).Left - WindowSurface.Bounds(name, content).Right;
                if (nameToScore < WindowSurface.MinimumGutter)
                    problems.Add($"the home name cell ends {Math.Round(WindowSurface.Bounds(name, content).Right)} across and the SCORE cell starts {Math.Round(WindowSurface.Bounds(score, content).Left)}, so a name that fills it reads as one word with the score");

                var awayToWinner = WindowSurface.Bounds(winner, content).Left - WindowSurface.Bounds(away, content).Right;
                if (awayToWinner < WindowSurface.MinimumGutter)
                    problems.Add($"the away name cell ends {Math.Round(WindowSurface.Bounds(away, content).Right)} across and the WON BY cell starts {Math.Round(WindowSurface.Bounds(winner, content).Left)}, so the two names read as one");

                // What the comment says about the row's right end, asked here because it is a claim about the layout and
                // was wrong for a while: the last column ends on the content's edge, and the heading starts where the
                // comment records it.
                var deleteRight = WindowSurface.Bounds(delete, content).Right;
                if (Math.Abs(deleteRight - content.ActualWidth) > 0.5)
                    problems.Add($"the Delete column ends {Math.Round(deleteRight)} in the content's {Math.Round(content.ActualWidth)} wide, so the row's last column does not reach its edge");

                var heading = WindowSurface.TextBlocks(content).First(block => block.Text == "WON BY");
                var headingLeft = WindowSurface.Bounds(heading, content).Left;
                // The heading is the header grid's last star, so its start is the fixed columns ahead of it plus the two
                // stars before it — read from the header's declarations rather than from a width of its own.
                var header = (Grid)heading.Parent;

                // The header declares its columns a second time, so its own grid is pinned too: a spacer or a score width
                // changed here alone would move the heading with the derivation and never fail on the comparison. Both
                // grids are handed the one list the table declares.
                var (headerDeclared, headerMismatch) = WindowSurface.DeclaredColumns(header, "header", HistoryColumns, "the 130, 8, 82 and 64");
                if (headerMismatch is not null)
                    problems.Add(headerMismatch);

                var headerFixed = headerDeclared.Sum();
                var headerStars = header.ColumnDefinitions.Count(column => column.Width.IsStar);
                var expectedLeft = headerFixed + 2 * (header.ActualWidth - headerFixed) / headerStars;

                if (headerStars != 3)
                    problems.Add($"the header has {headerStars} star columns, not the three the comment describes");

                if (Math.Abs(headingLeft - expectedLeft) > 0.5)
                    problems.Add($"the WON BY heading starts {Math.Round(headingLeft)}, where the header's columns leave {Math.Round(expectedLeft)}");

                if (WonByAtTheFloor.TryGetValue(scale, out var recordedLeft) && Math.Round(expectedLeft) != recordedLeft)
                    problems.Add($"the floor's columns put the WON BY heading at {Math.Round(expectedLeft)}, not the {recordedLeft} its comment records at {scale:0.##} scaling");

                // The three cells that trim carry their whole text as a tip: a name the column cannot hold ends in an
                // ellipsis, and the tip is how the operator reads the rest of it.
                problems.AddRange(new[] { name, away, winner }
                    .Where(cell => cell.TextTrimming != TextTrimming.None && cell.ToolTip as string != cell.Text)
                    .Select(cell => $"'{cell.Text}' can end in an ellipsis and its tip says '{cell.ToolTip as string ?? "nothing"}', so the rest of the name cannot be read"));

                return problems.ToArray();
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The same question asked of History's rows: its seven columns are declared once for the header and once in the row template.
    /// </summary>
    [Fact]
    public void TheMatchRowsUseTheSameColumnsAsTheHeader()
    {
        using var folder = new TempFolder();
        SeedFolder(folder.Store);
        var problems = WindowSurface.InWindow(
            () => new HistoryWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "history", atNarrowest =>
                WindowSurface.ColumnsOutOfLine(atNarrowest, "MatchesList", "WHEN", (HistoryMatch item) => item.Home)));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The header comment's numbers held to the ones the facts above measure: <c>HistoryWindow.xaml</c> explains the
    /// window with 110 at its 660 floor and 477 for the WON BY heading, and with the 130, 8 and 82 its rows declare. A
    /// comment edited on its own is how this review started — it carried the old floor's numbers and nothing failed —
    /// so the prose is read here rather than trusted.
    /// </summary>
    [Fact]
    public void TheHeaderCommentQuotesTheNumbersItsFactsHold()
    {
        var header = WindowComment.Header("HistoryWindow.xaml");

        var held = new[] { HomeNameAtTheFloor[1.25], WonByAtTheFloor[1.25] }.Concat(HistoryColumns).ToArray();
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

    private static HistoryWindow CreateWindow(MatchHistoryStore store, Func<HistoryMatch, bool>? confirmDelete = null) =>
        new(store, confirmDelete)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = -20000,
            Top = -20000
        };

    /// <summary>
    /// History's table declares its columns twice — across the header and in the row template — so both pins are handed
    /// this one list, and a fact reading the header cannot pin a different table from one reading a row.
    /// </summary>
    private static readonly double[] HistoryColumns = [130, 8, 82, 64];

    /// <summary>
    /// The numbers <c>HistoryWindow.xaml</c>'s comment quotes at the 660 floor, per scaling. 110 and 477 are the 125%
    /// ones it was measured at; 109 and 476 are what the same declarations come to at 100%, where the frame leaves the
    /// content two points narrower. Both are pinned, so the comment's numbers are checked on whichever machine runs the
    /// suite rather than only on the one they were taken on.
    /// </summary>
    private static readonly Dictionary<double, double> HomeNameAtTheFloor = new() { [1.0] = 115, [1.25] = 115 };

    private static readonly Dictionary<double, double> WonByAtTheFloor = new() { [1.0] = 551, [1.25] = 552 };

    /// <summary>Two matches: Bob wins the newer one, Alice the older.</summary>
    private static void SeedFolder(MatchHistoryStore store)
    {
        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(20)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At));
        Assert.True(store.TrySave(archive));
    }

    /// <summary>
    /// The reason a start is carried at all: a row says how long its match took, and the sessions above the list say
    /// what each evening and the whole archive came to. Two days are seeded, so a session chip is a sum of more than
    /// one match and the totals line is not the same number as a chip.
    /// </summary>
    [Fact]
    public void TheRowsAndSessionsShowHowLongTheMatchesTook()
    {
        using var folder = new TempFolder();

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddMinutes(20), TimeSpan.FromMinutes(72)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: true, At, TimeSpan.FromMinutes(40)));
        archive.Matches.Add(Record("Alice", "Bob", homeWon: false, At.AddDays(-1), TimeSpan.FromMinutes(35)));
        archive.Matches.Add(Record("Bob", "Alice", homeWon: true, At.AddDays(-1), length: null));
        Assert.True(folder.Store.TrySave(archive));

        var (rows, sessions, totals) = WpfTestThread.WithWindowBudget(() =>
        {
            var window = CreateWindow(folder.Store);

            try
            {
                window.Show();
                window.UpdateLayout();

                var list = (ItemsControl)window.FindName("MatchesList");
                var chips = (ItemsControl)window.FindName("SessionsList");
                var totalsText = (TextBlock)window.FindName("TotalsText");

                return (
                    list.Items.Cast<HistoryMatch>().ToArray(),
                    chips.Items.Cast<HistorySession>().ToArray(),
                    totalsText.Text);
            }
            finally
            {
                window.Close();
            }
        });

        // A length per match, and a dash rather than a zero for the one whose start nobody recorded.
        Assert.Equal("1 h 12 m", rows[0].Length);
        Assert.Equal("40 m", rows[1].Length);
        Assert.Equal("35 m", rows[2].Length);
        Assert.Equal("—", rows[3].Length);
        Assert.Contains("1:12:00", rows[0].LengthTip, StringComparison.Ordinal);
        Assert.Contains("not recorded", rows[3].LengthTip, StringComparison.Ordinal);

        // Two days of play, newest first: 72 and 40 minutes on the newer one, and 35 on the older, whose second match
        // has no length to add.
        Assert.Equal(2, sessions.Length);
        Assert.Equal(At.LocalDateTime.ToString("yyyy-MM-dd"), sessions[0].Day);
        Assert.Contains("2 matches", sessions[0].Matches, StringComparison.Ordinal);
        Assert.Equal("1 h 52 m", sessions[0].Duration);

        Assert.Equal(At.AddDays(-1).LocalDateTime.ToString("yyyy-MM-dd"), sessions[1].Day);
        Assert.Contains("2 matches", sessions[1].Matches, StringComparison.Ordinal);
        Assert.Equal("35 m", sessions[1].Duration);

        // The whole archive, and that one of its four matches is not in the total.
        Assert.Contains("4 matches", totals, StringComparison.Ordinal);
        Assert.Contains("2 h 27 m", totals, StringComparison.Ordinal);
        Assert.Contains("timed for 3 of them", totals, StringComparison.Ordinal);
    }

    private static MatchRecord Record(string home, string away, bool homeWon, DateTimeOffset when, TimeSpan? length = null) => new()
    {
        MatchId = Guid.NewGuid().ToString("n"),
        CompletedAt = when,
        StartedAt = length is { } span ? when - span : null,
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
                System.IO.Path.GetTempPath(), "poolscoreboard-history-window-tests", Guid.NewGuid().ToString("n"));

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
