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

    /// <summary>
    /// The footer button every screen has, found by its caption rather than by a name — Close on the five that dismiss
    /// a result, Cancel on the flag picker.
    /// </summary>
    internal static Button? FooterButton(Window window, string caption) =>
        Descendants((DependencyObject)window.Content)
            .OfType<Button>()
            .FirstOrDefault(button => button.Content as string == caption);

    /// <summary>
    /// Puts the window at its own minimum size and asks the two things every screen owes a window dragged short: a floor
    /// at all, and a Close button that was laid out. <paramref name="measure" /> is whatever that screen would otherwise
    /// lose, measured at the floor.
    /// </summary>
    internal static string[] AtItsFloor(
        Window window,
        string name,
        Func<Window, string[]>? measure = null,
        string footer = "Close")
    {
        // Without a floor the window can be dragged until the screen's last content is gone, and no scroll position
        // brings back what has no height to be drawn in.
        if (window.MinHeight <= 0)
            return new[] { $"the {name} window has no minimum height" };

        window.Height = window.MinHeight;
        window.UpdateLayout();

        var problems = new List<string>();

        if (measure is not null)
            problems.AddRange(measure(window));

        // The footer is the grid's last row, so what a short window takes from it is the row itself.
        var button = FooterButton(window, footer);
        if (button is null)
            problems.Add($"the window has no {footer} button");
        else if (button.ActualHeight <= 0)
            problems.Add($"the {footer} button has no height, so its row is not laid out");

        return problems.ToArray();
    }

    /// <summary>The element's box in another element's coordinates.</summary>
    internal static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(new Point(0, 0), element.RenderSize));
}
