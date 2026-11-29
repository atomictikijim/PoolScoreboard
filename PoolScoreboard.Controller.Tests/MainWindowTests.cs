using System.Windows;
using System.Windows.Automation;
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
            () => new MainWindow(ThrowawayLookViewModel.Create(), new FakeHotkeyRegistration()),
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
    /// and its Delete are drawn past the content's edge. The live screen has its own fact below, over a registration that
    /// takes no chords.
    /// </summary>
    [Fact]
    public void TheSetupFormStaysInsideANarrowWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new MainWindow(ThrowawayLookViewModel.Create(), new FakeHotkeyRegistration()),
            window => WindowSurface.AtItsNarrowest(window, "main", WindowSurface.Clipped));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The live screen at the narrowest the window allows, which nothing had measured: two player names at 18px in panels
    /// that are half the content, each score between its own − and +, and the shot-clock readout at the end of the
    /// header's left column. None of those blocks trims, so one too wide for its box is painted over what is beside it
    /// rather than ending in an ellipsis — the same loss History's and Records' name columns have a guard for, with no
    /// ellipsis to show for it. Each reading is measured against its box less what sits before it, which is why the
    /// readout is asked about the header rather than about itself: a block that sizes to its own text can never be too
    /// wide for it.
    /// </summary>
    [Fact]
    public void TheLiveScreenKeepsItsReadingsAtTheNarrowestWindow()
    {
        var problems = WindowSurface.InWindow(
            () => LiveScreenSurface.Window(LiveScreenSurface.StartedMatch()),
            window => WindowSurface.AtItsNarrowest(window, "main", atNarrowest =>
            {
                var readings = LiveScreenSurface.Readings(atNarrowest).Append(LiveScreenSurface.Readout(atNarrowest));

                var empty = readings
                    .Where(reading => !reading.IsVisible || string.IsNullOrWhiteSpace(reading.Text))
                    .Select(reading => $"{AutomationProperties.GetAutomationId(reading)} shows nothing, so the window is not showing a running match")
                    .ToArray();

                return [.. empty, .. LiveScreenSurface.Problems(atNarrowest)];
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}
