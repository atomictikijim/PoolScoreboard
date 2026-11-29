using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.Assets.Flags;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The flag picker dragged short, which nothing had checked: its flag grid is the star row, so a short window squeezes
/// it, and at the height Windows lets a window be dragged to the view is shorter than one 73-point tile — no flag can
/// be seen whole however far the list is scrolled, which is a dialog with nothing to pick in it.
///
/// The tiles load here because the catalogue's pack URIs name the assembly they live in; the short form resolved against
/// the entry assembly, which in a test process is the test host, and every tile failed to load.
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

                // Every tile is laid out — the wrap panel does not virtualise — so the rows come from their own boxes
                // rather than from a pitch written here, and a taller tile moves the floor with it.
                var rows = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .Where(button => button.DataContext is FlagIconEntry)
                    .Select(button => WindowSurface.Bounds(button, scroller))
                    .Select(box => (Top: Math.Round(box.Top), box.Bottom))
                    .Where(row => row.Top < scroller.ViewportHeight)
                    .GroupBy(row => row.Top)
                    .Select(group => (group.Key, Bottom: group.Max(row => row.Bottom)))
                    .OrderBy(row => row.Key)
                    .ToArray();

                // Whole rows from the top, so the heading and the first flags are what the window shows before anything
                // is scrolled.
                var whole = rows.TakeWhile(row => row.Bottom <= scroller.ViewportHeight + 0.5).Count();
                var tileHeight = rows.Length == 0 ? 0 : rows[0].Bottom - rows[0].Key;

                return whole < 2
                    ? new[] { $"the view is {Math.Round(scroller.ViewportHeight)} tall and holds {whole} whole flag rows of {Math.Round(tileHeight)}" }
                    : [];
            }, "Cancel"));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}
