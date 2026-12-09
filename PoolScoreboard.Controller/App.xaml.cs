using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using PoolScoreboard.Controller.Diagnostics;
using PoolScoreboard.Controller.Hotkeys;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Controller.Startup;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Persistence;
using PoolScoreboard.Overlay;

namespace PoolScoreboard.Controller;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    /// <summary>
    /// The single <see cref="GameManager"/> instance for the app's lifetime, shared between the
    /// WPF UI and the in-process Overlay host so both always read/write the same game state.
    /// </summary>
    public GameManager SharedGameManager { get; } = new();

    private readonly OperatorSettingsStore _settingsStore = new();

    private readonly MatchStateStore _matchStore = new();

    /// <summary>
    /// Coalesces the burst of changes a slider drag or a typed name produces into one file write,
    /// rather than rewriting the settings on every keystroke.
    /// </summary>
    /// <summary>How long a burst of changes is gathered into one write of <c>settings.json</c>.</summary>
    internal static readonly TimeSpan SaveDebounce = TimeSpan.FromMilliseconds(750);

    private readonly DispatcherTimer _saveTimer = new() { Interval = SaveDebounce };

    /// <summary>
    /// Keeps <c>match.json</c> in step with the match in progress — debounced, deleted when the state is back at
    /// setup, and restored before the window exists. Its timer and rules live in there rather than here so they can
    /// be tested without an app around them.
    /// </summary>
    private readonly MatchAutosave _matchAutosave;


    /// <summary>
    /// Applies the saved port before anything binds and records the port in use when the profile is saved.
    /// Its rules live in there rather than here so both directions can be tested without a window.
    /// </summary>
    private readonly OverlayPortSettings _overlayPortSettings;

    public App()
    {
        _matchAutosave = new MatchAutosave(SharedGameManager, _matchStore);
        _overlayPortSettings = new OverlayPortSettings(OverlaySession);
    }

    /// <summary>
    /// The overlay host and, when it could not bind, the reason the window shows next to a Retry button.
    /// </summary>
    public OverlayHostSession OverlaySession { get; } = new();

    /// <summary>
    /// The global chords in force: built from the profile read at startup, written by the CHORDS screen, registered by
    /// the window and saved with the profile. Here rather than in the game state because nothing on the overlay reads a
    /// keyboard — the same reason the overlay port lives beside it.
    /// </summary>
    internal HotkeyChordSettings HotkeyChords { get; private set; } = new();

    /// <summary>
    /// Non-null only while this process is the one running Controller. A duplicate launch leaves it null,
    /// asks the running window to come forward and exits before touching any saved state.
    /// </summary>
    private SingleInstanceGuard? _instanceGuard;

    /// <summary>
    /// A warning raised during shutdown has no window left to appear in, so everything written to Trace
    /// (including OverlayHostRunner's give-up warnings) also goes to
    /// <c>%AppData%\PoolScoreboard\controller.log</c> for reading after the fact.
    /// </summary>
    private readonly TraceLogFile _traceLog = new(Path.Combine(AppDataFolder.Root, "controller.log"));

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _traceLog.Attach();

        // Attached before anything reads settings or binds the overlay port: a second copy would share
        // %AppData% with the first (last save wins) and could never host the overlay on 51234 anyway.
        _instanceGuard = SingleInstanceGuard.TryAcquire(
            SingleInstanceGuard.DefaultMutexName,
            SingleInstanceGuard.DefaultActivationName,
            FocusRunningWindow);

        if (_instanceGuard == null)
        {
            // The running instance owns the profile, so this launch must not restore or save anything; say
            // why it is going away and leave.
            Trace.TraceWarning(
                "Another PoolScoreboard Controller is already running; it was brought to the front and this " +
                "launch will exit.");
            Shutdown(0);
            return;
        }

        // From here on a crash explains itself in the log instead of leaving it ending at whatever warning
        // came before. None of these marks the exception handled: the app still fails exactly as it did,
        // the difference is that it now says what failed. The AppDomain handler skips the UI failure it
        // already wrote, since one dispatcher exception reaches both.
        DispatcherUnhandledException += (_, args) =>
            UnhandledExceptionLog.RecordUnhandledUi(args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            UnhandledExceptionLog.RecordAppDomainFailure(args.ExceptionObject as Exception, args.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, args) =>
            UnhandledExceptionLog.RecordUnobservedTask(args.Exception);

        // The order the rest of startup depends on lives in StartupWiring, so it can be asserted without a window:
        // the saved port before anything binds, then the profile before a window reads state, then the match in
        // progress, then the overlay host. Its own comment says why each step has to follow the one before.
        // Named, because two of the steps are plain Actions: swapped positionally they still compile, and the result
        // would start the overlay before resuming the match it should be serving. The tests build their own wiring, so
        // nothing but these names holds this call site to its intent.
        // Read once and handed on, so the chords the window registers and the profile it applies are the same read:
        // a second read could land on a file the user just changed, and would clear the store's own refusal.
        var loaded = _settingsStore.Load();
        HotkeyChords = HotkeyChordSettings.FromProfile(loaded?.Profile);

        new StartupWiring(
            loadProfile: () => loaded,
            applyPort: profile => _overlayPortSettings.ApplySavedPort(profile),
            applyProfile: loaded => loaded.Profile.ApplyTo(
                SharedGameManager, loaded.HomeIconDataUri, loaded.AwayIconDataUri),
            resumeMatch: _matchAutosave.Restore,
            startOverlay: () => OverlaySession.Start(SharedGameManager))
            .Run();

        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveOperatorProfile();
        };
    }

    /// <summary>Asks for the profile to be saved shortly, after the current burst of edits.</summary>
    public void RequestProfileSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>
    /// Saves the current profile. Never throws: a locked or full disk shouldn't take the app down
    /// mid-stream, and the store logs the failure so a run whose settings went unsaved says so.
    /// </summary>
    public void SaveOperatorProfile()
    {
        _saveTimer.Stop();

        var state = SharedGameManager.GetStateSnapshot();
        var profile = OperatorProfile.Capture(state);

        // Not in the snapshot: the port belongs to the host, and the session is what knows which one is in use.
        _overlayPortSettings.RecordPortInUse(profile);

        // The chords are the window's, for the same reason: nothing in the snapshot holds a keyboard.
        profile.Hotkeys = HotkeyChords.ToProfile();

        _settingsStore.TrySave(profile, state.Player1.EndCapIcon, state.Player2.EndCapIcon);
    }

    /// <summary>
    /// Runs on a thread-pool thread when another launch asks for the window. Activate alone does not always
    /// raise a window that is already behind another app, so the topmost flip forces it forward without
    /// leaving it pinned.
    /// </summary>
    private void FocusRunningWindow()
    {
        var dispatcher = Dispatcher;

        // A second launch can arrive while this instance is closing. This runs on a pool thread, so posting
        // to a dispatcher that has already begun shutting down would throw there and take the process down
        // with an error instead of letting it exit cleanly.
        if (dispatcher.HasShutdownStarted)
            return;

        try
        {
            dispatcher.BeginInvoke(() =>
            {
                if (MainWindow is not { IsLoaded: true } window)
                    return;

                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;

                window.Activate();
                window.Topmost = true;
                window.Topmost = false;
            });
        }
        catch (InvalidOperationException)
        {
            // Shutdown began between the check and the post; the signal is simply dropped.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var guard = _instanceGuard;
        if (guard == null)
        {
            // A duplicate launch never restored the profile, so saving here would replace the running
            // instance's settings with defaults. It has no host to stop either.
            _traceLog.Dispose();
            base.OnExit(e);
            return;
        }

        SaveOperatorProfile();

        // The debounced snapshot may not have run yet, and the last point scored is exactly what has to
        // survive a crash or a forced restart.
        _matchAutosave.SaveNow();

        try
        {
            // Off the UI thread, or the host's shutdown continuations would be queued to the Dispatcher
            // this method is blocking — see OverlayHostRunner for why that deadlocks the process.
            OverlaySession.Stop(TimeSpan.FromSeconds(2));
        }
        finally
        {
            // Log last, so a warning from the stop above still reaches the file (the writer flushes per
            // line), and in a finally so an unexpected throw can't leave the log handle open.
            _matchAutosave.Dispose();
            guard.Dispose();
            _traceLog.Dispose();
        }

        base.OnExit(e);
    }
}
