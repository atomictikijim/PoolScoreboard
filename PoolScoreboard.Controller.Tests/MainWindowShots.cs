using System.IO;
using System.Windows;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the main window's live screen is looked at: a real window over a match that is already running, drawn at
/// its own <c>MinWidth</c> and at the width it opens, leaving two PNGs behind.
/// <para>
/// Both are taken only after the screen has been read back: each player's name, each score and the shot-clock readout
/// fits the box that holds it, and four of the five say what the match says — so the picture is of a bound, running
/// screen rather than of a layout with the same boxes empty. The floor picture must also be the narrower of the two,
/// since a render that ignored the requested width would describe one size twice.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~MainWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\main-shots</c>, or to <c>MAIN_SHOT_DIR</c> when that is set. The match's chords go to a
/// registration that takes nothing, and its stores to a throwaway folder, so a run touches neither the machine's keys
/// nor the operator's files.
/// </para>
/// </summary>
public sealed class MainWindowShots
{
    [Fact]
    public void TheLiveScreenShowsItsReadingsAtItsFloorAndAtTheWidthItOpens()
    {
        var folder = Environment.GetEnvironmentVariable("MAIN_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "main-shots");

        Directory.CreateDirectory(folder);

        var shots = new[] { true, false }
            .Select(onFloor => WindowSurface.InWindow(
                () => LiveScreenSurface.Window(LiveScreenSurface.StartedMatch()),
                window => Render(
                    window,
                    (GameViewModel)window.DataContext,
                    onFloor ? window.MinWidth : window.Width,
                    folder,
                    onFloor)))
            .ToArray();

        // Two widths, two pictures: the floor is the point of the exercise, so a render that ignored it would describe
        // the screen at the width it opens twice.

        // A desktop no wider than the floor clamps the wider request to itself, so both renders come out at one width:
        // the CI runner's screen is 1024, where the width this window opens at cannot be drawn at all. The pictures are
        // still taken; what cannot be shown there is the axis they were asked to differ on.
        if (shots[0].Image.Width == shots[1].Image.Width && SystemParameters.PrimaryScreenWidth <= shots[1].Image.Width)
            return;
        Assert.True(
            shots[0].Image.Width < shots[1].Image.Width,
            $"the floor picture is {shots[0].Image.Width} wide and the default one {shots[1].Image.Width}, so only one width was drawn");
    }

    /// <summary>
    /// Draws the shown window at <paramref name="width" />, reads back the readings it is showing, and saves the PNG.
    /// </summary>
    private static Shot Render(MainWindow window, GameViewModel viewModel, double width, string folder, bool onFloor)
    {
        // Set after the window is shown, so each picture is that window resized rather than a differently made one.
        window.Width = width;
        window.UpdateLayout();

        var problems = LiveScreenSurface.Problems(window);
        Assert.True(problems.Length == 0, string.Join("; ", problems));

        var misread = LiveScreenSurface.Misread(window, viewModel);
        Assert.True(misread.Length == 0, string.Join("; ", misread));

        var readout = LiveScreenSurface.Readout(window);
        Assert.True(
            readout.IsVisible && readout.Text.Contains('·', StringComparison.Ordinal),
            $"the header shows '{readout.Text}' for the clock, so the picture is not of a match with a shot to take");

        var path = Path.Combine(folder, $"main-{(onFloor ? "floor" : "default")}-{Math.Round(width)}.png");

        return new Shot(WindowImage.Save(window, path));
    }

    private sealed record Shot(WindowImage.Pixels Image);
}
