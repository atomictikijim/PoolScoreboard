using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// <c>tools/check-handle-climb.ps1</c> is the one part of the stress loop that decides something, and it decided wrongly
/// once already: a pattern that skipped the growth bracket matched nothing, read every count as zero and passed. It is
/// also where the rule changed from comparing single attempts to comparing the loop's two halves, and the evidence for
/// that change is two real eight-attempt runs. So the script is run here the way the workflow runs it — one attempt at a
/// time, against a state file it accumulates in, with the summary the harness writes — and asked for the verdict each
/// attempt earns.
/// <para>
/// The runs are the runner's own: 750, 762, 758, 824, 746, 753, 764 and 753 handles, whose fourth attempt is sixty-six
/// above the one before it and belongs to no caller. Under the halves rule that spike is invisible and a drift of fourteen a
/// run is not, which is the trade these facts hold in place from both sides.
/// </para>
/// </summary>
public sealed class ClimbCheckTests : IDisposable
{
    /// <summary>The job's own attempt count, so a verdict is asked for at the length the workflow asks for it.</summary>
    private const int Attempts = 8;

    /// <summary>What the shutdown gave back in the dispatches measured, so the generated summary's exit count is the
    /// last turn's less that — the difference the check must not be reading.</summary>
    private const int ShutdownRelease = 31;

    /// <summary>The first verification run's ends, in order: the attempt carrying the +66 sits at index 3.</summary>
    private static readonly int[] MeasuredRun = [750, 762, 758, 824, 746, 753, 764, 753];

    /// <summary>Its GDI counts, which swing from 12 objects to 30 inside one run: the noise a tolerance has to clear.</summary>
    private static readonly int[] MeasuredGdi = [18, 28, 12, 18, 26, 12, 12, 26];

    /// <summary>The confirmation run, whose halves are further apart than the measured run's.</summary>
    private static readonly int[] ConfirmationRun = [747, 758, 764, 753, 754, 763, 772, 772];

    private static readonly int[] ConfirmationGdi = [16, 18, 26, 18, 12, 16, 12, 30];

    private static readonly string Script = Path.Combine(RepositorySources.Root, "tools", "check-handle-climb.ps1");

