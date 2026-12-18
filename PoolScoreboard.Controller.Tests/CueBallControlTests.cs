using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The live view's cue-ball pad: the contact point the OBS page has always set, now in the Controller so an operator
/// mid-shot does not have to leave for OBS's Interact window. The pad and the page write the one
/// <c>GameState.CueBallSpin</c>, and the dot on the screen follows the state whichever side set it.
/// </summary>
public sealed class CueBallControlTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "poolscoreboard-cueball-tests", Guid.NewGuid().ToString("n"));

    private GameViewModel BuildViewModel(GameManager manager) =>
        new(manager, persist: null, overlaySession: null, new PlayerRosterStore(_root), dispatcher: null, owner: null,
            new MatchHistoryStore(_root), presetStore: new SetupPresetStore(_root));

    [Fact]
    public void ThePadSetsTheContactPoint_AndAPointClearsIt()
    {
        var manager = new GameManager();
        var viewModel = BuildViewModel(manager);
        viewModel.StartMatchCommand.Execute(null);

        viewModel.PlaceCueBallSpinCommand.Execute(new Point(0.25, 0.75));

        var spin = manager.GetStateSnapshot().CueBallSpin;
        Assert.NotNull(spin);
        Assert.Equal(0.25, spin.X, 3);
        Assert.Equal(0.75, spin.Y, 3);
        Assert.True(viewModel.HasCueBallSpin);
        Assert.Equal(0.25, viewModel.CueBallSpinX, 3);
        Assert.Equal(0.75, viewModel.CueBallSpinY, 3);

        // Core clamps a contact point off the ball, and the screen follows the clamped state rather than the raw click.
        viewModel.PlaceCueBallSpinCommand.Execute(new Point(1.4, -0.2));

        Assert.Equal(1.0, manager.GetStateSnapshot().CueBallSpin!.X, 3);
        Assert.Equal(0.0, manager.GetStateSnapshot().CueBallSpin!.Y, 3);
        Assert.Equal(1.0, viewModel.CueBallSpinX, 3);
        Assert.Equal(0.0, viewModel.CueBallSpinY, 3);

        // A point is the next shot: the same rule the page's dot has always lived by.
        viewModel.AddHomePointCommand.Execute(null);

        Assert.Null(manager.GetStateSnapshot().CueBallSpin);
        Assert.False(viewModel.HasCueBallSpin);
    }

    [Fact]
    public void TheClearCommandRemovesItEarly()
    {
        var manager = new GameManager();
        var viewModel = BuildViewModel(manager);
        viewModel.StartMatchCommand.Execute(null);
        manager.SetCueBallSpin(0.4, 0.6);
        Assert.True(viewModel.HasCueBallSpin);

        viewModel.ClearCueBallSpinCommand.Execute(null);

        Assert.Null(manager.GetStateSnapshot().CueBallSpin);
        Assert.False(viewModel.HasCueBallSpin);
    }

    [Fact]
    public void AContactPointSetByTheOverlayPageReachesThePad()
    {
        // The page writes state directly over HTTP, so a dot set there has to arrive through the same state change
        // the pad's own clicks use.
        var manager = new GameManager();
        var viewModel = BuildViewModel(manager);
        viewModel.StartMatchCommand.Execute(null);

        manager.SetCueBallSpin(0.2, 0.8);

        Assert.True(viewModel.HasCueBallSpin);
        Assert.Equal(0.2, viewModel.CueBallSpinX, 3);
        Assert.Equal(0.8, viewModel.CueBallSpinY, 3);

        manager.ClearCueBallSpin();

        Assert.False(viewModel.HasCueBallSpin);
    }

    [Fact]
    public void AClickMapsToThePageContactPoint_AndIsPulledOntoTheRim()
    {
        var centre = CueBallContact.FromClick(32, 32, 64);
        Assert.Equal(0.5, centre.X, 3);
        Assert.Equal(0.5, centre.Y, 3);

        // Inside the circle a click maps straight to the fraction of the ball the OBS page sends.
        var inside = CueBallContact.FromClick(48, 16, 64);
        Assert.Equal(0.75, inside.X, 3);
        Assert.Equal(0.25, inside.Y, 3);

        // A corner click is outside the circle: it lands on the rim in that direction, not off the sphere.
        var corner = CueBallContact.FromClick(64, 64, 64);
        var dx = corner.X - 0.5;
        var dy = corner.Y - 0.5;
        Assert.Equal(0.5, Math.Sqrt(dx * dx + dy * dy), 3);
        Assert.Equal(corner.X - 0.5, corner.Y - 0.5, 3);

        // A pad that has not been measured yet yields the centre rather than an unplaceable dot.
        var unmeasured = CueBallContact.FromClick(0, 0, 0);
        Assert.Equal(0.5, unmeasured.X, 3);
        Assert.Equal(0.5, unmeasured.Y, 3);
    }

    [Fact]
    public void TheLiveScreenShowsTheDotWhereTheStateHoldsIt_AndAPointTakesItAway()
    {
        var viewModel = ThrowawayLookViewModel.Create();
        viewModel.StartMatchCommand.Execute(null);

        var problems = WindowSurface.InWindow(
            () => new MainWindow(viewModel, new FakeHotkeyRegistration()),
            window =>
            {
                var content = (FrameworkElement)window.Content;
                var pad = WindowSurface.Descendants(content)
                    .OfType<FrameworkElement>()
                    .FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == "CueBallPad");
                var dot = WindowSurface.Descendants(content)
                    .OfType<System.Windows.Shapes.Ellipse>()
                    .FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == "CueBallDot");
                var clear = WindowSurface.Descendants(content)
                    .OfType<Button>()
                    .FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == "CueBallClearButton");

                if (pad is null)
                    return new[] { "the live view has no cue-ball pad" };
                if (dot is null)
                    return new[] { "the live view has no cue-ball dot" };
                if (clear is null)
                    return new[] { "the live view has no cue-ball Clear button" };

                var problems = new List<string>();

                if (!ReferenceEquals(clear.Command, viewModel.ClearCueBallSpinCommand))
                    problems.Add("the cue-ball Clear button is not wired to the clear command");
                if (dot.Visibility == Visibility.Visible)
                    problems.Add("the live view shows a cue-ball dot before any contact point is set");

                viewModel.PlaceCueBallSpinCommand.Execute(new Point(0.25, 0.75));
                window.UpdateLayout();

                if (dot.Visibility != Visibility.Visible)
                    problems.Add("the live view does not show a cue-ball dot after the pad set one");

                // The dot's centre on the contact fraction of the ball, derived from the drawn sizes so a pad or a
                // dot resized without the markup's offset parameter fails here instead of landing off its point.
                var expectedLeft = 0.25 * pad.ActualWidth - dot.ActualWidth / 2;
                var expectedTop = 0.75 * pad.ActualHeight - dot.ActualHeight / 2;
                if (Math.Abs(Canvas.GetLeft(dot) - expectedLeft) > 0.51)
                    problems.Add(
                        $"the cue-ball dot is at {Canvas.GetLeft(dot)} across where the contact point puts it at {expectedLeft}");
                if (Math.Abs(Canvas.GetTop(dot) - expectedTop) > 0.51)
                    problems.Add(
                        $"the cue-ball dot is at {Canvas.GetTop(dot)} down where the contact point puts it at {expectedTop}");

                viewModel.AddHomePointCommand.Execute(null);
                window.UpdateLayout();

                if (dot.Visibility == Visibility.Visible)
                    problems.Add("the cue-ball dot is still on the live view after a point was scored");

                viewModel.PlaceCueBallSpinCommand.Execute(new Point(0.5, 0.5));
                window.UpdateLayout();
                viewModel.ClearCueBallSpinCommand.Execute(null);
                window.UpdateLayout();

                if (dot.Visibility == Visibility.Visible)
                    problems.Add("the cue-ball dot is still on the live view after Clear");
                if (viewModel.HasCueBallSpin)
                    problems.Add("the view model still holds a cue-ball contact point after Clear");

                return problems.ToArray();
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
