using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A release's notes used to be a paragraph typed into <c>.github/workflows/release.yml</c> while <c>PROGRESS.md</c>
/// held an entry about the same change, and the two were kept together by whoever remembered: the 0.53.54 page's
/// "what is new" was written for the page and said things the log does not. <c>tools/changelog-notes.ps1</c> now
/// reads the entry out of the log and the workflow publishes that, so the page is the entry.
/// <para>
/// An entry earns a version by ending with it, and that is the rule these facts hold rather than a tidier-sounding
/// "mentions": an entry's prose names the versions it builds on (0.53.47's names the 0.53.46 change it reverts), one
/// entry's last line is a version of something else, and the entries before 0.53.39 put their own number in the
/// middle of a sentence. So the facts below ask the script for the version <c>Directory.Build.props</c> stamps — the
/// one the next tag must equal — against the real log, and for the two refusals (no entry, two entries) against a
/// log written to say so.
/// </para>
/// </summary>
public sealed class ReleaseNotesTests : IDisposable
{
    private const string Workflow = ".github/workflows/release.yml";
    private const string Changelog = "PROGRESS.md";
    private const string Props = "Directory.Build.props";

    private static readonly string Script = Path.Combine(RepositorySources.Root, "tools", "changelog-notes.ps1");

    private const string ContinuousIntegration = ".github/workflows/ci.yml";

    private const string PrePushHook = ".githooks/pre-push";

    private static readonly Regex Stamped = new(@"<VersionPrefix>(?<version>\d+\.\d+\.\d+)</VersionPrefix>");

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "PoolScoreboard-tests",
        Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// The version about to be released has an entry, and the notes are that entry — whole, heading and all. The entry
    /// is read here from the file by the same convention rather than asked of the script, so the two readings have to
    /// agree: a rule the script quietly loosened would return some other entry and fail here.
    /// <para>
    /// No version is handed to the script, which is how ci.yml asks: it has only the props file to go on, and that is
    /// the number a push stamps and the next tag must equal.
    /// </para>
    /// </summary>
    [Fact]
    public void TheReleaseNotesAreTheChangelogEntryForTheVersionBeingReleased()
    {
        var log = RepositorySources.TextAt(Changelog);
        var version = VersionBeingReleased();

        var (exitCode, output, notes) = Run(version: null, log);

        Assert.True(
            exitCode == 0,
            $"{version} is the version {Props} stamps and the next tag must equal, so it needs an entry that ends with " +
            $"it; tools/changelog-notes.ps1 instead said: {output}");

        Assert.Equal(EntryFor(log, version), Normalise(notes));
        Assert.StartsWith("### ", notes, StringComparison.Ordinal);

        // A page, not the entry: the entry's own paragraphs are what the comparison above leaves behind, and a cut
        // that stopped nowhere would have returned all of them.
        Assert.True(
            Normalise(notes).Split('\n').Length < log.Split('\n').Length,
            "the page holds more than the entry it came from.");
    }

    /// <summary>
    /// The rule itself, on a log written to have both sides of it: the entry whose last line ends with the number is
    /// the one, an entry that only names it in prose is not, and an entry whose prose names an older version still
    /// comes back with that sentence intact — the notes are the entry, not a cleaned-up version of it.
    /// </summary>
    [Fact]
    public void TheEntryThatEndsWithTheVersionIsTheOneTakenAndProseIsNotMistakenForIt()
    {
        var log = string.Join(
            Environment.NewLine,
            "# Progress",
            string.Empty,
            "## Change Log",
            string.Empty,
            "### 2026-12-08 - The newest",
            string.Empty,
            "- Undoes 0.9.33, which is named here on purpose: an entry's prose names the versions it builds on.",
            "- Says so in its last line. 0.9.34.",
            string.Empty,
            string.Empty,
            "### 2026-12-01 - Names the version and is not it",
            string.Empty,
            "- The entry above is about 0.9.34, and this one only names it in a sentence. No version bump.",
            string.Empty,
            string.Empty,
            "### 2026-11-30 - The one before",
            string.Empty,
            "- A change. 0.9.33.",
            string.Empty);

        var (exitCode, output, notes) = Run("0.9.34", log);

        Assert.True(exitCode == 0, $"the entry ending with 0.9.34 was not found, and the script said: {output}");
        Assert.Equal(
            Normalise(
                string.Join(
                    Environment.NewLine,
                    "### 2026-12-08 - The newest",
                    string.Empty,
                    "- Undoes 0.9.33, which is named here on purpose: an entry's prose names the versions it builds on.")),
            Normalise(notes));
    }

