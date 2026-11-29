using System.Windows;
using System.Windows.Controls;

namespace PoolScoreboard.Setup.Tests;

/// <summary>
/// The setup's one window, built off the visible desktop. The install rules belong to <see cref="Installer" /> and are
/// asked there; what a window test can see is the part no engine test can — that the window loads at all, which form
/// it shows, and that the defaults its subtitle promises are the ones the operator is handed.
/// </summary>
public sealed class SetupWindowTests
{
    [Fact]
    public void TheWindowOffersBothShortcutsAndAFormForRemovingWhatItInstalled()
    {
        var (installing, removing) = UiThread.Invoke(
            () => (Read(new SetupWindow(new SetupOptions())), Read(new SetupWindow(new SetupOptions { Uninstall = true }))),
            TimeSpan.FromSeconds(20));

        Assert.Equal("PoolScoreboard Setup", installing.Title);
        Assert.Equal("Install", installing.Primary);
        Assert.Equal("Cancel", installing.Secondary);
        Assert.True(installing.InstallFormShown, "the install form is not the one that opens");
        Assert.False(installing.UninstallFormShown, "the uninstall form opened for an install");
        Assert.True(installing.DesktopShortcut, "the desktop shortcut is not offered ticked");
        Assert.True(installing.StartMenuShortcut, "the Start menu entry is not offered ticked");
        Assert.Equal(InstallLocations.DefaultDirectory, installing.Location);

        // Settings -> Apps runs the installed copy with --uninstall: the same window, the other form, and the option
        // to take the saved data too.
        Assert.Equal("PoolScoreboard Uninstall", removing.Title);
        Assert.Equal("Uninstall", removing.Primary);
        Assert.False(removing.InstallFormShown, "the install form opened for an uninstall");
        Assert.True(removing.UninstallFormShown, "the uninstall form did not open");
        Assert.False(removing.DeleteSavedData, "an uninstall offers to delete the operator's saved data by default");
    }

    /// <summary>
    /// A window that has not started yet says nothing and takes no room to say it. The line above the buttons used to
    /// be an empty reserved one, which the first picture of this window showed as a band that read like something had
    /// failed to load.
    /// </summary>
    [Fact]
    public void TheStatusLineReservesNoRoomUntilItHasSomethingToSay()
    {
        var (text, visibility) = UiThread.Invoke(
            () =>
            {
                var window = new SetupWindow(new SetupOptions());

                return ReadWindow(window, w => (
                    ((TextBlock)w.FindName("StatusText")).Text,
                    ((TextBlock)w.FindName("StatusText")).Visibility));
            },
            TimeSpan.FromSeconds(20));

        Assert.Equal(string.Empty, text);
        Assert.Equal(Visibility.Collapsed, visibility);
    }

    private static Form Read(SetupWindow window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;

        try
        {
            window.Show();
            window.UpdateLayout();

            return new Form(
                window.Title,
                ((Button)window.FindName("PrimaryButton")).Content as string ?? string.Empty,
                ((Button)window.FindName("SecondaryButton")).Content as string ?? string.Empty,
                Shown(window, "InstallPanel"),
                Shown(window, "UninstallPanel"),
                ((CheckBox)window.FindName("DesktopShortcutCheck")).IsChecked == true,
                ((CheckBox)window.FindName("StartMenuCheck")).IsChecked == true,
                ((CheckBox)window.FindName("PurgeCheck")).IsChecked == true,
                ((TextBlock)window.FindName("LocationText")).Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Shows the window off the visible desktop, reads it, and closes it — the frame every fact here shares.</summary>
    private static T ReadWindow<T>(Window window, Func<Window, T> read)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;

        try
        {
            window.Show();
            window.UpdateLayout();

            return read(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static bool Shown(FrameworkElement window, string name) =>
        ((FrameworkElement)window.FindName(name)).Visibility == Visibility.Visible;

    private sealed record Form(
        string Title,
        string Primary,
        string Secondary,
        bool InstallFormShown,
        bool UninstallFormShown,
        bool DesktopShortcut,
        bool StartMenuShortcut,
        bool DeleteSavedData,
        string Location);
}
