using System.IO;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A real <see cref="GameViewModel" /> for a LOOK window built in a test, with its roster, history and presets all in
/// one freshly made folder under the temp directory — the real stores read and write the operator's <c>%AppData%</c>,
/// and neither a measurement nor a picture is a reason to touch it. Disposing removes the folder again, so a run does
/// not leave one behind per window.
/// </summary>
internal sealed class ThrowawayLookViewModel : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-look-tests", Guid.NewGuid().ToString("n"));

    public ThrowawayLookViewModel() => ViewModel = new GameViewModel(
        new GameManager(),
        persist: null,
        overlaySession: null,
        new PlayerRosterStore(_root),
        dispatcher: null,
        owner: null,
        new MatchHistoryStore(_root),
        clock: null,
        new SetupPresetStore(_root));

    public GameViewModel ViewModel { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file still open in a temp folder is not worth failing a test over.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: the folder is the OS's to clear.
        }
    }
}
