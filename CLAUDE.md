# CLAUDE.md

This file provides guidance to Claude Code when working with code in this repository.

## Project Overview

**PoolScoreboard** is a Windows desktop application for running a pool-match scoreboard as
an OBS Studio browser-source overlay, controllable from a desktop window, the keyboard, or
an Elgato Stream Deck. It must work fully offline — no calls to any external service, ever.
It is a three-project .NET 8.0 solution: a game-logic Core, a WPF Controller UI that also
hosts the overlay server in-process, and an ASP.NET Core Overlay module serving the OBS
browser sources and the local Stream Deck control API.

**This is a reset of an earlier attempt at this project.** The original build was
league-based (APA/USAPL/BCA/TAP rulesets with skill-level or Fargo-rating-driven auto
Race-To calculations). That direction is discarded — see NOTES.md, "2026-08-13 — Project
scope reset". Nothing here should reference leagues, skill levels, or Fargo ratings; if you
see that in the existing code, it is legacy and slated for removal (PROGRESS.md Phase 0).

## Project Layout

- `PoolScoreboard.sln` — solution file
- `PoolScoreboard.Core/` — game logic, state, and data models (class library, no UI, no I/O)
- `PoolScoreboard.Controller/` — WPF desktop application; operator's control window, and the
  process that hosts the Overlay's Kestrel server in-process
- `PoolScoreboard.Overlay/` — ASP.NET Core module: OBS browser-source pages + local HTTP
  control API for the Stream Deck (hosted inside the Controller process, not a separate exe)
- `PoolScoreboard.Setup/` — the installer exe: installs the app for the current account with the desktop and Start
  menu shortcuts it is asked for and a Settings → Apps entry, and uninstalls when run from the folder it installed into
- `PoolScoreboard.Setup.Tests/` — the install and uninstall rules, asked against temp folders and recording fakes
- `tools/` — `build-installer.ps1` (the release downloads), `check-release-tag.ps1`,
  `check-release-assets.ps1` and `verify-live.ps1`
- `streamdeck/` — Stream Deck profile documentation (button → local endpoint mapping)
- `README.md` / `CLAUDE.md` / `NOTES.md` / `PROGRESS.md` / `UAT.md` — project docs, with `UAT.md` holding the
  manual checks (what a window looks like, what survives a relaunch) that the unit tests cannot reach

## Build & Run Commands

```powershell
# Build the solution
dotnet build

# Run the Controller (starts the WPF UI and the in-process overlay/control server)
dotnet run --project PoolScoreboard.Controller/PoolScoreboard.Controller.csproj

# Run tests
# (Core, Overlay, Controller and Setup; the Controller and Setup test projects are Windows-only)
dotnet test

# Build the release downloads and smoke-check the installer (dist/)
./tools/build-installer.ps1

# Clean build artifacts
dotnet clean
```

## C# / Windows Best Practices

- **Target an explicit TFM** in every `.csproj` (`net8.0` for Core, `net8.0-windows` for
  Controller with WPF, `net8.0` for Overlay).
- **Enable nullable reference types** (`<Nullable>enable</Nullable>`) on all projects.
- **Implicit usings enabled** (`<ImplicitUsings>enable</ImplicitUsings>`).
- **File-scoped namespaces** — use `namespace X;` syntax throughout.
- **Separate UI from logic:** Core contains all game rules and state (testable, UI-agnostic);
  Controller binds UI to Core via event subscriptions/data binding; Overlay reads/writes
  state through the same in-process `GameManager` instance — never a second copy of state.
- **Event-based communication:** `GameManager` raises `GameStateChanged` whenever state
  mutates; the Controller UI, the OBS overlay pages, and the Stream Deck API all subscribe
  to or read from this instead of polling each other.
- **Localhost only:** the Overlay's Kestrel server must bind to `localhost`/`127.0.0.1`
  only — never `0.0.0.0` — so the app stays usable and safe with no network connection and
  isn't reachable from outside the machine.
- **No CDN/external references** anywhere in the overlay HTML/CSS/JS (fonts, JS libraries,
  images) — everything must be bundled locally so the overlay renders with no internet
  connection.

## Domain Model (target design — see PROGRESS.md Phase 0/1 for current state)

- `GameType` — `EightBall`, `NineBall`, `TenBall`.
- `RaceToMode` — `Single` (one shared target) or `Split` (each player has their own target).
- `BallGroup` — `Unassigned`, `Solids`, `Stripes`. Only meaningful for 8-ball; the 8-ball
  itself is never assigned to a group and always renders center.
- `Player` — `Id` (stable per player; the end-cap icon URL is keyed on it), `Name`,
  `TeamName` (optional), `RaceToTarget`, `BallGroup` (8-ball only), `EndCapIcon` (the team logo
  or flag the operator picked, held as a data URI) and `EndCapIconVersion`, which changes only
  when the artwork does so the served icon URL can be cache-busted with `?v=`.
