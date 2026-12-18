using System.IO;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Every GitHub action the workflows run is pinned to a full commit SHA, with the release that SHA came from beside
/// it. A moving tag such as <c>actions/checkout@v4</c> lets whoever owns the action change what runs in this
/// repository's jobs without a commit here — and <c>release.yml</c> runs with <c>contents: write</c>, so the release
/// and its tag are at stake. The guard reads every workflow under <c>.github/workflows</c> rather than the three that
/// exist today, so a fourth workflow is covered the day it is added.
/// </summary>
public sealed class ActionPinTests
{
    private const string Workflows = ".github/workflows";

    /// <summary>One <c>uses:</c> line: the action reference and whatever follows it on the line.</summary>
    private static readonly Regex UsesLine = new(
        @"^[ \t]*-?[ \t]*uses:[ \t]*(?<value>\S+)(?<rest>[^\r\n]*)$",
        RegexOptions.Compiled);

    /// <summary>A full commit SHA, not a tag, a branch or a shortened hash.</summary>
    private static readonly Regex Pinned = new(
        @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+@[0-9a-f]{40}$",
        RegexOptions.Compiled);

    /// <summary>The release the pin came from, written as a comment on the same line: <c># v4.4.0</c>.</summary>
    private static readonly Regex VersionComment = new(
        @"^[ \t]*#[ \t]*v[0-9][0-9A-Za-z.\-]*[ \t]*$",
        RegexOptions.Compiled);

    [Fact]
    public void EveryActionInEveryWorkflowIsPinnedToAFullCommitSha()
    {
        var uses = UsesInWorkflows();

        // A guard that found no workflows or no uses would pass over nothing; say so instead of going quiet.
        Assert.NotEmpty(WorkflowFiles());
        Assert.NotEmpty(uses);

        var offenders = uses
            .Where(use => !Pinned.IsMatch(use.Value))
            .Select(use => $"{use.File} line {use.Line}: {use.Value}")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "these actions are not pinned to a full commit SHA, so a moved tag or branch could change what runs: " +
            string.Join("; ", offenders));
    }

    [Fact]
    public void EveryPinNamesTheReleaseItsShaCameFrom()
    {
        var uses = UsesInWorkflows();
        Assert.NotEmpty(uses);

        var offenders = uses
            .Where(use => !VersionComment.IsMatch(use.Comment))
            .Select(use => $"{use.File} line {use.Line}: {use.Value}")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "these pins do not name the release their SHA came from, so nobody can tell what to review or update: " +
            string.Join("; ", offenders));
    }

    private static string[] WorkflowFiles() =>
        Directory.GetFiles(Path.Combine(RepositorySources.Root, Workflows), "*.y*ml")
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

    private static (string File, int Line, string Value, string Comment)[] UsesInWorkflows()
    {
        var uses = new List<(string File, int Line, string Value, string Comment)>();

        foreach (var path in WorkflowFiles())
        {
            var file = RepositorySources.Relative(path);
            var lineNumber = 0;

            foreach (var line in File.ReadAllLines(path))
            {
                lineNumber++;
                var match = UsesLine.Match(line);
                if (match.Success)
                    uses.Add((file, lineNumber, match.Groups["value"].Value, match.Groups["rest"].Value));
            }
        }

        return uses.ToArray();
    }
}
