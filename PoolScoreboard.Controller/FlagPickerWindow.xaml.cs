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

        // After the first layout, when the tiles exist and the viewport has a size: the flags on screen first, so the
        // window appears for what the operator can see, and the half screen around them on idle. Every later scroll and
        // resize asks for the margin too, because a scroll should land on rows already drawn.
        Loaded += (_, _) =>
        {
            LoadFlags(marginScreens: 0);
            Dispatcher.BeginInvoke(new Action(() => LoadFlags(marginScreens: 0.5)), DispatcherPriority.Background);
        };

        FlagsScroller.ScrollChanged += (_, _) => LoadFlags(marginScreens: 0.5);
        FlagsScroller.SizeChanged += (_, _) => LoadFlags(marginScreens: 0.5);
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

        var top = FlagsScroller.VerticalOffset;
        var above = top - (height * marginScreens);
        var below = top + (height * (1 + marginScreens));

        foreach (var tile in TilesIn(this))
        {
            if (tile.DataContext is not FlagTile entry || entry.Icon is not null)
                continue;

            var box = tile.TransformToAncestor(FlagsScroller).Transform(new Point(0, 0));

            if (box.Y + tile.ActualHeight < above || box.Y > below)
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
