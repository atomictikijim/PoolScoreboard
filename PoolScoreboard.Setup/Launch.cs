namespace PoolScoreboard.Setup;

/// <summary>
/// What this launch is, once the folder it runs from has had its say: the download in a Downloads folder installs,
/// and the copy an install leaves behind uninstalls — including when it is double-clicked, which asks for nothing.
/// </summary>
/// <remarks>
/// Settings → Apps and the Start menu run that copy with <c>--uninstall</c>, but a double-click passes no arguments,
/// and such a launch used to be read as a fresh download: it installed itself over the app it was meant to remove,
/// then failed copying its running image onto itself. The folder is what tells the two apart — a download sits
/// somewhere that is not an install, and a copy dragged out of one answers with the default folder rather than its
/// own, so neither can make its own folder the thing an uninstall deletes.
/// </remarks>
internal static class Launch
{
    /// <summary>
    /// The options this launch really has. A switch of any kind is the operator saying what they meant, so only a
    /// launch that names nothing at all is settled by where it is running from.
    /// </summary>
    internal static SetupOptions Resolve(SetupOptions options, string processPath)
    {
        // --dir names the folder to install under, the rule the form's Change… button applies: the app gets its own
        // folder inside it, so an uninstall can never take a folder of the operator's own files with it. The %TEMP%
        // copy a removal hands its work to is given the install folder itself, which --handed-off marks.
        if (options.DirectoryGiven && !options.HandedOff)
            options = options with { Directory = InstallLocations.InstallFolderIn(options.Directory) };

        if (options.Uninstall)
        {
            // An uninstall started from the installed copy is about that copy's folder, which nothing else knows:
            // only an explicit --dir overrides it.
            return options.DirectoryGiven
                ? options
                : options with { Directory = InstallLocations.InstalledAt(processPath) };
        }

        if (!options.NothingAsked || !InstallLocations.RunsFromAnInstall(processPath))
            return options;

        // The same folder an uninstall would use, and only once it is known to be the one this copy runs from.
        return options with { Uninstall = true, Directory = InstallLocations.InstalledAt(processPath) };
    }
}
