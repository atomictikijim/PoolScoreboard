using System.IO;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The score bar's look — eleven colours and eight style controls — is a screen of its own, opened from Match Setup.
/// <para>
/// Two things can go wrong quietly. A theming control left behind on the setup screen would bury the four things a
/// match is actually set up with, which is the reason for the move; and a second copy of the settings on the new
/// screen — its own view model, an OK button, a draft — would let the overlay and the window disagree. So the labels
/// are checked to live on one screen only, and the window is checked to be handed the setup screen's own view model.
/// </para>
/// </summary>
public sealed class LookScreenTests
{
    /// <summary>Every label the theming blocks carry, in the markup's own quoted form.</summary>
    private static readonly string[] ThemingLabels =
    [
        "COLOR THEME",
        "SCOREBOARD STYLE",
        "Home Background",
        "Away Background",
        "Home Accent",
        "Away Accent",
        "Home Text",
        "Away Text",
        "Centre Background",
        "Centre Text",
        "Home Light",
        "Away Light",
        "Roundness",
        "Skew",
        "Scale",
        "Light Angle",
        "Light Depth",
        "Glossy Finish",
        "End-Cap Style",
        "Shooter Indicator",
    ];

    [Fact]
    public void EveryThemingControlIsOnTheLookWindowAndNoneIsBackOnMatchSetup()
    {
        var look = Source("LookWindow.xaml");
        var setup = Source("MainWindow.xaml");

        var missing = ThemingLabels
            .Where(label => !look.Contains($"\"{label}\"", StringComparison.Ordinal))
            .ToArray();
        Assert.True(missing.Length == 0, $"the LOOK window no longer offers: {string.Join(", ", missing)}");

        // The whole point of the move, so a control added back has to fail here rather than be noticed on a 1080p
        // screen where the setup screen happens to still fit.
        var strays = ThemingLabels
            .Where(label => setup.Contains($"\"{label}\"", StringComparison.Ordinal))
            .ToArray();
        Assert.True(strays.Length == 0, $"Match Setup carries theming controls again: {string.Join(", ", strays)}");
    }

    [Fact]
    public void EachSidesColoursSitTogetherOnTheLookWindow()
    {
        var look = Source("LookWindow.xaml");

        // What one side is painted with is one block to read down rather than a row out of every pair: HOME's four
        // colours, then AWAY's four, then the band's own pair, which belongs to neither half.
        string[] order =
        [
            "Home Background", "Home Accent", "Home Text", "Home Light",
            "Away Background", "Away Accent", "Away Text", "Away Light",
            "Centre Background", "Centre Text",
        ];

        var positions = order.ToDictionary(
            label => label,
            label => look.IndexOf($"\"{label}\"", StringComparison.Ordinal));

        var missing = positions.Where(pair => pair.Value < 0).Select(pair => pair.Key).ToArray();
        Assert.True(missing.Length == 0, $"the LOOK window no longer offers: {string.Join(", ", missing)}");

        var asWritten = order.OrderBy(label => positions[label]).ToArray();
        Assert.True(
            order.SequenceEqual(asWritten),
            $"the LOOK window's colours are grouped like this: {string.Join(", ", asWritten)}");
    }

    [Fact]
    public void TheColourGroupsShareOneHeadingDefinitionAndStaySubGroups()
    {
        var look = Source("LookWindow.xaml");

        // One definition shown three times, the way the setup table's two complex cells are: the heading is a template
        // the three ContentControls are handed, so a change to it reaches all three and none can drift.
        Assert.Contains("x:Key=\"ColourGroupHeadingTemplate\"", look, StringComparison.Ordinal);
        Assert.Contains("\"{StaticResource SubGroupLabelTextBlockStyle}\"", look, StringComparison.Ordinal);

        // Counted rather than merely found: a heading copied back into the markup would be a second copy of the style,
        // and the third group could then be styled apart from the other two without any test noticing.
        Assert.Equal(1, Occurrences(look, "SubGroupLabelTextBlockStyle"));

        // COLOR THEME still heads the column in the section style, which is what makes the three groups groups.
        Assert.Contains(
            "\"COLOR THEME\" Style=\"{StaticResource LabelTextBlockStyle}\"",
            look,
            StringComparison.Ordinal);

        foreach (var heading in new[] { "HOME", "AWAY", "CENTRE BAND" })
        {
            Assert.Contains(
                $"Content=\"{heading}\" ContentTemplate=\"{{StaticResource ColourGroupHeadingTemplate}}\"",
                look,
                StringComparison.Ordinal);
        }
    }

    private static int Occurrences(string text, string needle)
    {
        var count = 0;
        for (var index = text.IndexOf(needle, StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf(needle, index + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Fact]
    public void MatchSetupOpensItAndTheWindowIsGivenThatScreensOwnViewModel()
    {
        var setup = Source("MainWindow.xaml");
        Assert.Contains("Content=\"LOOK\"", setup, StringComparison.Ordinal);
        Assert.Contains("Command=\"{Binding ShowLookCommand}\"", setup, StringComparison.Ordinal);

        // Handed the setup screen's own view model rather than a copy of the settings: that is what makes a colour set
        // here reach the overlay as it is made, and why the screen has nothing to accept or cancel.
        var viewModel = Source(Path.Combine("ViewModels", "GameViewModel.cs"));
        Assert.Contains(
            "new LookWindow { Owner = _owner, DataContext = this }",
            viewModel,
            StringComparison.Ordinal);
    }

    private static string Source(string relativePath) =>
        RepositorySources.Text(Path.Combine(RepositorySources.Root, "PoolScoreboard.Controller", relativePath));
}
