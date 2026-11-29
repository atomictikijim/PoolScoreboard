using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The main window on both axes. Dragged short, the top bar, the setup heading with its preset row and the bottom row
/// are all fixed, and only the form between them scrolls — so a short window pushes a screen's last row off instead of
/// scrolling to it. Narrowed, the setup table's fixed columns paint past the content's edge.
///
/// Both screens are measured. The live screen builds over `FakeHotkeyRegistration`, so showing a running match no longer
/// takes the machine's global chords — which is what used to leave its bottom row to the sweep that chose the floor.
/// </summary>
public sealed class MainWindowTests
{
    [Fact]
    public void TheSetupScreenKeepsItsStartButtonInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new MainWindow(ThrowawayLookViewModel.Create(), new FakeHotkeyRegistration()),
            window => BottomRowAtTheFloor(window, "START MATCH"));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The live screen's bottom row at the same floor, which the sweep that chose 360 had left unmeasured: it sits lower
    /// than the setup screen's, so the height at which NEW RACK and RESET MATCH go off the window is its own fact.
    /// </summary>
    [Fact]
    public void TheLiveScreenKeepsItsRackButtonsInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => LiveScreenSurface.Window(LiveScreenSurface.StartedMatch()),
            window => BottomRowAtTheFloor(window, "NEW RACK", "RESET MATCH"));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// Puts the window at its own floor through the one helper that does that, and asks that each named button is still
    /// on it. The rows above the form are fixed, so what a window dragged short takes is the row those buttons sit in;
    /// the first caption is also the row's own button for the floor's height check.
    /// </summary>
    private static string[] BottomRowAtTheFloor(Window window, params string[] captions) =>
        WindowSurface.AtItsFloor(
            window,
            "main",
            atFloor =>
            {
                var content = (FrameworkElement)atFloor.Content;
                return captions.SelectMany(caption => OnTheWindow(content, caption)).ToArray();
            },
            footer: captions[0]);

    /// <summary>What one named button loses when the window is that short: nothing, or the window it went past.</summary>
    private static string[] OnTheWindow(FrameworkElement content, string caption)
    {
        var button = WindowSurface.Descendants(content)
            .OfType<Button>()
            .FirstOrDefault(candidate => candidate.Content as string == caption);

        if (button is null)
            return [$"the window has no {caption} button"];

        var bottom = WindowSurface.Bounds(button, content).Bottom;

        return bottom > content.ActualHeight + 0.5
            ? [$"'{caption}' ends {Math.Round(bottom)} down the window's {Math.Round(content.ActualHeight)} tall content, so it is off the window"]
            : [];
    }

    /// <summary>
    /// The same window narrowed: the setup table's columns are fixed, so a narrow window paints the AWAY column's box
    /// and its Delete past the content's edge. The live screen has its own width fact below, over a registration that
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
