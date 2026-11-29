import io


def read(path):
    return io.open(path, encoding='utf-8').read()


def write(path, s):
    io.open(path, 'w', encoding='utf-8', newline='').write(s)


def swap(path, old, new):
    s = read(path)
    if old not in s:
        raise SystemExit('missing in ' + path + ': ' + old[:110])
    write(path, s.replace(old, new, 1))


# ------------------------------------------------------------------ History
swap('PoolScoreboard.Controller.Tests/HistoryWindowTests.cs',
     '    private static HistoryWindow CreateWindow(',
     '''    /// <summary>
    /// The window narrowed, which nothing had checked: the rows keep their columns however wide the window is, so below
    /// about 330 the Delete button beside a match is drawn past the content's edge with nothing to scroll to.
    /// </summary>
    [Fact]
    public void TheDeleteButtonsStayInsideANarrowWindow()
    {
        using var folder = new TempFolder();
        SeedFolder(folder.Store);

        var problems = WindowSurface.InWindow(
            () => new HistoryWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "history", WindowSurface.ControlsPastTheEdge));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    private static HistoryWindow CreateWindow(''')

# ------------------------------------------------------------------ Records
swap('PoolScoreboard.Controller.Tests/RecordsWindowTests.cs',
     '    private static RecordsWindow CreateWindow(',
     '''    /// <summary>
    /// The window narrowed, which nothing had checked: the two head-to-head pickers are fixed beside each other, so
    /// below about 408 the second is drawn past the content's edge — a pair the operator can no longer change.
    /// </summary>
    [Fact]
    public void TheTwoPickersStayInsideANarrowWindow()
    {
        using var folder = new TempFolder();

        var archive = new MatchArchive();
        archive.Matches.Add(Record("Alexandra Longname", "Bartholomew Longer", homeWon: true, At));
        archive.Matches.Add(Record("Bartholomew Longer", "Alexandra Longname", homeWon: false, At.AddMinutes(40)));
        Assert.True(folder.Store.TrySave(archive));

        var problems = WindowSurface.InWindow(
            () => new RecordsWindow(folder.Store),
            window => WindowSurface.AtItsNarrowest(window, "records", WindowSurface.ControlsPastTheEdge));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    private static RecordsWindow CreateWindow(''')

# ------------------------------------------------------------------ Main
swap('PoolScoreboard.Controller.Tests/MainWindowTests.cs',
     """        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}""",
     """        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// The same window narrowed: the setup table's columns are fixed, 1022 across, so below 1036 the AWAY column's box
    /// and its Delete are drawn past the content's edge. The live screen is not measured for either axis — showing a
    /// running match registers the machine's global chords.
    /// </summary>
    [Fact]
    public void TheSetupFormStaysInsideANarrowWindow()
    {
        var problems = WindowSurface.InWindow(
            () => new MainWindow(ThrowawayLookViewModel.Create()),
            window => WindowSurface.AtItsNarrowest(window, "main window", WindowSurface.ControlsPastTheEdge));

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }
}""")

# ------------------------------------------------------------------ the drift guard: one parse, and no width demand
swap('PoolScoreboard.Controller.Tests/WindowFloorTests.cs',
     """    private static IEnumerable<(string File, double Floor)> ControllerWindows() =>
        RepositorySources
            .Files("PoolScoreboard.Controller", "*.xaml")
            .Select(file => (File: file, Root: XDocument.Load(file).Root))
            .Where(entry => entry.Root?.Name.LocalName == "Window")
            .Select(entry => (
                File: RepositorySources.Relative(entry.File),
                Floor: double.TryParse(
                    entry.Root?.Attribute("MinHeight")?.Value,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out var floor)
                    ? floor
                    : 0));""",
     """    private static IEnumerable<(string File, double Floor)> ControllerWindows() =>
        RepositorySources
            .Files("PoolScoreboard.Controller", "*.xaml")
            .Select(file => (File: file, Root: XDocument.Load(file).Root))
            .Where(entry => entry.Root?.Name.LocalName == "Window")
            .Select(entry => (File: RepositorySources.Relative(entry.File), Floor: Size(entry.Root, "MinHeight")));

    /// <summary>The number an attribute holds, or 0 when it is absent or is not one.</summary>
    private static double Size(XElement? root, string attribute) =>
        double.TryParse(root?.Attribute(attribute)?.Value, CultureInfo.InvariantCulture, out var size) ? size : 0;""")

swap('PoolScoreboard.Controller.Tests/WindowFloorTests.cs',
     """/// <see cref="WindowSurface.AtItsFloor" /> is
/// where a floor is measured against what it must still show.
/// </para>""",
     """/// <see cref="WindowSurface.AtItsFloor" /> is
/// where a floor is measured against what it must still show.
/// </para>
/// <para>
/// Heights only. A width floor is not the same promise — the flag picker wraps and the Help window scrolls its page, so
/// neither spills a control however narrow it is, and demanding a number from them would be inventing one. The three
/// that do spill have their own facts (<see cref="HistoryWindowTests" />, <see cref="RecordsWindowTests" /> and
/// <see cref="MainWindowTests" />), which is where a width floor is asked to prove itself.
/// </para>""")

print('facts and guard updated')
