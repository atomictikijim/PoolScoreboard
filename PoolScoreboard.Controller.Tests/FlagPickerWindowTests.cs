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
                    .Where(button => button.DataContext is FlagTile)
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

            // This screen parses the flags near the view rather than all 305 (see OnlyTheFlagsNearTheViewAreLoaded),
            // which took it from twenty-odd seconds to about three; what is left is the real cost of drawing two rows
            // of it, so thirty seconds is five times the measured cost and still bounded, instead of the ninety this
            // needed before the tiles loaded lazily.
            budget: TimeSpan.FromSeconds(30));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The reason this screen can be looked at in a test at all: each flag is an SVG parsed when its source is set, so
    /// the tiles near the view carry theirs and the other three hundred wait. Loading all of them made the window take
    /// twenty-odd seconds to open, for the two rows an operator can see.
    /// </summary>
    [Fact]
    public void OnlyTheFlagsNearTheViewAreLoaded()
    {
        var (loaded, total, missing) = WindowSurface.InWindow(
            () => new FlagPickerWindow(),
            window =>
            {
                var content = (FrameworkElement)window.Content;
                var scroller = WindowSurface.Descendants(content).OfType<ScrollViewer>().First();
                var viewport = new Rect(0, 0, scroller.ViewportWidth, scroller.ViewportHeight);

                var tiles = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .Where(button => button.DataContext is FlagTile)
                    .ToArray();

                // Nothing on screen may be left blank: loading lazily is only right if what the operator is looking at
                // is drawn.
                var unloaded = tiles.Count(button =>
                {
                    if (((FlagTile)button.DataContext).Icon is not null)
                        return false;

                    var box = WindowSurface.Bounds(button, scroller);
                    return box.Top < viewport.Bottom && box.Bottom > viewport.Top;
                });

                return (
                    Loaded: tiles.Count(button => ((FlagTile)button.DataContext).Icon is not null),
                    Total: tiles.Length,
                    Missing: unloaded);
            });

        Assert.True(total > 300, $"the picker built {total} tiles rather than the whole set");
        Assert.True(loaded > 0, "no flag was loaded at all, so every tile in view is an empty box");
        Assert.Equal(0, missing);
        Assert.True(
            loaded < total,
            $"all {loaded} of {total} flags were parsed to open the window, so the lazy load is not doing anything");
    }
}
