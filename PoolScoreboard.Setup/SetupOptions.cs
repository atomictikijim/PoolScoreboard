namespace PoolScoreboard.Setup;

/// <summary>
/// What this launch of the setup was asked to do. An interactive run parses nothing but the mode; the switches are
/// there so <c>tools/build-installer.ps1</c> can install a build into a temp folder and remove it again without a
/// person clicking — which is how a release is smoke-checked before it ships.
/// </summary>
internal sealed record SetupOptions
{
    internal bool Uninstall { get; init; }

    /// <summary>
    /// True when the launch named no switch at all, which is a double-click. A copy sitting in an install folder is
    /// then that install's uninstaller (see <see cref="Launch.Resolve" />); one switch of any kind is the operator
    /// saying what they meant.
    /// </summary>
    internal bool NothingAsked { get; init; }

    /// <summary>No window, no dialogs: the exit code is the whole answer.</summary>
    internal bool Quiet { get; init; }

    internal bool DeleteUserData { get; init; }

    /// <summary>True in the %TEMP% copy an uninstall hands its work to.</summary>
    internal bool HandedOff { get; init; }

    /// <summary>The process that handed the work over, which the copy must let exit before deleting its folder.</summary>
    internal int? WaitFor { get; init; }

    /// <summary>The folder this launch installs into or removes, never the parent an operator typed.</summary>
    internal string Directory { get; init; } = InstallLocations.DefaultDirectory;

    /// <summary>
    /// True when <c>--dir</c> named the parent to install under. An uninstall started from the installed copy takes
    /// its folder from the copy itself, but only while nobody has said otherwise.
    /// </summary>
    internal bool DirectoryGiven { get; init; }

    internal bool DesktopShortcut { get; init; } = true;

    internal bool StartMenuShortcut { get; init; } = true;

    internal InstallLocations Locations => InstallLocations.For(Directory);

    internal static bool IsQuiet(IEnumerable<string> arguments) => arguments.Any(argument =>
        argument is "--quiet" or "-q" or "/quiet" or "/S");

    internal static SetupOptions Parse(IReadOnlyList<string> arguments)
    {
        var options = new SetupOptions { NothingAsked = arguments.Count == 0 };

        foreach (var argument in arguments)
        {
            options = argument switch
            {
                // The default, accepted so a script can say what it means.
                "--install" or "-i" => options,
                "--uninstall" or "-u" => options with { Uninstall = true },
                "--quiet" or "-q" or "/quiet" or "/S" => options with { Quiet = true },
                "--purge" => options with { DeleteUserData = true },
                "--handed-off" => options with { HandedOff = true },
                _ => WithValue(options, argument)
            };
        }

        // --dir names the folder to install under, the rule the form's Change… button applies: the app gets its own
        // folder inside it, so an uninstall can never take a folder of the operator's own files with it. Read after
        // the loop, since --handed-off may come before or after the switch; that copy is given the install folder
        // itself and keeps it.
        if (options.DirectoryGiven && !options.HandedOff)
            options = options with { Directory = InstallLocations.InstallFolderIn(options.Directory) };

        return options;
    }

    private static SetupOptions WithValue(SetupOptions options, string argument)
    {
        if (Value(argument, "--dir=") is { Length: > 0 } directory)
            return options with { Directory = directory, DirectoryGiven = true };

        if (Value(argument, "--wait-for=") is { } waiting && int.TryParse(waiting, out var process))
            return options with { WaitFor = process };

        if (Switch(argument, "--desktop=") is { } desktop)
            return options with { DesktopShortcut = desktop };

        if (Switch(argument, "--startmenu=") is { } startMenu)
            return options with { StartMenuShortcut = startMenu };

        throw new ArgumentException(
            $"'{argument}' is not a switch this setup knows. Use --uninstall, --quiet, --purge, --dir=<folder>, "
            + "--desktop=true|false or --startmenu=true|false.");
    }

    /// <summary>The text after a prefix, unquoted, or null when the argument does not carry that prefix.</summary>
    private static string? Value(string argument, string prefix) =>
        argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? argument[prefix.Length..].Trim('"')
            : null;

    private static bool? Switch(string argument, string prefix) =>
        Value(argument, prefix)?.ToLowerInvariant() switch
        {
            null => null,
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            var other => throw new ArgumentException($"'{argument}' needs true or false, not '{other}'.")
        };
}
