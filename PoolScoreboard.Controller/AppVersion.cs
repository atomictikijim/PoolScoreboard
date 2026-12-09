using System.Reflection;

namespace PoolScoreboard.Controller;

/// <summary>
/// Which build this is, for the one place an operator can read it: the footer of the Help window. A bug report that
/// cannot name the build it came from is the report that costs a round trip before anyone can look at it.
/// <para>
/// The number comes from the assembly rather than from a literal, because the assembly's is the one
/// <c>Directory.Build.props</c> stamps onto every project: a second copy written into the window would be the copy
/// that goes stale, and this is the number the release tag has to equal. The build appends the commit when it can
/// (<c>0.53.77+86a90d8…</c>), which is useful in a log and noise on a screen, so it is cut — the footer names the
/// version, and the Change Log and the tag do the rest.
/// </para>
/// </summary>
public static class AppVersion
{
    /// <summary>The version as the release is numbered: <c>0.53.77</c>.</summary>
    public static string Number => NumberOf(typeof(AppVersion).Assembly);

    /// <summary>The line the Help window's footer shows.</summary>
    public static string Display => $"Version {Number}";

    /// <summary>
    /// The number in an assembly's own stamp, without the commit. The three-part assembly version is the fallback for a
    /// build that carries no informational version at all, which is a hand-made one rather than anything this repo
    /// produces; "unknown" is what an operator sees then, and it says as much as a made-up number would.
    /// </summary>
    private static string NumberOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
        ?? assembly.GetName().Version?.ToString(3)
        ?? "unknown";
}
