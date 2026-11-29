import io


def read(path, bom=False):
    return io.open(path, encoding='utf-8-sig' if bom else 'utf-8').read()


def write(path, s, bom=False):
    io.open(path, 'w', encoding='utf-8-sig' if bom else 'utf-8', newline='').write(s)


def swap(path, old, new, bom=False):
    s = read(path, bom)
    if old not in s:
        raise SystemExit('missing in ' + path + ': ' + old[:110])
    write(path, s.replace(old, new, 1), bom)


# ------------------------------------------------------------------ the shared width guard
swap('PoolScoreboard.Controller.Tests/WindowSurface.cs',
     """    /// <summary>The element's box in another element's coordinates.</summary>""",
     """    /// <summary>
    /// Sets the window to its own minimum width and asks that it has one. <paramref name="measure" /> is what that
    /// screen would otherwise lose at that width.
    /// </summary>
    internal static string[] AtItsNarrowest(Window window, string name, Func<Window, string[]>? measure = null)
    {
        // Without one the window can be narrowed until a row's last control is drawn past the edge, where no scroll
        // position brings it back.
        if (window.MinWidth <= 0)
            return new[] { $"the {name} window has no minimum width" };

        window.Width = window.MinWidth;
        window.UpdateLayout();

        return measure?.Invoke(window) ?? [];
    }

    /// <summary>
    /// Every visible control whose box runs past the right edge of the content. A grid paints a row too wide for it
    /// over the neighbours rather than losing it, so the edge is the line a narrow window breaks.
    /// </summary>
    internal static string[] ControlsPastTheEdge(Window window)
    {
        var content = (FrameworkElement)window.Content;

        return Descendants(content)
            .Where(element => element.IsVisible && element is Button or ComboBox or TextBox or Slider)
            .Select(control => (Caption: Describe(control), Box: Bounds(control, content)))
            .Where(control => control.Box.Right > content.ActualWidth + 0.5)
            .Select(control => $"'{control.Caption}' ends {Math.Round(control.Box.Right)} across the window's {Math.Round(content.ActualWidth)} wide content")
            .ToArray();
    }

    private static string Describe(FrameworkElement control) => control switch
    {
        Button button => button.Content as string ?? "(button)",
        ComboBox => "(picker)",
        TextBox => "(box)",
        Slider => "(slider)",
        _ => control.GetType().Name,
    };

    /// <summary>The element's box in another element's coordinates.</summary>""")

# ------------------------------------------------------------------ the three windows that really spill
swap('PoolScoreboard.Controller/MainWindow.xaml',
     """<!--
    The floor: only the form""",
     """<!--
    Narrow: the setup table's columns are fixed (220px combos, 300px player columns), 1022 across, and below 1036 the
    AWAY column's box and its Delete are drawn past the content's edge with nothing to scroll to. 1060 leaves 24 clear.
-->
<!--
    The floor: only the form""")

swap('PoolScoreboard.Controller/MainWindow.xaml',
     """        MinHeight="360"
""",
     """        MinHeight="360"
        MinWidth="1060"
""")

swap('PoolScoreboard.Controller/HistoryWindow.xaml',
     """<Window x:Class="PoolScoreboard.Controller.HistoryWindow\"""",
     """<!--
    Narrow: a row's columns need 276, and below 330 the Delete button is drawn past the content's edge; 340 leaves 10
    clear. The subtitle above the list is text, not a control, and clips below about 457 — it is left as it is.
-->
<Window x:Class="PoolScoreboard.Controller.HistoryWindow\"""")

swap('PoolScoreboard.Controller/HistoryWindow.xaml',
     """        MinHeight="360"
""",
     """        MinHeight="360"
        MinWidth="340"
""")

swap('PoolScoreboard.Controller/RecordsWindow.xaml',
     """<Window x:Class="PoolScoreboard.Controller.RecordsWindow\"""",
     """<!--
    Narrow: the head-to-head pair of pickers needs 354, and below 408 they are drawn past the content's edge — a pair
    the operator can no longer change. 420 leaves 12 clear.
-->
<Window x:Class="PoolScoreboard.Controller.RecordsWindow\"""")

swap('PoolScoreboard.Controller/RecordsWindow.xaml',
     """        MinHeight="400"
""",
     """        MinHeight="400"
        MinWidth="420"
""")

print('helpers and floors added')
