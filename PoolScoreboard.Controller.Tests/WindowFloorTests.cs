using System.Globalization;
using System.Xml.Linq;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Every window in the Controller keeps a height floor. Each of the screens here had a star row between fixed parts —
/// a colour column, a match list, a head-to-head panel, a nav column, a setup form, a grid of flags — so a window
/// dragged short quietly took its last content with it, and each floor was found by dragging that screen and fixing it
/// on its own. This is the guard for the next one: a screen added without a floor fails here instead of being noticed
/// by an operator with a small window.
/// <para>
/// It reads the markup rather than building the windows, because most of them cannot be built without the app's
/// services or a view model, and the floor is a declarative row anyway — <see cref="WindowSurface.AtItsFloor" /> is
/// where a floor is measured against what it must still show.
/// </para>
/// </summary>
public sealed class WindowFloorTests
{
    [Fact]
    public void EveryWindowInTheControllerDeclaresAHeightFloor()
    {
        var windows = ControllerWindows().ToArray();

        // A scan that found nothing would pass for the wrong reason, which is the failure this guard is meant to avoid.
        Assert.True(windows.Length > 0, "no window markup was found under PoolScoreboard.Controller");

        var missing = windows
            .Where(window => window.Floor <= 0)
            .Select(window => window.File)
            .ToArray();

        Assert.True(
            missing.Length == 0,
            $"these windows declare no MinHeight, so they can be dragged until their fixed rows are all that is left: {string.Join(", ", missing)}");
    }

    /// <summary>
    /// Each window's markup and the floor its root declares. Only the root's own attribute counts: a MinHeight on a
    /// control inside the window is not a floor for the window.
    /// </summary>
    private static IEnumerable<(string File, double Floor)> ControllerWindows() =>
        RepositorySources
            .Files("PoolScoreboard.Controller", "*.xaml")
            .Select(file => (File: file, Root: XDocument.Load(file).Root))
            .Where(entry => entry.Root?.Name.LocalName == "Window")
            .Select(entry => (
                File: RepositorySources.Relative(entry.File),
                Floor: double.TryParse(
                    entry.Root?.Attribute("MinHeight")?.Value,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out var floor)
                    ? floor
                    : 0));
}