- `GameState` — both `Player`s, `GameType`, `RaceToMode`, scores, `CurrentShooter`,
  `ColorTheme`, `ScoreboardStyle` (corner roundness, bar skew, the side fills' light angle and
  depth, scale, gloss finish, end-cap style, shooter-indicator style), `Visibility` (score bar /
  ball tracker / winner banner shown or
  hidden), `PocketedBalls` (ball numbers 1-15 currently off the table), `CueBallSpin` (the
  overlay's contact point, or null), `ShotClockSeconds` and `ShotClockExtensionSeconds` (how long a shot gets and
  what calling an extension adds — both chosen at Match Setup, 40 and 30 by default) and `ShotClockEndsAt` (when the
  current shot's countdown runs out, or null when no clock is showing), active/winner status. Two flags,
  `HomeShotClockExtensionUsed` and `AwayShotClockExtensionUsed`, say who has already called their one extension this
  rack. `ShotClockDisplay` says how the running clock is drawn — `Time` for the numbers, `Line` for a line that
  drains and turns red in its last five seconds. It is a look setting rather than a rule: it can be flipped mid-match
  and is carried into the next state with the theme and the show/hide settings.
- `ColorTheme` — operator-set background/accent/text colors, applied to the overlay pages: one pair each for the two
  halves, plus a background and a text colour for the centre band between them (the Race-To segment). The band belongs
  to neither half, so it has a pair of its own, defaulting to the bar's black and white. Its light is a colour per half —
  `HomeLight` and `AwayLight`, white by default — because the halves are lit separately: that colour is what each half's
  fill is lifted by at its lit end. The bar's 1px rim is one line with one colour, the two lights mixed, since the band
  under it belongs to neither half (see the overlay below).
- `GameState.MatchId` — which match this is. Assigned when a match starts, carried into `ResumableMatch` so a
  relaunch restores the same one, and stored on each history record, which is what keeps a finished match from
  being filed twice. Empty at setup.
- No league, skill level, or Fargo rating anywhere in this model.

## Ball Display Detail

- Every ball display (8-ball's grouped layout and the numeric 9/10-ball row) supports
  marking individual balls **pocketed**: a pocketed ball renders **greyed out** in place
  (not removed/collapsed from the layout), so the operator and viewers can see at a glance
  what's left on the table.
- `GameManager.PocketBall(ballNumber)` / `UnpocketBall(ballNumber)` toggle membership in
  `GameState.PocketedBalls`; `ResetBalls()` clears it for a new rack. `GameState.MoneyBallNumber` names the ball the
  rack is really counting towards — the 8 in 8-ball, the 9 in 9-ball, the 10 in 10-ball — and the shot clock reads
  it: any other ball leaving the table restarts a running clock for the next shot, while the money ball stops it.
- This applies independently of `BallGroup` assignment in 8-ball — a ball's group (which
  player it's displayed under) and its pocketed state are separate flags.

## Architecture & Key Files

### PoolScoreboard.Core (Game Logic)

- `GameManager` — orchestrator for all game state and operations: `InitializeGame`,
  `AddPoint`/`SubtractPoint`, `Undo`, `ToggleCurrentShooter`, `AssignBallGroup`, `ResetGame`,
  `StartShotClock`/`ExtendShotClock`/`ClearShotClock`, and `SetShotClockLengths` for the two lengths Match Setup
  offers (clamped to 5-300 seconds; ignored once a match is running, because the clock on screen is counting down
  for a player). Raises `GameStateChanged` after every mutation.
  The shot clock is a deadline, not a tick: `StartShotClock` stamps `now + ShotClockSeconds` and the overlay
  counts it down locally, so no frame per second is sent for it. It restarts from the full length whenever a
  running clock's shot ends — a point, a ball leaving the table, or a shooter toggle — and it is ignored at setup
  and once the match has been won, where there is no shot to time. The money ball is the exception to the ball
  rule: potting it ends the rack, so `BallLeftTheTable` stops the clock (null deadline) instead of restarting it,
  and both ball routes — the Controller's buttons and the Stream Deck's per-ball toggle — go through that one
  method. A point that wins the match clears the clock
  rather than restarting it, so nothing counts down behind the winner banner; a reset clears it too, while a new
  rack leaves it **armed**: on screen at the full length, not counting, until the operator starts it after the
  break.
  `Undo` takes back the last command the operator can change their mind about — a point or a minus, a shooter
  toggle, a ball group, a ball on or off the table — by putting back the state recorded before it: a bounded stack of
  `GameState` snapshots (`MaxUndoDepth`, 50) that a match starting, a reset, a resume or a new rack clears. Snapshots
  rather than one inverse per command, so a command added later is covered without writing its own; it restores the
  match's shape only, because a clock deadline from a minute ago would draw an expired clock and a colour chosen after
  the mistake is not part of it. The players are updated in place rather than swapped, since the Controller holds the
  ones it was set up with.
  `ExtendShotClock` adds `ShotClockExtensionSeconds` to the clock already running for the current shooter, once per
  player per rack (a new rack hands both of them one back), and is ignored when no clock is running so a call at
  the wrong moment is not spent. Its "now" comes from a clock injected into the constructor, so a test can assert
  the exact instant rather than sleep and tolerate.
  `PauseShotClock` freezes a running clock where it is — `ShotClockPausedRemaining` holds the time left and the
  deadline is null while paused, which is how the page knows not to count — and `ResumeShotClock` counts down from
  that held time rather than from the full length. Both are ignored unless there is something to freeze or
  release, so a second press can neither shorten the shot nor start one nobody asked for. A pause belongs to the
  shot it froze: a point, a pocketed ball or a shooter toggle starts the next shot from the full length, and a
  clear, a won match, the money ball or a new rack takes the pause off the screen with the clock. An extension
  called while paused lands on the held time and is still spent.
- No database, no async I/O — pure, fast, unit-testable.
- `Persistence/OperatorProfile` (capture/apply of the saved profile), `Persistence/PlayerRoster`
  (saved-player identity — a name, ignoring case — ordering and the 100-entry cap),
  `Persistence/EndCapIconData` (data-URI ↔ icon bytes) and `Persistence/ResumableMatch` (the part of a match in
  progress worth surviving a crash: scores, game type and Race-To mode, ball groups, pocketed balls, shooter, and
  the shot clock — a running deadline, a paused time or a rack waiting at its full length, plus who has spent
  their extension this rack — with a file version) live here too, deliberately I/O-free so all of them are
  unit-tested. `Persistence/MatchRecord`
  and `Persistence/MatchArchive` join them for the match history: one finished match as it was played, and the list
  of them newest first under a 200-record cap — what counts as finished and what is kept are both unit-tested
  there.
  `GameManager.RestoreMatch` puts one back atomically — floors scores at zero, drops ball numbers off the
  table, clears the undo history (the points it would undo are no longer on screen) and recomputes the winner
  from the scores rather than trusting the file. The clock comes back as it was saved: a deadline first, then a
  paused time (clamped to the shot plus one extension), then a waiting rack; a won match takes the clock away.

### PoolScoreboard.Controller (WPF Desktop Application)

- MVVM: ViewModels for match setup, player setup, and the live game view.
- Match setup: game type, Race-To mode (single/split) and value(s), the two shot-clock lengths (shot length and
  what an extension adds), the two players, the presets, and one **LOOK** button. Everything about how the bar *looks* —
  every colour and every style control — is that button's screen, `LookWindow` ("PoolScoreboard Look"), because ten
  colours and eight style controls in the middle of setup buried the four things a match is actually set up with.
  The window is a dialog over setup that binds the setup screen's own `GameViewModel` (`DataContext = this`), not a copy
  of the settings: a colour set there has gone through `GameManager` to the overlay by the time the swatch changes,
  which is why it has no OK to press and nothing to lose by being closed. Its colours are grouped by what they belong
  to rather than in Home/Away pairs: HOME's four (background, accent, text, light), then AWAY's four, then the centre
  band's pair — so painting one side is reading down one block. Those three headings are sub-groups rather than
  sections: `SubGroupLabelTextBlockStyle` (11px, semibold, `Themes/Default.xaml`) with a hairline running to the
  column's edge, so they sit under COLOR THEME instead of reading as three more headings level with SCOREBOARD STYLE.
  The heading itself is written once, as `ColourGroupHeadingTemplate` in the window's resources, and handed the group's
  name by three `ContentControl`s — the setup table's shared cells in miniature. `LookScreenTests` keeps the naming
  honest (every theming label on that window, none back on `MainWindow.xaml`, one definition of the heading style, and
  the window handed `this`), while `LookWindowTests` builds the real window and reads its layout: the column in order,
  both seams the same 50px against a 44px row pitch, the group headings at 11px semibold under a 12px COLOR THEME, and all ten rows inside the panel that scrolls them — measured at the window's own size and again at its 560 minimum, because narrowing wraps the header and shortens the view without shortening the column: the column fits through the view as it opens and again at the minimum, and a shorter window is what the scroll range is there for. `TheCentreRowsAndTheCloseButtonStayReachableAtEveryHeightTheWindowAllows` takes the other axis at two heights that do different work — as it opens, where the view already holds the whole panel and scrolling has nothing to prove, and the 540 minimum, where it holds part of it — measured at 560 wide as well, because the wrapped header is tallest there: scrolled to its end, the panel must bring Centre Text into a view at least as tall as that row, and the Close button must still have a height. The view rule is the one that binds, and scrolled-to-the-end is not enough on its own: a panel squeezed to nothing puts its last row at 0 and would pass that comparison while showing nothing. That is what the window's `MinHeight="540"` is for: six whole rows (HOME's four and AWAY's first two) with the
whole style column beside them, well clear of the height where a row stops fitting. 420 was rejected for cutting the
End-Cap picker off its label and 480 for slicing a swatch and the Shooter Indicator picker at the fold, where 540's
fold lands in the gap after a row. The footer's bounds are deliberately not checked: it is the grid's last row, so Close ends on the content's bottom edge at every height (242.4 of 242.4 at 320 tall), and a bounds comparison could only ever catch a transform. Proved three ways: without the floor the check fails with "the look window has no minimum height", a hidden scroll bar leaves Centre Text ending 536 down the floor's 334-tall view, and a footer row of 0 leaves Close with no height at both heights. `TheFloorShowsSixWholeColourRowsAndTheStyleColumnsLastControl` then asks what that floor shows before anything is scrolled, which reach cannot: six whole colour rows from the top — counted as the rows the colour column's own children hold that carry a hex box, so the headings never enter the count — no row sliced by the fold, and the style column's last control inside the view, which is the last control the column holds rather than a named picker. That is why the floor is 540 and not 480: at 480 the same fact reports four whole rows, a fold through Away Background and the last picker ending 312 down a 274-tall view. Proved four ways: the 480 floor fails all three, colour rows stretched 10px leave five whole with a fold through Away Accent, the last picker pushed 60px down fails on its own, and a floor of 560 cuts through Away Text at 375 of a 354-tall view — 545 does not, its view ending half a pixel before that row begins. A row past the panel's end is one no drag can reach, and a column with no scroller left is reported as that rather than as a window that never laid out. The header that wraps at that minimum has its own check, `TheHeaderWrapsAboveTheFirstGroupAtTheMinimumWidth`, and it holds three things — the text inside the window, the header inside the row that lays it out, and the header above the panel below it — each measured at the line that really clips or overlaps rather than at HOME, because a header row a line short clips its text and still ends that text above HOME: a row of 50 passes a comparison with HOME and fails here, and the panel's own top is the boundary the header would cross by being put in the column's row at all. The header's box grows to whatever its text needs, so the clip cannot be seen in the box and the row's `ActualHeight` is what the second rule reads. Proved four ways: a 40px row fails on both the clip and the panel, a 50px row only on the clip, `TextWrapping="NoWrap"` runs to 830 of 526, and `Grid.Row="1"` puts the header 652 down against a panel at 36. Horizontally the scroller never moves, so the window has a `MinWidth="560"`: each star column then leaves its hex box and its slider at least the 60 points the width fact holds them to, beside the label cells and readouts that fit their own, and a column narrower than its fixed parts spills its controls over the spacer with nothing to scroll to. `LookWindowTests.BothColumnsFitTheWindowsWidthAtItsMinimum` sets the window to that minimum and measures both columns' rows, each row's box and the controls laid out in it, against the column's own edge — a grid paints a too-narrow row over its neighbours instead of losing it, so the column's edge is the line that matters — and holds the hex box and the slider to 60px, because one squeezed to nothing fits and can neither be read nor dragged. `TheRowLabelsAndHexValuesFitTheirCellsAtTheMinimumWidth` then measures the text inside those cells, the one thing that rule cannot see because a label is neither a row nor a control: the labels at 14px need up to 119 of the colour cell's 128 (Centre Background, 8px spare) and 73 of the style cell's 90, and the seven characters of a hex value need 30 of the 51 their box leaves inside its border and padding (the box itself 69 at that width). It measures with `FormattedText` at each control's own font rather than reading the layout, because a `TextBlock` lays its whole line out whatever it is given and so reports the width it wants rather than the room it has; and it measures a sample `#ffffff`, since the window is built in the tests with no view model and every hex box is empty. That fixes the cell's own range at about 120 to 137: below 120 the longest label clips (119 needed), and above 137 the hex box falls under its 60px floor at the 560 minimum. 128 splits that range, within a pixel of its middle — 8px above the label's need, 9px below the box's floor — rather than sitting at either end, so the labels get half the room the row has to give instead of the 1px the first version of this check found, and a font or DPI change that widens one by more than 8px fails here rather than silently clip on an operator's machine. `TheStyleReadoutsFitTheirCellAtTheMinimumWidth` asks the same question of the style column's five numbers, in a fixed cell (44px): each slider is pushed to its own ends rather than to values the test writes down — skew's longest reading is its -12°, not its maximum — and the readout's text is measured against the cell it sits in. It needs a view model, because with none every readout is empty and the measurement would be a vacuous 0, which is the trap the hex boxes had. At 560 the five need at most 34 of their 44, so `200%` has room to spare and the slider beside it keeps the 60 points the width check holds it to. It is also the one place the screen is looked at rather than measured: `LookWindowShots` draws the real window over a real `GameViewModel` — its roster, history and presets rooted in a throwaway folder their stores only read, so a run never touches the operator's `%AppData%` — at 1000, at the 560 minimum, at that minimum shortened to whatever the window's own `MinHeight` says (set before it is shown, so the floor is never a number in the tool), and at that minimum with a -12° lean and a 175% scale so the greyed-out Roundness slider and the longer readouts are in a picture too, writing `look-1000.png`, `look-560.png`, `look-560-floor.png` and `look-560-lean.png` to `%TEMP%\PoolScoreboard\look-shots` (or under `LOOK_SHOT_DIR`), and only after reading the window back: the ten hex boxes must show the view model's ten colours in row order — read from that same view model, so a theme changed on purpose is drawn and expected together rather than failing the render for the wrong reason — and the default-width picture must be the wider of the two — and the floor picture the shorter of the two 560s, since a render that ignored either request would describe one size twice. The floor picture is also the one shot that can show the scroll the other three do without: at 540 the panel shows six whole rows with the whole style column beside them. It and the checks above build their window through one `LookWindowSurface`, which owns the offscreen placement, the single show and close, and the walk of the visual tree, so a picture and a measurement cannot be of differently made windows; the five style readouts the first version also checked are gone, being a weaker second copy of the same binding question. Those facts are the guard and the PNGs are the tool — a window with no view model draws the same layout with every box, swatch and readout empty, which is what the first renders here were, so a picture of an unbound window is a picture of nothing that still looks like a screen.
  The other three windows had the same fault unguarded — a star row between fixed parts, so dragging one short
  took its last content away — and now each has a floor and a check of its own. `HistoryWindow` has
  `MinHeight="360"`: its list view is the window's height less 223, and below about 318 not one 35px match row
  fits, which reads exactly like an empty history with no bar to say otherwise. `RecordsWindow` has
  `MinHeight="400"`: the head-to-head panel sits in the star row with no scroller of its own, and its border
  leaves the window below about 368. `HelpWindow` has `MinHeight="360"`: the nav column's four buttons are the
  fixed part of the panel's row, the column's own end sits 128 above the window's bottom edge, and the last button is
  clipped below about 346 — at 320 it ends 176 down a 150-tall column. `MainWindow` has `MinHeight="360"` on
  the same argument over two screens at once: its root is a top bar over a star row, and inside that row only the
  form between fixed rows scrolls, so a short window pushes off the setup screen's START MATCH
  and the live screen's NEW RACK and RESET MATCH. 360 leaves both rows on the window, which is what the two facts measure. `TheListKeepsTwoRowsInAShortWindow` measures the list's
  view against two rows' own height, so a taller row moves the floor with it;
  `TheHeadToHeadPanelStaysInAShortWindow` measures the panel's border rather than its text, because clipping the
  border and both lines still passes on the text; `EveryNavButtonStaysInAShortWindow` walks the nav column it
  finds from the first button, so the labels and the page count stay the markup's, and holds each button to the column
  that draws it rather than to the content's bottom edge — the footer's row is below that column, so the looser bound
  passed a button cut by the fold; and
  `TheSetupScreenKeepsItsStartButtonInAShortWindow` measures START MATCH by its caption, as
  `TheLiveScreenKeepsItsRackButtonsInAShortWindow` does NEW RACK and RESET MATCH: the two screens' bottom rows sit at
  different heights, so each has its own fact, and both go through one `BottomRowAtTheFloor`. A live one was impossible
  while showing a running match asked Windows for the global chords: `MainWindow`'s internal constructor now takes the
  `IHotkeyRegistration` its `GlobalHotkeySession` was hard-wiring, so `FakeHotkeyRegistration` takes nothing and the
  screen can be built. `TheLiveScreenKeepsItsReadingsAtTheNarrowestWindow` then asks `LiveScreenSurface` for the five
  readings it owes — both names and both scores found by automation id, because "1" is also a ball on the tracker — and
  holds each to the box it sits in through `WindowSurface.Overflow`. That is the one place the box matters rather than the
  block: a block that does not trim is arranged as wide as its text wants, so its own width can never show the loss, while
  a trimming cell stays the width of its column (`Ellipsised` is that case). A 60px name needs 600 of the 451 its panel
  gives. The shot-clock readout sizes to its own text and so can never be too wide for it; what it can do is be drawn
  under CALL EXTENSION, which is the comparison made, proved by a 900-wide button. `WindowSurface.Clipped` runs over the same screen as the backstop for
  everything else. `MainWindowShots` is the picture: the same match drawn at the 1060 floor and at the 1200 it opens,
  each taken only after the readings say what the match says and the clock shows a shot being timed. Two things are shared
  rather than repeated: `WindowSurface.AtItsFloor` sets the height from `MinHeight`, refuses a window with no
  floor, runs the one measurement that screen owes, and refuses a Close button with no height (or none at all),
  found by its caption — so each fact is only its own measurement; and each builds its window directly, the
  `InWindow` placement being the only thing that makes it offscreen. The main window needs one seam for that: its
  parameterless constructor reads `App`'s services, so `internal MainWindow(GameViewModel, IHotkeyRegistration)` takes
  the view model and the registration its keys go to, both constructors sharing `Initialise`. Both screens' bottom rows
  are measured at the floor, the live one included, each over a window that takes no chords.
  Those floors were proved six
  ways, each reverted and cmp-checked: without the three floors each says "no minimum height"; at 280/320/320
  the three name what is cut (a 0-tall list view for 70 of two rows, the panel ending 292 down a 242-tall content,
  'Stream Deck Setup' ending 176 down a 150-tall nav column); without the main window's floor it says "no minimum
  height", and at 240 "START MATCH ends 222 down the window's 202 tall content, so it is off the window"; and
  Close with `Height="0"` is reported as "the Close button has no height, so its row is not laid out".
  `FlagPickerWindow` had the same fault and could not be measured at first: its tiles are pack resources found by a URI
  with no assembly in it, which WPF resolves against `Application.ResourceAssembly` — the entry assembly, taken once and
  not settable (`Application.ResourceAssembly = …` throws "cannot be changed after it has been set") — so the app found
  its flags and a test process found none. `FlagCatalog.Pack` now names the assembly it lives in, the correct form for a
  resource in a named assembly, and the picker builds in a test like any other screen: 305 tiles, 72.63 tall and 100
  wide. Swept from 640 down to the heights a window allows: its content is the window's height less 70 and its view
  that less 46 (a 12px spacer and Cancel), the STATES heading ending 22 down, the first tile's box at 103 and a second
  row at 184. The content then stops at the 46 points those fixed rows need and the view is 0 from about 110 tall — no
  flag at all, at any scroll position, and one whole tile needs 189 — so the floor is 320: two whole rows in a
  204-tall view, over the break at 300 where the second row only just fits (0.8 to spare). `TwoWholeFlagRowsStayInAShortWindow` counts whole rows from the
  top by the tiles' own boxes — the wrap panel lays out all 305, no virtualising — and `AtItsFloor` finds that screen's
  footer by the caption Cancel rather than Close. Proved four ways, each reverted and cmp-checked, with the mutant build
  rebuilt before believing the next run: without the floor "no minimum height"; at 200 "the view is 84 tall and holds 0
  of two whole flag rows, each 73 high"; tiles 68 points taller "the view is 204 tall and holds 1 of two whole flag rows,
  each 141 high"; and Cancel with `Height="0"` "the Cancel button has no height, so its row is not laid out".
  `WindowFloorTests` is the guard for the next screen: every window markup under the Controller must declare a
  `MinHeight` on its root element — a `MinHeight` on a control inside it is not a floor for the window — and the scan
  has to find at least one window, so it cannot pass by finding none. It reads the markup rather than building the
  windows, because most of them cannot exist without the app's services or a view model, and the floor is a declarative
  row in any case; a window built entirely in code would need that guard widened rather than dropped. Proved by
  removing Records' floor, which fails naming "PoolScoreboard.Controller\RecordsWindow.xaml", and restoring it.
  The other axis was swept too — every window from 1200 down to 260, 20 at a time and then at the break itself — and
  five of the six need a width floor, the flag picker being the one that wraps and loses nothing at any width. `MainWindow` has `MinWidth="1060"`: its setup table is fixed columns, and a
  narrow window paints the AWAY column's box and Delete past the content's edge. `HistoryWindow` has
  `MinWidth="660"`: a row keeps fixed columns — 130 for the time, 90 for the score, Delete — and splits the rest between
  three stars, so the two name columns are what a narrow window takes first. At the 420 first set, chosen for Delete's
  276 and the WON BY label's 408, they were 30 points, four characters of a name: nothing outside the edge, and no name
  inside it either. 660 gives them 110, sixteen characters, and leaves the WON BY heading at 477 with Delete's column
  ending on the content's edge — the 331 and 408 were the 420 floor's breaks, not this one's. The row's columns are flush,
  so a name that fills its cell ran into the score — and the away name into the winner's — with nothing between them,
  which only the ellipsis hid for the seeded names. The home name's gap is an 8-point spacer column paid for by the
  score's own 90, cut to 82, so the home name keeps its 110 and its sixteen characters. The
  away name has no spare width beside it — WON BY is the next star — so its 8 comes out of its own cell, leaving it
  over the 100 the fact holds it to. No floor moved for either. The subtitle above the list still wraps rather than
  being cut. `RecordsWindow` has `MinWidth="740"` on the same
  argument: its name column is the star against four count columns, a 330-point head-to-head panel and the 24 beside it,
  so the name column is the content less 562 — 124 at that floor, all of it the name's. Without a gap a name that fills
  its column ran straight into the PLAYED count and "Longname 3" read as one name; the 8 points that separate them are a
  spacer column, paid for by the four counts at 50 each. PLAYED alone was the first try and was wrong: its header ran into "WON"
  and "PLAYED WON" read as one heading, which is why the shot now holds
  every count header to 8 points of air in its cell. The name keeps its eighteen characters at the floor and the fact
  asks for 6 points of clear space beside it as well as the 100-point column, and the cell's `ToolTip` carries the
  whole name for the same reason History's do.
  The counts were 70 each until this review, which left the name 52 at 740; they are 50 now, which pays for the
  name's gutter, their headers — PLAYED and WIN % included — still fitting whole with their 8 points of air. `HelpWindow` has `MinWidth="660"`: its page sits beside a fixed 190-point nav and the 20
  beside it, so the page column is the content less the nav and its gap. That floor is not where the clipping stops: a floor set
  where the clipping stops leaves a few words a line — nothing cut, nothing readable — and the fact was rewritten to ask
  for the column instead, `TheNarrowPageIsWideEnoughToReadAndFitsItsLongestWord` holding the page
  scroller's viewport — the box less whatever bar the page needs, found from the panel the page holds rather than as the
  first one on screen — to 340 points, about fifty characters. It makes a second claim that no width can: that no word
  on the page is painted past the box around it. Wrapping breaks between words and not inside one, so that fault comes
  in with the text — a URL, a path or a data URI pasted into a paragraph — and not with a narrow window; the floor's
  bullets have 384 points for a word at 660 and the 82-character token it was proved with needed 496. It is the LOOK window's argument again: 540 for six whole
  rows rather than 245 for the last row that fits.   `FlagPickerWindow` gets none: its tiles wrap, so it loses
  nothing at any width — and its tiles load their flags lazily, which is why the window is affordable at all: each tile
  is a `SvgViewbox` whose `Source` is an SVG that SharpVectors parses when the source is set (13 to 40 ms each, measured),
  and setting all 305 at once made opening it take twenty-odd seconds for the two rows an operator can see. `FlagTile`
  holds the entry and a nullable source; the window loads the viewport on its first layout and half a screen either side
  on idle and on every scroll, and a tile keeps its flag once it has one. Opening went from 23.7 s to about 3 s with 63
  of 305 parsed, and `OnlyTheFlagsNearTheViewAreLoaded` holds it: nothing in the viewport may be blank, and not all of
  them may be loaded. The range comes from each tile's transform to the scroller, which is already viewport-relative —
  adding the scroll offset to it was invisible at the top of the list and aimed every scrolled load at the rows the window
  had just left, which the first picture of the scrolled window showed as a screen of empty black boxes with their labels
  under them. `LayoutUpdated` fills the first screenful (no dispatcher turn has to arrive first), `ScrollChanged` fills
  what a scroll reveals, and `EveryTileOnScreenIsDrawnAndAScrollFillsTheNextScreenful` renders the top and a screen three
  down, holding both pictures to no blank tile in view and the fill to under four seconds. The facts are one line each — `TheMatchRowsKeepAReadableNameInANarrowWindow`,
  `TheRecordTableKeepsAReadableNameInANarrowWindow`, `TheSetupFormStaysInsideANarrowWindow` and
  `TheNarrowPageIsWideEnoughToReadAndFitsItsLongestWord` — and all but the setup form measure a width worth reading, 100
  points for a name (fifteen characters at 13px) or 340 for a line of the page, rather than what a narrow window clips —
  and each of the two tables asks a second question a width cannot answer: `WindowSurface.Ellipsised` reads the seeded
  name's own text against the cell it was given, because a column wide enough to read and a name still on screen are
  different claims once the cell trims. Records seeds an eighteen-character name (119.8 against the 123.6 its floor
  gives) and History a sixteen-character one (103.3 of 109.8); both sit inside the 8 points a widened neighbour column
  would take and clear of the few a font update could add, which is what the pictures used to be the only witness to.
  History's fact takes the claims its header comment makes and proves them as consequences of the declarations — the home
  name's third of what the row leaves, the WON BY heading's last-star start, and Delete's last column ending on the
  content's edge — because the comment had already drifted: the numbers it held were the 420 floor's, and nothing showed
  them wrong until the floor moved. Both facts derive the star rather than pinning a width: History's name is a third of
  what its own columns leave after the Delete column's measured width, its heading the last star's start in the header
  grid, and Records' name what its four counts, their spacer and the head panel's gap leave. The fixed widths are pinned
  as the lists they are — Records' in both grids, the row's own and the window row holding the gap and the head-to-head
  panel, and History's in both of its — through one `WindowSurface.DeclaredColumns`, which reads a grid's absolute
  columns, compares them to the list it was handed, and returns that message, so the four pins cannot drift into four
  slightly different checks; each table is handed one list, which both of its grids are compared against, because two
  copies of `130, 8, 82` in the tests would drift apart as surely as the markup. So a count cut by six or the panel by
  thirty fails as a list before any column moves, and the 110, 477 and 124 the
  comments quote are what those declarations come to at the floors — a floor whose content stops giving them fails rather
  than deriving a quieter number. The window's non-client area is sized in device pixels, so the same floor leaves two
  machines two client widths; rather than asserting the numbers only at the 125% they were taken at, the input is pinned:
  `WindowSurface.ContentAtFloor` holds the 56 points of frame and margin at 100% and the 54 at 125% — 660 gives 604 and
  then 606, 740 gives 684 and then 686 — and a window that is not that width fails naming the content it got, so a frame
  change is caught wherever the suite runs. Each number is then an entry per scaling — 110 and 109, 477 and 476, 124 and
  122 — so the comment's figures are arithmetic on either machine rather than a 125%-only claim with the 100% ones
  appearing as a footnote after a red build.
  History also derives Delete's column — the one input nothing declares, since its column is `Auto` and the button sizes
  it — from that button's own caption, padding and border rather than pinning a literal: a font or a padding change
  moves the number with the layout, and the floor's check names the parts it moved by. The numbers those
  two comments quote are read back rather than trusted: `WindowComment` takes each window's header and the numbers in it,
  and `TheHeaderCommentQuotesTheNumbersItsFactsHold` holds them to the lists and the 125% figures the facts pin — both
  ways, every number a fact holds still quoted and every number the prose puts against the floor one a fact holds — so a
  comment edited on its own fails instead of drifting, which is how this review started. Neither half can pass on
  nothing: a comment reworded out of the shape a floor claim is read from fails on that emptiness, and a markup with no
  root `Window` is refused rather than read whole, since the whole file would put every attribute in the document in
  front of the number reader. The 100% figures need not be
  quoted: the comment belongs to the scaling it was measured at and the fact derives the other. The other four comments were brought to the same
  rule: each window's header quotes the numbers its facts hold
  — Help's 340-point page viewport, Look's 60-point box and slider with six whole rows at its floor, the flag picker's
  two rows — or those its markup declares, and the sweeps that chose each floor live in this log rather than beside the
  window.
  The setup form keeps the containment claim because its table is fixed 1022 across and cannot be squeezed at any
  width, so there is nothing to read there that a floor could improve. Two of those tables — History's and Records' —
  declare their columns twice, across the header and inside the template every row is built from, and a header over the
  wrong column is the one fault of a width change a picture cannot show: it still looks like a table. `WindowSurface.ColumnsOutOfLine`
  takes the window, the list's name, the heading the header starts with and how to read a row's name, and finds both
  grids itself — the list, its first row, the header that holds the heading, the cell holding that name — so each fact
  is one call rather than the same walk twice; it compares the two lists column for column and names the heading and both
  widths, reading the declarations rather than the laid-out widths, because a row's grid sits inside a padded border and
  equal columns would measure differently there. `TheRecordRowsUseTheSameColumnsAsTheHeader` and `TheMatchRowsUseTheSameColumnsAsTheHeader` each ask it, and
  Records' is the wider case — a count cell narrowed in the header alone leaves every row's cells exactly where they
  were. Proved by editing one grid only: Records' header PLAYED at `Width="44"` fails with "the PLAYED column is
  Width=\"44\" in the header and Width=\"50\" in the rows" while History's fact stays green, and History's header
  spacer at `Width="0"` fails on "column 2, which has no heading is Width=\"0\" in the header and Width=\"8\" in the
  rows" while Records' stays green, each reverted and cmp-checked. Help's fact also asks the word rule on its own,
  `WindowSurface.OverlongWords`, which `Clipped` runs on the blocks it has already collected: one walk of the tree and
  one `TextBlocksIn` filter feed both, so a fact and the sweep cannot disagree about which words are too long, and the
  word rule and its explanation are written once. `Ellipsised` is the same shape for the opposite fault: `TextWidth`
  against the cell's own width, one message naming both numbers and the name that no longer fits. They run over two shared helpers: `AtItsNarrowest` sets the width from `MinWidth` and
  refuses a window without one, and `Clipped` reports what a narrow window cuts — a control or a line drawn past either
  edge of the content, because one laid out at a negative offset is off the window as surely as one past its right edge
  (the live screen's footer sits flush at 0), and a word too long for the box it wraps in, which paints past that box
  without widening it, while text that trims on purpose (a long name in a table cell) is left alone. `WindowFloorTests` stays a height guard on purpose: a
  width floor is only owed by a screen whose content has a fixed width, so requiring one everywhere would invent
  numbers for the one window that needs none. Proved by removing each of the five `MinWidth`s in turn, which fails the
  fact that owns it, and by removing Records' `MinHeight`, which still fails the height guard.
  Order is the window test's to prove alone — a second check that read the labels' positions out of the markup passed
  while the window laid the column out wrongly, which is why it no longer exists. Both read the column from one
  `LookColumn` list in the tests, so a row added to the screen is added in one place. The app's converters live in
  `Themes/Default.xaml` with the rest of the look — `App.xaml` only merges it — which is what lets a window built on
  the test thread resolve the same lookups. The form itself is built
  from fixed widths — 220px combos, 70px numbers in a 140px label column, and the two players as 300px columns — rather
  than star-sized columns, so a field is the same width at any window size and maximising adds empty space instead of
  stretching every box. The players' fields are one table rather than two forms: a row per field (Saved Player, Team
  Name, Player Name, Race To, End-Cap Icon) with HOME's field and AWAY's side by side under those two headings, so each
  label is written once and the pair is read across a row. The two cells that are more than one control — the
  saved-player picker with its Delete, and the end-cap icon with its three buttons — are one `DataTemplate` each, shown
  twice with the side handed to them as `Content`; the icon's own commands live on `PlayerViewModel`, because that is the
  side the cell is bound to. Tab follows the markup — HOME's cell then AWAY's, row by row down the fields — so the
  keyboard order is the reading order; `SetupTableTests` pins both that order and the shared cells.
- The look's own rules: roundness and skew are not independent — a lean squares the bar's own ends,
  so the Roundness slider is greyed out (and dimmed) while the Skew slider is off zero — its value is kept, because it
  still rounds the score badges, the end caps and the clock, and it is what those ends return to at zero. Light Angle
  (0-360°, 15° steps) and Light Depth (0-100%) are the same kind of pair with Glossy Finish, which is what chooses a
  gradient over a flat fill at all: with it off they are greyed out and their values are kept, so ticking it back
  restores the light that was set rather than the defaults. All three use one `DimWhenDisabledSliderStyle`.
- The top of that screen is a **SETUP PRESET** row: a picker of saved setups, a name box, **SAVE PRESET** and
  **Delete**, and a status line instead of a dialog. A preset carries the look (theme, style, show/hide flags,
  clock drawing, stale cue), the game type and Race-To mode, both clock lengths and the overlay port — a named
  venue setup, where the profile keeps only the last one used, and no player names. Picking one calls `SetupPreset.ApplyTo`,
  which writes every setting through `GameManager` — the single route `OperatorProfile` uses, so nothing reaches
  state a way an edit does not — and the screen then re-reads state rather than writing its own copy back. The
  picker is an action, not an indicator: a save leaves it unpicked, because a name already selected cannot be
  picked again and that pick is how saved values are put back. `presets.json` holds up to 50, one entry per name
  ignoring case; a repeated name replaces, a blank one cannot be saved, and the file goes through `DurableFile`.
  A file written by another version is left in place and ignored until a save would replace it, which keeps it as
  `presets.newer.json` first — the same rule `history.json` and `match.json` follow, because an empty library is
  what a refused read returns and what the next save would write.
- Live view: score +/- per player, current-shooter toggle with a CALL EXTENSION button beside it, ball-group
  assignment buttons (8-ball only) or ball display (9/10-ball), new-rack/reset-match controls. The shared OVERLAY
  row (on both screens) ends with a **Shot Clock: Time / Line** button that swaps the countdown's drawing; it is a
  look setting, so it works mid-match and is saved with the profile. Beside the shared ball display sits a **CUE BALL**
  pad — a small clickable cue ball and a **Clear** button — that sets the same contact point the `/overlay/cueball` page
  sets, so mid-shot the operator does not have to leave the Controller for OBS's Interact window:
  `GameViewModel.PlaceCueBallSpin`/`ClearCueBallSpin` write through `GameManager.SetCueBallSpin`/`ClearCueBallSpin`,
  `CueBallContact.FromClick` maps a click to 0..1 fractions with the page's rim clamp, and the red dot is positioned by
  `CueBallContactOffsetConverter` and shown only while `GameState.CueBallSpin` is set, whichever side set it.
  `CueBallControlTests` holds the click rule, the state round trip and the drawn dot.
-   The top bar also says **who is watching** — `OBS: scoreboard 1 · cue ball 1` — counted from the pages' own event
  streams by `OverlayViewers`, because a serving overlay and a browser source that never loaded answer identically
  and the count is the only evidence available before a point fails to appear. It is per page, since a missing dot
  and a missing bar are different things to fix, and the line turns to the warning colour while either is zero; it
  hides while the offline banner is up, which says more. It says a page is connected, not that OBS is showing it: a
  source OBS keeps loaded while its scene is hidden holds its stream open. The host is handed the one object
  (`OverlayHost.Build`/`Start`), `OverlayHostSession` passes the counts on from a Kestrel thread, and `GameViewModel`
  hops to the window's dispatcher with them the way it does for a host that stops serving.
  The header also carries a small **shot-clock readout** — `0:32 · running`, `0:40 · waiting` after a new rack,
  `0:27 · paused` while the operator has it held, or `0:00 · time up`, hidden when there is no clock — so the
  operator does not have to look at the overlay to know where the shot stands. Beside it is one **PAUSE / RESUME**
  button whose label says which of the two it will do, because mid-match there is no third thing the operator
  could have meant by it; its `CanExecute` is "a clock is showing" (counting or held), so the button and the `H`
  key cannot disagree, and a clock waiting at its full length after a new rack has nothing to freeze. Beside it, one chip per player says who still has their extension (`Alice: 1 left`, dimmed
  to `Alice: used` once spent), because a second call from the same player is silently a no-op and the operator
  needs to know that before pressing CALL EXTENSION rather than after. CALL EXTENSION itself greys out, and the `E`
  key stops answering, while the player at the table has spent theirs — the command's `CanExecute` is that rule
  (`GameViewModel.CanCallExtension`), so the key and the button cannot disagree; a spent extension is a press that
  cannot be made rather than one Core silently ignores. The deadline is one instant and no state change arrives as it passes, so the readout is
  recomputed by a 250 ms `DispatcherTimer` (the same reason the overlay page ticks itself); `GameViewModel` takes
  the "now" for it as an injected clock, the way `GameManager` does, so a test can put it at an exact second.
- On startup, starts the Overlay's Kestrel host in-process, passing it the same
  `GameManager` instance the UI is bound to. That order — saved port, saved profile, resumed match, then the host
— lives in `Startup/StartupWiring` and is pinned by `StartupWiringTests`, because it used to be provable only by
running the app. `OverlayHostRunner.Start` returns null when the host cannot bind
  (the overlay port, 51234 by default, already taken — usually a leftover Controller) and logs the reason, so startup continues
  without the overlay instead of dying before a window exists. `OverlayHostSession` keeps that failure: the main
  window's top bar shows it (naming the process holding the port, via `Diagnostics/PortOwner`) beside a Retry
  button, so a dead overlay is visible and recoverable without restarting the app. While a host is up the
  session also probes `/overlay/api/scoreboard/state` every 3 s (2 s timeout, one confirming retry), because the
  host is started rather than run and its stopping token is never observed: a host that stops answering reports
  the port, releases itself, raises `Stopped`, and the view model shows the same banner and Retry again
  mid-match. A stop the app asked for is not reported. If the port turns out to be held by another
  `PoolScoreboard.Controller` that shows **no window** — a leftover that outlived its window, or one from a build
  older than the guard — the session closes it and retries the bind once, so the banner cannot become permanent over
  a port only a dead copy of this app is holding (`Diagnostics/StaleController`). A copy that still has a window is
  deliberately left running: that is somebody's session (an older build in use, an instance never shut down), and
  closing it would end their window mid-match — so the banner names it and asks for that window to be closed, and
  Retry takes the port back as soon as it is. The port is the operator's too: an OVERLAY PORT field in the top bar
  (1024–65535, `OperatorProfile.IsUsablePort`) rebinds the host as soon as it loses focus, the banner always names
  the port actually tried, and the choice is saved in `settings.json` — so another program sitting on 51234 costs
  one edit rather than the overlay for the session. Never
  this process, never a program that is not this app, and never a holder whose process cannot be read at all — "no
  window" and "cannot tell" are different answers, and only the first is acted on. The name and the window state
  come from one look at the process (`Diagnostics/StaleController.Observe`), so a holder exiting between them cannot
  have the decision describe one process and act on another; the name is checked once more immediately before the
  close, so a PID the OS has recycled cannot be hit. Window state is `Process.MainWindowHandle`, which enumerates
  the process's visible top-level windows and sends it no message: a minimized Controller (still visible, so still
  windowed) and a hung one both count as having a window, and only a hidden or gone window counts as none.
  `IOverlaySession` is what the window depends on, so the banner and Retry can be tested without a socket.
- The live view's shortcuts have **global twins**, because during a stream OBS has the focus and the Controller
  never does: `Hotkeys/GlobalHotkeys.cs` names each action and gives it a `Ctrl+Shift` chord (Q/P/A/Space/N/T/E), and
  `Hotkeys/GlobalHotkeySession` registers them with `RegisterHotKey` against the window **only while a match is
  running** — at setup they have nothing to act on and would be held against every other program on the machine. The
  registration sits behind `IHotkeyRegistration` so that rule is tested without taking keys from the machine running
  the tests. Bare letters are deliberately *not* what gets registered: system-wide they would take the letters and the
  spacebar from every other program, OBS's own text boxes included. `Ctrl+Alt` is not used either: Windows reports
  AltGr as Ctrl+Alt, so an Alt chord would swallow the `@` a German layout types with AltGr+Q and the `€` it types
  with AltGr+E, for every program on the machine; `Ctrl+Shift` types no character, and the price is that a program whose
  own `Ctrl+Shift+letter` shortcut is pressed mid-match gets a point scored instead. A chord another program already
  owns comes back as
  a failed registration, is logged through `Trace`, and simply does nothing; the window's own keys are unchanged, and
  `GlobalHotkeyTests` holds a drift guard that reads `case Key.X:` out of `MainWindow.xaml.cs`, so a window shortcut
  added without its global twin fails the build.
  The chords are the operator's, which is the answer to that recorded price: **CHORDS** beside **LOOK** on Match Setup
  opens `HotkeysWindow`, one row per action with the chord it is on and a key picker (A-Z, Space); the modifiers are
  fixed at `Ctrl+Shift`, because the other candidate is the fault — a `Ctrl`-only chord would take `Ctrl+Z`, `Ctrl+C` and
  `Ctrl+V`, undo, copy and paste in nearly every program, from OBS and everything else for as long as a match ran, which
  is worse than the collision moving the key is for. The window says that in its own words above the rows, and
  `HotkeysWindowTests` holds that sentence by its automation id rather than by any text on the screen, because the status
  line repeats it until the first change. A change reaches the session and `settings.json` as it is made, so a chord
  another program owns can be moved in the middle of a match rather than between two of them. The rules that made
  `Ctrl+Shift` safe belong to the parser, not the screen (`Hotkeys/HotkeyChordText`): no Alt, no Windows key, Ctrl and
  Shift in every chord, and a letter or Space at the end — so the screen cannot undo the AltGr reason the chords exist in
  the form they do. Two actions on one
  chord are refused by name, because Windows would hold only the first registration and the second action would answer
  nothing. `HotkeyChordSettings` is the one object holding the chords in force: `App` builds it from the profile it reads
  once at startup, `MainWindow` registers from it and re-registers on a change (the old chord goes back before the new
  one is taken, since an action's id is already registered), and `App` writes it back into the profile it saves, the way
  it does the port. A saved chord is `Core/Persistence/HotkeyChord` — an action name and text like `Ctrl+Shift+Q` — and
  `GlobalHotkeys.Chart` turns a profile into the chart to register: a chord this build cannot parse, one for an action
  it no longer has, or one another action already took leaves that action on its default, so nothing in the file can
  leave a shortcut answering nothing.
- Only one Controller runs per desktop session (`SingleInstanceGuard`): a named mutex elects the first process,
  and a second launch sets a named event so the running window comes to the front, logs that it is exiting and
  shuts down before restoring or saving the profile — a duplicate must never write defaults over the running
  instance's `settings.json`/`roster.json`.
- Everything the app saves lives under one root, `PoolScoreboard.Core.Persistence.AppDataFolder`: `%APPDATA%\PoolScoreboard`
  as the shell reports it, or as the `APPDATA` variable names it when the process was started with one. The variable is
  honoured because `Environment.GetFolderPath` asks the shell and ignores it, so a launch that names its own data folder
  - the packaging check starts the app on a temp one, so the check never opens the operator's settings - would otherwise
  write into the operator's. With nothing set the two are the same folder. It lives in Core because two programs need
  to agree: the Controller's five stores, the icon folders and `controller.log` take the root from there, and so does
  the setup's uninstall, which offers to delete that folder — two copies of the rule would eventually mean an
  uninstall that says it removed the saved data and did not. `RootFor(appDataVariable, shellFolder)` is the rule with
  both folders handed in, which is how it is pinned in Core.Tests without exporting a process-wide variable the
  parallel suite would share; `Root` is the single place the environment is read, and the packaging check proves that
  end to end.
- `Persistence/OperatorSettingsStore` reads/writes `%AppData%\PoolScoreboard\settings.json` plus the
  end-cap icon files; the saved profile carries the overlay port as well as the look and the last players. `App`
  applies the saved profile before the window exists and saves on a 750 ms debounce and on exit. The two steps that
touch the port are `Persistence/OverlayPortSettings`, extracted the way `MatchAutosave` was: `ApplySavedPort` hands
the profile's port to the session before anything binds (normalized, so one that cannot be bound becomes the
default), and `RecordPortInUse` stamps the session's port onto a profile being saved, so the next launch comes back
on the port the overlay was really served on rather than the default or a value that never reached the host. `settings.json`, `roster.json`, `match.json`, `history.json` and `presets.json` all go through
  `Persistence/DurableFile`, which writes the text under a `.tmp` name, flushes it to the disk and only then moves
  it into place — so a crash mid-save keeps the previous file, and a power cut cannot publish a half-written one.
  End-cap icon bytes go through the same helper (`WriteAllBytes`), so an icon a saved file names is either the
  previous image or the new one, never a truncated file left by a power cut.
- **Export and import** are `Persistence/BackupStore` (one file, where the operator puts it, written through
  `DurableFile`, refusing the same two ways the other stores do: a file that cannot be parsed is unreadable and one
  another version wrote is refused rather than read as this build's shape) and `Persistence/BackupService`, which reads
  or writes `settings.json`, `roster.json` and `history.json` through the stores that own them. The document is
  `Core/Persistence/BackupBundle`: the profile, both sides' artwork and each saved player's icon inline as data URIs — a
  backup that needed the icon files beside it would not be one file — cut to the caps of the files it came from. An
  import replaces the look, because it is one choice, and merges the two lists: `PlayerRoster.Merge` adds only names the
  roster does not hold, leaving the entry already here with the id its artwork is filed under, and `MatchArchive.Merge`
  adds only matches it does not hold, by match id or — for a hand-made record with none — by time and both names, newest
  first and under the 200 cap. That is what keeps the evening played since the export was taken. The window is
  `BackupWindow`, opened from **Backup** on the top bar: the two file dialogs sit behind `IBackupFilePicker` so the
  wiring is driven in a test, and the answer is a status line rather than a dialog box. `GameViewModel` applies what an
  import put back when the window closes — the profile through `OperatorProfile.ApplyTo`, so the overlay shows it
  without a relaunch, and the roster re-read, because saving the copy the screen was holding would undo the import.
- `Persistence/MatchStateStore` is the file; `Persistence/MatchAutosave` is the wiring around it, kept out of
  `App` so its rules are testable. From `Restore()` on it watches `GameStateChanged` and only re-arms a pool timer,
  so a burst of points costs one small write 500 ms later (the event arrives inside `GameManager`'s lock, often from
  an HTTP control thread, and the write never runs on the UI thread); `SaveNow` is the snapshot `App` takes in
  `OnExit`, when the debounce may not have run; and a state back at setup deletes the file, so a reset match is not
  resumed. Watching starts at `Restore()` rather than in the constructor on purpose: applying the operator profile
  fires the event while the match is still at setup, and that snapshot deletes the file the same launch is about to
  load. A snapshot is written through a stream and `Flush(flushToDisk: true)` before the move gives `match.json`
  its name, so a power cut cannot leave a published file that is empty or half written; the rename's own metadata
  is left to NTFS. `App` builds one, calls `Restore()` at startup after the profile and before the window, and
  disposes it on exit.
  `GameViewModel` therefore takes the game type, Race-To mode and both clock lengths from state — the saved
  profile wrote the last setup's choices there before the window existed, and a resumed 8-ball match shows its
  groups — and fills the live view from the restored snapshot, since no event fires until the operator touches
  something. A window launched over that match says where it came from, because a resume is otherwise silent: one
  line at the top of the live view, `Resumed the match from 21:14 — RESET to start fresh.`, or `from an earlier
  session` when the file holds no start. It is raised once at construction — a match already running when that
  window is built can only have come from the file, since `App` resumes it before `StartupUri` makes the window — and
  it clears with a state back at setup, which is the RESET it names. A point does not clear it: it is a note about
  the match, not a prompt, so there is nothing to dismiss.
  An unreadable `match.json` is moved to `match.corrupt.json`; one written by another version is
  left in place and ignored, until a save or a delete would remove it — the autosave writes a fresh snapshot, and
  the reset at setup clears the file, so both keep it as `match.newer.json` first (and write nothing when it cannot
  be kept). That store saves without reading first, so the keeping is what ends the refusal there rather than a
  later read.
- `Persistence/MatchHistoryStore` owns `history.json`, and a finished match files itself: the state change that
  brings the winner writes the record, so RESET MATCH or the next match cannot lose a result nobody remembered to
  save. The live view says "Saved to history" with the winner banner, and **SAVE TO HISTORY** is offered only when
  that write failed, as the retry — a full or locked disk is the one case with something left to do. The record
  is keyed on `GameState.MatchId`, which is what stops a second write — and a relaunch of the same won match, whose
  banner is still up — from filing a duplicate; the rule lives in `MatchArchive` against the file, so it holds
  across a restart. A rematch with the same names and score is a new match and is filed separately.
  `GameViewModel` files and looks the file up once per match, when its winner appears, which is how a match filed
  before the relaunch shows as saved instead of offering the button again — and how a win whose write failed before
  a crash is filed at the next launch. The reread when the History window closes only reads, so a record deleted
  there stays deleted rather than being written back by the banner behind it.
  The reading side is `HistoryWindow`, opened from the History button beside Help: given the store rather than a
  copy of the archive, listing the matches newest first with `MatchArchive.Standings()` as a chip per name, and
  letting one row be deleted behind a confirmation — the row goes, the chips are recounted from what is left, and
  `MatchHistoryStore.TryDelete` rewrites the file. Nothing there creates a record. Each row also carries how long
  its match took: `GameManager.InitializeGame` stamps `GameState.MatchStartedAt` from the clock it was given, the
  profile round trip carries it into `MatchRecord.StartedAt`, and `MatchRecord.Duration` is the distance to the
  winning point — a dash where no start is known, which is a record written before the field existed or a match
  resumed from a file that had none. Above the list, a SESSIONS chip per day of play, newest first and five of them,
  with the archive's own total under them (`MatchArchive.Sessions`, `TotalDuration`, `TimedMatches`); a session is a
  day because nothing in the file records when the app was running, so an evening past midnight is two chips.
  `StartedAt` is additive rather than a `history.json` version bump: it is nullable and an older build reads the file
  and only drops the starts. A bumped version would have been refused by this build, and the refusal path is where
  that would have gone wrong: `Load` hands back an empty archive for a file it will not read and the next save writes
  over it, so the first match filed after a downgrade deleted the season. A file written by another version is now
  kept as `history.newer.json` before that save writes — moved only when a save is about to replace it, so History
  and Records, which only read, leave it where the newer build left it, and a file that cannot be moved is not
  written over at all. The window is separate on
  purpose — the live view and the setup screen gained nothing but the save control. `HistoryWindowShots` is the one place
  it is looked at: the real window over a seeded throwaway archive at the width it opens and at its own `MinWidth`,
  read back before each PNG (the seeded home name in the first row and a name column at least
  `WindowSurface.ReadableNameWidth`, the row's five headers, no word past its box) and checked to differ on the axis
  asked for. Its record also carries, and asserts nothing about, the distance from the home cell to the SCORE cell and
  from AWAY to WON BY: both were 0 at 660 and at 780 before the margin, which the ellipsis hid for the seeded names and
  a name that fits its column exactly showed; the spacer and the margin make them 8 and the narrow fact holds them to
  `WindowSurface.MinimumGutter`. The three cells that trim carry the whole name as a `ToolTip`, because an ellipsis is
  how a name too long for the column ends and the tip is the only way to read the rest; the narrow fact fails if one
  says something other than its own text.
- **Records**, beside History on the top bar, is the archive read for a question rather than a list: a row per
  name that has played (matches, won, lost, win %) from `MatchArchive.PlayerRecords()`, and a head-to-head
  between two picks — "Alice 1 – 1 Bob", how many matches, and how the last of them went — from
  `MatchArchive.HeadToHead`, whose own rules refuse a blank name and the same name twice. It opens with the two
  who have won the most already picked, reads `history.json` through `MatchHistoryStore` when it is constructed,
  and keeps nothing: the counts are derived from the matches on every open, so no total can disagree with the
  records beside it. It changes nothing either — filing happens at the win, deleting is still the History
  window's. `RecordsWindowShots` is the one place it is looked at rather than measured: the real window over a seeded
  throwaway archive, drawn at the width it opens and at its own `MinWidth`, and the window read back before each PNG is
  saved — the seeded name in the first row and a name column at least `WindowSurface.ReadableNameWidth`, the table's
  five headers with air beside each count label, and no word past its box — with the two pictures then checked to differ
  on the axis they were asked for (the floor narrower, the name column wider at the default), because a render that
  ignored the requested width would describe one size twice. PNGs go to `%TEMP%\PoolScoreboard\records-shots`, or
  `RECORDS_SHOT_DIR` when set.
- `Diagnostics/TraceLogFile` appends every `Trace` line to `%AppData%\PoolScoreboard\controller.log`
  (attached first in `OnStartup`, disposed last in `OnExit`), so shutdown warnings can be read after the
  fact. At startup a log over 1 MiB is moved aside under its own last write (`controller.2026-12-09-191412.log`),
  and rotated logs older than a week are deleted, so a fault noticed a few sessions later is still on disk while an
  install that runs for months cannot collect them for ever. Each
  line is opened, appended and closed — no handle is held — so the log stays readable while the app runs.
  It never throws: an unopenable log just silences the file.
- An exception that reaches the top of the app — `DispatcherUnhandledException`, `AppDomain.UnhandledException`,
  `TaskScheduler.UnobservedTaskException` — is written to that log with its type, message, stack and inner
  exceptions (`Diagnostics/UnhandledExceptionLog`), and left unhandled so the app still fails the same way.
  A `settings.json` or `roster.json` that cannot be read or written logs a "Could not read/write …" warning and
  falls back to defaults instead of failing silently. A file that cannot be read, or that this build will not use
  (no `profile`, no `players`), is moved to `settings.corrupt.json`/`roster.corrupt.json` (replacing an older
  rejected copy) before falling back, so the next save cannot overwrite the only copy of the operator's setup. A
  rejected roster's icon files move into `roster.corrupt.icons\` at the same time, keeping the artwork the
  preserved entries refer to.
  Both files also carry a version now — `settings.json` has written `version: 1` since it was first written and
  nothing read it, and `roster.json` had none — so a file from a newer build is refused rather than read
  as though it were this build's and then rewritten without the fields that build added. The save that follows
  keeps it as `settings.newer.json`/`roster.newer.json`, with the artwork it names under
  `settings.newer.icons\`/`roster.newer.icons\`, and writes nothing when it cannot be kept. Those two stores save
  without reading first, so the keeping ends the refusal itself rather than a later read.
- `Persistence/PlayerRosterStore` does the same for `roster.json` and one icon file per saved player, its version
  check and `roster.newer.json` keep included.
  `GameViewModel` remembers both sides when a match starts and when the window closes, and each side's
  "Saved Player" dropdown fills name, team, Race-To and icon from a roster entry.
  The file the operator picks becomes that icon through `ViewModels/EndCapIconFile` — the mime type read from the
  extension, the 1.5 MB cap, the data URI handed to `EndCapIconData.ToDataUri` — kept out of the open-file dialog so
  `EndCapIconFileTests` can pin the rule without a window; the view model keeps only the dialog, the message box and
  the assignment.
  The bundled flags take the same route through `ViewModels/FlagIconFile`, which takes its resource loader as an argument
  so `FlagIconFileTests` can read a fake bundle. Both refuse what the next launch could not read back: an extension
  neither list names is turned away rather than carried as generic bytes, because the profile keeps only `image/*` data
  URIs, and a flag missing from the bundle throws as the packaging bug it is.
- Dark theme with operator-customizable accent color, consistent with the overlay's theme.

### PoolScoreboard.Setup (installer)

- One exe that installs PoolScoreboard and, run from the folder it installed into, uninstalls it. Nothing in it
  knows what a scoreboard is: it carries the published Controller app and puts it somewhere, so the app itself never
  grows an installer flag. `tools/build-installer.ps1` publishes the Controller, packs that single-file exe into this
  project as an embedded resource and publishes the setup the same way — which is what makes the download one file
  rather than a folder to copy. A plain `dotnet build` has no payload, so the resource include is conditional and the
  setup says it carries nothing rather than installing an empty folder. That script also starts what it ships, through
  one `Assert-ControllerServes`: the copy the setup installs and, after the zip is written, the exe unpacked out of it —
  each on a free port written into a temp `%APPDATA%`, polled until the state endpoint answers 200, asked for a
  cross-site write that must be 403 and a headerless one that must be 200 with the cue ball moved, then closed. A
  download that has never been started is a download that has never been seen to work.
- Per user, and deliberately so: the app goes to `%LocalAppData%\Programs\PoolScoreboard` (changeable from the
  window, which then installs into a `PoolScoreboard` folder inside the pick, so an uninstall can never take the
  operator's own folder with it), the two shortcuts go through the shell's own desktop and Start menu folders, and the
  Settings → Apps entry is under `HKEY_CURRENT_USER`. Neither installing nor uninstalling asks for an administrator
  password.
- Both shortcuts are decided on every install rather than only created, so re-running setup with a box unticked
  removes the shortcut an earlier install made instead of leaving one the operator just said no to. The uninstaller
  is a copy of the setup exe in the install folder — as large as the download, because it carries the runtime and the
  app again, which is what one self-contained file costs — beside an `install.json` naming the version, folder and the
  shortcuts that were asked for. `InstallRecord` reads and writes it; nothing trusts a folder's contents without it.
- An uninstall started from that copy takes its folder from the manifest beside it (or from the app, if the manifest
  has gone), never from wherever the exe happens to be — a copy dragged onto the desktop answers with the default
  folder rather than making the desktop the thing to delete. It hands the removal to a copy of itself in `%TEMP%` and
  exits, because a running exe cannot delete the folder it is in; that copy waits for the parent, removes the entry,
  the shortcuts, the folder, and is itself removed at the next start.
- Saved data in `%AppData%\PoolScoreboard` is untouched unless the operator ticks the box for it: an uninstall that
  quietly destroyed a season of results would be the worse mistake of the two. That folder is `AppDataFolder.Root`
  from Core — the same rule the app writes with — so the box names the folder the app really used, `%APPDATA%` and all.
- Its appearance is checked by rendering the window, not by describing it: `SetupWindowShots` writes
  `setup-install.png`, `setup-uninstall.png`, `setup-busy.png`, `setup-done.png`, `setup-failed.png` and — when a window
  placed off the desktop can take keyboard focus at all — `setup-focus.png`, to `SETUP_SHOT_DIR` (by default
  `%TEMP%\PoolScoreboard\setup-shots`) by the method the Controller's picture tests use: the window's background
  painted first, the content's margin added back around it. Rendering the content element alone loses the dark panel,
  because the grid inside has no background of its own, and cuts the margin's width off the right and bottom edges:
  that is how the first pictures of this window lost the Change button and the whole bottom row and still looked
  plausible. What those pictures changed: the stock white check box, which was the brightest thing in the window, is
  now the panel's own accent-filled box; the status line is collapsed while empty instead of reserving a band above
  the buttons that read as a failure; and the finished install no longer keeps the header that explains there is no
  administrator password to type, which is advice for a decision already made. `ShowDone` and `ShowFailure` are
  internal so those states can be entered and rendered without installing or failing anything on the machine running
  the test, and the failure picture is driven with the sentence an operator really gets from an uninstall with the app
  open. The busy state is internal for the same reason and for a second one: the failure has to be asked of a window
  that really started work, because an idle window has nothing to hand back — the first version of that check called
  `ShowFailure` on a fresh window and its "still usable" half could not fail. `TheBusyWindowIsDisabledAndAFailureHandsEveryControlBack`
  enters `ShowBusy`, holds every control that could change what is being written to disabled, and then requires each of
  them back after the failure; the busy picture is the other half of that, showing the greyed controls — the plain
  button style gained the disabled look it never had, because Change and Cancel still looked pressable beside a
  greyed-out Install. Every control template draws a `FocusRing` on `IsKeyboardFocused`, because replacing a control's chrome drops
  the theme's focus visual with it and a window you can tab through has to show where the keyboard is — pinned from the
  markup by `TheTemplatesShowWhereTheKeyboardIs`, since a window off the desktop cannot be relied on to take focus in a
  test; the picture is written when it does.
- `--quiet --install` / `--quiet --uninstall` (`--dir=`, naming the folder to install under the way the form's Change
  button does, so the app gets its own folder inside it; `--desktop=`, `--startmenu=`, `--purge`) do the same with no
  window and answer with the exit code, which is how the download is checked before it ships: the packaging script
     installs into a temp folder, confirms the files and the version in the Settings entry, launches the installed exe
  with `%APPDATA%` pointed at a temp folder and a port written into its `settings.json` (51234 is taken on the machine
  a developer is working on) and polls `/overlay/api/scoreboard/state` for a 200, holds the installed exe open for
  writing — retried for a few seconds, because a scanner can still have a just-written binary open, and that race must
  not fail a release — and expects the uninstaller to refuse with everything still in place, then runs that installed
  uninstaller and waits for the folder and the entry to go. So a release proves the download installs, starts, serves and removes
  itself — not merely that it compiles. The launch is skipped with a warning where another Controller is running, since
  only one may run per session, and it checks that the operator's own `%AppData%` was untouched, which is the claim
  the temp folder is making. It waits for the end state because the installed copy exits as soon as it has handed the
  work over, and PowerShell does not wait for a windowed exe it launches.
- It also refuses to install over — and to uninstall — a copy that is running: it asks the app's own file for an
  exclusive write and says "PoolScoreboard is running from …" rather than letting the change fail with a file-in-use
  error that names nothing. For a removal that ordering is the whole point: the entry and the shortcuts go first and
  the folder last, so a copy that was running would otherwise be unlisted and unshortcutted while its folder stayed,
  with no uninstaller left to run. The check is made in the installed copy before it hands the work to `%TEMP%` — that
  is the process the operator ran, and a quiet uninstall has to answer 1 rather than 0 — and again inside the removal,
  so no caller gets past it. The process list is deliberately not used — a scoreboard running from another install
  has nothing to do with this one, and the lock is about the exact file being replaced or deleted.

### PoolScoreboard.Overlay (ASP.NET Core, hosted in-process by Controller)

- `OverlayHost.Build` returns the host with every page and endpoint mapped but nothing started; `Start` is that
  plus the loopback address and `app.Start()`. The split is what lets `PoolScoreboard.Overlay.Tests` drive the real
  routes under `TestServer` without binding a port, and keeps one mapping list for the app and the tests.
- `/overlay/scoreboard` — browser-source page: scores, Race-To, shooter indicator, ball
  display, shot clock, operator colors. Read-only; polls or subscribes (SSE/WebSocket) for state. The shot clock
  is drawn only while the payload carries a deadline, reads red in its last five seconds, and ticks inside the
  page (`Date.parse` of the ISO instant, four times a second) so an OBS capture counts down between frames. The
  payload's `shotClockDisplay` picks which of the two drawings it uses: the numbers, or a line whose width is the
  fraction of the shot left (against `shotClockSeconds`, capped at a full line when an extension pushes the time
  past the length) and which takes its green/red from the same `low`/`expired` classes the numbers use, so the two
  can never disagree about when time is nearly up. An expired shot fills the whole track red rather than leaving it
  empty, because a drained line and a clock nobody started look identical. `shotClockArmed` draws a clock that is
  waiting at its full length without counting — the state a new rack leaves behind — dimmed so it cannot be
  mistaken for a running one. Each side of the bar also carries that player's shot-clock extension: an `EXT` tag
  in the side's accent while they still have the one the rack gave them, greyed in place once they have called
  it (kept on screen rather than removed, the way a pocketed ball stays on the tracker), and hidden outside a
  rack — at setup and after the winner — where there is nothing to spend. The whole board is scaled by a `transform`
  on a `.stack` wrapper that shrink-wraps it, so the page knows the board's own size (the page itself is exactly
  as wide as the source): it scales about its top centre, and the requested scale is capped at what the source can
  hold on each axis, recomputed per frame and on resize — past that the board would be drawn outside the source,
  where a transform cannot show it. The bar is three interior parts — the two sides and the centre band — and the
  operator's `skewAngleDegrees` slants the seam between the halves without transforming anything: each half is cut
  with a `clip-path` to the seam's slant, which keeps the bar's outer edges vertical, so the names and scores stay
  upright, the fills land on the bar's own square ends without the wedge a transform leaves in each corner, and   the `Glow` shooter indicator's ring (a 3px layer clipped with its side) stays on that end instead of leaning off it.
  Each half's fill is a layer of its own that overhangs the seam by `--seam-pad` and is clipped with the side, because
  a background cannot paint outside its own box: without that overhang the strip between the box and the slant showed
  the bar's black, which read as the centre band lying over the half instead of leaning with it — with it, the band's
  edges are the two fills' slants;
  the ring gives up its seam edge to one line the centre band draws across it, turned *against* the angle (a positive
  `--seam` leans the seam one way and a CSS rotation of the same sign leans a vertical line the other), so the glow
  closes along the shape it belongs to; the centre band paints above both halves, or the later sibling's fill eats the
  half of that line on its side. The `Triangle` pointer hangs on that same line, turning with it about the middle of its
  own base, so the two meet as one shape at any angle while the tip still points across at the shooting player's name.
  `--seam` — half the bar's height times the angle's tangent — is the one number the clips, the ring and that line read,
  and at 0° it is 0, so the upright bar runs the same geometry rather than a second one; nothing branches on a class for
  this, and the bar's ends take `--end-scale` (the operator's roundness, or 0 while a lean is set) while the badges,
  caps and clock keep `--radius-scale`. A half's outer corner takes that end shape only while the caps are hidden,
  because the ring curves to its own element's radius: with a cap on the end the half stops at the cap's straight side,
  34px inside the bar, so rounding there bowed the ring's 3px stroke inward over the fill and left the cap's black
  between the stroke and the bar's edge. The side fills' three-stop gradient takes its direction from
  `gradientAngleDegrees` (`--gradient-angle`, one direction for both halves, because one light falls across the bar) and
  its spread from `gradientDepthPercent` (0-100, where 50 is ±18 and −22 on each side's own colour — the look the bar
  shipped with), and its colour from `HomeLight`/`AwayLight` (`colors.homeLight`/`awayLight`): each bright end is that
  side's own colour with that side's light added channel by channel, so white adds the same amount to all three — the
  neutral lift the bar shipped with, and what an untouched theme still draws — while a tinted light warms or cools that
  end only. A flat finish is
  that spread at 0, so one gradient rule draws both and no class has to be kept in step with the flag. The bar's 1px
  rim light takes that same angle, and the two halves' lights mixed rather than one of them (`--rim`: one hairline cannot
  be two colours, and the band between the fills is the bar itself — home's fill ends at the band's left edge and away's
  begins at its right, so the fills never meet and a split between them would be a position across the bar's middle, not
  a boundary; the mix is white while both lights are white and the shared colour when a venue tints both). The edges the
  ramp's bright end faces are — the
  top
  at 180°, the left at 90°, two edges sharing the rim's one 0.25 between axes, so a diagonal light is not brighter than
  a square-on one), because a rim fixed to the top over fills lit from the side lights the bar from two directions at
  once. It is a layer above the fills, the band and the end caps (`.pill::after`, over `.center`), not an inset shadow on
  the pill: that paints under the pill's children, so the halves' fills covered it and only the band's slice of the rim
  ever showed. The caps are in it on purpose — the bar is one capsule, and a rim that stopped at them would break exactly
  where its edge curves, over the 34px of the bar's end. The drop shadow stays put, being the bar standing off the page rather
  than the light. `staleCueEnabled` is the opt-in mark for a dead stream: with it on, `scoreboard.js`
  waits four seconds after the `EventSource` errors — `source.onopen` and any frame cancel the wait, so a reconnect
  is never marked — and then dims the board, drains its colour and shows a `SIGNAL LOST` badge until a frame
  arrives. It is a timer on the *error*, not a watchdog on frames, because the host sends one frame per change rather
  than a heartbeat, so from the page a quiet table and a dead host look identical. The cue-ball page carries the same
  flag in its own payload (`CueBallStateDto.StaleCueEnabled`, from the same `GameState`) and runs the same rules on its
  own stream — the wait, the frame that cancels it, the drain and dim on `body.stale`, and the same `SIGNAL LOST`
  badge — because a frozen cue ball with nothing to say it is frozen is the fault the cue exists to fix. The page's
  payload carried none of the look settings before that, so the flag had no way to reach it.
- `/overlay/cueball` — separate browser-source page: a cue-ball graphic; clicking it places
  a red dot marking the spin/contact point. Independent of and separately positionable from
  the scoreboard overlay in the OBS scene. The Controller's live view CUE BALL pad writes the same
  point through the same `GameManager`, so the dot can be set or cleared from either screen.
- `/api/control/*` — local HTTP endpoints for Stream Deck buttons (add a point per side, undo
  the last point, shooter toggle, ball assignment, per-ball pocketed toggle, new rack, reset
  match, start/restart and hide the shot clock, pause/resume, the player's extension). Same `GameManager` instance as
  the UI.
- `Security/CrossSiteGuard` — middleware in front of every route that refuses the requests a browser makes for another
  site, because nothing else can: the control API is GETs (Stream Deck's Website action has no body and no other verb)
  and a GET with a side effect is what any open tab can fire with an `<img>` tag, while the loopback bind keeps the
  machine off the network but not the machine's browser off the app. A browser sending `Sec-Fetch-Site` is allowed only
  for `same-origin` and `none`; `same-site` is refused as well as `cross-site`, because another `localhost` page is a
  different origin. One without it is judged by `Origin`, which must name a loopback host. A client with neither header
  is not a browser and passes untouched, which is why the Stream Deck's documented buttons keep working, and reads are
  not guarded at all.
- `Diagnostics/TraceLoggerProvider` forwards the host's own `ILogger` warnings and errors to `Trace`, which the
  Controller's log file records — without it they went to the Console/Debug providers and a WPF process has no
  console to write them to.
- Both pages subscribe with a plain `EventSource` and nothing else, so an outage of the host is survivable on the
  OBS side: the page keeps its last frame while the stream is down, `EventSource` retries on its own, and the
  reconnected stream replays the current snapshot, so it catches up within a few seconds of a Retry without a
  refresh in OBS. Measured on the scoreboard page in Chromium, not OBS's CEF; the cue-ball page shares the
  pattern but was not exercised.

## Stream Deck Integration

- No custom Elgato SDK plugin — Stream Deck buttons hit the local `/api/control/*` HTTP
  endpoints directly (built-in "Website"/HTTP-request-style action), which is simpler to
  build and maintain and needs no separate plugin install.
- `streamdeck/` documents the button layout and which endpoint each button calls, so the
  actual `.streamDeckProfile` can be built/exported from the Stream Deck app using that
  mapping.
- Because the control API is local-only, Stream Deck control works with no internet
  connection, same as the rest of the app.

## Visual Reference

The developer wants the scoreboard's styling to draw on the World Nine Ball Tour (WNT /
Matchroom Pool) broadcast scoreboard as an additional visual reference, alongside the
overlays.uno Billiards Scoreboard already noted in README.md. Two WNT screenshots have been
reviewed as of 2026-08-14; see NOTES.md ("WNT visual reference — style cues extracted" and
"WNT visual reference: second screenshot adds shooter-indicator and ball-tracker cues") for
detail. Concrete design tokens for the `/overlay/scoreboard` page in Phase 3:

- A single glossy "pill"-shaped bar, capsule-rounded ends, subtle top-lit gradient.
- Deep violet/indigo bar fill (`ColorTheme.HomeBackground`/`AwayBackground`), white bold
  sans-serif text (`ColorTheme.HomeText`/`AwayText`, editable independently per side).
- White rounded-rect score badges with dark, high-contrast numbers, sitting inside the bar
  next to each player's name.
- A slightly darker center segment holding "Race to N" in smaller white text, separating the
  two player halves without a hard divider line. Its colour and its label's are the operator's own
  (`ColorTheme.CenterBackground`/`CenterText`, black and white by default).
- End-cap badges are rectangular national flags (slightly rounded corners) on black rounded
  caps at each end — not circular, and not a generic team-sponsor mark.
- Current-shooter indicator: a small right-pointing triangle (▶) next to the center Race-To
  segment, on the side of whichever player is currently shooting — a pointer, not a glow/
  highlight across that player's whole half.
- Ball tracker: a separate white capsule-shaped bar, horizontally centered *below* the main
  score bar, holding small colored circular ball icons (standard ball coloring, white number
  centered) for balls still in play. Note: the WNT reference removes pocketed balls from this
  row entirely rather than greying them out — that does **not** override this project's own
  decision (see "Ball Display Detail" above) that pocketed balls render greyed out in place.
- `ColorTheme.Accent` maps naturally to the score-badge/center-segment treatment.

Flag end-caps are now backed by data: `Player.EndCapIcon` holds whichever logo or flag the
operator picks, served to the overlay from `/overlay/api/players/{id}/icon` rather than embedded
in the state payload. What is still unresolved is nationality as *data* — there is no country
field, so a flag is artwork the operator chose and nothing selects one from a player's name.

This only informs the Overlay's own pages — the Controller's WPF operator console keeps its
existing dark theme (CLAUDE.md's "consistent with the overlay's theme" is a soft aesthetic
alignment, not a pixel match).

## Known Simplifications & Future Work

- Persistence covers the operator profile (`settings.json`: colour theme, scoreboard style, element visibility,
  the shot clock's drawing, the game type, Race-To mode and both clock lengths, and both players' setup fields) and the match in progress (`match.json`: scores, game type and Race-To mode, ball
  groups, pocketed balls, shooter, the shot clock and who has spent their extension), which is restored automatically on the next launch — there is no prompt, so
  RESET MATCH is how an operator discards a resumed match. A finished match files itself into `history.json` when
  it is won, and the History window lists those newest first with each name's wins and deletes one at a time; there
  is no filter and no bulk clear, and the history is capped at 200 matches. A record is
  per match rather than per player: the Records window's per-player totals and head-to-head are derived from those
  records when it opens rather than stored beside them.
- The shot clock's length and its extension are set on Match Setup (40 and 30 seconds by default) and are saved
  with the profile, so a relaunch comes back to the choices last used — the same way the game type and Race-To mode
  do. A setup preset carries both lengths (and the game type and Race-To mode) together with the look and the
  overlay port, so an operator can keep one named setup per venue and swap with one pick; nothing applies a preset
  at launch, the profile's own last setup opens instead.
  The clock itself travels in `match.json` as its deadline, a paused time or a waiting rack, plus the two
  extension flags: a relaunch shows the time that is really left — a shot whose deadline passed while the app was
  closed comes back at 0:00, not at full length — and a held clock is still held. It stops and hides with a reset,
  a won match or the clear route, while a new rack leaves it
  waiting at the full length for a manual start; a pause holds one shot's remaining time without stopping anything
  else, and ends with that shot. The operator's screen and the overlay both say who has an extension left — a chip
  per player on the header, an `EXT` tag on each side of the score bar — and CALL EXTENSION greys out once the
  player at the table has spent theirs. A call with no clock running is still ignored rather than refused: the button stays live
  while the clock is waiting or hidden, and only a spent extension greys it. The clock is either numbers or the line, never both, and the line
  carries no numerals at all — which is the point of it across a room, but means an operator who wants the exact
  time on screen has to leave the display on `Time`.
- The overlay's dead-stream cue is off until the operator turns `Stale Cue` on, and both pages have it: the flag rides
  in each payload (`GameState.StaleCueEnabled`), so one button turns one fault into one mark on the score bar and one on
  the cue ball.
- `controller.log` is capped by size: at startup a log over 1 MiB becomes `controller.<its last write>.log` and a
  fresh one starts. The rotated logs are then held by age rather than by count — `TraceLogFile.DefaultRetentionAge`,
  a week — so several sessions survive a fault noticed later, and the single `controller.old.log` earlier builds
  left behind is retired by the same sweep.
- The roster only holds players who have actually been on screen for a started match (or present
  when the window closed). A "Delete" button beside each side's picker drops an entry (and its icon);
  renaming means reusing the name, which updates that entry rather than adding one. The list is capped
  at 100; the match history stores results, not per-player statistics.

## Testing Notes

- Core logic (`GameManager`, models) is UI-free and unit-testable — put tests under
  `PoolScoreboard.Core.Tests` (xUnit or NUnit).
- `PoolScoreboard.Controller.Tests` covers the Controller's file-backed persistence
  (`OperatorSettingsStore` and `PlayerRosterStore`) against a throwaway temp folder. It targets `net8.0-windows` because it
  references the WPF project; the tests themselves touch no UI. `GameViewModelTests` builds the view model through
  its internal wiring constructor with a roster store in a throwaway folder, no dispatcher and no window, so what
  the   window shows at startup is assertable: a fresh launch stays on the screen's 9-ball, single, 40/30 defaults, a
  saved profile's game type, Race-To mode and clock lengths open on the screen, and a resumed 8-ball match shows
  its groups, its 8-ball layout and the live view with the restored scores. Window layout, dialogs and live interaction are
  still checked by hand against a real `GameManager`. `OverlayBannerTests` drives the top bar through a fake
  `IOverlaySession`, so no port is bound: the reason the session reports is the banner text, Retry asks the session
  again and clears the banner when it agrees, and a `Stopped` raised on the test thread updates the banner on a real
  dispatcher thread — the hop is asserted by the thread that raised `PropertyChanged`, not assumed.
`StaleControllerTests` covers the leftover rule both ways — a windowless copy of this app is closed, one that still
shows a window is not, and neither is this process or any other program — plus the one-snapshot look itself (a real
window shown on an STA thread, a spawned process with none, and `null` for a PID that cannot be read) and the close,
including the recycled-PID guard. The window is shown without activation on the shared WPF test thread
(`WpfTestThread`, the thread `HelpWindowTests` uses too: WPF allows one `Application` per process, and a window
on a second STA thread stalled inside `Show()` on CI), and the test waits on the window Windows reports rather
than on `Show()` returning — with every call into that thread bounded, so a `Show()` that throws or wedges fails
the test instead of holding the run open. That bound is two waits, because they watch for different faults: a fact waits
for its turn (the queue's business) and then for its work (the only part its budget pays for). Giving up on the first is
about progress, not elapsed time — a fact near the back of the queue may wait a while so long as the facts ahead keep
starting — and a queue with work in flight that has not overrun its own budget is busy, not stuck: the flag picker is
allowed thirty seconds and must not make every fact behind it fail at twenty. Only when nothing is running and nothing
has started for `StallLimit`, or when the fact's own turn has not arrived within `TurnLimit`, does a waiter give up — both
on the waiter's own clocks, never on a verdict about anyone else. There used to be a third: a queue-wide `Overdue` mark,
set when one fact's deadline expired, which failed every fact queued behind it on the spot. That failed facts that were
about to run, because a `Show()` that has outlived one fact's budget has not necessarily died — the work keeps going and
the next fact can have it. A real wedge now fails only the fact that asked: `AFactThatOutlivesItsOwnDeadlineFailsOnly-
TheFactThatAsked` wedges the real thread for 600 ms behind a 100 ms deadline, holds the failure to the budget that fact
passed, and shows the fact queued behind it waiting its turn and running, which fails under the old mark and passes
without it. That one fact is the whole of the deadline branch on purpose: the branch is a plain `Task.Wait` and says
"within 0.3s" for itself, so a fact that reached it through a seam of its own, or waited on the task and timed the
stopwatch, would be pinning the runtime rather than the queue. `WpfTestThreadTests` otherwise holds the turn rules and
the bookkeeping (`Running`), with the state and both limits handed to `WaitForTurn` so every case is asked without
wedging the shared thread. Nowhere in that file may a fact wedge the dispatcher on purpose unless showing what a wedge
costs someone else is the claim, which it is once.
Every message about the queue names the work it is about, taken from `[CallerMemberName]`: the fact told "no turn within
120s" is never the fact holding the thread, so without the name a wedge is a delay with no culprit. And every call into
the thread ends with `WpfTestThread.ExpectIdle` — work still inside it, or a background probe that does not answer within
five seconds, is reported against the call that left it, naming it with the seconds it has been in there — which is the
check every window fact gets for free from its last call, so a window left open or work queued and never awaited fails
where it happened instead of as the next fact's missing turn. Only work that was already in the queue when the checking
call was is blamed: every call takes a place as it enqueues, and work placed after the call belongs to a fact that has
still to make its own check, so it is left to that fact — the pipelined sibling's argument met from the other end of the
queue, and without it the check names the next fact's work whenever eleven classes queue on one thread. The drain reads
the queue again when its probe gives up, since a probe held up by work that arrived while it waited is that work's fact's
business too. Both branches are asked with the state and the probe
handed in, and a real leftover work is asked end to end by `WorkLeftOnTheThreadIsNamedByTheCheckThatFindsIt`. Two
harness bugs came out of writing it: an unbounded `Invoke` returned its task without waiting for it, so a check placed
after the work ran before the work had; and a work that started after its caller had given up threw on the disposed
start signal before the counter was ever decremented, leaving a phantom in flight that every later fact would be told
about — both now fixed, which is why `ExpectIdle` asks only work that ran to completion. That the check happens at all is
pinned by `TheQueueMakesTheIdleCheckAfterItsCall`, which counts the checks its own calls make through an ambient count
opened for the fact — one counter for the process moved under the fact whenever another class made a bounded call, so the
fact failed on arithmetic about work it never asked for, and `AnotherFactsChecksDoNotMoveThisFactsCount` holds a call
made on another thread to zero. Deleting the one line that calls
`ExpectIdle` leaves every other fact green, because everything else asks the check directly. Counting rather than catching
it in the act is the point — the first version parked work on the thread for six seconds so the check would find it, which
is a fact that holds the dispatcher and leans on which of two things the thread does first. The limits and the excuse are
measured rather than argued about: each caller's queue wait, its time inside the dispatcher, its idle checks and the
checks that excused later work are tallied as the calls are made, and the table is printed when the test host exits
(`CallSummary`, through a module initializer, because a passing run's own output is the only place a CI log carries it).
A log therefore says whether the twenty-second stall limit and the hundred-and-twenty-second turn limit still fit the
machine the suite runs on, and whether the leftover check is excusing work often enough to be decorative;
`TheCallSummaryReportsTheFactsWaitWorkAndCheck` holds the tally to a call that really queued behind a hundred milliseconds
of another fact's work and one that really slept, so an instrument that quietly records nothing fails instead of printing
zeros nobody reads. The hook that prints it is guarded too, because it is one line in a method nothing in the process
calls: `ExitHookTests` reads the `[ModuleInitializer]` method's own body for the `ProcessExit` subscription — found by
its attribute, so a rename does not retire the guard — and asks the writer it hands the runtime to print the table, which
is the half that can be run. Deleting that one line would otherwise leave every fact green and CI silent. The table also goes on the run's own page:
the hook writes it to the file `QUEUE_SUMMARY` names (`ci.yml` sets that to an absolute path for its Test step — the test
host's working directory is its own output folder, so a relative name lands in `bin/` and the step finds nothing — and a
follow-up step appends it to `$GITHUB_STEP_SUMMARY`), and the stress job names one file per attempt, fails the job when the loop's second half ends higher than its first
(`tools/check-handle-climb.ps1` compares the medians of the two halves at the last-turn reading — 56 handles or 16 GDI objects
apart, on halves of four attempts each, so the verdict lands on the eighth — both allowances are 1.8x the 95th percentile of
the noise the readings themselves produce: 30 handles, from a half of four drawn from each dispatch's own eight, and 9 GDI
objects from readings that span 12 to 30, because a sample of four dispatches understates the noise the way 7-to-12 did for
handles and a 1-to-4-apart one did for GDI — because a single attempt can carry a
sixty-six-handle spike that belongs to no caller while a drift of fourteen a run moves the halves' medians fifty-six apart,
so the number that ignores the spike still catches the drift. A half of three was too few: it turned a dispatch red on numbers
that finished level, 16 against 24 with three in each half and 19 against 18 with four. It reads the count
the last turn left rather than the one the exit hook prints, because that one is taken mid-teardown: measured, the shutdown
gives back 14 handles in a host that showed nothing at all and up to 43 in a full suite, always downwards and not
proportional to the GDI objects or threads that leave with it, so comparing it compares the suite plus however far teardown
had got — the exit count stays on the page beside it as the diagnostic it is, and a summary with no last-turn reading, or
one that says `not taken`, is reported rather than compared) and writes
its verdict onto the page under the handles row it is about — and `ClimbCheckTests` holds that script to both real
runs, a drift of fourteen a run, a GDI drift, a loop's own excursions and the four ways a summary arrives without a number, because the one
decision this loop makes was a pattern that once read every count as zero and passed — and puts that attempt's two numbers — its
slowest wait and slowest work against the limits — on the page, because eight whole tables is a wall of text nobody reads
and the numbers are only worth recording if they are looked at. The table's second row is the process rather than the
queue — `handles 412 -> 923 (+511), GDI objects 0 -> 18, threads 19 -> 71`, from `Process.HandleCount`, user32's
`GetGuiResources` and `Process.Threads.Count` against a baseline taken on the dispatcher thread as it starts, the thread
count riding along because it is what an attempt ending sixty-six handles high could be holding once its per-caller rows
say no caller holds it — and under it `mid-run at call 100: handles 903 (+488), GDI objects 18, threads 69`, the same
reading taken at the end of the hundredth turn (`WpfTestThread.MidRunCall`, three-fifths of the suite's 165 calls), which
is the one comparison the exit count cannot make: an attempt that ends high because something was left behind is high
here too, and one that ends high because the host released less on its way out is not. A run that never reached the
hundredth call says so rather than reporting a zero. Below it sits `before shutdown: handles 752 (+333), GDI objects 12,
threads 34`, which every turn rewrites so the survivor is the last turn's: the count immediately before the host starts
shutting down is the third reading the exit hook's own count is told apart by — mid-run differs from it means a fact was
still finishing, it differs from the exit count means the difference happened after the hook began — because a window or a bitmap a fact forgets to release
has no other symptom: every fact after it stays green, and this is the only number that would move. Each caller's row
ends with its own two numbers — what its turns added, measured across each call while its work has the thread — and the
rows are ordered by handle growth, because the run total says the process grew and only the row says which fact grew it.
A big number there is usually the fact that got there first rather than the fact that leaked: measured, the first window a
process shows costs about 250 handles and the first render target about 70, while every window and paint after that is
single digits — so the leak signature is several facts each paying a similar amount, not one row with the whole total. That
reading is held by a fact rather than a note: `RepaintingAWindowCostsTheProcessNothing` paints one window three times and
requires both repaints to stay within 25 handles, so a per-paint leak fails instead of being explained away as first-paint
cost. The wedge fact likewise asks
the queue's state (the overrun work is still in flight) rather than timing the gap with a stopwatch. The work's name and start are one immutable record published through
`Interlocked`, so a reader on another thread gets both or neither and no message can name one fact's work beside another's
clock. And a reported wedge costs the grace, not the turn limit: the fact whose turn ran out records the work that held
it, and the facts behind it wait `WedgeGrace` (2 s) for the thread to come back before failing at once naming that work —
the record is cleared when the thread next goes idle, so a `Show()` that was merely very slow costs nobody a turn limit.
The check belongs to the bounded `InvokeWithin` and to nothing else: a bounded call is the last thing its fact puts on the
thread, so the thread must be idle behind it. An unbounded `Invoke` may be one of two a fact is pipelining, and from
inside the queue a pipelined sibling and a leftover are the same thing — work that starts after yours. That is the flake
this cost, found by looping the suite the way the hook does four times over: `WorkThatWaitsItsTurnIsNotBlamedForTheWait`
runs one call on a pool thread and waits with a second, and the first call's check could run on its own thread *after* the
second had been granted its turn, naming that work as a leftover with `0.0s` on the clock. A "stand down while another
caller is waiting" flag was tried first and does not help, because the flag lags the work it marks. The honest cost is
Every window fact is checked: the screens that place their own window — `HistoryWindowTests`, `RecordsWindowTests` and
`HelpWindowTests` — go through `WpfTestThread.WithWindowBudget`, which is a bounded call with the one `WindowBudget`
(30 s) and so earns the same check, and the screens that use `WindowSurface.InWindow` get it from that, at the same
30 s — one number for every screen, because it bounds a wedge rather than measuring one. A fact that calls the unbounded
`Invoke` is the only thing left unchecked, and the suite has none that shows a window.
`AQueuedCallAheadOfAnotherIsNotBlamedForIt` runs the pipelined pattern fifty times so a regression fails here rather
than flaking in the suite. `WindowIdleCheckTests` is the guard for the next fact, and its claim is about the call rather than about a filename:
the unbounded `WpfTestThread.Invoke` belongs to the harness's own tests, which pipeline on purpose, and to nothing else —
read from every source in the project, so a window fact is covered wherever it lives. It used to read `*WindowTests.cs`,
and the `*WindowShots.cs` files hold window facts of their own: a call added to one of them passed unseen, and a
screen whose facts landed in `FlagPickerTests.cs` would have escaped entirely. Two assertions keep the widening from
silently reverting — a scan that does not see a `*WindowShots.cs` file fails, and so does one that finds no sources at
all — and the single exemption is checked to still make the call it is exempted for, since a stale allowance is how a
guard comes to pass on nothing. An earlier version also demanded each file mention one of the budgeted entry points,
which passed for a file that showed its window one way and made a five-second call another.

And the operator's own `%APPDATA%\PoolScoreboard` is guarded the same way, because until now that was held only by every
store being handed a temp root. `TestAppData` is a module initializer that captures the shell's real path and points
`APPDATA` at a fresh folder under the system temp folder before any test can resolve it, so a store built with the app's
default root writes there and not into the operator's folder — the guard has to hold for the test that does not exist
yet. `OperatorDataGuardTests` then asks `AppDataFolder.Root` and refuses the real path, naming it when the redirect is
gone, and reads the sources for `Environment.GetFolderPath`, the one bypass the redirect cannot cover because it asks
the shell rather than the variable. `MatchAutosaveTests` covers the autosave that used to live in `App`: a burst of
points becomes one snapshot, a reset deletes it instead of writing a blank one, the exit snapshot does not wait for
the debounce, changes after dispose are ignored, changes before `Restore()` are not watched (so applying the profile
cannot delete the match about to be resumed), a saved match is restored, a fresh install stays at setup, and an
unreadable file is kept aside without blocking startup. `StartupWiringTests` takes the order those pieces run
in at startup, which that suite could not see: the calls themselves in a recording-delegate test, and the real
pieces with only the file and the socket faked — the saved port already on the session when the overlay starts,
the profile's players and Race-To targets already in state when the match is resumed, the resumed 2–1 match
already on the board when the host starts — plus one source guard for the part that cannot be run, a window: no
window is built in `App.xaml.cs`, and `App.xaml` still declares `StartupUri`. `OverlayHostSessionTests` also covers moving the port: a
failed start is reported on the old port, `SetPort` forgets that reason and the next start serves the new one, and a
serving host is stopped because a listening socket cannot be moved. `GameViewModelTests` covers the field itself: a
usable port rebinds and saves, and one below 1024 snaps back to the port in use. The base address the Help window lists
is computed from that port, so the change announces it too — the first binding to `OverlayBaseUrl` would otherwise keep
naming the old port until something else refreshed it. `OperatorSettingsStoreTests` pins the
other half of persistence — a chosen port survives the round trip through `settings.json`, and a file written before
the port was a setting (no `overlayPort` key) gives `OperatorProfile.DefaultOverlayPort`. `HelpWindowTests` builds
the real Help window at 51241 and reads its 13 URL lines back, asserting every one carries that port and none carries
51234, which is the CI-side twin of the live check's Help step. It also reads the footer back through its live binding
and holds it to the `<VersionPrefix>` in `Directory.Build.props`: the window says `Version 0.53.78` while the props file
stamps that number, and a hardcoded line or an uncut commit suffix fails there rather than on a reporter's machine.
`HelpWindowShots` is the picture of that line rather than another reading of it: the same window drawn at the 920×720 it
opens and at the 660×320 floor, into `%TEMP%\PoolScoreboard\help-shots` (or under `HELP_SHOT_DIR`), each taken only
after the footer has been found by its automation id, read back as `Version …`, and its box found with a height inside
the window — its box rather than its `IsVisible`, which a window shown off the desktop does not make reliable — and the
two held to differing in width and in height, because where the line sits on screen is the one thing reading its text
cannot say, and a render that ignored the size asked for would describe one size twice. `OverlayPortSettingsTests` covers the two `App` port
steps with a session that records what it was asked for: the saved port reaches the session (and an unusable one
becomes the default), and a save records the port the session is on, not the one the profile still held. `NoHardCodedOverlayAddressTests`
guards the rule behind all of it: it scans the Controller's own sources — markup as raw text, C# only inside string
literals — and fails on a literal `51234` or on `127.0.0.1:` followed by a digit, so `$"http://127.0.0.1:{Port}/…"`
passes while an address with its port baked in cannot come back. Comments stay out of scope; several name both. `OverlayRouteTests` connects the six places a path is written
down — it reads the routes mapped in `PoolScoreboard.Overlay` and fails on any `/overlay` or `/api` path named in
`HelpWindow.xaml`, either page script or `OverlayHostSession`'s health probe that is not one of them, segment-wise,
so a route's `{...}` and the Help page's `N` match any one segment while everything around it must line up — plus a
second fact that fails if any of those sources stops naming a path, so the guard cannot go quiet. The Stream Deck
mapping is the sixth: `streamdeck/README.md` and `SETUP.md` spell the control endpoints again as full URLs, so
every `/api/control/…` path they name has to be a mapped route — `<N>` and `N` count as the ball-number
placeholder, and `/api/control/*` names the family rather than an endpoint and is skipped — with its own fact
that fails, naming the file, if either doc stops naming one — and the reverse, so a deleted table row cannot
slip through: every mapped `/api/control` route has to be named by one of the two files. Novel:
`OverlayLoopbackBindTests` holds the bind address still: no wildcard (`0.0.0.0`, `AnyIP`, `http://+`, `http://*`,
`[::]`) anywhere in the Overlay, and a string literal handing Kestrel a loopback address — literals rather than raw
text, because the class comment already says "127.0.0.1 only" and a comment must not count. All three guards read
sources through `RepositorySources` (the root walk, the `bin`/`obj` filter, the literal regex), so they scan the same
set. `NoExternalOverlayAssetTests` keeps the overlay offline, which CI had never checked at all: no absolute URL and
no scheme-less `//host` reference in any file under `PoolScoreboard.Overlay/Assets`. A web font or script from a CDN
would otherwise show up only as a half-styled page in OBS on the machine this is built for. The rule is the whole
scheme rather than a list of CDNs, because no asset needs one today; a data-URI SVG's `w3.org` namespace would be a
deliberate, documented exception rather than a silent allowance. `LiveCheckUiTextTests` keeps the live check's
contract with the window: it reads the literals the script hands UI Automation — `Invoke-WindowButton` labels,
`Wait-WindowText` patterns and their `|` alternatives, `NameProperty`/`AutomationIdProperty` lookups — and requires
each to still exist in the Controller. Where it looks matters: control names must *equal* the value of an attribute
that becomes a control name (`Content`, `Text`, `Title`, `Header`, `AutomationProperties.*`, `x:Name`), and
waited-for phrases must appear in a `Text` value or a C# string literal. A first draft that searched the sources for
the word "Retry" passed a mutation that renamed the button, because a `ToolTip` and
`Command="{Binding RetryOverlayCommand}"` still contained it. `PoolScoreboard.Overlay.Tests` is the HTTP level the
source guards cannot reach: 12 tests over the real endpoints, no socket. Every page and asset has to answer 200 with
its content type, the scoreboard and cue-ball payloads are checked against the pages themselves — every `state.…`
path `scoreboard.js`/`cueball.js` reads has to resolve in the JSON, so renaming `PlayerDto.Score` fails with
`home.score, away.score` — every `/api/control` route is checked against the payload the pages render — each score control moves only the side
it names (both sides arranged at one, so a no-op, a wrong side and a flipped sign all differ), undo removes the point
the scoreboard shows last, the shooter control flips `homeIsCurrentShooter` and back, each ball-group control assigns
its group and the complement (after switching to 8-ball, where groups exist), the per-ball toggle pockets and
unpockets, a ball number outside 1–15 is a 400, a new rack clears the tracker but keeps the score, and a reset clears
scores, groups and balls while keeping the chosen game type — the cue-ball contact round-trips through the
property names the page sends and reads, a player's icon comes back as its own bytes under the mime it was stored
with while an unknown player 404s, and each stream's first `data:` frame — the only picture an `EventSource` page ever
gets — carries the same paths that page reads (a payload that resolves on `/state` and not in the frame is still a
blank overlay), and a control call has to push a second frame on the stream that is already open, because that is the
only thing that updates OBS between page loads. Two guards keep the extension tags honest: the payload test
proves both per-player flags reach the page and that a new rack clears them, and a source guard reads the two
`classList.toggle('used', …)` lines and both tag ids back out, because the path guard only proves the paths the
page asks for resolve — a page wired to the other player's flag would pass it. Two things that test had to work
around: a full
`pack://` URI is only parsed once WPF has registered the scheme, so the theme dictionary is loaded by its relative
`/Assembly;component/` form; and a window's bindings resolve only once its tree is loaded, so the test shows the
window at (-20000, -20000) rather than merely constructing it. `MatchStateStoreTests` pins what a save leaves behind: the
published file opens with no sharing, is exactly the serialized length, parses back with every ball, and leaves no
`.tmp` behind — the state a power cut has to find — and that a file from another version is kept as
`match.newer.json` by both the save and the delete that would otherwise remove it. `SetupPresetStoreTests` holds
`presets.json` to the same guard. The `Flush(flushToDisk: true)` call itself is not observable from
a test, so losing power is still an argument rather than a measurement, unlike a killed process, which was checked
live. `MatchArchiveTests` pins the archive call: a finished match is
  recorded with both sides' names, teams, own targets, scores and winner; a match still in progress or back at
  setup records nothing; the newest is first; and the list drops its oldest at the cap instead of growing.
  `MatchHistoryStoreTests` pins the file the way `MatchStateStoreTests` pins `match.json` — a fresh read gets every
  byte, no `.tmp` is left, earlier matches survive, a match in progress writes nothing, an unreadable file is kept
  aside as `history.corrupt.json`, a file from another version is left in place and ignored until a save keeps it as
  `history.newer.json` first (a save that cannot keep it writes nothing), and the cap survives the round trip — and
  that deleting one match keeps the rest and reaches the file. `GameViewModelTests` covers the
  explicit save: a win on its own writes nothing; the button is offered only with a winner; pressing it files the
  match once and a second press files nothing; a match already in the file reads as saved when the view model is
  rebuilt from a resumed state; and starting the next match clears the saved mark. `HistoryWindowTests` reads the
  window back off the screen: three records come out newest first with their scores and winners, the win chips
  read "Bob 2" then "Alice 1", an empty archive shows the placeholder instead of a blank list, and deleting a row
  removes it from the list, recounts the chips from what is left and is gone from the file afterwards — while
  declining the confirmation changes nothing. `RecordsWindowTests` covers the window beside it: one row per name
  with its played/won/lost/percent, the head-to-head panel opening on the two who have won the most and following
  a changed pick (scoreline, match count, and the last meeting's names and score in the machine's own time zone),
  and an empty archive showing the placeholder and asking for two names. `MatchArchiveTests` also pins
  `Standings()` — the winner is credited rather than the loser, the most wins come first with names in order
  within a tie, one player across two spellings counts once under the newest spelling, and a nameless side credits
  nobody — and the records beside it: `PlayerRecords()` counts every name that played, losers included, one name on
  both sides once and a blank side for nobody, in the newest spelling; `Players()` lists them alphabetically for
  the pickers; and `HeadToHead` counts only the matches those two played, credits a win to the side each name
  played rather than to the home side, and answers nothing for a blank or repeated name or for two who have never
  met.
- Overlay/control-API endpoints should be tested against a `GameManager` test instance, not
  a live one.
- The page's own numbers are held by `OverlayPageNumberTests`, which reads `scoreboard.css` and `scoreboard.js` rather
  than the render: the ring and the seam line at 3px, the rim's 1px fallback, the shot clock's red and the stale cue's
  wait. Nothing else reads them — the HTTP tests drive payloads and `rim-look` reads pixels — and UAT quotes all five
  in OL-3 to OL-6, SC-2 and SC-16.
- The intervals quoted above are held by `TimingDefaultTests` — the overlay probe's cadence, timeout and confirming
  retry, both saves' debounces, the shot-clock readout's tick and the log's rotation point — because each was a number
  here that no test read.
- `.githooks/pre-push` mirrors CI (a parse of `tools/verify-live.ps1`, the Change Log entry for the version
  `Directory.Build.props` stamps, the Release build, then every test project) and is enabled per clone
  with `git config core.hooksPath .githooks`. `master` also has a required `build-and-test` check,
  which GitHub only enforces on merges — the hook is what covers direct pushes. A failing test is printed by name: the
  run writes one trx per project (under the default names, because one shared `LogFileName` overflowed and the first
  project's file — the one with the failure in it — was overwritten before it was read) and the hook lists the failed
  ones with the run's tail for their messages, since `dotnet test`'s summary says "Failed: 1" and never says which. CI's
  test step carries `--blame-hang --blame-hang-timeout 10m --blame-hang-dump-type none`: a test wedged on the shared WPF
  thread never finishes, and without it the job would spend its twenty minutes and end with a log that names nothing. The
  sequence file that names the running test is written per project, to `PoolScoreboard.<project>.Tests/TestResults/<guid>/`
  — measured here, not assumed: a deliberate five-minute sleep behind a twenty-second timeout aborted the run and wrote
  it under `PoolScoreboard.Core.Tests` — so the step after it uploads `TestResults/**` and `**/TestResults/**` as the
  `test-results` artifact, `if: failure()` only, since a runner is discarded when the job ends and that file is the whole
  point of the timeout. `if-no-files-found: ignore` keeps a failure in the build (no results written at all) from being
  buried by a step that failed on the empty folder. The same settings and the same artifact are what
  `.github/workflows/stress.yml` uses on a schedule: the Controller project's suite is run in a loop — eight times daily,
  or as many as a `workflow_dispatch` asks for — each attempt writing its own `TestResults/run-N`, so a rare flake is a
  red run with a named test rather than a story about somebody's machine. It is a workflow of its own because only that
  keeps the per-push path at one build and one run; it stops at the first failure, since the artifact and the log already
  name that attempt and the rest would only delay the evidence.
- `tools/verify-live.ps1` is what used to be hand-run in `%TEMP%` and vanished with it, so the seven things a unit
  test cannot reach are now repeatable: `port-change` (the OVERLAY PORT field moves the overlay to 51241, the choice
  is saved and a relaunch comes back on it, the modal Help window opens and lists the overlay on 51241 and no longer
  on 51234 — `HelpWindowTests` pins the same text in CI without the dialog — and a foreign listener on the
  *configured* port is named in the banner with Retry recovering), `crash-resume` (score 2–1, kill the process with no `OnExit`, relaunch and
  check the overlay serves 2–1 and the file was not deleted at startup, then RESET deletes it), `banner-retry` (a
  foreign process holds 51234, the window names it and offers Retry, and freeing the port then pressing Retry brings
  the overlay up and clears the banner) and `leftover` (a Controller built from the pre-guard commit `1acddbd` keeps
  the port with a window — it must be left alone and named with the advice; hiding its window and pressing Retry
  then closes it and takes the port), `cross-site` (the guard over real sockets rather than `TestHost`: a started
  match, then ball 7 asked for by five shapes of foreign request — a `no-cors` image, a `same-site` page on another
  localhost port, a foreign `Origin` with no fetch metadata, a rebinding page's own host in `Origin`, and
  `Origin: null` — each refused with 403 and the ball still on the table, because a refusal the page could notice
  would be too late; then the same toggle from a headerless Stream Deck request, `same-origin`, `none` and a loopback
  `Origin`, each 200 with the ball pocketed; the state read and the scoreboard page still answered cross-site, since
  reads are deliberately unguarded; a cross-site cue-ball POST refused and the headerless one accepted with the dot
  moved, then its clear refused cross-site with the dot still there and accepted headerless; and a cross-site
  `/api/control/shotclock/start` refused with no clock counting behind it — the probe is a real `HttpClient` sending
  exactly the headers a browser sends, since what the guard reads is the headers and not the route) and `rim-look`
  (the bar's 1px rim as pixels at 50%, 100% and 200% overall scale
  and at a 12° lean: the bar's rendered width proves the capture drew the style under test, and the rows it reads over
  every column along the bar's flat top says whether the rim is a whole line, a thinner one, or missing over a fill while
  the band still has it; the columns where the shooting half's ring itself lies under the rim — its own stroke, turning at
  a cap's straight side — are counted and left out of that lift, because 25% white over a saturated accent is not what a
  fill gives and the row beneath them is the accent, not a surface to measure against. The ring is told from a fill by
  the accent the payload carries, the colour the page draws that border with, so no hue is guessed and another theme's
  accent reads the same; the count is printed with the reading, and a bar whose ring covered every column throws rather
  than pass empty. Nothing asserts the count: the lift already fails on any column that lost its rim, and a ring bowed
  inward still puts a stroke or two under the rim on its way round, so that corner is the stylesheet's own guard's
  business (`TheShootersRingIsSquareWhereTheCapIsTheEndOfTheBar`), not this scenario's. Every reading is asserted
  against two defaults those numbers
  are arithmetic on: Light Angle at 180°, where one edge carries the rim's whole 0.25 and so draws 64 of 255 over black,
  and a black centre band, which is what the rim is read over — a changed default then fails as the default rather than
  as a strange pixel count). `rim-look` is the only scenario that needs a
  browser — it drives a headless Edge over the DevTools protocol on a throwaway profile and waits on the page's own
  `--ui-scale` and `--skew` before capturing, because a capture taken at load draws the *default* style: the CLI's
  `--screenshot` fires exactly then, and `--virtual-time-budget` never expires while the page's event stream is open,
  so a stale capture is caught by the bar's width rather than trusted. `auto-file` is the seventh, and the only one
  that does not use the operator's own data folder: it launches the Controller with `APPDATA` set to a temp folder,
  seeds `settings.json` there with Alice and Bob at Race-To 2 — the setup screen's name boxes carry no
  `AutomationId`, so seeding the profile is the only way to put names on it — and scores Home to 2 over the control
  API. It then holds the live view to "Saved to history" with no **SAVE TO HISTORY** button in the tree, the temp
  folder's `history.json` to one 2-0 record for Alice, the History window to that row, and **RESET MATCH** to a file
  byte for byte unchanged with the row still listed; the operator's own `history.json` is hashed before and after
  and the real `settings.json` is still absent, so a child that ignored the variable fails here instead of quietly
  writing into a real season. Run `dotnet build` first, then
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\verify-live.ps1 [-Scenario <name>]`. It backs up and
  restores `%APPDATA%\PoolScoreboard`, stops only the processes it started, needs the port free to begin (`-Port`,
  51234, and `-SecondPort`, 7 above it, for `port-change`), removes its git worktree, and exits non-zero naming the
  assertion that failed. CI cannot run it — it needs the real window and real sockets — so the workflow parses it
  instead (`Parse the live-check script`), naming the file, line and message when it no longer parses; the pre-push
  hook does the same when PowerShell is on PATH and skips it with a note otherwise. Every scenario starts from no saved `settings.json` (the operator's own file is the backup
  restored on exit), so `port-change` has the default to move away from and the others find the app on the port they
  test — without that, `port-change` leaves 51241 saved and the next three all launch a Controller already moved. `auto-file` takes a folder of its own instead, which is
  why it also asserts the real `settings.json` is still absent when it ends.
  Opening the modal Help window from a script needs two things worth knowing: UIA's `Invoke` on the button that opens
  it does not run the command reliably, so the script raises the window the way the operator does — minimize and
  restore to take the foreground, focus the button, press space — and the dialog is a child of the Controller in the
  UIA tree as often as a sibling of it, so it is looked for in both places. `LiveCheckParametersTests` covers what the
  parse check cannot: the script's `-Port` default is `OperatorProfile.DefaultOverlayPort`, the port-change step moves
  by the offset its own help states and lands on a port `IsUsablePort` accepts, and the scenarios it runs are the ones
  `-Scenario` accepts and the ones this file names.

## Manual Checks

`UAT.md` lists the scenarios that need a person at the screen — window layout, what is filed and what is not,
what survives closing the app — with preconditions, steps and expected results. The match-history scenarios are
MH-1 to MH-14. Add a scenario there when a behaviour worth checking by hand is added, and record the outcome
when one is run.

## Versioning & Commit Policy

Version format while pre-1.0: **`0.<major>.<ui>`**

- **Major functionality updates** (new features, new workflows, significant logic changes)
  bump the middle number: `0.1` → `0.2` → `0.3` ...
- **UI-only updates** (layout, styling, cosmetic/no-behavior-change tweaks) bump the third
  number under the current major: `0.1.1` → `0.1.2` ... Resets when the major bumps.
- Trivial fixes (typos, comments, formatting) fold into the next functional/UI commit.

The version itself lives in `Directory.Build.props` (`<VersionPrefix>`), which stamps every
project; bump it there in the same commit as the change that earns it, and keep it in step with
the `v0.<major>.<ui>-beta` tags. That is checked rather than asked for: `.github/workflows/release.yml` runs on a
`v*` tag, fails unless `tools/check-release-tag.ps1` finds the tag's number equal to `VersionPrefix`, and only
then publishes the single-file win-x64 build and attaches it to the GitHub release for that tag — as a
prerelease when the tag carries a suffix, so a `-beta` never takes the "Latest" badge from a finished version.
The run then checks its own downloads with `tools/check-release-assets.ps1`: both names and nothing else, a ranged
request answered 206, each file's own signature (`MZ` for the setup, `PK` for the zip), the length GitHub lists equal
to the length the CDN serves, and the portable zip's Controller stamped with the version — because a missing asset, a
half finished upload and an HTML error page in an asset's place all leave the step that created the release green.
The release page's notes are a line on where to report a problem, that entry's headline and first paragraph, and then
GitHub's own generated notes — `tools/changelog-notes.ps1` finds the entry, and an entry earns its version by ending
with it (`... 0.53.57.`) — so the page and `PROGRESS.md` cannot say different things, and the commit list after it is
generated rather than typed. One `gh release create` call gives both, because the REST API prepends the body it is handed
to the notes it generates; `--generate-notes` is therefore on that call only, since `gh release edit` (the re-run's
path) has no such flag.
The version is also on screen: the Help window's footer names it on every page, from `AppVersion`, which reads the
assembly's own stamp and cuts the commit the build appends — the one number `Directory.Build.props` writes, not a copy
that can drift, and the number a bug report can quote.
`ci.yml` runs the same check on every push, taking the version from `VersionPrefix`, so a bump with no entry for it is
a red push rather than a release that fails ten minutes in. `.githooks/pre-push` asks it before its build as well, so
the bump is refused on the machine that made it rather than after the push has left.
Every action the workflows run is pinned to a full commit SHA with the release it came from beside it
(`actions/checkout@11d5960a326750d5838078e36cf38b85af677262 # v4.4.0`), because a moving tag such as
`actions/checkout@v4` lets the action's owner change what runs in a job with `contents: write` without a commit here.
`ActionPinTests` reads every workflow under `.github/workflows` and fails on a `uses:` line that is not a full SHA or
that does not name its release.

Commits are **not** auto-pushed in this repo — confirm with the developer before pushing,
same as any other repo, unless they explicitly grant standing authorization for this project.
