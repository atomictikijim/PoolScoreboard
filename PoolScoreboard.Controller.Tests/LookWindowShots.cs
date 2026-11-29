using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the LOOK window is looked at rather than measured: it builds the real window bound to a real
/// <see cref="GameViewModel" />, draws it at its default width and at the 560 minimum, and leaves two PNGs behind.
/// <para>
/// A picture of an unbound window is worse than none — every hex box, swatch and readout is empty, so it looks like a
/// screen with nothing on it rather than a screen nobody filled in. That is exactly what the first renders here were,
/// which is why the pictures are taken only after the bound values have been read back off the window, and the two
/// widths are checked to be two different pictures. Those three facts are the guard; the PNGs are the tool.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~LookWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\look-shots</c>, or to <c>LOOK_SHOT_DIR</c> when that is set. The view model is rooted in a
/// throwaway folder, so a run never reads or writes the operator's own history, presets or roster.
/// </para>
/// </summary>
public sealed class LookWindowShots
{
    /// <summary>
    /// The colours the picture must show, in the order the colour column lists its boxes: read from the view model
    /// rather than restated, so a theme changed on purpose is drawn and expected together instead of failing the
    /// render for the wrong reason.
    /// </summary>
    private static string[] ColoursInRowOrder(GameViewModel viewModel) =>
    [
        viewModel.HomeBackgroundColor, viewModel.HomeAccentColor, viewModel.HomeTextColor, viewModel.HomeLightColor,
        viewModel.AwayBackgroundColor, viewModel.AwayAccentColor, viewModel.AwayTextColor, viewModel.AwayLightColor,
        viewModel.CenterBackgroundColor, viewModel.CenterTextColor,
    ];

    /// <summary>
    /// What the five style readouts must say: the numbers are the properties the sliders are bound to, the suffixes
    /// the formats the markup gives them, so a new default is expected as it is drawn.
    /// </summary>
    private static string[] ReadoutsOf(GameViewModel viewModel) =>
    [
        $"{viewModel.CornerRoundness}",
        $"{viewModel.SkewAngleDegrees}°",
        $"{viewModel.OverallScale}%",
        $"{viewModel.GradientAngleDegrees}°",
        $"{viewModel.GradientDepthPercent}%",
    ];

    [Fact]
    public void TheWindowRendersItsBoundLookAtItsDefaultWidthAndAtTheMinimum()
    {
        var folder = Environment.GetEnvironmentVariable("LOOK_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "look-shots");

        Directory.CreateDirectory(folder);

        // Every store roots in a throwaway folder: the real ones read the operator's %AppData%, and a picture is not
        // a reason to touch it.
        var root = Path.Combine(Path.GetTempPath(), "poolscoreboard-look-shots", Guid.NewGuid().ToString("n"));
        var viewModel = new GameViewModel(
            new GameManager(),
            persist: null,
            overlaySession: null,
            new PlayerRosterStore(root),
            dispatcher: null,
            owner: null,
            new MatchHistoryStore(root),
            clock: null,
            new SetupPresetStore(root));

        var expectedColours = ColoursInRowOrder(viewModel);
        var expectedReadouts = ReadoutsOf(viewModel);

        var shots = new[] { (Width: 1000, File: "look-1000.png"), (Width: 560, File: "look-560.png") }
            .Select(shot => WpfTestThread.InvokeWithin(
                () => Render(viewModel, shot.Width, Path.Combine(folder, shot.File)),
                TimeSpan.FromSeconds(20)))
            .ToArray();

        foreach (var shot in shots)
        {
            Assert.True(new FileInfo(shot.Path) is { Exists: true, Length: > 0 }, $"{shot.Path} was not written");

            // The window the picture was taken of was bound, so the boxes and readouts are the ones an operator sees:
            // a window with no view model draws the same layout in the same place and shows nothing in either.
            Assert.True(
                shot.HexValues.Length == expectedColours.Length,
                $"{Path.GetFileName(shot.Path)} shows {shot.HexValues.Length} hex boxes of {expectedColours.Length}, so the window it drew was not bound to the view model");

            for (var index = 0; index < expectedColours.Length; index++)
                Assert.Equal(expectedColours[index], shot.HexValues[index]);

            foreach (var readout in expectedReadouts)
                Assert.Contains(readout, shot.Texts);
        }

        // Two widths, two pictures: a render that silently ignored the requested width would leave one size described
        // twice, which is the failure a picture can never show you itself.
        Assert.True(
            shots[0].PixelWidth > shots[1].PixelWidth,
            $"the default-width picture is {shots[0].PixelWidth} wide and the minimum-width one {shots[1].PixelWidth}, so only one width was drawn");
    }

    /// <summary>Draws the bound window at <paramref name="width" /> and reads back what it shows.</summary>
    private static Shot Render(GameViewModel viewModel, int width, string path)
    {
        var window = new LookWindow
        {
            DataContext = viewModel,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = -20000,
            Top = -20000,
        };

        try
        {
            // Showing it is what binds and lays the tree out; the width is set afterwards so the minimum is a resize
            // rather than a different window.
            window.Show();
            window.Width = width;
            window.UpdateLayout();

            var content = (FrameworkElement)window.Content;
            var dpi = VisualTreeHelper.GetDpi(content);

            // The margin the grid sits inside is drawn around it rather than kept as a visual offset: rendering the
            // element itself draws its content that far in and cuts the same amount off the far side. Read from the
            // grid, so a margin changed in the markup moves the frame with it.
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

                // A VisualBrush maps the grid's own content bounds, so the brush carries no offset of its own; the
                // rect it fills is exactly its size, so nothing is stretched either.
                open.DrawRectangle(
                    new VisualBrush(content),
                    null,
                    new Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight));
            }

            bitmap.Render(drawing);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(path))
                encoder.Save(stream);

            var elements = Descendants(content).OfType<FrameworkElement>().ToArray();

            // Only the colour boxes: a picker's template carries its own hidden text box, which holds nothing.
            var hexValues = elements
                .OfType<TextBox>()
                .Select(box => box.Text)
                .Where(text => text.StartsWith('#'))
                .ToArray();

            var texts = elements.OfType<TextBlock>().Select(block => block.Text).ToArray();

            return new Shot(path, bitmap.PixelWidth, hexValues, texts);
        }
        finally
        {
            window.Close();
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private sealed record Shot(string Path, int PixelWidth, string[] HexValues, string[] Texts);
}
