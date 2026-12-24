using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoolScoreboard.Controller.Hotkeys;
using PoolScoreboard.Controller.Persistence;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Enums;
using PoolScoreboard.Core.Models;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.ViewModels;

public partial class GameViewModel : ObservableObject
{
    /// <summary>How often the header's clock readout is recomputed while a clock is showing; see the timer below.</summary>
    internal static readonly TimeSpan ReadoutRefresh = TimeSpan.FromMilliseconds(250);

    private static readonly Dictionary<int, string> BaseBallColorHex = new()
    {
        [1] = "#F2C200",
        [2] = "#1D4E9B",
        [3] = "#C0392B",
        [4] = "#6C3483",
        [5] = "#E07B27",
        [6] = "#1E8449",
        [7] = "#7B241C",
        [8] = "#111111"
    };

    private readonly GameManager _gameManager;
    private readonly Action? _persist;

    /// <summary>
    /// The global chords the CHORDS screen writes. The window passes the one <see cref="App"/> owns, so what the screen
    /// changes is what the session registers and what the next save writes; a test gets its own.
    /// </summary>
    private readonly HotkeyChordSettings _hotkeyChords;
    private readonly IOverlaySession? _overlaySession;
    private readonly PlayerRosterStore _rosterStore;

    /// <summary>
    /// The recorded matches: what the save button files into and what the History window reads. A path, not a
    /// cache, so handing the same folder a second instance reads what the first wrote.
    /// </summary>
    private readonly MatchHistoryStore _historyStore;

    /// <summary>
    /// The saved setups the Match Setup picker offers — a look, a game type, a Race-To mode, both clock lengths and
    /// a port, saved under a name. A path rather than a cache, so a second instance handed the same folder reads
    /// what the first wrote.
    /// </summary>
    private readonly SetupPresetStore _presetStore;

    /// <summary>
    /// The match whose record has already been looked for in the history, so a won match costs one file read — at
    /// the moment it is won — rather than one per state change while its banner is up.
    /// </summary>
    private string? _historyCheckedMatchId;

    /// <summary>
    /// Where game-state events are marshalled to. Supplied rather than read from
    /// <see cref="Application.Current"/>: a test has no running app and wants the handlers to run inline, which
    /// is what null means here.
    /// </summary>
    private readonly Dispatcher? _dispatcher;

    /// <summary>Owner for the dialogs this view model opens; null when there is no window (tests).</summary>
    private readonly Window? _owner;

    /// <summary>
    /// What "now" means to the live view's shot-clock readout. Injected for the same reason
    /// <see cref="GameManager"/> takes one: a test can say exactly how much time is left rather than sleep for it.
    /// </summary>
    private readonly Func<DateTimeOffset> _clock;
    private readonly PlayerRoster _roster;

    /// <summary>
    /// What the picker is offering. Reloaded from the file after every save and delete rather than patched in memory,
    /// so what the screen lists is exactly what the next launch will read.
    /// </summary>
    private PresetLibrary _presets;

    /// <summary>True while the list is being rebuilt, so assigning the selection does not re-apply a preset.</summary>
    private bool _refreshingPresets;

    /// <summary>The saved players both sides' pickers bind to, most recently used first.</summary>
    public ObservableCollection<SavedPlayerOption> SavedPlayers { get; } = new();

    /// <summary>
    /// True while the constructor copies the restored profile into the properties below. The change
    /// handlers are suppressed for that window: those values came out of GameManager, so pushing them
    /// back would be a burst of no-op mutations (and would persist a file for each one).
    /// </summary>
    private bool _restoring;
    private readonly Dictionary<int, BallItemViewModel> _allBalls = new();

    // --- Match setup (editable before the match starts) ---

    [ObservableProperty]
    private GameType selectedGameType = GameType.NineBall;

    [ObservableProperty]
    private RaceToMode selectedRaceToMode = RaceToMode.Single;

    /// <summary>
    /// How long a shot gets, chosen on this screen and carried into the match it starts. Clamped by
    /// <see cref="GameManager.SetShotClockLengths" />, so a slipped digit leaves a usable clock.
    /// </summary>
    [ObservableProperty]
    private int shotClockSeconds = GameState.DefaultShotClockSeconds;

    /// <summary>What calling an extension adds — the whole of the bonus, since a player gets one per rack.</summary>
    [ObservableProperty]
    private int shotClockExtensionSeconds = GameState.DefaultShotClockExtensionSeconds;

    /// <summary>
    /// How the running clock is drawn on the overlay: numbers, or a line that drains and turns red in its last five
    /// seconds. A display choice, so it can be flipped mid-match like the show/hide toggles beside it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShotClockDisplayButtonText))]
    private ShotClockDisplay shotClockDisplay = ShotClockDisplay.Time;

    /// <summary>What the toggle is currently set to, so the button says which drawing is on screen.</summary>
    public string ShotClockDisplayButtonText =>
        ShotClockDisplay == ShotClockDisplay.Time ? "Shot Clock: Time" : "Shot Clock: Line";

    /// <summary>
    /// Whether the overlay marks itself once its stream has been dead for a few seconds. A look setting, so it works
    /// mid-match and is saved with the profile.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StaleCueButtonText))]
    private bool staleCueEnabled;

    /// <summary>What the toggle is set to, so the button says whether a dead stream is being marked.</summary>
    public string StaleCueButtonText => StaleCueEnabled ? "Stale Cue: On" : "Stale Cue: Off";

    /// <summary>The names of the saved setups, alphabetically — what the picker on Match Setup offers.</summary>
    public ObservableCollection<string> PresetNames { get; } = new();

    /// <summary>
    /// The saved setup picked in that list. Setting it applies what it holds: every value goes through the screen's own
    /// properties, the ones an operator's edit goes through, so the ball layout, the preview, the clock lengths and
    /// GameManager's state cannot end up disagreeing with what is on screen.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeletePresetCommand))]
    private string? selectedPreset;

    /// <summary>
    /// The name a save writes to. Blank cannot be saved, which is what the SAVE PRESET button is enabled on.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SavePresetCommand))]
    private string presetName = string.Empty;

    /// <summary>
    /// What the last preset action did, or why it did nothing. A line of text rather than a dialog: this is mid-setup,
    /// and nothing here should have to be dismissed.
    /// </summary>
    [ObservableProperty]
    private string? presetStatus;

    [ObservableProperty]
    private PlayerViewModel? homePlayer;

    [ObservableProperty]
    private PlayerViewModel? awayPlayer;

    [ObservableProperty]
    private string homeBackgroundColor = "#1a2332";

    [ObservableProperty]
    private string awayBackgroundColor = "#1a2332";

    [ObservableProperty]
    private string homeAccentColor = "#00d4ff";

    [ObservableProperty]
    private string awayAccentColor = "#00d4ff";

    [ObservableProperty]
    private string homeTextColor = "#f0f0f0";

    [ObservableProperty]
    private string awayTextColor = "#f0f0f0";

    [ObservableProperty]
    private string centerBackgroundColor = "#000000";

    [ObservableProperty]
    private string centerTextColor = "#ffffff";

    /// <summary>
    /// Each half's light: the colour its fill is lifted by at the lit end, and its stretch of the bar's rim with it. A
    /// pair, because the halves are lit separately; the direction and depth stay single. White is the neutral lift the
    /// fills had before the light could be coloured.
    /// </summary>
    [ObservableProperty]
    private string homeLightColor = "#ffffff";

    [ObservableProperty]
    private string awayLightColor = "#ffffff";

    [ObservableProperty]
    private int cornerRoundness = 100;

    [ObservableProperty]
    private int skewAngleDegrees;

    [ObservableProperty]
    private int gradientAngleDegrees = 180;

