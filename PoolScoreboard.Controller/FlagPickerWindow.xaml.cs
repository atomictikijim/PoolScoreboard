using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PoolScoreboard.Controller.Assets.Flags;

namespace PoolScoreboard.Controller;

public partial class FlagPickerWindow : Window
{
    private readonly IReadOnlyList<FlagTile> _tiles;

    public FlagIconEntry? SelectedEntry { get; private set; }

    public FlagPickerWindow()
    {
        InitializeComponent();

        var states = FlagCatalog.States.Select(entry => new FlagTile(entry)).ToArray();
        var countries = FlagCatalog.Countries.Select(entry => new FlagTile(entry)).ToArray();
        _tiles = [.. states, .. countries];

        StatesList.ItemsSource = states;
        CountriesList.ItemsSource = countries;

        // LayoutUpdated rather than Loaded: it runs at the end of a layout pass, when the tiles exist and have boxes, so
        // the first screenful is drawn before the window is on screen and every scroll draws the rows it reveals — and
        // no dispatcher turn has to arrive before the window is right. A pass with nothing new to draw does nothing.
        FlagsScroller.LayoutUpdated += (_, _) => LoadFlags(marginScreens: 0.5);

        // Scrolling moves the offset without a layout pass, so it needs the event of its own — without this the rows a
        // scroll reveals stay blank, which is what a picture of the scrolled window showed. Deferred by one turn of the
        // dispatcher because the event arrives before the new offset is in place: loading on it drew the rows the
        // window had just left.
        FlagsScroller.ScrollChanged += (_, _) =>
            Dispatcher.BeginInvoke(new Action(() => LoadFlags(marginScreens: 0.5)), DispatcherPriority.Background);
    }

    /// <summary>
    /// Gives the tiles near the visible part of the list their artwork — the viewport and <paramref name="marginScreens" />
    /// of a screen either side. The rest keep a null source and an empty box, which costs nothing: their size comes
    /// from the tile's fixed 64x42 border, not from the flag.
    /// </summary>
    private void LoadFlags(double marginScreens)
    {
        var height = FlagsScroller.ViewportHeight;

        if (height <= 0)
            return;

        // A tile's position from the transform is already relative to the viewport — the scroll offset is in it — so
        // the range is the viewport plus its margin, not the offset plus the size. Adding the offset was invisible at
        // the top of the list and aimed every scrolled load at the rows the window had just left.
        var above = -(height * marginScreens);
        var below = height * (1 + marginScreens);

        foreach (var tile in TilesIn(this))
        {
            var box = tile.TransformToAncestor(FlagsScroller).Transform(new Point(0, 0));

            if (box.Y + tile.ActualHeight < above || box.Y > below)
                continue;

            if (tile.DataContext is not FlagTile entry || entry.Icon is not null)
                continue;

            entry.Icon = entry.Entry.PackUri;
        }
    }

    private static IEnumerable<Button> TilesIn(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);

            if (child is Button { DataContext: FlagTile } button)
                yield return button;

            foreach (var nested in TilesIn(child))
                yield return nested;
        }
    }

    private void FlagTile_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FlagTile tile)
        {
            SelectedEntry = tile.Entry;
            DialogResult = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
