using System.Windows;
using System.Windows.Controls;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The main window dragged short, which nothing had checked: the top bar, the setup heading with its preset row, and
/// the bottom row that holds START MATCH are all fixed, and only the form between them scrolls — so a short window
/// pushes the one button that begins a match off the window instead of scrolling to it.
///
/// The live screen's bottom row sits lower than this one (the sweep that chose the floor put it about 54 down), and is
/// left to that sweep rather than measured here: showing a running match registers the machine's global chords, which
/// a test has no business taking.
/// </summary>
public sealed class MainWindowTests
{
    [Fact]
    public void TheSetupScreenKeepsItsStartButtonInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new MainWindow(ThrowawayLookViewModel.Create()),
            window =>
            {
                // Without a floor the window can be dragged until the screen's last content is gone.
                if (window.MinHeight <= 0)
                    return new[] { "the main window has no minimum height" };

                window.Height = window.MinHeight;
                window.UpdateLayout();

                var content = (FrameworkElement)window.Content;
                var start = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .First(button => button.Content as string == "START MATCH");
                var bottom = WindowSurface.Bounds(start, content).Bottom;

                return bottom > content.ActualHeight + 0.5
                    ? new[] { $"START MATCH ends {Math.Round(bottom)} down the window's {Math.Round(content.ActualHeight)} tall content, so it is off the window" }
                    : [];
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The same window narrowed: the setup table's columns are fixed, 1022 across, so below 1036 the AWAY column's box
    /// and its Delete are drawn past the content's edge. The live screen is not measured for either axis — showing a
    /// running match registers the machine's global chords.
    /// </summary>
    [Fact]
    public void TheSetupFormStaysInsideANarrowWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new MainWindow(ThrowawayLookViewModel.Create()),
            window => WindowSurface.AtItsNarrowest(window, "main", WindowSurface.ControlsPastTheEdge));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}
