using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The real <see cref="LookWindow" /> built off the visible desktop on the shared WPF thread, and the tree under it:
/// what the layout guards measure and what the picture tool draws. One copy of the window's placement, its single
/// <see cref="Window.Show" /> and its close, so a measurement and a picture can never be of a differently made window.
/// </summary>
internal static class LookWindowSurface
{
    /// <summary>
    /// Builds the window, shows it so its tree loads and its templates run, and hands it to <paramref name="read" /> a
    /// layout later. <paramref name="prepare" /> runs before it is shown, where a binding has to be in place by the
    /// time the tree loads.
    /// </summary>
    internal static T InWindow<T>(Func<LookWindow, T> read, Action<LookWindow>? prepare = null) =>
        WpfTestThread.InvokeWithin(
            () =>
            {
                var window = new LookWindow
                {
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Left = -20000,
                    Top = -20000,
                };

                prepare?.Invoke(window);

                try
                {
                    // Showing it is what loads the tree: the group headings come from a template that only runs once
                    // the window has a handle, and the labels are bindings until then.
                    window.Show();
                    window.UpdateLayout();
                    return read(window);
                }
                finally
                {
                    window.Close();
                }
            },
            TimeSpan.FromSeconds(20));

    /// <summary>Every element the window has drawn, its templates' contents included, nearest ancestor first.</summary>
    internal static IEnumerable<FrameworkElement> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is FrameworkElement element)
                yield return element;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    /// <summary>Every <see cref="TextBlock" /> among them.</summary>
    internal static IEnumerable<TextBlock> TextBlocks(DependencyObject root) => Descendants(root).OfType<TextBlock>();
}
