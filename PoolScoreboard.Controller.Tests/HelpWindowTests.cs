using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Reads the Help page the way an operator reads it off the screen, without needing an operator: the window is
/// built at a non-default port on the shared WPF thread (see <see cref="WpfTestThread"/>) against the same theme
/// dictionary the app merges, shown off the visible desktop so its bindings resolve, and its text read back
/// through the logical tree. This is what
/// <c>tools/verify-live.ps1 -Scenario port-change</c> used to be the only check for — the page hard-coding an
/// address again fails here, on every push, instead of only when someone runs the live check on another port.
/// </summary>
public sealed class HelpWindowTests
{
    private const string BaseUrl = "http://127.0.0.1:51241";

    /// <summary>
    /// The window dragged short, which nothing had checked: the nav column's four buttons are the fixed part of the
    /// panel's row and only the page beside them scrolls, so a short window clips the last button rather than moving it.
    /// At its floor all four have to be inside the window, and the footer's Close button laid out at all.
    /// </summary>
    [Fact]
    public void EveryNavButtonAndTheCloseButtonStayInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new HelpWindow(BaseUrl),
            window =>
            {
                if (window.MinHeight <= 0)
                    return new[] { "the help window has no minimum height" };

                window.Height = window.MinHeight;
                window.UpdateLayout();

                var found = new List<string>();
                var content = (FrameworkElement)window.Content;

                // The nav column, found as the panel the first button sits in — so the labels and the number of pages
                // are the markup's to change.
                var nav = (Panel)WindowSurface.Ancestors((FrameworkElement)window.FindName("OverviewNavButton"))
                    .OfType<StackPanel>()
                    .First();

                foreach (var button in nav.Children.OfType<Button>())
                {
                    var bottom = WindowSurface.Bounds(button, content).Bottom;
                    if (bottom > content.ActualHeight + 0.5)
                    {
                        found.Add(
                            $"'{button.Content}' ends {Math.Round(bottom)} down the window's {Math.Round(content.ActualHeight)} tall content, so it is cut off");
                    }
                }

                var close = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .First(button => button.Content as string == "Close");

                if (close.ActualHeight <= 0)
                    found.Add("the Close button has no height, so its row is not laid out");

                return found.ToArray();
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    [Fact]
    public void EveryUrlLineShowsThePortItWasBuiltWith()
    {
        var texts = WpfTestThread.Invoke(() =>
        {
            var window = new HelpWindow(BaseUrl)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -20000,
                Top = -20000
            };

            try
            {
                // The URL lines are bindings, and a binding resolves when its tree is loaded — which for a window
                // means it needs a handle. Showing it well off the visible desktop is the cheapest way to get
                // that inside a test; nothing here asserts anything about layout.
                window.Show();
                window.UpdateLayout();
                return TextBlocks(window).Select(block => block.Text).ToArray();
            }
            finally
            {
                window.Close();
            }
        });

        var urls = texts.Where(text => text.Contains("http://", StringComparison.Ordinal)).ToArray();

        // Every overlay page and Stream Deck endpoint the page lists. A line that silently disappears is a
        // regression too, so the count is pinned rather than merely "at least one".
        Assert.Equal(18, urls.Length);
        Assert.All(urls, url => Assert.Contains(BaseUrl + "/", url, StringComparison.Ordinal));
        Assert.DoesNotContain(urls, url => url.Contains("51234", StringComparison.Ordinal));
    }

    private static IEnumerable<TextBlock> TextBlocks(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node)
                continue;

            if (node is TextBlock block)
                yield return block;

            foreach (var nested in TextBlocks(node))
                yield return nested;
        }
    }
}
