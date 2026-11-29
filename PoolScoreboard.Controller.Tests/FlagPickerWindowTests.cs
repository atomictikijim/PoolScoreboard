using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Assets.Flags;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The flag picker dragged short, which nothing had checked: its flag grid is the star row, and the content stops at
/// the 46 points the spacer and Cancel need, so the view goes to nothing at all — a dialog with no flag in it at any
/// scroll position.
///
/// The tiles load here only because the catalogue's pack URIs name the assembly they live in; the short form resolved
/// against the entry assembly, which in a test process is the test host.
/// </summary>
public sealed class FlagPickerWindowTests
{
    [Fact]
    public void TwoWholeFlagRowsStayInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new FlagPickerWindow(),
            window => WindowSurface.AtItsFloor(window, "flag picker", atFloor =>
            {
                var content = (FrameworkElement)atFloor.Content;
                var scroller = WindowSurface.Descendants(content).OfType<ScrollViewer>().First();

                // Every tile is laid out — the wrap panel does not virtualise — so the rows come from the tiles' own
                // boxes rather than from a pitch written here, and a taller tile moves the floor with it.
                var tiles = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .Where(button => button.DataContext is FlagIconEntry)
                    .ToArray();

                var rows = tiles
                    .Select(tile => WindowSurface.Bounds(tile, scroller))
                    .Select(box => (Top: Math.Round(box.Top), box.Bottom))
                    .GroupBy(row => row.Top)
                    .Select(group => (group.Key, Bottom: group.Max(row => row.Bottom)))
                    .OrderBy(row => row.Key)
                    .ToArray();

                // Whole rows from the top, so the heading and the first flags are what the window shows before anything
                // is scrolled.
                var whole = rows.TakeWhile(row => row.Bottom <= scroller.ViewportHeight + 0.5).Count();
                var tileHeight = Math.Round(tiles.FirstOrDefault()?.ActualHeight ?? 0);

                return whole < 2
                    ? new[] { $"the view is {Math.Round(scroller.ViewportHeight)} tall and holds {whole} of two whole flag rows, each {tileHeight} high" }
                    : [];
            }, "Cancel"),

            // This one screen loads all 305 flag tiles inside its own work: nine seconds alone on a developer machine,
            // thirteen to fourteen with four test processes on the same CPU. The shared twenty-second deadline was
            // sized for a window that lays out in a fraction of a second, and it failed this fact twice in full-suite
            // runs. Ninety seconds is six times the loaded cost and still bounded, so a call wedged in Show() fails the
            // fact rather than holding the run open.
            budget: TimeSpan.FromSeconds(90));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}
