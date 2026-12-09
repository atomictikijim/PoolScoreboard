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

    /// <summary>
    /// What the screen offers, and what it says about what it does not: one picker per row and no modifier to pick, since
    /// every chord is Ctrl+Shift — and the sentence naming Ctrl alone as undo, copy and paste, because an operator who
    /// does not know why it is missing will look for it. The screen is the only place that answer can be given.
    /// </summary>
    [Fact]
    public void TheScreenOffersOnlyTheKeyAndSaysWhatCtrlAloneWouldTake()
    {
        var chords = new HotkeyChordSettings();
        var viewModel = new HotkeyChordsViewModel(chords);

        var problems = WindowSurface.InWindow<HotkeysWindow, string[]>(
            () => new HotkeysWindow { DataContext = viewModel },
            window =>
            {
                var content = (FrameworkElement)window.Content;
                var pickers = WindowSurface.Descendants(content).OfType<ComboBox>().Count();

                // The rule's own paragraph, not whatever text the screen happens to carry: the status line repeats the
                // sentence until the first change and would hide its absence here.
                var rule = WindowSurface.TextBlocks(content)
                    .FirstOrDefault(block => AutomationProperties.GetAutomationId(block) == "ChordRule");

                var found = new List<string>();

                if (pickers != viewModel.Rows.Count)
                    found.Add($"the screen has {pickers} pickers for {viewModel.Rows.Count} chords, so something other than the key can be picked");

                if (rule is null)
                    found.Add("the screen has no paragraph stating the chord rule");
                else if (!rule.Text.Contains("Ctrl on its own is not offered"))
                    found.Add("the screen does not say why Ctrl on its own is missing");
                else if (!rule.Text.Contains("copy"))
                    found.Add("the screen does not say what a Ctrl-only chord would take");

                return found.ToArray();
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
        Assert.All(
            viewModel.Rows,
            row => Assert.StartsWith("Ctrl+Shift+", row.ChordText, StringComparison.Ordinal));
    }

    /// <summary>
    /// Dragged to its floor and narrowed to its minimum, the window still shows every row whole: no row is sliced by the
    /// fold and the list has nothing to scroll. A row cut in half reads as a chord that is there and cannot be reached,
    /// and the floor is the one size where that is a decision rather than an accident — so the floor is tall enough for
    /// the whole table at the width where the header and the footer take the most room.
    /// </summary>
    [Fact]
    public void TheFloorShowsEveryRowWhole()
    {
        var viewModel = new HotkeyChordsViewModel(new HotkeyChordSettings());

        var problems = WindowSurface.InWindow<HotkeysWindow, string[]>(
            () => new HotkeysWindow { DataContext = viewModel },
            window =>
            {
                window.Width = window.MinWidth;
                window.Height = window.MinHeight;
                window.UpdateLayout();

                var content = (FrameworkElement)window.Content;
                var view = WindowSurface.Descendants(content).OfType<ScrollViewer>().First();
                var viewBox = WindowSurface.Bounds(view, content);
                var found = new List<string>();

                if (view.ScrollableHeight > 0.5)
                    found.Add($"the list has {Math.Round(view.ScrollableHeight)} to scroll at the floor, so the table does not fit it");

                var rows = (ItemsControl)view.Content;
                for (var index = 0; index < rows.Items.Count; index++)
                {
                    if (rows.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row)
                    {
                        found.Add($"row {index} was not laid out at the floor");
                        continue;
                    }

                    var box = WindowSurface.Bounds(row, content);
                    if (box.Bottom > viewBox.Bottom + 0.5)
                    {
                        found.Add(
                            $"the row for '{viewModel.Rows[index].Label}' ends {Math.Round(box.Bottom)} down and the list's view ends {Math.Round(viewBox.Bottom)}, so the fold cuts it");
                    }
                }

                return found.ToArray();
            });

        Assert.True(problems.Length == 0, string.Join("; ", problems));
    }

    private static string[] ChordTexts(Window window) =>
        WindowSurface.TextBlocks((FrameworkElement)window.Content)
            .Where(block => AutomationProperties.GetAutomationId(block) == "ChordText")
            .Select(block => block.Text)
            .ToArray();
}
