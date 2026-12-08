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
