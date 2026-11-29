using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the Records window is looked at rather than measured: it builds the real window over a seeded archive
/// — the archive is a throwaway folder, so a run never reads the operator's own history — and draws it at the width it
/// opens at and at its own <c>MinWidth</c>, leaving two PNGs behind.
/// <para>
/// A picture proves nothing on its own, so each one is taken only after the window has been read back: the first row's
/// name cell holds the seeded name and is at least the 100 points the narrow fact holds it to, the five headers are the
/// table's own and the four count cells are 52 wide, and no word on the window is painted past its box. The two
/// pictures must also differ along the axis they were asked for — the floor narrower than the default, and a wider name
/// column at the default — because a render that ignored the requested width would describe one size twice, which no
/// picture can show by itself.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~RecordsWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\records-shots</c>, or to <c>RECORDS_SHOT_DIR</c> when that is set. What they are for is the
/// hand check a measurement cannot do: the four count columns at 52 beside a name column that actually reads, which is
/// the change UAT PR-4 asks an operator to look at.
/// </para>
/// </summary>
public sealed class RecordsWindowShots
{
    private static readonly DateTimeOffset At = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheWindowRendersItsTableAtTheWidthItOpensAndAtItsFloor()
    {
        var folder = Environment.GetEnvironmentVariable("RECORDS_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "records-shots");

        Directory.CreateDirectory(folder);

        using var archive = new SeededArchive();

        // The floor is the window's own MinWidth and the other is the width its markup opens at, both read from the
        // window rather than written here, so a floor or a default moved in the XAML moves the pictures with it.
        var shots = new[] { true, false }
            .Select(onFloor => WindowSurface.InWindow(
                () => new RecordsWindow(archive.Store),
                window => Render(window, onFloor ? window.MinWidth : window.Width, folder, onFloor)))
            .ToArray();

        // One width described twice is what a picture cannot show you about itself.
        Assert.True(
            shots[0].PixelWidth < shots[1].PixelWidth,
            $"the floor picture is {shots[0].PixelWidth} wide and the default one {shots[1].PixelWidth}, so only one width was drawn");

        // And the change the pictures exist to show: the same fixed count columns, a wider name column when the window
        // is wider, and a name that reads at the floor rather than one character of it.
        Assert.True(
            shots[1].NameWidth > shots[0].NameWidth,
            $"the name column is {Math.Round(shots[0].NameWidth)} at the floor and {Math.Round(shots[1].NameWidth)} at the default width, so the wider window gave it nothing");
        Assert.True(
            shots[0].NameWidth >= WindowSurface.ReadableNameWidth,
            $"the floor picture shows a {Math.Round(shots[0].NameWidth)}-point name column, which is a picture of the cramped table this was meant to fix");
    }

    /// <summary>
    /// Draws the shown window at <paramref name="width" />, reads back what it is showing, and saves the PNG.
    /// </summary>
    private static Shot Render(RecordsWindow window, double width, string folder, bool onFloor)
    {
        // Set after the window is shown, so each picture is that window resized rather than a differently made one.
        window.Width = width;
        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        var list = (ItemsControl)window.FindName("RecordsList");

        var row = list.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement
            ?? throw new InvalidOperationException("the table laid out no row, so a picture of it would show nothing");

        var name = ((PlayerRecordRow)list.Items[0]).Name;
        var cell = WindowSurface.TextBlocks(row).First(block => block.Text == name);

        var headers = WindowSurface.TextBlocks(content)
            .Where(block => block.Text is "NAME" or "PLAYED" or "WON" or "LOST" or "WIN %")
            .ToArray();

        Assert.True(
            headers.Length == 5,
            $"the picture would show {headers.Length} of the table's five headers, so it is not the table the operator reads");

        // The four count columns are what the re-lay changed from 70 to 52; read from the cells that hold them.
        var counts = headers.Where(header => header.Text != "NAME").Select(header => header.ActualWidth).ToArray();
        Assert.All(counts, count => Assert.Equal(52, count, 1));

        Assert.True(
            cell.ActualWidth >= WindowSurface.ReadableNameWidth,
            $"the name column in this picture is {Math.Round(cell.ActualWidth)} wide, under the {WindowSurface.ReadableNameWidth} the narrow fact asks for");

        // The one fault a picture is good at showing if it is there at all: a word painted past the box around it.
        var overlong = WindowSurface.OverlongWords(content);
        Assert.True(overlong.Length == 0, string.Join("; ", overlong));

        var dpi = VisualTreeHelper.GetDpi(content);

        // The margin the grid sits inside is drawn around it rather than kept as a visual offset: rendering the element
        // itself draws its content that far in and cuts the same amount off the far side. Read from the grid, so a
        // margin changed in the markup moves the frame with it.
        var margin = content.Margin;
        var page = new Rect(
            0,
            0,
            content.ActualWidth + margin.Left + margin.Right,
            content.ActualHeight + margin.Top + margin.Bottom);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(page.Width * dpi.DpiScaleX),
            (int)Math.Ceiling(page.Height * dpi.DpiScaleY),
            96 * dpi.DpiScaleX,
            96 * dpi.DpiScaleY,
            PixelFormats.Pbgra32);

        var drawing = new DrawingVisual();
        using (var open = drawing.RenderOpen())
        {
            open.DrawRectangle(window.Background, null, page);

            // A VisualBrush maps the grid's own content bounds, so the brush carries no offset of its own; the rect it
            // fills is exactly its size, so nothing is stretched either.
            open.DrawRectangle(
                new VisualBrush(content),
                null,
                new Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight));
        }

        bitmap.Render(drawing);

        var path = Path.Combine(
            folder,
            $"records-{(onFloor ? "floor" : "default")}-{Math.Round(width)}.png");

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path))
            encoder.Save(stream);

        return new Shot(path, bitmap.PixelWidth, bitmap.PixelHeight, name, cell.ActualWidth);
    }

    private sealed record Shot(string Path, int PixelWidth, int PixelHeight, string Name, double NameWidth);

    /// <summary>An archive in a throwaway folder: long names, so a picture of a starved name column would show it.</summary>
    private sealed class SeededArchive : IDisposable
    {
        public SeededArchive()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "poolscoreboard-records-shots", Guid.NewGuid().ToString("n"));

            var archive = new MatchArchive();
            archive.Matches.Add(Record("Alexandra Longname", "Bartholomew Longer", homeWon: true, At));
            archive.Matches.Add(Record("Crystal Middlesworth", "Alexandra Longname", homeWon: false, At.AddMinutes(20)));
            archive.Matches.Add(Record("Bartholomew Longer", "Crystal Middlesworth", homeWon: true, At.AddMinutes(40)));
            archive.Matches.Add(Record("Alexandra Longname", "Crystal Middlesworth", homeWon: true, At.AddMinutes(60)));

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
            AwayScore = homeWon ? 1 : 2,
            AwayRaceTo = 2,
            HomeWon = homeWon
        };
    }
}
