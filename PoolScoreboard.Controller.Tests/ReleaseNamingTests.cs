using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The two files that give a download its name take the version from different places: the release workflow from the
/// tag (<c>v0.53.48-beta</c>, suffix and all) and <c>tools/build-installer.ps1</c> from <c>Directory.Build.props</c>
/// (<c>0.53.48</c>). Only the script dropped the suffix, so the workflow looked for
/// <c>PoolScoreboard-Setup-0.53.48-beta-win-x64.exe</c> and found nothing: run 46440369547 built, tested and
/// smoke-installed the setup, then failed at "Name the assets" with publishing as the only thing left. The policy's
/// tags always carry <c>-beta</c>, so this would have happened to every release, and nothing in the suite read the
/// workflow to see it. This reads both files and holds their names together.
/// </summary>
public sealed class ReleaseNamingTests
{
    private const string Workflow = ".github/workflows/release.yml";
    private const string BuildScript = "tools/build-installer.ps1";

    /// <summary>
    /// The workflow's tag-to-version line: <c>$version = '${{ github.ref_name }}'.Substring(1)</c> and whatever
    /// follows it on that line, which is where the suffix has to be dealt with.
    /// </summary>
    private static readonly Regex TagToVersion = new(
        @"\$version\s*=\s*'\$\{\{\s*github\.ref_name\s*\}\}'\.Substring\(1\)(?<rest>[^\r\n]*)",
        RegexOptions.Compiled);

    /// <summary>The strip that drops the suffix: <c>-replace '-.*$', ''</c>.</summary>
    private static readonly Regex SuffixStrip = new(@"-replace\s+'(?<pattern>[^']*)'", RegexOptions.Compiled);

    /// <summary>The workflow's two asset names, as it writes them under <c>dist/</c>.</summary>
    private static readonly Regex WorkflowInstaller =
        new(@"""dist/(?<name>PoolScoreboard-Setup-\$version-[^""]+)""", RegexOptions.Compiled);

    private static readonly Regex WorkflowPortable =
        new(@"""dist/(?<name>PoolScoreboard-(?!Setup-)\$version-[^""]+)""", RegexOptions.Compiled);

    /// <summary>The two download names the script builds, beside <c>$dist</c>.</summary>
    private static readonly Regex ScriptInstaller =
        new(@"""(?<name>PoolScoreboard-Setup-\$version-[^""]+)""", RegexOptions.Compiled);

    private static readonly Regex ScriptPortable =
        new(@"""(?<name>PoolScoreboard-(?!Setup-)\$version-[^""]+)""", RegexOptions.Compiled);

    /// <summary>
    /// The tag the version policy writes is <c>v&lt;version&gt;-beta</c>, so the name the workflow uploads has to be
    /// the name the build wrote for that same tag — not the tag with its <c>v</c> removed, which is what it was.
    /// </summary>
    [Fact]
    public void ASuffixedTagLooksForTheFilesTheBuildWrites()
    {
        var workflow = RepositorySources.TextAt(Workflow);
        var script = RepositorySources.TextAt(BuildScript);

        var line = TagToVersion.Match(workflow);
        Assert.True(
            line.Success,
            $"{Workflow} no longer reads the version from the tag this way, so this guard cannot see the name it uploads.");

        var strip = SuffixStrip.Match(line.Groups["rest"].Value);
        Assert.True(
            strip.Success,
            $"{Workflow}'s version is the tag without its 'v', so a suffixed tag names a download the build never " +
            "writes: v9.9.9-beta would look for PoolScoreboard-Setup-9.9.9-beta-win-x64.exe while " +
            "tools/build-installer.ps1 writes PoolScoreboard-Setup-9.9.9-win-x64.exe.");

        // A made-up version run through the workflow's own pattern, so this follows the workflow instead of repeating
        // what it says: any digits prove the suffix is gone, and none of them can match the props file by accident.
        var version = Regex.Replace("99.98.97-beta", strip.Groups["pattern"].Value, string.Empty);

        Assert.Equal(
            Named(ScriptInstaller, script, "installer", BuildScript).Replace("$version", version).Replace("$Runtime", "win-x64"),
            Named(WorkflowInstaller, workflow, "installer", Workflow).Replace("$version", version));

        Assert.Equal(
            Named(ScriptPortable, script, "portable", BuildScript).Replace("$version", version).Replace("$Runtime", "win-x64"),
            Named(WorkflowPortable, workflow, "portable", Workflow).Replace("$version", version));
    }

    private static string Named(Regex pattern, string text, string which, string file)
    {
        var match = pattern.Match(text);
        Assert.True(match.Success, $"{file} names no {which} download, so this guard would compare two empties.");

        return match.Groups["name"].Value;
    }
}
