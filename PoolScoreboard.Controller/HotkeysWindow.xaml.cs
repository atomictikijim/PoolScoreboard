using System.Windows;

namespace PoolScoreboard.Controller;

/// <summary>
/// The global chords, on a screen of their own, opened from <b>CHORDS</b> beside the setup screen's LOOK button.
/// <para>
/// It binds the view model it is handed rather than the setup screen's, because a chord is not game state: what it
/// writes is the one object the window registers from and the profile is saved with. Every change applies as it is
/// made, so there is no OK to press and closing it commits nothing and loses nothing.
/// </para>
/// </summary>
public partial class HotkeysWindow : Window
{
    public HotkeysWindow() => InitializeComponent();
}
