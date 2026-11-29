using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The live screen's readings, found by automation id rather than by text — "1" is also a ball on the tracker — and the
/// one copy of what the screen owes: both player names and both scores fit the panel each sits in, the shot-clock readout
/// is on the window rather than past its edge, and nothing else on the screen is painted past the content either.
/// <para>
/// The names and scores stretch to the boxes that hold them, so their text against their own width is the whole question.
/// The readout sizes to its own text, so the one thing it can do wrong is hang off the header — which is containment, and
/// the reason it is asked that way rather than against a width it was never given.
/// </para>
/// <para>
/// The window is built over a registration that registers nothing. A running match asks for the machine's Ctrl+Shift
/// chords, and a test that took them from whoever is using the computer would be a bug of its own.
/// </para>
/// </summary>
internal static class LiveScreenSurface
{
    internal const string HomeName = "Alexandra Longname";
    internal const string AwayName = "Bartholomew Longer";

    /// <summary>A view model with a match running, a point each side, and a shot being timed.</summary>
    internal static GameViewModel StartedMatch()
    {
        var viewModel = ThrowawayLookViewModel.Create();

        if (viewModel.HomePlayer is not { } home || viewModel.AwayPlayer is not { } away)
            throw new InvalidOperationException("the view model has no players, so there is no match to show");

        home.PlayerName = HomeName;
        away.PlayerName = AwayName;
        viewModel.StartMatchCommand.Execute(null);
        viewModel.AddHomePointCommand.Execute(null);
        viewModel.AddAwayPointCommand.Execute(null);

        // A running clock, because the readout is only on screen while there is a shot to time: the arm-and-wait state a
        // new rack leaves is the other one the header draws, and this is the one with numbers counting.
        viewModel.StartShotClockCommand.Execute(null);

        return viewModel;
    }

    /// <summary>The real window over that match, its chords going nowhere.</summary>
    internal static MainWindow Window(GameViewModel viewModel) => new(viewModel, new FakeHotkeyRegistration());

    /// <summary>Both names and both scores, each with the width of the box it has to fit.</summary>
    internal static (TextBlock Text, double Room, string Where)[] Readings(Window window) =>
    [
        Measured(window, "HomeName", "the home panel"),
        Measured(window, "HomeScore", "the home score row"),
        Measured(window, "AwayName", "the away panel"),
        Measured(window, "AwayScore", "the away score row"),
    ];

    /// <summary>The shot clock's reading: what the operator looks at to know where the shot stands.</summary>
    internal static TextBlock Readout(Window window) => Block(window, "ShotClockReadout");

    /// <summary>What the live screen loses at the width it is at, and what else it paints past its content.</summary>
    internal static string[] Problems(Window window)
    {
        var content = (FrameworkElement)window.Content;
        var readout = WindowSurface.Bounds(Readout(window), content);

        // The readout sizes to its own text, so no width is taken from it: what can go wrong is that the header runs out
        // of room for what comes after it, and the clock is then drawn under the CALL EXTENSION button beside it.
        var extension = WindowSurface.Descendants(content)
            .OfType<Button>()
            .First(button => button.Content as string == "CALL EXTENSION");
        var extensionLeft = WindowSurface.Bounds(extension, content).Left;

        var clock = readout.Right > content.ActualWidth + 0.5
            ? new[] { $"the shot clock readout ends {Math.Round(readout.Right)} across the window's {Math.Round(content.ActualWidth)} wide content, so it is off the window" }
            : readout.Right > extensionLeft + 0.5
                ? new[] { $"the shot clock readout ends {Math.Round(readout.Right)} across and CALL EXTENSION starts {Math.Round(extensionLeft)}, so the clock is drawn under the button" }
                : [];

        return
        [
            .. Readings(window).Select(reading => WindowSurface.Overflow(reading.Text, reading.Room, reading.Where)).OfType<string>(),
            .. clock,
            .. WindowSurface.Clipped(window),
        ];
    }

    /// <summary>The names and scores the screen is showing, in the order <see cref="Readings" /> lists them.</summary>
    internal static string[] Shown(Window window) => Readings(window).Select(reading => reading.Text.Text).ToArray();

    /// <summary>What the readings must say for the seeded match, so a picture of an unbound screen cannot pass.</summary>
    internal static string[] Expected(GameViewModel viewModel) =>
    [
        viewModel.HomePlayer?.PlayerName ?? string.Empty,
        viewModel.HomeScore.ToString(CultureInfo.InvariantCulture),
        viewModel.AwayPlayer?.PlayerName ?? string.Empty,
        viewModel.AwayScore.ToString(CultureInfo.InvariantCulture),
    ];

    private static (TextBlock, double, string) Measured(Window window, string id, string where)
    {
        var block = Block(window, id);
        var box = (FrameworkElement)block.Parent;

        return (block, box.ActualWidth - WindowSurface.Bounds(block, box).Left, where);
    }

    private static TextBlock Block(Window window, string id) =>
        WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .First(block => AutomationProperties.GetAutomationId(block) == id);
}
