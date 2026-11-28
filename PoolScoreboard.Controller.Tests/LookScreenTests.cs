using System.IO;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The score bar's look — eleven colours and eight style controls — is a screen of its own, opened from Match Setup.
/// <para>
/// Two things can go wrong quietly. A theming control left behind on the setup screen would bury the four things a
/// match is actually set up with, which is the reason for the move; and a second copy of the settings on the new
/// screen — its own view model, an OK button, a draft — would let the overlay and the window disagree. So the labels
/// are checked to live on one screen only, one definition of the group heading is checked to stay the only one, and the
/// window is checked to be handed the setup screen's own view model.
/// </para>
/// <para>
/// Not what the column looks like: the order the rows are drawn in and the space between the groups are
/// <see cref="LookWindowTests" />'s to prove, on the real window. Reading the labels' positions out of the markup as
/// well would be a weaker copy of that claim, and it would pass while the window laid the column out wrongly.
/// </para>
/// </summary>
public sealed class LookScreenTests
{
    /// <summary>Every label the theming blocks carry, in the markup's own quoted form.</summary>
    private static readonly string[] ThemingLabels =
    [
        LookColumn.SectionHeading,
        "SCOREBOARD STYLE",
        .. LookColumn.Labels,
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

        foreach (var heading in LookColumn.Headings)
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
