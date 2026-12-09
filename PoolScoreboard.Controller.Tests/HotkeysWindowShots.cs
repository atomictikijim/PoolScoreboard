using System.IO;
using System.Windows;
using System.Windows.Automation;
using PoolScoreboard.Controller.Hotkeys;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the CHORDS window is looked at rather than measured: it builds the real window bound to a real
/// <see cref="HotkeyChordsViewModel" /> — through the same <see cref="WindowSurface" /> the layout guards use — and draws
/// it at the size it opens at and at its narrowest, leaving two PNGs behind.
/// <para>
/// The pictures are for the wording and the rows, which no measurement reads: the paragraph that says why Ctrl on its
/// own is not offered, and eight rows of action, chord and key picker. A picture of an unbound window would show the
/// same layout with every chord empty, so each one is taken only after its chord lines have been read back as the view
/// model's own, and the two are checked to differ in width — a render that ignored the width asked for would describe
/// one size twice.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~HotkeysWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\chord-shots</c>, or to <c>CHORD_SHOT_DIR</c> when that is set.
/// </para>
/// </summary>
public sealed class HotkeysWindowShots
{
    [Fact]
    public void TheWindowRendersItsRuleAndItsRowsAtItsOpeningSizeAndAtItsNarrowest()
    {
        var folder = Environment.GetEnvironmentVariable("CHORD_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "chord-shots");

        Directory.CreateDirectory(folder);

        var viewModel = new HotkeyChordsViewModel(new HotkeyChordSettings());
        var expected = viewModel.Rows.Select(row => row.ChordText).ToArray();

        // The size it opens at, read from the window rather than restated, so a changed default moves the picture.
        var opening = WindowSurface.InWindow<HotkeysWindow, Shot>(
            () => new HotkeysWindow { DataContext = viewModel },
            window => Render(window, (int)window.Width, Path.Combine(folder, "chords-opening.png")));

        // And the narrowest it can be dragged, which is where the fixed columns and the wrapped paragraph are tightest.
        var narrowest = WindowSurface.InWindow<HotkeysWindow, Shot>(
            () => new HotkeysWindow { DataContext = viewModel },
            window => Render(window, (int)window.MinWidth, Path.Combine(folder, "chords-narrowest.png")));

        // And the floor: the narrowest width at the shortest height the window allows, which is the size the row that
        // used to be cut by the fold was cut at. Its height is the window's own MinHeight, so moving the floor moves the
        // picture with it.
        var floor = WindowSurface.InWindow<HotkeysWindow, Shot>(
            () => new HotkeysWindow { DataContext = viewModel },
            window =>
            {
                window.Height = window.MinHeight;
                return Render(window, (int)window.MinWidth, Path.Combine(folder, "chords-floor.png"));
            });

        foreach (var shot in new[] { opening, narrowest, floor })
        {
            Assert.True(
                shot.Chords.Length == expected.Length,
                $"{Path.GetFileName(shot.Image.Path)} shows {shot.Chords.Length} chords of {expected.Length}, so the window it drew was not bound to the view model");

            Assert.Equal(expected, shot.Chords);
        }

        Assert.True(
            opening.Image.Width > narrowest.Image.Width,
            $"the opening picture is {opening.Image.Width} wide and the narrowest one {narrowest.Image.Width}, so only one width was drawn");

        Assert.True(
            floor.Image.Height < opening.Image.Height,
            $"the floor picture is {floor.Image.Height} tall and the opening one {opening.Image.Height}, so the height it was asked for was not applied");
    }

    /// <summary>Draws the shown window at <paramref name="width" /> and reads back the chord lines it is showing.</summary>
    private static Shot Render(HotkeysWindow window, int width, string path)
    {
        // Set after the window is shown, so the narrow picture is that window resized rather than a different one.
        window.Width = width;
        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        var image = WindowImage.Save(window, path);

        var chords = WindowSurface.TextBlocks(content)
            .Where(block => AutomationProperties.GetAutomationId(block) == "ChordText")
            .Select(block => block.Text)
            .ToArray();

        return new Shot(image, chords);
    }

    private sealed record Shot(WindowImage.Pixels Image, string[] Chords);
}
