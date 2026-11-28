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
