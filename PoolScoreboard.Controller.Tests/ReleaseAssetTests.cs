using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The release job now checks its own downloads with <c>tools/check-release-assets.ps1</c>, and both halves of that are
/// invisible to a green run. The step could be deleted and every later run would still pass, publishing a page nobody
/// looks at again; or the script's two names could drift from the ones <c>tools/build-installer.ps1</c> writes, and the
/// check would fail at the end of a release, after the ten minutes the build and pack take, over a name that was never
/// the fault. Neither is caught by parsing the script, and CI runs neither on a push.
/// <para>
/// These facts read the two files. The workflow's step has to hand the script the tag it is releasing and the repository
/// it published to — a check against the wrong repository would pass over a release that is not this one — and has to
/// run after the release exists, because asking for a release that has not been created yet fails every time. The names
/// are compared the way <see cref="ReleaseNamingTests"/> compares the upload's: a made-up version and a made-up runtime
/// through each script's own pattern, so the comparison follows what the scripts say rather than repeating it.
/// </para>
/// </summary>
public sealed class ReleaseAssetTests
{
    private const string Workflow = ".github/workflows/release.yml";
    private const string BuildScript = "tools/build-installer.ps1";
    private const string AssetScript = "tools/check-release-assets.ps1";

    /// <summary>
    /// The step that runs the check, from its name to the next step or the end of the file. The name is what is read
    /// to find it, so renaming the step fails here with that name in the message rather than passing over a workflow
    /// that no longer checks anything.
    /// </summary>
    private static readonly Regex CheckStep = new(
        @"-\s+name:\s*Check the published downloads(?<body>.*?)(?=\r?\n\s+- name:|\z)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>The invocation, exactly: the script, the tag the job is releasing, and the repository it published to.</summary>
    private static readonly Regex Invocation = new(
        @"tools/check-release-assets\.ps1\s+-Tag\s+'\$\{\{\s*github\.ref_name\s*\}\}'\s+-Repo\s+'\$\{\{\s*github\.repository\s*\}\}'",
        RegexOptions.Compiled);

    /// <summary>The check script's two names, built beside <c>$version</c> and <c>$Runtime</c>.</summary>
    private static readonly Regex ScriptInstaller =
        new(@"""(?<name>PoolScoreboard-Setup-\$version-[^""]+)""", RegexOptions.Compiled);

    private static readonly Regex ScriptPortable =
        new(@"""(?<name>PoolScoreboard-(?!Setup-)\$version-[^""]+)""", RegexOptions.Compiled);

    /// <summary>The names <c>tools/build-installer.ps1</c> writes into <c>dist/</c>.</summary>
    private static readonly Regex BuildInstaller =
        new(@"""(?<name>PoolScoreboard-Setup-\$version-[^""]+)""", RegexOptions.Compiled);

    private static readonly Regex BuildPortable =
        new(@"""(?<name>PoolScoreboard-(?!Setup-)\$version-[^""]+)""", RegexOptions.Compiled);

    /// <summary>Each script's <c>-Runtime</c> default, which the release job never overrides.</summary>
    private static readonly Regex RuntimeDefault =
        new(@"\[string\]\s*\$Runtime\s*=\s*'(?<runtime>[^']+)'", RegexOptions.Compiled);

    /// <summary>
    /// The check runs, it asks for the release this run just published, and it has the token <c>gh</c> needs to read a
    /// release on a runner. Without the token the step fails with gh's own complaint rather than the download's answer,
    /// which is a failure after publishing rather than one before it.
    /// </summary>
    [Fact]
    public void TheWorkflowChecksThePublishedDownloadsWithTheTagAndRepositoryItReleased()
    {
        var workflow = RepositorySources.TextAt(Workflow);

        var step = CheckStep.Match(workflow);
        Assert.True(
            step.Success,
            $"{Workflow} has no step named 'Check the published downloads', so nothing checks the assets after they " +
            "are published: a missing, truncated or HTML-substituted download would reach whoever downloads it.");

        Assert.Matches(Invocation, step.Groups["body"].Value);

        Assert.Contains("GH_TOKEN: ${{ github.token }}", step.Groups["body"].Value, StringComparison.Ordinal);
    }

    /// <summary>
    /// And it runs after the release is created: the step below asks GitHub for the release by its tag, so a check
    /// before that line would fail every time — and one that ran on a second release rather than this run's would be
    /// checking somebody else's upload.
    /// </summary>
    [Fact]
    public void TheCheckRunsAfterTheReleaseIsCreated()
    {
        var workflow = RepositorySources.TextAt(Workflow);

        var created = workflow.IndexOf("gh release create", StringComparison.Ordinal);
        var checkedThem = workflow.IndexOf("tools/check-release-assets.ps1", StringComparison.Ordinal);

        Assert.True(created >= 0, $"{Workflow} no longer creates the release with 'gh release create'.");
        Assert.True(
            checkedThem > created,
            $"{Workflow} checks the downloads before it creates the release, and the release it asks GitHub for " +
            "would not exist yet.");
    }

    /// <summary>
    /// The names the check looks for are the names the build writes. A version is made up and a runtime that is not
    /// this app's, so a name hard-coded to <c>win-x64</c> or to a version fails here rather than at the end of a
    /// release: the comparison is between the two scripts' own patterns, not between either and a string in this file.
    /// </summary>
    [Fact]
    public void TheCheckLooksForTheNamesTheBuildWrites()
    {
        var script = RepositorySources.TextAt(AssetScript);
        var build = RepositorySources.TextAt(BuildScript);

        // Neither script's name for a download is depended on here: the runtime substituted is one no release uses, so
        // a name that stopped reading $Runtime and typed win-x64 instead would come out different from the other
        // script's and fail as the drift it is.
        const string version = "99.98.97";
        const string runtime = "probe-arch";

        static string Wanted(Regex pattern, string text, string which, string file)
        {
            var match = pattern.Match(text);
            Assert.True(match.Success, $"{file} names no {which} download, so this guard would compare two empties.");

            return match.Groups["name"].Value;
        }

        Assert.Equal(
            Wanted(BuildInstaller, build, "installer", BuildScript).Replace("$version", version).Replace("$Runtime", runtime),
            Wanted(ScriptInstaller, script, "installer", AssetScript).Replace("$version", version).Replace("$Runtime", runtime));

        Assert.Equal(
            Wanted(BuildPortable, build, "portable", BuildScript).Replace("$version", version).Replace("$Runtime", runtime),
            Wanted(ScriptPortable, script, "portable", AssetScript).Replace("$version", version).Replace("$Runtime", runtime));
    }

    /// <summary>
    /// And both look for the same runtime when nobody says otherwise, which is how the release job runs them: it passes
    /// the tag and the repository, never <c>-Runtime</c>, so a default that drifted would look for a download the build
    /// does not write and fail after the release had already been published.
    /// </summary>
    [Fact]
    public void BothScriptsDefaultToTheSameRuntime()
    {
        var script = RuntimeDefault.Match(RepositorySources.TextAt(AssetScript));
        var build = RuntimeDefault.Match(RepositorySources.TextAt(BuildScript));

        Assert.True(script.Success, $"{AssetScript} no longer defaults -Runtime, so the names it looks for are not the ones the build writes.");
        Assert.True(build.Success, $"{BuildScript} no longer defaults -Runtime, so there is nothing to hold the check's default to.");

        Assert.Equal(build.Groups["runtime"].Value, script.Groups["runtime"].Value);
    }
}
