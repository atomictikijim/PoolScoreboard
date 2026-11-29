using System.IO;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Core.Tests;

/// <summary>
/// Where the app keeps its files, and which of the two folders wins. Both are handed to the rule rather than set on
/// the process: the suite runs its classes in parallel, so a test that exported <c>APPDATA</c> would move the folder
/// under every other test that built a store in the same second. What the live <see cref="AppDataFolder.Root" /> reads
/// from the environment is proved end to end by the packaging check, which lists the operator's own folder around the
/// launch and fails if it changed.
/// </summary>
public sealed class AppDataFolderTests
{
    [Fact]
    public void AnAppDataTheProcessWasStartedWithWins() =>
        Assert.Equal(
            Path.Combine(@"C:\started\with", "PoolScoreboard"),
            AppDataFolder.RootFor(@"C:\started\with", @"C:\shell\roaming"));

    [Fact]
    public void WithoutOneTheShellsRoamingFolderIsUsed() =>
        Assert.Equal(
            Path.Combine(@"C:\shell\roaming", "PoolScoreboard"),
            AppDataFolder.RootFor(null, @"C:\shell\roaming"));

    /// <summary>An empty variable is a cleared one, not a folder with no name: it falls back like an absent one.</summary>
    [Fact]
    public void AnEmptyAppDataIsNotAFolder() =>
        Assert.Equal(
            Path.Combine(@"C:\shell\roaming", "PoolScoreboard"),
            AppDataFolder.RootFor(string.Empty, @"C:\shell\roaming"));
}
