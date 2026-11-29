using System.Windows;
using System.Windows.Controls;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The real <see cref="LookWindow" />, made through the shared <see cref="WindowSurface" /> so a LOOK measurement and
/// a LOOK picture cannot be of differently made windows.
/// </summary>
internal static class LookWindowSurface
{
    internal static T InWindow<T>(Func<LookWindow, T> read, Action<LookWindow>? prepare = null) =>
        WindowSurface.InWindow(() => new LookWindow(), read, prepare);

    internal static IEnumerable<FrameworkElement> Descendants(DependencyObject root) => WindowSurface.Descendants(root);

    internal static IEnumerable<TextBlock> TextBlocks(DependencyObject root) => WindowSurface.TextBlocks(root);
}
