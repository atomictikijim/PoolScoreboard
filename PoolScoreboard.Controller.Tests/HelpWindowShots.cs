using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the Help window is looked at rather than measured: the real window at the size it opens and at its
/// floor, leaving two PNGs behind.
/// <para>
/// The footer's version line is the reason for the pictures. Its fact reads the text back and compares it to the number
/// the build stamps, which says what it says but not where it sits — whether it is on screen, beside Close, or cut off
/// below the page. Each shot is taken only after the footer line has been read back as the build's own, and the two are
/// checked to differ in both directions: a render that ignored the size asked for would describe one size twice.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~HelpWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\help-shots</c>, or to <c>HELP_SHOT_DIR</c> when that is set.
/// </para>
/// </summary>
public sealed class HelpWindowShots
{
    [Fact]
    public void TheFooterSaysTheBuildAtTheSizeItOpensAndAtItsFloor()
    {
        var folder = Environment.GetEnvironmentVariable("HELP_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "help-shots");

        Directory.CreateDirectory(folder);

        // The sizes read from the window rather than restated, so changed defaults and a moved floor move the pictures.
        var opening = WindowSurface.InWindow(
            () => new HelpWindow(BaseUrl),
            window => Render(window, window.Width, window.Height, Path.Combine(folder, "help-opening.png")));

        var floor = WindowSurface.InWindow(
            () => new HelpWindow(BaseUrl),
            window => Render(window, window.MinWidth, window.MinHeight, Path.Combine(folder, "help-floor.png")));

        foreach (var shot in new[] { opening, floor })
        {
            var name = Path.GetFileName(shot.Image.Path);

            Assert.True(
                shot.FooterText is not null,
                $"{name} shows no build line in the footer, so the picture does not answer where it sits");
            Assert.StartsWith("Version ", shot.FooterText, StringComparison.Ordinal);

            // Its box, not its IsVisible: an element of a window shown off the desktop can report itself hidden on one run
            // and not the next, while a line with no height or one ending past the window is lost in the picture drawn.
            Assert.True(
                shot.FooterBox.Height > 0,
                $"{name} gives the footer line no height, so it is not on the page");
            Assert.True(
                shot.FooterBox.Bottom <= shot.ContentHeight + 0.5,
                $"{name} ends the footer line {Math.Round(shot.FooterBox.Bottom)} down a {Math.Round(shot.ContentHeight)} tall content, so it is off the window");
            Assert.True(
                shot.FooterBox.Right <= shot.ContentWidth + 0.5,
                $"{name} ends the footer line {Math.Round(shot.FooterBox.Right)} across a {Math.Round(shot.ContentWidth)} wide content");
        }

        Assert.True(
            floor.Image.Width < opening.Image.Width,
            $"the floor picture is {floor.Image.Width} wide and the opening one {opening.Image.Width}, so only one width was drawn");

        Assert.True(
            floor.Image.Height < opening.Image.Height,
            $"the floor picture is {floor.Image.Height} tall and the opening one {opening.Image.Height}, so the height it was asked for was not applied");
    }

    private const string BaseUrl = "http://127.0.0.1:51241";

    /// <summary>Draws the shown window at the size asked for, and reads the footer line back off it.</summary>
    private static Shot Render(HelpWindow window, double width, double height, string path)
    {
        // Set after the window is shown, so the floor picture is that window resized rather than a differently made one.
        window.Width = width;
        window.Height = height;
        window.UpdateLayout();

        var footer = WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .FirstOrDefault(block => AutomationProperties.GetAutomationId(block) == "BuildVersionText");

        // Read here rather than handed out: the block belongs to the WPF thread this render runs on, and touching it
        // from the test's own thread throws.
        var content = (FrameworkElement)window.Content;
        var image = WindowImage.Save(window, path);

        return new Shot(
            image,
            footer?.Text,
            footer is null ? Rect.Empty : WindowSurface.Bounds(footer, content),
            content.ActualHeight,
            content.ActualWidth);
    }

    private sealed record Shot(
        WindowImage.Pixels Image,
        string? FooterText,
        Rect FooterBox,
        double ContentHeight,
        double ContentWidth);
}
