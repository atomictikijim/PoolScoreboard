using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The packaging script's last step runs the uninstaller its install left behind and, on v0.53.62's first release
/// attempt, that uninstaller exited 1 and the run said only "The uninstaller exited 1." The quiet uninstaller puts its
/// reason on the error stream, so the text was there all along and the script threw it away — the failure named a
/// number nobody could act on, and the same run passed on a re-run, which is the shape of the lock race the check
/// above already retries for.
/// <para>
/// These facts read the script, because it is the only thing that can run it: the smoke check publishes the app,
/// installs it and removes it. They hold the two properties that make the failure legible — the reason is kept and
/// reported, and a refusal is retried on the terms the lock check uses rather than failing the release on the first one
/// — and the extraction fails loudly if the block it reads is gone, so this cannot pass by finding nothing.
/// </para>
/// </summary>
public sealed class InstallerSmokeCheckTests
{
    private const string BuildScript = "tools/build-installer.ps1";

    /// <summary>The launch and its two requests, from the guard's paragraph to the first build step after it.</summary>
    private static readonly Regex Launch = new(
        @"# The cross-site guard, proved against the process(?<block>.*?)# 1\. The app:",
        RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>The removal, from the line that starts it to the paragraph on the hand-off that follows it.</summary>
    private static readonly Regex Removal = new(
        @"# Run the copy the install left behind(?<block>.*?)The installed copy hands the removal",
        RegexOptions.Compiled | RegexOptions.Singleline);

    [Fact]
    public void TheRemovalKeepsWhatTheUninstallerSaidAndReportsIt()
    {
        var block = RemovalBlock();

        // Started through the framework, because Start-Process with a redirected error stream hands back a process
        // with no exit code in Windows PowerShell - an empty value that reads as a refusal.
        Assert.Matches(new Regex(@"\$startInfo\.RedirectStandardError = \$true"), block);
        Assert.Matches(new Regex(@"\$removal\.StandardError\.ReadToEnd\(\)"), block);
        Assert.Matches(new Regex(@"\[System\.Diagnostics\.Process\]::Start"), block);

        // The message is the point: an exit code alone is what the first version printed.
        Assert.Matches(new Regex(@"throw ""[^""]*\$cause"), block);
        Assert.Matches(new Regex(@"\$cause\s*=\s*if \(\$said\)"), block);
    }

    /// <summary>
    /// And a refusal is tried again for as long as the lock check above is given, rather than ending a release on the
    /// first one. The stop is not just time: an uninstaller that has already gone must not be started again, so the
    /// retry also asks whether it is still there.
    /// </summary>
    [Fact]
    public void ARefusalIsRetriedOnTheTermsTheLockCheckUses()
    {
        var block = RemovalBlock();

        Assert.Matches(new Regex(@"while \(\$true\)"), block);
        Assert.Matches(new Regex(@"\$retryRemovalUntil = \(Get-Date\)\.AddSeconds\(15\)"), block);
        Assert.Matches(new Regex(@"if \(-not \(Test-Path -LiteralPath \$installedUninstaller\)"), block);
        Assert.Matches(new Regex(@"Start-Sleep -Milliseconds 500"), block);
    }

    /// <summary>
    /// And the uninstaller going away between the check and the start is not a process error. That race is real — the
    /// removal the uninstaller hands off deletes the folder it sits in, and the retry's next attempt can start against
    /// a path that was there a line earlier. The first retry reported it as "The system cannot find the file specified",
    /// which names neither the removal nor its end state; the start must instead treat a missing file as "the removal
    /// has run", and only fail — with its own words — on a start that failed while the file is still there.
    /// </summary>
    [Fact]
    public void AVanishedUninstallerIsNotReportedAsAProcessError()
    {
        var block = RemovalBlock();

        // Un-typed on purpose: PowerShell wraps a failed start in a MethodInvocationException, so a catch for the
        // Win32Exception underneath never runs and the raw "cannot find the file specified" is what a release shows.
        Assert.Matches(new Regex(@"\} catch \{"), block);
        Assert.Matches(
            new Regex(@"\} catch \{[\s\S]*?if \(-not \(Test-Path -LiteralPath \$installedUninstaller\)\) \{ break \}"),
            block);
        Assert.DoesNotMatch(new Regex(@"catch \[System\.ComponentModel\.Win32Exception\]"), block);

        // A message of its own for the start that really failed, rather than the framework's exception on its own.
        Assert.Matches(new Regex(@"throw ""The uninstaller could not be started: \$\(\$_\.Exception\.Message\)"""), block);
    }

    /// <summary>
    /// The packaging check starts the Controller it installed, so the release can prove the guard against the process
    /// people download rather than only against a test host. Two writes to the same route are the whole of it: one with
    /// the headers a browser puts on another site's request, which must be 403, and one with none, as the Stream Deck
    /// sends, which must be 200. Same URL variable and same body variable, so the two differ only in those headers.
    /// </summary>
    [Fact]
    public void ThePackagedControllerRefusesACrossSiteWriteAndAllowsAHeaderlessOne()
    {
        var block = LaunchBlock();

        Assert.Matches(
            new Regex(@"\$foreignWrite = Send-Json \$cueWrite @\{ 'Sec-Fetch-Site' = 'cross-site'; Origin = 'http://attacker\.example' \} \$spin"),
            block);
        Assert.Matches(new Regex(@"\$foreignWrite\.Status -ne 403"), block);

        Assert.Matches(new Regex(@"\$ownWrite = Send-Json \$cueWrite @\{\} \$spin"), block);
        Assert.Matches(new Regex(@"\$ownWrite\.Status -ne 200"), block);

        // The refusal has to say why, or a release that fails here names a status and nothing else.
        Assert.Matches(new Regex(@"\$foreignWrite\.Body -notmatch 'another site'"), block);
    }

    /// <summary>
    /// And the effect is read back after each request. A guard that answers 403 after the route has run would pass a
    /// status-only check while another site's page still moved the dot, which is the whole fault it exists to stop.
    /// </summary>
    [Fact]
    public void TheRefusedWriteIsSeenNotToHaveMovedTheDot()
    {
        var block = LaunchBlock();

        Assert.Equal(2, Regex.Matches(block, @"\$cue = Invoke-RestMethod -Uri \$cueRead").Count);
        Assert.Matches(new Regex(@"The refused cross-site write moved the cue ball anyway"), block);
        Assert.Matches(new Regex(@"The allowed cue-ball write did not move the dot"), block);
    }

    /// <summary>
    /// Both downloads go through that one function. The setup's copy and the exe in the zip come from the same publish,
    /// but the zip is packed and unpacked on the way, and it is a download on its own — a second copy of the launch code
    /// would let one of them drift into checking something else.
    /// </summary>
    [Fact]
    public void BothDownloadsAreStartedThroughTheSameCheck()
    {
        var script = RepositorySources.TextAt(BuildScript);

        Assert.Matches(new Regex(@"function Assert-ControllerServes"), script);
        Assert.Equal(2, Regex.Matches(script, @"Assert-ControllerServes -Exe ").Count);
        Assert.Matches(new Regex(@"Assert-ControllerServes -Exe \$installedApp"), script);
        Assert.Matches(new Regex(@"Assert-ControllerServes -Exe \$portableExe"), script);
    }

    /// <summary>
    /// And the portable download is started the way an operator starts it: unzipped, then run from the folder it came
    /// out of. The exe is looked for before it is started, so a zip that holds something else fails naming what it held
    /// rather than as "the system cannot find the file specified", and the folder it was unpacked into is removed again.
    /// </summary>
    [Fact]
    public void ThePortableZipIsUnpackedAndItsExeStarted()
    {
        var script = RepositorySources.TextAt(BuildScript);

        Assert.Matches(new Regex(@"Expand-Archive -LiteralPath \$portable -DestinationPath \$unpacked"), script);
        Assert.Matches(new Regex(@"\$portableExe = Join-Path \$unpacked 'PoolScoreboard\.Controller\.exe'"), script);

        var written = script.IndexOf("throw \"The portable zip holds no PoolScoreboard.Controller.exe", StringComparison.Ordinal);
        var started = script.IndexOf("Assert-ControllerServes -Exe $portableExe", StringComparison.Ordinal);
        Assert.True(
            written > 0 && started > written,
            $"{BuildScript} starts the exe from the zip without checking what the zip holds first (the check is at " +
            $"{written}, the start at {started}).");

        Assert.Matches(new Regex(@"finally \{\s*Remove-Item -LiteralPath \$unpacked"), script);
    }

    /// <summary>
    /// The launch paragraph, found by the comment that opens it.
    /// </summary>
    private static string LaunchBlock()
    {
        var match = Launch.Match(RepositorySources.TextAt(BuildScript));

        Assert.True(
            match.Success,
            $"{BuildScript} no longer has the cross-site guard paragraph these facts read, so nothing holds the two " +
            "writes the release makes against the installed Controller.");

        return match.Groups["block"].Value;
    }

    /// <summary>
    /// The removal paragraph, found by the comment that opens it. A renamed comment fails here with the script named,
    /// rather than passing over a block that is no longer read.
    /// </summary>
    private static string RemovalBlock()
    {
        var match = Removal.Match(RepositorySources.TextAt(BuildScript));

        Assert.True(
            match.Success,
            $"{BuildScript} no longer has the removal paragraph these facts read, so nothing holds the uninstaller's " +
            "reason or its retry.");

        return match.Groups["block"].Value;
    }
}
