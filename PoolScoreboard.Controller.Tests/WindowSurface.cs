using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// A real window from one of the app's screens, built off the visible desktop on the shared WPF thread: what the
/// layout guards measure. One copy of the placement, the single <see cref="Window.Show" /> and the close, so a guard of
/// any screen is made the same way, and the tree walk every one of them reads.
/// </summary>
internal static class WindowSurface
{
    /// <summary>
    /// Builds the window, shows it so its tree loads and its templates run, and hands it to <paramref name="read" /> a
    /// layout later. <paramref name="prepare" /> runs before it is shown, where a binding has to be in place by the
    /// time the tree loads.
    /// </summary>
    internal static T InWindow<TWindow, T>(Func<TWindow> make, Func<TWindow, T> read, Action<TWindow>? prepare = null)
        where TWindow : Window =>
        WpfTestThread.InvokeWithin(
            () =>
            {
                var window = make();
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.ShowActivated = false;
                window.ShowInTaskbar = false;
                window.Left = -20000;
                window.Top = -20000;

                prepare?.Invoke(window);

                try
                {
                    // Showing it is what loads the tree: a window's templates and bindings only run once it has a
                    // handle.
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

    /// <summary>The element's visual ancestors, nearest first.</summary>
    internal static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element);
             parent is not null;
             parent = VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    /// <summary>The element's box in another element's coordinates.</summary>
    internal static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(new Point(0, 0), element.RenderSize));
}
