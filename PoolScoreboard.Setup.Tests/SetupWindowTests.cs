using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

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

    /// <summary>
    /// The two ends of the work. A finished install says what happened and offers one button, which is Close — the work
    /// is done, so Cancel would be a second name for the same thing. A failure that left the window busy would strand
    /// the operator in front of a window whose buttons do nothing, so everything is live again and the reason is on
    /// screen.
    /// </summary>
    [Fact]
    public void AFinishedInstallOffersOnlyCloseAndAFailureLeavesTheFormUsable()
    {
        var (finished, failed) = UiThread.Invoke(
            () =>
            {
                var done = new SetupWindow(new SetupOptions());
                var doneReading = ReadWindow(
                    done,
                    window => (
                        DonePanel: Shown(window, "DonePanel"),
                        Form: Shown(window, "InstallPanel"),
                        Cancel: Shown(window, "SecondaryButton"),
                        Primary: ((Button)window.FindName("PrimaryButton")).Content as string,
                        PrimaryEnabled: ((Button)window.FindName("PrimaryButton")).IsEnabled,
                        Subtitle: ((TextBlock)window.FindName("SubtitleText")).Text),
                    window => window.ShowDone());

                var broken = new SetupWindow(new SetupOptions { Uninstall = true });
                var failedReading = ReadWindow(
                    broken,
                    window => (
                        Status: Shown(window, "StatusText"),
                        PrimaryEnabled: ((Button)window.FindName("PrimaryButton")).IsEnabled,
                        Cancel: Shown(window, "SecondaryButton"),
                        Purge: ((CheckBox)window.FindName("PurgeCheck")).IsEnabled),
                    window => window.ShowFailure("PoolScoreboard is running from C:\\Programs\\PoolScoreboard."));

                return (doneReading, failedReading);
            },
            TimeSpan.FromSeconds(20));

        Assert.True(finished.DonePanel, "a finished install still shows the form it came from");
        Assert.False(finished.Form, "a finished install left its form on the window");
        Assert.False(finished.Cancel, "a finished install still offers Cancel beside Close");
        Assert.Equal("Close", finished.Primary);
        Assert.True(finished.PrimaryEnabled, "the one button a finished install offers does nothing");
        Assert.DoesNotContain(
            "administrator password",
            finished.Subtitle,
            StringComparison.OrdinalIgnoreCase);

        Assert.True(failed.Status, "the reason for a failure is not on the window");
        Assert.True(failed.PrimaryEnabled, "a failure left the action it was meant for disabled");
        Assert.True(failed.Cancel, "a failure left the operator with no way to close the window");
        Assert.True(failed.Purge, "a failure left the form's own checkbox disabled");
    }

    /// <summary>
    /// Replacing a control's chrome drops the theme's focus visual with it, so every template in this window has to
    /// draw one: with none, tabbing through setup shows nothing about where the keyboard is. Read from the markup,
    /// because a window placed off the desktop cannot be relied on to take keyboard focus in a test.
    /// </summary>
    [Fact]
    public void TheTemplatesShowWhereTheKeyboardIs()
    {
        var markup = XDocument.Load(Markup());
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        var templates = markup.Descendants().Where(element => element.Name.LocalName == "ControlTemplate").ToList();
        Assert.True(
            templates.Count >= 3,
            $"the window has {templates.Count} control templates, and this rule was written for its two buttons and its check box");

        foreach (var template in templates)
        {
            var target = (string?)template.Attribute("TargetType") ?? "?";

            Assert.True(
                template.Descendants().Any(element => (string?)element.Attribute(x + "Name") == "FocusRing"),
                $"the {target} template draws no focus ring, so tabbing to it shows nothing");

            var shown = template.Descendants()
                .Where(element => element.Name.LocalName == "Trigger"
                                  && (string?)element.Attribute("Property") == "IsKeyboardFocused")
                .SelectMany(trigger => trigger.Elements())
                .Any(setter => (string?)setter.Attribute("TargetName") == "FocusRing"
                               && (string?)setter.Attribute("Property") == "Visibility"
                               && (string?)setter.Attribute("Value") == "Visible");

            Assert.True(shown, $"the {target} template has a focus ring that nothing shows when it has keyboard focus");
        }
    }

    private static string Markup()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PoolScoreboard.sln")))
            folder = folder.Parent;

        Assert.True(folder is not null, "no PoolScoreboard.sln above the test output to find the window's markup from");
        return Path.Combine(folder!.FullName, "PoolScoreboard.Setup", "SetupWindow.xaml");
    }

    /// <summary>Shows the window off the visible desktop, reads it, and closes it — the frame every fact here shares.</summary>
    private static T ReadWindow<T>(Window window, Func<Window, T> read, Action<SetupWindow>? state = null)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;

        try
        {
            window.Show();
            state?.Invoke((SetupWindow)window);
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
