using System.IO;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A real <see cref="GameViewModel" /> for a LOOK window built in a test, with its roster, history and presets pointed
/// at one folder under the temp directory instead of the operator's <c>%AppData%</c>.
/// <para>
/// Nothing cleans that folder up because nothing makes it: the view model is built with no <c>persist</c> callback, so
/// the three stores only read, and a fresh path costs a <see cref="Guid" /> rather than a directory. A delete branch
/// here would be code no test can reach; a test that needs a writer can have one, and the cleanup with it.
/// </para>
/// </summary>
internal static class ThrowawayLookViewModel
{
    /// <summary>A view model whose stores are all in a folder of their own.</summary>
    internal static GameViewModel Create()
    {
        var root = Path.Combine(Path.GetTempPath(), "poolscoreboard-look-tests", Guid.NewGuid().ToString("n"));

        return new GameViewModel(
            new GameManager(),
            persist: null,
            overlaySession: null,
            new PlayerRosterStore(root),
            dispatcher: null,
            owner: null,
            new MatchHistoryStore(root),
            clock: null,
            new SetupPresetStore(root));
    }
}
