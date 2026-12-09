using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PoolScoreboard.Controller.Hotkeys;
using PoolScoreboard.Controller.ViewModels;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The CHORDS screen: one row per action, the chord each is on, and a change that reaches the chords in use as it is
/// made. The screen is what the operator has instead of a file to edit, so what it shows has to be what the window will
/// register — a row whose pickers say one chord and whose session holds another is the fault this file is for.
/// </summary>
public sealed class HotkeysWindowTests
{
    /// <summary>
    /// Every action has a row, in the order the actions are declared, and each row shows the chord it is really on. A
    /// missing row is an action nobody can move; a stale one is a chord the operator has already changed.
    /// </summary>
    [Fact]
    public void EveryActionHasItsRowAndItsChordOnTheScreen()
    {
        var chords = new HotkeyChordSettings();
        var viewModel = new HotkeyChordsViewModel(chords);

        var problems = WindowSurface.InWindow<HotkeysWindow, string[]>(
            () => new HotkeysWindow { DataContext = viewModel },
            window =>
            {
                var shown = ChordTexts(window);
                var expected = viewModel.Rows.Select(row => row.ChordText).ToArray();

                return shown.SequenceEqual(expected)
                    ? []
                    : [$"the screen shows {string.Join(", ", shown)} where the chords are {string.Join(", ", expected)}"];
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
        Assert.Equal(Enum.GetValues<GlobalHotkeyAction>().Length, viewModel.Rows.Count);
    }

    /// <summary>
    /// Picking a new key is the whole change: the chord in use moves, the profile is asked to save, and the row says the
    /// chord it is now on. Nobody presses Save, so these three have to happen together.
    /// </summary>
    [Fact]
    public void PickingANewKeyMovesTheChordAndSavesIt()
    {
        var chords = new HotkeyChordSettings();
        var saves = 0;
        var viewModel = new HotkeyChordsViewModel(chords, () => saves++);

        var undo = viewModel.Rows.Single(row => row.Action == GlobalHotkeyAction.Undo);
        undo.SelectedKey = viewModel.KeyChoices.Single(choice => choice.Value == Key.Z);

        Assert.Equal(Key.Z, chords.ChordOf(GlobalHotkeyAction.Undo).Key);
        Assert.Equal("Ctrl+Shift+Z", undo.ChordText);
        Assert.Equal(1, saves);
        Assert.Contains("Saved", viewModel.Status!);
    }

    /// <summary>
    /// A row moved onto another row's chord is refused and changes nothing: Windows would hold only the first
    /// registration, so saving it would leave one action answering nothing at all.
    /// </summary>
    [Fact]
    public void AChordAnotherRowAlreadyHoldsIsRefusedAndChangesNothing()
    {
        var chords = new HotkeyChordSettings();
        var viewModel = new HotkeyChordsViewModel(chords);

        var home = viewModel.Rows.Single(row => row.Action == GlobalHotkeyAction.HomePoint);
        var away = viewModel.Rows.Single(row => row.Action == GlobalHotkeyAction.AwayPoint);
        away.SelectedKey = viewModel.KeyChoices.Single(choice => choice.Value == home.SelectedKey.Value);

        Assert.Equal(GlobalHotkeys.DefaultFor(GlobalHotkeyAction.AwayPoint), chords.ChordOf(GlobalHotkeyAction.AwayPoint));
        Assert.Contains("Home point", viewModel.Status!);
        Assert.Contains("Away point", viewModel.Status!);
    }

    /// <summary>
    /// RESET is the way back from a chord the operator cannot make sense of, so it has to reach every row and the
    /// session with one press.
    /// </summary>
    [Fact]
    public void ResettingPutsEveryChordBackToItsDefault()
    {
        var chords = new HotkeyChordSettings();
        var viewModel = new HotkeyChordsViewModel(chords);

        viewModel.Rows[0].SelectedKey = viewModel.KeyChoices.Single(choice => choice.Value == Key.Z);
        Assert.NotEqual(GlobalHotkeys.Default[0], chords.Chords[0]);

        viewModel.ResetChordsCommand.Execute(null);

        Assert.Equal(GlobalHotkeys.Default, chords.Chords);
        Assert.All(
            viewModel.Rows,
            row => Assert.Equal(
                HotkeyChordText.Format(
                    GlobalHotkeys.DefaultFor(row.Action).Modifiers,
                    GlobalHotkeys.DefaultFor(row.Action).Key),
                row.ChordText));
    }

    private static string[] ChordTexts(Window window) =>
        WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .Where(block => AutomationProperties.GetAutomationId(block) == "ChordText")
            .Select(block => block.Text)
            .ToArray();
}
