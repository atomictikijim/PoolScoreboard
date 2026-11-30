using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoolScoreboard.Setup.Tests;

/// <summary>
/// The setup window as a person sees it, rendered offscreen on the test UI thread: the install form with both
/// shortcuts offered, the uninstall form, a finished install, a failed uninstall, and the box the keyboard is on when
/// a window placed off the desktop can take keyboard focus at all. The facts above say what the window offers; this is
/// the only thing here that can look at how it reads, so the pictures are the check and the assertions only keep them
/// honest — both forms at the same width and not the same picture twice, a failure that adds its line, a finished
/// install that drops the form.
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
        var folder = Folder();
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

    [Fact]
    public void TheBusyDoneAndFailedStatesAreRendered()
    {
        var folder = Folder();
        var busyPath = Path.Combine(folder, "setup-busy.png");
        var donePath = Path.Combine(folder, "setup-done.png");
        var failedPath = Path.Combine(folder, "setup-failed.png");
        var removingPath = Path.Combine(folder, "setup-removing.png");
        var uninstalledPath = Path.Combine(folder, "setup-uninstalled.png");
        var purgedPath = Path.Combine(folder, "setup-uninstalled-purged.png");

        // The message an operator really gets from an uninstall with the app open, so the picture is of the sentence
        // they would read rather than of a stand-in.
        var options = new SetupOptions { Uninstall = true };
        var refusal = $"PoolScoreboard is running from {options.Directory}. Close it, then try again — it will not "
                      + "remove a copy that is in use.";

        var (started, failed, done, installForm, busy, removing, uninstalled, purged) = UiThread.Invoke(
            () => (
                Shot(new SetupWindow(options), null),
                Shot(new SetupWindow(options), failedPath, window => window.ShowFailure(refusal)),
                Shot(new SetupWindow(new SetupOptions()), donePath, window => window.ShowDone()),
                Shot(new SetupWindow(new SetupOptions()), null),
                Shot(new SetupWindow(new SetupOptions()), busyPath, window => window.ShowBusy("Installing PoolScoreboard…")),
                // The same window serves both jobs, so the removal has states of its own: the line it shows while the
                // folder is being deleted, and the two ways it ends — with the saved data left in place, and purged.
                Shot(new SetupWindow(options), removingPath, window => window.ShowBusy("Removing PoolScoreboard…")),
                Shot(new SetupWindow(options), uninstalledPath, window => window.ShowDone()),
                Shot(
                    new SetupWindow(options),
                    purgedPath,
                    window =>
                    {
                        window.PurgeCheck.IsChecked = true;
                        window.ShowDone();
                    })),
            TimeSpan.FromSeconds(30));

        Assert.True(File.Exists(busyPath), $"the running install was not written to {busyPath}");
        Assert.True(File.Exists(donePath), $"the finished install was not written to {donePath}");
        Assert.True(File.Exists(failedPath), $"the failed uninstall was not written to {failedPath}");
        Assert.True(File.Exists(removingPath), $"the running uninstall was not written to {removingPath}");
        Assert.True(File.Exists(uninstalledPath), $"the finished uninstall was not written to {uninstalledPath}");
        Assert.True(File.Exists(purgedPath), $"the purged uninstall was not written to {purgedPath}");

        // Both removal states leave the form behind, as the finish of an install does — a render that never left the
        // uninstall form would come out exactly as tall as it.
        Assert.NotEqual(uninstalled.Height, started.Height);
        Assert.True(
            removing.Height > started.Height,
            $"the running uninstall is {removing.Height} tall against the {started.Height} of the idle form, so nothing says what it is doing");

        // And the two endings say different things — the app gone with the saved data left, and the app gone with it —
        // so they cannot be one picture saved twice.
        Assert.NotEqual(
            new FileInfo(uninstalledPath).Length,
            new FileInfo(purgedPath).Length);

        // The busy state is the form with its line under it, so it is the taller of the two: that line is the only
        // thing an operator has to go on while the copy runs.
        Assert.True(
            busy.Height > installForm.Height,
            $"the running install is {busy.Height} tall against the {installForm.Height} of the idle form, so nothing says what it is doing");

        // The failure has to add its line under the form. A window that swallowed the message would come out exactly
        // as tall as the form it started as, and would still look like a working uninstall.
        Assert.True(
            failed.Height > started.Height,
            $"the failed form is {failed.Height} tall against the {started.Height} it started at, so the reason is not on the window");

        // And the finished install is its own screen: not the install form it started as, and not the uninstall form
        // either. A render that never left the form it opened on would measure the same as one of them.
        Assert.NotEqual(done.Height, installForm.Height);
        Assert.NotEqual(done.Height, started.Height);
    }

    /// <summary>
    /// The focus ring, drawn. Keyboard focus is one thing a window placed off the desktop cannot always take, so the
    /// picture is written when it can be and nothing depends on it either way — the rule that every template has a ring
    /// to draw is pinned from the markup by <see cref="SetupWindowTests.TheTemplatesShowWhereTheKeyboardIs" />.
    /// </summary>
    [Fact]
    public void TheFocusedBoxIsRenderedWhenFocusCanBeTaken()
    {
        var path = Path.Combine(Folder(), "setup-focus.png");

        var taken = UiThread.Invoke(() => FocusedShot(path), TimeSpan.FromSeconds(20));

        if (taken)
            Assert.True(File.Exists(path), "keyboard focus was taken but no picture was written");
    }

    private static string Folder()
    {
        var folder = Environment.GetEnvironmentVariable("SETUP_SHOT_DIR") is { Length: > 0 } chosen
            ? chosen
            : Path.Combine(Path.GetTempPath(), "PoolScoreboard", "setup-shots");

        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// Shows the window, lets <paramref name="state" /> put it in the state being pictured, and draws it — or draws
    /// nothing when <paramref name="path" /> is null, which is how a picture gets a baseline to be compared against.
    /// </summary>
    private static (int Width, int Height) Shot(SetupWindow window, string? path, Action<SetupWindow>? state = null)
    {
        Place(window);

        try
        {
            window.Show();
            state?.Invoke(window);
            window.UpdateLayout();

            return path is null ? Measure(window) : Draw(window, path);
        }
        finally
        {
            window.Close();
        }
    }

    private static bool FocusedShot(string path)
    {
        var window = new SetupWindow(new SetupOptions());
        Place(window);

        try
        {
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("DesktopShortcutCheck");
            window.Activate();
            Keyboard.Focus(box);
            window.UpdateLayout();

            if (!box.IsKeyboardFocused)
                return false;

            Draw(window, path);
            return true;
        }
        finally
        {
            window.Close();
        }
    }

    private static void Place(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;
    }

    private static (int Width, int Height) Measure(SetupWindow window)
    {
        var content = (FrameworkElement)window.Content;
        var margin = content.Margin;

        return (
            (int)Math.Ceiling(content.ActualWidth + margin.Left + margin.Right),
            (int)Math.Ceiling(content.ActualHeight + margin.Top + margin.Bottom));
    }

    /// <summary>
    /// Draws the window to a PNG the way the Controller's picture tests do, because rendering the content element
    /// alone draws it offset by its own margin and cuts the same amount off the far side — which is exactly how the
    /// first pictures here lost the Change button and the whole bottom row. The window's own background is painted
    /// first: the grid has none, so a picture without it is pale text on white.
    /// </summary>
    private static (int Width, int Height) Draw(SetupWindow window, string path)
    {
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
}
