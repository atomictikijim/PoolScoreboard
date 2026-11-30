using System.IO;
using System.Text.RegularExpressions;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The operator's own <c>%APPDATA%\PoolScoreboard</c> is the one folder this project must never touch from a test: it
/// holds their saved players, presets, match history and icons, and a run that wrote into it would be indistinguishable
/// from the operator using the app. Until now that was held only by every store being handed a temp root — a
/// convention, not a check — so one new store with a default root and one fact that forgot to inject it would have
/// written there.
/// <para>
/// Two halves, as with the exit hook: the redirect that moves the default root is asked at runtime, and the one bypass it
/// cannot cover — asking the shell for the folder directly, which is exactly what <see cref="AppDataFolder" /> exists to
/// avoid — is banned by reading the sources.
/// </para>
/// </summary>
public sealed class OperatorDataGuardTests
{
    [Fact]
    public void TestsCannotResolveTheOperatorsOwnFolder()
    {
        var root = AppDataFolder.Root;

        Assert.False(
            string.Equals(root, TestAppData.OperatorFolder, StringComparison.OrdinalIgnoreCase),
            $"the app's data root resolves to the operator's own folder, {TestAppData.OperatorFolder}, so a store built without a folder of its own would write there during a test run");

        Assert.StartsWith(TestAppData.ThrowawayFolder, root, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OnlyTheRedirectAsksTheShellForTheOperatorsFolder()
    {
        var offenders = RepositorySources
            .Files("PoolScoreboard.Controller.Tests", "*.cs")
            .Where(file => !string.Equals(Path.GetFileName(file), "TestAppData.cs", StringComparison.Ordinal))
            .Where(file => Regex.IsMatch(RepositorySources.Text(file), @"Environment\.GetFolderPath\s*\("))
            .Select(RepositorySources.Relative)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"these test sources ask the shell for a folder directly, which ignores the redirect and can reach the operator's own %APPDATA%: {string.Join(", ", offenders)}");
    }
}
