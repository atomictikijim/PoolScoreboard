using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PoolScoreboard.Setup;

/// <summary>
/// The setup window: where the app goes, the two shortcuts the operator can decline, and — when the same exe is run
/// from its install folder — what an uninstall takes and what it leaves. Every rule behind these controls lives in
/// <see cref="Installer"/>, so this class only reports what happened.
/// </summary>
public partial class SetupWindow : Window
{
    private SetupOptions _options;
    private bool _busy;
    private bool _done;

    internal SetupWindow(SetupOptions options)
    {
        _options = options;
        InitializeComponent();
        ShowStart();
    }

    private bool Uninstalling => _options.Uninstall;

    private void ShowStart()
    {
        Title = Uninstalling ? "PoolScoreboard Uninstall" : "PoolScoreboard Setup";

        SubtitleText.Text = Uninstalling
            ? $"Version {Payload.Version}, installed for {Environment.UserName}."
            : $"Version {Payload.Version} for Windows. It installs for {Environment.UserName} only, so there is no "
              + "administrator password to type.";

        InstallPanel.Visibility = Uninstalling ? Visibility.Collapsed : Visibility.Visible;
        UninstallPanel.Visibility = Uninstalling ? Visibility.Visible : Visibility.Collapsed;
        DonePanel.Visibility = Visibility.Collapsed;
        SecondaryButton.Visibility = Visibility.Visible;
        SecondaryButton.IsEnabled = true;

        LocationText.Text = _options.Directory;
        UninstallLocationText.Text = _options.Directory;
        PurgePathText.Text =
            $"Saved settings, presets, icons and match history stay in {_options.Locations.UserDataDirectory} "
            + "unless this is ticked.";

        PrimaryButton.Content = Uninstalling ? "Uninstall" : "Install";
        SecondaryButton.Content = "Cancel";
        ShowStatus(null);
    }

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            Close();
            return;
        }

        // The uninstaller's copy of this exe is started with --uninstall, so the same window serves both jobs.
        if (Uninstalling)
            await RunAsync(UninstallAsync, "Removing PoolScoreboard…");
        else
            await RunAsync(InstallAsync, "Installing PoolScoreboard…");
    }

    private async Task RunAsync(Func<Task> work, string status)
    {
        ShowBusy(status);

        try
        {
            await work();
            ShowDone();
        }
        catch (Exception failure)
        {
            ShowFailure(failure.Message);
        }
    }

    /// <summary>
    /// What the window shows once the work has started: every control that could change what is being done goes
    /// disabled, and the line says what is happening. Internal so the state can be entered and looked at without
    /// installing anything, and so a test can start where the failure path really starts — an idle window has nothing
    /// to re-enable, which is how the first version of that check could not fail.
    /// </summary>
    internal void ShowBusy(string status) => SetBusy(true, status);

    /// <summary>
    /// What the window shows when the work failed: the form back to itself, the reason in red, and both buttons live
    /// again — a failure that left the window disabled would strand the operator in front of it. Internal so the state
    /// can be looked at without making a real install fail on the machine running the test.
    /// </summary>
    internal void ShowFailure(string message)
    {
        SetBusy(false, string.Empty);
        ShowStatus(message, failed: true);
    }

    private Task InstallAsync()
    {
        // Read here, on the UI thread: the copy below runs off it, where touching a control would throw.
        var desktop = DesktopShortcutCheck.IsChecked == true;
        var startMenu = StartMenuCheck.IsChecked == true;
        var locations = _options.Locations;

        return Task.Run(() =>
        {
            using var payload = Payload.Open();

            Installer.Install(
                locations,
                desktop,
                startMenu,
                payload,
                Environment.ProcessPath
                ?? throw new InvalidOperationException("The setup cannot find its own file to copy."),
                new ShellShortcutWriter(),
                new UninstallRegistration(),
                Payload.Version,
                DateTimeOffset.Now);
        });
    }

    private Task UninstallAsync()
    {
        var locations = _options.Locations;
        var deleteUserData = PurgeCheck.IsChecked == true;

        return Task.Run(() =>
            Installer.Uninstall(locations, new ShellShortcutWriter(), new UninstallRegistration(), deleteUserData));
    }

    /// <summary>
    /// What the window shows when the work finished — internal for the same reason as <see cref="ShowFailure" />, so
    /// this state can be rendered and read without installing anything into the machine running the test.
    /// </summary>
    internal void ShowDone()
    {
        _done = true;
        _busy = false;

        // The header has to stop describing the act and say what happened: "It installs for you only, so there is no
        // administrator password to type" is advice for a decision that has already been made.
        SubtitleText.Text = Uninstalling
            ? $"Version {Payload.Version}, no longer installed for {Environment.UserName}."
            : $"Version {Payload.Version}, installed for {Environment.UserName}.";

        InstallPanel.Visibility = Visibility.Collapsed;
        UninstallPanel.Visibility = Visibility.Collapsed;
        DonePanel.Visibility = Visibility.Visible;
        SecondaryButton.Visibility = Visibility.Collapsed;
        ShowStatus(null);

        if (Uninstalling)
        {
            DoneHeadingText.Text = "PoolScoreboard has been uninstalled";
            DoneText.Text = PurgeCheck.IsChecked == true
                ? "The app, its shortcuts, its entry in Settings → Apps and your saved data are all gone."
                : "The app, its shortcuts and its entry in Settings → Apps are gone. Saved settings, presets and "
                  + "match history were left in place.";
        }
        else
        {
            DoneHeadingText.Text = "PoolScoreboard is installed";
            DoneText.Text = $"{HowToStart()} Settings → Apps lists it, and uninstalling removes it without touching "
                            + "your saved matches.";
        }

        PrimaryButton.Content = "Close";
        PrimaryButton.IsEnabled = true;
    }

    private string HowToStart() => (DesktopShortcutCheck.IsChecked == true, StartMenuCheck.IsChecked == true) switch
    {
        (true, true) => "Start it from the Start menu or the desktop shortcut.",
        (true, false) => "Start it from the desktop shortcut.",
        (false, true) => "Start it from the Start menu.",
        _ => "Start it from the folder it was installed into."
    };

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;


        PrimaryButton.IsEnabled = !busy;
        SecondaryButton.IsEnabled = !busy;
        ChangeButton.IsEnabled = !busy;
        DesktopShortcutCheck.IsEnabled = !busy;
        StartMenuCheck.IsEnabled = !busy;
        PurgeCheck.IsEnabled = !busy;

        ShowStatus(status);
    }

    /// <summary>
    /// The one line under the form: hidden while there is nothing to say, so a window that has not started yet does
    /// not carry an empty band above its buttons, and red when what it has to say is a failure.
    /// </summary>
    private void ShowStatus(string? status, bool failed = false)
    {
        StatusText.Text = status ?? string.Empty;
        StatusText.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Foreground = failed
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B))
            : (Brush)FindResource("Secondary");
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy)
            Close();
    }

    private void Change_Click(object sender, RoutedEventArgs e)
    {
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_options.Directory)) ?? string.Empty;

        var dialog = new OpenFolderDialog
        {
            Title = "Where should PoolScoreboard be installed?",
            InitialDirectory = Directory.Exists(parent) ? parent : string.Empty,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true || string.IsNullOrEmpty(dialog.FolderName))
            return;

        // The pick is the parent folder: the app gets its own folder inside it, so an uninstall can never take the
        // operator's chosen folder — and everything else they keep there — with it.
        _options = _options with { Directory = Path.Combine(dialog.FolderName, Installer.ProductName) };
        LocationText.Text = _options.Directory;
    }

    /// <summary>
    /// A half-copied install is worse than one that has to be started again, so the window cannot be closed while
    /// the copy runs — the buttons are disabled for the same reason, and this closes the title bar's X.
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = _busy;
    }
}
