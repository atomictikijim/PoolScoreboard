using System.IO;
using Microsoft.Win32;

namespace PoolScoreboard.Setup;

/// <summary>The one line Settings → Apps and Control Panel read to list, size and remove an install.</summary>
internal interface IUninstallRegistration
{
    void Write(InstallRecord record);

    void Delete();
}

/// <summary>
/// PoolScoreboard's entry in Settings → Apps, written under <c>HKEY_CURRENT_USER</c> rather than
/// <c>HKEY_LOCAL_MACHINE</c>: it lists for the account that installed it, needs no elevation, and is removed by the
/// same account with no leftovers in a machine-wide hive.
/// </summary>
/// <remarks>
/// The key name is a parameter so a test could point it elsewhere; the setup itself always uses the one name, because
/// an uninstall that deletes a key other than the one it wrote would leave a row in Settings with nothing behind it.
/// </remarks>
internal sealed class UninstallRegistration : IUninstallRegistration
{
    internal const string DefaultKeyName =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PoolScoreboard";

    private readonly string _keyName;
    private readonly RegistryKey _root;

    internal UninstallRegistration(string keyName = DefaultKeyName, RegistryKey? root = null)
    {
        _keyName = keyName;
        _root = root ?? Registry.CurrentUser;
    }

    public void Write(InstallRecord record)
    {
        using var key = _root.CreateSubKey(_keyName, writable: true)
            ?? throw new InvalidOperationException(
                $@"The uninstall entry under HKEY_CURRENT_USER\{_keyName} could not be written, so Settings would "
                + "not offer PoolScoreboard for removal.");

        var uninstaller = Path.Combine(record.InstallDirectory, Installer.UninstallerFileName);
        var app = Path.Combine(record.InstallDirectory, Installer.AppFileName);

        key.SetValue("DisplayName", Installer.ProductName);
        key.SetValue("DisplayVersion", record.Version);
        key.SetValue("Publisher", Installer.ProductName);
        key.SetValue("DisplayIcon", $"\"{app}\"");
        key.SetValue("InstallLocation", record.InstallDirectory);
        key.SetValue("UninstallString", $"\"{uninstaller}\" --uninstall");
        // What a script or a management tool runs to remove it with no window; the setup understands it.
        key.SetValue("QuietUninstallString", $"\"{uninstaller}\" --uninstall --quiet");
        key.SetValue("EstimatedSize", EstimateKilobytes(record.InstallDirectory), RegistryValueKind.DWord);
        // Nothing here can modify or repair an install, so Settings is told not to offer either.
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", record.InstalledAt.LocalDateTime.ToString("yyyyMMdd"));
    }

    public void Delete() => _root.DeleteSubKeyTree(_keyName, throwOnMissingSubKey: false);

    /// <summary>The size Settings shows. A folder that cannot be walked is left at zero rather than failing a write
    /// that is otherwise complete — the number is a courtesy, not a record of anything.</summary>
    private static int EstimateKilobytes(string directory)
    {
        try
        {
            var bytes = Directory
                .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);

            return (int)Math.Min(int.MaxValue, Math.Max(1, bytes / 1024));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
