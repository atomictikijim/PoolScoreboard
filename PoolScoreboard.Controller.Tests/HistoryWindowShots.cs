using System.IO;
using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the History window is looked at rather than measured: the real window over a seeded archive — a
/// throwaway folder, so a run never reads the operator's own history — drawn at the width it opens at and at its own
/// <c>MinWidth</c>, leaving two PNGs behind.
/// <para>
/// Each is taken only after the window has been read back: the first row's home cell holds the seeded name at least
/// <see cref="WindowSurface.ReadableNameWidth" /> wide, the row's five headers are the table's own, and the two pictures
/// differ along the axis they were asked for — the floor narrower, the name column wider at the default. What the record
/// also carries, and asserts nothing about, is the distance from the home cell to the SCORE cell: the Records pictures
/// found a name running into its count, and this is the same question asked of this window rather than assumed.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~HistoryWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\history-shots</c>, or to <c>HISTORY_SHOT_DIR</c> when that is set.
/// </para>
/// </summary>
public sealed class HistoryWindowShots
{
    private static readonly DateTimeOffset At = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheWindowRendersItsRowsAtTheWidthItOpensAndAtItsFloor()
    {
        var folder = Environment.GetEnvironmentVariable("HISTORY_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "history-shots");

        Directory.CreateDirectory(folder);

        using var archive = new SeededArchive();

        var shots = new[] { true, false }
            .Select(onFloor => WindowSurface.InWindow(
                () => new HistoryWindow(archive.Store),
                window => Render(window, onFloor ? window.MinWidth : window.Width, folder, onFloor)))
            .ToArray();

        Assert.True(
            shots[0].Image.Width < shots[1].Image.Width,
            $"the floor picture is {shots[0].Image.Width} wide and the default one {shots[1].Image.Width}, so only one width was drawn");

        Assert.True(
            shots[1].NameWidth > shots[0].NameWidth,
            $"the name column is {Math.Round(shots[0].NameWidth)} at the floor and {Math.Round(shots[1].NameWidth)} at the default width, so the wider window gave it nothing");
    }

    /// <summary>
    /// Draws the shown window at <paramref name="width" />, reads back the row it is showing, and saves the PNG.
    /// </summary>
    private static Shot Render(HistoryWindow window, double width, string folder, bool onFloor)
    {
        window.Width = width;
        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        var list = (ItemsControl)window.FindName("MatchesList");

        var row = list.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement
            ?? throw new InvalidOperationException("the list laid out no row, so a picture of it would show nothing");

        var home = ((HistoryMatch)list.Items[0]).Home;
        var homeCell = WindowSurface.TextBlocks(row).First(block => block.Text == home);

        var headers = WindowSurface.TextBlocks(content)
            .Where(block => block.Text is "WHEN" or "HOME" or "SCORE" or "AWAY" or "WON BY")
            .ToArray();

        Assert.True(
            headers.Length == 5,
            $"the picture would show {headers.Length} of the table's five headers, so it is not the table the operator reads");

        Assert.True(
            homeCell.ActualWidth >= WindowSurface.ReadableNameWidth,
            $"the home name column in this picture is {Math.Round(homeCell.ActualWidth)} wide, under the {WindowSurface.ReadableNameWidth} the narrow fact asks for");

        var overlong = WindowSurface.OverlongWords(content);
        Assert.True(overlong.Length == 0, string.Join("; ", overlong));

        // Column 2 of the row is the score, and the two boxes meeting is what the Records pictures found worst about PLAYED.
        var score = WindowSurface.TextBlocks(row).First(block => Grid.GetColumn(block) == 3);
        var gap = WindowSurface.Bounds(score, content).Left - WindowSurface.Bounds(homeCell, content).Right;

        var path = Path.Combine(folder, $"history-{(onFloor ? "floor" : "default")}-{Math.Round(width)}.png");
        var image = WindowImage.Save(window, path);

        return new Shot(image, homeCell.ActualWidth, gap);
    }

    private sealed record Shot(WindowImage.Pixels Image, double NameWidth, double NameToScoreGap);

    /// <summary>An archive in a throwaway folder: long names, so a picture of a starved name column would show it.</summary>
    private sealed class SeededArchive : IDisposable
    {
        public SeededArchive()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "poolscoreboard-history-shots", Guid.NewGuid().ToString("n"));

            var archive = new MatchArchive();
            // With lengths and without: the LENGTH column and the session chips are in the picture, and one row shows
            // the dash a match with no recorded start gets.
            archive.Matches.Add(Record("Alexandra Longname", "Bartholomew Longer", homeWon: true, At.AddMinutes(60), TimeSpan.FromMinutes(78)));
            archive.Matches.Add(Record("Crystal Middlesworth", "Alexandra Longname", homeWon: false, At.AddMinutes(40), TimeSpan.FromMinutes(46)));
            archive.Matches.Add(Record("Bartholomew Longer", "Crystal Middlesworth", homeWon: true, At.AddMinutes(20)));

            Assert.True(Store.TrySave(archive));
        }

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
                // A leftover temp folder is not worth failing a passing render over.
            }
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
            AwayScore = homeWon ? 1 : 2,
            AwayRaceTo = 2,
            HomeWon = homeWon
        };
    }
}
