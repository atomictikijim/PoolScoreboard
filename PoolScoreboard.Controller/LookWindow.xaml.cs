using System.Windows;

namespace PoolScoreboard.Controller;

/// <summary>
/// The score bar's whole look — its colours, its light and its shape — on a screen of its own.
/// <para>
/// It is a dialog over the setup screen rather than a second view model: it binds to that screen's own
/// <see cref="ViewModels.GameViewModel"/>, so a colour set here has already gone through <c>GameManager</c> to the
/// overlay by the time the swatch changes, and closing it commits nothing and loses nothing. That is also why the
/// screen has no OK button — there is no draft to accept.
/// </para>
/// </summary>
public partial class LookWindow : Window
{
    public LookWindow() => InitializeComponent();
}
