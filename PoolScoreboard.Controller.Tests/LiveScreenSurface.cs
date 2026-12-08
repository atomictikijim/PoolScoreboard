using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The live screen's readings and the one copy of what the screen owes: both player names and both scores fit the boxes
/// they stretch to, the shot-clock readout is not drawn under the button beside it, and nothing on the screen is painted
/// past the content.
/// <para>
/// Each block is found by automation id rather than by text, because "1" is also a ball on the tracker. Names and scores
/// stretch to the panel or column that holds them, so their text against their own width is the whole question; the
/// readout sizes to its own text and so can only fail by overlapping what the header puts after it.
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

    /// <summary>
    /// A view model with a match running, a point each side, and a shot being timed, served by a host with both overlay
    /// pages connected — the state the top bar's OBS line is for, so the picture shows it rather than a hidden column.
    /// </summary>
    internal static GameViewModel StartedMatch()
    {
        var viewModel = ThrowawayLookViewModel.Create(new ConnectedOverlaySession());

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

    /// <summary>Both names and both scores, in the order the panels appear.</summary>
    internal static TextBlock[] Readings(Window window) =>
    [
        Block(window, "HomeName"),
        Block(window, "HomeScore"),
        Block(window, "AwayName"),
        Block(window, "AwayScore"),
    ];

    /// <summary>The shot clock's reading: what the operator looks at to know where the shot stands.</summary>
    internal static TextBlock Readout(Window window) => Block(window, "ShotClockReadout");

    /// <summary>What the live screen loses at the width it is at, and what else it paints past its content.</summary>
    internal static string[] Problems(Window window)
    {
        var content = (FrameworkElement)window.Content;
        var readout = WindowSurface.Bounds(Readout(window), content);

        // The readout sizes to its own text, so no width is taken from it: the header running out of room shows as the
        // clock drawn under the CALL EXTENSION button beside it, and then as hanging off the window.
        var extensionLeft = WindowSurface.Bounds(Extension(window), content).Left;

        var clock = readout.Right > content.ActualWidth + 0.5
            ? new[] { $"the shot clock readout ends {Math.Round(readout.Right)} across the window's {Math.Round(content.ActualWidth)} wide content, so it is off the window" }
            : readout.Right > extensionLeft + 0.5
                ? new[] { $"the shot clock readout ends {Math.Round(readout.Right)} across and CALL EXTENSION starts {Math.Round(extensionLeft)}, so the clock is drawn under the button" }
                : [];

        return
        [
            .. Readings(window).Select(Fits).OfType<string>(),
            .. clock,
            .. WindowSurface.Clipped(window),
        ];
    }

    /// <summary>
    /// Where the screen and the match disagree: a window that never bound its view model draws the same layout with every
    /// one of these empty, which a picture cannot tell apart from a screen the operator is using.
    /// </summary>
    internal static string[] Misread(Window window, GameViewModel viewModel)
    {
        string[] expected =
        [
            viewModel.HomePlayer?.PlayerName ?? string.Empty,
            viewModel.HomeScore.ToString(CultureInfo.InvariantCulture),
            viewModel.AwayPlayer?.PlayerName ?? string.Empty,
            viewModel.AwayScore.ToString(CultureInfo.InvariantCulture),
        ];

        return Readings(window)
            .Select((block, index) => (Block: block, Expected: expected[index]))
            .Where(pair => pair.Block.Text != pair.Expected)
            .Select(pair => $"{AutomationProperties.GetAutomationId(pair.Block)} shows '{pair.Block.Text}' where the match says '{pair.Expected}'")
            .ToArray();
    }

    // The room the block has is its box's width less what sits before it in that box: a name stretches to its panel, a
    // score to the middle column of its row, and a block that wants more than either is arranged wider than both.
    private static string? Fits(TextBlock block)
    {
        var box = (FrameworkElement)block.Parent;

        return WindowSurface.Overflow(block, box.ActualWidth - WindowSurface.Bounds(block, box).Left, "the box it sits in");
    }

    private static Button Extension(Window window) =>
        WindowSurface.Descendants((FrameworkElement)window.Content)
            .OfType<Button>()
            .First(button => button.Content as string == "CALL EXTENSION");

    private static TextBlock Block(Window window, string id) =>
        WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .First(block => AutomationProperties.GetAutomationId(block) == id);

    /// <summary>
    /// A serving host with one page of each kind connected: what an OBS scene holding both browser sources looks like,
    /// and the only session shape the shots need. Nothing is bound and no stream is opened.
    /// </summary>
    private sealed class ConnectedOverlaySession : IOverlaySession
    {
        public bool IsRunning => true;

        public int Port { get; set; } = 51234;

        public string? FailureReason => null;

        public int ScoreboardViewers => 1;

        public int CueBallViewers => 1;

        public event EventHandler? Stopped
        {
            add { }
            remove { }
        }

        public event EventHandler? ViewersChanged
        {
            add { }
            remove { }
        }

        public void SetPort(int port) => Port = port;

        public bool Start(GameManager gameManager) => IsRunning;
    }
}