    /// <summary>
    /// The sequence loop, written out for one PowerShell process. The script keeps nothing between attempts but the state
    /// file it is handed, so running eight of them here is running the job's eight steps; a process per attempt is what
    /// this avoids, because a PowerShell start costs about a second and turned these facts into half a minute.
    /// </summary>
    private const string Sequence = """
        param(
            [Parameter(Mandatory)][string]$Script,
            [Parameter(Mandatory)][string]$State,
            [Parameter(Mandatory)][string]$Folder,
            [Parameter(Mandatory)][int]$Attempts
        )

        for ($n = 1; $n -le $Attempts; $n++) {
            $summary = Join-Path $Folder "summary-$n.md"
            $verdict = Join-Path $Folder "verdict-$n.txt"

            & $Script -Attempt $n -Attempts $Attempts -SummaryFile $summary -StateFile $State -VerdictFile $verdict *> $null
            $code = $LASTEXITCODE
            $text = if (Test-Path $verdict) { (Get-Content $verdict -Raw).Trim() } else { '<none>' }

            Write-Output "$n|$code|$text"
        }
        """;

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
    /// The run that forced the rule to change: its fourth attempt ends sixty-six handles above the third, the per-caller
    /// rows say nothing holds it, and the check must not turn that into a failure — the spike moves a median by nothing.
    /// </summary>
    [Fact]
    public void TheRunsSixtySixHandleAttemptPassesAndItsHalvesAreSevenApart()
    {
        var outcomes = Replay(MeasuredRun, MeasuredGdi);

        // Seven attempts carry no verdict at all: a half of four needs all eight of the job's attempts.
        for (var attempt = 1; attempt <= 7; attempt++)
        {
            Assert.True(
                outcomes[attempt - 1].Verdict.StartsWith($"no verdict yet: attempt {attempt} of {Attempts} at ", StringComparison.Ordinal),
                $"attempt {attempt} of a run with no verdict yet should say so and name its own count, and it says: {outcomes[attempt - 1].Verdict}");
            Assert.Contains("on its last turn", outcomes[attempt - 1].Verdict, StringComparison.Ordinal);
        }

        Assert.Equal(0, outcomes[Attempts - 1].ExitCode);
        Assert.StartsWith("no climb: last turn handles", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);

        // The numbers themselves, not just the absence of a complaint: the +66 sits in the first half here, so the medians
        // are 760 and 753 — seven apart where the check allows thirty-two.
        Assert.Contains("handles 760 and 753", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// The second run, whose halves are twelve apart rather than seven: still inside the tolerance, which is what makes
    /// fifty-six a number taken from the runner rather than a guess below its noise.
    /// </summary>
    [Fact]
    public void TheConfirmationRunsHalvesAreTwelveApartAndStillPass()
    {
        var outcomes = Replay(ConfirmationRun, ConfirmationGdi);

        // Twelve apart, and still inside the thirty-two the check allows.
        Assert.Equal(0, outcomes[Attempts - 1].ExitCode);
        Assert.StartsWith("no climb: last turn handles", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
        Assert.Contains("handles 755.5 and 767.5", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// What the old rule could not see, at the size that is still worth seeing: fourteen handles a run moves the medians
    /// fifty-six apart, which is the tolerance exactly, and the check fails on the eighth attempt naming both numbers. A
    /// drift of twelve is deliberate here rather than an oversight: it now climbs under the line, because the runner's own
    /// no-drift loops move the halves that far (see the fact below) - the noise is too wide to separate twelve from it.
    /// </summary>
    [Fact]
    public void ADriftOfFourteenARunIsCaughtOnTheEighth()
    {
        var outcomes = Replay(
            [.. Enumerable.Range(0, Attempts).Select(index => 900 + (14 * index))],
            [.. Enumerable.Repeat(14, Attempts)]);

        // Nothing is judged before the last attempt, which is where the two complete halves exist.
        Assert.StartsWith("no verdict yet:", outcomes[6].Verdict, StringComparison.Ordinal);

        Assert.Equal(1, outcomes[7].ExitCode);
        Assert.Contains("56 above the 56 allowed", outcomes[7].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the reading that says the old 32 was a coin toss: 46427612534's own last-turn counts, two of which are the
    /// excursions that dispatch carried (638 and 707 against a pack around 790). Reordered so the excursions fall in the
    /// first half, the medians are 51 apart with nothing climbing at all - a red dispatch on a green suite at 32, which is
    /// the false alarm fifty-six is for.
    /// </summary>
    [Fact]
    public void ALoopsOwnExcursionsLandInsideFiftySix()
    {
        var outcomes = Replay([638, 707, 780, 786, 783, 795, 797, 794], [.. Enumerable.Repeat(16, Attempts)]);

        Assert.Equal(0, outcomes[Attempts - 1].ExitCode);
        Assert.StartsWith("no climb: last turn handles", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
        Assert.Contains("handles 743.5 and 794.5", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// GDI objects are compared the same way, at sixteen rather than thirty-two: a run leaking four objects a time reaches
    /// its eighth attempt with the halves' medians sixteen apart, which is the tolerance exactly.
    /// </summary>
    [Fact]
    public void ADriftInGdiObjectsIsCaughtOnTheEighth()
    {
        var outcomes = Replay(
            [.. Enumerable.Repeat(750, Attempts)],
            [.. Enumerable.Range(0, Attempts).Select(index => 12 + (4 * index))]);

        Assert.Equal(1, outcomes[7].ExitCode);
        Assert.Contains("16 above the 16 allowed", outcomes[7].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the other side of it, which is why the tolerance moved: the runner's own GDI readings span 12 objects to 30, and
    /// a half of four drawn from that swings far enough that the old 8 tripped a loop with nothing climbing in it. Every
    /// count here is one a dispatch produced; only the order is the arrangement that gives the gap, which is 8 at medians
    /// of 14 and 22.
    /// </summary>
    [Fact]
    public void ANoiseLevelGdiGapThatTrippedEightPassesAtSixteen()
    {
        var outcomes = Replay(
            [.. Enumerable.Repeat(750, Attempts)],
            [12, 16, 12, 16, 18, 26, 26, 18]);

        Assert.Equal(0, outcomes[Attempts - 1].ExitCode);
        Assert.StartsWith("no climb: last turn handles", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
        Assert.Contains("GDI objects 14 and 22", outcomes[Attempts - 1].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// The handles row carries the run's thread count now, and a count beside the numbers it is compared with is a shape
    /// change in the row the parse was written against: this one read a readable GDI count as unreadable the first time,
    /// because the pattern's <c>\S+</c> swallowed the comma before the thread count. So the row the harness really writes
    /// is what these facts feed it, threads and all.
    /// </summary>
    [Fact]
    public void TheRowWithItsThreadCountIsStillReadForTheNumbers()
    {
        var outcomes = Replay([.. Enumerable.Repeat(750, Attempts)], [.. Enumerable.Repeat(14, Attempts)]);

        Assert.DoesNotContain("unreadable", outcomes[^1].Verdict, StringComparison.Ordinal);
        Assert.Contains("GDI objects 14 and 14", outcomes[^1].Verdict, StringComparison.Ordinal);
        Assert.Contains("33 threads at the end", outcomes[^1].Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// And the three ways an attempt can arrive without a number worth comparing. Each is reported rather than read as
    /// zero: a missing file, a summary whose handles row is gone, and a row in a shape this does not parse — the fault
    /// that passed a real run silently the first time it was written.
    /// </summary>
    [Fact]
    public void AnAttemptWithNoReadableCountIsReportedRatherThanCompared()
    {
        Directory.CreateDirectory(_folder);

        // A path the job named and the attempt never wrote, which is the shape of the fault CI would see: the step still
        // passes the file, the harness just did not leave one.
        var missing = Run(Path.Combine(_folder, "never-written.md"), Path.Combine(_folder, "missing.json"));
        Assert.Equal(2, missing.ExitCode);
        Assert.StartsWith("not compared: attempt 1 left no queue summary", missing.Verdict, StringComparison.Ordinal);

        // A file with the exit counts and no last-turn reading: what an older build's harness leaves, and the reason the
        // check must say so rather than fall back to the count it no longer trusts.
        var stale = Path.Combine(_folder, "stale.md");
        File.WriteAllText(
            stale,
            string.Join(
                Environment.NewLine,
                "wpf test thread: 165 calls from 54 callers, 110 idle checks (0 excused)",
                "  handles 418 -> 750 (+332), GDI objects 0 -> 14, threads 12 -> 34",
                string.Empty));

        var noLastTurn = Run(stale, Path.Combine(_folder, "stale.json"));
        Assert.Equal(2, noLastTurn.ExitCode);
        Assert.StartsWith("not compared: attempt 1's summary has no last-turn reading", noLastTurn.Verdict, StringComparison.Ordinal);

        // A run that finished no turn says so in the line itself, which is not a count of zero and must not be compared as
        // one: zero would sit under every tolerance there is.
        var notTaken = Path.Combine(_folder, "not-taken.md");
        File.WriteAllText(
            notTaken,
            string.Join(
                Environment.NewLine,
                "wpf test thread: 0 calls from 0 callers, 0 idle checks (0 excused)",
                "  before shutdown: not taken, because no turn finished in this run",
                string.Empty));

        var none = Run(notTaken, Path.Combine(_folder, "not-taken.json"));
        Assert.Equal(2, none.ExitCode);
        Assert.StartsWith(
            "not compared: attempt 1's last-turn reading was not taken, because no turn finished",
            none.Verdict,
            StringComparison.Ordinal);

        // The shape a pattern can half-read: the line without its growth bracket, which the first version of this check
        // read as zero counts and passed.
        var odd = Path.Combine(_folder, "odd.md");
        File.WriteAllText(odd, "  before shutdown: handles 750" + Environment.NewLine);

        var unreadable = Run(odd, Path.Combine(_folder, "odd.json"));
        Assert.Equal(2, unreadable.ExitCode);
        Assert.StartsWith("not compared: attempt 1's last-turn row is not a shape this reads", unreadable.Verdict, StringComparison.Ordinal);

        // And a loop too short to split into halves says so on its last attempt instead of passing as "no climb".
        var short_ = Path.Combine(_folder, "short.md");
        File.WriteAllText(
            short_,
            string.Join(
                Environment.NewLine,
                "wpf test thread: 80 calls from 20 callers, 50 idle checks (0 excused)",
                "  before shutdown: handles 700 (+290), GDI objects 14, threads 30",
                string.Empty));

        var tooShort = Run(short_, Path.Combine(_folder, "short.json"), attempt: 4, attempts: 4);
        Assert.Equal(0, tooShort.ExitCode);
        Assert.StartsWith("no verdict: 4 attempts is short of the 8 this comparison needs", tooShort.Verdict, StringComparison.Ordinal);
    }

    /// <summary>
    /// Runs the whole loop the workflow runs — one attempt at a time against one state file — and collects each attempt's
    /// verdict. The attempts are fed the three lines the harness's file really holds, so the script is given the shape it
    /// reads in CI rather than one built to fit it.
    /// </summary>
    private IReadOnlyList<Outcome> Replay(int[] handles, int[] gdi)
    {
        Directory.CreateDirectory(_folder);

        var state = Path.Combine(_folder, $"state-{Guid.NewGuid():N}.json");
        var driver = WriteDriver(Sequence, "replay");

        for (var index = 0; index < handles.Length; index++)
        {
            File.WriteAllText(
                Path.Combine(_folder, $"summary-{index + 1}.md"),
                string.Join(
                    Environment.NewLine,
                    "wpf test thread: 165 calls from 54 callers, 110 idle checks (0 excused while later work held the thread)",
                    "  slowest wait 0.60s of 20s (stall) and 120s (turn); slowest work 2.31s of 30s (window budget)",
                    // The exit counts differ from the last turn's on purpose: they are the noisier reading this check stopped
                    // comparing, so a summary that carried them in the last-turn line would pass for the wrong reason.
                    $"  handles 418 -> {handles[index] - ShutdownRelease} ({Delta(handles[index] - ShutdownRelease - 418)}), GDI objects 0 -> {gdi[index]}, threads 12 -> 34",
                    $"  mid-run at call 100: handles {handles[index] - 40} ({Delta(handles[index] - 458)}), GDI objects {gdi[index]}, threads 33",
                    $"  before shutdown: handles {handles[index]} ({Delta(handles[index] - 418)}), GDI objects {gdi[index]}, threads 33",
                    string.Empty));
        }

        var (_, output) = PowerShell(
            $"-File \"{driver}\" -Script \"{Script}\" -State \"{state}\" -Folder \"{_folder}\" -Attempts {Attempts}");

        var outcomes = new List<Outcome>(handles.Length);

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // The attempt lines are the ones this wrote; anything else in the stream is the script's own narration.
            var fields = Regex.Match(line, @"^(?<attempt>\d+)\|(?<code>-?\d+)\|(?<verdict>.*)$");

            if (!fields.Success)
                continue;

            var verdict = fields.Groups["verdict"].Value;

            Assert.NotEqual("<none>", verdict);
            outcomes.Add(new Outcome(int.Parse(fields.Groups["code"].Value, CultureInfo.InvariantCulture), verdict));
        }

        Assert.Equal(handles.Length, outcomes.Count);
        return outcomes;
    }

    /// <summary>
    /// One attempt on its own, for the cases where there is nothing to accumulate: the verdict a single broken summary
    /// earns. The attempt number is 1 because these cases are about a file, not about a place in the loop.
    /// </summary>
    private Outcome Run(string summary, string state, int attempt = 1, int attempts = Attempts)
    {
        var verdict = Path.Combine(Path.GetDirectoryName(state)!, $"verdict-{Guid.NewGuid():N}.txt");

        var arguments = string.Join(
            " ",
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass",
            $"-File \"{Script}\"",
            $"-Attempt {attempt}",
            $"-Attempts {attempts}",
            $"-SummaryFile \"{summary}\"",
            $"-StateFile \"{state}\"",
            $"-VerdictFile \"{verdict}\"");

        var (exitCode, output) = PowerShell(arguments);
        var text = File.Exists(verdict) ? File.ReadAllText(verdict).Trim() : string.Empty;

        Assert.True(
            text.Length > 0,
            $"the check wrote no verdict for a summary at {summary}, and said: {output}");

        return new Outcome(exitCode, text);
    }

    private string WriteDriver(string content, string name)
    {
        var path = Path.Combine(_folder, $"{name}-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// The script's exit code and everything it printed. Both come back from the call that made them: a static holding the
    /// last one would be shared by every fact in this class, and two facts asking at once would read each other's answer.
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

    private static string Delta(int value) =>
        value > 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One attempt's verdict: the exit code the job decides on, and the line the page shows.</summary>
    private sealed record Outcome(int ExitCode, string Verdict);
}
