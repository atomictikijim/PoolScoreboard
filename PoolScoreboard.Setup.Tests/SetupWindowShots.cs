using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoolScoreboard.Setup.Tests;

/// <summary>
/// The setup window as a person sees it, rendered offscreen on the test UI thread: the install form with both
/// shortcuts offered, and the uninstall form. The facts above say what the window offers; this is the only thing
/// here that can look at how it reads, so the pictures are the check and the assertions only keep them honest —
/// both forms rendered at the same width, and not the same picture twice.
/// </summary>
/// <remarks>
/// Files go to <c>%TEMP%\PoolScoreboard\setup-shots</c>, or <c>SETUP_SHOT_DIR</c> when set. Nothing is drawn on the
/// visible desktop: the window is placed off it before it is shown, as every window test in this solution does.
/// </remarks>
public sealed class SetupWindowShots
{
    [Fact]
    public void BothFormsAreRendered()
    {
        var folder = Environment.GetEnvironmentVariable("SETUP_SHOT_DIR") is { Length: > 0 } chosen
            ? chosen
            : Path.Combine(Path.GetTempPath(), "PoolScoreboard", "setup-shots");

        Directory.CreateDirectory(folder);

        var installPath = Path.Combine(folder, "setup-install.png");
        var uninstallPath = Path.Combine(folder, "setup-uninstall.png");

        var (installing, removing) = UiThread.Invoke(
            () => (
                Shot(new SetupWindow(new SetupOptions()), installPath),
                Shot(new SetupWindow(new SetupOptions { Uninstall = true }), uninstallPath)),
            TimeSpan.FromSeconds(20));

        Assert.True(File.Exists(installPath), $"the install form was not written to {installPath}");
        Assert.True(File.Exists(uninstallPath), $"the uninstall form was not written to {uninstallPath}");

        // The same window width both times, and two forms that are actually different: a render that ignored the
        // form it was given would describe one size twice.
        Assert.Equal(installing.Width, removing.Width);
        Assert.NotEqual(installing.Height, removing.Height);
    }

    /// <summary>
    /// Draws the window to a PNG the way the Controller's picture tests do, because rendering the content element
    /// alone draws it offset by its own margin and cuts the same amount off the far side — which is exactly how the
    /// first pictures here lost the Change button and the whole bottom row. The window's own background is painted
    /// first: the grid has none, so a picture without it is pale text on white.
    /// </summary>
    private static (int Width, int Height) Shot(Window window, string path)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;

        try
        {
            window.Show();
            window.UpdateLayout();

            var content = (FrameworkElement)window.Content;
            var dpi = VisualTreeHelper.GetDpi(content);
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
                open.DrawRectangle(
                    new VisualBrush(content),
                    null,
                    new Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight));
            }

            bitmap.Render(drawing);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using var file = File.Create(path);
            encoder.Save(file);

            return (bitmap.PixelWidth, bitmap.PixelHeight);
        }
        finally
        {
            window.Close();
        }
    }
}