    [ObservableProperty]
    private int gradientDepthPercent = 50;

    [ObservableProperty]
    private int overallScale = 100;

    [ObservableProperty]
    private bool glossyFinish = true;

    [ObservableProperty]
    private EndCapStyle selectedEndCapStyle = EndCapStyle.Dot;

    [ObservableProperty]
    private ShooterIndicatorStyle selectedShooterIndicatorStyle = ShooterIndicatorStyle.Glow;

    /// <summary>
    /// Whether the Roundness slider can be used: a lean squares the bar's own ends, so while a skew is set the slider
    /// that would round them is taken away rather than left looking as though it still shaped them. The value is
    /// kept, because it still rounds the badges, the caps and the clock, and is what the ends return to at zero.
    /// </summary>
    public bool CanSetCornerRoundness => SkewAngleDegrees == 0;

    /// <summary>
    /// Whether the two light sliders can be used: Glossy Finish is what chooses a gradient over a flat fill, so with it
    /// off they shape nothing. Their values are kept, so switching the finish back on returns the light the operator set
    /// rather than a default.
    /// </summary>
    public bool CanSetGradient => GlossyFinish;

    [ObservableProperty]
    private bool gameInitialized = false;

    // --- Live game state (mirrored from GameManager once the match starts) ---

    [ObservableProperty]
    private int homeScore;

