using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PoolScoreboard.Setup;

/// <summary>What a shortcut points at: the app, the folder it starts in, and the line a hover shows.</summary>
internal sealed record ShortcutTarget(string Path, string WorkingDirectory, string Description);

/// <summary>
/// Creates and deletes the two <c>.lnk</c> files. Behind an interface so the install's own rules can be asked with a
/// recording fake: what a test wants to know is whether setup made the shortcut it was asked for, not whether the
/// shell can write a link.
/// </summary>
internal interface IShortcutWriter
{
    void Create(string shortcutPath, ShortcutTarget target);

    void Delete(string shortcutPath);
}

/// <summary>
/// A real Windows shortcut, through the shell's own <c>IShellLink</c>. Written here rather than by a scripting host
/// because the setup has to work with nothing installed on the machine, and a <c>.lnk</c> that only some shells can
/// make is not a shortcut an installer may depend on.
/// </summary>
internal sealed class ShellShortcutWriter : IShortcutWriter
{
    public void Create(string shortcutPath, ShortcutTarget target)
    {
        if (Path.GetDirectoryName(shortcutPath) is { Length: > 0 } directory)
            Directory.CreateDirectory(directory);

        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target.Path);
        link.SetWorkingDirectory(target.WorkingDirectory);
        link.SetDescription(target.Description);
        // The app's own icon, index 0, so the shortcut looks like the exe rather than like a generic link.
        link.SetIconLocation(target.Path, 0);

        ((IPersistFile)link).Save(shortcutPath, remember: true);
    }

    public void Delete(string shortcutPath)
    {
        if (File.Exists(shortcutPath))
            File.Delete(shortcutPath);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    /// <summary>
    /// The shell link's COM interface. The order of these members is the vtable the shell dispatches on, so they are
    /// declared complete — every method, in order — even though only four are called: a missing one would shift
    /// every call after it onto the wrong function.
    /// </summary>
    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maximum, IntPtr findData, uint flags);

        void GetIDList(out IntPtr itemList);

        void SetIDList(IntPtr itemList);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder description, int maximum);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maximum);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maximum);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCommand(out int showCommand);

        void SetShowCommand(int showCommand);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int maximum, out int iconIndex);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, uint reserved);

        void Resolve(IntPtr window, uint flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid classId);

        [PreserveSig]
        int IsDirty();

        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);

        void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);

        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);

        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
