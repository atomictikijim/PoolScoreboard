using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Draws a shown window to a PNG: the one copy of the render the picture-taking tests share, so two screens' pictures
/// are made the same way and a fix to one is a fix to both.
/// </summary>
internal static class WindowImage
{
    /// <summary>What was written: where, and how many pixels the picture came out, which is how a test tells two sizes apart.</summary>
    internal readonly record struct Pixels(string Path, int Width, int Height);

    internal static Pixels Save(Window window, string path)
    {
        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(content);

        // The margin the grid sits inside is drawn around it rather than kept as a visual offset: rendering the element
        // itself draws its content that far in and cuts the same amount off the far side. Read from the grid, so a margin
        // changed in the markup moves the frame with it.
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

        return new Pixels(path, bitmap.PixelWidth, bitmap.PixelHeight);
    }
}
