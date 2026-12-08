using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace PoolScoreboard.Setup;

/// <summary>
/// The one entry point. A downloaded setup installs; the copy an install leaves behind — run by Settings → Apps, by
/// the Start menu or by hand — uninstalls. <c>--quiet</c> does either with no window, so the packaging script can
/// prove both before a release ships.
/// </summary>
internal static class Program
{
    private const uint MoveFileDelayUntilReboot = 0x4;

    [STAThread]
    internal static int Main(string[] args)
    {
        SetupOptions options;

        try
        {
            options = SetupOptions.Parse(args);
        }
        catch (ArgumentException refused)
        {
            return Report(refused.Message, SetupOptions.IsQuiet(args));
        }

        try
        {
            // What the folder this copy runs from says the launch is, read before the payload: the copy an install
            // leaves behind, double-clicked, asks for nothing and is that install's uninstaller. Settings -> Apps
            // runs the same copy with --uninstall, and a download somewhere else stays a download.
            options = Launch.Resolve(options, Self());

            if (!options.Uninstall && !Payload.IsCarried)
            {
                return Report(
                    "This build of the setup carries no app inside it, so there is nothing to install. Build the "
                    + "download with tools/build-installer.ps1, which packs the published Controller in before the "
                    + "setup is compiled.",
                    options.Quiet);
            }

            // Asked here as well as inside the removal, because an uninstall hands its work to another process and
            // exits: this is the copy the operator ran, so this is where the answer has to come from. Without it a
            // quiet uninstall answers 0 while the %TEMP% copy refuses a moment later, and nothing says why.
            if (options.Uninstall)
                Installer.RefuseIfRunning(options.Locations, uninstalling: true);

            // That copy cannot delete the folder it is running from, so it hands the work to a copy of itself in
            // %TEMP% and leaves; that copy waits for this one to exit before removing anything.
            if (options.Uninstall && !options.HandedOff && RunningFrom(options.Locations))
                return HandOff(options);

            WaitForParent(options);

            try
            {
                if (options.Quiet)
                    return options.Uninstall ? UninstallQuietly(options) : InstallQuietly(options);

                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Run(new SetupWindow(options));
                return 0;
            }
            finally
            {
                // However the removal ended. A copy of itself is not what could still report a failure — the
                // installed uninstaller is — and one left behind is 146 MB in %TEMP% nobody asked for.
                RetireTempCopy(options);
            }
        }
        catch (Exception failure)
        {
            return Report(failure.Message, options.Quiet);
        }
    }

    private static int InstallQuietly(SetupOptions options)
    {
        using var payload = Payload.Open();

        Installer.Install(
            options.Locations,
            options.DesktopShortcut,
            options.StartMenuShortcut,
            payload,
            Self(),
            new ShellShortcutWriter(),
            new UninstallRegistration(),
            Payload.Version,
            DateTimeOffset.Now);

        return 0;
    }

    private static int UninstallQuietly(SetupOptions options)
    {
        Installer.Uninstall(
            options.Locations,
            new ShellShortcutWriter(),
            new UninstallRegistration(),
            options.DeleteUserData);

        return 0;
    }

    /// <summary>
    /// Starts the %TEMP% copy that does the removal and returns. It cannot wait for that copy: the copy has to wait
    /// for this process to exit before the folder can be deleted, so waiting here would be waiting on itself. A quiet
    /// run therefore answers "started", and what a script should look at is the end state — the folder and the
    /// Settings entry gone a second or two later — which is what the packaging check does.
    /// </summary>
    private static int HandOff(SetupOptions options)
    {
        var copy = TempCopy.Prepare(TempCopy.Folder, Self(), Environment.ProcessId);

        var arguments = $"--uninstall --handed-off --dir=\"{options.Directory}\" --wait-for={Environment.ProcessId}";
        if (options.Quiet)
            arguments += " --quiet";
        if (options.DeleteUserData)
            arguments += " --purge";

        TempCopy.Start(copy, arguments, info => Process.Start(info));
        return 0;
    }

    /// <summary>
    /// Lets the process that handed the work over finish exiting. Its image is still mapped for a moment after it
    /// starts this copy, and a folder cannot be deleted while an exe inside it is running.
    /// </summary>
    private static void WaitForParent(SetupOptions options)
    {
        if (options.WaitFor is not { } id)
            return;

        try
        {
            using var parent = Process.GetProcessById(id);
            parent.WaitForExit(10_000);
        }
        catch (ArgumentException)
        {
            // Already gone, which is the point.
        }
    }

    /// <summary>
    /// Windows will not let a running exe delete itself, so the %TEMP% copy is moved aside at its next start, whether
    /// the removal finished or not: the copy is not the thing that could still report a failure — the installed
    /// uninstaller is — and a copy left in %TEMP% is 146 MB nobody asked for. What that leaves until the machine
    /// reboots is cleared by a later hand-off; see <see cref="TempCopy.Prepare" />.
    /// </summary>
    private static void RetireTempCopy(SetupOptions options)
    {
        if (!options.HandedOff || Environment.ProcessPath is not { } self)
            return;

        MoveFileEx(self, null, MoveFileDelayUntilReboot);
    }

    private static bool RunningFrom(InstallLocations locations) =>
        Path.GetDirectoryName(Environment.ProcessPath) is { } running
        && string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(running)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(locations.InstallDirectory)),
            StringComparison.OrdinalIgnoreCase);

    private static string Self() =>
        Environment.ProcessPath
        ?? throw new InvalidOperationException("The setup cannot find its own file.");

    /// <summary>
    /// A failure with no window to show it in has only its exit code, so a quiet run returns one and says so on the
    /// standard error stream — where a script that captured it can read it.
    /// </summary>
    private static int Report(string message, bool quiet)
    {
        if (quiet)
        {
            Console.Error.WriteLine(message);
            return 1;
        }

        MessageBox.Show(message, "PoolScoreboard Setup", MessageBoxButton.OK, MessageBoxImage.Warning);
        return 1;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string existing, string? replacement, uint flags);
}
