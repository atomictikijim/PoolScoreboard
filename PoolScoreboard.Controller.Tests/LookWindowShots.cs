using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PoolScoreboard.Controller.ViewModels;
using static PoolScoreboard.Controller.Tests.LookWindowSurface;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The one place the LOOK window is looked at rather than measured: it builds the real window bound to a real
/// <see cref="GameViewModel" /> — through the same <see cref="LookWindowSurface" /> the layout guards use — and draws it
/// at its default width, at the 560 minimum, at that minimum shortened to its own `MinHeight`, and at that minimum
/// with a lean and a larger scale, leaving four PNGs behind.
/// <para>
/// A picture of an unbound window is worse than none: every box, swatch and readout is empty, so it looks like a screen
/// with nothing on it rather than a screen nobody filled in. That is what the first renders here were, which is why the
/// pictures are taken only once the ten hex boxes have been read back as the view model's own ten colours in the
/// column's order, and the two widths have been checked to be two different pictures. Those two facts are the guard;
/// the PNGs are the tool.
/// </para>
/// <para>
/// Repeatable: <c>dotnet test --filter FullyQualifiedName~LookWindowShots</c>. The pictures go to
/// <c>%TEMP%\PoolScoreboard\look-shots</c>, or to <c>LOOK_SHOT_DIR</c> when that is set. The view model is rooted in a
/// throwaway folder, so a run never reads or writes the operator's own history, presets or roster.
/// </para>
/// </summary>
public sealed class LookWindowShots
{
    [Fact]
    public void TheWindowRendersItsBoundLookAtItsDefaultSizeAndAtItsLimits()
    {
        var folder = Environment.GetEnvironmentVariable("LOOK_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Path.GetTempPath(), "PoolScoreboard", "look-shots");

        Directory.CreateDirectory(folder);

        var viewModel = ThrowawayLookViewModel.Create();

        var colours = ColoursInRowOrder(viewModel);

        // The floor is the shortest the window can be dragged, where the panel shows six of its eleven rows at a time:
        // the one picture that can show the scroll the other three do without. Its height is the window's own
        // MinHeight rather than a number here, so moving the floor moves the picture with it instead of leaving a
        // picture of a size the window no longer allows.
        var shots = new[]
            {
                (Width: 1000, AtFloor: false, File: "look-1000.png"),
                (Width: 560, AtFloor: false, File: "look-560.png"),
                (Width: 560, AtFloor: true, File: "look-560-floor.png"),
            }
            .Select(shot => InWindow(
                window => Render(window, shot.Width, shot.AtFloor, Path.Combine(folder, shot.File)),
                window => window.DataContext = viewModel))
            .ToList();

        // A lean squares the bar's own ends and greys the Roundness slider out, and its negative end is what makes a
        // readout longer ("-12°" rather than "0°"); a scale past the default lengthens another. Neither is a fact a
        // picture of the default look can show, and both are easier to see than to read out of a measurement.
        viewModel.SkewAngleDegrees = -12;
        viewModel.OverallScale = 175;
        shots.Add(InWindow(
            window => Render(window, 560, atFloor: false, Path.Combine(folder, "look-560-lean.png")),
            window => window.DataContext = viewModel));

        foreach (var shot in shots)
        {
            // The window the picture was taken of was bound, so its boxes are the ones an operator sees: a window with
            // no view model draws the same layout in the same place with every one of them empty.
            Assert.True(
                shot.HexValues.Length == colours.Length,
                $"{Path.GetFileName(shot.Path)} shows {shot.HexValues.Length} hex boxes of {colours.Length}, so the window it drew was not bound to the view model");

            for (var index = 0; index < colours.Length; index++)
                Assert.Equal(colours[index], shot.HexValues[index]);
        }

        // Two widths, two pictures: a render that silently ignored the requested width would leave one size described
        // twice, which is the failure a picture can never show you itself.
        Assert.True(
            shots[0].PixelWidth > shots[1].PixelWidth,
            $"the default-width picture is {shots[0].PixelWidth} wide and the minimum-width one {shots[1].PixelWidth}, so only one width was drawn");

        // And the floor is a different height from the same width, or the height it was asked for was never applied and
        // the short picture is a lie about a screen nobody shortened.
        Assert.True(
            shots[2].PixelHeight < shots[1].PixelHeight,
            $"the floor picture is {shots[2].PixelHeight} tall and the minimum-width one {shots[1].PixelHeight}, so the height it was asked for was not applied");
    }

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
    /// Draws the shown window at <paramref name="width" /> — shortened to its own minimum when
    /// <paramref name="atFloor" />, so the floor is never a number restated here — and reads back the colours it shows.
    /// </summary>
    private static Shot Render(LookWindow window, int width, bool atFloor, string path)
    {
        // Set after the window is shown, so the 560 picture is that window resized rather than a different one.
        window.Width = width;
        if (atFloor)
            window.Height = window.MinHeight;

        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(content);

        // The margin the grid sits inside is drawn around it rather than kept as a visual offset: rendering the
        // element itself draws its content that far in and cuts the same amount off the far side. Read from the grid,
        // so a margin changed in the markup moves the frame with it.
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

            // A VisualBrush maps the grid's own content bounds, so the brush carries no offset of its own; the rect it
            // fills is exactly its size, so nothing is stretched either.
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

        // Only the colour boxes: a picker's template carries its own hidden text box, which holds nothing.
        var hexValues = Descendants(content)
            .OfType<TextBox>()
            .Select(box => box.Text)
            .Where(text => text.StartsWith('#'))
            .ToArray();

        return new Shot(path, bitmap.PixelWidth, bitmap.PixelHeight, hexValues);
    }

    private sealed record Shot(string Path, int PixelWidth, int PixelHeight, string[] HexValues);
}
