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
    /// <summary>
    /// The window narrowed, which nothing had checked, and narrowed further than containment asks: a column wide enough
    /// to cut nothing is still a column of twenty characters, with every paragraph broken into three-word lines. The
    /// page sits beside a fixed 190-point nav, so the column is the content less 210, and what is asked here is that a
    /// line of it can be read — 340 points, about fifty characters of the 13px body text.
    /// <para>
    /// And that no word on the page is painted past the box around it. A column wide enough to read does not promise
    /// that, because wrapping cannot break a word: the fault arrives with the text, where a page edit — a URL, a path, a
    /// data URI pasted into a paragraph — adds a word nothing can fit, and no narrow window is needed for it. The
    /// floor's bullets have 384 points for a word at 660; the 82-character token this was proved with needed 496.
    /// </para>
    /// </summary>
    [Fact]
    public void TheNarrowPageIsWideEnoughToReadAndFitsItsLongestWord()
    {
        var problems = WindowSurface.InWindow(
            () => new HelpWindow(BaseUrl),
            window => WindowSurface.AtItsNarrowest(window, "help", atNarrowest =>
            {
                // The page's scroller, found from the panel it holds rather than as the first one on screen: the nav
                // beside it is buttons today, but nothing says the page will stay the window's only scroller.
                var page = WindowSurface.Ancestors((FrameworkElement)atNarrowest.FindName("OverviewPanel"))
                    .OfType<ScrollViewer>()
                    .First();

                // Its viewport, not its box: when the page is taller than the window the bar takes its points out of the
                // text, and it is the text's measure that has to be readable.
                var column = page.ViewportWidth < 340
                    ? new[] { $"the page column is {Math.Round(page.ViewportWidth)} wide, under the 340 a readable line needs at 13px" }
                    : Array.Empty<string>();

                return [.. column, .. WindowSurface.OverlongWords((DependencyObject)atNarrowest.Content)];
            }));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    private const string BaseUrl = "http://127.0.0.1:51241";

    /// <summary>
    /// The window dragged short, which nothing had checked: the nav column's four buttons are the fixed part of the
    /// panel's row and only the page beside them scrolls, so a short window clips the last button rather than moving it.
    /// </summary>
    [Fact]
    public void EveryNavButtonStaysInAShortWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new HelpWindow(BaseUrl),
            window => WindowSurface.AtItsFloor(window, "help", atFloor =>
            {
                var content = (FrameworkElement)atFloor.Content;

                // The nav column, found as the panel the first button sits in — so the labels and the number of pages
                // are the markup's to change.
                var nav = (Panel)WindowSurface.Ancestors((FrameworkElement)atFloor.FindName("OverviewNavButton"))
                    .OfType<StackPanel>()
                    .First();

                return nav.Children.OfType<Button>()
                    .Where(button => WindowSurface.Bounds(button, content).Bottom > content.ActualHeight + 0.5)
                    .Select(button => $"'{button.Content}' ends {Math.Round(WindowSurface.Bounds(button, content).Bottom)} down the window's {Math.Round(content.ActualHeight)} tall content, so it is cut off")
                    .ToArray();
            }));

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
