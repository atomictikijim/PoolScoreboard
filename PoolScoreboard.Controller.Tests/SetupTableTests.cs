using System.IO;
using System.Text.RegularExpressions;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The players' fields are one table — a row per field, HOME's cell and AWAY's beside it — and WPF walks Tab in the
/// order the markup declares its elements, so that declaration order is the order the operator's keyboard follows.
/// <para>
/// Two ways the table can go wrong without looking wrong: a row declared away-then-home reads across fine but tabs
/// against the eye, and a row moved out of field order breaks the walk from one field to the next. Neither shows in a
/// window nobody tabs through, so the order is read out of the markup instead. A second copy of a cell — one side back
/// to its own private version — would also look identical on screen, so the shared cells are pinned to one template each.
/// </para>
/// </summary>
public sealed class SetupTableTests
{
    /// <summary>A cell of the table, as the grid position the markup gives it, in declaration order.</summary>
    private static readonly Regex FieldCell = new(
        "Grid\\.Row=\"(\\d+)\" Grid\\.Column=\"([24])\"",
        RegexOptions.Compiled);

    /// <summary>
    /// The order Tab walks the form: each row HOME's field then AWAY's, down the fields in the order the labels read.
    /// </summary>
    [Fact]
    public void TheFieldsAreReadAcrossEachRowAndDownTheFormInFieldOrder()
    {
        var expected = new[]
        {
            (0, 2), (0, 4),   // the HOME and AWAY headings
            (1, 2), (1, 4),   // Saved Player
            (2, 2), (2, 4),   // Team Name
            (3, 2), (3, 4),   // Player Name
            (4, 2), (4, 4),   // Race To
            (5, 2), (5, 4),   // End-Cap Icon
        };

        var declared = FieldCell.Matches(Table())
            .Select(match => (Row: int.Parse(match.Groups[1].Value), Column: int.Parse(match.Groups[2].Value)))
            .ToArray();

        Assert.Equal(expected, declared);
    }

    /// <summary>
    /// Each side is shown from one definition rather than from a copy: the picker and the end-cap cell are one template
    /// each, taken twice, and their markup is written once.
    /// </summary>
    [Fact]
    public void EachSideIsShownFromOneDefinitionRatherThanACopy()
    {
        var table = Table();
        var markup = Setup();

        Assert.Equal(2, Occurrences(table, "ContentTemplate=\"{StaticResource SavedPlayerCellTemplate}\""));
        Assert.Equal(2, Occurrences(table, "ContentTemplate=\"{StaticResource EndCapCellTemplate}\""));

        Assert.Equal(1, Occurrences(markup, "Content=\"Choose Icon...\""));
        Assert.Equal(1, Occurrences(markup, "Content=\"Choose Flag...\""));
        Assert.Equal(1, Occurrences(markup, "ItemsSource=\"{Binding DataContext.SavedPlayers"));
    }

    private static string Setup() =>
        RepositorySources.Text(Path.Combine(RepositorySources.Root, "PoolScoreboard.Controller", "MainWindow.xaml"));

    /// <summary>The player table alone: the two comments bracketing it are the markers.</summary>
    private static string Table()
    {
        var markup = Setup();
        var start = markup.IndexOf("Player setup: a row per field", StringComparison.Ordinal);
        var end = markup.IndexOf("Overlay show/hide sits next to START MATCH", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the comments around the player table have moved; repoint this test");
        return markup[start..end];
    }

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0;
             index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
