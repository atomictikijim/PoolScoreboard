using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The real <see cref="LookWindow" />, made through the shared <see cref="WindowSurface" /> so a LOOK measurement and
/// a LOOK picture cannot be of differently made windows.
/// </summary>
internal static class LookWindowSurface
{
    internal static T InWindow<T>(
        Func<LookWindow, T> read,
        Action<LookWindow>? prepare = null,
        [CallerMemberName] string? fact = null) =>
        // Named for the fact that asked, so the run's tally has a row per LOOK measurement rather than one row for every
        // one of them — the caller of this method through `using static` is the fact itself.
        WindowSurface.InWindow(() => new LookWindow(), read, prepare, fact);

    internal static IEnumerable<FrameworkElement> Descendants(DependencyObject root) => WindowSurface.Descendants(root);

    internal static IEnumerable<TextBlock> TextBlocks(DependencyObject root) => WindowSurface.TextBlocks(root);
}