    [ObservableProperty]
    private int awayScore;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentShooterButtonText))]
    private bool homeIsCurrentShooter = true;

    public string CurrentShooterButtonText => HomeIsCurrentShooter ? "HOME Shooting" : "AWAY Shooting";

    [ObservableProperty]
    private BallGroup homeBallGroup = BallGroup.Unassigned;

    [ObservableProperty]
    private BallGroup awayBallGroup = BallGroup.Unassigned;

    [ObservableProperty]
    private IReadOnlyList<BallItemViewModel> numericRowBalls = Array.Empty<BallItemViewModel>();

    [ObservableProperty]
    private IReadOnlyList<BallItemViewModel> homeGroupBalls = Array.Empty<BallItemViewModel>();

    [ObservableProperty]
    private IReadOnlyList<BallItemViewModel> awayGroupBalls = Array.Empty<BallItemViewModel>();

    [ObservableProperty]
    private IReadOnlyList<BallItemViewModel> eightBallItems = Array.Empty<BallItemViewModel>();

    [ObservableProperty]
    private string? winnerAnnouncement;

    /// <summary>
    /// The cue-ball contact point the cue-ball overlay is drawing, as fractions of the ball's width and height
    /// (0..1) — mirrored from state so the live view's pad shows the same dot whether this screen, the OBS page or
    /// a resumed state put it there. <see cref="HasCueBallSpin"/> says whether there is a dot at all.
    /// </summary>
    [ObservableProperty]
    private double cueBallSpinX = 0.5;

    [ObservableProperty]
    private double cueBallSpinY = 0.5;

    [ObservableProperty]
    private bool hasCueBallSpin;

    /// <summary>
    /// The one line that says a relaunch brought a match back from a file — "<c>Resumed the match from 21:14 — RESET to
    /// start fresh.</c>" — and null when this session set its own match up. A resume is silent, which is right after a
    /// crash and wrong eight hours later: without this, a match left on screen last night reads as one just started.
    /// </summary>
    [ObservableProperty]
    private string? resumeNotice;

    /// <summary>
    /// Whether that line is on the live view. Its own flag rather than the text, because the sentence that clears it says
    /// nothing about the words it was drawn with.
    /// </summary>
    [ObservableProperty]
    private bool showResumeNotice;

    [ObservableProperty]
    private bool scoreBarVisible = true;

    [ObservableProperty]
    private bool ballTrackerVisible = true;

    [ObservableProperty]
    private bool winnerBannerVisible = true;

    /// <summary>
    /// What the shot clock is doing, for the operator: "<c>0:32 · running</c>", "<c>0:40 · waiting</c>" after a new
    /// rack, or "<c>0:00 · time up</c>". Null when there is no clock at all, which is what hides the readout.
    /// </summary>
    [ObservableProperty]
    private string? shotClockReadout;

    /// <summary>Whether there is a clock to read out at all — running, waiting, or run out.</summary>
    [ObservableProperty]
    private bool shotClockReadoutVisible;

    /// <summary>
    /// Who still has their one extension this rack — "<c>Home: 1 left</c>" or "<c>Alice: used</c>" — beside the
    /// readout. A second call from a player who has already spent theirs does nothing at all, silently, so the
    /// operator has to be able to see it before pressing CALL EXTENSION rather than after.
    /// </summary>
    [ObservableProperty]
    private string? homeExtensionStatus;

    [ObservableProperty]
    private string? awayExtensionStatus;

    /// <summary>Whether each side has spent theirs, which is what dims their chip rather than any string matching.</summary>
    [ObservableProperty]
    private bool homeExtensionUsed;

    [ObservableProperty]
    private bool awayExtensionUsed;

    /// <summary>
    /// Whether the player at the table can still call their extension, which is what greys CALL EXTENSION out and
    /// takes the <c>E</c> key with it. Core already refuses a second call; the point of this is that the operator
    /// was pressing a button that silently did nothing, so the press should not be available to make.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExtendShotClockCommand))]
    private bool canCallExtension;

    /// <summary>
    /// Whether there is a clock to freeze or unfreeze — one counting, or one already held. False while the clock
    /// is hidden or waiting at its full length after a new rack, where a pause would mean nothing: the button and
    /// the key are then unavailable rather than silently ignored.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseShotClockCommand))]
    private bool canPauseShotClock;

    /// <summary>"PAUSE" while the clock is counting, "RESUME" while it is held — one button, because it is one
    /// decision half a second apart.</summary>
    [ObservableProperty]
    private string shotClockPauseButtonText = "PAUSE";

    /// <summary>The clock the readout describes, kept from the last state so the tick can re-read it every quarter second.</summary>
    private DateTimeOffset? _shotClockEndsAt;
    private bool _shotClockArmed;
    private bool _shotClockPaused;
    private double _shotClockPausedSeconds;
    private int _shotClockSeconds = GameState.DefaultShotClockSeconds;

    /// <summary>
    /// Where the overlay is served, so the operator can move it when another program already holds the usual port
    /// instead of losing the overlay for the session. 1024-65535 only; a value outside that snaps back to the one
    /// the host is actually on.
    /// </summary>
    [ObservableProperty]
    private int overlayPort = OperatorProfile.DefaultOverlayPort;

    /// <summary>The base address the Help window lists, so it never names a port the app is not serving on.</summary>
    public string OverlayBaseUrl => $"http://127.0.0.1:{OverlayPort}";

    /// <summary>
    /// Set while the overlay host is not serving: the main window shows this reason beside a Retry button, so
    /// a failed start — or a host that died mid-session — is visible instead of only being a line in the log.
    /// </summary>
    [ObservableProperty]
    private string? overlayStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverlayViewers))]
    private bool overlayIsOffline;

    /// <summary>
    /// Who is really watching, as one line in the top bar: the scoreboard pages and the cue-ball pages connected to
    /// their streams. The server being up says nothing about OBS — a browser source that never loaded answers exactly
    /// like a working one — and the count is the only evidence the operator can see before a point fails to appear.
    /// Pressing on a source is not visible here: a page OBS keeps loaded while the scene is hidden still counts.
    /// </summary>
    [ObservableProperty]
    private string? overlayViewersText;

    /// <summary>True while one of the two pages has no connection, so the line can be shown in the warning colour.</summary>
    [ObservableProperty]
    private bool overlayViewersMissing;

    /// <summary>
    /// Whether the line belongs on screen at all: nothing to say without a session (the shape most tests build), and
    /// nothing worth saying while the banner already explains that the overlay is off.
    /// </summary>
    public bool ShowOverlayViewers => _overlaySession != null && !OverlayIsOffline;

    /// <summary>True once the match has a winner — the only time its record can be saved.</summary>
    [ObservableProperty]
    private bool matchWon;

    /// <summary>True while the history already holds this match, so the button cannot file it twice.</summary>
    [ObservableProperty]
    private bool matchSaved;

    /// <summary>
    /// What the save button enables on: a finished match the history does not hold. The win files itself, so this is
    /// true only after a write that failed — the one case where the operator has something left to do.
    /// </summary>
    public bool CanSaveMatch => MatchWon && !MatchSaved;

    public bool IsEightBall => SelectedGameType == GameType.EightBall;

    public bool IsSplitRaceTo => SelectedRaceToMode == RaceToMode.Split;

    /// <summary>
    /// The one constructor, wired by <see cref="MainWindow"/>: it passes its own window and dispatcher, and tests
    /// pass a roster store rooted in a throwaway folder and no dispatcher, which means "apply state changes
    /// inline". Nothing here reads <see cref="Application.Current"/>, so a view model can be built without a
    /// running app — which is what makes the state the screen shows for a fresh launch or a resumed match
    /// assertable.
    /// <para>
    /// Internal on purpose: a caller that left the dispatcher out would get a view model writing WPF-bound state
    /// from whatever thread raised the event, the Kestrel control API's threads included.
    /// </para>
    /// </summary>
    internal GameViewModel(
        GameManager gameManager,
        Action? persist,
        IOverlaySession? overlaySession,
        PlayerRosterStore rosterStore,
        Dispatcher? dispatcher,
        Window? owner,
        MatchHistoryStore? historyStore = null,
        Func<DateTimeOffset>? clock = null,
        SetupPresetStore? presetStore = null,
        HotkeyChordSettings? hotkeyChords = null)
    {
        _gameManager = gameManager;
        _persist = persist;
        _hotkeyChords = hotkeyChords ?? new HotkeyChordSettings();
        _overlaySession = overlaySession;
        _rosterStore = rosterStore;
        _historyStore = historyStore ?? new MatchHistoryStore();
        _presetStore = presetStore ?? new SetupPresetStore();
        _presets = _presetStore.Load();
        _dispatcher = dispatcher;
        _owner = owner;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _gameManager.GameStateChanged += OnGameStateChanged;

        // The host can stop serving after a successful start too, and the session probes for that, so the
        // banner is not left showing a stale "serving" state for the rest of the match.
        if (_overlaySession != null)
        {
            _overlaySession.Stopped += OnOverlayStopped;

            // A page connecting changes no game state, so nothing else in the app would notice it.
            _overlaySession.ViewersChanged += OnOverlayViewersChanged;
        }

        // The deadline is one instant, so nothing is raised between the start of a shot and its end: the readout
        // has to tick on its own, the same way the overlay page does, or the operator would read a number that
        // only moves when something else changes. No dispatcher means no window (tests), which drive the refresh
        // directly instead.
        if (_dispatcher != null)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = ReadoutRefresh
            };
            timer.Tick += (_, _) => RefreshShotClockReadout();
            timer.Start();
        }

        // Start from whatever GameManager already holds: App restores the saved operator profile into
        // it before this window exists, so the screen has to show those values rather than defaults.
        // The change handlers are suppressed via _restoring below — state already agrees, so pushing
        // each property back through SetColorTheme/SetScoreboardStyle would only re-raise it.
        _roster = _rosterStore.Load();

        // The saved port was handed to the session before this window existed; showing it here means the field and
        // the Help window name the address the overlay really answers on.
        OverlayPort = _overlaySession?.Port ?? OperatorProfile.DefaultOverlayPort;

        // The saved profile wrote the last setup's game type, Race-To mode and clock lengths into state before this
        // window existed, and a resumed match carries its own; this screen, the ball layout and the overlay preview
        // all read them back from state. A fresh state holds the same defaults the screen opens on.
        var restored = _gameManager.GetStateSnapshot();

        _restoring = true;
        try
        {
            ApplyRestoredLook(restored);
        }
        finally
        {
            _restoring = false;
        }

        BuildBalls();

        // The game type and Race-To mode are always taken from state — the saved profile put the last setup's
        // choices there, and a resumed match put its own there. Set after the balls exist: both change handlers
        // refresh the ball layout, which reads them. The handlers are suppressed for persistence here, because
        // nothing was changed by the operator.
        var resumed = restored.IsGameActive || restored.Winner != null;
        _restoring = true;
        try
        {
            SelectedGameType = restored.GameType;
            SelectedRaceToMode = restored.RaceToMode;
        }
        finally
        {
            _restoring = false;
        }

        SetupPlayers(restored);
        RefreshSavedPlayers();
        RefreshPresetNames(selected: null);
        ApplyMatchPreview();

        // A resumed match arrives with scores, groups, pocketed balls and a shooter already set, and nothing
        // raises an event until the operator touches something — so the live view is filled here from the same
        // snapshot the event handlers use. A state at setup has nothing beyond the preview pushed above.
        if (resumed)
            ApplyGameState(restored);
        else
            RefreshBallLayout();

        // Said once, at the only moment a match can have come from a file: App resumes it before this window is built,
        // so a match already running here outlived the last session. Last of the startup reads, because the line is
        // about the state the screen was just filled from rather than about anything a binding pushes back.
        if (resumed)
            AnnounceResume(restored);

        RefreshOverlayStatus();
        RefreshOverlayViewers();
    }

    private void ApplyRestoredLook(GameState restored)
    {
        HomeBackgroundColor = restored.ColorTheme.HomeBackground;
        AwayBackgroundColor = restored.ColorTheme.AwayBackground;
        HomeAccentColor = restored.ColorTheme.HomeAccent;
        AwayAccentColor = restored.ColorTheme.AwayAccent;
        HomeTextColor = restored.ColorTheme.HomeText;
        AwayTextColor = restored.ColorTheme.AwayText;
        CenterBackgroundColor = restored.ColorTheme.CenterBackground;
        CenterTextColor = restored.ColorTheme.CenterText;
        HomeLightColor = restored.ColorTheme.HomeLight;
        AwayLightColor = restored.ColorTheme.AwayLight;

        CornerRoundness = restored.ScoreboardStyle.CornerRoundness;
        SkewAngleDegrees = restored.ScoreboardStyle.SkewAngleDegrees;
        GradientAngleDegrees = restored.ScoreboardStyle.GradientAngleDegrees;
        GradientDepthPercent = restored.ScoreboardStyle.GradientDepthPercent;
        OverallScale = restored.ScoreboardStyle.OverallScale;
        GlossyFinish = restored.ScoreboardStyle.GlossyFinish;
        SelectedEndCapStyle = restored.ScoreboardStyle.EndCapStyle;
        SelectedShooterIndicatorStyle = restored.ScoreboardStyle.ShooterIndicatorStyle;

        ScoreBarVisible = restored.Visibility.ScoreBarVisible;
        BallTrackerVisible = restored.Visibility.BallTrackerVisible;
        WinnerBannerVisible = restored.Visibility.WinnerBannerVisible;

        // A resumed match carries the lengths it was started with, so the fields show what the clock will really
        // use rather than the defaults a fresh state would have offered.
        ShotClockSeconds = restored.ShotClockSeconds;
        ShotClockExtensionSeconds = restored.ShotClockExtensionSeconds;
        ShotClockDisplay = restored.ShotClockDisplay;
    }

    partial void OnSelectedGameTypeChanged(GameType oldValue, GameType newValue)
    {
        OnPropertyChanged(nameof(IsEightBall));
        RefreshBallLayout();
        ApplyMatchPreview();

        // Part of the saved profile now: a change made here is written on the same debounce as the look.
        if (!_restoring)
            _persist?.Invoke();
    }

    partial void OnSelectedRaceToModeChanged(RaceToMode oldValue, RaceToMode newValue)
    {
        OnPropertyChanged(nameof(IsSplitRaceTo));

        if (newValue == RaceToMode.Single && HomePlayer != null && AwayPlayer != null)
        {
            AwayPlayer.RaceToTarget = HomePlayer.RaceToTarget;
        }

        ApplyMatchPreview();

        if (!_restoring)
            _persist?.Invoke();
    }

    private void ApplyMatchPreview() => _gameManager.SetMatchPreview(SelectedGameType, SelectedRaceToMode);

    partial void OnShotClockSecondsChanged(int oldValue, int newValue) => ApplyShotClockLengths();

    partial void OnShotClockExtensionSecondsChanged(int oldValue, int newValue) => ApplyShotClockLengths();

    private void ApplyShotClockLengths()
    {
        if (_restoring)
            return;

        // Both together: either field's change is the same two-number setup write, and sending the other one
        // along costs nothing while a missing one would leave the clock on a length the screen does not show.
        _gameManager.SetShotClockLengths(ShotClockSeconds, ShotClockExtensionSeconds);

        // GameManager clamps rather than refuses, so a typo would otherwise leave the field claiming one length
        // while the clock counted down another. Showing back what it accepted — on leaving the field, which is
        // when these bind — makes that visible. Writing a property from its own change handler re-enters once with
        // an in-range value, which then agrees with state and stops.
        var accepted = _gameManager.GetStateSnapshot();
        var snapped = false;

        if (accepted.ShotClockSeconds != ShotClockSeconds)
        {
            ShotClockSeconds = accepted.ShotClockSeconds;
            snapped = true;
        }

        if (accepted.ShotClockExtensionSeconds != ShotClockExtensionSeconds)
        {
            ShotClockExtensionSeconds = accepted.ShotClockExtensionSeconds;
            snapped = true;
        }

        // Both lengths are saved with the profile; the re-entrant call a snapped value makes saves them once.
        if (!snapped)
            _persist?.Invoke();
    }

    partial void OnHomeBackgroundColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnAwayBackgroundColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnHomeAccentColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnAwayAccentColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnHomeTextColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnAwayTextColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnCenterBackgroundColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnCenterTextColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnHomeLightColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    partial void OnAwayLightColorChanged(string? oldValue, string newValue) => ApplyColorTheme();

    private void ApplyColorTheme()
    {
        if (_restoring)
            return;

        _gameManager.SetColorTheme(new ColorTheme
        {
            HomeBackground = HomeBackgroundColor,
            AwayBackground = AwayBackgroundColor,
            HomeAccent = HomeAccentColor,
            AwayAccent = AwayAccentColor,
            HomeText = HomeTextColor,
            AwayText = AwayTextColor,
            CenterBackground = CenterBackgroundColor,
            CenterText = CenterTextColor,
            HomeLight = HomeLightColor,
            AwayLight = AwayLightColor
        });

        _persist?.Invoke();
    }

    [RelayCommand]
    private void PickColor(string? colorKey)
    {
        if (colorKey == null)
            return;

        var current = colorKey switch
        {
            "HomeBackground" => HomeBackgroundColor,
            "AwayBackground" => AwayBackgroundColor,
            "HomeAccent" => HomeAccentColor,
            "AwayAccent" => AwayAccentColor,
            "HomeText" => HomeTextColor,
            "AwayText" => AwayTextColor,
            "CenterBackground" => CenterBackgroundColor,
            "CenterText" => CenterTextColor,
            "HomeLight" => HomeLightColor,
            "AwayLight" => AwayLightColor,
            _ => (string?)null
        };
        if (current == null)
            return;

        using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(current);
            dialog.Color = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
        }
        catch (Exception)
        {
            // Operator is mid-edit of the hex value; open the dialog with its own default instead.
        }

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return;

        var hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        switch (colorKey)
        {
            case "HomeBackground": HomeBackgroundColor = hex; break;
            case "AwayBackground": AwayBackgroundColor = hex; break;
            case "HomeAccent": HomeAccentColor = hex; break;
            case "AwayAccent": AwayAccentColor = hex; break;
            case "HomeText": HomeTextColor = hex; break;
            case "AwayText": AwayTextColor = hex; break;
            case "CenterBackground": CenterBackgroundColor = hex; break;
            case "CenterText": CenterTextColor = hex; break;
            case "HomeLight": HomeLightColor = hex; break;
            case "AwayLight": AwayLightColor = hex; break;
        }
    }

    partial void OnCornerRoundnessChanged(int oldValue, int newValue) => ApplyScoreboardStyle();

    partial void OnSkewAngleDegreesChanged(int oldValue, int newValue)
    {
        // Only the slider's availability changes here: the roundness stays where the operator left it, because it
        // still rounds the badges, the caps and the clock, and it is what the bar's ends go back to at zero.
        OnPropertyChanged(nameof(CanSetCornerRoundness));
        ApplyScoreboardStyle();
    }

    partial void OnGradientAngleDegreesChanged(int oldValue, int newValue) => ApplyScoreboardStyle();

    partial void OnGradientDepthPercentChanged(int oldValue, int newValue) => ApplyScoreboardStyle();

    partial void OnOverallScaleChanged(int oldValue, int newValue) => ApplyScoreboardStyle();

    partial void OnGlossyFinishChanged(bool oldValue, bool newValue)
    {
        // The finish is what makes the light sliders shape anything, so it decides whether they are available.
        OnPropertyChanged(nameof(CanSetGradient));
        ApplyScoreboardStyle();
    }

    partial void OnSelectedEndCapStyleChanged(EndCapStyle oldValue, EndCapStyle newValue) => ApplyScoreboardStyle();

    partial void OnSelectedShooterIndicatorStyleChanged(ShooterIndicatorStyle oldValue, ShooterIndicatorStyle newValue) => ApplyScoreboardStyle();

    private void ApplyScoreboardStyle()
    {
        if (_restoring)
            return;

        _gameManager.SetScoreboardStyle(new ScoreboardStyle
        {
            CornerRoundness = CornerRoundness,
            SkewAngleDegrees = SkewAngleDegrees,
            GradientAngleDegrees = GradientAngleDegrees,
            GradientDepthPercent = GradientDepthPercent,
            OverallScale = OverallScale,
            GlossyFinish = GlossyFinish,
            EndCapStyle = SelectedEndCapStyle,
            ShooterIndicatorStyle = SelectedShooterIndicatorStyle
        });

        _persist?.Invoke();
    }

    /// <summary>
    /// Tries the overlay host again after a failed start — usually another process held 51234 and has since
    /// gone away. Success clears the banner; failure updates it with the current reason.
    /// </summary>
    [RelayCommand]
    private void RetryOverlay()
    {
        _overlaySession?.Start(_gameManager);
        RefreshOverlayStatus();
    }

    /// <summary>
    /// The host stopped on its own. This runs on whichever thread stopped it (a Kestrel failure), and the
    /// banner is WPF-bound state, so it hops to the UI thread the way game-state events do.
    /// </summary>
    private void OnOverlayStopped(object? sender, EventArgs e)
    {
        var dispatcher = _dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            try
            {
                if (!dispatcher.HasShutdownStarted)
                    dispatcher.BeginInvoke(new Action(RefreshOverlayStatus));
            }
            catch (InvalidOperationException)
            {
                // Shutdown began between the check and the post; the window is going away anyway.
            }

            return;
        }

        RefreshOverlayStatus();
    }

    private void RefreshOverlayStatus()
    {
        if (_overlaySession is { } session && !session.IsRunning)
        {
            OverlayIsOffline = true;
            OverlayStatus = session.FailureReason;
            return;
        }

        OverlayIsOffline = false;
        OverlayStatus = null;
    }

    /// <summary>
    /// Reads the session's two counts into the one line the top bar shows. Both at zero is its own sentence rather than
    /// "scoreboard 0, cue ball 0", because that is the case an operator has to act on: OBS is not watching anything.
    /// </summary>
    private void RefreshOverlayViewers()
    {
        if (_overlaySession is not { } session)
        {
            OverlayViewersText = null;
            OverlayViewersMissing = false;
            return;
        }

        var scoreboard = session.ScoreboardViewers;
        var cueBall = session.CueBallViewers;

        OverlayViewersText = scoreboard == 0 && cueBall == 0
            ? "OBS: no overlay pages connected"
            : $"OBS: scoreboard {scoreboard} · cue ball {cueBall}";
        OverlayViewersMissing = scoreboard == 0 || cueBall == 0;
    }

    /// <summary>
    /// A page connected or went away. That happens on a Kestrel thread, and the line is WPF-bound state, so this hops
    /// to the window's dispatcher the way a stopped host does.
    /// </summary>
    private void OnOverlayViewersChanged(object? sender, EventArgs e)
    {
        var dispatcher = _dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            try
            {
                if (!dispatcher.HasShutdownStarted)
                    dispatcher.BeginInvoke(new Action(RefreshOverlayViewers));
            }
            catch (InvalidOperationException)
            {
                // Shutdown began between the check and the post; the window is going away anyway.
            }

            return;
        }

        RefreshOverlayViewers();
    }

    /// <summary>
    /// The operator changed the port: rebind there and say what happened. A port already in use is not an error to
    /// hide — the host starts, fails, and the banner names the new port and its new holder, with Retry beside it.
    /// </summary>
    partial void OnOverlayPortChanged(int oldValue, int newValue)
    {
        // OverlayBaseUrl is computed from this, so it has to announce its own change — ahead of the return
        // below, because a view model with no session (the shape the tests build) has an address that moves too.
        OnPropertyChanged(nameof(OverlayBaseUrl));

        if (_overlaySession is not { } session)
            return;

        if (!OperatorProfile.IsUsablePort(newValue))
        {
            // The field is the only editor, and a port outside the range cannot be bound without elevation or at
            // all: put back what the session is really using rather than leave the window advertising it.
            OverlayPort = session.Port;
            return;
        }

        if (newValue == session.Port)
            return;

        session.SetPort(newValue);
        session.Start(_gameManager);
        RefreshOverlayStatus();
        _persist?.Invoke();
    }

    // --- Setup presets ---

    /// <summary>Whether there is a name to save under — a preset nobody can pick by name is not a preset.</summary>
    public bool CanSavePreset => SetupPreset.NormalizeName(PresetName).Length > 0;

    /// <summary>Whether there is a picked preset to remove.</summary>
    public bool CanDeletePreset => !string.IsNullOrWhiteSpace(SelectedPreset);

    /// <summary>
    /// Saves what is on screen under the typed name, replacing whatever that name already held. Captured from state
    /// rather than from the properties: the screen has already pushed every edit there, and state is what the overlay
    /// and the shot clock will actually use.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSavePreset))]
    private void SavePreset()
    {
        var name = SetupPreset.NormalizeName(PresetName);
        if (name.Length == 0)
            return;

        var preset = SetupPreset.Capture(name, _gameManager.GetStateSnapshot(), OverlayPort);

        if (_presetStore.TryUpsert(preset) is null)
        {
            PresetStatus = _presets.Presets.Count >= PresetLibrary.MaxPresets
                ? $"No room for another preset — {PresetLibrary.MaxPresets} are already saved."
                : $"Could not save '{name}'.";
            return;
        }

        // Reloaded from the file rather than patched in memory, so the picker shows what the next launch will read.
        // The name is not left selected: the picker records what was *picked*, and a name already selected cannot be
        // picked again — which would be the one gesture that puts the saved values back after an edit.
        _presets = _presetStore.Load();
        RefreshPresetNames(selected: null);
        PresetStatus = $"Saved '{name}'.";
        _persist?.Invoke();
    }

    /// <summary>Removes the picked preset. Easy to retype and cheap to recreate, so no confirmation to dismiss.</summary>
    [RelayCommand(CanExecute = nameof(CanDeletePreset))]
    private void DeletePreset()
    {
        var name = SelectedPreset;
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (!_presetStore.TryDelete(name))
        {
            PresetStatus = $"Could not delete '{name}'.";
            return;
        }

        _presets = _presetStore.Load();
        RefreshPresetNames(selected: null);
        PresetStatus = $"Deleted '{name}'.";
    }

    /// <summary>
    /// The picker changed, and applying what it names is what a pick means. The status line says which one, so the
    /// screen does not change under the operator without saying why.
    /// </summary>
    partial void OnSelectedPresetChanged(string? oldValue, string? newValue)
    {
        if (_refreshingPresets || string.IsNullOrWhiteSpace(newValue))
            return;

        if (_presets.Find(newValue) is not { } preset)
            return;

        ApplyPreset(preset);
        PresetStatus = $"Applied '{preset.Name}'.";
    }

    /// <summary>
    /// Writes a saved setup onto the screen. Every value goes through the property an operator's own edit goes through,
    /// so each change handler pushes it into GameManager: the ball layout, the match preview, the clock lengths and the
    /// look all follow from those assignments, with no second road into state that could disagree with the screen.
    /// </summary>
    private void ApplyPreset(SetupPreset preset)
    {
        // One route into state: the preset writes itself through GameManager, the way the saved profile does, and the
        // screen is then re-read from what state holds instead of pushing its own copy back in. A second path here —
        // some values through the properties, the rest straight into the manager — is how the screen and the overlay
        // drifted apart the first time this was written.
        preset.ApplyTo(_gameManager);

        // Filled the way startup fills them: reads of state with the change handlers suppressed, so this is not a
        // second write of the same values.
        _restoring = true;
        try
        {
            ApplyRestoredLook(_gameManager.GetStateSnapshot());
        }
        finally
        {
            _restoring = false;
        }

        // The two that also drive the screen's layout, so they are announced to the bindings.
        SelectedGameType = preset.GameType;
        SelectedRaceToMode = preset.RaceToMode;

        // Last, because a port change rebinds the overlay host: the preset's port is the venue's.
        OverlayPort = preset.OverlayPort;

        _persist?.Invoke();
    }

    /// <summary>Rebuilds the picker from the library, selecting a name without re-applying it.</summary>
    private void RefreshPresetNames(string? selected)
    {
        _refreshingPresets = true;
        try
        {
            PresetNames.Clear();
            foreach (var name in _presets.Names())
                PresetNames.Add(name);

            SelectedPreset = selected;
        }
        finally
        {
            _refreshingPresets = false;
        }
    }

    [RelayCommand]
    private void StartMatch()
    {
        // Starting a match is when a name becomes a player who played, so both sides join the roster
        // here (blank sides are ignored) and the pickers come back with them at the top.
        RememberPlayers();
        _gameManager.InitializeGame(SelectedGameType, SelectedRaceToMode);
    }

    [RelayCommand]
    private void AddHomePoint() => _gameManager.AddPoint(isPlayer1: true);

    [RelayCommand]
    private void AddAwayPoint() => _gameManager.AddPoint(isPlayer1: false);

    [RelayCommand]
    private void SubtractHomePoint() => _gameManager.SubtractPoint(isPlayer1: true);

    [RelayCommand]
    private void SubtractAwayPoint() => _gameManager.SubtractPoint(isPlayer1: false);

    [RelayCommand]
    private void UndoLastAction() => _gameManager.Undo();

    [RelayCommand]
    private void ToggleCurrentShooter() => _gameManager.ToggleCurrentShooter();

    [RelayCommand]
    private void AssignHomeSolids() => _gameManager.AssignBallGroup(isHome: true, BallGroup.Solids);

    [RelayCommand]
    private void AssignHomeStripes() => _gameManager.AssignBallGroup(isHome: true, BallGroup.Stripes);

    [RelayCommand]
    private void AssignAwaySolids() => _gameManager.AssignBallGroup(isHome: false, BallGroup.Solids);

    [RelayCommand]
    private void AssignAwayStripes() => _gameManager.AssignBallGroup(isHome: false, BallGroup.Stripes);

    [RelayCommand]
    private void TogglePocketed(BallItemViewModel? ball)
    {
        if (ball == null)
            return;

        if (ball.IsPocketed)
            _gameManager.UnpocketBall(ball.Number);
        else
            _gameManager.PocketBall(ball.Number);
    }

    [RelayCommand]
    private void ToggleScoreBarVisible()
    {
        _gameManager.SetScoreBarVisible(!ScoreBarVisible);
        _persist?.Invoke();
    }

    [RelayCommand]
    private void ToggleBallTrackerVisible()
    {
        _gameManager.SetBallTrackerVisible(!BallTrackerVisible);
        _persist?.Invoke();
    }

    /// <summary>
    /// Flips the countdown between numbers and a draining line. A display choice rather than a rule, so it works
    /// mid-match and is saved with the rest of the look instead of with the match.
    /// </summary>
    [RelayCommand]
    private void ToggleShotClockDisplay()
    {
        var next = ShotClockDisplay == ShotClockDisplay.Time ? ShotClockDisplay.Line : ShotClockDisplay.Time;

        _gameManager.SetShotClockDisplay(next);
        ShotClockDisplay = next;
        _persist?.Invoke();
    }

    [RelayCommand]
    private void ToggleWinnerBannerVisible()
    {
        _gameManager.SetWinnerBannerVisible(!WinnerBannerVisible);
        _persist?.Invoke();
    }

    [RelayCommand]
    private void NewRack() => _gameManager.ResetBalls();

    // Nothing to re-push afterwards: ResetGame keeps the player fields, the styling and the chosen
    // game type and Race-To mode, and raises a snapshot synchronously on this thread, so
    // ApplyGameState has already cleared the score, groups, winner and pocketed balls and the
    // overlay's preview already matches this screen.
    [RelayCommand]
    private void ResetMatch() => _gameManager.ResetGame();

    [RelayCommand]
    private void ShowHelp() => new HelpWindow(OverlayBaseUrl) { Owner = _owner }.ShowDialog();

    /// <summary>
    /// The bar's whole look on a screen of its own: eleven colours and eight style controls were most of the setup
    /// screen, and none of them is touched between one match and the next. It is handed this view model rather than a
    /// copy of the settings, so a colour set there is in the state the overlay already reads.
    /// </summary>
    [RelayCommand]
    private void ShowLook() => new LookWindow { Owner = _owner, DataContext = this }.ShowDialog();

    /// <summary>
    /// The global chords on a screen of their own. Handed this screen's persist callback so a change is saved at once,
    /// and the holder the window registers from so it is in use before the screen closes.
    /// </summary>
    [RelayCommand]
    private void ShowHotkeys() =>
        new HotkeysWindow { Owner = _owner, DataContext = new HotkeyChordsViewModel(_hotkeyChords, _persist) }
            .ShowDialog();

    /// <summary>
    /// Starts or restarts the shot clock the overlay counts down. The operator presses it as each player settles
    /// over the ball — only they can tell when a shot has begun, which is why this is a key rather than something
    /// the score changes trigger on their own.
    /// </summary>
    [RelayCommand]
    private void StartShotClock() => _gameManager.StartShotClock();

    /// <summary>
    /// Freezes the clock where it is, or puts it back to counting from the time it was frozen at. One command
    /// rather than two, unlike start and clear: there is no third thing the operator could have meant by pressing
    /// a button that already says which of the two it will do.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPauseShotClock))]
    private void PauseShotClock()
    {
        if (_shotClockPaused)
            _gameManager.ResumeShotClock();
        else
            _gameManager.PauseShotClock();
    }

    /// <summary>
    /// Calls the current shooter's extension on their behalf: the clock already running gains the extension time the
    /// setup screen chose. One per player per rack, and only while a clock is running — both rules are Core's, so
    /// this only has to reach it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCallExtension))]
    private void ExtendShotClock() => _gameManager.ExtendShotClock();

    /// <summary>
    /// Turns the overlay's dead-stream cue on or off. A look setting like the clock's drawing, so it is saved the
    /// moment it is pressed rather than waited for on exit.
    /// </summary>
    /// <summary>
    /// Places the cue-ball contact point from the live view's CUE BALL pad. The fractions are what the OBS page
    /// writes, and Core clamps them to the ball; the overlay follows through the one GameState rather than a second
    /// copy kept here.
    /// </summary>
    [RelayCommand]
    private void PlaceCueBallSpin(Point contact) => _gameManager.SetCueBallSpin(contact.X, contact.Y);

    /// <summary>Removes the contact point early, the same as the Clear button on the OBS page.</summary>
    [RelayCommand]
    private void ClearCueBallSpin() => _gameManager.ClearCueBallSpin();

    [RelayCommand]
    private void ToggleStaleCue()
    {
        // Read once: the state push inside SetStaleCue already sets this property, so negating it afterwards would
        // flip the new value straight back.
        var next = !StaleCueEnabled;

        _gameManager.SetStaleCue(next);
        StaleCueEnabled = next;
        _persist?.Invoke();
    }

    /// <summary>
    /// Re-reads the clock for the readout. Called on every state change and by the window's timer, because a
    /// deadline is a single instant: between the start of a shot and its end nothing is raised, so the number has
    /// to be recomputed rather than waited for. <see cref="DateTimeOffset.Now"/> comes from the injected clock so
    /// a test can put the readout at an exact second.
    /// </summary>
    internal void RefreshShotClockReadout()
    {
        if (_shotClockArmed)
        {
            // Waiting at its full length after a new rack: nothing is counting yet, so there is nothing to count
            // down and the shot's own length is what the operator should read.
            ShotClockReadout = $"{ClockText(TimeSpan.FromSeconds(_shotClockSeconds))} · waiting";
            ShotClockReadoutVisible = true;
            return;
        }

        if (_shotClockPaused)
        {
            // Held: the time is real and is not moving, so neither "running" nor "waiting" would be true.
            ShotClockReadout = $"{ClockText(TimeSpan.FromSeconds(_shotClockPausedSeconds))} · paused";
            ShotClockReadoutVisible = true;
            return;
        }

        if (_shotClockEndsAt is not { } deadline)
        {
            ShotClockReadout = null;
            ShotClockReadoutVisible = false;
            return;
        }

        var remaining = deadline - _clock();
        ShotClockReadout = remaining <= TimeSpan.Zero
            ? "0:00 · time up"
            : $"{ClockText(remaining)} · running";
        ShotClockReadoutVisible = true;
    }

    /// <summary>
    /// One side's extension state: the name first, because that is what the operator is looking for, then what is
    /// left of it. An unnamed player falls back to their side, as the winner banner and the overlay's name pills do.
    /// </summary>
    private static string ExtensionStatus(Player player, string side, bool used)
    {
        var name = string.IsNullOrEmpty(player.Name) ? side : player.Name;
        return $"{name}: {(used ? "used" : "1 left")}";
    }

    /// <summary>Minutes and seconds, rounded up so the readout only says 0:00 once the time really is gone.</summary>
    private static string ClockText(TimeSpan remaining)
    {
        var totalSeconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        return $"{totalSeconds / 60}:{totalSeconds % 60:00}";
    }

    /// <summary>
    /// Files the finished match again, after the automatic filing could not write it. The win files itself, so this
    /// is a retry rather than the way a match is recorded: the button is offered only while the history does not hold
    /// the match, which is what a full or locked disk leaves behind. Pressing it for a match already filed writes
    /// nothing — the archive refuses an id it already holds.
    /// </summary>
    [RelayCommand]
    private void SaveMatch()
    {
        var state = _gameManager.GetStateSnapshot();
        if (state.Winner is null)
            return;

        _historyCheckedMatchId = state.MatchId;
        MatchSaved = FileMatch(state);
    }

    /// <summary>
    /// Files the match if the history does not hold it yet, and says whether it holds it now. A null from
    /// <see cref="MatchHistoryStore.TryArchive"/> means either that the archive already had this match or that the
    /// write failed; the file is what tells the two apart, and the difference is the retry button.
    /// </summary>
    private bool FileMatch(GameState state) =>
        _historyStore.TryArchive(state, DateTimeOffset.Now) is not null ||
        _historyStore.Load().Contains(state.MatchId);

    partial void OnMatchWonChanged(bool value) => OnPropertyChanged(nameof(CanSaveMatch));

    partial void OnMatchSavedChanged(bool value) => OnPropertyChanged(nameof(CanSaveMatch));

    // The window loads from the store itself, so it can refresh after a match is deleted without the view model
    // holding a copy that has gone stale.
    [RelayCommand]
    private void ShowHistory()
    {
        new HistoryWindow(_historyStore) { Owner = _owner }.ShowDialog();

        // A record can be deleted from that window — this match's included — so the live view takes the answer
        // again rather than leaving "Saved to history" up for a save that no longer exists.
        RefreshSavedMatch(_gameManager.GetStateSnapshot(), reread: true);
    }

    // Read-only, so unlike the History window nothing in it can change what the live view says about this match —
    // and it looks the archive up for itself, so it shows the file as it is when opened.
    [RelayCommand]
    private void ShowRecords()
    {
        new RecordsWindow(_historyStore) { Owner = _owner }.ShowDialog();
    }

    /// <summary>
    /// One file out and one file in, beside History and Records: the look, the saved players with their artwork and
    /// the recorded matches all live in one folder on this machine, so a rebuild would otherwise take the season with
    /// it. The window does the writing; what it put back is applied here, when it closes.
    /// </summary>
    [RelayCommand]
    private void ShowBackup()
    {
        var window = new BackupWindow(
            new BackupService(),
            new BackupFilePicker(),
            () =>
            {
                // The live look rather than the last debounced save: a colour changed a moment ago is part of what
                // the operator is looking at and expects the file to hold.
                var state = _gameManager.GetStateSnapshot();
                return new BackupLook(
                    OperatorProfile.Capture(state),
                    state.Player1.EndCapIcon,
                    state.Player2.EndCapIcon);
            })
        { Owner = _owner };

        window.ShowDialog();

        if (window.Restored is { } restored)
            ApplyRestoredBackup(restored);
    }

    /// <summary>
    /// Puts an imported backup on screen: the look goes through <see cref="GameManager"/> the way a saved profile does,
    /// so the overlay and both screens show it without a relaunch, and the player list is re-read because the import
    /// wrote a roster behind the one this screen was holding — saving the old copy would undo it.
    /// </summary>
    internal void ApplyRestoredBackup(BackupRestore restored)
    {
        if (restored.Profile is { } profile)
        {
            profile.ApplyTo(_gameManager, restored.HomeIcon, restored.AwayIcon);

            // The import replaced the look and the match setup, so the screen re-reads them from state the way it
            // does at startup. The setup screen's two player fields keep their own copies of name, team and Race-To,
            // so they are built again from the state the import just wrote: without this the overlay shows the
            // restored names and the screen beside it the old ones until something else rebuilds them.
            var imported = _gameManager.GetStateSnapshot();
            _restoring = true;
            try
            {
                ApplyRestoredLook(imported);
                SelectedGameType = imported.GameType;
                SelectedRaceToMode = imported.RaceToMode;
            }
            finally
            {
                _restoring = false;
            }

            SetupPlayers(imported);
            _persist?.Invoke();
        }

        var roster = _rosterStore.Load();
        _roster.Players.Clear();
        _roster.Players.AddRange(roster.Players);
        RefreshSavedPlayers();

        // An imported history can hold this match, or none of it, so the save button's answer is taken again.
        RefreshSavedMatch(_gameManager.GetStateSnapshot(), reread: true);
    }

    private void OnGameStateChanged(object? sender, GameStateChangedEventArgs e)
    {
        // State changes can be raised from a Kestrel thread — the HTTP control API the Stream Deck
        // drives mutates the same GameManager the UI is bound to. Everything below touches
        // WPF-bound state and, through MainWindow's PropertyChanged handler, dependency objects,
        // which may only be written on the UI thread; without this hop those writes throw
        // "The calling thread cannot access this object" straight back out of the HTTP request as
        // a 500. The event payload is a snapshot, so it stays valid while the dispatch is queued.
        var dispatcher = _dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(new Action(() => ApplyGameState(e.GameState)));
            return;
        }

        ApplyGameState(e.GameState);
    }

    /// <summary>
    /// What the live view says about the match in state: whether there is a winner to file, and whether the history
    /// holds it. The win files itself here, so RESET MATCH or the next match cannot lose a result nobody remembered
    /// to save.
    /// <para>
    /// One look at the file per match — at the moment it is won — because the rest of the time the answer cannot have
    /// changed. <paramref name="reread"/> is for the one case where it can: the History window can delete this
    /// match's record while its banner is up behind the dialog. That path only reads, so a record deleted there stays
    /// deleted instead of being written back by the banner still on screen.
    /// </para>
    /// </summary>
    internal void RefreshSavedMatch(GameState state, bool reread = false)
    {
        MatchWon = state.Winner is not null;

        if (!MatchWon)
        {
            // No winner, nothing to save, and the next one is a different match.
            _historyCheckedMatchId = null;
            MatchSaved = false;
            return;
        }

        if (!reread && string.Equals(_historyCheckedMatchId, state.MatchId, StringComparison.Ordinal))
            return;

        // A resumed match is the ordinary case this exists for: the record was written by a previous run, so
        // nothing in this one remembers saving it — and a win whose write failed before the crash is filed now.
        _historyCheckedMatchId = state.MatchId;
        MatchSaved = reread ? _historyStore.Load().Contains(state.MatchId) : FileMatch(state);
    }

    private void ApplyGameState(GameState state)
    {
        // Derived rather than only set by local button clicks — a remote Stream Deck call to
        // /api/control/match/reset mutates GameManager directly, so this is what lets the
        // Controller's own screen flip back to Match Setup in that case too. A match with a winner
        // still counts as "initialized" so the winner line stays on the live view until the operator
        // resets or starts a new rack — a win no longer deactivates the match.
        GameInitialized = state.IsGameActive || state.Winner != null;

        // The resume line is about the one match it was raised for, and RESET is the way out of it: a state back at
        // setup is that press, or a match that ended another way, and the line goes with the match it described.
        if (!state.IsGameActive)
            ShowResumeNotice = false;

        HomeScore = state.Player1Score;
        AwayScore = state.Player2Score;
        HomeIsCurrentShooter = ReferenceEquals(state.CurrentShooter, state.Player1);
        HomeBallGroup = state.Player1.BallGroup;
        AwayBallGroup = state.Player2.BallGroup;
        // An unnamed winning player would otherwise render " wins!", so fall back to their side —
        // the same fallback the overlay's name pills and winner banner use. GameManager trims names
        // on write, so empty is the only blank case that can arrive here.
        WinnerAnnouncement = state.Winner == null
            ? null
            : $"{(string.IsNullOrEmpty(state.Winner.Name) ? (ReferenceEquals(state.Winner, state.Player1) ? "Home" : "Away") : state.Winner.Name)} wins!";

        RefreshSavedMatch(state);

        ScoreBarVisible = state.Visibility.ScoreBarVisible;
        BallTrackerVisible = state.Visibility.BallTrackerVisible;
        WinnerBannerVisible = state.Visibility.WinnerBannerVisible;
        StaleCueEnabled = state.StaleCueEnabled;

        HasCueBallSpin = state.CueBallSpin is not null;
        CueBallSpinX = state.CueBallSpin?.X ?? 0.5;
        CueBallSpinY = state.CueBallSpin?.Y ?? 0.5;

        foreach (var (number, ball) in _allBalls)
            ball.IsPocketed = state.PocketedBalls.Contains(number);

        _shotClockEndsAt = state.ShotClockEndsAt;
        _shotClockArmed = state.ShotClockArmed;
        _shotClockPaused = state.ShotClockPausedRemaining is not null;
        _shotClockPausedSeconds = state.ShotClockPausedRemaining?.TotalSeconds ?? 0;
        _shotClockSeconds = state.ShotClockSeconds;
        RefreshShotClockReadout();

        // Only a clock that is showing can be frozen, so that — not the match being on — is what enables the
        // button and the H key.
        CanPauseShotClock = _shotClockPaused || _shotClockEndsAt is not null;
        ShotClockPauseButtonText = _shotClockPaused ? "RESUME" : "PAUSE";

        HomeExtensionUsed = state.HomeShotClockExtensionUsed;
        AwayExtensionUsed = state.AwayShotClockExtensionUsed;
        HomeExtensionStatus = ExtensionStatus(state.Player1, "Home", state.HomeShotClockExtensionUsed);
        AwayExtensionStatus = ExtensionStatus(state.Player2, "Away", state.AwayShotClockExtensionUsed);

        // The flag that matters is the one belonging to whoever is at the table now, so a toggle across is what
        // makes the button usable again when only the other player has called theirs.
        CanCallExtension =
            !(HomeIsCurrentShooter ? state.HomeShotClockExtensionUsed : state.AwayShotClockExtensionUsed);

        RefreshBallLayout();
    }

    /// <summary>
    /// Puts the resume line on the live view. It names the hour the match began, because that is the only time the file
    /// records — a match with no start, one written before the field existed, is called an earlier session rather than
    /// given a time it never had — and points at RESET, which is what an operator who meant to set up tonight's match
    /// wants instead. Additive to the resumed screen rather than a box to dismiss: nothing here needs an answer.
    /// </summary>
    private void AnnounceResume(GameState resumed)
    {
        ResumeNotice = resumed.MatchStartedAt?.ToLocalTime() is { } startedAt
            ? $"Resumed the match from {startedAt:HH:mm} — RESET to start fresh."
            : "Resumed a match from an earlier session — RESET to start fresh.";
        ShowResumeNotice = true;
    }

    private void SetupPlayers(GameState restored)
    {
        HomePlayer = new PlayerViewModel(_gameManager, isHome: true, restored.Player1, _persist, _rosterStore.LoadIcon, _owner);
        AwayPlayer = new PlayerViewModel(_gameManager, isHome: false, restored.Player2, _persist, _rosterStore.LoadIcon, _owner);

        // Only for the Race-To mirror: the fields themselves already reach state (and the overlay)
        // through SetPlayerDetails, so pushing the match preview on every keystroke would just
        // re-send an unchanged game type and Race-To mode.
        HomePlayer.PropertyChanged += OnHomePlayerPropertyChanged;
    }

    /// <summary>
    /// Saves both sides into the roster (players with a name only), writing their end-cap artwork
    /// alongside, then refreshes the pickers. Called when a match starts and when the window closes.
    /// </summary>
    public void RememberPlayers()
    {
        foreach (var player in new[] { HomePlayer, AwayPlayer })
        {
            if (player == null)
                continue;

            var entry = _roster.Remember(
                player.PlayerName,
                player.TeamName,
                player.RaceToTarget,
                Guid.NewGuid().ToString("n"));

            if (entry == null)
                continue;

            _rosterStore.SetIcon(entry.Id, player.EndCapIconDataUri);
        }

        _rosterStore.TrySave(_roster);
        RefreshSavedPlayers();
    }

    /// <summary>
    /// Removes one saved player, so a mis-typed name can be cleared out instead of lingering in every
    /// side's picker. The roster rewrites its file without that entry, and the next save drops the
    /// player's artwork with it.
    /// </summary>
    [RelayCommand]
    private void ForgetSavedPlayer(SavedPlayerOption? option)
    {
        if (option == null || !_roster.Forget(option.Id))
            return;

        // A failed write leaves the file as it was: the entry is gone for this session only, which
        // beats a crash from clicking Delete while something holds roster.json open.
        _rosterStore.TrySave(_roster);
        RefreshSavedPlayers();
    }

    private void RefreshSavedPlayers()
    {
        // Selections are cleared first: the list items are replaced wholesale, and a stale selection
        // would otherwise fill the fields again the moment the operator's new objects arrive.
        if (HomePlayer != null)
            HomePlayer.SavedPlayer = null;
        if (AwayPlayer != null)
            AwayPlayer.SavedPlayer = null;

        SavedPlayers.Clear();
        foreach (var entry in _roster.Players)
            SavedPlayers.Add(new SavedPlayerOption(entry.Id, entry.Name, entry.TeamName, entry.RaceToTarget));
    }

    private void OnHomePlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.RaceToTarget)
            && SelectedRaceToMode == RaceToMode.Single
            && HomePlayer != null && AwayPlayer != null)
        {
            AwayPlayer.RaceToTarget = HomePlayer.RaceToTarget;
        }
    }

    private void BuildBalls()
    {
        for (var number = 1; number <= 15; number++)
        {
            var colorKey = number > 8 ? number - 8 : number;
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(BaseBallColorHex[colorKey]));
            brush.Freeze();
            _allBalls[number] = new BallItemViewModel(number, brush);
        }
    }

    private void RefreshBallLayout()
    {
        if (SelectedGameType == GameType.EightBall)
        {
            EightBallItems = new[] { _allBalls[8] };
            HomeGroupBalls = BallsForGroup(HomeBallGroup);
            AwayGroupBalls = BallsForGroup(AwayBallGroup);
            NumericRowBalls = Array.Empty<BallItemViewModel>();
        }
        else
        {
            EightBallItems = Array.Empty<BallItemViewModel>();
            HomeGroupBalls = Array.Empty<BallItemViewModel>();
            AwayGroupBalls = Array.Empty<BallItemViewModel>();

            var highBall = SelectedGameType == GameType.TenBall ? 10 : 9;
            NumericRowBalls = Enumerable.Range(1, highBall).Select(n => _allBalls[n]).ToList();
        }
    }

    private IReadOnlyList<BallItemViewModel> BallsForGroup(BallGroup group) => group switch
    {
        BallGroup.Solids => Enumerable.Range(1, 7).Select(n => _allBalls[n]).ToList(),
        BallGroup.Stripes => Enumerable.Range(9, 7).Select(n => _allBalls[n]).ToList(),
        _ => Array.Empty<BallItemViewModel>()
    };
}