    /// <summary>
    /// A version nothing claims, and a number two entries both claim. Both are refused naming what is wrong: a tag
    /// whose entry is missing, or a log with one entry pasted in twice, is a page to fail on rather than one to guess
    /// at, and the release job asks at the top so the failure costs a minute instead of the ten the pack takes.
    /// </summary>
    [Fact]
    public void AVersionWithNoEntryAndANumberTwoEntriesClaimAreRefused()
    {
        var log = string.Join(
            Environment.NewLine,
            "## Change Log",
            string.Empty,
            "### 2026-12-08 - One",
            string.Empty,
            "- A change. 0.8.2.",
            string.Empty,
            string.Empty,
            "### 2026-12-07 - Two, claiming the same version",
            string.Empty,
            "- Another change, pasted twice below. 0.8.2.",
            string.Empty);

        var (missingCode, missingOutput, missingNotes) = Run("0.8.1", log);
        Assert.Equal(1, missingCode);
        Assert.Contains("no Change Log entry for 0.8.1", missingOutput, StringComparison.Ordinal);
        Assert.Equal(string.Empty, missingNotes);

        var (twiceCode, twiceOutput, twiceNotes) = Run("0.8.2", log);
        Assert.Equal(1, twiceCode);
        Assert.Contains("2 Change Log entries that end with 0.8.2", twiceOutput, StringComparison.Ordinal);
        Assert.Equal(string.Empty, twiceNotes);
    }

    /// <summary>
    /// And the workflow publishes that file rather than composing notes of its own: both ways of finishing a release —
    /// the first creation and the re-run of a failed one — hand <c>gh</c> the file the script wrote, so a hand-typed
    /// paragraph cannot come back in place of the changelog.
    /// </summary>
    [Fact]
    public void TheWorkflowPublishesThatFileAndNotNotesOfItsOwn()
    {
        var workflow = RepositorySources.TextAt(Workflow);

        Assert.Matches(
            new Regex(@"tools/changelog-notes\.ps1\s+-Version\s+\$version\s+-OutFile\s+\$notes"),
            workflow);

        // The create step reads the file the step above wrote, rather than one of its own.
        Assert.Contains("Get-Content -LiteralPath $env:NOTES", workflow, StringComparison.Ordinal);

        // One for the first release, one for the re-run.
        Assert.Matches(new Regex(@"--notes-file\s+\$body"), workflow);
        Assert.Equal(2, Regex.Matches(workflow, @"--notes-file\s+\$body").Count);

        // And no inline notes at all: `--notes` with its own argument is the paragraph this replaced.
        Assert.DoesNotMatch(new Regex(@"--notes\s+\S"), workflow);

        // The page still says where to report a problem, with the address taken from the run's own repository.
        Assert.Contains("Found a problem?", workflow, StringComparison.Ordinal);
        Assert.Contains("$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY/issues", workflow, StringComparison.Ordinal);
    }

    /// <summary>
    /// The page also carries GitHub's own notes now: the entry says what changed and why, and the generated list says
    /// which commits carried it, without either being typed a second time. The API prepends the body it is handed to the
    /// notes it generates, so one call gives both — but only <c>gh release create</c> takes the flag. The count is what
    /// this holds: a second <c>--generate-notes</c> added to the re-run's <c>gh release edit</c> would be an unknown
    /// option that fails the run after everything else had succeeded.
    /// </summary>
    [Fact]
    public void ThePageAlsoCarriesGitHubsOwnNotes()
    {
        var workflow = RepositorySources.TextAt(Workflow);

        // Every gh release call in the file, read as calls rather than as text, so the two comments that name the flag
        // are not counted as two more of it. The line ends where the line ends rather than at an anchored `$`: a
        // Windows checkout has the `\r` still in front of its `\n`, and .NET's multiline `$` matches only before a
        // `\n`, so an anchored pattern finds nothing at all on the runner and every call becomes zero calls.
        var calls = Regex.Matches(workflow, @"(?m)^[ \t]*gh release (?:create|edit)[^\r\n]*")
            .Select(match => match.Value.Trim())
            .ToArray();

        Assert.True(
            calls.Length == 2,
            $"{Workflow} has {calls.Length} gh release call(s) rather than the two the first release and a re-run take, so this guard cannot see which notes the page is published with: {string.Join(" | ", calls)}");

        var generating = calls.Where(call => call.Contains("--generate-notes", StringComparison.Ordinal)).ToArray();
        var create = Assert.Single(generating);

        Assert.StartsWith("gh release create", create, StringComparison.Ordinal);

        // Beside the changelog file, not instead of it: the generated list is an addition to the entry, and a create
        // call that asked for notes of its own would be the hand-written page this replaced.
        Assert.Contains("--notes-file $body", create, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the ordinary CI job runs the same check on every push, handing it no version: the push that bumps
    /// <c>Directory.Build.props</c> is where a missing entry costs a second rather than a tag's ten minutes, and a number
    /// typed into that workflow would be a second version to keep in step.
    /// </summary>
    [Fact]
    public void TheCiJobRunsTheSameCheckOnEveryPush()
    {
        var ci = RepositorySources.TextAt(ContinuousIntegration);

        Assert.Contains("tools/changelog-notes.ps1", ci, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"changelog-notes\.ps1[^\r\n]*-Version"), ci);
    }

    /// <summary>
    /// And the hook that decides whether a push leaves this machine asks it too, ahead of the Release build it already
    /// runs: the CI job's copy of this check only ever judges a push that has already left, so the bump is caught here
    /// first. No version again — the hook has the same props file to read — and the page goes to a temp file, so a push
    /// prints one line rather than the whole of it.
    /// </summary>
    [Fact]
    public void ThePrePushHookAsksTheSameQuestionBeforeItBuilds()
    {
        var hook = RepositorySources.TextAt(PrePushHook);

        Assert.Contains("tools/changelog-notes.ps1", hook, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"changelog-notes\.ps1[^\r\n]*-Version"), hook);
        Assert.Matches(new Regex(@"changelog-notes\.ps1[^\r\n]*-OutFile"), hook);

        var check = hook.IndexOf("tools/changelog-notes.ps1", StringComparison.Ordinal);
        var build = hook.IndexOf("dotnet build", StringComparison.Ordinal);

        Assert.True(
            build > check,
            $"{PrePushHook} asks for the Change Log entry before it builds, so a missing one costs a second " +
            "instead of a build.");
    }

