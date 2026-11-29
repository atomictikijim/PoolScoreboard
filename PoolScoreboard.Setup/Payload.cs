using System.IO;
using System.Reflection;

namespace PoolScoreboard.Setup;

/// <summary>
/// The published Controller, carried inside this exe as a zip. <c>tools/build-installer.ps1</c> packs it before the
/// setup is compiled, which is what makes the download one file that installs itself rather than a folder to copy.
/// </summary>
internal static class Payload
{
    internal const string ResourceName = "PoolScoreboard.Setup.payload.zip";

    /// <summary>
    /// The release's version, as Directory.Build.props stamps it onto every project. The build appends the commit
    /// when it can; that suffix is not part of the version the operator is told about.
    /// </summary>
    internal static string Version =>
        typeof(Payload).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            .Split('+')[0]
        ?? "unknown";

    /// <summary>False for a plain solution build, which has no published app to pack.</summary>
    internal static bool IsCarried => typeof(Payload).Assembly.GetManifestResourceInfo(ResourceName) is not null;

    internal static Stream Open() =>
        typeof(Payload).Assembly.GetManifestResourceStream(ResourceName)
        ?? throw new InvalidOperationException(
            "This build of the setup carries no app inside it, so there is nothing to install. Build the download "
            + "with tools/build-installer.ps1, which packs the published Controller in before the setup is compiled.");
}