    /// <summary>
    /// Runs the script the way the jobs do — the version, the log, and the file the notes go to — and hands back the
    /// exit code, what it said, and whatever it wrote. A null version is the CI job's run, which leaves the script to
    /// read <c>VersionPrefix</c>.
    /// </summary>
    private (int ExitCode, string Output, string Notes) Run(string? version, string log)
    {
        Directory.CreateDirectory(_folder);

        var progress = Path.Combine(_folder, $"PROGRESS-{Guid.NewGuid():N}.md");
        var notes = Path.Combine(_folder, $"notes-{Guid.NewGuid():N}.md");
        File.WriteAllText(progress, log, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var arguments = string.Join(
            " ",
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass",
            $"-File \"{Script}\"",
            version is null ? string.Empty : $"-Version {version}",
            $"-ProgressPath \"{progress}\"",
            $"-OutFile \"{notes}\"");

        var (exitCode, output) = PowerShell(arguments);

        return (exitCode, output, File.Exists(notes) ? File.ReadAllText(notes) : string.Empty);
    }

    /// <summary>
    /// What the page should say for a version, read here rather than asked of the script: the entry whose last non-blank
    /// line ends with the number, cut to its headline and first paragraph — everything up to the first blank line or the
    /// next bullet, because the log writes its bullets both ways.
    /// </summary>
    private static string EntryFor(string log, string version)
    {
        var normalised = Normalise(log);
        var section = normalised[normalised.IndexOf("## Change Log", StringComparison.Ordinal)..];
        var entries = Regex.Split(section, @"^### ", RegexOptions.Multiline).Skip(1);

        var entry = Assert.Single(entries.Where(candidate => Regex.IsMatch(
            candidate.Split('\n').Last(line => line.Trim().Length > 0),
            @"(?<![0-9.])" + Regex.Escape(version) + @"\.?\s*$"))).Split('\n');

        var kept = new List<string> { "### " + entry[0] };
        var inParagraph = false;

        foreach (var line in entry.Skip(1))
        {
            if (line.Trim().Length == 0)
            {
                if (inParagraph)
                    break;

                // One blank line between the headline and its paragraph, which is how the log writes it.
                if (kept.Count == 1)
                    kept.Add(string.Empty);

                continue;
            }

            if (inParagraph && Regex.IsMatch(line, @"^\s*(?:[-*]|\d+\.)\s"))
                break;

            inParagraph = true;
            kept.Add(line);
        }

        return string.Join("\n", kept);
    }

    private static string VersionBeingReleased()
    {
        var match = Stamped.Match(RepositorySources.TextAt(Props));

        Assert.True(
            match.Success,
            $"{Props} no longer stamps a <VersionPrefix>, so this guard cannot tell which entry the next tag publishes.");

        return match.Groups["version"].Value;
    }

    /// <summary>Line endings and the file's trailing newline are not what these facts compare.</summary>
    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();

    /// <summary>
    /// The script's exit code and everything it printed. Both come back from the call that made them: a static holding
    /// the last one would be shared by every fact in this class, and two facts asking at once would read each other's
    /// answer.
    /// </summary>
    private static (int ExitCode, string Output) PowerShell(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;

        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output);
    }
}
