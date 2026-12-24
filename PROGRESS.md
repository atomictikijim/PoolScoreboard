# Progress

Tracks what's changed and what's next during development. Newest entries at
the top of each section.

## Current Status

**Latest beta: `v0.53.86-beta` (2026-12-24).** The Change Log below is the record of each change, newest first; the
ranked follow-ups say what is next. The 2026-12-11 list is current: its first five items are done, and code signing
still waits on a certificate.

**Scope reset (2026-08-13):** This project is being redirected away from its original
league-based design (APA/USAPL/BCA/TAP with skill-level/Fargo-rating-driven auto Race-To) to
a general-purpose scoreboard: operator-set Race-To (single or split), operator-assigned 8-ball
solids/stripes groups, a current-shooter indicator, a customizable color scheme, OBS overlay +
Stream Deck control, and a separate cue-ball spin-dot overlay — all fully offline. See NOTES.md
("2026-08-13 — Project scope reset") for why, and CLAUDE.md for the target domain model.

**Phases 0-3 are complete (2026-08-13).** The league system is gone, the domain model matches
CLAUDE.md, the Controller has a working match-setup + live-view UI, and the OBS overlay page is
live:

- `PoolScoreboard.Core`: `GameManager`, `GameState`, `Player`, `GameType`, `RaceToMode`,
  `BallGroup`, `ColorTheme` — no league/skill-level/Fargo-rating anywhere. `GameManager` wins
  are decided by comparing each player's score to their own `RaceToTarget`; it also exposes
  `SetPlayerDetails` (the setup screen's writes), `ToggleCurrentShooter`, `AssignBallGroup`,
  `PocketBall`/`UnpocketBall`/`ResetBalls`, `SetColorTheme`, and the per-element visibility
  setters. Every mutation runs under one internal lock that raises `GameStateChanged` with a
  snapshot, so deliveries arrive in mutation order. One `GameManager` lives per app session; its
  `GameState` is replaced only when a match starts or is reset, and both keep the players and the
  operator's settings. Phase 3 hands the same instance to the Overlay host.
- `PoolScoreboard.Controller`: `GameViewModel` owns one persistent `GameManager` for the app's
  lifetime and mirrors its `GameStateChanged` events into bindable live-view state (score,
  current shooter, ball groups, pocketed balls). `PlayerViewModel` is setup-only and holds no
  `Player` of its own: its team name, player name, Race-To and end-cap icon fields write straight
  into `GameManager` state, so the overlay previews them as they're typed. `MainWindow.xaml` has
  two screens toggled by `GameInitialized`: a match-setup screen (game type, Race-To mode +
  value(s), color theme hex fields with swatch previews) and a live view (score +/-, current-shooter
  toggle, 8-ball group-assignment buttons + shared center 8-ball, numeric 1-9/1-10 ball row for
  9/10-ball, new-rack and reset-match controls). Balls render as colored circular buttons
  (`BallButtonStyle` in `Themes/Default.xaml`) that greyed out in place when pocketed —
  clicking toggles pocketed state through `GameManager.PocketBall`/`UnpocketBall`. Keyboard
  shortcuts (live view only): Q/P score home/away, A undoes the last point, Space toggles
  shooter, N starts a new rack.
- `PoolScoreboard.Overlay`: `OverlayHost.Start(gameManager)` builds and starts a Kestrel
  `WebApplication` bound to `127.0.0.1:51234` only, called from `App.OnStartup` with the same
  `GameManager` the Controller UI's `GameViewModel` is constructed with (`App.SharedGameManager`
  — no second copy of state). `ScoreboardEndpoints` serves `/overlay/scoreboard` (HTML/CSS/JS
  embedded as resources in the assembly, not physical `wwwroot` files, so single-file publish
  in Phase 6 won't need extra copy-output config) plus `/overlay/api/scoreboard/state` (one-shot
  JSON snapshot) and `/overlay/api/scoreboard/stream` (Server-Sent Events — pushes a JSON
  snapshot on every `GameManager.GameStateChanged`, using a per-connection `Channel<string>` so
  the WPF-thread event handler never writes directly to the response stream). The page applies
  the WNT-style design tokens from CLAUDE.md's "Visual Reference" (glossy violet pill, white
  score badges, darker center Race-To segment, circular end-caps) via CSS custom properties set
  from `GameState.ColorTheme` at runtime, plus a ball tracker row (pocketed balls greyed out,
  8-ball split by each player's assigned group) and a current-shooter glow on the active side —
  the shooter/ball-tracker treatment is a reasonable default per NOTES.md, not sourced from a
  screenshot. Verified end-to-end at the time (build, `dotnet test`, live HTTP requests against a
  running instance, and a standalone harness confirming SSE pushes fire correctly on
  `InitializeGame`/`AddPoint`/`PocketBall`); the pages have since been checked in a real browser
  and the Controller driven through its UI — see the 2026-11-26 entries below.
- `dotnet build` is clean across all four projects (0 warnings, 0 errors); `dotnet test` is 47/47.
  The Controller starts without a runtime binding/XAML crash, and both of its screens have since
  been driven through UI Automation and screenshotted (again, see the 2026-11-26 entries).
- `streamdeck/` documents the button-to-endpoint mapping (Phase 5) and the packaging procedure
  (Phase 6). There is still no exported `.streamDeckProfile` in the repo — by design, see
  `streamdeck/README.md`.
- Ball colors are placeholder standard billiard-ball colors (solid fills, no true half-white
  stripe rendering) pending the WNT visual reference (see "Pending: WNT visual reference"
  below).

## Next Steps

### Ranked follow-ups (2026-12-11) — new ground, most valuable first

Rewritten 2026-12-11, when the 2026-11-28 list ran out: items 1-13 are done, and item 12's signing half waits on a
certificate. What the earlier list finished is in the Change Log, not repeated here.

1. **A won match files itself.** The result reached `history.json` only when SAVE TO HISTORY was pressed, so RESET
   MATCH, or starting the next match, before that press threw the result away.
   *Done 2026-12-11: the state change that brings the winner writes the record, so a reset loses nothing. The live
   view says "Saved to history" with the banner, and SAVE TO HISTORY is offered only when the write failed, as the
   retry. A record deleted from the History window stays deleted — the reread when that window closes only reads.*
2. **A cue-ball control in the Controller.** The spin is set by clicking inside the OBS Interact window, so
   mid-stream the operator must leave the Controller to show it.
   *Done 2026-12-18: a CUE BALL pad on the live view, beside the shared ball display, sets the same contact point the
   `/overlay/cueball` page sets — a click maps to the same 0..1 fractions with the rim clamp — and a Clear button
   removes it early. A scored point clears both, and a dot set on the page shows on the pad.*
3. **Pin the release workflow's actions by SHA.** The half of item 12 that needs no certificate: a moving tag such
   as `actions/checkout@v4` sits in a job with `contents: write`.
   *Done 2026-12-18: every `uses:` line in `ci.yml`, `release.yml` and `stress.yml` names a full commit SHA with its
   release beside it (`# v4.4.0`), and `ActionPinTests` reads every workflow under `.github/workflows` to hold both.*
4. **Save the match setup with the profile.** The game type, Race-To mode and both clock lengths are not saved, so
   each launch returns to single mode and 40/30 unless someone picks a preset.
   *Done 2026-12-24: the profile carries all four and writes them through the same GameManager setters the screen's
   own edits use, so a launch opens on the setup last used; an older settings file without them opens on 9-ball,
   single, 40/30. A backup carries them too and an import puts them on the screen.*
5. **Carry the shot clock into a relaunch.** `match.json` holds no clock, so a resumed match starts with none, and a
   clear-and-start lies about the time left.
   *Done 2026-12-24: `match.json` carries the clock's deadline, paused time or waiting rack, plus the extension flags.
   A relaunch shows the time really left — a shot that expired while closed reads 0:00 — a held clock stays held,
   and a spent extension stays spent. An older file without the fields still resumes with no clock.*
6. **A sound in the last five seconds.** The clock only turns red, so nobody at the table hears it expire; an opt-in
   beep, bundled for offline use, makes the deadline felt.
7. **A log door in Help.** Help names `controller.log` but gives no way to open it, so a bug report arrives without
   the log and its version line.
8. **A backup that runs by itself.** Export works, but it needs a person to remember it; a rolling local copy, on
   exit or once a day, stops a rebuild from taking the season.
9. **History: filter by name, and a bulk clear.** The list holds up to 200 matches, so finding one night, or
   clearing a practice session, is scrolling and deleting one row at a time.
10. **Roster: rename in place.** A typo today makes a second entry under the corrected name, and the old one stays
    in the picker.
11. **A notice file in the installer.** The app ships 305 MIT and public-domain flag SVGs and the SharpVectors
    library, and the repository has no licence or notice file.
12. **A pass over `UAT.md`.** Several screens changed since the steps were written, and this file is the only record
    of the manual checks.

Item 12 of the old list — code signing — still waits on the certificate the developer has to buy.

Considered and deliberately not queued: tournament brackets and race-to-set sessions (a different product); a
phone/tablet control page (the loopback-only rule forbids it); an exported `.streamDeckProfile` (absent by design); a
full headless end-to-end run (still needs a real window); bundling a webfont (the pages use "Segoe UI", Arial, which
every Windows OBS install already has).

### Parked 2026-11-27 — the overlay CI guards: where to pick this up

Done and on `master` (CI green at 109 Core + 29 Overlay + 141 Controller, 0 warnings):

- Source guards in `Controller.Tests`, all sharing `RepositorySources`: `NoHardCodedOverlayAddressTests` (no literal
  `51234`, no `127.0.0.1:` + digit in the Controller's markup or C# literals), `OverlayRouteTests` (every
  `/overlay`/`/api` path named in Help, either page script or the health probe is a mapped route, and those four
  sources still name one; so is every `/api/control` path in the two `streamdeck/` markdown files),
  `OverlayLoopbackBindTests` (no wildcard bind, and a *literal* loopback address),
  `NoExternalOverlayAssetTests` (no absolute or protocol-relative URL under `Overlay/Assets`), `LiveCheckUiTextTests`
  (the AutomationId, control names and banner text `verify-live.ps1` drives still exist — matched by equality against
  the attributes that become control names, never a tooltip or a comment).
- `PoolScoreboard.Overlay.Tests` (net8.0, `Microsoft.AspNetCore.TestHost`) — the HTTP level: every page and asset with
  its content type, payloads checked against the `state.…` paths the embedded pages read, each stream's first `data:`
  frame, a control call pushing a second frame, the icon's 200 bytes and its 404, and all 13 `/api/control` routes'
  effects read back through the state payload.
- `OverlayHost.Build` (host mapped, not started) exists so those tests can use `TestServer`; `Start` is the same list
  plus the loopback address. CI parses `tools/verify-live.ps1` (syntax only) before building.

Re-verified since: on 2026-11-27 `tools/verify-live.ps1` with no `-Scenario` passed all four scenarios — 59
assertions, exit 0 — against the build from `073668b`, so the outstanding full live-check run is closed (see the
Change Log entry of the same date). What follows is what is still open.

Not open from this batch:

- The old "JS keys vs DTO without a server" idea is redundant — the HTTP payload tests do it against the real
  serializer, so don't rebuild it as a text comparison.
- **Script parameter parity** was the last item and is done (2026-11-27): `LiveCheckParametersTests` holds the
  script's `-Port` default to `OperatorProfile.DefaultOverlayPort`, its port-change offset to the offset its own help
  states and to `IsUsablePort`, and the scenario names the script runs to the ones it accepts and the ones CLAUDE.md
  names. It stays catalogued rather than re-adding doc drift: what it catches is a number or a name that moved in one
  place only.

Two things worth remembering from this batch: a mutation script must match the source's real indentation (a failed
anchor silently tests unmutated code), and a presence-only text guard passes on a `ToolTip` or a
`Command="{Binding …}"` name — both were caught only by running the mutation and reading the failure.

### Phase 0: Scope reset — remove the league system, fix the broken Overlay project (DONE)

- [x] Delete `Enums/League.cs` and `Rules/RaceRules.cs` from Core.
- [x] Add `RaceToMode` (Single/Split) and `BallGroup` (Unassigned/Solids/Stripes) enums to Core.
- [x] Rework `Player`: drop `League`/`SkillLevel`; add `RaceToTarget` and `BallGroup`.
- [x] Rework `GameState`: add `RaceToMode`, `CurrentShooter` (rename from `CurrentBreak`),
      `ColorTheme`.
- [x] Rework `GameManager`: drop `RaceRules` dependency; win detection compares score to each
      player's own `RaceToTarget` directly. Add `AssignBallGroup(player, group)` (8-ball only,
      the other player's group auto-flips to the complementary one),
      `SetCurrentShooter(player)`, and `PocketBall`/`UnpocketBall`/`ResetBalls` for the
      pocketed-balls set (see Phase 2).
- [x] Rework `GameViewModel`/`PlayerViewModel`: drop league/game-type-driven skill fields;
      add Race-To mode toggle (single/split) with the corresponding input field(s), and 8-ball
      group-assignment buttons.
- [x] Fix `PoolScoreboard.Overlay.csproj`: restore a working ASP.NET Core project, but
      structured to be hosted **in-process** by the Controller (see CLAUDE.md architecture)
      rather than run as its own executable.
- [x] Confirm `dotnet build` is clean across all three projects before moving to Phase 1.

### Phase 1: Core Tests (DONE)

- [x] Create `PoolScoreboard.Core.Tests` (xUnit) covering:
  - [x] `GameManager` init, scoring, undo/reset, win detection under both Race-To modes
  - [x] Ball-group assignment (assigning one player auto-flips the other; 8-ball excluded)
  - [x] Current-shooter toggling

### Phase 2: Scoreboard UI (Controller) (DONE)

- [x] Match setup screen: game type, Race-To mode + value(s), color theme picker
  (background/accent/text).
- [x] Live view: score +/- per player, current-shooter toggle/indicator, ball display
  (8-ball group-assignment buttons + fixed center 8-ball; numeric 1-9/1-10 row for 9/10-ball),
  new-rack and reset-match controls.
- [x] Pocketed-ball tracking: clicking a ball toggles it pocketed/live; pocketed balls render
  **greyed out** in place (not removed from layout) in both the 8-ball and 9/10-ball displays.
  Independent of 8-ball group assignment (group = which player it's shown under; pocketed =
  is it still on the table).
- [x] Keyboard shortcuts for score +/-, shooter toggle, new rack.

### Pending: WNT visual reference

- [x] Get a screenshot from the developer of the WNT (World Nine Ball Tour / Matchroom Pool)
  score bar — received 2026-08-13 (see NOTES.md, "WNT visual reference — style cues
  extracted"); design tokens recorded in CLAUDE.md's "Visual Reference" section.
- [x] Get further screenshots showing a current-shooter highlight and the ball-tracker
  graphic — received 2026-08-14 (see NOTES.md, "WNT visual reference: second screenshot adds
  shooter-indicator and ball-tracker cues"); tokens recorded in CLAUDE.md.
- [x] Apply the recorded design tokens (violet glossy pill bar, white score badges, center
  Race-To segment, circular end-caps) to the `/overlay/scoreboard` page — done as part of
  Phase 3.
- [x] Revisit `/overlay/scoreboard`'s shooter-indicator (triangle pointer, not a glow) and
  ball-tracker (separate pill below the bar, not embedded) against the newly recorded tokens —
  done 2026-08-14 as part of "Configurable overlay styling + live show/hide" below: the triangle
  pointer is now a selectable mode (`ShooterIndicatorStyle.Triangle`/`Glow`/`Both`), not the only
  option, since the operator-configurability request (below) made the WNT look one of several
  presets rather than a forced replacement.

### Phase 3: Overlay (OBS Integration) (DONE)

- [x] Host the Overlay's Kestrel server in-process from the Controller on startup, bound to
  `127.0.0.1` only, sharing the same `GameManager` instance as the UI.
- [x] `/overlay/scoreboard` page: scores, Race-To, shooter indicator, ball display, operator
  colors — no external CSS/JS/font references (must render offline).
- [x] Live updates via polling or SSE/WebSocket (avoid a hard requirement on JS libraries
  pulled from a CDN).

### Bundled end-cap icon set (DONE)

- [x] Shipped a built-in icon set alongside the existing custom-file "Choose Icon..." picker: 249
  country/territory flags ([lipis/flag-icons](https://github.com/lipis/flag-icons), MIT) and 56 US
  state/territory/DC flags ([nibsbin/us-state-flags-svg](https://github.com/nibsbin/us-state-flags-svg))
  — see NOTES.md for full licensing detail and implementation decisions. Additive: the custom file
  picker and Clear button are unchanged.
- [x] New "Choose Flag..." button per player opens `FlagPickerWindow` — a modal thumbnail grid
  (SharpVectors' `SvgViewbox`), grouped STATES-then-COUNTRIES, alphabetical within each group.
  Picking a tile reuses the exact same `Player.EndCapIcon`/live-preview pipeline as the custom file
  picker (`data:image/svg+xml;base64,...`) — no Core/DTO/Overlay changes needed.
- [x] Added the `SharpVectors.Reloaded` NuGet package (WPF-native SVG rendering, build-time/offline
  dependency only) since WPF can't render SVG natively; extended
  `DataUriToImageSourceConverter` to branch on MIME type so the existing preview swatch keeps
  working for both picker-sourced SVG icons and file-picker-sourced raster icons.

### Phase 4: Cue Ball Spin Overlay (DONE)

- [x] `/overlay/cueball` page: cue-ball graphic (pure CSS radial-gradient sphere, no external
  image), click-to-place red contact-point dot.
- [x] Independent of the scoreboard overlay — its own route, own embedded HTML/CSS/JS, own
  SSE stream (`/overlay/api/cueball/stream`) — a separate OBS browser source, separately sized
  and positioned from `/overlay/scoreboard`.
- [x] Persist/clear the dot per shot: **both** auto-clear on the next score change and a manual
  "Clear" button on the page itself (developer's choice, see Change Log) — `AddPoint` clears
  `GameState.CueBallSpin` unconditionally before applying the score, and the page's own "Clear"
  button POSTs to `/overlay/api/cueball/clear` for an early reset (e.g. after a foul).

### Phase 5: Stream Deck Integration (DONE)

- [x] `/api/control/*` endpoints on the same in-process Kestrel server: score inc/dec,
  shooter toggle, ball-group assignment, new rack, reset match.
- [x] `streamdeck/` folder: document the button layout and each button's target endpoint,
  so the actual Stream Deck profile can be built in the Stream Deck app from this mapping.

### Phase 6: Packaging (DONE)

- [x] `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`
  for a distributable build that doesn't require a separately installed .NET runtime.

## Known Gaps & Simplifications

- Persistence: the operator profile — colour theme, scoreboard style, element visibility, the game type,
  Race-To mode and both clock lengths, and both players' name/team/Race-To/end-cap icon — is saved to
  `%AppData%\PoolScoreboard\settings.json`, and the match in
  progress (scores, game type and Race-To mode, ball groups, pocketed balls, shooter) is saved to `match.json`
  after each change and restored on the next launch, so a crash or a forced restart costs nothing. Neither is a
  record of play: that is `history.json`, described below.
- The roster only remembers players who were on screen for a started match (or still there when the
  window closed). "Delete" beside a picker drops an entry and its icon; renaming means reusing the name,
  and the list is capped at 100. A finished match is filed to `history.json` only when the operator presses
  SAVE TO HISTORY (record model, archive call and save path), and the History window lists them newest first with
  each name's wins and deletes one behind a confirmation, but there is no export, no filter, no bulk clear, and no
  per-player detail beyond the win count.
- The shot clock's two lengths, the game type and the Race-To mode are saved with the profile as the last setup
  used (the profile's setup, not a named one — presets still hold named venue setups and the overlay port). The
  clock itself travels in `match.json` as a deadline, a paused time or a waiting rack, with the two extension
  flags: a relaunch shows the time really left — a shot whose deadline passed while the app was closed comes back
  at 0:00 — a held clock stays held, and a spent extension stays spent.
- Ball colors in the Controller's live view are placeholder standard billiard-ball colors,
  not yet informed by the WNT visual reference.
- Flag end-caps are artwork ("Choose Flag..." bundles country and US-state SVGs) stored as the
  player's `EndCapIcon`, now saved and restored with the player. There is still no nationality/flag
  property on `Player`, so nothing chooses a flag from a player's name.
- Settings are one flat profile in `%AppData%`: there is no per-machine/per-profile selection, and
  the icon files are replaced rather than versioned, so a cleared "Choose Icon" deletes the file.
- Keyboard shortcut keys (Q/P/A/Space/N) are a first pass, not confirmed with the developer.

## Change Log

### 2026-12-24 — A resumed match keeps its shot clock

- `match.json` held no clock, so a relaunch mid-match brought the scores and balls back with no clock at all: the
  operator's only way back was CLEAR and START, which claims the shot has its full length again — a lie about the time
  really left. The snapshot now carries the clock.
- `ResumableMatch` gains the clock's deadline (`ShotClockEndsAt`), the waiting flag (`ShotClockArmed`), a paused time
  (`ShotClockPausedRemaining`) and both extension-used flags, read by `Capture` and written back by
  `GameManager.RestoreMatch`. The deadline is kept as the instant, not as seconds left, so a relaunch shows the time
  that is really left: a shot that ran out while the app was closed comes back at 0:00, not at full length. A paused
  clock keeps its held time, a rack waiting at its full length stays waiting, and a rack where a player spent their
  extension does not hand it back. The fields are additive — the file version stays 1, and an older `match.json` still
  resumes with no clock as before.
- `RestoreMatch` reads a hand-edited file in one order — a deadline first, then a paused time clamped between zero
  and the shot plus one extension, then a waiting rack — and takes the clock off a match that is already won, so
  nothing counts down behind the winner banner.
- Tests: `ResumableMatchTests` cover a running clock with its extension deadline and spent flags across capture and
  restore, a paused clock that resumes from its held time, an armed rack, the clamped and ordered hand-edited cases,
  the clock hidden behind a win, and an older file with no clock; `MatchStateStoreTests` round-trip the three shapes
  through `match.json`; `MatchAutosaveTests` restore a running deadline and used extension from the file;
  `GameViewModelTests` show a resumed screen reading `1:02 · running` eight seconds into a 70-second shot, with the
  shooter's extension `used` and CALL EXTENSION greyed. Full suite: 743 tests, 0 failures, 0 warnings.
- Proved four ways, each restored and cmp-checked: removing the deadline from `Capture` fails with
  `Expected: 2026-12-24T20:01:10.0000000-05:00 / Actual: null`; removing the deadline assignment in `RestoreMatch`
  fails the same way; removing the extension-flag copy fails with `Expected: True / Actual: False`; and replacing the
  winner's `HideShotClock()` fails with `Expected: null / Actual: 2026-12-24T20:00:20.0000000-05:00`.
- `CLAUDE.md` and `README.md` say `match.json` carries the clock; `UAT.md` adds SC-24 for the hand check.
- Released as `v0.53.86-beta` on `5013c85`: master CI 51685609901 green, tag CI 51685845091 green, Release 51685845067
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153773761
  bytes, zip 81907961 bytes, Controller stamped `0.53.86.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
  0.53.86.

### 2026-12-24 — The match setup comes back with the profile

- Match Setup's game type, Race-To mode and both shot-clock lengths were the last things that returned to their
  defaults at every launch: only the look and the players were saved, so an operator who did not pick a preset
  opened on 9-ball, single, 40/30 — and an operator who did pick one had to pick it again every night.
- `OperatorProfile` now carries `GameType`, `RaceToMode`, `ShotClockSeconds` and `ShotClockExtensionSeconds`.
  `Capture` reads them from the state snapshot, and `ApplyTo` writes them through `GameManager.SetMatchPreview`
  and `SetShotClockLengths` — the same setters the screen's own edits use, so the lengths are clamped and nothing
  reaches state another way. A profile with nothing saved opens on 9-ball, single, 40/30, and an older
  `settings.json` without the fields reads as those defaults because they are additive (the file version stays 1).
- `GameState`'s own setup default is now 9-ball rather than the 8-ball enum default, matching the screen, so
  `GameViewModel` can take the game type and Race-To mode from state on every launch — the profile's choices at
  setup, a resumed match's own choices on the live view — instead of only for a resumed match. The clock lengths
  already came from state; they now also carry the profile's values. Changing any of the four saves the profile on
  the usual debounce, like the look, and an imported backup puts all four on the screen as well as in state.
- Tests: `OperatorProfileTests` assert capture and apply of all four and the defaults for an empty profile;
  `OperatorSettingsStoreTests` round-trip them through `settings.json` and read an older file as the defaults;
  `GameViewModelTests` open a profile-applied manager on the screen (8-ball layout, Split, 35/25), save the four
  choices and read them back through the store into a second view model, and check an imported backup reaches the
  screen. Full suite: 738 tests, 0 failures, 0 warnings.
- Proved three ways, each restored and cmp-checked: removing the four fields from `Capture` fails the profile and
  view-model tests; removing the two `ApplyTo` calls fails the apply and launch tests; restoring the old
  resumed-match-only condition in `GameViewModel` fails with "Expected: EightBall / Actual: NineBall".
- Released as `v0.53.85-beta` on `6de3231`: master CI 51582326676 green, tag CI 51582619750 green, Release 51582620013
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153773452
  bytes, zip 81907672 bytes, Controller stamped `0.53.85.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
  0.53.85.

### 2026-12-18 — The workflows' actions are pinned by commit

- The three workflows named their actions by moving major tag (`actions/checkout@v4`, `actions/setup-dotnet@v4`,
  `actions/cache@v4`, `actions/upload-artifact@v4`), so whoever owns an action could change what runs in this
  repository's jobs without a commit here — and `release.yml` runs with `contents: write`, so a changed action could
  reach the release and its tag.
- Every `uses:` line now names a full commit SHA with the release it came from beside it: checkout
  `11d5960a326750d5838078e36cf38b85af677262` (`v4.4.0`), setup-dotnet `67a3573c9a986a3f9c594539f4ab511d57bb3ce9`
  (`v4.3.1`), cache `0057852bfaa89a56745cba8c7296529d2fc39830` (`v4.3.0`) and upload-artifact
  `ea165f8d65b6e75b540449e92b4886f43607fa02` (`v4.6.2`). Each SHA was read from the action's own `v4` tag and
  checked as a commit through GitHub's API.
- `ActionPinTests` reads every workflow under `.github/workflows` — not only the three that exist — and fails on a
  `uses:` line that is not `owner/repo@<40 hex>` or that does not carry its `# vX.Y.Z` comment, naming the file, line
  and value. It refuses an empty set of workflows or uses, so a broken glob cannot pass over nothing.
- Proved two ways, each restored and cmp-checked: putting `actions/checkout@v4` back in `release.yml` fails both facts
  with "these actions are not pinned to a full commit SHA, so a moved tag or branch could change what runs:
  .github\workflows\release.yml line 31: actions/checkout@v4"; removing the `# v4.4.0` comment fails with "these pins
  do not name the release their SHA came from, so nobody can tell what to review or update:
  .github\workflows\release.yml line 31: actions/checkout@11d5960a326750d5838078e36cf38b85af677262".
- `CLAUDE.md`'s version policy and `README.md`'s development notes say every action is pinned with its release beside
  it and that `ActionPinTests` holds it. Full suite: 733 tests, 0 failures, 0 warnings.
- Released as `v0.53.84-beta` on `392dc4b`: master CI 50342880967 green, tag CI 50343118854 green, Release 50343118654
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153772758
  bytes, zip 81907379 bytes, Controller stamped `0.53.84.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
  0.53.84.

### 2026-12-18 — The cue-ball dot is set from the Controller

- The cue-ball contact point could only be set by clicking inside OBS's Interact window, so mid-shot the operator had
  to leave the Controller for another window to show the viewer where the cue ball was struck. The live view now
  carries a **CUE BALL** pad beside the shared ball display — a small clickable cue ball and a **Clear** button — and
  it sets the same point the `/overlay/cueball` page sets.
- `GameViewModel.PlaceCueBallSpin` and `ClearCueBallSpin` write through `GameManager.SetCueBallSpin` and
  `ClearCueBallSpin`, the same calls the page's endpoints make, so the overlay follows at once and a scored point
  clears both dots. `CueBallContact.FromClick` turns a click into the 0..1 fractions `cueball.js` sends, with the
  page's rim clamp: a click outside the circle lands on its edge in that direction. The red dot shows only while
  `GameState.CueBallSpin` is set, is positioned by a new `CueBallContactOffsetConverter` with the dot's centre on the
  contact point, and follows a dot set from the page as well as one set from the pad.
- Tests: `CueBallControlTests` — the pad writes the point the overlay reads (clamped by Core), a scored point clears
  it, the Clear command removes it early, a point set directly on `GameManager` (the page's route) reaches the pad,
  and `FromClick` maps the centre and quarters of the ball and pulls a corner click onto the rim. The window fact
  builds the real live view, asserts the Clear button is bound to the command, and reads the drawn dot back at the
  contact point — derived from the pad's and dot's own sizes rather than literals — then checks a scored point and
  Clear both hide it.
- Proved three ways, each restored and cmp-checked: without the `ApplyGameState` sync four of the five fail, the
  window fact reporting "the live view does not show a cue-ball dot after the pad set one"; with the rim clamp removed
  the corner click lands 0.707 from the centre instead of 0.5 on the rim; with the offset's half-dot removed the
  window fact reports "the cue-ball dot is at 16 across where the contact point puts it at 9".
- `CLAUDE.md`, `README.md`, `HelpWindow.xaml`, `UAT.md` (SC-23) and the `streamdeck/` notes say the Controller pad
  sets the same point as the page; `UAT.md` adds the hand check. Full suite: 731 tests, 0 failures, 0 warnings.
- Released as `v0.53.83-beta` on `b419a82`: master CI 50338375823 green, tag CI 50338612722 green, Release 50338612593
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153772755
  bytes, zip 81907377 bytes, Controller stamped `0.53.83.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
  0.53.83.

### 2026-12-11 — A won match files itself, so RESET MATCH loses nothing

- A finished match reached `history.json` only when the operator pressed **SAVE TO HISTORY**, which appears with the
  winner banner. RESET MATCH, or starting the next match, before that press threw the result away: the record was a
  decision asked for at the busiest moment of the night, and one wrong click lost it.
- The state change that brings the winner now writes the record itself, through the same `MatchHistoryStore.TryArchive`
  the button used. The live view says "Saved to history" with the banner, and **SAVE TO HISTORY** is offered only when
  that write failed — a full or locked disk — as the retry, so the one case with something left to do is still the
  operator's to fix.
- The reread when the History window closes only reads. Without that, deleting the match whose banner is still up
  behind the dialog would have written it straight back.
- Tests: a win files itself and pressing again files nothing; RESET MATCH after a win keeps the record; a history that
  cannot be written leaves the match offered for a retry (a folder where `history.json` belongs); and the delete path
  asserts the file stays empty after the reread. Proved by making the reread read-only: the first two fail with
  "Expected: True / Actual: False" and "The collection was empty", then the file was restored and checked.
- The full suite found a fault in the previous change's guard: `Attach_KeepsASecondRunThatEndedInTheSameSecond` pinned
  both logs' last write at 2026-12-03 19:14:12, and by today that is eight days old, so the week's sweep deleted the
  first filing before the second rotation and the test failed with "Expected: 2 / Actual: 1". It now stamps both logs
  five minutes before the run, to the second, and builds both names from that stamp.
- `CLAUDE.md`, `README.md` and `UAT.md` say the win files itself; MH-2 to MH-7 and MH-14 were rewritten for it.
  Full suite: 726 tests, 0 failures, 0 warnings.
- Released as `v0.53.82-beta` on `7f47165`: master CI 48794294594 green, tag CI 48794640459 green, Release 48794640448
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153771211
  bytes, zip 81905799 bytes, Controller stamped `0.53.82.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
- Checked live on the Release build, on a throwaway `%APPDATA%` (the app honours the variable), with Alice and Bob at
  Race-To 2: the winning point put "Saved to history" beside "Alice wins!" with no SAVE TO HISTORY button on the
  screen, and `history.json` held one match at 2-0. RESET MATCH returned to setup, took the line with it, and left
  the file byte for byte as it was; History still showed the row (2026-12-11, Alice, 2-0, Bob, Won by Alice, one win
  chip) and the operator's own `%APPDATA%` was unchanged.
- The auto-file win had been proven once, on a throwaway `%APPDATA%` with a script that was then deleted, so the one
  path no unit test reaches end to end — the win writing `history.json` from the window's own state change, the live
  view offering a line rather than a button, and RESET MATCH leaving the record in place — could not be run again.
  `tools/verify-live.ps1` has it as a seventh scenario, `auto-file`, so a change to any of those three is one command
  away: `-Scenario auto-file`.
- It launches the Controller with `APPDATA` set to a folder of its own (`Start-ControllerOn`, which is
  `Start-Controller` plus the child's own environment, since `Start-Process` passes only the parent's), seeds that
  folder's `settings.json` with Alice and Bob at Race-To 2 — the setup screen's name boxes carry no `AutomationId`, so
  a seeded profile is the only way to put names on it without typing — and scores Home to 2 through the control API.
  It then asserts "Saved to history" is on the live view and **SAVE TO HISTORY** is not, read through a new
  `Test-WindowButton` because a collapsed button is absent from the UI Automation tree rather than merely disabled;
  that `history.json` in that folder holds one readable record, Alice 2-0 Bob, `fileVersion` 1; that the History
  window lists it (2-0 and the wins chip naming Alice); and that RESET MATCH leaves the file byte for byte as it was
  with the row still in the window afterwards.
- The History window is opened through a new `Open-ButtonWindow`, which presses the button's own command. The
  operator's route - foreground, focus, space - was tried first and never opened the window, so it is gone rather
  than left in as a second way that never runs. Help and LOOK still use the key.
- The caption lookups are one helper, `Find-WindowButton`: `Invoke-WindowButton`, `Test-WindowButton` and the banner's
  Retry all ask it, so "press it" and "is it there" cannot come to disagree about what a button is.
- The isolation is asserted, not assumed: the operator's own `history.json` is hashed before and after, and the real
  `settings.json` — which the runner has just removed — must still be absent, so a child that ignored the variable
  fails here instead of quietly writing into a real season. The temp folder is removed with the rest of the run's
  temp files; the scenario leaves no settings behind, unlike `port-change`, so the others still open on their port.
- The first green run left its throwaway folder behind: `controller.log` stays locked for a moment after the app is
  killed, and the cleanup tried once and ignored the failure. `Stop-ProcessQuietly` now waits for the process it
  stopped, and the temp removal retries for up to five seconds, so a run leaves nothing of its own in `%TEMP%`.
- Ran green on 2026-12-11 against the Debug build: 23 assertions, exit 0 - the win, the missing button, the one
  record, the row before and after RESET MATCH, and both isolation checks - with no temp folder left afterwards; run
  again green after the two lookups were merged and the key route removed, same 23 assertions and exit 0.
- `CLAUDE.md`'s live-check paragraph names the new scenario and how it differs from the six that restore the
  operator's folder. `LiveCheckParametersTests` and `LiveCheckUiTextTests` still pass: every name, id and phrase the
  script uses is in the markup, and the scenario list it runs is the list it accepts.
- Developer tooling only, so no version bump.
  0.53.82.

### 2026-12-10 — The second run that ends in the same second gets its own log

- The counter behind a rotation's name — `controller.2026-12-03-191412-2.log` — was written with the feature and never
  run: the one test that produced two rotations let each land in its own second, so the name was free and the counter
  never moved. `Attach_KeepsASecondRunThatEndedInTheSameSecond` pins both logs' last write at one instant, so the
  second rotation meets a name already taken.
- It asserts both names exactly, and that each file holds its own run's tail and not the other's — the reuse it guards
  against is a run lost without a word, not a cosmetic slip.
- Proved by deleting the counter loop: the test fails with "Expected: 2 / Actual: 1", because the move onto a taken
  name is refused and the caught failure leaves the log unrotated. Restored, it passes, and `TraceLogFile.cs` is
  byte-identical to the commit before the proof. Full suite: 724 tests, 0 failures, 0 warnings.
- Released as `v0.53.81-beta` on `e47619a`: master CI 48456280184 green, tag CI 48456463873 green, Release 48456463847
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153771219
  bytes, zip 81905715 bytes, Controller stamped `0.53.81.0` — the page marks the release as a prerelease, and it shows
  the download paragraph, the report line, this entry's headline and first paragraph, then GitHub's Full Changelog link.
- Seen live on 2026-12-10, after all of that: the Release exe started twice on a temp `%APPDATA%`, with a 1.1 MB log put
  back between the two starts under the same last write. The first start filed `controller.2026-12-10-032007.log` and the
  second `controller.2026-12-10-032007-2.log` — the counter, run for the first time — each holding its own run's last
  line, and a fresh 48-byte `controller.log` carrying the `--- Controller started ---` line. 0.53.81.

### 2026-12-10 — Rotated logs are kept by age, so a fault noticed later can still be read

- `TraceLogFile` kept exactly one previous run: at startup a log over 1 MiB replaced `controller.old.log`, so the
  second rotation deleted the first, and a fault noticed three sessions later had nothing left to read. A rotation now
  files the log under its own last write, to the second — `controller.2026-12-09-191412.log` — so each rotation adds a
  file rather than replacing the one before it. Two runs ending inside the same second get `-2`, `-3` after the stamp,
  because a name that overwrote its neighbour would lose a run silently.
- Startup then deletes rotated logs whose last write is older than a week (`TraceLogFile.DefaultRetentionAge`,
  `TimeSpan.FromDays(7)`): an install that runs daily holds about seven small files, and one that ran months ago keeps
  none of its own. Files are matched by name (`controller.*.log`), which is also what retires the single
  `controller.old.log` that earlier builds left behind.
- The sweep runs before the rotation, and both it and the move stay silent on failure: an unopenable folder, a refused
  handle or a file another tool is reading leaves the log where it is. Diagnostics that cannot be filed must not stop
  the app from starting.
- Tests: a rotation's name is asserted exactly (`controller.2026-12-03-191412.log`, from a last write set to that
  instant); a second rotation leaves two rotated files with both tails readable; a sweep at the default age keeps the
  6-day and 1-day files and deletes the 30-day one and a 30-day `controller.old.log`; and the under-the-cap case now
  asserts that there is no rotated file at all. `TimingDefaultTests` holds the week beside the megabyte.
- Proved two ways, each restored and cmp-checked: without the `ForgetOlderRuns()` call the age test fails with
  `Assert.False() Failure / Expected: False / Actual: True`, and with the single `.old` name put back the pair fails as
  "Expected: 2 / Actual: 1" and "Expected: \"controller.2026-12-03-191412.log\" / Actual: \"controller.old.log\"".
- `CLAUDE.md`'s two paragraphs and `README.md`'s diagnostics paragraph say the week and the name now. Full suite: 723
  tests, 0 failures, 0 warnings.
- Released as `v0.53.80-beta` on `fb49e76`: master CI 48451065188 green, tag CI 48451304164 green, Release 48451303921
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153771215
  bytes, zip 81905870 bytes, Controller stamped `0.53.80.0` — and the page marks the release as a prerelease and shows
  the download paragraph, the report line, this entry and then GitHub's Full Changelog link. 0.53.80.

### 2026-12-09 — The Help window's floor keeps its last nav button, and the guard reads the row

- The 320 floor cut "Stream Deck Setup". The 0.53.78 floor picture showed three whole buttons and the fourth sliced at
  the fold, and the measurement agreed: the nav column's own end sits 128 above the window's bottom edge, so at 320 the
  column is 150 tall while the fourth button ends 176 down it. The column's four buttons are the fixed part of the
  panel's row — only the page beside them scrolls — so the floor is 360 now: the column ends at 232 and the last button
  at 218, 14 points inside it.
- `EveryNavButtonStaysInAShortWindow` missed it because it compared every button with the content's bottom edge, 242,
  where a button ending at 218 passed: the fault was two rows below the bound it read. It now compares each button with
  the column that draws it, found as the grid the nav panel sits in, so a button may not end past its own row. Proved by
  putting the floor back to 320, which fails with "'Stream Deck Setup' ends 176 down the nav column's 150 tall row, so
  it is cut off", and restoring it, which passes.
- The markup's comment said 320 kept all four on the window and that the last was clipped below about 296; both were
  arithmetic about the wrong edge. It now carries the numbers this entry holds, and `CLAUDE.md`'s HelpWindow paragraph
  says 360 and 346 with the same figures.
- Both pictures were drawn again, at the 920×720 it opens and at the 660×360 floor: the version line is whole at the
  bottom left on Close's row in both, and the floor picture shows all four nav buttons. Full suite: 720 tests, 0
  failures, 0 warnings.
- Released as `v0.53.79-beta` on `5e87931`: master CI 48390785330 green, tag CI 48391148607 green, Release 48391148618
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153771217
  bytes, zip 81905574 bytes, Controller stamped `0.53.79.0` — and the page marks the release as a prerelease and shows
  the download paragraph, the report line, this entry and then GitHub's Full Changelog link. 0.53.79.

### 2026-12-09 — The Help window's footer is looked at, at both sizes

- The footer's version line was guarded by reading it back, which says what it says and nothing about where it sits: a
  line cut off below the page, or pushed under the Close button, passes that fact. `HelpWindowShots` is the sixth shot
  class and the picture of it — the real window drawn at the 920×720 it opens and at the 660×320 floor, the two PNGs a
  run leaves in `%TEMP%\PoolScoreboard\help-shots` (or under `HELP_SHOT_DIR`), the folder's name joining the other
  local renders in `.gitignore` so a copy left in the repository is never committed.
- Each picture is taken only after the footer line has been found by its automation id, read back as `Version …`, and
  its box found with a height and inside the window — so a picture of a window whose binding did not resolve, or whose
  line is drawn off the page, is refused rather than saved. The box rather than `IsVisible`: an element of a window
  shown off the desktop is not something a visibility flag should be trusted for. The two must also differ in width and
  in height, because a render that ignored the size asked for would describe one size twice and look right.
- The footer was handed to the test's own thread to assert on at first, which throws — a `TextBlock` belongs to the
  thread that made it. Its text and its box are now read inside the render, on the window's thread, and the fact gets
  strings and a rectangle. It builds clean and reads the same two pictures either way; the fault was in the guard, not
  the window. `IsVisible` was the first thing asked of it and was dropped: a window shown off the visible desktop is not
  something a visibility flag should be trusted for, and a line with no height or one ending past the window is the
  fault worth naming.
- Proved: the floor picture is the narrower and the shorter of the two, and both show `Version 0.53.78` beside Close at
  the bottom. Two lines broken in turn, each restored and checked: the footer collapsed in the markup fails with
  "help-opening.png gives the footer line no height, so it is not on the page", and the height left unapplied in the
  render fails with "the floor picture is 853 tall and the opening one 853, so the height it was asked for was not
  applied". Full suite: 720 tests, 0 failures, 0 warnings.
- Both pictures were read: the version line sits at the bottom left on Close's row, whole and not shortened, at both
  sizes. The floor picture also shows what this entry first said it did not: the nav column is cut at the fold there —
  "OBS Studio Setup" sliced and "Stream Deck Setup" not in shot — so `MinHeight="320"` did not keep all four buttons
  on the window as its comment then claimed. Measured at 660×320, the column runs 43 to 226 down a 242-tall content and the
  footer's row begins at 217, so the fourth button (180–218) finishes under that row. `EveryNavButtonStaysInAShortWindow`
  passes it because it compares each button with the content's bottom edge rather than with the row that holds the
  column, whose end is 16 above the footer. Left unfixed here, since moving the floor is a change of its own. A markup
  edit is not seen by the suite until its markup is recompiled — the first mutant run left a collapsed footer in the
  window's compiled copy, so two later runs reported a fault the source did not have until the markup's timestamp moved.
- Released as `v0.53.78-beta` on `d263ae8`: master CI 48369317576 green, tag CI 48369589318 green, Release 48369589533
  green with every step, including "Check the published downloads". `check-release-assets.ps1` passed — setup 153771217
  bytes, zip 81905611 bytes, Controller stamped `0.53.78.0` — and the page carries the download paragraph, the report
  line, this entry and then GitHub's Full Changelog link. 0.53.78.

### 2026-12-09 — The app says which build it is, and the page says what changed

- A bug report could not name the build it came from: nothing in the app read the version, so "which one is running?"
  was the first answer every report earned. The Help window's footer now says `Version 0.53.77` on every page. The
  footer rather than a page, because the report is written after reading whichever page explains the fault.
- The number is the assembly's own stamp, which `Directory.Build.props` writes onto every project, cut at the commit
  the build appends (`0.53.77+86a90d8…` names the build in a log and is noise on a screen). A literal in the window
  would have been a second number to remember, and the one that goes stale. The fact reads the footer back through its
  live binding and holds it to the `VersionPrefix` in the props file, so a hardcoded line fails on the push rather than
  on the reporter's machine.
- The release page was the Change Log entry and nothing else; it now also carries GitHub's own notes. The REST API
  prepends the body it is handed to the notes it generates, so the entry stays the page's account of the change and the
  commit list follows it, generated rather than typed. `--generate-notes` rides on the create call only: `gh release
  edit` has no such flag, so a re-run republishes the body without that last section rather than failing on an unknown
  option after everything else had succeeded. The report address moved above the entry, since a closing sentence left at
  the end would now sit between two of that section's headings.
- Proved: `TheFooterSaysWhichBuildThisIs` reads the real window's footer against the props file, and
  `ThePageAlsoCarriesGitHubsOwnNotes` reads the workflow's `gh release` calls — both of them, as calls rather than as
  text, so the flag is on the create and on nothing else. Three lines broken in turn, each reverted and byte-checked:
  the footer's binding, the version's cut, and the generated-notes flag. Full suite: 719 tests, 0 failures, 0 warnings.
- The call-reading guard needed one correction of its own, and CI is what found it: its pattern anchored each line's end
  at `$`, which .NET matches only before a `\n` — so on a Windows checkout, where the `\r` still comes first, it found no
  calls at all and reported the workflow as having none. The pattern now ends where the line ends, which reads the same
  two calls out of a file saved either way. 0.53.77.

### 2026-12-09 — The cue-ball page says when its stream is dead

- The scoreboard dims and says `SIGNAL LOST` after four seconds without a stream; the cue-ball page kept its last frame
  and said nothing, so a dead host left a frozen ball on stream that looked exactly like a table waiting for a shot.
  The cue was never on that page because its payload carried no look settings at all — the ball is not styled from the
  overlay's settings, so the flag had no way to arrive. `CueBallStateDto.StaleCueEnabled` carries it, from the same
  `GameState` the scoreboard reads.
- The page then runs the scoreboard's rules rather than a second set of them: the wait starts on the stream's error, a
  frame or a reconnect cancels it, and it is a timer on the error rather than a watchdog on frames, because the host
  sends one frame per change instead of a heartbeat. The ball drains of colour and dims under `body.stale`, and the same
  red badge appears. The badge is a sibling of the stage, not a child of it, so the dim it announces does not dull the
  one thing that explains a frozen picture.
- Proved: the payload test now reads both pages' payloads and finds the flag false then true, so a mapper that forgot it
  is a payload the page cannot use; `TheCueBallPageCuesItsOwnDeadStream` reads the served bytes for the badge, the dim
  rule and the error wire; and the four-second wait is asserted on both pages, because two waits would make one scene
  look like two faults. Four lines broken in turn, each reverted and byte-checked: the mapper's flag, the badge, the dim
  rule, and the error wire. Full suite: 717 tests, 0 failures, 0 warnings. 0.53.76.

### 2026-12-09 — The chords window, in pictures

- `HotkeysWindowShots` draws the real CHORDS window bound to a real view model, at the size it opens at and at its
  narrowest, into `%TEMP%\PoolScoreboard\chord-shots` (or `CHORD_SHOT_DIR`), the way `LookWindowShots` does for LOOK.
  The pictures are for the wording and the rows, which no measurement reads: each is taken only after its eight chord
  lines have been read back as the view model's own, and the two are held to different widths, so a render that ignored
  the width cannot describe one size twice.
- Looking at the first pair changed two things. The window opened 560 tall, which cut the eighth row — Pause shot clock —
  below the fold, so it opens at 620 and all eight rows are on screen at once. And the footer repeated the rule the
  paragraph above the rows already states, in four lines under the table; the status line now says only that changes are
  saved as they are made, and becomes the refusal or the confirmation when there is one.
- Dragged to its floor the window cut the eighth row in half — a chord that is there and cannot be reached. The floor is
  now 600, chosen by measuring at the narrowest width, where the header and the footer take the most room, and
  `TheFloorShowsEveryRowWhole` holds it: every row inside the list's view and nothing to scroll. A third picture,
  `chords-floor.png`, is that size, so the fix can be looked at rather than only measured.
- Proved: the shots fact passes, and the three pictures were read back — eight rows, `Ctrl+Shift+Q` through
  `Ctrl+Shift+H`, the rule paragraph, and the one-line status at every width; the floor fact fails when the floor goes
  back to 320, reverted and byte-checked. Full suite: 716 tests, 0 failures, 0 warnings. 0.53.75.

### 2026-12-09 — A chord that would take copy and paste is not offered

- 0.53.73 gave the chords screen a modifier picker — `Ctrl+Shift` or `Ctrl` — on the argument that an operator whose
  program owns a `Ctrl+Shift+letter` shortcut needs a different chord. The second half of that was wrong: `Ctrl+Z`,
  `Ctrl+C` and `Ctrl+V` are undo, copy and paste in nearly every program, so a match holding them would take those from
  OBS and from everything else on the machine for as long as it ran — worse than the collision the picker was there to
  fix. The picker is gone. Every chord is `Ctrl+Shift` and a key, and the key is what moves.
- The parser is where the rule is, so the screen cannot offer what the parser would refuse: a saved `Ctrl+Z` is not a
  chord, and `GlobalHotkeys.Chart` leaves that action on its own default — which also retires a profile written by
  0.53.73 with a Ctrl-only chord, rather than letting it hold copy and paste. The screen says the reason in its own words
  above the rows, because an operator who does not know why Ctrl on its own is missing will look for it and find
  something worse.
- Proved: `HotkeyChordTests` gains the refusal itself — `Ctrl+Z`, `Ctrl+C` and `Ctrl+V` in the refused forms, and the
  message naming copy and Ctrl+Shift — and a saved profile from the build that offered them, which leaves those actions
  on their defaults; the two chord-theory cases that spelled Ctrl-only chords now spell Ctrl+Shift ones.
  `HotkeysWindowTests` gains one fact over the screen: one picker per chord and no modifier to pick, the rule's paragraph
  present and saying `Ctrl on its own is not offered` and what it would take, and every row's chord reading
  `Ctrl+Shift+…`. Four lines broken in turn, each reverted and byte-checked: the parser letting Ctrl alone through (the
  Ctrl-only fact and the refused forms), the rule's paragraph removed (the screen fact — pinned to that paragraph's own
  id after the first run of that mutation stayed green, because the status line repeats the sentence and hid the loss),
  a row writing its chord without Shift (the screen fact), and a second picker put back on every row (the screen fact).
  Full suite: 714 tests, 0 failures, 0 warnings. 0.53.74.

### 2026-12-09 — The global chords are the operator's to move

- Item 9. `Ctrl+Shift` was picked for the shortcuts that work while OBS has the focus because it takes no character from
  anyone — AltGr is Ctrl+Alt on a non-US layout, so an Alt chord would type the `@` and `€` it makes. The price was
  recorded with the choice: `Ctrl+Shift+letter` is also a real shortcut in other programs, and one pressed mid-match
  scored a point here instead. Moving a chord was the only fix that keeps the AltGr rule.
- **CHORDS** beside **LOOK** on Match Setup opens a screen with one row per action: what it does, the chord it is on, a
  modifier picker and a key picker — `Ctrl+Shift` or `Ctrl`, then A to Z or Space. A change applies as it is made, so a
  chord another program owns can be moved in the middle of a match rather than between two of them, and the status line
  says so, or names the two rows that share a chord, because Windows would hold only the first registration and the
  second action would answer nothing at all.
- The rules are the parser's, not the screen's (`Hotkeys/HotkeyChordText`), so this screen cannot undo the reasons the
  chords were formed that way: no Alt, no Windows key, Ctrl in every chord, and a letter or Space at the end.
- The chord is saved in the profile (`Core/Persistence/HotkeyChord`: an action name and text like `Ctrl+Shift+Q`), in the
  same file and by the same save that already writes the overlay port — neither is in the game-state snapshot — and read
  back by `GlobalHotkeys.Chart`, which leaves an action whose saved chord it cannot parse, or which another action
  already took, on its default: nothing in the file can leave a shortcut answering nothing. `HotkeyChordSettings` is the
  one object holding the chords in force; the window registers from it and swaps a chord over as it changes, taking the
  old one back first because the action's id is already registered, and `App` writes it into the profile it saves.
- Proved: `HotkeyChordTests` (23) over the text and the rules — four spellings reading back as one chord, ten refused
  forms from `Ctrl+Alt+Q` to `Ctrl+F1`, the refusal of Alt naming AltGr, a saved chord replacing one action and leaving
  the rest, five unusable entries leaving their actions on defaults, two actions on one chord, a profile with none, the
  screen's own duplicate refusal naming both rows and the chord, the profile text, a round trip through `settings.json`,
  and a chord changed mid-match registered with the old one taken back; `HotkeysWindowTests` (4) over the screen — every
  action's row showing the chord it is really on, a new key moving the chord and saving it, a row moved onto another
  row's chord refused with nothing changed, and RESET putting all eight back. Five lines broken in turn, each reverted
  and byte-checked: the Ctrl rule removed (the refused forms go red), Alt's reason dropped (the AltGr fact), a saved
  chord kept that another action already took (the chart fact), the screen accepting two rows on one chord (the window
  fact), and a changed chord leaving the old one registered (the mid-match fact). Full suite: 707 tests, 0 failures, 0
  warnings. 0.53.73.

### 2026-12-09 — A resumed match says so

- Item 8. A relaunch puts the match in progress back on screen with nothing said. After a crash that is right — the
  scores are where the stream left them and nothing needs answering. Eight hours later it is not: the live view looks
  like a match somebody just started, with no sign that last night's is still on it, and the only clue is a score the
  operator has to remember.
- One line at the top of the live view now says it: `Resumed the match from 21:14 — RESET to start fresh.` The hour is
  `GameState.MatchStartedAt`, carried into `match.json` and back by the resume — the only time the file records, so a
  match written before that field existed says `Resumed a match from an earlier session` rather than the moment it was
  read. A line and not a dialog, inside the screen it is about: nothing here needs an answer, so nothing has to be
  dismissed before a point is scored.
- It is raised once, at the only moment a match can have come from a file: `App` resumes `match.json` before
  `StartupUri` builds the window, so a match already running when that window's view model is constructed is one that
  outlived the session. It clears on a state back at setup, which is the RESET the line names, and it survives the
  points scored in the match it describes.
- Proved: `ResumeNoticeTests` (6) — a resume at 21:14 showing its hour and the way out, a screen whose own START MATCH
  began the match showing nothing, a file with no start named as an earlier session, RESET taking the line away, two
  points leaving it up, and the real `MainWindow` drawing the line the view model holds and drawing none over a match
  this session started. Three lines broken in turn, each reverted and byte-checked: the construction call removed (2
  facts red), the clear on a setup state removed (1), and the no-start case given a time (1). The markup's visibility
  binding pointed at another flag also fails the window fact, so the screen test is held to the binding rather than to
  the words in the file. Full suite: 680 tests, 0 failures, 0 warnings. 0.53.72.

### 2026-12-09 — A backup of the look, the players and the season

- Item 7. Everything the operator builds up — the look, the saved players with their artwork, the recorded matches —
  lives in one `%AppData%` folder on one machine, and nothing wrote it out or read it back. A rebuild lost the season,
  and the only copy was the folder itself.
- **Backup** on the top bar opens one window with two buttons and a status line. **Export** writes one file where the
  operator puts it: `poolscoreboard-backup-2026-12-09.json` offered as the name, the document's own version number, the
  look, both sides' end-cap artwork and every saved player's icon inline as data URIs — a backup that needed the icon
  files beside it would not be one file — and the whole archive, each list cut to the cap of the file it came from
  (200 matches, 100 players). **Import** reads one back.
- An import replaces the look, because it is one choice, and **merges** the two lists, because the evening played since
  the export was taken is still this machine's: `PlayerRoster.Merge` adds only names the roster does not hold and leaves
  the entry already here with the id its artwork is filed under, and `MatchArchive.Merge` adds only matches it does not
  hold — by match id, or by time and both names when a record has none — newest first and under the 200 cap. So the
  same file imported twice adds nothing the second time.
- The file is written through `DurableFile` like everything else, so a crash mid-export leaves no half season on the
  disk, and reading refuses the two ways the other stores do: a file that is not a backup says so and writes nothing, and
  one from another version is refused with both version numbers and nothing written over it. A file with no look, no
  players and no matches is its own answer rather than a successful import of nothing. The folder is untouched by a
  refusal — no `settings.json`, `roster.json` or `history.json` appears.
- Applying what an import put back belongs to the window's caller, because the window can reach the files but not the
  game state: `GameViewModel` puts the profile through `OperatorProfile.ApplyTo` when the window closes, so the overlay
  shows the restored look without a relaunch, and re-reads the roster, because saving the copy the screen was holding
  would undo the import.
- Proved: `BackupBundleTests` (6) over what a backup holds, its two caps, what it reads back as a roster and an archive,
  the empty bundle and the summary sentence; `BackupMergeTests` (8) over the two merge rules — a match added once by id
  or by time and names, newest first, cut at the cap, zero for nothing; a player added at the front in the import's order,
  the entry already here left untouched, blanks dropped; `BackupServiceTests` (7) over a whole round trip into a fresh
  folder — the port, the names, both icons, the player's artwork and the match read back through fresh stores — an import
  onto a folder holding a later match and the same player, the same file twice, and the two refusals plus the file name
  the dialog offers; `BackupWindowTests` (2) driving both buttons on the real window through a fake dialog; and one fact
  in `GameViewModelTests` for the half an import cannot reach — the restored names on the overlay state, in the two setup
  fields beside it and in the player picker. Five lines broken in turn, each reverted and byte-checked: the archive merge
  adding a match twice (3 facts red), the roster merge ignoring a name it already holds (4), a backup from another version
  accepted (1), an export keeping every player past the roster cap (1), and the restored players not being built again
  (1, with the screen keeping the old names beside the new ones). Full suite: 674 tests, 0 failures, 0 warnings. 0.53.71.

### 2026-12-09 — One test holds the rule in all five files

- The keep-before-saving guard lives in five stores — `history.json`, `match.json`, `presets.json`, `settings.json` and
  `roster.json` — and each one carries its own half of it: its own refused flag, its own `.newer.json` name, and its own
  place the keeping runs. Until now only each store's own facts held that copy, so one store could drift while the
  other four stayed green, and the rule would be true in four files and false in the fifth.
- `KeepRefusedFileTests` drives all five through the same three steps: a file from a newer build is refused and kept
  before the save that would replace it, a second save leaves the kept copy alone, and a file that cannot be kept is
  not written over. Each store reaches it through a small case that shows only what the rule needs from outside — the
  two paths, a seed, a read, a save, and how that file reads its version — so the shared test names no store's own
  types and needs no change when a store's inside is rearranged.
- It is one test on purpose, and it reports every drifting store together instead of stopping at the first: a failure
  lists each store and step, so one report shows every store that needs a fix. What is particular to a store stays in
  its own facts — the artwork a kept `settings.json` names, the name each later copy is given.
- Proved: the test passes on the current code, and breaking three different stores makes it fail, each reverted and
  byte-checked — `presets.json` with the refusal removed (all three steps red), `settings.json` with the keeping no
  longer ending the refusal (the second save), and `history.json` with the read no longer ending it (the second save) —
  and each failure names its store and step. Full suite: 650 tests, 0 failures, 0 warnings. 0.53.70.

### 2026-12-09 — The operator's own files are refused, not rewritten

- The last two files checked for the keep-before-saving trap had a different fault: neither refused a file for its
  version at all. `settings.json` has written `"version": 1` since it was first written and `Load` never read it, so a
  profile from a newer build was read as though it were this build's and the next save rewrote it without whatever
  that build added; `roster.json` had no version at all, so the same happened to the saved players.
- Both now carry a version and refuse a file that names another one: `settings.json` reads the number it already wrote,
  and `roster.json` gained `version` (a roster written before it reads as version 1, which is what it is). The refusal
  is remembered, and the save that follows keeps the file as `settings.newer.json` or `roster.newer.json`, with the
  artwork it names under `settings.newer.icons\` or `roster.newer.icons\` — the next save writes `home.*`, `away.*` and
  prunes every `roster-*` file, so a kept JSON alone would point at this build's pictures. Nothing is written when the
  file cannot be kept.
- A file this build will not use for a reason other than its version — a settings file with no `profile`, a roster with
  no player list — is now moved to `.corrupt.json` like an unparsable one, instead of being left for the next save to
  replace. Both stores also save without reading first, so the keeping ends the refusal itself rather than a later read.
- Proved: six facts over `settings.json` and six over `roster.json` — the kept file with its version and content, the
  kept copy left alone by the save after it, nothing written when it cannot be kept, the artwork kept beside it, a read
  of a usable file ending the refusal, and a file this build will not use being kept aside. Each fails when its own line
  is broken, ten mutations in all, each reverted and byte-checked: no version refused (4 facts red on each store), the
  keeping not ending it (1), a save ignoring an unkeepable file (1), a read that does not end it (1), and artwork left
  behind (1). Full suite: 649 tests, 0 failures, 0 warnings. 0.53.69.

### 2026-12-09 — The saved match and the saved venues are kept too

- 0.53.67 gave `history.json` the guard and named the files it had not reached. `match.json` and `presets.json` had
  the same fault: `Load` hands back nothing, or an empty library, for a file from another version, and the next write
  replaces it — so a downgrade cost the match in progress at the first autosave, and every saved venue at the first
  preset saved. Both now remember the file they refused, and the write that would replace it keeps it first as
  `match.newer.json` or `presets.newer.json`, writing nothing when it cannot be kept. One rule, one shape, and the
  three files share it.
- `match.json` needed a second door closed. The autosave **deletes** the snapshot whenever the state is back at
  setup, which is the state a refused match leaves the app in, so the file would have been deleted before any save
  ran; `Delete` now keeps it aside instead. That store also writes without reading first — the debounce timer and
  `OnExit` call `TrySave` directly — so the keeping is what ends the refusal there rather than a later read, and
  that is why it is one line of proof in `TrySave_KeepsTheFutureMatchOnce_SoALaterSaveLeavesItAlone`.
- Proved: five facts over `match.json` — kept before the save, kept once so the next save leaves it alone, nothing
  written when it cannot be kept, kept instead of deleted, and a read of a file this build can use ending the
  refusal — and three over `presets.json`, the same first three. Each fails when its own line is broken, eight
  mutations in all, each reverted and byte-checked: no refusal remembered (4 and 3 facts red), the keeping not
  ending it (1 each), a save ignoring an unkeepable file (1 each), a delete removing a refused one (1), and a read
  that does not end the refusal (1 each). The read-only facts also assert no `.newer.json` appears. Full suite: 638
  tests, 0 failures, 0 warnings. 0.53.68.

### 2026-12-09 — A newer history is kept, not saved over

- The trap 0.53.66's entry named and left alone: `MatchHistoryStore.Load` hands back an empty archive for a file it
  refuses, and the next save writes that empty archive over the file. For a history written by a newer build, that
  means the first match filed after a downgrade deleted a whole season the older build could not even read. The
  refusal is now remembered by the read that made it, and `TrySave` keeps that file as `history.newer.json` before
  it writes, so the save that used to destroy it is the change that saves it.
- Moved only when a save is about to replace it, so until this build has a match to file the newer history sits
  exactly where the newer build left it — History and Records only read, and a read never moves it. The preserved
  copy replaces an older one the way `history.corrupt.json` does, so the folder holds at most one of each. A file
  that cannot be moved is not written over at all: the save reports failure, because a season this build cannot
  read is worth more than the match that would have taken its place.
- Two faults, two names: a file that cannot be parsed is still moved at read time to `history.corrupt.json`, and one
  from another version is kept at write time as `history.newer.json`.
- Proved: `TryArchive_KeepsAFutureHistoryBeforeItSavesOverIt` writes a version-2 history holding two matches, saves
  one, and finds the kept copy with its own version and both names while `history.json` holds only the new match;
  `TryArchive_KeepsTheFutureHistoryOnce_SoALaterSaveLeavesItAlone` saves twice through one store and finds the kept
  copy untouched and both matches in the history, which is the refusal not left standing; and
  `TryArchive_WritesNothingWhenTheRefusedHistoryCannotBeKept` puts a folder where the preserved copy would go, so
  the move fails, and finds the newer file still whole with both matches — a file held open would fail the write
  too, and that version of the fact passed without the guard. The read-only fact now also asserts no `.newer.json`
  appears. Deleting `_refusedNewerHistory = true` fails the first two facts, deleting the clear at the top of `Load`
  fails the second, and letting the save ignore an unkeepable file fails the third — each reverted and
  `cmp`-checked. Full suite: 630 tests, 0 failures, 0 warnings. 0.53.67.

### 2026-12-08 — The history says how long a match, and an evening, took

- Item 6. A finished match recorded when its winning point landed and nothing else, so the history could say who won
  and never how long it took. `GameState.MatchStartedAt` is now stamped by `GameManager.InitializeGame` from the clock
  it was given — the same injected clock the shot clock uses — kept across `ResumableMatch`, and captured as
  `MatchRecord.StartedAt`; `MatchRecord.Duration` is the distance to `CompletedAt`.
- The History window shows it twice: a **LENGTH** column on each row (`1 h 12 m`, or a dash where no start is known)
  and a **SESSIONS** chip per day of play, newest first and five of them, with the archive's own total under them
  (`All recorded · 24 matches · 9 h 5 m on the table`). A session is a day because that is the only grouping the file
  can support — nothing in it records when the app was running — so an evening past midnight is two chips. The row's
  width grew by a fixed 64 for the column, which moved the window's floor from 660 to 740 and raised `MinHeight` from
  360 to 470 for the session chips; the width comment and its facts were brought along, the floor facts now read 115
  for the home name and 552 for the WON BY heading at the 740 floor.
- **No `history.json` version bump**, which the item had expected to cost. The field is nullable and additive, so a
  history written before it still reads, and its matches show no length rather than a zero-minute game. Bumping the
  version would have been the more dangerous change: `MatchHistoryStore.Load` hands back an empty archive for a file it
  cannot read and `TryArchive` then saves over it, so the document's "left where it is rather than moved aside" would
  have been false for every history already on a machine — the first match archived after the upgrade would have
  deleted the rest. That mismatch path is left as it is; it is not this change's to redesign, and nothing here needs it.
- Proved: `MatchArchiveTests` pins the length a state is captured with, the start stamped at the first break and kept
  by a resume (and absent when the file had none), a match with no start contributing nothing to a total, and the
  session grouping newest first; the mutation that drops `StartedAt` from the capture fails the length fact.
  `MatchHistoryStoreTests` reads a history written without the field and finds no length and no total, and round-trips
  a saved one. `HistoryWindowTests` seeds two days and reads the rows' `1 h 12 m`, `40 m`, `35 m` and dash, the two
  session chips (`1 h 52 m` and `35 m`), and the totals line with its `timed for 3 of them`; the window's floor, column
  and comment facts pass at the new numbers, and `HistoryWindowShots` now renders the column and the chips. Full suite:
  627 tests, 0 failures, 0 warnings. 0.53.66.

### 2026-12-08 — The release starts the portable download too

- Item 5's last part is closed: the portable download — `PoolScoreboard-<version>-win-x64.zip`, the one for anyone who
  would rather not install anything — was written by the packaging script and never started by anything. The script now
  unzips it into a temp folder and starts the exe inside, the way an operator does.
- The launch is one `Assert-ControllerServes`, shared by both downloads rather than copied: a free port written into a
  `settings.json` on a temp `%APPDATA%`, the state endpoint polled for a 200, the cross-site cue-ball write that must be
  403 and the headerless one that must be 200 with the dot moved, then the process killed and the operator's own
  `%APPDATA%` compared with what it was before. The installed copy and the zip's exe are two variables handed to it, so
  a change to what "serves" means reaches both.
- The exe is looked for in the unpacked folder before it is started, so a zip that holds something else names what it
  held instead of failing as "the system cannot find the file specified", and the temp folder is removed in a `finally`
  whether the check passed or not.
- The check is skipped with a warning when another Controller is running (one per session) and with `-NoSmokeCheck`,
  the flag that already means "do not start anything on this machine".
- Proved: `tools/build-installer.ps1` run end to end at 0.53.65 prints `Portable check: starting the exe from the zip`
  and finishes; `InstallerSmokeCheckTests` gains `BothDownloadsAreStartedThroughTheSameCheck` (one function, exactly two
  callers, one for each download) and `ThePortableZipIsUnpackedAndItsExeStarted` (unpacked, the exe named, the exe
  checked before it is started, the folder removed) — and each fails when its line is mutated: a second copy of the
  launch call, a start written above the existence check, and the `finally` deleted. 0.53.65.

### 2026-12-08 — The release asks the installed Controller to refuse another site

- The cross-site guard was proved in `TestHost` and in the developer's own live check, never against the process the
  download installs. The packaging smoke check now launches that exe and sends the same cue-ball write twice: with
  `Sec-Fetch-Site: cross-site` and a foreign `Origin` it must answer 403 and say `another site`; with no such headers —
  what the Stream Deck's Website action sends — it must answer 200 and move the dot to 0.25/0.75 in the state payload.
  The cue ball is the observable because a write to it needs no started match, so the check needs no window driven.
- Each request's effect is read back from `/overlay/api/cueball/state`. A guard that answered 403 *after* the route had
  run would move the dot and pass a status-only check, which is the fault wearing the safety's status.
- `Send-Json` uses `System.Net.Http.HttpClient` rather than `Invoke-WebRequest`, because this script runs on the
  developer's Windows PowerShell 5.1 as well as the job's `pwsh`, and 5.1 has no `-SkipHttpErrorCheck`: a 403 arrives
  there as a thrown error. The first local run failed with `Unable to find type
  [System.Net.Http.HttpClientHandler]` — 5.1 needs `Add-Type -AssemblyName System.Net.Http` before the type resolves,
  and that line is now at the top of the script.
- Proved: `tools/build-installer.ps1` passes end to end at 0.53.64, the guard's requests included; made to expect 200
  for the cross-site write it fails with `answered 403`, so the packaged Controller really refuses it and the check is
  live rather than passing over nothing. `InstallerSmokeCheckTests` gains two facts over the launch paragraph — one URL
  and one body for both writes, 403 and 200, the reason kept, and both effects read back — and swapping the two
  expectations or deleting one read fails them. 0.53.64.

### 2026-12-08 — A refused removal says why, and is tried again

- v0.53.62's first release attempt failed at the packaging script's last step with nothing but "The uninstaller
  exited 1." The quiet uninstaller puts its reason on its error stream, and the script threw that stream away. Read
  back here by holding the installed exe open while the uninstaller ran: `PoolScoreboard is running from … Close it,
  then try again — it will not remove a copy that is in use.`
- The removal now starts the uninstaller through `ProcessStartInfo` with its error stream redirected, reports that text
  in the failure, and retries a refusal for fifteen seconds at half a second — the terms the file-lock check above
  already uses, because the launch check has just killed the Controller it started and a 146 MB exe written seconds
  before is often still open to a virus scanner. The retry stops if the uninstaller itself has gone, so a removal that
  already ran is never run twice.
- `Start-Process` was the first try and is wrong for this: with an error stream redirected it hands back a process with
  no exit code at all in Windows PowerShell, and an empty value compares as a refusal. The first live run of the retry
  reported a removal that had just worked, and then could not start the uninstaller again for the retry. Measured on a
  temp install: the same successful removal returned 0 through the plain call and an empty code through the redirected
  one.
- The retry also survives the uninstaller going away between its check and the start: the removal it hands off
  deletes the folder that file lives in, so the next attempt can start against a path that was there a line earlier.
  A start that fails while the file has gone is read as "the removal has run" and the end-state checks decide; one
  that fails with the file still there says `The uninstaller could not be started: …`. The catch is deliberately
  un-typed: PowerShell wraps a failed start in its own `MethodInvocationException`, so a catch for the
  `Win32Exception` underneath never runs and the raw "cannot find the file specified" is what a release would show —
  measured before writing it.
- Proved: `InstallerSmokeCheckTests` holds all three properties — the reason kept and reported, the fifteen-second
  retry on the lock check's terms, and a vanished uninstaller read as a finished removal — and each fact fails when
  its line is mutated; `tools/build-installer.ps1` run end to end at 0.53.63 installs, is listed, refuses a removal
  while the app is open, launches the installed Controller, serves it and removes it cleanly; the refusal text above
  was read through the same call the script makes, exit code 1 with the app still there; and a start against a file
  deleted just before it was made was caught and read as the removal having run. 0.53.63.


### 2026-12-08 — The top bar says whether OBS is really watching

- A serving overlay and a browser source that never loaded answer identically: the state endpoint is fine, the port is
  open, and nothing in the Controller says that no page is listening until a point fails to appear on stream.
  `OverlayViewers` counts the pages connected to each event stream — the page opens its stream on load and the count
  goes when that request ends — and the top bar shows both numbers, `OBS: scoreboard 1 · cue ball 1`, in the warning
  colour while either is zero and as `OBS: no overlay pages connected` when neither is. Per page because a missing
  cue-ball dot and a missing score bar are different things to fix.
- It hides while the offline banner is up, which says more, and it says a page is connected rather than that OBS is
  showing it: a source OBS keeps loaded while its scene is hidden holds its stream open. `UAT.md` has the three manual
  cases (both connected, one shut down and refreshed, one kept loaded but hidden) since this needs a real OBS.
- The count is passed down, not looked up: `OverlayHost.Build` and `Start` take an `OverlayViewers?`, the two stream
  routes name their page, `OverlayHostSession` owns the one object the window reads and raises its changes on the
  Kestrel thread they arrive on, and `GameViewModel` hops to the window's dispatcher with them the way it does for a
  host that stops serving.
- Proved: four facts over `TestHost` — a scoreboard stream counts while it is open and stops when the response goes,
  the cue-ball page counts on its own, two pages count twice and one leaving leaves one, and every join and leaving is
  announced; and six over the view model — both numbers, one missing, none, an update with no game state change, the
  line hidden without a session and while offline, and a count from another thread reaching the window's dispatcher.
  Replacing the count with nothing fails all four overlay facts, and removing the subscription fails the two update
  facts, each restored and `cmp`-checked. 0.53.62.


### 2026-12-08 — The post-release check cannot be dropped or renamed out of step

- The step that checks a release's downloads is the last thing the release job does, and nothing held it there: a
  deleted step leaves every later run green and the page unchecked, and a step handed the wrong repository would pass
  over a release that is not this one. `ReleaseAssetTests` reads the workflow and holds the step to running
  `tools/check-release-assets.ps1` with `-Tag '${{ github.ref_name }}'` and `-Repo '${{ github.repository }}'`, to
  carrying the `GH_TOKEN` gh needs on a runner, and to running after `gh release create`, because the tag it asks for
  would not exist before that line.
- The script's two download names are held to the ones `tools/build-installer.ps1` writes, the way the upload's names
  already are: each script's own pattern, with a made-up version and a runtime no release uses, so a name hard-coded
  to `win-x64` fails as the drift it is. Both scripts' `-Runtime` defaults are held equal too, since the job passes
  the tag and the repository and never that number.
- Proved: the three facts pass against the real files; deleting `-Repo '${{ github.repository }}'` from the step
  fails the invocation fact, cutting `-$Runtime` out of the installer's name fails the names fact, and changing the
  check script's `-Runtime` default to `win-arm64` fails the runtime fact, each restored and `cmp`-checked against its
  copy. 0.53.61.


### 2026-12-08 — The live check can ask the guard again, and a release checks its own downloads

- The guard's live check was a throwaway probe in `%TEMP%` that vanished with it, so the one scenario that proves
  the middleware over real sockets was unrepeatable. `tools/verify-live.ps1` has it as a sixth scenario,
  `cross-site`: a started match, then a ball asked for by five shapes of foreign request — a `no-cors` image, a
  `same-site` page on another localhost port, a foreign `Origin` alone, a rebinding page's host in `Origin`, and
  `Origin: null` — each refused with 403 with the ball still on the table; the same toggle from a headerless Stream
  Deck request, `same-origin`, `none` and a loopback `Origin`, each 200 with the ball pocketed; the state read and the
  scoreboard page still served cross-site; a cue-ball POST refused cross-site and accepted headerless, its clear
  refused cross-site and accepted headerless; and a cross-site shot-clock start refused with no clock left counting.
  A ball toggle is the observable because a fresh profile has no active match and `AddPoint` would no-op, which is how
  the first version of the probe reported seven failures that were all the probe's own.
- The post-release asset check was done by hand after the run, which is the kind of check that stops happening.
  `tools/check-release-assets.ps1` asks the published URLs what a downloader gets: the tag is a release, its
  prerelease flag follows the tag's suffix, it carries both downloads and no others, each answers a ranged request
  with 206, the bytes start with the right signature, the CDN's total equals the size GitHub lists, and the portable
  zip holds a Controller whose file and product versions are this one. `release.yml` runs it after it creates the
  release, waiting for GitHub to start serving the assets, so a missing, truncated or HTML-substituted download is a
  red run rather than a report from whoever downloaded it.
- Proved: `cross-site` run against the real Release build on 127.0.0.1:51234 passes every assertion; the asset check
  run against the published `v0.53.59-beta` passes, and against a tag with no release it fails with its own message
  rather than a stack trace. 0.53.60.


### 2026-12-08 — Another site's page cannot score a point

- `/api/control/*` is GETs because Stream Deck's built-in "Website" action cannot send a body or another verb, and a
  GET with a side effect is exactly what any open browser tab can fire without asking: an
  `<img src="…/api/control/score/home/add">` on some other page scored a point, and the browser blocks only the
  response, not the mutation. The loopback bind keeps the machine off the network; it says nothing about the machine's
  own browser, which is the client this was written for.
- `Security/CrossSiteGuard` is a middleware in front of every route that refuses those requests. A browser that sends
  `Sec-Fetch-Site` is allowed only for `same-origin` (the app's own pages) and `none` (a typed or bookmarked address);
  `cross-site` and `same-site` are both refused, because another page on this machine's `localhost` — a dev server on
  another port — is a different origin that happens to share a site. An older browser with no fetch metadata is judged
  by `Origin` instead, which has to name a loopback host, since a rebinding page sends its own name in `Host` as well.
  A client that sends neither header is not a browser and passes untouched, which is what leaves the Stream Deck's
  documented buttons working; the routes stay GETs, because a POST would have broken every existing profile and a
  cross-site form post would have got through anyway. Reads are left alone: no CORS header lets a foreign page read
  the body, and the state is on the stream.
- The write routes are covered by their verb as well as by path, so the cue-ball page's two POSTs are guarded too and
  a verb added later needs no list kept in step.
- Proved: `CrossSiteGuardTests` drives the real routes through `TestHost` — a cross-site fetch is 403 and the score
  does not move, `same-site` likewise, while `same-origin`, `none` and a request with neither header all score; an
  `Origin` of `example.com` is refused and `127.0.0.1:51234` is not; a cross-site cue-ball POST is refused with the dot
  unmoved; and the state page still answers a cross-site read. Unwiring the middleware fails four of the eight facts
  and making the browser branch allow everything fails three, each reverted and cmp-checked. 0.53.59.


### 2026-12-08 — The changelog check stops the push on this machine, not on the runner

- A version bump with no Change Log entry ending in it was caught by `ci.yml`, and that answer arrives after the push
  has already left: the run went red over a bump sitting on `master`, and the fix was a second push. `.githooks/pre-push`
  now asks the same question ahead of its Release build, through the same `tools/changelog-notes.ps1` and with no
  version handed to it, so the number it checks is the one `Directory.Build.props` stamps rather than one typed into
  the hook. A missing entry costs a second and the push never leaves; `git push --no-verify` still bypasses it.
- The entry is written to a temp file rather than printed, because the script's other mode outputs the whole release
  page, and a push is no place for it. PowerShell is optional the way the parse beside it is: without it on PATH the
  hook says so and leaves the check to CI rather than blocking a push it cannot judge.
- Proved: `ThePrePushHookAsksTheSameQuestionBeforeItBuilds` holds the hook to that invocation — the script, an
  `-OutFile`, no `-Version` — and to asking before `dotnet build`; run by hand with `VersionPrefix` bumped to a number
  no entry claims, the hook prints the version and `An entry earns its version by ending with it` and exits 1, and with
  the bump reverted it passes in about a second. 0.53.58.


### 2026-12-08 — The page keeps the headline and first paragraph, and says where to report a problem

- v0.53.56's page published the whole Change Log entry, proof prose and all. That prose is written for whoever reads
  the log, not for someone deciding whether to download a build, so `tools/changelog-notes.ps1` now cuts the entry to
  its headline and first paragraph — up to the first blank line or the next bullet, since the log writes its bullets
  both ways — and the workflow puts the line about `controller.log` and reporting a problem back under it, with the
  address built from the run's own repository rather than typed in here.
- The page published as v0.53.56 was rewritten from that same composition, so the page people can read now is the one
  this fixes, not only the next one.
- Proved: `ReleaseNotesTests` reads the log's own first paragraph and holds the script to it, the fixture's second
  bullet is left behind while its first comes back whole, and the workflow fact holds the reporting line in place.
  0.53.57.


### 2026-12-08 — The changelog check runs on the push, not only at the tag

- `tools/changelog-notes.ps1` reads its version from `Directory.Build.props` when it is not handed one, so the one
  tool answers both questions: the release job asks for the tag's number, and `ci.yml` now asks for nothing and gets
  the number the push stamps — the one the next tag must equal. A bump with no entry ending in that version is a red
  push instead of a release that builds, tests and packs for ten minutes and then fails.
- The step sits beside the PowerShell parse, before the restore: it costs a second, and the run page names the version
  and the rule it broke (`An entry earns its version by ending with it`) rather than leaving a published page with no
  news on it for a later tag to discover.
- Proved: `ReleaseNotesTests` now runs the script with no version against the real props file and log, which is CI's
  own invocation; `TheCiJobRunsTheSameCheckOnEveryPush` holds `ci.yml` to that invocation and to naming no version of
  its own, proved by deleting the step, which fails the fact, and restoring it. 0.53.56.


### 2026-12-08 — A release publishes its changelog entry, not a second telling of it

- The release page's notes were a paragraph typed into `.github/workflows/release.yml` while this log held an entry
  about the same change, and the two were kept in step by whoever remembered: the 0.53.54 page's "what is new" was
  written for the page and says things this log does not. `tools/changelog-notes.ps1` now reads the entry for the
  version out of `PROGRESS.md`, and the workflow publishes it under the two downloads' blurb — one text, on the page
  and in the log both.
- An entry earns its version by ending with it. The lazier rule would have been wrong on this file as it stands: an
  entry names the versions it builds on (`0.53.46` inside 0.53.47's), one entry's last line is `17.11.2` — a version of
  something else — and the entries before 0.53.39 put their own number in the middle of a sentence, so "the entry that
  mentions this version" would sometimes have been a build released days earlier. The entry whose last line ends with
  the number is the one; no entry or two claiming it is a refused run rather than a guess, because the tag is the only
  moment anyone reads the page.
- The script is asked at the top of the release, beside the tag check, so a missing entry costs a minute instead of the
  ten the build and pack take; and a re-run of a failed release rewrites the notes from the same file
  (`gh release edit --notes-file`), so the one page a hand edit had already changed is the one this can put back.
  Proved: four facts in `ReleaseNotesTests`, holding the real log at the version `Directory.Build.props` stamps to its
  own reading of the rule, the entry that ends with a number against a neighbour that only names it, both refusals, and
  the workflow's two `--notes-file` routes with no inline `--notes` left anywhere. 0.53.55.


### 2026-12-08 — A copy that never ran is taken away, and a stale one needs no reboot

- `TempCopy.Start` owns the launch now: when the launcher refuses or answers with no process, the copy is deleted
  before the failure is thrown, instead of leaving 146 MB in %TEMP% that no process and no later step would ever pick
  up. The starter is handed in, which is what lets the fact ask both cases.
- The copies a removal ended without taking away have a way out that is not a reboot. Each copy is stamped with the
  moment it was made — `File.Copy` carries the setup exe's own timestamps, which can be days old — and a hand-off
  clears the ones older than a day. Age rather than "not locked", because a copy is only a file between being made
  and its own `Process.Start`, so sweeping what is merely unlocked takes another removal's copy in that gap.
- `RetireTempCopy` runs in a `finally`, so a removal that failed still moves its own copy aside: the copy is not what
  could report the failure, the installed uninstaller is. 0.53.54.


### 2026-12-08 — A removal's copy per hand-off, and a failed install that takes itself back

- The %TEMP% copy a removal hands its work to is now one per hand-off, named for the process that made it
  (`TempCopy.Prepare`), instead of one fixed `Uninstall PoolScoreboard.exe` two removals started together both wrote —
  the second failing on a file the operator never asked about. Nothing sweeps the folder: a copy is only a file
  between being made and its own process starting, so clearing the ones earlier hand-offs left would delete another
  removal's copy in that gap; each copy moves itself aside at its next start instead, and the folder holds the
  finished ones until the machine reboots.
- `Installer.Install` takes itself back when a late step fails — a shortcut the shell refuses, an entry the registry
  refuses — because the files were already on disk with nothing listing them and no uninstaller, a folder the operator
  could neither see nor remove. A folder the run made goes whole with its shortcuts and entry; one that was already
  there is a working install and is left untouched. 0.53.53.


### 2026-11-30 — Each installer rule lives where its meaning is read

- `--dir`'s product folder moved from `Launch.Resolve` into `SetupOptions.Parse`, applied after the switches are all in
  hand so `--handed-off` can keep the folder it was given: `SetupOptions.Directory` now means the folder a launch
  installs into or removes everywhere, instead of meaning a parent until a later rewrite. `Launch` is back to one job —
  what the folder this copy runs from says it is.
- The uninstaller-lock check is its own method, `Installer.RefuseIfBeingUninstalled`, called by `Install` after the
  app-running refusal, so neither refusal carries a flag meaning "skip this half of me". Same sentences and order, and
  the same two facts hold them. 0.53.52.


### 2026-11-30 — `--dir` names a parent, and a reinstall mid-removal says so

- `--dir` was the install folder verbatim while the form's Change… button treated its pick as a parent, so an uninstall
  deleted whatever folder the switch was pointed at and everything else in it. `InstallLocations.InstallFolderIn` is now
  the one rule both use — the app gets its own folder inside — and the `%TEMP%` copy a removal hands its work to keeps the
  folder it was given, which `--handed-off` marks.
- A reinstall landing while a removal was running copied over the folder's own uninstaller and failed with a
  file-in-use error naming the file rather than the removal. `Installer.RefuseIfRunning` now reads that file too, before
  the extract, and says `PoolScoreboard is being uninstalled from <folder>. Wait for that to finish, then run setup
  again.` An uninstall is not asked, since the operator is running that very file.
- Proved: `ADirectorySwitchInstallsIntoAProductFolderOfItsOwn` (install under the named parent, uninstall leaves a
  neighbour file alone, the handed-off copy keeps its folder) and
  `AReinstallWhileTheUninstallerIsRunningSaysSoRatherThanFailingToCopy` (the sentence, nothing replaced, the same install
  succeeding afterwards), each mutation-proved; the packaging smoke check now writes a file beside the probe folder and
  holds it to surviving the removal. 0.53.51.


### 2026-11-30 — A double-clicked uninstaller removes the app instead of reinstalling it

- The release page's known issue: `Uninstall PoolScoreboard.exe` run with no arguments was read as a fresh download, so
  it installed over the app it was meant to remove — at the default location failing when it copied its own running
  image onto itself, with the files already replaced. `Launch.Resolve` now reads the folder for a launch that names no
  switch at all: a copy sitting in an install folder is that install's uninstaller
  (`InstallLocations.RunsFromAnInstall`), which is also the rule Settings → Apps' `--uninstall` resolves through, while a
  download or a copy dragged out of an install is not one. `--install` in an install folder still installs, which is
  the repair path for an install whose own copy is what broke.
- Proved: three facts over an install built into a temp tree — the double-click uninstalls that folder and shows the
  uninstall form, the download and a stray desktop copy stay installs, and a switch outranks the folder — plus the
  `%TEMP%` copy the removal hands its work to, which is an uninstall only because it names the folder. 0.53.50.


### 2026-11-30 — A release tag names the file the build wrote, with its suffix dropped

- The first tag for testers (v0.53.48-beta, run 46440369547) built, ran the suite and smoke-installed the setup — then
  failed at "Name the assets" without uploading anything. The workflow took its version from the tag while
  `tools/build-installer.ps1` takes it from `Directory.Build.props`: it looked for
  `PoolScoreboard-Setup-0.53.48-beta-win-x64.exe` and the build had written
  `PoolScoreboard-Setup-0.53.48-win-x64.exe`. Every tag the policy writes carries `-beta`, so every release would have
  failed this way, and nothing had read the workflow to notice.
- The version is now the tag without its `v` and without a suffix — the rule `tools/check-release-tag.ps1` already
  applies — and `ReleaseNamingTests` compares the name the workflow uploads with the name the script writes, running
  the workflow's own strip pattern rather than repeating it. Both downloads are compared, so a rename on either side
  fails here rather than at upload time. 0.53.49.


### 2026-11-30 — The setup's pictures cover every step of both jobs

- The picture facts were missing the removal's own states, so the two endings an operator reads were never drawn: the
  uninstall in progress (`Removing PoolScoreboard…`) and the finish — once with the saved settings, presets, icons and
  history left in place and once with them purged. Nine PNGs now cover the install form, the running install, the
  finished install, the uninstall form, the running uninstall, both endings and a failure, plus the focus ring.
- Three assertions keep the new pictures honest: the running uninstall is taller than the idle form it started as, the
  finish of an uninstall is not the height of that form, and the two endings differ in bytes so they cannot be one
  picture saved twice.
- Proved: `SETUP_SHOT_DIR=… dotnet test PoolScoreboard.Setup.Tests --filter SetupWindowShots` writes all nine and passes
  its three facts; the whole Setup suite is green and the build has no warnings. 0.53.48.


### 2026-11-30 — Holding the pool still does not hold on the runner, so it is reverted

- 0.53.46 warmed the thread pool to 44 and set its floor there so the handle reading would carry the same thread term
  every attempt. The dispatch (46434010419) failed on the guard written for exactly this: "the process holds 38 threads,
  fewer than the 44 the warm-up leaves it with". The runner began the attempt at 61 threads and ended it at 38, so a
  minimum does not keep idle pool threads there even though it does on this machine (67, 66, 68 threads across three local
  runs, 23 handles apart). The local measurement was true and the general claim was not.
- The cause it was aimed at still stands, and is why no tolerance moved: the count carries about twenty-six kernel handles
  a live thread (measured before the first fact: 19 threads at 409 to 413 handles, 23 at 520, 27 at 601 to 653), the
  pool's size at a reading is whatever the suite's blocking made it, and at a fixed thread count the readings still
  differ by up to 55. Shuffled from the runs' own pairs, `handles - 26 x threads` is worse than the raw count (9.1% of
  no-drift loops trip at 32 against 9.5%), and a joint rule that only counts a climb when the threads did not move takes
  it to 3.6% — an improvement, not the one in a thousand that would let 32 see a twelve-a-run drift again.
- So the harness is back to 0.53.45 and the tolerance stays at 56. What would change it is a reading taken where nothing
  the suite started is still alive — the exit hook reads during teardown and gives back 14 to 43 — which is a different
  measurement rather than a different threshold. 0.53.47.


### 2026-11-30 — The handle reading is the thread pool, so the pool is held still

- The excursion is not a caller and not a fact. 46355700477's 862-handle attempt had no fact slower than its neighbours'
  (its worst was 714 ms against a 319 ms median), and the facts finishing last differ every attempt because xunit's
  collections interleave differently — the same suite ending on flag-picker facts in one attempt and settings-store facts
  in the next.
- It is not a property of the attempt either: mid-run and last-turn are uncorrelated within one attempt (616 then 862 in
  46355700477 attempt 6; 868 then 815 in attempt 7), so nothing was becoming heavy — the count at the moment of reading
  was.
- What it is, measured where nothing else runs — the baseline, before the first fact: 19 threads starts at 409 to 413
  handles, 20 at 413 to 438, 23 at 520, 27 at 601 to 653, 28 at 664. About twenty-six kernel handles a live thread, and
  the thread count is not fixed: the suite blocks test threads on the one shared dispatcher for up to a turn, so the pool
  injects threads on a schedule nobody chose — 18 at one turn, 41 at another, 61 to 67 here once warmed. Fifty to a
  hundred and fifty handles between attempts is the pool's size, not the suite's leftovers.
- So `WpfTestThread.HoldThePoolStill`, called from the module initializer before the exit hook is subscribed: sets the
  pool's floor to `PoolThreads` (44) and warms it with that many blocking work items, so the threads exist, the floor
  keeps them from retiring, and every attempt reads its count at the same thread term. `ThePoolIsHeldAtTheSizeTheCountIsReadAt`
  holds both halves of that — the floor set, and the process really holding the threads — because a floor set is not a
  thread created.
- Proved locally: three runs, 313 facts green, 0 warnings, last-turn 911, 929 and 934 handles at 67, 66 and 68 threads —
  23 apart where the dispatches were 99 to 159 — and mid-run 910 against last-turn 911 inside one run, where those two
  used to differ by hundreds. The runner's own spread is the next dispatch's question. 0.53.46.


### 2026-11-30 — The handle tolerance moves to 56, because the noise cannot be thresholded

- The same shuffle that gave GDI its 16 was run on the handle readings of all four dispatches that have the last-turn line
  (46352493229, 46355700477, 46357139017 and 46427612534): drawing a half of four from each run's own eight, a no-drift loop
  moved 32 or more apart in 4.7 loops in a hundred over the four runs — one in eight on 46355700477 and one in five on
  46427612534. A check that reds a green suite one dispatch in twenty-one is worse than none, because the red is read as
  noise and the next real climb is read with it.
- Not the thread count. Regressing handles on threads over the 32 attempts gives 13.7 a thread, R2 0.58, residual spread
  -57 to 58 — and at a fixed thread count the readings still differ by up to 55 (795 and 850 at 38 on 46357139017), so
  pinning the pool would not have made 32 safe.
- So the band moves, by the rule GDI was given: the 95th percentile of that shuffle is 30, and 56 is the same 1.8x headroom
  over it that 16 GDI objects is over 9 — one loop in 91 over the four runs, one in twelve on the worst of them.
- What it costs, stated where it is paid: 56 is four times a drift of fourteen a run, so a twelve-a-run leak now climbs under
  the line. The runner's noise is too wide to separate twelve; 80 would not false-alarm on the worst loop but would see only
  a twenty-a-run drift. No threshold does both, and the sensitivity was given up rather than the quiet.
- Proved: `ADriftOfFourteenARunIsCaughtOnTheEighth` replaces the twelve-a-run fact and names `56 above the 56 allowed`; a new
  fact replays 46427612534's own counts with its two excursions (638 and 707) in the first half, where the medians are 51
  apart with nothing climbing and must pass. Set to 32 the excursion fact fails; set to 80 the drift fact fails; 56 passes
  both. Eight `ClimbCheckTests` facts green. 0.53.45.


### 2026-11-30 — The GDI tolerance re-derived on the same last-turn numbers

- The check's GDI half was still at 8, and the last-turn readings it now compares span 12 objects to 30 inside a single
  run — 18, 28, 12, 18, 26, 12, 12, 26 on 46352493229; 20, 14, 16, 24, 14, 30, 14, 24 on 46355700477; 16, 18, 26, 18, 12,
  16, 12, 30 on 46357139017. A half of four drawn from readings that wide can move the two medians apart with nothing
  climbing at all, which is the fault that turned the halves of three red.
- The complete halves came out 1, 1 and 4 apart, which is why 8 looked safe — and it is the same sample that said 7, 12 and
  8 for handles before a fourth dispatch said 18. Drawn from each run's own eight readings instead, a half of four came out
  9 apart in one loop in twenty, and 8 would have tripped one loop in eleven: a red dispatch every eleven runs on a loop
  that is not leaking.
- So the GDI tolerance is 16: the same 1.8x headroom over that 9 that 32 is over the 18 the handles came out by, it trips
  one loop in a thousand, and a leak of four objects a run still moves the halves 16 apart on the eighth attempt.
- Proved: `ADriftInGdiObjectsIsCaughtOnTheEighth` now needs a drift of four and names `16 above the 16 allowed`; a new fact
  pins the noise side — 12, 16, 12, 16, 18, 26, 26, 18 give halves of 14 and 22 and must pass, which they cannot at 8 — and
  both replayed runs now carry the dispatches' own GDI numbers instead of a 12-to-18 band no run stayed inside. Seven
  `ClimbCheckTests` facts green.
- The handles tolerance stays 32, but the same draw says the handle side is the noisier one: a half of four over all three
  runs' readings reaches 32 or more in one loop in twenty-eight, and 46355700477 alone, the run with the 862 attempt, reaches
  36 at its ninetieth percentile. That is the next thing to look at if a dispatch goes red on handles.
- 0.53.44.


### 2026-11-30 — The tolerance re-derived on the last-turn numbers, and a half made four

- The first dispatch on the last-turn reading (46355700477) failed, and the failure is the finding: at attempt six the GDI
  medians of three and three read 16 and 24 and tripped the 8, while the same run's complete halves read 18 and 19. A
  median of three is one attempt away from half its value, so a third of the run is not a sample a verdict should rest on.
- So each half is four attempts, and with the job's eight that puts the verdict on the last attempt — which costs nothing,
  because the loop runs every attempt whether or not one of them climbs. A loop shorter than eight now says
  `no verdict: 4 attempts is short of the 8 this comparison needs` on its last attempt rather than passing as `no climb`.
- The numbers, from the last-turn readings of the dispatches so far: complete halves 7, 12, 8 and 18 handles apart, so the
  tolerance is 32 — 1.8x the widest of them, and a drift of nine a run still moves the medians 36 apart and trips. GDI
  complete halves came out 1 and 2 apart, so 8 holds and a GDI drift of two a run still trips.
- The dispatch's last-turn counts also show the reading is not quieter than the exit count on this machine: 733..862, a
  spread of 129, against the exit counts' 743..840, spread 97 — while the previous dispatch had both at 33. What the
  last-turn reading buys is not less variance but the absence of a teardown term whose size varies (14 to 43 handles, always
  downwards); the spread on this runner is dominated by something else, which the start counts show too — attempts 2, 3 and
  4 began at 653, 664 and 639 handles where the rest began near 416.
- Proved: the six `ClimbCheckTests` facts green with the new tolerances and halves, including the new short-loop case; the
  script's own comments and the ASCII-only rule checked (two em dashes had crept into the new comment block and were
  replaced, which is the one way this script stops working under `powershell.exe` 5.1). 0.53.43.


### 2026-11-30 — The climb check compares the last turn, not the exit

- `tools/check-handle-climb.ps1` now reads `before shutdown: handles 803 (+394), GDI objects 26, threads 41` instead of the
  exit counts, because the exit count is taken while the runtime is still shutting down. Traced over four hosts with the
  same three readings: the shutdown gives back 14 handles in one fact that showed no window, 14 in the window-heavy
  `LookWindowTests` despite 694 handles and 60 threads at its last turn, and 14 to 43 across a full suite's eight attempts —
  always downwards, and not proportional to the 0-to-14 GDI objects or 2-to-3 threads that leave with it. Three threads
  cannot be 31 handles, and attempts that released no GDI object still dropped 31: what the exit reading catches is
  teardown in flight, so its value depends on how far teardown had got.
- The exit count stays on the run page under the last-turn reading, as the diagnostic it is rather than the number the rule
  uses. Two new refusals: a summary with no last-turn line (an older build's file) and one that says `not taken` because no
  turn finished — a zero there would sit under every tolerance there is.
- Proved: pointing the check back at the `handles` row fails all six `ClimbCheckTests` facts, each for its own reason —
  the generated summaries carry exit counts 31 below the last turn's, so the medians, the not-taken case, the four
  unreadable cases and the thread line all move — and the restored script passes them. Script still pure ASCII.
- The tolerance is re-derived from the first dispatch's last-turn numbers, in the next entry. 0.53.42.


### 2026-11-30 — A reading from the last turn, to separate the suite from the shutdown

- The handles row gains `before shutdown: handles 752 (+333), GDI objects 12, threads 34`: every turn rewrites it, so what
  the exit hook reads back is the reading the last turn left — the count immediately before the host starts shutting down.
  With it the run has three readings rather than two, and each difference names a different window: mid-run to last turn is
  the suite still finishing, last turn to exit is what happens once the hook begins. It is on the run page beside the other
  two.
- The turns run one at a time on the dispatcher, so the last write is the last turn's without a counter or a lock; a run
  whose no turn finished says `not taken` rather than reporting a zero.
- Proved: deleting `RecordBeforeShutdown(after);` fails the source guard, and rewording the printed label fails it too, each
  restored and followed by a green run. Also repaired on the way: a mutation step wrote a stray `$` into the dispatch's
  finally block and dropped the record call — the file was re-read, the block rewritten in order, and the guards re-proved
  against it rather than trusted.
- Full solution green, no warnings. 0.53.41.


### 2026-11-30 — The run reads its own count in the middle, not only at the end

- The handles row now has a second line under it, `mid-run at call 100: handles 903 (+488), GDI objects 18, threads 69`:
  `TryResources` taken at the end of the hundredth turn, which is three-fifths of the suite's 165 calls and the same point
  of work in every attempt. It is on the run page beside the exit counts, because the exit count alone cannot say whether
  an attempt that ended sixty-six handles high was already high while it ran or only got there as the host shut down.
- The point is fixed by the call's place in the queue rather than by a fact's name, so xunit's ordering cannot move it, and
  a filtered run that never reaches the hundredth call prints `not reached` rather than a zero it does not have.
- Proved: deleting the capture (`if (order == MidRunCall) CaptureMidRun(after);`) fails, as does rewording the counted
  branch, both reverted and followed by a green run. The first attempt at that proof passed for the wrong reason worth
  recording: a filtered run prints the `not reached` branch, which carries the same label, so the guard has to read the
  source for the capture and the counted branch — as `TheRunSummaryIsPrintedWhenTheHostExits` already does for the exit
  subscription — because the writer's own fact may run before the hundredth call and cannot hold a line it never shows.
- `ClimbCheckTests` no longer keeps a static exit code: the helper returns `(ExitCode, Output)` with the verdict it belongs
  to, so two facts running at once cannot read each other's answer.
- Full solution green (200 / 47 / 16 / 310), no warnings. 0.53.40.


### 2026-11-30 — The row's thread count gets its own guard

- `TheWriterPrintsTheRunsTable` holds the handles row's end to `, threads (\d+|n/a) -> (\d+|n/a)`, because a count only
  worth having is one the writer keeps printing: the fact already pinned the handle pair and the GDI pair, and the thread
  pair was added to the row without anything reading it.
- Mutation-proved both halves of the change this guards. Dropping the suffix fails with `Assert.Matches() Failure` and
  restoring it passes. Setting `$HandleClimb` to 4 fails `ADriftOfTwelveARunIsCaughtOnTheEighth` (it wants attempts six and
  seven still clear) and `TheConfirmationRunsHalvesAreTwelveApartAndStillPass`; the measured run's fact stays green under 4,
  which is worth knowing rather than hiding — its sixty-six sits in the **first** half, so that run's difference is -7 and no
  tolerance makes it a climb. The script is byte-identical to what was pushed, checked with `cmp` against the committed blob.
  0.53.39.


### 2026-11-30 — The halves rule gets a test, and the row names the run's threads

- `ClimbCheckTests` runs `tools/check-handle-climb.ps1` the way the stress job runs it — one attempt at a time against a
  state file that accumulates, fed the three lines the harness's file really holds — and asks for the verdict each attempt
  earns: both real eight-attempt runs (halves 760/753 and 755.5/767.5, passing), a drift of twelve a run (fails on the
  eighth, naming `48 above the 48 allowed`), a GDI drift of two a run (fails on the eighth), and the three ways a summary
  arrives without a number worth comparing, each reported rather than read as zero. Six facts, about ten seconds: the
  sequence loop is one PowerShell process, because the script keeps nothing between attempts but the state file and a
  start per attempt cost a second each (36 seconds for the same facts the straightforward way).
- Writing that test found two faults in the script, both in the same class as the one it was written for: `\S+` for the
  GDI end swallowed the comma before the new thread count and left the optional group unmatched, so a readable 12 came back
  as "12," and was reported unreadable; and the thread group was read out of `$Matches` after a second `-match` had
  already replaced it — the fault the comment above that block warns about, committed in the block below it. The row's GDI
  end is now digits-or-n/a and every group is read out before anything else matches.
- The handles row now ends `, threads 19 -> 71`: `Process.Threads.Count` beside the two counts any leaked window or bitmap
  would move. It is printed rather than compared, and it is on the verdict line too, because a thread is a handle plus its
  own bookkeeping and a run that ended sixty-six higher with fifty more threads would read exactly like an attempt that
  holds nothing a caller named. That is the question the next dispatch answers.
- Proved: 310 Controller facts green, local build with no warnings, the script still pure ASCII. 0.53.38.


### 2026-11-30 — The climb check compares halves, not attempts

- The per-attempt rule was blind at 96: against a first-attempt baseline, a drift of twelve a run reaches 84 by the eighth
  attempt and only trips on the tenth, which eight never reach. The 0.53.36 entry's "sixteen a run trips at the eighth" is
  right, but the twelve it was measured from is not: with that rule twelve does not trip inside eight at all, fourteen does.
- The comparison is now between the medians of the loop's two halves — 48 handles and 8 GDI objects, and at or above that
  counts, so a drift of twelve a run trips exactly at the eighth. Why that works, measured rather than argued:
  - The 824 attempt's per-caller rows sum to +169 against +186 in the 750 attempt of the same run, and its one large row is the
    first paint moving pocket — +116 on the records window in attempt 1, +160 on the flag picker in attempt 4. The +66 belongs
    to no caller, and three attempts to find it elsewhere measured zero: 400 ms of idle after a paint released nothing, twenty
    windows shown and closed released nothing to a collection outside a turn, and leaving the picker open 1.5 s to parse on
    idle moved the count not at all.
  - Both real runs replayed through the new rule: halves 760 and 753 in the run containing the 824, and 755.5 and 767.5 in the
    confirmation run — 7 and 12 apart where 48 is allowed. A single +66 spike moves a median by 0; a drift of twelve moves it 48.
- The first five attempts report `no verdict yet ... (the halves need 3 attempts each)`, because two medians of two is the
  single-attempt comparison this replaced.
- Proved: both real sequences pass at every verdict; a drift of twelve fails on the eighth naming `48 above the 48 allowed`;
  one +66 spike passes every attempt; a GDI drift of two a run fails on the eighth; and the four not-compared cases still
  report themselves. 0.53.37.


### 2026-11-30 — The climb tolerance comes from the runner's own eight attempts

- Eight identical attempts on the runner, with the loop now reporting every one: 750, 762, 758, 824, 746, 753, 764, 753
  handles. Six sit inside an eighteen-handle band and the fourth is sixty-six above the attempt before it — the same shape as
  the earlier run's 828 among 752 and 761, so it is a second mode rather than a trend: every so often an attempt ends about
  sixty-six handles higher. GDI objects stayed between 12 and 18 throughout.
- The tolerance is 96 handles and 10 GDI objects, replacing the 64 and 8 taken from four local attempts 57 apart: the
  largest step the runner has shown is 67 and its widest range 78, so 96 clears either with headroom, while eight attempts
  still catch an accumulation of twelve handles a run — sixteen a run trips at the eighth. All eight measured attempts pass
  under it, the 824 included.
- What that costs is written into the script rather than left implicit: a leak smaller than about twelve handles a run sits
  under this floor, which is why the numbers that localise a leak are the per-caller columns and the repaint fact, not this
  comparison across attempts.
- Replayed in the harness: the runner's eight values all pass; a drift of sixteen a run fails at the eighth naming
  `112 above attempt 1's 900`; one jump fails once; a GDI drift of twelve fails; the four not-compared cases still report
  themselves. 0.53.36.


### 2026-11-30 — Finalisation cannot be forced on the way out, and the climb loop keeps going

- Tried to settle the end count by collecting before it is read, so identical attempts would stop differing by sixty
  handles. It cannot be done from either shutdown hook, and the way it fails is worth writing down:
  - `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();` inside `ProcessExit` never returned. The handler was
    killed mid-wait and the table was never written — no file, no console output, exit code 0, so a green run would have
    gone silent rather than red.
  - The same collection on its own thread behind a five-second wait fared no better: the handler was still killed while
    waiting, with the same silence.
  - `AssemblyLoadContext.Default.Unloading`, which fires before `ProcessExit`, reached the collection and died there: the
    hook wrote its first trace line and nothing after it, and `ProcessExit` never ran at all.
  - So a WPF finalizer that needs the window thread and finds the runtime shutting down holds that wait for good, and the
    CLR then ends the process — taking the handler with it. The experiment is reverted in full; `WpfTestThread.cs` is byte
    for byte what it was.
- The loop stops on a failed suite still, but no longer on a climb: the verdict is about the series, and stopping at the
  first step is what hid attempts four to eight in the last measurement run. Every attempt now reports, and the job fails
  at the end if any of them climbed.
- 304 Controller facts are unchanged by this, since the only edit left is the workflow's. 0.53.35.


### 2026-11-30 — The climb verdict sits beside the numbers it is about

- `check-handle-climb.ps1` takes a `-VerdictFile` and writes its one-line verdict there, and the stress job appends that
  line inside the fenced block under "Attempt N of M" — directly under the handles row it is about — so the run page
  answers "is this climbing?" without the log. Three states appear: `no climb yet: attempt 1 is the baseline at 751 handles,
  12 GDI objects`, `no climb: 759 handles, 12 GDI objects against attempt 1's 751 and the attempt before it (751), within 64
  handles and 8 GDI objects`, and `climbs: handles ended on 972, 72 above attempt 1's 900`. A summary with no row, or a row
  in some other shape, writes `not compared: ...` rather than leaving the page silent about a comparison that never happened.
- The comparison now runs before the page is written, because the page carries its verdict; the verdict also lands in that
  attempt's folder (`TestResults/run-N/climb.txt`), so the evidence travels with the failure artifacts.
- The first attempt says `no climb yet ... baseline` rather than claiming a comparison against itself, which would read as a
  trend that had been checked: a baseline and a passed comparison are different statements.
- Proved against twenty-two synthetic attempts: four that did the same work, a drift of twelve a run (passes to the sixth,
  fails on the seventh), one jump, a GDI drift, a summary with no row, a row in another shape, a missing summary, and a real
  attempt's own summary — every verdict matching the text written — with the workflow block still parsing (70 lines).
  0.53.34.


### 2026-11-30 — The stress loop fails on a count that climbs

- `tools/check-handle-climb.ps1`, called by the stress job after every attempt, compares that attempt's end handles and GDI
  objects with the attempt before it and with the first, and fails the job when one climbs past the tolerance — so eight
  runs say what one log cannot, rather than leaving it to whoever reads the page.
- The tolerances are measured, not chosen: four identical attempts on this machine ended on 949, 916, 892 and 903 handles
  — 57 apart — so 64 handles and 8 GDI objects clear that noise, and a climb of ten a run still trips by the seventh
  attempt. Comparing with no tolerance would have failed this machine's own spread on its first run.
- Honest about its subject: every attempt is a fresh host, so what can climb across attempts is what outlives a run — a
  leftover host holding its port and windows, a temp folder filling, a machine-level table. A leak inside one host still
  cannot cross that boundary; the per-caller columns and the repaint fact are what ask about those.
- Proved against synthetic attempts: the four same-work counts pass, twelve an attempt fails on the seventh naming
  `72 above attempt 1's 900`, a single jump fails once, a GDI drift of ten fails, and a summary with no handles row is a
  message rather than a verdict. Two bugs the harness caught first: an inner `-match` replaced `$matches`, so the GDI count
  was read from a match with no such group and became 0; and both rules fired on one jump and said the same thing twice.
- The runner then found the third, and the worst: the first version read every count as 0 and reported success. The row it
  parses carries the growth in brackets — `handles 583 -> 740 (+157), GDI objects 0 -> 12` — and the pattern expected the
  comma straight after the end count; the fixtures had been written without the brackets, so the harness agreed with a
  pattern that matched nothing a real run writes. The row is parsed whole now, through named groups, and a row that does not
  match is refused rather than half-read into zeros: exit 2 with "not in the shape this comparison reads". The fixtures
  carry the real row, and one of them is a summary a local attempt actually wrote. 0.53.33.


### 2026-11-30 — The repaint claim is a fact, not a note

- `ExitHookTests.RepaintingAWindowCostsTheProcessNothing` shows one window and paints it twice more, then reads the two
  repaints out of the run's own table: each has to stay within 25 handles, which is the order of magnitude between a
  repaint (measured 0 and 0) and what a first paint pays for the process's window and render target (about 250 and 70).
- The smaller of the two is compared, because the suite runs its other classes in parallel and a single turn can catch a few
  handles another class let go; a leak holds them in both.
- This is the sentence that replaced a guess: "the big row is first-paint cost" is exactly what a real per-paint leak would
  hide behind, so the reading is now something a red build can disagree with. Proved by opening 40 handles in each repaint —
  "grew the process by 40 and 40 handles" — reverted and cmp-checked.
- 304 Controller facts, 0 warnings. 0.53.32.


### 2026-11-30 — The first paint's handles are paid once, not by the fact that happened to be first

- Asked whether the `+163` the flag picker showed on CI was a leak. Answered by a temporary `RenderCostProbe` in the
  suite for one run and then deleted: three separate turns per case, each charged to its own name, run in a process that
  had painted nothing.
  - A window shown and closed with nothing drawn: `+247`, then `+2`, then `+10`.
  - A drawing painted to a `RenderTargetBitmap` and PNG-encoded with no window at all: `+68`, then `0`, then `0`.
  - A small window painted to a PNG three times: `+254`, then `+2`, then `+11`; the flag picker painted a second time
    without being rebuilt: `0`; closing it gave `18` back.
- So about a quarter of a thousand handles are the first window a process shows and about seventy more are the first
  render target it paints, and every window and every paint after that is single digits. That is a one-time
  initialisation, and the opposite of a leak: a leak charges every fact that does the work, and this charges exactly one
  per process — which one depends on the order the facts run in, which is why `TheWindowRendersItsRows…` paid `+270` on
  this machine and `EveryTileOnScreenIsDrawn…` paid `+163` on CI for the same suite.
- The run corroborates it: 161 calls that show well over a hundred windows grew the process by `+345` on CI, less than
  two first windows would cost, so nothing here scales with the number of windows.
- No fix is warranted, and none was made: the cost is WPF's, once, and the table already names the fact that paid it —
  the misleading part was the reading, not the measurement. `CLAUDE.md` now carries the numbers so the next reader does
  not chase the biggest row. 0.53.31.


### 2026-11-30 — The table says which fact grew

- Every caller's row now ends with two columns: the handles and GDI objects its own turns added. Each call is measured
  across its own turn — `Resources()` before the work and after it, on the dispatcher, where the caller's work is the only
  thing making windows — so the number belongs to the fact that asked for the work rather than to the run. Rows are
  ordered by handle growth, which makes the answer to "which fact did it" the first row instead of one of fifty.
- First reading on this machine: the run grew `+493` handles and
  `TheWindowRendersItsRowsAtTheWidthItOpensAndAtItsFloor` is `+270` of it with `+18` GDI objects; everything below it is
  single digits. That is what the run total could not say, and the reason for the change.
- A plain `Window` shown and closed costs exactly nothing in these columns — an HWND is a USER object, which neither
  `HandleCount` nor `GR_GDIOBJECTS` counts, and the theme was already loaded. The first version of the new fact asserted
  that three blank windows would move the numbers and was wrong by `0 handles and 0 GDI objects`; it now opens twelve
  mutexes inside one turn, kernel handles by definition, and demands its row be charged `+12`.
- The guard needed counting, not matching: deleting the two columns left `checks` and `excused` at the end of the row and
  a regex for "two numbers at the end" read them as handles, so that mutant passed. A caller's row now has to have ten
  columns, and the mutant fails naming a row of eight.
- `stress.yml` puts each attempt's handles row on the run page beside its slowest wait and work, so a stress run that
  leaves windows behind says so without opening its log. Checked by running the workflow's own selection against a real
  attempt file — three lines, the third `handles 414 -> 901 (+487), GDI objects 0 -> 18` — with its block still parsing
  (48 lines). 303 Controller facts, 0 warnings. 0.53.30.


### 2026-11-30 — The table counts handles and GDI objects

- The summary's second row is now the process itself: `handles 423 -> 913 (+490), GDI objects 0 -> 14` —
  `Process.HandleCount` and user32's `GetGuiResources(GR_GDIOBJECTS)`, measured against a baseline captured on the
  dispatcher thread as it starts, before any fact has shown a window, so the difference is the run's own growth rather
  than what WPF held to begin with. An unreadable count prints `n/a` instead of failing the summary on the way out.
- That is the one leak with no symptom: a window or a bitmap a fact forgets to release leaves every fact after it green,
  and this number is what would move. `TheWriterPrintsTheRunsTable` holds the line's shape and refuses a start of zero,
  which would be a growth claim from nothing rather than from the process.
- Proved two ways, each reverted and cmp-checked: renaming the row fails the writer fact on the missing `handles ` line,
  and a baseline of zero fails it naming `handles 0 -> 417 (+417)`. 302 Controller facts, 0 warnings. 0.53.29.
- First reading here: `423 -> 913 (+490)` handles and `0 -> 14` GDI objects over a run that shows and closes three
  hundred windows. One run says "worth watching", not "leaking" — the line exists to make that a trend rather than a
  guess, and the 0 at the start is honest: no GDI object existed before the first window did.


### 2026-11-30 — The queue's numbers go on the run page

- The exit hook also writes its table to the file `QUEUE_SUMMARY` names, creating the folder if it has to. `ci.yml` sets
  that to an absolute path under the workspace for the Test step, and a new `always()` step appends it to
  `$GITHUB_STEP_SUMMARY` as a fenced block under "The WPF test thread" — the slowest wait and the slowest work on the
  run's own page rather than at line 900 of a green log. A host killed by the hang timeout writes nothing, which the step
  reports as a message rather than a failure, so it cannot bury the failure it exists to explain.
- The path has to be absolute, and the first version was not: a test host's working directory is its own output folder, so
  `queue-summary.md` landed in `bin/Release/net8.0-windows/` and the step reported "no queue summary was written" on a
  green run. The dispatched stress run said so in its log, which is why the absolute path is now both used and commented.
- `stress.yml` names one file per attempt (`$GITHUB_WORKSPACE/TestResults/run-$i/queue-summary.md`) and puts that attempt's first two lines
  — counts, then slowest wait and work against the limits — on the page under "Attempt N of M", with the same two lines
  echoed to the log. Eight whole tables is a wall of text nobody reads, so the full table stays in that attempt's log and
  results folder.
- Proved: with `QUEUE_SUMMARY` set to a temp path the suite writes the table there (file present, header and rows read
  back); both workflow pwsh blocks parse (17 and 44 lines); and two mutations — deleting the branch, and writing an empty
  file — each fail the fact that owns it. 302 Controller facts, 0 warnings. 0.53.28.


### 2026-11-30 — The two guard holes close: any file, and the operator's folder

- `WindowIdleCheckTests` no longer keys on `*WindowTests.cs`. Its claim is now the one it always meant — the unbounded
  `WpfTestThread.Invoke` belongs to `WpfTestThreadTests.cs` and to nothing else — read from every `*.cs` in the test
  project, so the four `*WindowShots.cs` files (window facts, one each) are covered and a new screen's facts cannot land
  outside it. Two positive assertions keep the widening honest: a scan that does not see a `*WindowShots.cs` file fails,
  and the single exemption must still contain the call it is exempted for.
- `TestAppData` captures the operator's real `%APPDATA%\PoolScoreboard` at module load and points `APPDATA` at a fresh
  folder under the system temp folder, removed at exit, so a store built with the app's default root writes there and a
  fact that forgets to inject a folder is harmless. `OperatorDataGuardTests` asks `AppDataFolder.Root` and fails on the
  real path, and reads the sources for `Environment.GetFolderPath` — the one way a test can bypass the redirect, because
  it asks the shell rather than the variable.
- Proved four ways, each reverted and cmp-checked: an `Invoke` added to `LookWindowShots.cs` fails naming the file; the
  scan narrowed back to `*WindowTests.cs` fails on "the scan does not see the *WindowShots.cs sources"; the redirect
  removed fails naming `C:\Users\james\AppData\Roaming\PoolScoreboard`; and `GetFolderPath` added to
  `OverlayBannerTests.cs` fails naming that file. 301 Controller facts, 0 warnings. 0.53.27.


### 2026-11-30 — A nightly job loops the Controller suite

- `.github/workflows/stress.yml` runs the Controller project's suite in a loop: daily at 05:17 UTC, or on demand through
  `workflow_dispatch` with a `runs` input (eight by default). Each attempt has its own `TestResults/run-N` and carries
  `ci.yml`'s `--blame-hang --blame-hang-timeout 10m --blame-hang-dump-type none`, so a run wedged on the shared WPF thread
  still names its test. The loop stops at the first failure and exits non-zero; every attempt's folder is uploaded on
  failure, so the sequence file for the run that broke is kept rather than overwritten by a later attempt.
- It is a workflow of its own rather than a job in `ci.yml`: only that keeps the per-push path at one build and one test
  run, which a schedule added to that file would either duplicate or make every push pay for on the way past.
- Each attempt prints the end-of-run table, so the log carries eight readings of the queue's slowest wait and slowest
  work beside the pass/fail line — the same numbers the limits are set from, sampled on the runner rather than on one
  machine.
- The loop's PowerShell was parsed with the same AST parser `ci.yml` uses for the `tools` scripts: 28 lines, no errors.
  The job was then dispatched by hand at `runs=2` (run 46329134758): green, both attempts' `wpf test thread:` tables in
  the log and "The Controller suite passed 2 times in a row." at the end of the step. The scheduled trigger itself has not
  fired yet — the cron is the one line nothing here can run. 0.53.26.


### 2026-11-30 — The exit-hook guard says one thing

- `ExitHookTests` drops its second assertion: `body.Contains("WriteCallSummaryAtExit")` is implied by the exact
  subscription string asserted above it, so it could only ever pass when that one did — a line that looks like a check and
  can never fail on its own. The comment about the writer being asked separately moved onto the assertion that stands, and
  the writer's own fact is unchanged.
- 0.53.25.


### 2026-11-30 — The line that prints the numbers at exit is guarded

- The exit hook is one line in a `[ModuleInitializer]` method that nothing in the process ever calls, so deleting it left
  every fact green and CI silent — the summary is the point of the instrumentation, and nothing was testing it. The
  initializer now subscribes a named handler, and `ExitHookTests` reads that method's own body (found by the attribute,
  so a rename cannot retire the guard) for `AppDomain.CurrentDomain.ProcessExit += WriteCallSummaryAtExit`.
- The half that can be run is asked separately: `WriteCallSummary(TextWriter)` is what the handler carries, and
  `TheWriterPrintsTheRunsTable` makes one call, writes the table to a `StringWriter` and holds the header, its own row and
  the checks line. A `TextWriter` parameter rather than a redirected `Console.Out`, which is process-wide and would
  swallow the output of every fact running beside it.
- Proved three ways, each reverted and cmp-checked: deleting the subscription line fails the guard, removing the attribute
  fails it on "no [ModuleInitializer]", and making the writer write nothing fails the writer test. 0.53.24.


### 2026-11-30 — The queue's numbers are printed at the end of a run

- `WpfTestThread` now tallies every caller: calls, total and longest queue wait, total and longest time inside the
  dispatcher, idle checks, and the checks that excused later work. `CallSummary()` renders one row per caller, and a
  module initializer prints it at `ProcessExit` — the one place a passing run's output reaches the CI log. Measured
  first with a throwaway probe: at `console;verbosity=normal`, both a fact's `Console.WriteLine` and a `ProcessExit`
  write appear in `dotnet test`'s output.
- So a CI log answers the two questions the limits rest on: whether 20 s (stall) and 120 s (turn) still fit the machine
  the suite runs on, and whether the leftover check excuses later work often enough to be decorative. The summary prints
  nothing when no call was made, so another suite's filtered run stays quiet.
- `WindowSurface.InWindow` names its call for the fact that asked (`[CallerMemberName]`), and so does
  `LookWindowSurface.InWindow` — which the LOOK facts reach through `using static`, so without it their thirteen
  measurements pooled under one helper's name. A run reports a row per fact measured, not one row for every window in
  the suite: 47 rows in the run that landed this.
- `TheCallSummaryReportsTheFactsWaitWorkAndCheck` pins the instrument itself: a call queued behind another fact's 100 ms
  of work and a call that slept report two calls, one check, nothing excused, a longest wait of at least 50 ms and a
  longest time inside of at least 90 ms.
- Behaviour is otherwise unchanged: counters per call, one line at exit. 0.53.23.


### 2026-11-29 — The idle check is a fact's own, and blames only work that predates its call

- `WpfTestThread.IdleChecks` was one counter for the process, and `TheQueueMakesTheIdleCheckAfterItsCall` read it before
  and after its own calls. Eleven classes queue on that thread while xunit runs them in parallel, so another class's
  bounded call incremented it between this fact's calls and the fact failed on arithmetic about work it never asked for.
  It is now `CountIdleChecks()`, an ambient count on the calling fact's execution context, disposed by the fact — and
  `AnotherFactsChecksDoNotMoveThisFactsCount` makes a bounded call on a real thread while a count is open and holds it
  at zero. The old global counter is gone rather than kept beside it.
- The same false blame, in the running check: after a fact's bounded call returned, another fact's work could already
  have been granted the turn, and the check named it as this fact's leftover. Every call now takes a place in the queue
  as it enqueues, `QueueState` carries `RunningOrder`, and a check leaves alone any work placed after its own call —
  the same reasoning that keeps a pipelined sibling out of the unbounded call's way. Work placed before the call is
  still reported, which the new fact asks both ways through the injected state.
- The drain got the same courtesy: it re-reads the queue when the probe gives up, and a thread answering work that
  arrived during the wait is that fact's business, not this one's.
- `TheQueueMakesTheIdleCheckAfterItsCall` reads the count it opened, so its numbers are absolute (1, 1, 2) rather than
  deltas against a moving process-wide number. Three new facts in `WpfTestThreadTests`; 0.53.22.
- Measured before believing the excuse costs nothing: a throwaway probe inside `ExpectIdle` recorded 108 checks in a
  full Controller run and found the excuse taken twice — once in each of the two facts written to take it. A cross-fact
  meeting at check time did not happen in that run, so the excuse is insurance against the race rather than a blanket
  over the leftover check; what it deliberately does not reach is a second call posted from inside a bounded one, which
  is the pipeline the guard keeps window facts off.


### 2026-11-29 — Review: one window budget, and a guard that says one thing

- `WindowSurface.InWindow` takes `WindowBudget` instead of its own 20 s default, and the `budget` parameter is gone. Same
  job as `WithWindowBudget`, so one number — the flag picker's 30 s override was the two copies disagreeing, and its note
  about the screen's real cost moved to the call site.
- `WindowIdleCheckTests` drops its second assertion. "Each file mentions a budgeted entry point" could pass for a file
  that shows its window one way and makes a five-second `InvokeWithin` another, so it gave a pass that meant nothing;
  what is left is the claim that is decidable — no qualified `WpfTestThread.Invoke` in a window fact, named by file and
  line. The scan reads each file once.
- Kept, and why: the unbounded `Invoke` (the only way to pipeline two calls without one's check blaming the other —
  exactly the flake), `WedgeGrace`, the idle-check counter, `_lastWork`, `StallLimit`/`TurnLimit`.
- 0.53.21.


### 2026-11-29 — A source guard keeps window facts on the budgeted call

- `WindowIdleCheckTests.EveryWindowFactUsesABudgetedCall` reads every `*WindowTests.cs` under the Controller tests and
  fails on `WpfTestThread.Invoke`, naming the file and line — the call the idle check cannot be made on — and on a file
  whose route to the thread is none of the four it knows. A scan that finds no files fails rather than passing on nothing.
- Both halves proved by mutation: putting one History call back on the unbounded path fails with
  `HistoryWindowTests.cs:37`; a throwaway `ProbeWindowTests.cs` that touches nothing fails on the route check, and both
  were reverted.
- 0.53.20.


### 2026-11-29 — Every window fact gets the idle check

- The three screens that place their own window — History's ten calls, Records' four and Help's one, all `Invoke` — now
  go through `WpfTestThread.WithWindowBudget`, which is `InvokeWithin` at the one `WindowBudget` of thirty seconds. A
  budgeted call is what earns the idle check, so those facts are checked for leftovers like the ones that build through
  `WindowSurface.InWindow`.
- Thirty seconds is the flag picker's budget: the slowest screen here lays out in about two, and this one number bounds a
  wedge rather than measuring a screen.
- `TheQueueMakesTheIdleCheckAfterItsCall` now counts a `WithWindowBudget` call too, so the wrapper cannot quietly stop
  being bounded. Two full-suite runs green, 292 Controller facts. 0.53.19.


### 2026-11-29 — The flake is found: the idle check could name the next call's work

- Reproduced by looping the hook's own command with result files: one failure in four runs, on
  `WorkThatWaitsItsTurnIsNotBlamedForTheWait`, "still inside the WPF test thread 0.0s after" — the earlier unnamed
  hook failure, named at last.
- Cause: the idle check ran at the end of every call, including unbounded ones, and it could run on the first call's
  thread *after* the second call had been granted its turn — so the work it found was its own fact's next call, which is
  a pipeline, not a leftover. A "nobody else is waiting" flag was tried and is not enough: the flag lags the work it
  marks, which is how the check came to fire anyway.
- Fix: the check is the bounded `InvokeWithin`'s alone, since a bounded call is the last thing its fact puts on the
  thread. `AQueuedCallAheadOfAnotherIsNotBlamedForIt` runs the pipelined pattern fifty times; with the check put back on
  unbounded calls it fails with the flake's own message.
- Twelve consecutive full-suite runs green afterwards, every failure name captured. The cost: a window fact whose last
  call is an unbounded `Invoke` (History, Records, Help build windows that way) is no longer checked for leftovers;
  the bounded screens, through `WindowSurface.InWindow`, are. 0.53.18.


### 2026-11-29 — The hang evidence is uploaded, because the runner takes it with it

- CI kills a hung test run after ten minutes and writes a sequence file naming the test that was running — into each test
  project's own `TestResults/<guid>/`, which was measured by hanging a fact on purpose behind a twenty-second timeout, not
  assumed. Nothing kept it, so the evidence died with the runner.
- `Upload the test results` now publishes that folder as the `test-results` artifact, `if: failure()` only, matching both
  `TestResults/**` and `**/TestResults/**`; `if-no-files-found: ignore` so a failure in the build is not buried by an
  upload that failed on the empty folder it left.
- 0.53.17.


### 2026-11-29 — The pre-push hook names its failures, and CI bounds a hang

- The hook ran `dotnet test` and printed its summary, which says "Failed: 1" and never which — how one flake blocked a
  push without naming itself. It now writes a trx per project and lists the failed tests' full names, followed by the
  run's tail for the messages. Proved with a deliberately failing fact: the hook printed
  `PoolScoreboard.Core.Tests.PrePushProbe.ThisOneFailsOnPurpose` and blocked, then went green once it was removed.
- The first attempt named the trx files all the same, which left one file — the last project's — and reported "failed
  without recording a failing test" while the failure sat in the file that had just been overwritten. Default names
  per project are what make it work.
- CI's Test step gets `--blame-hang --blame-hang-timeout 10m --blame-hang-dump-type none`: a fact wedged on the shared
  WPF thread never finishes, and the job would otherwise spend its whole twenty minutes and name nothing. The flags are
  accepted by this runner's vstest (17.11.2).
- 0.53.16.


### 2026-11-29 — The idle check is pinned by a count, and the call-site fact stops parking work

- The pre-push hook blocked a push on one Controller fact it did not name, and it did not come back: six full-suite runs
  afterwards — two of them under six busy loops on the same machine — with a result file per run (291 results each, no
  failures) could not reproduce it. So the fact is not identified; what could be done is remove the timing from the two
  facts that could produce it.
- `TheQueueChecksForWorkLeftOnTheThreadAfterTheCall` parked work on the dispatcher for six seconds and hoped the check
  would catch it running rather than find the queue behind it. Replaced by `TheQueueMakesTheIdleCheckAfterItsCall`, which
  counts the checks `Invoke` and `InvokeWithin` make — 2 ms, no work anywhere, and it still fails when the call site is
  deleted ("Expected: 1, Actual: 0").
- The wedge fact timed a 600 ms gap with a stopwatch; it now asserts the overrun work is still in flight, which is the
  claim, and which a loaded machine cannot get wrong.
- Eleven facts in `WpfTestThreadTests`; 291 Controller. 0.53.15.


### 2026-11-29 — The idle check is pinned, its record is atomic, and a wedge costs one fact

- `TheQueueChecksForWorkLeftOnTheThreadAfterTheCall` parks work on the thread from inside its own work — so it is next
  in line the moment that work returns — and holds `InvokeWithin` to reporting it. Proved by deleting the call: no
  exception is thrown, and no other fact notices.
- The work's name and start are one immutable record swapped through `Interlocked`, like the counters, so a reader on
  another thread cannot name one fact's work beside another's clock; `_wedge` is read and written the same way.
- A reported wedge is worth the grace, not the turn limit: the fact whose turn ran out records the work that held it,
  and later facts wait 2 s for recovery before failing at once naming that work. The record is cleared when the thread
  goes idle again. Proved by stretching the grace: the fact then waits its whole 30s turn limit and fails on that.
- The check had to learn one exception, and it is the honest one: a fact that pipelines two calls is not leaving work
  behind, and the first full-suite run failed `WorkThatWaitsItsTurnIsNotBlamedForTheWait` for exactly that. A bounded
  `InvokeWithin` always checks; an unbounded `Invoke` stands down while another thread is still waiting for its turn.
- Eleven facts in `WpfTestThreadTests`; 291 Controller, two consecutive full-suite runs green. 0.53.14.


### 2026-11-29 — A wedge says whose work it is, and a window fact proves it left none behind

- Every message about the queue names the work: the calling method's name comes through `[CallerMemberName]`, is held
  while the work runs with the time it started, and appears in both the turn-limit failure ("the work of \"X\" is holding
  it (94.0s inside)") and the stall failure's last-seen line. Naming is the point: the fact told its turn never arrived
  is not the fact holding the thread.
- Every call into the thread now ends with `ExpectIdle`, so every window fact checks that nothing was left running on it
  from its last call: work still inside is named, with how long it has been there, and a background probe that does not
  answer within five seconds is named from the last work seen. Both branches are asked with the state handed in, and a
  real leftover is asked end to end.
- Two harness bugs the check exposed, both fixed: an unbounded `Invoke` passed its task back without waiting for it, so
  anything placed after the work ran before the work had (the check found its own fact's work in flight, 0.0s old); and
  a work that started after its caller gave up threw on the disposed `ManualResetEventSlim` before `MarkFinished` could
  run, leaving a phantom in flight for every later fact. `ExpectIdle` now asks only work that completed, and the start
  signal is inside the try.
- Nine facts in `WpfTestThreadTests`; 289 Controller, two consecutive full-suite runs green. 0.53.13.


### 2026-11-29 — The deadline branch loses its seam and its two vacuous facts

- `AwaitWork` had become `work.Wait(timeout)`, a pass-through with a name that implied a rule, so it is gone and the
  branch is written where it is read. The two facts that only asked it are gone with it: one timed a `Task.Delay` against
  a deadline, which pins `Task.Wait` rather than anything about the queue, and the other asked whether a failed deadline
  marked the queue — a claim that cannot fail now that there is no mark.
- What is left is the one fact that pins the queue's own behaviour: the wedge fact, which now also holds the failure to
  the budget the caller passed. That needed the message to be honest about it — `{timeout.TotalSeconds:0}` wrote
  "within 0s" for a 100 ms budget — so it formats to `0.0#` and the fact reads "within 0.1s". `WpfTestThreadTests` keeps
  six facts, 286 Controller in all; the second of the two removed here had already gone in the previous change.
- 0.53.12.


### 2026-11-29 — A wedge fails the fact that asked it, and no one else

- The queue-wide `Overdue` mark is gone. It was set when one fact's deadline expired, and it failed every fact queued
  behind it on the spot — including the ones that would have run as soon as the work returned, which it usually does:
  a `Show()` that has outlived one fact's budget has not necessarily died.
- Each fact now carries its own two clocks. The turn wait gives up only when nothing is running and nothing has started
  for `StallLimit` (20 s), or when *its own* turn has not arrived within `TurnLimit` (120 s), and it says which. The
  work's deadline fails only the caller whose budget it was.
- The proof is end to end on the real thread: `AFactThatOutlivesItsOwnDeadlineFailsOnlyTheFactThatAsked` holds the
  dispatcher for 600 ms behind a 100 ms deadline, then asks for a turn while that work is still inside — it must wait
  and run. With the old mark put back as a mutation it fails in 277 ms with "still running work past its own deadline";
  reverted, it passes in 660 ms. The other facts now ask the same questions with the state and both limits handed in, so
  none of them wedges anything.
- Four consecutive full-suite runs green afterwards, 287 Controller facts in each, so the wedge in the proof fact holds
  the dispatcher without costing a neighbour a fact. 0.53.11.


### 2026-11-29 — The wedging fact stops failing its neighbours

- The fact that proved a wedged `Show()` fails its own deadline did it by sleeping on the shared thread and timing out
  there — which marks the queue overdue, so a window fact running beside it was turned away. A test that fails its
  neighbours is worse than no test: the deadline branch is now `WpfTestThread.AwaitWork`, asked with a `Task.Delay` and
  nothing on the dispatcher at all, and the exclusion of everything else is stated as its own fact.
- The first version of that fact passed against the leak: it waited for the thread to go quiet before asserting, and the
  mark is cleared when the work it was about finishes. It now asks for work straight after the failed deadline, while a
  real wedge-shaped timeout would still be holding the thread — proved by putting the old shape back, which fails with
  "work queued after another fact's deadline failed was turned away as if the queue were wedged", then reverting it.
- Nine consecutive full-suite runs green across the change — five with the deadline branch already off the
  dispatcher, then four after the guard was rewritten — and none of them lost a window fact.
- 200 Core + 47 Overlay + 287 Controller + 16 Setup, 0 warnings; packaging script green. 0.53.10.


### 2026-11-29 — A slow fact is not a wedged one, and the picker was drawing the rows it had left

- The twenty-second stall limit was shorter than the flag picker's thirty-second budget, so one slow-but-working fact
  would have failed the whole queue behind it. The wait now distinguishes the two: work in flight that has not overrun
  its own deadline is busy and is waited on, and only a queue with nothing running and nothing started, or work still
  running after its caller's deadline expired, fails the wait — the second case failing every queued fact at once rather
  than one every two minutes. `WpfTestThreadTests` covers all four: stalled, busy-inside-budget, overdue, and the
  in-flight bookkeeping itself.
- Then the picker was drawn and scrolled for the first time since the lazy loading: the top was right and the scrolled
  screen was **forty-nine empty boxes with their labels under them**, because the range was computed as scroll offset
  plus viewport against tile positions that the transform already reports relative to the viewport. Correct at the top
  (offset zero) and wrong everywhere else. Fixed, and the second picture is a full screen of flags.
- Also fixed on the way: the first screenful depended on a dispatcher turn from `Loaded`, so a window built and read
  without a message loop could come up blank — `LayoutUpdated` fills it deterministically — and a scroll needs its own
  `ScrollChanged`, deferred by a turn because the event arrives before the new offset is in place.
- 200 Core + 47 Overlay + 286 Controller (five new) + 16 Setup, 0 warnings. 0.53.9.


### 2026-11-29 — A stalled queue fails fast, and the flag picker stops parsing 305 SVGs to show two rows

- The two-minute queue allowance was a flat wait, so a thread wedged in `Show()` failed one window fact every two
  minutes and a run of ten took twenty. It is now progress-based: the dispatcher stamps whenever it starts a piece of
  work, and a waiting fact gives up once nothing has started for twenty seconds — the whole queue fails a wedge in that
  time instead of draining slowly. `WaitForTurn` takes the progress and the limit as arguments so the stalled case is
  asked without wedging the shared thread the rest of the suite is using, which is what
  `AQueueThatStartsNothingIsCalledStalled` and `AQueueThatKeepsStartingWorkIsWaitedOn` do.
- The flag picker's nine seconds, measured rather than guessed: constructing the window is free and laying it out is
  free, but `Show()` was 23.7 s, because every tile is an `SvgViewbox` and each parses its SVG when the source is set —
  13 to 40 ms per flag, 305 of them, to show two rows. Also measured: the cost is linear in tiles, not a layout thrash.
- `FlagTile` now holds the entry and a nullable source; the window gives the viewport its flags on the first layout and
  half a screen either side on idle and on scroll, and a tile keeps what it has. Opening measured 3.1 s with 63 of 305
  parsed, against 23.7 s before. `OnlyTheFlagsNearTheViewAreLoaded` requires nothing in the viewport to be blank and not
  all of them to be loaded; the floor fact now counts `FlagTile` and its budget drops from ninety seconds to thirty,
  which is five times what the screen costs.
- The two queue facts are the proof of the change and are paired: one reports progress older than the limit and
  requires the throw, the other keeps reporting current progress and requires a wait longer than the limit to end in
  the work's turn rather than a stall. Both were run against the new code; the old shape had no seam to mutate, which
  is why the stall rule is asked through `WaitForTurn`'s arguments instead. The lazy-load fact would fail against the
  eager version by reporting all 305 loaded — that is the mutation to run if this is ever reopened.
- 200 Core + 47 Overlay + 281 Controller (three new) + 16 Setup, 0 warnings; the Controller suite's own wall time fell
  from about 55 s to 37 s with the picker no longer parsing every flag. 0.53.8.


### 2026-11-29 — The flaky fact was the heaviest window, not the queue

- Found it: five more full-suite runs reproduced the failure once, named this time —
  `FlagPickerWindowTests.TwoWholeFlagRowsStayInAShortWindow`, "the WPF test thread did not run its work within 20s".
  Measured before changing anything: nine seconds alone, thirteen to fourteen with four copies of the same fact on the
  CPU, inside a twenty-second deadline. That screen loads all 305 flag tiles to lay itself out, when every other window
  fact lays out in a fraction of a second; the deadline was sized for those.
- Two changes, one for each half of the wait. `WpfTestThread` now waits in two parts — for a turn, bounded by two
  minutes, then for the work, which is the only part the caller's deadline is spent on. That is the deadline's stated
  purpose (a UI thread wedged in `Show()` must fail the fact that asked it), and it was counting the wait behind the
  other ten window classes that queue on the same dispatcher. `WindowSurface.InWindow` takes an optional budget, and the
  flag picker asks for ninety seconds: six times what that screen costs under load, and still bounded so a wedge fails
  it. Every other screen keeps the twenty.
- Guards: `WorkThatWaitsItsTurnIsNotBlamedForTheWait` sleeps on the thread ahead of a fact, then asks for work whose
  deadline is shorter than the wait and requires it to run (and requires the wait to have really happened, so it cannot
  pass on an empty queue); `WorkThatStartsAndNeverFinishesIsTheFaultItReports` requires work that starts and never
  finishes to still fail, and to fail before it finishes. Both fail against the old one-part wait with the original
  message — "did not run its work within 0s" — which is the mutation that proves them.
- Then five full-suite runs green, and the packaging script green. 0.53.7.


### 2026-11-29 — The failure check starts where the failure starts

- The fact added last change could not fail on its "form usable again" half: it called `ShowFailure` on a window that
  had never been busy, so nothing was ever disabled and "still enabled" was true of any window at all. `ShowBusy` is now
  the seam `RunAsync` uses to enter the state it really enters, and
  `TheBusyWindowIsDisabledAndAFailureHandsEveryControlBack` drives busy → failure on one window: every control that could
  change what is being written is held to disabled, and each of them is required back with the reason on screen. Proved
  by deleting the line that disables the primary button, which fails with "the install can be started twice while the
  first is running"; reverted.
- The busy state is rendered too (`setup-busy.png`), which is what the check cannot see: the plain button style had no
  disabled look at all, so Change and Cancel sat looking pressable beside a greyed-out Install. It is dimmed now, like
  the check boxes. The picture also holds the busy state to being taller than the idle form it grew from, so a state
  that never showed its line fails there.
- The done half of that fact is now `AFinishedInstallOffersOnlyClose`, which is all it ever proved.
- 200 Core + 47 Overlay + 278 Controller + 16 Setup, 0 warnings. 0.53.6.


### 2026-11-29 — Tabbing shows where you are, and the end of the work has a face

- Replacing a control's chrome drops the theme's focus visual with it, so the check box template had no keyboard focus
  outline at all: tabbing through setup showed nothing about which box the spacebar would toggle. Every template in the
  window — both buttons and the box — now carries a `FocusRing` drawn outside the control and shown on
  `IsKeyboardFocused`, accent for the box and the plain button, white for the filled one where an accent ring would
  disappear into the fill. Rendered and looked at with focus taken: the ring reads as "the keyboard is here" rather
  than as another tick state.
- The finished and failed states had never been drawn either. Both are now pictures; the failure one driven with the
  sentence an operator really gets from an uninstall with the app open. `ShowDone`/`ShowFailure` became internal so a
  state can be drawn without installing or failing anything on the machine running the test.
- What the two pictures showed: the done state still carried the header "It installs for {you} only, so there is no
  administrator password to type" — advice for a decision already made — and now says what happened instead, for both
  jobs (`installed for james`, `no longer installed for james`). The failed state reads as it should: the reason in red
  under the form, both buttons live again. Nothing else needed changing.
- Guards: `TheTemplatesShowWhereTheKeyboardIs` reads the markup and requires a focus ring and a trigger that shows it in
  every `ControlTemplate` (at least three must be found, so it cannot pass on none);
  `AFinishedInstallOffersOnlyCloseAndAFailureLeavesTheFormUsable` pins the done state's one Close button, the failure's
  visible reason and live controls, and that the done header no longer explains the administrator password; the shot
  fact holds the failure to adding a line and the done state to being neither form. Proved by removing the check box's
  focus trigger ("the CheckBox template has a focus ring that nothing shows when it has keyboard focus") and by dropping
  the status line from `ShowFailure` ("the reason for a failure is not on the window"), each reverted and re-run.
- 200 Core + 47 Overlay + 278 Controller + 15 Setup, 0 warnings. 0.53.5.


### 2026-11-29 — The setup window, looked at for the first time

- It had only ever been built in a test, so its appearance was unknown. `SetupWindowShots` now renders both forms —
  install with both shortcuts offered, and uninstall — to PNGs, and they are the check: the assertions only keep them
  honest (same width, and not the same picture twice).
- The first render was wrong in a way worth writing down: drawing the content element alone loses the window's dark
  background (the grid has none) and cuts the content's margin off the right and bottom, which hid the Change button
  and the entire bottom row while the picture still looked like a window. The shot now paints the window's background
  and adds the margin back, as the Controller's picture tests do.
- Two things did read badly once the frame was right. The stock WPF check box is a white square with a black tick — on
  the dark panel the brightest thing in the window, competing with the Install button — so the window now has its own:
  a box on the panel's border, filled with the accent and ticked in the panel colour when it is on, dimmed when
  disabled. And the status line reserved its height while empty, leaving a band above the buttons that read as
  something failing to load; it is collapsed until it has something to say, and red when that something is a failure.
- Guarded: `TheStatusLineReservesNoRoomUntilItHasSomethingToSay` pins the collapsed line, mutation-proved by making
  `ShowStatus` always leave it visible (fails with "Expected: Collapsed, Actual: Visible") and then reverted. Setting
  the XAML default back to visible does not fail it, which is right: the line is collapsed by `ShowStatus` on the way
  in, so that is the rule the fact is pinning. The pictures are byte-different between the two forms, which
  the shot test asserts as unequal heights so it cannot pass by drawing one form twice.
- 200 Core + 47 Overlay + 278 Controller + 11 Setup, 0 warnings. 0.53.4.
- The packaging script exposed a flake on its first run of the new exe: the exclusive handle it takes to imitate a
  running app failed with "used by another process" on a binary written seconds earlier, with nothing having launched
  it — a scanner reading a file it had never seen. The handle is now retried for up to fifteen seconds, and a failure
  names the file and says something outside the script is holding it, rather than surfacing a raw IOException from
  the middle of the smoke check. Rerun green.


### 2026-11-29 — One data-folder rule, pinned and shared with the uninstaller

- The rule the launch check depends on was only ever exercised by launching the app, and the uninstaller still asked
  the shell separately for the folder it offers to delete — so a process started with its own `APPDATA` would have had
  the app write to one folder while the uninstall offered to delete another. It is now
  `PoolScoreboard.Core.Persistence.AppDataFolder`, in Core because the app and the setup both need to agree about it;
  the Controller's own copy is gone, its five stores and the log take the root from Core, and `InstallLocations`
  (which is what the uninstaller deletes) does too.
- Pinned by three facts in Core.Tests rather than by exporting `APPDATA`: the rule takes both candidate folders as
  arguments, so set, unset and empty are all asked without a process-wide variable that would race every other test
  class building a store in the same second. What the live `Root` reads is proved end to end by the packaging check,
  which lists the operator's own folder around the launch and fails if it changed.
- Proved by removing the override: `RootFor` returning the shell folder always fails "AnAppDataTheProcessWasStartedWithWins"
  and leaves the other two green, then restored and cmp-checked.
- 200 Core + 47 Overlay + 278 Controller + 9 Setup, 0 warnings. 0.53.3.


### 2026-11-29 — A release proves the app starts and serves

- The packaging check proved the download installs and removes itself, and nothing more: a build whose overlay never
  came up shipped as readily as a working one. It now launches the installed `PoolScoreboard.Controller.exe`, points
  its `%APPDATA%` at a temp folder and its `settings.json` at a port nothing else holds — 51234 is taken on the machine
  a developer is working on — and polls `http://127.0.0.1:<port>/overlay/api/scoreboard/state` until it answers 200,
  then closes the window it opened. A process that exits, or one that starts but never serves, fails the run.
- The temp `%APPDATA%` is checked rather than assumed: the operator's own folder is listed before the launch and again
  after it, and any change fails the check, which is how a build that ignored the redirect would be caught. It caught
  one on the first run: the app resolved the folder through the shell, which ignores the variable, so it opened the
  real profile, bound its 51234 and left the check polling an unused port. `AppDataFolder` is now the single place the
  root is resolved — `%APPDATA%` when the process was started with one, the shell's roaming folder otherwise — and the
  five stores, the icon folders and the log all follow it, so a launch that names its own data gets it and every other
  launch lands exactly where it did before.
- Skipped with a warning where another Controller is already running, since the single-instance guard would make the
  launched copy exit at once and prove nothing; CI has none.
- Reran the packaging script end to end (install, list, launch and poll, refuse while locked, uninstall) and the setup
  tests, 9 facts. 197 Core + 47 Overlay + 278 Controller + 9 Setup, 0 warnings. 0.53.2.


### 2026-11-29 — A refused uninstall, before it removes anything

- A removal goes entry, shortcuts, folder. With PoolScoreboard open the first two went and the last failed on the
  locked exe, leaving the app unlisted, unshortcutted, with no uninstaller left to run and a folder only the operator
  could delete. `Installer.RefuseIfRunning` now asks the app's own file for an exclusive write before the first thing
  is removed, and answers with the installer's own words: "PoolScoreboard is running from <folder>. Close it, then try
  again - it will not remove a copy that is in use."
- It is asked twice on purpose: in the installed copy before it hands the work to `%TEMP%`, because that is the
  process the operator ran and a quiet uninstall must answer 1 rather than 0, and again inside the removal itself so
  no caller can slip past it.
- Proved both ways. The tests hold the installed exe open for writing: the removal throws, and the Settings entry, both
  shortcuts and the folder are all still there; the same call goes through once the file is closed. The packaging
  script does that against the real download too - locks the installed exe, expects the uninstaller to refuse with
  everything still listed, unlocks, and removes it for real - because a second Controller on this machine would exit at
  the single-instance guard and lock nothing.
- 197 Core + 47 Overlay + 278 Controller + 9 Setup, 0 warnings. 0.53.1.


### 2026-11-29 — A self-installing exe, with an uninstaller and the two shortcuts

- Releases shipped a zip holding one exe, which everyone unzipped somewhere by hand and removed by hand. There is now
  a setup that installs it — `PoolScoreboard-Setup-<version>-win-x64.exe`, built by `tools/build-installer.ps1`, which
  publishes the Controller, packs that single-file exe into `PoolScoreboard.Setup` as an embedded resource and publishes
  the setup the same way. The portable zip is still built beside it, and the release uploads both.
- It installs for the current account only — `%LocalAppData%\Programs\PoolScoreboard`, the shell's own desktop and
  Start menu folders, and an entry under `HKEY_CURRENT_USER` — so neither installing nor uninstalling asks for an
  administrator password. Both shortcuts are offered and can be declined, and a later run with a box unticked removes
  that shortcut rather than leaving it. Settings, presets, icons and history in `%AppData%\PoolScoreboard` are kept
  unless the operator ticks the box for them.
- The uninstaller is a copy of the setup in the install folder, beside an `install.json` naming the version, folder and
  shortcuts. Settings → Apps runs it; it takes its folder from that manifest rather than from wherever it was run, and
  hands the removal to a `%TEMP%` copy because a running exe cannot delete the folder it is in.
- Proved by running the packaging script, which quiet-installs into a temp folder, checks the app, the uninstaller, the
  manifest and the version in the Settings entry, then runs that installed uninstaller and waits for the folder and the
  entry to go. Two faults were caught that way and fixed: PowerShell does not wait for a windowed exe it launches, and
  the installed copy, given no arguments, was uninstalling the default folder instead of the one it lives in.
- `PoolScoreboard.Setup.Tests` holds the rules without touching the machine: temp folders and recording fakes for the
  shortcuts and the uninstall entry, one real shell shortcut written and deleted, the manifest rule that keeps a stray
  copy from deleting the folder it merely sits in, and the window itself built in both of its forms — the install form
  with both shortcuts offered, the uninstall form offering no data deletion unless asked for. Its appearance was not
  reviewed: the fact proves it loads and what it offers, not what it looks like.
- 197 Core + 47 Overlay + 278 Controller + 8 Setup, 0 warnings. 0.53.0.


### 2026-11-29 — Delete's column derived from the button that sizes it

- History's 56.6 was the one number the star derivation read from a literal. A font or a padding change moved the
  layout under it and the fact failed naming the star width it landed on — the symptom — rather than the button. It is
  now what the button comes to: the laid-out caption's `ActualWidth` plus the button's own `Padding` and
  `BorderThickness`, read from the row's real Delete button, and that sum is what the star arithmetic divides out.
- Because the input is now the cause, a change fails naming it: the floor's check appends the breakdown. Widening the
  button's padding from 10 to 20 reports "the floor's columns leave 103 for the home name, not the 110 its comment
  records at 1.25 scaling, with Delete's column at 76.2: its 34.2-point caption, 20 of padding each side of a 1-point
  border", and a 16-point caption on the same button reports 106 and 67.6 with "its 45.6-point caption, 10 of padding".
- Each restored and cmp-checked, and the column is asked against that sum as well, so a button whose column is not what
  its own text, padding and border come to fails before the star moves. Full suite 197 Core + 47 Overlay + 278
  Controller, 0 warnings. 0.52.91.


### 2026-11-29 — The header facts cannot pass on nothing

- Both facts could pass vacuously: with the comment reworded out of the shape a floor claim is read from, the claim set
  came back empty and the second check compared nothing at all. Each now fails on that emptiness — "the header comment
  puts no width against a floor, so the numbers it explains itself with were not checked" — and `WindowComment.Header`
  throws instead of falling back to the whole markup when there is no root `Window`, because the whole file would put
  every attribute in the document in front of the number reader and pass for the wrong reason.
- Proved, each restored and cmp-checked: History's "110 at the 660 floor" and "477 at that floor" reworded to "at its
  narrowest" and "477 there" fails on the emptiness while both numbers are still quoted; and pointing the fact at
  `Themes/Default.xaml`, which has no window root, fails with "the Themes/Default.xaml markup has no <Window root, so the
  comment above it cannot be found".
- Full suite 197 Core + 47 Overlay + 278 Controller, 0 warnings. 0.52.90.


### 2026-11-29 — The header comments read back and held to the facts

- Both comments explain their windows with numbers the facts hold — 110 and 477 at History's floor, 124 at Records', and
  the declarations each row makes — and only a human reading them kept the two agreeing. `WindowComment` now reads the
  comment above each window's root and the numbers in it, and `TheHeaderCommentQuotesTheNumbersItsFactsHold` holds them to
  the pinned lists and the 125% figures, both ways: every number a fact holds must still be quoted, and every number the
  prose puts against the floor must be one a fact holds, so an edited claim fails even when the original is quoted
  elsewhere.
- Proved, each restored and cmp-checked: History's "which is 110 at the 660 floor" read as 112 fails "the header comment
  no longer quotes 110, which the window's facts hold"; an added "The away name is 108 at that floor" fails "the header
  comment claims 108 at its floor, which no fact holds"; and Records' "four 50-point counts" read as 55 fails "the header
  comment no longer quotes 50, which the window's facts hold".
- Full suite 197 Core + 47 Overlay + 278 Controller, 0 warnings. 0.52.89.


### 2026-11-29 — The floor's client width pinned per scaling

- The three literals were asserted only at the 125% they were measured at: at 100% the same floors leave the content two
  points narrower, so CI checked the derivation and nothing else, and a machine at 150% checked neither. The input is now
  pinned instead — `WindowSurface.ContentAtFloor` holds the 56 points of frame and margin at 100% and the 54 at 125%, so
  660 gives 604 and 606 and 740 gives 684 and 686 — and each fact fails when the content is not that, naming the width
  it got. A frame change is now caught on whichever machine runs the suite.
- The literals are one entry per scaling therefore: History's home name 110 at 125% and 109 at 100%, WON BY 477 and 476,
  Records' name 124 and 122, in `HomeNameAtTheFloor`, `WonByAtTheFloor` and `NameAtTheFloor`. Both scalings are asked, so
  the comment's numbers are arithmetic on any machine and the 100% ones are no longer a CI-only footnote.
- Proved, each restored and cmp-checked: `ContentAtFloor` at 52 fails "the floor's content is 686, not the 688 a 1.25
  scaling leaves from 740", and History's 110 read as 112 fails "the floor's columns leave 110 for the home name, not the
  112 its comment records at 1.25 scaling".
- Full suite 197 Core + 47 Overlay + 276 Controller, 0 warnings. 0.52.88.


### 2026-11-29 — One helper for the declared-column pins

- The pin was written four times — History's row grid and its header grid, Records' row grid and the window row holding
  the gap and the panel — as four copies of the same three lines. It is now `WindowSurface.DeclaredColumns`, which reads
  a grid's absolute columns, compares them to the list it is handed, and returns both the columns and the message to
  report, so the derivation and the pin cannot disagree about which list is being checked.
- The lists themselves are one per table rather than one per call site: `HistoryColumns` in `HistoryWindowTests` is
  handed to both of History's grids, and Records keeps `RowColumns` and `WindowColumns`. Two copies of `130, 8, 82` in
  the test could drift apart exactly as the markup could, which is the fault the pin exists to catch.
- Proved, each restored and cmp-checked: History's row spacer at `Width="0"` fails "the row's fixed columns are 130, 0,
  82, not the 130, 8 and 82 the comment describes" while the header's pin stays green, and Records' panel at 300 fails
  "the window's fixed columns are 24, 300, not the 24-point gap and the 330-point panel the comment describes".
- Full suite 197 Core + 47 Overlay + 276 Controller, 0 warnings. 0.52.87.


### 2026-11-29 — The head panel's 330 and the gap's 24 pinned too

- Records' name is the remainder of two grids: the row's 8-point spacer and four 50-point counts, and above them the
  table's star beside a 24-point gap and the 330-point head-to-head panel. The outer row is found by its shape — three
  columns, the last two fixed — and its declarations are pinned as the list they are, so the name column is derived from
  both grids and a change to either fails here.
- Proved, each restored: the panel at 300 fails "the window's fixed columns are 24, 300 … the floor's columns leave 154
  for the name"; the gap at 16 fails with 132; and the counts at 44 still fail with 148 — all against the comment's 124.
- Full suite 197 Core + 47 Overlay + 276 Controller, 0 warnings. 0.52.86.


### 2026-11-29 — One copy of the scaling condition

- The pixels-per-DIP test and its explanation were written into both star-column facts. They are now
  `WindowSurface.AtTheMeasuredScaling(window)`, beside `AtItsNarrowest`, with the device-pixel reason in one doc comment
  that both facts' comments point at.
- Reran what the extraction touched: both star facts green, and the shared condition still bites — History's floor at 658
  reports "the floor's columns leave 109 for the home name, not the 110 its comment records" and 476 for the heading.
  Full suite after that: 197 Core + 47 Overlay + 276 Controller, 0 warnings.
- 0.52.85 — the extraction only; no behaviour changed.


### 2026-11-29 — The literals hold at the scaling they were measured at

- CI failed `63d5913` with "109 … not the 110" and "122 … not the 124". The runner's window at `MinWidth` leaves two
  points less content than this machine's, because the non-client area is sized in device pixels: 100% scaling gives 604
  where 125% gives 606, so the declarations really do come to 109/476/122 there.
- Both facts now assert 110, 477 and 124 only at the 1.25 pixels-per-DIP they were measured at, and assert the derivation
  everywhere; the scaling the numbers belong to is named where they are compared, and the Delete pin is unconditional
  because a button's width in DIPs does not move with DPI.
- Proved both branches: at 125% a 658 floor still fails with 109 and 476, and with the threshold moved to 1.0 the same
  narrower floor passes on the derivation alone.
- 0.52.84 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The derived star has to land on the comment's number

- The derivation may no longer quietly replace the number: both facts now fail when the floor's columns come to anything
  other than the 110, 477 and 124 their comments record. Two points off either floor shows it — History reports "the
  floor's columns leave 109 for the home name, not the 110 its comment records" and 476 for the heading, Records 122 —
  where the derivation alone would have followed the narrower window without complaint.
- History pins Delete's column at 56.6, the one input nothing declares: its column is Auto and the button sizes it, so
  widening the button's padding from 10 to 20 moves the star's derivation and fails on the Delete pin as well as on the 110.
- 0.52.83 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The star widths derived, not forced

- The 606 and 686 client widths are gone, and `WindowSurface.AtContentWidth` with them: forcing the content was two magic
  numbers, and it stopped the facts measuring the window the app actually shows at its floor.
- Each fact now derives the star from the columns its own grid declares. History's name is a third of what 130, 8, 82 and
  the measured Delete column leave; its WON BY heading is the last star's start in the header grid; Records' name is
  what the 8-point spacer and the four 50-point counts leave. Those declarations are pinned as the lists they are, in the
  row grid and the header grid both, so a width changed in one of the two places a table declares fails as a list before
  any column moves.
- 110, 477 and 124 are what the declarations come to at the floors — 109.8, 477.3 and 123.6 — so they hold as
  consequences of the markup on any machine whose window gives the content the comment's arithmetic assumes, and all
  three move together when it does not, instead of the fact pinning a client width nothing declares.
- Proved by editing declarations, each restored: the header's spacer 8→0 fails "the header's fixed columns are 130, 0,
  82"; the row's 8→0 fails on the row's list and on the name/score gutter; a header star swapped for a fixed 128 fails on
  the list, the star count and the heading's start; and Records' four counts at 44 fail "the row's fixed columns are 8,
  44, 44, 44, 44".
- 0.52.82 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The star pins hold their numbers exactly

- The three-point slack is gone. `WindowSurface.AtContentWidth` gives the window's content the width those comments were
  measured at — 606 for History's rows and header, 686 for Records — and the pins are half a point again. The window's
  border is OS chrome measured in device pixels, so the same `MinWidth` left the CI runner's star columns 1 and 2 points
  short; the content is sized directly, which is the number the grids lay out against on any machine.
- Proved exact rather than tolerant, each restored: moving Records' target by those two points fails with "the name
  column is 122, not the 124 its comment records"; its four count columns at 50 narrowed to 44 fail at 148; and
  History's spacer narrowed from 8 to 0 fails with "the WON BY heading starts 475, not the 477 its comment records".
- 0.52.81 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The pins learn what a font decides

- The first CI run on the pushed history failed three facts the pre-push hook had passed here: the star-column pins
  read one and two points narrow on the runner — 109 for History's home name, 476 for the WON BY heading and 122 for
  Records' name column — and `MainWindowShots` drew both pictures 1044 wide, because the runner's desktop is 1024 and
  the window it opens at cannot be drawn there at all.
- The three pins now hold their column to three points rather than half of one. What a star column is left is the
  machine's font metrics, not the markup; a declared width moves it by 8 or more, which is proved by narrowing Records'
  four count columns from 50 to 44, where the fact fails at 148 against the comment's 124.
- `MainWindowShots` still takes both pictures and still reads each one back, but skips the two-width comparison when the
  screen is no wider than the picture it produced: that is the only case where the wider request cannot be drawn, and a
  desktop that can show it still proves the axis.
- 0.52.80 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The guard bullets cut to what they add

- The two guard bullets for the new tests had turned into a second copy of the numbers: the timing one restated all
  seven intervals the paragraphs above it already give, and the overlay one quoted each declaration verbatim and
  explained how the rule is found. Both now name the guard, what it holds and why the prose depends on it; the values
  stay in the paragraphs that make the claims, and the mechanism stays in each test's own doc comment.
- 0.52.79 — no code changed; 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The five timing numbers held

- `TimingDefaultTests` holds the intervals CLAUDE quotes and nothing read: the overlay probe's 3 s cadence, its 2 s
  timeout and its 250 ms confirming retry; `App.SaveDebounce` at 750 ms; `MatchAutosave.DefaultDelay` at 500 ms;
  `GameViewModel.ReadoutRefresh` at 250 ms; and `TraceLogFile.DefaultRotateBeyondBytes` at 1 MiB.
- Two were literals inline in the thing that ran on them — `App`'s save timer and `GameViewModel`'s readout timer — and
  are named constants now, used by the timer and read by the fact; the probe's three were private and are internal for
  the same reason. Nothing about how the app behaves changed.
- Mutation-proved one at a time, with a copy of the file for the revert: probe 3 s→4 s, confirm 250→300 ms, save
  750→800 ms, autosave 500→600 ms, readout 250→300 ms and 1 MiB→512 KiB each failed its own fact with expected and
  actual shown, and all six pass restored. The first attempt at the proofs hit the trap this log already records: a
  `git checkout` revert took the uncommitted constants with it, and the stale binary then reported five of them
  "passing".
- 0.52.78 — 197 Core + 47 Overlay + 276 Controller, 0 warnings.


### 2026-11-29 — The page's numbers read by selector, and a stale bar width cut

- `OverlayPageNumberTests` found a rule by the first place its selector appeared and read to the next `{`. The
  stylesheet's comments name the rules they explain, so that search could land in prose; it now strips comments first,
  compares each rule's selector list whole, and reads every rule that names the selector together. The shape that
  required exactly one match was wrong for this file and the green run said so: the seam's line is written twice, its
  geometry in the shared rule and home's colour in its own, so the declarations are the two blocks added up.
- Mutation-proved again, each restored: seam 3px→2px, ring 3px→2px, `.pill::after` renamed ("no rule for .pill::after"),
  the shot clock's `remaining <= 5000`→4000, and `STALE_AFTER_MS` 4000→3000. Five facts, all green.
- The shot clock's last five seconds is a new fact, because CLAUDE states the red twice and UAT's SC-2 asks an operator
  to watch for it: it is `remaining <= 5000` in the page's own script.
- CLAUDE's overlay paragraphs lost one number nothing held: "over 34px of a 556px bar" is now "over the 34px of the
  bar's end" — 34 is the cap's width in the stylesheet, and 556 appears nowhere in the repository. The rest of that
  section's numbers are in the assets it describes (the 3px ring and line, the 1px rim, 0.25, the ±18/−22 depth stops at
  50, the 620 px minimum) or in the page's script (a tick four times a second, the 5000).
- 0.52.77 — 197 Core + 47 Overlay + 270 Controller, 0 warnings.


### 2026-11-29 — The page's numbers held, and UAT's widths put back

- `OverlayPageNumberTests` reads `scoreboard.css` and `scoreboard.js` for the four numbers nothing else touches: the
  ring's `border: 3px` on either side, the seam line's `width: 3px`, the rim's `inset 0 1px 0` fallback and
  `STALE_AFTER_MS = 4000`. Each width is read from the block its own selector begins, so a declaration that moved to
  another rule is caught rather than found anywhere in the file.
- Mutation-proved one at a time — the guard reads source text, so no rebuild was needed — ring 3px→2px, seam 3px→2px,
  rim 1px→2px and 4000→3000 each failed its own fact with the block quoted, and all four pass again restored.
- UAT gets its widths back — "3px of that side's accent", "a single 3px line", "3px wide all the way", "1px rim
  light" — because they are held now, which is the only reason last change took them out.
- The sweep of the other scenarios turned up one more unheld measurement: SC-16's "about four seconds", now the
  guard's fourth fact instead of a soft number. Left alone: slider values, the waits the tester is asked to make, the
  1.5 MB icon cap (`EndCapIconFileTests`) and the dated `*Result*` pixel readings.
- 0.52.76 — 197 Core + 47 Overlay + 269 Controller, 0 warnings.


### 2026-11-29 — The colour count corrected, and UAT's overlay numbers cut

- Re-reading the cuts: the sentences read cleanly and every held number is still there — 110, 477, 124/562, 340, the
  60-point box and slider, each `MinWidth`/`MinHeight`, six rows in Look, two in the picker. The one that did not read was
  Main's "pushes … off, and the live screen's", reshaped to "pushes off A and B".
- The same pass turned up a stale count: the LOOK window's colour column is ten rows — `LookColumn` lists ten and the
  window draws ten hex boxes — while CLAUDE.md (twice), UAT's OL-0, `LookScreenTests` and `LookWindowTests` (twice) all said
  eleven. Fixed in all six; the count lived only in comments, so no assertion moved.
- UAT's overlay scenarios quoted widths nothing checks: the ring's 3px twice, the seam line's 3px and "3px wide all the
  way", and the rim's 1px. Those widths live in `scoreboard.css` with no test reading them, so the prose now describes the
  shapes — a stroke of that side's accent, a single line, one width — and the tester looks at what is observable. Slider
  values (200%, 12°, 180°, 50%) and the 1.5 MB icon cap stay: the first are instructions, the last is
  `EndCapIconFileTests`.
- 0.52.75 — 197 Core + 47 Overlay + 265 Controller, 0 warnings.


### 2026-11-29 — The floor helper reshaped, and the window prose cut to what is held

- `BottomRowAtTheFloor` no longer repeats the floor placement: it goes through `WindowSurface.AtItsFloor`, the one copy of
  "put the window at `MinHeight`, and refuse one without", and keeps only the walk — `OnTheWindow`, one caption at a time.
  The messages are unchanged and there is one fewer copy of the placement.
- Proved again after the reshape, each rebuilt: at `MinHeight` 300 the live fact fails with "'NEW RACK' ends 276 down the
  window's 262 tall content, so it is off the window; 'RESET MATCH' ends 276 …" while the setup fact stays green; with
  the floor removed the live fact reports "the main window has no minimum height". Restored with `git checkout`, and all
  four main-window facts pass.
- CLAUDE.md and UAT.md were swept for window numbers no test holds. Cut from CLAUDE: History's "about 35", its 102 and
  the subtitle's 457; Records' 52/44/40.2/3.8 and the 70-count arithmetic (634/788/32/716/24); Help's 396 and 400/136;
  Main's 1022/1036, its 260/314/80/100 and the 240-tall proof; Look's 237/69/87/168/150 fixed-part arithmetic, its
  536/554/553/544/334 view heights, the 240/245 sweep with 329/297, and the header check's 526/63/99/122. UAT's PR-4
  lost its eighteen/sixteen/fifteen-character counts and "sixty characters".
- Kept because a fact reads them: every `MinWidth`/`MinHeight`, History's 110/477 and Delete edge, Records' 124 with its
  562 and 8 points of air, Help's 340, Look's 60/128/90/44 with six rows, and the picker's two rows.
- 0.52.74 — 197 Core + 47 Overlay + 265 Controller, 0 warnings.


### 2026-11-29 — The live screen's bottom row measured at the floor

- Main's comment said 360 keeps both screens' bottom rows on the window, and only the setup screen had a fact behind it.
  The seam that builds the live screen over `FakeHotkeyRegistration` makes the other one possible, so
  `TheLiveScreenKeepsItsRackButtonsInAShortWindow` now sets the window to its `MinHeight` and holds NEW RACK and RESET
  MATCH on it. Both facts share one `BottomRowAtTheFloor(window, captions)` helper: the floor check, the height, and the
  walk that the setup fact had inline.
- Proved by cutting `MainWindow`'s `MinHeight` to 300: the live fact fails with "'NEW RACK' ends 276 down the window's 262 tall content,
  so it is off the window; 'RESET MATCH' ends 276 down …" while the setup fact stays green at that height — which is the
  gap the comment had been covering. Restored with `git checkout`, rebuilt, and all four main-window facts pass.
- Re-read the other comments for claims nothing measures: History's "leaving it just over the 100" went, since nothing
  holds the away cell to 100, and the rest stand — Help's 340-point viewport, Look's 60 and six rows, the picker's two
  rows, Records' 124 and its 8 points of air, and Main's 360 now that both rows are checked.
- 0.52.73 — 197 Core + 47 Overlay + 265 Controller, 0 warnings.


### 2026-11-29 — The other four width comments brought to the same rule

- Reviewing the last change, the one thing not earning its place was a sentence History's comment had grown — "every
  number here is one the fact holds" — since the facts enforce that and a reader editing the markup does not need to be
  told; it went. The two pins and the rest of both comments stayed. Their pointers to facts went too (`the 100 the fact
  asks`, `which RecordsWindowShots reads`): a comment belongs to the window, not to the test that guards it.
- Main, Help, Look and the flag picker each quoted numbers no fact held: the setup table's 1022 and the 1036 where it
  breaks, the heights at which a row was first pushed off (260, 314, 296, 110), Help's 396-point page and the rejected
  400 floor, Look's 237-wide columns with 69/87/168/150 fixed parts and its 243/240/245 sweep, the picker's 46/184/204 and
  its 300 break. All gone. Each comment now quotes its `MinWidth`/`MinHeight`, the columns its markup declares, and the
  numbers its facts hold — 340 in Help, 60 and six whole rows in Look, two rows in the picker.
- 0.52.72 — no code changed; build clean and the same suites green.


### 2026-11-29 — Every number in the two width comments is one a fact holds

- History's header comment quoted Delete at 549 and a 606-wide content, and nothing checked either. The fact now holds the
  row's last column to the content's edge — which is what 549 and the 606 were standing in for — and the home name's 110
  beside the WON BY heading's 477 it already held. The 420-floor history and the "2 – 1 needs about 35" went with them:
  neither was measurable at this floor, and this log keeps them.
- Records' header comment got the same rule. Its fact pins the name column's 124 beside the 100-point floor and the
  gutter it already held, so the comment now quotes only numbers the markup declares (four counts at 50, their 8-point
  spacer, the 330 panel and its 24 gap) plus that 124 and the 8 points of air `RecordsWindowShots` reads. The 420/70/788
  arithmetic went with the old floor.
- Proved twice, each reverted and rebuilt: History's score column at 92 fails with "the home name column is 106, not the
  110 its comment records" — and the heading check with it, at 480; Records' panel at 320 fails with "the name column is
  134, not the 124 its comment records". Both restored with `git checkout`, clean against their commits.
- 0.52.71 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — History's right end pinned, not just described

- The narrow fact now asks the two positions the header comment used to carry alone: Delete's right edge is the content's
  edge — its column is the row's last — and the WON BY heading starts at `WonByHeadingLeft`, 477, the number the comment
  records of a 606-wide content. The comment and the constant are one claim, so a layout change moves one and fails the
  other rather than leaving the comment describing a window that is gone.
- Proved twice, each reverted and rebuilt: the row's Delete given `Margin="0,0,20,0"` fails with "the Delete column ends
  586 in the content's 606 wide, so the row's last column does not reach its edge"; the header's heading given
  `Margin="10,0,0,0"` fails with "the WON BY heading starts 487, not the 477 its comment records". Both restored with
  `git checkout`, the file clean against its commit, and the fact is green.
- 0.52.70 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — Delete and WON BY measured at the 660 floor

- Measured `HistoryWindow` at its 660 minimum over a two-row archive: the content is 606 wide, the WON BY heading starts
  at 477, and the Delete column runs 549..606 — its right edge on the content's, where the row's last column ends.
- The three places that repeated "Delete (331) and the WON BY label (408) far inside" were reading the 420 floor's break
  numbers, as this log's own 420 sweep records (Delete breaking at 331, the label inside from 408). `HistoryWindow.xaml`'s
  header comment, the narrow fact's summary and CLAUDE.md's paragraph now carry the 660 numbers, the last saying plainly
  which floor the old pair belonged to.
- The measurement was a temporary fact in `HistoryWindowTests`, reverted with `git checkout` once it had printed; the
  narrow fact stays green after the edit.
- 0.52.69 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — The docs measured against the tree

- Every backticked name in the markdown was checked against the source. All but three of what resolves to nothing is in
  dated PROGRESS/NOTES entries recording what was true when written — `ControlsPastTheEdge`, the width facts it fed
  (`TheDeleteButtonsStayInsideANarrowWindow`, `TheTwoPickersStayInsideANarrowWindow`,
  `ThePageTextStaysInsideANarrowWindow`), `GetCurrentGameState`, `MatchHistoryRecorder` — and those stay as history.
- Three claims on live pages were wrong and are fixed in CLAUDE.md: the internal constructor it gave as
  `MainWindow(GameViewModel)` takes the view model and an `IHotkeyRegistration`; "three of the six spill when narrowed"
  is five of six that need a width floor, the flag picker being the one that wraps; and the floors proved by removal are
  five, not three, with one window left needing none rather than two.
- The XAML holds up: every `StaticResource` key a window uses is declared, and each window's own floor comment still
  matches its `MinWidth` and `MinHeight`.
- 0.52.68 — docs only; build clean, 0 warnings.


### 2026-11-29 — The last one-shot patcher, and an audit of the rest

- `docs_width.py` goes the same way as the other two: it swapped text into `WindowFloorTests`' own note, a CLAUDE.md
  paragraph, two UAT steps, a PROGRESS entry and the version line, and what it writes describes the 340/420 floors and a
  `ControlsPastTheEdge` helper, none of which exist. No tracked file names it.
- Audited every remaining tracked script for the same rot: `.githooks/pre-push` builds and parses, `tools/check-release-tag.ps1`
  reads `Directory.Build.props`, and `tools/verify-live.ps1` writes only a temp holder script, a throwaway browser profile
  and the app's own data folder, which it backs up and restores. None of them rewrites repository text, and nothing under
  `docs/` is tracked.
- 0.52.67 — no code changed; build clean, 0 warnings.


### 2026-11-29 — The two stale sweep scripts go

- `width_axis.py` and `width_facts.py` were one-shot patchers from the width-floor commit, kept in the tree after they
  ran: they rewrite text that no longer exists — a `ControlsPastTheEdge` helper since folded into `Clipped` — and carry
  their own copy of the right-edge-only rule the sweep no longer holds. Nothing in the docs or the solution names either
  file, so both are deleted rather than repaired.
- 0.52.66 — no code changed; build clean, 0 warnings.


### 2026-11-29 — One message form for both edges

- The review cut `PastTheEdge` to one message shape: the left edge reads "'NEW RACK' starts -380 across the window's
  1046 wide content", verb for verb the right's "ends", instead of a longer sentence ending "so it is off the left edge"
  that the negative number already says.
- The rule is one iterator over the edges a box crosses — none, one, or both when a box is wider than the content — rather
  than two conditional spreads of `new[]` in a collection expression, and the reason both edges are asked is written
  once, on the rule, instead of in `Clipped`'s summary and the rule's.
- Proof re-run in the new wording: the footer row at `HorizontalAlignment="Left"` with `Margin="-400,0,0,0"` fails naming
  all four boxes — "'NEW RACK' starts -380 across …; 'RESET MATCH' starts -275 …; the line starting 'NEW RACK' starts
  -363 …; the line starting 'RESET MATCH' starts -258 …" — with both buttons' right edges at 20 and 121. Reverted and
  cmp-checked; the footer at 0 passes again.
- 0.52.65 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — Containment asked at both edges, and the shot folders ignored

- `WindowSurface.Clipped` only asked whether a control or a line ended past the content's right edge, so a box laid out
  at a negative offset — off the window on the left — passed a sweep whose whole claim is containment. The live screen's
  pictures are what showed it: its footer sits flush at x=0, one bad margin away from the side nothing was watching.
- Both edges now come from one `PastTheEdge` rule. The right-edge message is unchanged; the left adds "'NEW RACK' starts
  -380 across the window's 1046 wide content". The same 0.5 tolerance applies, so the footer at 0 is contained and the
  whole suite stays green.
- Proved on the live screen's footer row, given `HorizontalAlignment="Left"` and `Margin="-400,0,0,0"` at the 1060
  floor: the narrow fact names all four boxes — "'NEW RACK' starts -380 …; 'RESET MATCH' starts -275 …; the line starting
  'NEW RACK' starts -363 …; the line starting 'RESET MATCH' starts -258 …" — with both buttons' right edges at 20 and 121,
  where the old right-edge rule passed. Reverted and cmp-checked, and the footer at 0 passes again.
- The three shot folders `main-shots/`, `history-shots/` and `records-shots/` join `/screenshots/` in `.gitignore`, so
  `git status` stops listing the renders the facts read back.
- 0.52.64 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — The live screen's guard cut back to what it proves

- `LiveScreenSurface` no longer carries a `Room`/`Where` tuple through its readings, a `Shown`/`Expected` pair for the
  bind check, or a counter on the fake registration. Readings are the four blocks; `Misread` compares them with the match
  in one call; `Problems` measures each through `Overflow` and adds the readout's overlap and `Clipped`.
- The review's own attempt to fold `Overflow` into `Ellipsised` failed its proof, which is what kept the distinction: with
  the name at 60px the fact passed, because a block that does not trim is arranged as wide as its text wants and its
  `ActualWidth` grows with it. The box it sits in is the only thing that can show that overflow, and the 60px name now
  fails again with "'Alexandra Longname' needs 600 points and the box it sits in gives 451, so it is painted past it".
- Both live-screen proofs re-run after the cut, each reverted cmp-clean and rebuilt: the 60px name, and CALL EXTENSION at
  900 wide failing with "the shot clock readout ends 202 across and CALL EXTENSION starts 20". The tooltip proof is
  untouched: the Records name cell without its tip still fails alone.
- 0.52.63 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — The live screen measured, and a tip on every truncated name

- The main window's live screen had no guard on either axis, and could not have one: showing a running match registers the
  machine's Ctrl+Shift chords. `MainWindow`'s internal constructor now takes the `IHotkeyRegistration` its
  `GlobalHotkeySession` was hard-wiring, so `FakeHotkeyRegistration` takes nothing and the screen builds in a test.
- `LiveScreenSurface` is the one copy of the five readings — both names and both scores by automation id, since "1" is
  also a ball on the tracker, plus the shot-clock readout — and of what the screen owes: each name and score fits the
  panel it stretches to (a 60px home name needs 600 of 451), the readout is on the window and not under CALL EXTENSION,
  and `Clipped` runs over the rest. `WindowSurface.Overflow` is the trimming-aware form `Ellipsised` now delegates to: an
  untrimming block is painted past its box rather than ending in an ellipsis.
- `TheLiveScreenKeepsItsReadingsAtTheNarrowestWindow` is the fact and `MainWindowShots` the picture: the same seeded
  match at the 1060 floor and the 1200 it opens, each read back before it is saved (names and scores equal to the match,
  the clock showing "· running").
- Every table cell that trims and can still ellipsise at a floor now carries its whole text as a `ToolTip` — History's
  two names and the winner, Records' name — and the narrow facts fail if a tip says anything but that cell's own text.
- Proved, each reverted cmp-clean and rebuilt: the home name at 60px fails with "'Alexandra Longname' needs 600 points
  and the home panel gives 451, so it is painted past it"; CALL EXTENSION 900 wide fails with "the shot clock readout
  ends 202 across and CALL EXTENSION starts 20, so the clock is drawn under the button"; the Records name cell without
  its ToolTip fails with "'Bartholomew Longer' can end in an ellipsis and its tip says 'nothing'". Committed passes.
- 0.52.62 — 197 Core + 47 Overlay + 264 Controller, 0 warnings.


### 2026-11-29 — Room for a font update, and a proof that no longer leans on the edge

- The seeded names sat 1.4 and 2.3 points inside their columns, close enough that a font update could fail the new
  guard on its own. Both now leave a few: Records' eighteen-character "Bartholomew Longer" needs 119.8 of 123.6 (3.8),
  History's sixteen-character "Alexandra Longna" 103.3 of 109.8 (6.5). Both still fail if a neighbour takes its 8, which
  is the drift the guard is for; neither can fail on metrics alone until a font widens text by 3%.
- Records seeds a single match, so the row it measures is the name it wrote rather than whichever player the table sorts
  first.
- Re-proving turned up a weakness in the last change's own proof: History's score at 90 no longer failed, because the
  score's fixed 8 comes out of three stars — the home name lost 2.7, not 8 — and the old seed at 108.4 had been failing
  by 1.3. The mutation now takes from the name column itself: its star replaced by a fixed 100 in both grids, which
  leaves the 100-point check passing and only the ellipsis claim firing, "…needs 103 points and its column gives 100".
- Records' proof unchanged and still a neighbour's 8: counts back at 52 fails with "…needs 120 points and its column
  gives 116", History staying green; and History's fails with Records staying green. Both reverted cmp-clean, rebuilt.
- 0.52.61 — 197 Core + 47 Overlay + 262 Controller, 0 warnings.


### 2026-11-29 — A name on screen, not just a column wide enough

- The narrow facts asked for 100 points and nothing more, so a width change could take eight points off a name column
  and pass every check while the name lost a character to the ellipsis. `WindowSurface.Ellipsised` reads the cell's own
  text width against the width the column gives it, and both narrow facts now ask it of the name their seed shows.
- Seeded names sized to the floors rather than to convenience: Records keeps "Alexandra Longname", 121.3 points in the
  123.6 its floor gives; History keeps "Bartholomew Long", 108.4 of 109.8, which is the longest name its floor shows
  whole and the one UAT already asks an operator to read. History's away name still ellipsises by design — its 101.8 is
  the 8 points WON BY has no slack to give.
- Records' fact returned early on the ellipsis-free path; it builds a list now, so all three of its claims report
  together.
- Proved by stealing exactly what used to pass, each reverted cmp-clean and rebuilt: the counts back at 52 (both grids)
  fails only with "'Alexandra Longname' needs 121 points and its column gives 116, so it ends in an ellipsis" — the
  column is still 115.6, over the 100 the fact asks for; History's score at 90 (both grids) fails only with
  "'Bartholomew Long' needs 108 points and its column gives 107" — still 101.8, over the 100. Committed passes both.
- 0.52.60 — 197 Core + 47 Overlay + 262 Controller, 0 warnings.


### 2026-11-29 — One walk for the header-and-rows check

- The two column facts were the same ten lines with a different window, list and heading. `ColumnsOutOfLine` now takes
  the window, the list's name, the first heading and how to read a row's name, and does the walk itself — list, first
  row, header grid, the cell holding that row's name — so each fact is one call.
- The comparison is unchanged: counts, then each declared width, named by its heading. Neither the proof nor its messages
  moved: Records' header PLAYED at 44 still fails alone with "the PLAYED column is Width="44" in the header and
  Width="50" in the rows", History's header spacer at 0 still fails alone with "column 2, which has no heading is
  Width="0" in the header and Width="8" in the rows", both reverted cmp-clean and rebuilt; committed passes both.
- 0.52.59 — 197 Core + 47 Overlay + 262 Controller, 0 warnings.


### 2026-11-29 — The header and the rows must declare the same columns

- Records and History each declare one set of columns twice — across the header and in the template every row is built
  from — and the exact-width assertion that covered part of that is gone. `WindowSurface.ColumnsOutOfLine` compares the
  two lists column for column, naming the heading and both widths, and reads the declarations rather than laid-out
  widths: a row's grid sits inside a padded border, where equal columns would measure differently.
- `TheRecordRowsUseTheSameColumnsAsTheHeader` and `TheMatchRowsUseTheSameColumnsAsTheHeader` ask it, each on its own
  window at its floor, with its own row read back so the comparison is of the grids that really drew a row.
- Proved by changing one grid only, each reverted cmp-clean and rebuilt: Records' header PLAYED 50 → 44 fails with "the
  PLAYED column is Width=\"44\" in the header and Width=\"50\" in the rows, so the header sits over a different part
  of the row" while History's fact stays green; History's header spacer 8 → 0 fails with "column 2, which has no heading
  is Width=\"0\" in the header and Width=\"8\" in the rows" while Records' stays green; committed passes both.
- 0.52.58 — 197 Core + 47 Overlay + 262 Controller, 0 warnings.


### 2026-11-29 — Records gutter review: less assertion, one measurement

- Cut the shot's `Assert.Equal(50, …)` on the four count cells. It restated the markup, and the two things the 50 is
  for were already checked beside it: the name column's 100 points and the air each count label keeps in its cell. The
  number stays in the XAML comment and the CLAUDE paragraph, where it is the decision rather than a test of it.
- `WindowSurface.TextWidth` was a second copy of the `FormattedText` construction `Measure` already had; it is now a
  one-line call to it, so a font or DPI detail is read in one place.
- Two doc comments still said 52 and one still called the gap the name cell's own margin, and CLAUDE's
  `%TEMP%\PoolScoreboard
ecords-shots` had lost its `r` to an escape. All three corrected.
- The air rule re-proved after the refactor, since it now reads through `Measure`: PLAYED at 44 still fails with "the
  PLAYED header needs 40 of its 44-point cell, leaving 4, so it runs into the heading beside it", reverted cmp-clean;
  committed passes.
- 0.52.57 — 197 Core + 47 Overlay + 260 Controller, 0 warnings.


### 2026-11-29 — Records' name gutter paid for by the count columns

- The 8 points after each Records name are a spacer column between NAME and PLAYED now, paid for by the four count
  columns at 52 cut to 50 each, so the name keeps its 124 at 740 and its eighteen characters again — the margin had
  left it 116 and an ellipsis at sixteen.
- PLAYED alone paying was tried first, as asked: at 44 its header needs 40.2 and has 3.8 points before "WON", which the
  picture showed as "PLAYED WON". Spreading the 8 over the four keeps 9.8 on the tightest label, so the split is 2 per
  count rather than 8 off one. The shot now reads each count header's own text width against its cell.
- Columns shift one to the right from PLAYED on — PLAYED 2, WON 3, LOST 4, WIN % 5 — in both grids, and the fact and
  the shot follow them. The arithmetic floor stays 716; 740 is still 24 above it.
- Measured at 740 and 820: name 123.6 / 203.6, counts 50 each, header air 9.8 (PLAYED) to 21.9 (WON).
- Proved, each reverted cmp-clean and rebuilt: the spacer back to 0 fails on "the name cell ends 132 across and the
  PLAYED cell starts 132, so a name that fills it reads as one word with the count" and nothing else; PLAYED at 44 fails
  on "the PLAYED header needs 40 of its 44-point cell, leaving 4, so it runs into the heading beside it" and nothing
  else; committed passes both facts.
- 0.52.56 — 197 Core + 47 Overlay + 260 Controller, 0 warnings.


### 2026-11-29 — History's home gutter paid for by the score column

- The 8 points between the home name and the score are now a spacer column between them, paid for by the score's own
  width: 90 → 82, since "2 – 1" needs about 35. The home name goes back to 109.8 at 660 and its sixteen characters,
  where taking the margin off the cell had cost a character. The row's columns shift one to the right from SCORE on —
  SCORE 3, AWAY 4, WON BY 5, Delete 6 — in both grids and in the scroll view's span, and the fact and the shot follow
  them.
- The away name keeps its own 8-point margin: WON BY is the next star and has no spare width to spend, so 102 is what an
  away name gets at the floor, still over the 100. The two gutters are now paid for in different ways, which the XAML
  comment beside each says.
- Measured at 660 and 780: home 109.8 / 149.8, score box 82, name-to-score gap 8, away-to-winner gap 8.
- Proved, each reverted cmp-clean and rebuilt: the spacer back to 0 fails on "the home name cell ends 242 across and the
  SCORE cell starts 242, so a name that fills it reads as one word with the score" and nothing else; the away margin
  removed fails on "the away name cell ends 440 across and the WON BY cell starts 440" and nothing else; committed
  passes. The two gutters are therefore guarded apart, each by its own change.
- 0.52.55 — 197 Core + 47 Overlay + 260 Controller, 0 warnings.


### 2026-11-29 — History's names get the gutter too

- `HOME` and `AWAY` each carry `Margin="0,3,8,3"`, the same 8 points Records' name took. The narrow fact holds both gaps
  to `WindowSurface.MinimumGutter` (6) — home cell to SCORE, and away cell to WON BY — which Records' fact now shares
  instead of keeping its own literal.
- No floor move: 8 points off a 109.8 column leaves 101.8, over the 100 the fact asks. The names ellipsise a character
  earlier at 660 ("Alexandra Long…"), and the pictures show the score and the winner's name clear of them at both 660
  and 780.
- Proved three ways, each reverted cmp-clean and rebuilt: both margins removed reports both faults ("the home name cell
  ends 240 across and the SCORE cell starts 240 …; the away name cell ends 440 across and the WON BY cell starts 440 …"),
  the away margin alone reports only the second, and the committed window passes.
- 0.52.54 — 197 Core + 47 Overlay + 260 Controller, 0 warnings.


### 2026-11-29 — History drawn at 660 and 780

- `RecordsWindowShots.Shot` lost the `Name` field nothing read.
- `HistoryWindowShots` renders the real window over a seeded throwaway archive at the width it opens at (780) and at its
  `MinWidth` (660), to `%TEMP%\PoolScoreboard\history-shots` or `HISTORY_SHOT_DIR`, read back before each PNG: the
  seeded home name in the first row, a home column at least `WindowSurface.ReadableNameWidth`, the row's five headers,
  no word past its box, and the pair checked to differ on the axis asked for.
- What the pictures show and the numbers behind them. The name column is 109.8 at 660 and 149.8 at 780, and the
  distance from the home cell to the SCORE cell is **0 at both**, as is the distance from AWAY to WON BY: the row's
  columns are flush, the same shape as Records' name against PLAYED. The seeded 18-character names happen to ellipsise
  at both widths, and the ellipsis is what separates them from "2 – 1"; a name that fits its column exactly — 17
  characters at 660, 23 at 780 — would touch the score with no space at all.
- A gutter here costs less than it did in Records: 8 points off a 109.8 column leaves 101.8, still over the 100 the
  narrow fact asks, so `HOME` and `AWAY` could take the same `Margin="0,3,8,3"` without moving the 660 floor. Not done:
  the pictures were asked for, and which of the two gaps (name→score or away→winner) an operator would want closed is a
  look decision.
- 0.52.53 — 197 Core + 47 Overlay + 260 Controller, 0 warnings.


### 2026-11-29 — The floor back at 740, and the render reviewed

- 750 → 740 with the 8-point gutter kept: 80 points of narrowing is worth more than the last character of a name. At 740
  the name column is 124, 116 of it text, so a name longer than sixteen characters ellipsises — the re-rendered floor
  picture reads "Alexandra Longna…", "Bartholomew Lon…", "Crystal Middleswo…" with the counts clear of them. The narrow
  fact passes at 740 because it asks for 100 and 6, not for the seeded name to fit whole.
- Review of the shared render cut the duplication it had left behind: both shot tests now compose a `WindowImage.Pixels`
  instead of restating path, width and height in their own `Shot` records, which is what the helper returns.
- Review of the gap assertion changed what it says rather than what it does: both sides are read as boxes, so the message
  now says "cell ... cell" instead of "the name ends ...", and the fact's own comment says the 6 points are the layout's
  beside any name, not a property of the one it seeds.
- Proved after the rewording, reverted cmp-clean and rebuilt: without the margin the fact fails with "the name cell ends
  124 across and the PLAYED cell starts 124, so a name that fills it reads as one word with the count".
- 0.52.52 — 197 Core + 47 Overlay + 259 Controller, 0 warnings.


### 2026-11-29 — One render, and a gutter before Records' counts

- The PNG render was written twice, once in `LookWindowShots` and again in `RecordsWindowShots`: the RenderTargetBitmap,
  the grid's margin drawn around it, the VisualBrush, the encoder. It is now `WindowImage.Save`, which returns the path
  and the pixels it came out at, and both shot tests keep only their readback.
- The pictures the last entry asked for showed one fault: at 740 a name that exactly filled its column ran flush into
  the PLAYED count — "Alexandra Longname 3" reading as one name. The row's name cell now carries `Margin="0,3,8,3"`, and
  the floor moved 740 → 750 rather than the name losing the eight points: the name column is 134 at the floor, 126 of it
  text, still over the 100 `WindowSurface.ReadableNameWidth` asks and still enough for the seeded eighteen-character
  name. The count columns stay 52 and the panel gap stays 24.
- The gap is guarded, not just drawn: `TheRecordTableKeepsAReadableNameInANarrowWindow` now also measures the distance
  from the name cell's right edge to the PLAYED count and asks for 6 points there, so "Longname 3" fails as the fault it
  was seen as. Proved by removing the margin — "the name ends 134 across and the PLAYED count starts 134, so they read
  as one word" — and restored cmp-clean.
- What the fact does *not* force, and so what the ten points really buy: with the gutter at 740 the fact still passes
  (115.6 points beats the 100 asked), and the picture would show "Alexandra Longnam…" — the seeded name ellipsised at
  seventeen characters. 750 is the floor that keeps the eighteen characters the pictures were approved at. Reachability
  is 70 points of narrowing from 820 rather than 80.
- Re-rendered and read back: `records-floor-750.png` and `records-default-820.png`, 750 the floor and 820 the width it
  opens at, the name column 126 and 196 respectively. Both pictures were looked at: the floor's rows now read
  "Alexandra Longname   3" with the count clear of the name, and 820 is unchanged.
- 0.52.51 — 197 Core + 47 Overlay + 259 Controller, 0 warnings.


### 2026-11-29 — Records drawn at 740 and 820, and looked at

- Nobody had seen the Records table since its count columns went from 70 to 52, so it gets the LOOK window's treatment:
  `RecordsWindowShots` renders the real window over a seeded throwaway archive (four matches, long names) at the width
  the markup opens at and at its own `MinWidth` — 820 and 740, both read from the window — to
  `%TEMP%\PoolScoreboard
ecords-shots`, or `RECORDS_SHOT_DIR` when set.
- Each PNG is taken only after the window has been read back: the first row's name cell holds the seeded name and is at
  least `WindowSurface.ReadableNameWidth`, the five headers are the table's own with four 52-point count cells, and no
  word is painted past its box. The two pictures must also differ on the axis asked for: the floor narrower than the
  default, and the name column wider at the default.
- The 100-point threshold moved into `WindowSurface.ReadableNameWidth` and the two narrow facts and the shot now share
  it, so a render cannot call a table readable that the fact would fail.
- What the pictures show: at 740 the name column is 124 points and every seeded name reads in full beside 3 / 3 / 0 /
  100%; at 820 it is 204 and the columns have room to spare. One thing to decide before UAT PR-4: at the floor a name
  that exactly fills its column touches the PLAYED count — "Alexandra Longname 3" with no gutter between them — because
  the row has no gap between the star column and the fixed ones. A window's 8-point margin on the name cell would fix
  it and cost the name column 8 points (124 → 116, still over the 100 the fact asks), and is not done here because the
  pictures were asked for before the hand check.
- 0.52.50 — 197 Core + 47 Overlay + 259 Controller (the new shot), 0 warnings.


### 2026-11-29 — One walk, one word rule

- The extraction left the word check running twice over the same tree: `Clipped` collected its visible text blocks and
  `OverlongWords` walked the window again with a second copy of the same predicate. `Clipped` now hands its own blocks
  to `OverlongWordsIn`, and the public `OverlongWords` reaches that through the one `TextBlocksIn` filter — so a sweep
  walks the tree once, and "which blocks count" is written in one place.
- The explanation was written three times: `Clipped`'s summary and `OverlongWords`' both described a word painted past
  its box and both said trimming text is left alone, and the fact's comment described it again. The rule is now stated
  only where it lives, `Clipped` points at it, and the fact keeps the one claim it makes (a word fits) with the two
  numbers that size it (384 at the floor, 496 for the token it was proved with).
- The fact's empty branch became a declared `string[]` with `[]` rather than `Array.Empty<string>()`, matching how the
  surrounding code writes an empty result.
- Behaviour is unchanged, and proved so after the rewrite: the 82-character word still fails the fact with "needs 496 of
  the 396 its box gives", restored cmp-clean and rebuilt.
- 0.52.49 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — Help's fact takes back the longest-word check

- The review found one hole left by the readability pass: a name-width or column-width fact says nothing about a word
  wrapping cannot break, so a page edit adding one — a URL, a path, a data URI — would be painted past its box with
  every fact passing. Proven before fixing: an 82-character token in Help's first paragraph passed the column fact
  while `Clipped` reported it needing 496 of the 396 its box gives.
- `WindowSurface.Clipped` now hands its word rule to `WindowSurface.OverlongWords`, which Clipped calls last, so the
  rule is written once and Help's fact can ask it directly; the sweep's behaviour is unchanged (same filter, visible
  blocks without `TextTrimming`).
- `ThePageKeepsAColumnWideEnoughToReadInANarrowWindow` became
  `TheNarrowPageIsWideEnoughToReadAndFitsItsLongestWord`: the viewport floor (340, about fifty characters) and no word
  wider than its box, both at the window's minimum width.
- Proved twice, each reverted cmp-clean and rebuilt: the 82-character word fails with its own words ("needs 496 of the
  396 its box gives") while the floor is untouched — so the new claim is what caught it — and the floor back at 400
  still fails on the column ("the page column is 119 wide"), so neither half is dead weight.
- 0.52.48 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — Width floors moved to what reads: History 660, Records 740

- The review that started at Help's floor, asked of the other three: what is a floor for? History and Records were
  only unspilled. Measured at their 420 floors, a History name column was **30 points — four characters** and a Records
  name column **10 points — one character**: every control inside the window's edge, no name readable on either.
- History 420 → 660: 110 points, sixteen characters of "Alexandra Longname". Delete (331) and the WON BY label (408),
  the reasons the 420 was chosen, sit far inside.
- Records 420 → 740, and its four count columns 70 → 52. The width alone could not be right with 70s: the name column is
  the content less (4×70 + 330 + 24), so a 100-point name needs a 788-point window — 32 points of the 820's width to
  narrow — and would have 52 points at 740. At 52 the column is 124 at 740 (arithmetic floor 716, so 24 to spare), the
  full eighteen-character name, and the headers PLAYED and WIN % still fit their cells whole (6 of 6 and 5 of 5).
  The 0.52.47 note said 800 and "above the 820": 800 was the sweep point that first showed the name at 112, and the
  linear model the measurements fit exactly puts the break at 788, which is reachable — 32 points of narrowing.
- `TheRowsAndSubtitleStayInsideANarrowWindow` → `TheMatchRowsKeepAReadableNameInANarrowWindow` and
  `TheTwoPickersStayInsideANarrowWindow` → `TheRecordTableKeepsAReadableNameInANarrowWindow`: both now find the first
  row and the name cell the row was given, and hold it to 100 points (fifteen characters at 13px), as Help's does for
  its page column.
- Help's fact reviewed too: it reads the scroller's **viewport** rather than its box, so a page taller than the window
  has the bar taken off the measure, and it finds that scroller by walking up from `OverviewPanel` instead of taking
  the first visible one — a page that gains a scroller would otherwise measure the wrong one.
- Proved by mutation, each reverted cmp-clean and rebuilt: Help 660 → 400 "the page column is 119 wide, under the 340 a
  readable line needs at 13px"; History 660 → 420 "the home name gets 30 points"; Records 740 → 420 "the name column
  gets 10 points"; and the count columns back at 70 with the floor left at 740 "the name column gets 52 points".
- 0.52.47 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — Help's floor moved to where its page can be read

- 400 was a containment floor: it stopped the widest word being painted past its box, and left the page column 136
  points — about twenty characters of 13px text, every paragraph in three-word lines. The floor is now 660 and the
  column 396, about sixty characters, which is the LOOK window's argument again (540 for six whole rows, not 245 for the
  last row that fits).
- The page column is the content less 210 — 190 for the nav and the 20 beside it — not the 250 both earlier entries
  said: measured at 700/680/660/650/640/620/600/500/400, the column tracks the content exactly and the 0.52.44 entry's
  number is corrected.
- `ThePageTextStaysInsideANarrowWindow` became `ThePageKeepsAColumnWideEnoughToReadInANarrowWindow`: it finds the page's
  own scroller and holds its width to 340 (about fifty characters), which is the claim worth making now — a column that
  wide cannot clip the 91-point longest word anyway, so the containment check would be the weaker one. The other three
  narrow facts still measure `Clipped`.
- Proved by mutation: the floor back at 400 fails with "the page column is 136 wide, under the 340 a readable line needs
  at 13px", then restored (cmp-clean) and rebuilt.
- 0.52.46 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — Reviewing the text work: a name that lied, and a break re-measured

- The History fact was still called `TheDeleteButtonsStayInsideANarrowWindow` although it now checks the row's label and
  the wrapping subtitle too, so it is `TheRowsAndSubtitleStayInsideANarrowWindow`, and its comment names all three again
  (Delete from about 331, the WON BY label from about 408, and the sentence above them).
- History's break was written as 406 without measuring it: with the floor lifted the label is still a point or two past
  the content's edge at 406 and inside from 408, so the number is 408 and 420 leaves 12. Worth knowing when reading
  that margin: the check compares against the grid's own edge, and the grid sits in a 20-point window margin, so a
  couple of points of overflow is into the margin rather than off the window — the Delete button at 331 is the visible
  fault, the label is the wider one.
- No code or behaviour changed: the floor, the wrap and `Clipped` were re-read and left as they are. Both proofs were
  re-run under the new name, reverted and rebuilt: History back at 340 ("the line starting 'WON BY' ends 308 across the
  window's 286 wide content") and its subtitle unwrapped ("… 'Every match this app has…' ends 443 across the window's
  366 wide content").
- 0.52.45 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — Wrapping the text those windows were cutting, and the floors it sets

- Swept with text in the measure rather than controls only: a box that wraps hides a word longer than it, so the
  question is whether the widest word fits the box, not whether the box fits the window. `WindowSurface.Clipped` now
  answers all three — a control past the content's edge, a line wider than the window, and a word wider than the box it
  wraps in, measured with `FormattedText` at each block's own font, with deliberately trimming text left out.
- History's subtitle above the list now wraps (`TextWrapping="Wrap"`), so it is two lines at the floor instead of a
  sentence cut at about 457.
- Help needed a floor, not a wrap: its paragraphs already wrapped, and what was cut was the page column itself — the
  nav is a fixed 190 and 20 more, so the page is the content less 210, and `PoolScoreboard` needs 91 of it. Below 380
  that word is painted past its box; `MinWidth="400"` leaves 28. Wrapping the headings too was tried and cut again:
  with the floor in place it changes nothing and no mutation could fail for it.
- History's floor was also wrong: 340 was its Delete break, but the row's WON BY label needs 348 and runs past the edge
  below 406, so it is 420 (14 clear) now, 340 having been measured against controls only.
- New fact `ThePageTextStaysInsideANarrowWindow`; the other three now measure `Clipped` too.
- Proved four ways, each reverted, rebuilt and cmp-checked: History back at 340 ("the line starting 'WON BY' ends 308
  across the window's 286 wide content"), its subtitle unwrapped ("… 'Every match this app has…' ends 443 across the
  window's 366 wide content"), Help's floor removed ("the help window has no minimum width"), and — the fifth
  mutation — Help's heading wrap removed, which passed, which is why it is not in the change.
- 0.52.44 — 197 Core + 47 Overlay + 258 Controller, 0 warnings.


### 2026-11-29 — The width axis, and a trim of the floor guard

- The guard was reviewed: its `double.TryParse` projection became one `Size(root, attribute)` helper. It stays a
  height guard on purpose — measured, only three of six windows spill a control when narrowed, so requiring a
  `MinWidth` everywhere would invent numbers for the Help window and the flag picker.
- Swept the five windows without one from 1200 down to 260, then at each break: `MainWindow` spills below 1036 (its
  setup table's fixed columns are 1022 across, so the AWAY box and Delete go past the edge), `HistoryWindow` below 330
  (a row's columns need 276, cutting its Delete button), `RecordsWindow` below 408 (the head-to-head pickers need 354).
  `HelpWindow` never spills a control — only body text, worst at 337 — and `FlagPickerWindow` wraps (natural width
  26924 in one row) and spills nothing at any width.
- Floors: 1060 / 340 / 420, each with a margin over its break (24 / 10 / 12) and a comment above the window. None for
  Help or the picker, with the reason written down.
- Three facts, one line each, over two new shared helpers: `AtItsNarrowest` (sets `Width` from `MinWidth`, refuses a
  window without one) and `ControlsPastTheEdge` (every visible control drawn past the content's right edge), so no fact
  repeats the measuring.
- 0.52.43 — 197 Core + 47 Overlay + 257 Controller, 0 warnings.


### 2026-11-29 — A drift guard for window floors

- Each of the six screens lost its last content to a window dragged short, and each floor was found by dragging that
  one window, so the next screen could ship the same way unnoticed. `WindowFloorTests` walks the Controller's `*.xaml`
  through `RepositorySources`, takes the files whose root is a `Window`, and fails any that does not declare a
  `MinHeight` on that root — a control's own `MinHeight` is not a floor for the window, and the scan must find at least
  one window so it cannot pass by finding none.
- Markup rather than built windows: `MainWindow` needs `App`'s services, the LOOK window a view model, and the floor is
  declarative anyway; `WindowSurface.AtItsFloor` stays the place a floor is measured against what it must still show.
- Proved by mutation: removing `MinHeight="360"` from `RecordsWindow.xaml` fails with "these windows declare no
  MinHeight, so they can be dragged until their fixed rows are all that is left:
  PoolScoreboard.Controller\RecordsWindow.xaml", and restoring the file (rebuilt, cmp-clean) passes.
- 0.52.42 — 197 Core + 47 Overlay + 254 Controller, 0 warnings.


### 2026-11-29 — The picker entry's short-window number, corrected where it was written

- The 0.52.39 bullet carried an inferred "view is 66 at Windows' own minimum"; it now carries the numbers 0.52.40
  measured (0 from about 110 tall, one whole tile at 189) and says in place that the 66 was inferred and corrected, so
  the log reads right at the entry rather than only two entries later. 0.52.40's correction stands as written.
- 0.52.41 — docs only; no code or test changed.


### 2026-11-29 — The flag picker's floor reviewed, and its short-window number measured

- The 0.52.39 entry said that at the height Windows lets a window be dragged to the view is 66. That was inferred from
  the LOOK window's own fixed rows and was wrong twice: this window goes on down, and its content stops at its own 46
  points (12px spacer plus Cancel). Swept with the floor lifted: view 84 at 200 tall, 74.8 at 190, 34.8 at 150, 14.8 at
  130, 4.4 at 120 and 0 from 110 down. One whole 72.63 tile needs 189; the floor stays 320 for two whole rows.
- Cut from the fact: a `.Where(row => row.Top < viewport)` that the `TakeWhile` after it already made unreachable, and a
  tile height recomputed from the row boxes where the tile's own `ActualHeight` is what is being measured.
  `FooterButton` lost its own "Close" default, since `AtItsFloor` is the one place that says which caption a screen has.
- `FlagCatalog.Pack` and its assembly name stay: the type-derived name is what keeps the URIs right if the assembly is
  ever renamed, and the comment above it is the only record of why the short form failed.
- Proved four ways again after the change, each reverted, rebuilt and cmp-checked: "no minimum height"; at 200 "the view
  is 84 tall and holds 0 of two whole flag rows, each 73 high"; tiles 68 points taller "the view is 204 tall and holds 1
  of two whole flag rows, each 141 high"; Cancel height 0 "the Cancel button has no height, so its row is not laid out".
- 0.52.40 — 197 Core + 47 Overlay + 253 Controller, 0 warnings.


### 2026-11-29 — The flag picker measured, and given a floor

- It could not be built offscreen because `FlagCatalog.Pack` made its URIs with no assembly in them, which WPF
  resolves against `Application.ResourceAssembly` — the entry assembly, taken once and not settable (pointing it at
  the Controller throws "cannot be changed after it has been set"), so the app found its flags and a test process
  found none. The catalogue now names the assembly it lives in, the correct form for a resource in a named assembly,
  and the picker builds in a test like any other window: 305 tiles, 72.63 tall.
- Swept 640 down to 200: content = height − 70, view = content − 46 (12px spacer + Cancel), STATES heading ending 22
  down, the first tile's box at 103, a second row at 184. Swept further in 0.52.40, the content stops at those 46
  points and the view is 0 from about 110 tall (84 at 200, 74.8 at 190, 34.8 at 150, 14.8 at 130), so no flag can be
  seen at any scroll position and one whole 72.63 tile needs 189. That replaces the reading the last entry recorded,
  and the 112 points borrowed from the LOOK window with it. This bullet first said "the view is 66 at Windows' own
  minimum", which was inferred from the LOOK window's fixed rows rather than measured; 0.52.40 measured it and
  corrected the number.
- `MinHeight="320"`: two whole rows in a 204-tall view, over the break at 300 where the second row only just fits.
  New fact `TwoWholeFlagRowsStayInAShortWindow`, counting whole rows from their own boxes (the wrap panel lays out all
  305), and `AtItsFloor` takes the footer's caption so this screen's Cancel is found the way the others' Close is.
- Proved four ways, each reverted and cmp-checked: floor removed ("no minimum height"), floor at 200 ("the view is 84
  tall and holds 0 whole flag rows of 72"), tiles 68 points taller ("holds 1 whole flag rows of 140"), Cancel height 0
  ("the Cancel button has no height, so its row is not laid out"). The first full run after these failed on the mutant
  build still in the output directory — restoring the XAML is not restoring the BAML — so each restore is rebuilt
  before the next run is believed.
- 0.52.39 — 197 Core + 47 Overlay + 253 Controller, 0 warnings.


### 2026-11-29 — Flag picker: the claim, not the sweep

- The entry below and the CLAUDE paragraph said `FlagPickerWindow` was swept and left without a floor on a "78 in
  112" basis. That sweep never measured it — the run stopped loading a flag tile's SVG and wrote nothing, which is
  the limit `FlagIconFileTests` already works around with a fake bundle: the tiles are pack resources of the app's
  own assembly.
- Both now state what is true: no floor, decided from the markup's rows alone, with no number behind it, and the 112
  points named as borrowed from the LOOK window's own minimum. UAT PR-4 gains the hand check that is left.
- 0.52.38 — docs only; no code or test changed.


### 2026-11-29 — The floors tidied, and the main window swept

- Fresh eyes on the three facts: each repeated the floor check, the `window.Height = window.MinHeight` sizing and
  the same Close lookup. `WindowSurface.AtItsFloor(window, name, measure)` now does all three — and reports a
  window with no Close button instead of throwing on one — with `WindowSurface.CloseButton` finding it by caption,
  so a fact is only the measurement its own screen owes. Each also builds its window directly; the per-file
  `CreateWindow` stays for the facts that were already there, whose initializer keeps them offscreen.
- `MinHeight="360"` on `MainWindow`, the same fault over two screens: its root is a top bar over a star row, and
  only the form between fixed rows scrolls, so below about 260 START MATCH is pushed off the setup screen (222
  down a 202-tall content at 240) and the live screen's NEW RACK and RESET MATCH go below about 314. 360 leaves
  the form 80 and the live screen 100. New fact `TheSetupScreenKeepsItsStartButtonInAShortWindow`.
- One seam for that fact: the parameterless constructor reads `App`'s services, which a test process has no app
  for, so `internal MainWindow(GameViewModel)` takes the view model and both constructors share `Initialise`. The
  live screen's row is measured in the sweep, not the fact — starting a match registers the machine's global
  chords, which a test must not take.
- `FlagPickerWindow` left without a floor, but not swept: its flag tiles are SVG pack resources of the app's own
  assembly, so its XAML fails to load in a test process and no height of it was measured. The markup's rows — the
  scrolling list, a 12px spacer, Cancel in an Auto row — say the list is the only thing a short window can take,
  and it scrolls, so nothing is pushed off; that is a reading, not a measurement, and the 112 points written here
  first came from the LOOK window's own minimum rather than from this window. UAT PR-4 drags it by hand.
- Proved six ways, each reverted and cmp-checked: the three floors removed, the main window's floor removed, that
  floor at 240 ("START MATCH ends 222 down the window's 202 tall content, so it is off the window"), and a Close
  button with Height=0 ("the Close button has no height, so its row is not laid out").
- 0.52.37 — 197 Core + 47 Overlay + 252 Controller, 0 warnings.


### 2026-11-29 — Height floors for History, Records and Help

- Swept all three windows from their own size down to 220 in 20px steps and read what each lays out. All three had
  the LOOK window's fault: a star row between fixed parts, so a short window quietly takes the content away.
- History: the list's view is the window's height less 223, so it is 0 from 280 down and shows less than one 35px
  row below about 318 — a blank panel that looks like an empty history with no bar to say otherwise. The window
  was measured empty the first time, extent 0, which hides the fault; the sweep now seeds three matches.
- Records: the head-to-head panel sits in the star row and has no scroller of its own, so the row clips it — its
  border leaves the window below about 368 and the second picker below about 250.
- Help: the nav column's four buttons are the fixed part of the panel's row — only the page scrolls — so the last
  is clipped below about 296 and two are gone by 240.
- Floors: 360 / 400 / 320, each with a margin over its break point (view 77 = two rows; panel inside by 32; nav
  inside by 24) and a comment above the window saying what the number is for.
- Three facts, each measuring what the window loses rather than that it opened: the list's view against two real
  rows, the head-to-head border rather than its text, and every button in the nav column found from the first one.
  They share a new `WindowSurface` (placement, show, close, tree walk), which `LookWindowSurface` now forwards to.
- Proved nine rules in three mutations, each reverted and cmp-checked: floors removed gives three "no minimum
  height" failures; floors at 280/320/280 give "the view is 0 tall and two match rows need 70", "the head-to-head
  panel ends 292 down the window's 242 tall content" and "'Stream Deck Setup' ends 218 down the window's 202 tall
  content"; and a Close button with Height=0 is reported by all three.
- 0.52.36 — 197 Core + 47 Overlay + 251 Controller, 0 warnings.


### 2026-11-29 — The floor fact, trimmed

- Fresh eyes on the fact: the rows were walked from the drawn-order list through `RowOf` and then filtered on a hex
  box, and the style column was found by looking up SCOREBOARD STYLE by text. Both columns now come from the panel's
  two children, and the rows are the colour column's children that carry a hex box, named by their own label — so
  the headings cannot enter the count and the tuple juggling and heading string are gone.
- The style column's last control is `Children.OfType<Control>().Last()`: the five sliders sit in rows of their own,
  so what the column itself holds is the gloss box and the two pickers, and the last of those is the lowest. That
  replaced a subtree walk with a bounds `MaxBy`, and the "no control found" branch went with the walk.
- The seventh-row index became "no row is sliced by the fold", which is the claim the window's comment makes and
  needs no `rows.Length > 6` special case. It also fires at 480 and on stretched rows, naming the sliced row.
- The renderer's `atFloor` flag and its height parameter went: the floor shot is its own `InWindow` with the height
  set in the prepare, from `window.MinHeight`, before it is shown. 540 now appears nowhere in the tests — only in
  the XAML that defines it and the comment that explains it.
- Proved five ways, each reverted and cmp-checked: 480 fails all three rules ("holds 4 whole colour rows"; "the
  fold cuts through Away Background, which ends 287 down the 274 tall view"; "last control ends 312"); stretched
  rows give five whole and a fold through Away Accent; the picker 60px down fails alone; 560 gives "the fold cuts
  through Away Text, which ends 375 down the 354 tall view"; and the floor shot with its height line removed is
  903 tall rather than 628.
- 0.52.35 — 197 Core + 47 Overlay + 248 Controller, 0 warnings.


### 2026-11-29 — The floor's six rows, asserted at last

- The renderer's floor shot takes its height from `window.MinHeight` instead of a restated 540, so moving the floor
  moves the picture with it; no height number is left in `LookWindowShots`.
- New fact `TheFloorShowsSixWholeColourRowsAndTheStyleColumnsLastControl`, covering the claim the docs made and
  nothing checked: from the top at the floor, six whole colour rows — counted as the rows that carry a hex box, so
  the headings are not rows — the seventh not starting inside the view, so the fold is in the gap rather than
  through a row, and the style column's lowest control (found, not named) inside it.
- Proved four ways, each reverted and cmp-checked: a 480 floor fails both halves ("holds 4 whole colour rows";
  "last control ends 312 down the 274 tall view"), colour rows stretched 10px leave five whole, the last picker
  pushed 60px down ends 368 down a 334-tall view, and a 560 floor starts the seventh row (Away Text) 339 down a
  354-tall view — 545 was tried first and passed, its view ending half a pixel before that row begins, which is
  how tight the fold is at 540: the sixth row ends at 331, the view at 334, the seventh starts at 339.
- 0.52.34 — 197 Core + 47 Overlay + 248 Controller, 0 warnings.


### 2026-11-29 — The floor moves to 540

- Compared the floor at 420, 480 and 540 in pictures: 420 shows four whole rows and cuts the End-Cap picker off
  its label; 480 shows AWAY's heading and slices the first AWAY swatch and the Shooter Indicator picker; 540 shows
  six whole rows, the sixth ending flush at 329 with the fold 3.5px into the gap, and the whole style column —
  eight controls — beside them. 480 was rejected for buying no complete second block and cutting both columns.
- `MinHeight` is 540 now, 297px above the 245 where a row stops fitting. The window comment, the test's summary
  and CLAUDE.md say six rows and the whole style column instead of four, and `look-560-floor.png` is drawn at 540
  (682x628, the same picture the comparison was made from).
- Proved again at the new floor: without it, "the look window has no minimum height"; bar hidden, Centre Text
  ending 536 down the floor's 334-tall view; footer row of 0, "the Close button has no height" at both heights.
  0.52.33 — 197 Core + 47 Overlay + 247 Controller, 0 warnings.


### 2026-11-29 — The floor in a picture, and the row count it corrected

- `LookWindowShots` draws a fourth PNG, `look-560-floor.png`: the 560 minimum at the new 420 floor, 682x478 against
  the other 560's 682x903, guarded the same way the widths are — a render that ignored the height leaves it 903
  tall, which is the mutation it fails on now ("the floor picture is 903 tall and the minimum-width one 903").
- The picture corrected a number the entry above guessed at: the floor does not show six rows. The heading takes 38
  of the 214-tall view, so what fits is the heading and all four HOME rows, with AWAY heading landing on the fold.
  420 is four rows of eleven. The window's comment, the test's summary and CLAUDE.md say that now instead.
- What the picture shows: the header's three lines whole and the Close button whole, the scroll bar present with a
  short thumb, and every visible readout (100, 0°, 100%, 180°, 50%) untruncated — at the same row pitch as the
  full-height picture, so the floor scrolls rather than squeezes.
- 0.52.32 — 197 Core + 47 Overlay + 247 Controller, 0 warnings.


### 2026-11-29 — Where the window stops working, and a floor

- Re-read the short-height fact: 600 and 480 did nothing 420 did not, since the view only shrinks with the height and
  every rule in it is a threshold. The four heights became two that differ in kind — as it opens, where the 553-tall
  view holds the 544-tall panel and scrolling has nothing to prove, and the floor, where it holds 214.
- The footer's bounds rule was a tautology: the footer is the grid's last row, so Close ends on the content's bottom
  edge at every height (242.4 of 242.4 at 320 tall), and the comparison could only ever catch a transform. It went;
  what stays is the row being laid out at all, which a footer row of 0 does take away.
- A 5px sweep from 320 down to 150 found the edge: the view drops under one 36px row between 245 (38.7) and 240
  (33.9), and the content itself stops shrinking at 112.5 once the window reaches its own minimum. `LookWindow` has
  `MinHeight="420"` now — the view 214, six rows, 177px clear of the failing height — with a guard that fails if it
  is removed. Before this it could be dragged until no centre row fitted whole, with the Close button and the
  scroller sharing what was left.
- Proved three ways, each reverted and cmp-checked: without the floor, "the look window has no minimum height"; bar
  hidden, "420 tall: Centre Text ends 536 down a 214 tall view of a 214 tall panel"; footer row of 0, "the Close
  button has no height" at both heights. 0.52.31 — 197 Core + 47 Overlay + 247 Controller, 0 warnings.


### 2026-11-29 — One throwaway view model, and room for the readout

- The readout guard and the picture tool each wired their own `GameViewModel` over their own temp folder, with the
  same nine arguments, and neither removed the folder it made. `ThrowawayLookViewModel` holds that wiring once and
  deletes its folder when disposed, so a run leaves nothing behind — checked: no `poolscoreboard-look-tests` folder
  survives a run, and the stores only read, so nothing is written in the first place.
- The 36px readout cell left "200%" and "100%" 2px of room. It is 44 now, so "200%" (34) has 10, and the slider beside
  it still clears the floor the width check holds it to: 236.8 − (90 + 8 + 8 + 44) = 86.8 at 560, against 60. The style
  row's fixed parts are 150px where they were 142.
- Proved: the readout cell at 32 fails with "Scale: '200%' needs 34 of its 32 wide cell; Light Depth: '100%' needs 34
  of its 32 wide cell" — the two longest readings — reverted and cmp-checked. 0.52.28 — 197 Core + 47 Overlay + 246
  Controller, 0 warnings.


### 2026-11-29 — The leaned picture, and the readouts measured

- The renders showed only the default look, where every readout is short and the Roundness slider is live.
  `LookWindowShots` draws a third picture now, `look-560-lean.png`: the same 560 window with a -12° lean and a 175%
  scale, so Roundness is greyed out and two readouts are at their longest ("-12°", "175%"). The guard is unchanged —
  ten colours in row order, and two widths — and covers all three pictures.
- `TheStyleReadoutsFitTheirCellAtTheMinimumWidth` measures the last part of a style row nothing had: the five readouts,
  in a 36px cell that is the narrowest fixed cell in the window. Each slider is pushed to its own ends rather than to
  values written into the test, because the longest reading is not always the maximum — skew's is its -12° — and the
  readout's text is measured with `FormattedText`, the way the labels are. It binds a view model on throwaway stores,
  because an unbound window has empty readouts, so the measurement would be the same vacuous 0 the hex boxes once were.
- Numbers at 560: the five need 21 to 34px of their 36, so "200%" and "100%" have 2px to spare — the tightest cell
  in the window, and now on record. A cell of 24 fails with five readings over it: Skew 26, Scale 27 and 34, Light
  Angle 28, Light Depth 34.
- Proved: the 36 to 24 cell fails as above, reverted and cmp-checked. 0.52.27 — 197 Core + 47 Overlay + 246
  Controller, 0 warnings.


### 2026-11-29 — The render and the layout guards share one window

- `LookWindowTests` and `LookWindowShots` each built the same offscreen window — same placement, same show-then-layout,
  same close — and each had its own walk of the visual tree. Both go through `LookWindowSurface` now: one `InWindow`
  (with an optional prepare step, for a `DataContext` that has to be there when the tree loads) and one
  `Descendants`/`TextBlocks` pair. The renderer keeps only what a picture needs, the frame and the read-back.
- The renderer's readout check is gone: it asked the hex boxes' question a second time, and asked it weaker — a
  substring search over every label, which `100` or `50%` satisfies from any text. The hex check is the unbound-window
  guard and stays, and the width check stays because it is the one thing a picture looked at cannot tell you: two files
  named by width that hold the same width.
- `Shot` lost `Texts` with it, and the file-existence assertion went too — `File.Create` and the encoder already fail
  the test if the picture cannot be written, so it only restated them.
- Proved after the merge, each reverted and cmp-checked: with nothing preparing the window fails "look-1000.png shows 0
  hex boxes of 10"; drawing both at 1000 fails "the default-width picture is 1232 wide and the minimum-width one 1232".
  The six layout guards pass unchanged through the shared surface. 0.52.26 — 197 Core + 47 Overlay + 245 Controller,
  0 warnings.


### 2026-11-29 — The render's expectations come from the view model

- `LookWindowShots` restated the theme's ten colours and the five readout strings as its own constants, so changing a
  colour default on purpose — a legitimate theme change — failed the render on a hex value rather than on anything
  being wrong. Both are read off the same `GameViewModel` the window binds to now: the colours in the column's row
  order, the readouts from roundness, skew, scale, angle and depth with the suffixes the markup gives them. The guard
  still catches what it exists for, because an unbound window shows none of them.
- Proved both directions, each reverted and cmp-checked: with the theme set to `#123456` the render passes, and the
  same run against a restated `#1a2332` fails `Expected: "#1a2332" Actual: "#123456"` — exactly the wrong reason this
  change removes; dropping `DataContext = viewModel` still fails `look-1000.png shows 0 hex boxes of 10`.
- Read again with fresh eyes and cut: the render's 20px frame was a constant of its own — the number behind the first
  cropped pair — and now comes from the grid's own margin, so a margin changed in the markup moves the frame with it;
  and the two file assertions are one (`new FileInfo(path) is { Exists: true, Length: > 0 }`). 0.52.25 — 197 Core +
  47 Overlay + 245 Controller, 0 warnings.


### 2026-11-29 — The look gets a picture, with a real view model behind it

- First renders of `LookWindow` were of an unbound window: every hex box, swatch and readout empty, which looks like a
  screen with nothing on it rather than one nobody filled in. The frame took two goes as well — the grid's 20px margin
  was kept as a visual offset, so the first pair cut 20px off the right and bottom and made the right column look
  clipped when it was not.
- `LookWindowShots` keeps the renderer as a tool rather than a one-off: the real window over a real `GameViewModel`, its
  roster, history and presets rooted in a throwaway folder so a run never touches the operator's `%AppData%`, drawn at
  1000 and at the 560 minimum to `%TEMP%\PoolScoreboard\look-shots` (or `LOOK_SHOT_DIR`). Repeatable with
  `dotnet test --filter FullyQualifiedName~LookWindowShots`.
- The picture is only worth taking if it is of a bound window, so values are read back before it is written: the ten
  hex boxes show the theme's ten colours in row order, the five readouts show 100, 0°, 100%, 180° and 50°, and the
  default-width picture is the wider of the two. The first two are what the empty renders had none of; the third is the
  failure a picture can never show by itself.
- Proved two ways, each reverted and cmp-checked: dropping `DataContext = viewModel` fails with "look-1000.png shows 0
  hex boxes of 10"; drawing both at 1000 fails with "the default-width picture is 1232 wide and the minimum-width one
  1232". 0.52.24 — 197 Core + 47 Overlay + 245 Controller, 0 warnings.
- Seen in it: at 560 the ten labels in their 128px cell, the 69px hex boxes showing all seven characters, the filled
  swatches and all five readouts sit inside their columns, with the two-line header above HOME.


### 2026-11-29 — The colour label cell gets real headroom

- `TheRowLabelsAndHexValuesFitTheirCellsAtTheMinimumWidth` passed with Centre Background needing 119 of its 120px
  cell — 1px spare, a fit that any font, DPI or theme change crossing it by a fraction turns into a clip. The colour
  label cell, one definition in each of the ten colour rows, is 128px now, so the longest label has 8px of room.
- The hex box is what caps the widening rather than the column: at the 560 minimum the colour column is 237 wide, so
  the 128px label, two 8px gaps and 24px swatch leave the box 69 — 9px above the 60px floor the width check holds it
  to, and 51px inside its border and padding for the seven characters' 30. That fixes the cell's own range at about
  120 to 137: 120 is the lowest it goes before Centre Background's 119 clips, and 137 is where the box reaches its 60px
  floor (69 - 9). 128 splits that range, within a pixel of its middle — 8px above the label's need, 9px below the
  box's floor — so neither side of the row is the one being squeezed. The style rows keep their 90px cell (71-73
  needed).
- Proved two ways, each reverted and cmp-checked: the cell at 116 fails \"Centre Background: the label needs 119 of its
  116 wide cell\", and at 140 every colour row fails \"hex box is only 57 wide\" while the label rule still passes — so 128
  is bounded by the box's floor, not by the label's own fit. 0.52.23 — 197 Core + 47 Overlay + 244 Controller,
  0 warnings.

### 2026-11-28 — The text inside the cells, not just the boxes

- The width check measures rows and the controls laid out in them, so the labels were the one element in every row
  nothing had ever measured — 14px text in a fixed 120px cell (90px in the style rows), with no wrapping or trimming.
- `TheRowLabelsAndHexValuesFitTheirCellsAtTheMinimumWidth` measures both columns at 560: the label against the cell of
  the column it sits in (`Grid.GetColumn`, so a label that moves is measured where it is), and each hex box against the
  room it leaves its text. Numbers: the colour labels need 61-119 of 120, the tightest being Centre Background at 119,
  so they fit with 1px to spare; the style labels need 71-73 of 90; a seven-character `#ffffff` needs 30 of the 59 the
  box leaves inside its border and padding (box 77 at this width). Text is measured with `FormattedText` at each
  control's font, because a TextBlock lays out its whole line and so reports what it needs rather than what it has.
- Two things the first draft got wrong, both caught before the guard was trusted: the hex boxes are empty in a test
  window (no view model), so measuring the bound text was a vacuous 0/75 — it measures a sample colour now; and the
  content host's width excludes only the border, the padding being taken out of the host's own content, so the area was
  16px too generous and a padding mutation passed.
- Proved three ways, reverted and cmp-checked: the colour label cell at 100 fails (115, 111, 119), the style cell at 70
  fails (71, 73), and the hex box's padding at 40 a side fails (30 of the -5 left). 0.52.22 — 197 Core + 47 Overlay +
  244 Controller, 0 warnings.

### 2026-11-28 — The header check measured at the lines that clip

- Re-read the header check. Its vertical assertion compared the text's bottom with the panel's top, which is 16px of
  margin below the header's row: that let a row 13px short pass while clipping a line of text, and the panel's top
  also conflated "clipped" with "drawn over the column" in one number.
- The header's own StackPanel cannot show the clip either — it grows to whatever its text needs, so measuring the text
  against it passes a short row (the first attempt at this \"tight\" rule failed its own mutation). What clips is the
  `RowDefinition` the header is laid out in, so the check now reads `Grid.GetRow`/`ActualHeight` and asks three
  questions at three different lines: the text inside the window's width, the header's 63px inside its row, and the
  header's bottom above the panel's top (99, HOME at 122). The `HeaderMeasure` record is the width plus a problems
  list, the shape `WidthMeasure` already uses.
- Proved each rule at its own line, reverted and cmp-checked after each: a 40px row fails twice (\"the header is 63 tall
  in a 40 tall row\" and \"ends 83 down, past the 76 where the panel … starts\"); a 50px row fails only on the clip, which
  the previous boundary passed; `NoWrap` runs to 830 of 526; `Grid.Row=\"1\"` ends 652 down against a panel at 36.
  0.52.21 — 197 Core + 47 Overlay + 243 Controller, 0 warnings.

### 2026-11-28 — The header that only wraps when narrow

- The header was the one part of the window nothing measured. It is a StackPanel in the window's Auto row, and at the
  560 minimum its description takes a second line, so the tallest the header ever gets is a size only the narrow window
  asks for — and nothing would have noticed that row being given a height of its own, or the description being set not
  to wrap.
- `LookWindowTests.TheHeaderWrapsAboveTheFirstGroupAtTheMinimumWidth` sets the window to that minimum and reads the real
  header: its box is exactly the window's 526px of content wide, ends 83 down, with the panel that scrolls the column at
  99 and HOME at 122. Two assertions — the box inside the content's edge, and its bottom above the panel's top. The
  second is against the panel rather than against HOME because a header row a line short clips the wrapped text inside
  itself yet still ends that clipped text above HOME, which is how the first draft of the check passed a clipped header.
- Proved both ways. A fixed 40px header row fails with "at 560 wide the header ends 83 down, past the 76 where the panel
  above HOME (100) starts, so the wrapped lines are clipped or drawn over the column"; `TextWrapping="NoWrap"` fails
  with "the header runs to 830 of 526 … so it is clipped rather than wrapped". Reverted after each and cmp-checked.
  0.52.20 — 197 Core + 47 Overlay + 243 Controller, 0 warnings.

### 2026-11-28 — The narrow measurement is not optional

- Dropped the `MinWidth <= 0` early return from `MeasureColumnReach`: no mutation exercised it, and a window whose
  minimum is zero already fails the width fact, so the reach check now always resizes and measures both.
- Re-ran the height-735, scroll-disabled mutation against the unconditional version: the 545-tall view at 1000 wide
  still passes and the run fails only with "at its 560 wide minimum: in a 529 tall view of a 529 tall panel: Centre
  Text ends 536 …". Reverted afterwards. 0.52.19 — 197 Core + 47 Overlay + 242 Controller, 0 warnings.

### 2026-11-28 — The two axes measured together

- The reach check only ran at the window as it opens (1000 wide), while the minimum-width check only looked sideways.
  Narrowing to 560 wraps the header by one line, which shortens the scroll viewer without shortening the colour column,
  so the vertical and horizontal limits meet there and neither test saw them together.
- `MeasureColumnReach` now measures twice inside one window — as opened, then resized to `MinWidth` — and the fact
  asserts both, naming which width each result came from. Numbers at the shipped window: column ends 536; the view is
  570 tall as it opens and 554 at the 560 minimum, so it still fits (18px spare) and nothing new has to scroll.
- Proved that the second measurement is the narrow window's and not a repeat: at height 735 with the vertical scrollbar
  disabled, the 545-tall view at 1000 wide still holds the 536-tall column, while the header's wrap at 560 leaves 529
  and the run fails with "at its 560 wide minimum: in a 529 tall view of a 529 tall panel: Centre Text ends 536 …".
  Reverted afterwards. 0.52.18 — 197 Core + 47 Overlay + 242 Controller, 0 warnings.

### 2026-11-28 — Both columns hold their width at the minimum

- The minimum-width check covered only the colour column, though the style column's rows are fixed-width too: 90px
  label + 8 + slider + 8 + 36px readout, so its slider is the part that goes first, exactly as the hex box is on the
  left. `LookWindowTests.BothColumnsFitTheWindowsWidthAtItsMinimum` now measures both, row by row, against each
  column's own edge and holds the hex boxes and sliders to 60px.
- A first version walked every visual descendant of each column. It failed at the shipped 560 because the two style
  pickers' templates each contain a hidden `PART_EditableTextBox`, reported as a 6px "hex box", and at 300 it printed
  a hundred lines of template fragments. It is the rows that matter, so the measurement is each row's box plus the
  controls laid out directly in it, named by the row's own label.
- Proved, then reverted: at 440 every hex box reports 8 wide and all five sliders 26 wide; at 300 both columns overrun
  ("Home Background: swatch runs to 180 of a 118 wide COLOR THEME column"; "Roundness: row runs to 292 of a 249 wide
  SCOREBOARD STYLE column"); with no `MinWidth` it still reports that first. The `Descendants` walk, a `Describe`
  helper and the second geometry field on the record went with the rewrite. 0.52.17 — 197 Core + 47 Overlay + 242
  Controller, 0 warnings.

### 2026-11-28 — The colour column's second axis

- Measured the rows across widths on the real window: the two colour/style columns are equal stars, and a colour row
  is 120px label + 8 + hex box + 8 + 24px swatch, so the row's fixed parts are 160px whatever the window does. At 1000
  the column is 457 wide with a 297px hex box; the fixed parts only just fit at a column of 160 — a 440-wide window —
  where the hex box is 8px and unreadable, and below that the swatch and box run past the column's edge. The horizontal
  scrollbar is `Disabled`, so a swatch past the window could not be reached at all.
- Added `MinWidth="560"` to `LookWindow` with the reasoning beside the root element: each column is then 237 wide and
  the hex box 77. `LookWindowTests.EveryColourRowFitsTheWindowsWidthAtItsMinimum` resizes the real window to that
  minimum and checks every row's box, hex box and swatch against the colour column's own edge (not the window's — a
  grid paints an overflowing row over the spacer rather than clipping it) and the hex box against 60px, since a box
  squeezed to nothing fits and cannot be read.
- Mutation-proved, then reverted: without a `MinWidth` it fails with "the look window has no minimum width"; at 440 every
  row reports "hex box is only 8 wide"; at 300 "Home Background's swatch runs to 160 of a 98 wide column", hex box 0.
  A first draft of this check compared the rows against the window's content edge and passed at 300, where the row had
  already overflowed its column — the grid's lack of clipping made the window boundary the wrong line.
- Note on the verifying itself: the first mutation run reported passes from a `--no-build` run after a build had failed
  (`column` left over from a rename), so those results were void. The runs above were redone under `set -e`, each with a
  successful build first. 0.52.16 — 197 Core + 47 Overlay + 242 Controller, 0 warnings.

### 2026-11-28 — The reach check only keeps what can fail

- Reviewing it with fresh eyes: after scrolling a row to `min(top, ScrollableHeight)`, "its bottom is below the view"
  cannot happen for a row whose bottom is inside the panel — the scroll range is exactly `extent − viewport`, so the
  arithmetic guarantees the row lands on screen. It never fired in either mutation because it cannot, and it was blind
  to clipping besides: `TransformToAncestor` reports coordinates through a `ClipToBounds` parent, so a clipped row would
  have passed. Both the per-row loop and the scroll-to-the-end measurement are gone.
- What is left is what a mutation can move: every row's box inside the panel that scrolls it (a row past its end is one
  the operator cannot reach, the case the three headings could have caused), and the column still being inside a
  `ScrollViewer` at all. Proved, then reverted: a 500-tall window passes; the same window with
  `VerticalScrollBarVisibility="Disabled"` fails naming Away Accent onward, Centre Text at 536 down a 310-tall panel;
  and swapping the `ScrollViewer` for a plain `Border` fails with "the colour column is no longer inside a scroll viewer".
  That last mutation also caught the missing-scroller case being reported as "a 0 tall view … the window never laid
  out", which is why the panel problems are asserted before the viewport sanity check.
- `ReachMeasure` lost its `ColumnBottom` — only the message used it — and the per-row scroll loop took its verbosity with
  it. 0.52.15 — 197 Core + 47 Overlay + 241 Controller, 0 warnings.

### 2026-11-28 — Every colour row is on the window or a scroll away

- The three group headings were added above rows that were already near the bottom of the look window, and nothing
  checked what the added height did to the centre pair. `LookWindowTests.EveryColourRowIsInsideTheWindowOrReachableByScrolling`
  now does: each of the eleven rows and three headings is brought to the top of the scroll viewer's view in turn, and
  fails either if the row cannot be shown there or if the column ends past the panel's extent, which is a column cut
  off rather than scrolled.
- Measured at the shipped 760-tall window: the column ends at 536 in a 544-tall panel, seen through a 570-tall view —
  it fits with room to spare, so the centre pair was not pushed out. Both paths were still proved by mutation, then
  reverted: a 500-tall window passes, the rows scrolling into view as an operator would reach them; the same window
  with `VerticalScrollBarVisibility` set to `Disabled` fails with "Away Accent ends 331 down a 310 tall panel; …;
  Centre Text ends 536 down a 310 tall panel".
- The two window facts share one `InWindow` helper for building, showing and closing the window, so the reach check
  does not carry a second copy of that setup. 0.52.14 — 197 Core + 47 Overlay + 241 Controller, 0 warnings.

### 2026-11-28 — One description of the colour column, and one place that proves its order

- Reviewing the last change: `LookScreenTests.EachSidesColoursSitTogetherOnTheLookWindow` read the labels' positions
  back out of the markup to assert their order, which `LookWindowTests` now proves on the drawn window. The weaker one
  is gone — it would have passed while the window laid the column out wrongly, which is the failure the window test
  exists for. What `LookScreenTests` still holds is what the window test cannot see: every theming label lives on this
  screen and none is back on Match Setup, the heading has exactly one definition, and the window is handed the setup
  screen's own view model.
- The colour labels were copied three times across the two test classes. They are one `LookColumn` description now —
  the section heading, then each group's heading and its rows — from which `LookScreenTests` takes every label and
  `LookWindowTests` takes the column in drawn order.
- The converter move was wider than the test needed, and that is the honest reading of it: only
  `HexColorToBrushConverter` is on the LOOK window. `BoolToVisibilityConverter` and `InverseBooleanToVisibilityConverter`
  had to be in `Themes/Default.xaml` already (the dictionary's own templates use the first), so the `App.xaml` copies
  removed were duplicates that had been there all along. `BoolToButtonStyleConverter` and `DataUriToImageSourceConverter`
  are `MainWindow`'s and nothing in the theme or the new test uses them. They stay with the rest anyway: the alternative
  is the same key declared in two dictionaries — the duplication just removed — or a split rule where a converter's home
  depends on which window a test happens to show today. One rule holds instead: the app's resources are the theme
  dictionary, and `App.xaml` only merges it. 0.52.13 — 197 Core + 47 Overlay + 240 Controller, 0 warnings.

### 2026-11-28 — The look screen's colours are checked on the real window

- `LookWindowTests` builds `LookWindow` on the shared WPF thread against the app's theme, shows it at (-20000, -20000)
  so its tree lays out, and reads the colour column back off the visual tree: the fourteen labels in the order the
  window draws them, both group seams measured at 50px against a 44px row pitch, and the headings at 11px semibold
  under a 12px COLOR THEME. Measuring by each label's own row box rather than by the text — a heading's 11px line is
  shorter than a row's 14px one — is what makes a seam comparable with a row pitch at all.
- Mutation-proved, then reverted (files `cmp`-checked): taking the Away Light row's bottom margin away fails with "one
  seam is 50 and the other is 42 apart"; swapping two HOME labels fails the order assertion while every label is still
  present; and styling COLOR THEME as a sub-group fails both the one-definition count and the 12px check.
- The window could not be built on the test thread at all until this: `HexColorToBrushConverter` was declared in
  `App.xaml` alone, which `WpfTestThread` never merges. The app's five converters now live in `Themes/Default.xaml` with
  the rest of the look — two of them were already declared there as duplicates of the `App.xaml` lines — and `App.xaml`
  merges that dictionary and nothing else, so a window built on its own resolves what the app resolves.
- The three group headings had their markup written three times; it is one `DataTemplate` (`ColourGroupHeadingTemplate`)
  now, and each group is a `ContentControl` handed its name, the way the setup table's two complex cells are done. The
  template's own DataContext is the name, so its TextBlock needs nothing but a bare binding. 0.52.12 — 197 Core + 47
  Overlay + 241 Controller, 0 warnings.

### 2026-11-28 — The colour groups read as groups, and the rows are audited

- Reviewed the script-rewritten colour column row by row: ten rows and ten labels, each label's hex box, swatch and
  `PickColorCommand` parameter naming that same colour, every binding appearing twice as it should (the box and the
  swatch), the column's closing tag in place, the right-hand column untouched, and no debris from the rewrite (no
  doubled `{{StaticResource}}`, no leftover marker text). One real defect: the last row of a group was the only one
  without the 8px under it, so the HOME block sat 22px clear of AWAY and the AWAY block 14px clear of CENTRE BAND.
  Every row carries the same margin now and the group gaps come from one place, the heading's own.
- HOME / AWAY / CENTRE BAND were set in `LabelTextBlockStyle`, the same 12px grey as COLOR THEME and SCOREBOARD
  STYLE, so the column read as four sections on the left and one on the right. They are sub-groups now: a new
  `SubGroupLabelTextBlockStyle` (11px, semibold, based on the section label) with a hairline running from the heading
  out to the column's edge, which is the shape a group of fields under a heading already has elsewhere on the screen.
- `LookScreenTests` pins the hierarchy: COLOR THEME still carries the section style, and each of the three group
  headings carries the sub-group one. Mutation-proved, then reverted: setting HOME back to `LabelTextBlockStyle` fails
  with "HOME is not set as a sub-group heading". 0.52.11 — 197 Core + 47 Overlay + 239 Controller, 0 warnings.

### 2026-11-28 — The look screen's colours are grouped by side

- The COLOR THEME block listed the two sides' colours as Home/Away pairs in turn — background, accent, text — with the
  centre band between and the two lights at the bottom, so a venue matching one side to a brand sheet skipped a row
  every time and one side's light sat five rows from its background. It is now three blocks under their own headings:
  HOME's four (background, accent, text, light), then AWAY's four, then **CENTRE BAND**'s pair, which belongs to
  neither half. Nothing moved between the columns and no binding changed — only the order of the same rows, plus a
  14px gap under each heading.
- `LookScreenTests` pins the order, not just the labels: the ten colour labels are read back out of `LookWindow.xaml`
  by position, so a row that drifts back into the other side's block fails with the order it found. Mutation-proved,
  then reverted: putting Away Background above Home Light fails with "the LOOK window's colours are grouped like this:
  Home Background, Home Accent, Home Text, Away Background, …". 0.52.10 — 197 Core + 47 Overlay + 238 Controller, 0
  warnings.

### 2026-11-28 — The deleted player's artwork goes with them

- The Delete behind the picker had a second consequence nobody was pinning: the save that follows `ForgetSavedPlayer`
  runs `PlayerRosterStore.Save` against the shortened roster, so the forgotten player's `icons/roster-<id>` file is
  pruned on the same write. `SavedPlayerDeleteTests` now seeds both roster entries with artwork, deletes one through
  `ForgetSavedPlayerCommand`, and checks the folder holds only the surviving player's file — then reads it back through
  a second store, the way the next launch would, so the surviving icon is proven intact and not merely un-deleted.
- Mutation-proved, then reverted: commenting out the roster write in `ForgetSavedPlayer` leaves both files behind and
  fails the folder check; deleting every `roster-*` file in `Save` rather than only the orphans takes the other player's
  artwork with it and fails the read-back. 0.52.9 — 197 Core + 47 Overlay + 237 Controller, 0 warnings.

### 2026-11-28 — The roster Delete behind the picker is covered

- `SavedPlayerDeleteTests` drives the Delete the shared picker cell carries: `ForgetSavedPlayer` drops the picked entry
  from the list and from `roster.json` (read back through a second store, so it is the file the next launch sees rather
  than the list on screen), the rebuild that follows clears both sides' selections without touching what they filled —
  name, team, Race-To and end-cap icon stay on the sides and on the board, and nothing is saved again — and a press
  with nothing picked leaves the roster, the list and the other side's pick alone, which is what the button's null
  parameter means when no entry is chosen. The artwork that entry owned is pinned separately: the roster save prunes
  the deleted player's icon file while the other player's file stays and still loads.
- Mutation-proved, then reverted: emptying the rebuild's assignment fails the pick-cleared fact; dropping the roster
  write fails the file check; rebuilding the list even when nothing was picked fails the null-parameter fact. 0.52.8 —
  197 Core + 47 Overlay + 236 Controller, 0 warnings.

### 2026-11-28 — The icon conversions say their reason once

- Reviewing the previous change: `FlagIconFile.Mime` was public while only its own class read it (the test pins the
  literal, which is the contract), and why an unnameable file is refused — the profile keeps only `image/*`, so an
  `application/octet-stream` icon draws all evening and is gone after the next launch — was said in three places inside
  `EndCapIconFile` and once more in its test. It is said once now, at the refusal it explains, with `MimeFor` and the
  test commenting on what they do rather than repeating the reasoning. No behaviour changed: the two classes are one
  conversion each — the file the operator picked, and the flag the bundle shipped — and that split stays.
- `UAT.md` SET-2 gains the refused-file step: a `.webp` typed into **Choose Icon...** raises **Icon not used**, and
  dismissing it leaves the circle as it was, because a refused file is never written to the side. 0.52.7 — 197 Core +
  47 Overlay + 233 Controller, 0 warnings.

### 2026-11-28 — An unnameable icon file is refused, and the flag route is testable too

- `EndCapIconFile` carried any extension it did not recognise as `application/octet-stream`, and the profile reads icons
  back through `EndCapIconData`, which keeps only `image/*`: that icon drew all evening and was gone after the next
  launch. It is refused at the pick now — "That file cannot be used: choose a PNG, JPEG, GIF or BMP image." — and the
  message box is titled "Icon not used" rather than "Icon too large", since size is no longer the only reason.
- `PickFlag`'s bundled-SVG route came out of the picker the same way `PickIcon`'s file route did: `FlagIconFile.FromBundle`
  takes the flag's `pack://` URI and a resource loader (the app hands it `Application.GetResourceStream`, a test a
  dictionary of streams), builds the `image/svg+xml` data URI through `EndCapIconData.ToDataUri`, and still throws when
  the bundle has no such resource — a packaging bug, which must not look like a pick that worked. The view model keeps
  the picker, the real loader and the assignment.
- `EndCapIconFileTests` pins the refusal in place of the old lossy fallback; `FlagIconFileTests` pins that the picked
  flag's own URI is the resource read, that its bytes come back through `EndCapIconData.TryParse` as `image/svg+xml`,
  and that a missing resource names the file it could not find.
- Mutation-proved, then reverted: the unknown arm back to `image/png` fails the refusal; the flag's mime changed to
  `image/png` fails the read-back; the missing-resource throw replaced by an empty stream fails that fact. 0.52.6 — 197
  Core + 47 Overlay + 233 Controller, 0 warnings.

### 2026-11-28 — The icon file's rule is out of the dialog

- `PickIcon` held the whole rule inline — read the bytes, refuse over 1.5 MB, map the extension to a mime type, build
  the data URI — behind an `OpenFileDialog`, so none of it could be run without clicking through a dialog. It is
  `ViewModels/EndCapIconFile` now: `TryCreate(fileName, bytes, out refusal)` answers the data URI or the reason, using
  the `EndCapIconData.ToDataUri` the rest of the app already parses icons back through rather than a second copy of the
  `data:…;base64,` format. The view model keeps only what needs a window — the dialog, the message box, and setting the
  side's icon.
- `EndCapIconFileTests` covers it: each extension the picker's filter offers in either case, with every accepted uri
  read back through `EndCapIconData.TryParse` (so a type that would be dropped by the next launch fails here), a file
  of exactly 1,500,000 bytes accepted and one byte more refused with the operator's message, and an extension none of
  them names carried as `application/octet-stream` — which is what the filter normally prevents, and is why that arm is
  pinned rather than assumed.
- Mutation-proved, then reverted: the cap made `>=` fails the 1,500,000-byte case; dropping `ToLowerInvariant()` fails
  `LOGO.PNG`; dropping `.jpeg` from the JPEG arm fails that row. 0.52.5 — 197 Core + 47 Overlay + 231 Controller, 0
  warnings.

### 2026-11-28 — The side's own fields are covered by tests

- `PlayerViewModel` had no tests of its own, so the two behaviours the shared cells now put their weight on — picking a
  saved player, and clearing the end-cap icon — were only ever checked by hand through the window. `PlayerViewModelTests`
  drives the side directly: a pick fills name, team, Race-To and the icon the roster remembers and writes the whole side
  to `GameManager` once rather than once per field; the icon that reaches the side is the one that reaches the board;
  `ClearIcon` takes it out of both the side and the state and leaves the other side alone; clearing the picker's
  selection is not an edit at all (the list rebuild in `RefreshSavedPlayers` clears both sides' selections, which must
  not refill or rewrite them); and a side restored from the saved profile seeds its fields without writing them back,
  because those values came out of `GameManager` in the first place.
- Mutation-proved, then reverted: letting every field push on its own turns the pick's one write into five; an emptied
  `ClearIcon` leaves the icon on the board; a push before the pick's null check makes a cleared picker an edit; and
  dropping the restore suppression writes a restored side back over state — 0 writes becomes 4.
- `UAT.md` gains SET-2, the hand check for the shared cells: each picker filling its own side only, one roster in both
  lists with each side keeping its pick, Delete removing the entry from both lists, and Choose Icon / Clear touching one
  circle each. 0.52.4 — 197 Core + 47 Overlay + 223 Controller, 0 warnings.

### 2026-11-28 — The player table's shared cells are written once, and Tab follows the row

- The grouped table still spelled out both sides' pickers and both sides' end-cap editors, so the roster picker
  (combo and its Delete), the icon and the three icon buttons each existed twice — identical but for `HomePlayer.` or
  `AwayPlayer.` and a per-side command name. They are two `DataTemplate`s in the window's resources now,
  `SavedPlayerCellTemplate` and `EndCapCellTemplate`, and the table hands each the side it shows
  (`Content="{Binding HomePlayer}"`), so a change to one side's cell is a change to both and the pair cannot drift
  apart. The roster list and its Delete come off the window's view model (`RelativeSource AncestorType=Window`) —
  the roster belongs to the screen — while the pick itself comes off the side.
- The end-cap icon's three commands moved to `PlayerViewModel` (`PickIcon`, `PickFlag`, `ClearIcon`), where the icon
  itself already lived: a cell bound to a side cannot ask the screen which side it is. That deleted `GameViewModel`'s
  six per-side commands (`PickHomeIcon` … `ClearAwayIcon`) and both static picker helpers, and the players are
  constructed with the window they belong to so `PickFlag` can still own its dialog. `System.IO` and `Microsoft.Win32`
  left with them.
- The five row labels each repeated `VerticalAlignment="Center"`, `ValueTextBlockStyle` and the 10px bottom margin;
  they are one `SetupFieldLabelStyle` now, and only the End-Cap row's top-aligned label overrides it.
- The tab order was already right and is pinned now. WPF walks Tab in declaration order, the table declares HOME's
  cell then AWAY's, and the rows are declared in field order — so Tab crosses each row and runs down the form the way
  the eye does, rather than taking one whole side before the other. `SetupTableTests` reads the table out of
  `MainWindow.xaml` and asserts that sequence (headings first, then Saved Player, Team Name, Player Name, Race To,
  End-Cap Icon) and that each shared cell is one template taken twice with one copy of its markup.
- Mutation-proved, then reverted: the end-cap row declared AWAY first fails the sequence at `(5,4), (5,2)`; a second
  `Content="Choose Icon..."` fails 1 vs 2; a third end-cap cell fails its template count 2 vs 3. 0.52.3 — 197 Core +
  47 Overlay + 219 Controller, 0 warnings.

### 2026-11-28 — HOME and AWAY are one table, not two forms

- The two players' fields were two stacks side by side, which wrote every label twice and made "is my Player Name
  longer than theirs" a comparison between two places on screen. They are one grid now: a row per field — Saved Player,
  Team Name, Player Name, Race To, End-Cap Icon — with a HOME field under the HOME heading and an AWAY field beside it,
  so the label is written once and the pair is read across the row.
- The pair of columns is 300px with the 24px gap between them and a 110px field-name margin, all fixed like the rest of
  the form, so the table keeps its shape at any window size. The away Race To keeps its `IsSplitRaceTo` rule — disabled
  in Single mode, its number kept for the next Split match — and the end-cap rows keep their own icon and three buttons
  per side.
- Read off the running window through UI Automation, which reports screen coordinates (1200×780 logical at 125% DPI, the
  window's own left edge 210 device px): HOME's and AWAY's name boxes 375 device px = 300 logical, at 405.6 and 729.6
  from the window's edge — 324 apart, which is 300 plus the 24px gap — with the Race To boxes the same 70 at the same
  two left edges, the Saved Player pickers 235 each (300 less Delete and its 8px), and the block ending about 170
  logical px short of the right edge, so nothing is clipped by the disabled horizontal scrollbar.
- `UAT.md` SET-1 now says what to look for: one label per row, HOME's and AWAY's fields beside it. 0.52.2 — 197 Core +
  47 Overlay + 217 Controller, 0 warnings.

### 2026-11-28 — The setup form keeps its shape

- With the theming blocks gone, the setup screen's columns were still a `*` and a `2*` with every field stretching to
  fill them: the Game and Race-To combos were ~373 logical px wide at the default window and wider again when maximised,
  the two players' name boxes ~377, and the shot-clock numbers sat at the far edge of a row whose label was two short
  words — half a screen from the label they belong to.
- The content is two blocks each as wide as what is in it now, dug into the left edge under MATCH SETUP: the match's
  three choices (220px combos, and its numbers in a 140px label column plus the 8px gap), and the two players as two
  fixed 320px forms 32px apart. Nothing is proportional any more, so a maximised window gains empty space on the right
  rather than six different widths for the same form, and the match's column, HOME's and AWAY's all start on the same
  left edge.
- Read off the running window through UI Automation, without touching it (1200×780 logical at 125% DPI): both combos
  275 device px = 220 logical, both players' team and name boxes 400 = 320, every number box (Race To, Shot length,
  Extension) 88 = 70 with its left edge 148 logical from the row's start, and the two player columns 455 and 807 — 352
  apart, which is 320 plus the 32px gap. Under the old `*`/`2*` the same fields were the ~373 and ~377 the columns
  happened to be.
- `UAT.md` gains SET-1, the hand check for the shape at two window sizes. 0.52.1 — 197 Core + 47 Overlay + 217
  Controller, 0 warnings.

### 2026-11-28 — The bar's look moves to a screen of its own

- Match Setup carried all of it: nine colour rows, two light rows and eight style controls, in the two of its three
  columns that were not the players. They are one button's screen now — **LOOK**, beside the MATCH SETUP title — holding
  the whole COLOR THEME block and the whole SCOREBOARD STYLE block unchanged, and setup is left with the game, the
  Race-To mode, both shot-clock lengths, the players and the presets. The middle column went with them, so the players
  take the width the style column had.
- `LookWindow` is a dialog over setup that binds the *setup screen's* `GameViewModel` (`DataContext = this`), not a copy
  of the settings. That keeps the rule both screens already lived by: a colour goes through `GameManager` as it is
  chosen, so the overlay is showing it while the swatch is under the cursor, and there is nothing to accept — which is
  why the screen has no OK button, and why closing it loses nothing. `GameViewModel.ShowLook` is the command.
- `LookScreenTests` pins the arrangement: every theming label on the new window and none back on `MainWindow.xaml` (the
  point of the move, on a screen small enough that a stray control would otherwise only be noticed when setup stopped
  fitting), `Content="LOOK"` and its command binding on setup, and the window handed `this` rather than a second view
  model. Mutation-proved, then reverted: `Home Light` renamed to `Home Lamp` fails "the LOOK window no longer offers:
  Home Light"; a `Text="Light Angle"` block back on Match Setup fails "Match Setup carries theming controls again:
  Light Angle"; `DataContext = _owner` fails the view-model fact. All three green again after the revert.
- `tools/verify-live.ps1` follows the sliders: `Set-StyleSlider` searches every window of the process rather than the
  first one (the dialog is as often a child of the Controller in the UIA tree as a sibling of it), `Open-LookWindow`
  opens the screen the way the operator does — focus, then space, because UIA's Invoke does not run the command of a
  button that opens a modal dialog — and `Close-AppWindow` shuts it with WM_CLOSE. `rim-look` opens it before the first
  slider and closes it after the last, and stayed green: all four scales and leans read as before, with "LOOK opens on
  the setup screen" and "the LOOK window closes again" in the log.
- `UAT.md` gains OL-0 (the screen, and that the overlay follows a colour while the window is open) and the theming
  scenarios now start from it. 0.52.0 — 197 Core + 47 Overlay + 217 Controller, 0 warnings.

### 2026-11-28 — The rim is one hairline in the two lights mixed

- The two-layer rim changed colour at `50%` of the bar, which is a position a bar does not have: the halves are laid out
  `flex: 1 1 auto` from a 220px minimum, so uneven names give one side more of the width and the band — the seam —
  slides off the middle. Colours changed over whichever part of the band happened to straddle the centre.
- Measuring the band's centre would have been one way to follow the seam. The geometry says there is no seam to follow:
  home's fill ends at the band's left edge and away's begins at its right, so the fills never meet, and the bar between
  them belongs to neither half. So the rim is one layer and one colour again — `.pill::after` with `--rim`, no clip —
  and that colour is the two lights mixed (`rimLight`, the mean of the two channels, in `applyTheme`): white while both
  are white, which is the bar exactly as it shipped; the shared colour when a venue tints both halves; neither half's
  colour when the two differ. The fills keep a light each, and each stops where its fill does.
- Read from the page's pixels at 100%, depth 50. White/white is unchanged: hairline `(64,64,64)` on both sides of the
  middle, lit ends `(68,77,92)` and `(67,76,91)`. Home `#ffb066` with away `#66b0ff` mixes to `(178,176,178)` over black,
  and the hairline reads `(45,44,45)` at both sides of the middle *and* at every column of the band (305..473, its centre
  389 against the bar's 390) — the same number across the whole width where the split used to be. Being one translucent
  colour it composites, rather than changes, over what it sits on: `(98,93,96)` over the home fill's lit stop
  `(68,64,67)` and `(45,203,236)` over the shooter's cyan ring, both 0.25 of the mix plus 0.75 of the pixel beneath.
- Mutation-proved, then reverted: taking one half's light instead of the mix fails the colour guard
  (`Math.round((lightHome.r + lightAway.r) / 2)`), and a `.pill::before` block fails the one-layer guard. Both green again
  after the revert. 0.51.2 — 197 Core + 47 Overlay + 215 Controller, 0 warnings.

### 2026-11-28 — Each half's light has its own colour

- The light's colour was one setting for the bar; it is a pair now — `ColorTheme.HomeLight`/`AwayLight`, both `#ffffff`,
  "Home Light"/"Away Light" in the setup screen's colour block — because a venue can light the two players differently.
  The direction and the depth stay single, those being one light across the bar.
- The fills were the easy half: `lighter(colors.homeBackground, 36 * depth, lightHome)` and the same for away. The rim was
  not — it is one hairline along the whole bar and a `box-shadow` carries one colour — so it is two layers now,
  `.pill::after` and `.pill::before`, each with its own half's shadow list, each cut with the seam's own slant about the
  bar's middle (`clip-path: polygon(0 0, calc(50% - var(--seam)) 0, calc(50% + var(--seam)) 100%, 0 100%)` and its
  mirror). The clips meet exactly, so a pixel they halve reads as the blend of the two lights rather than a brighter
  overlap.
- Read from the page's pixels at 100%, upright, depth 50. White on both sides is unchanged: the rim is `(64,64,64)` on
  both sides of the seam, and the fills' lit ends `(68,77,92)` and `(67,76,91)`. With home `#ffb066` and away `#66b0ff`
  the rim reads `(64,44,26)` left of the seam and `(26,44,64)` right of it — 0.25 of each light over black, each on its
  own side — and the lit ends warm and cool to `(68,64,67)` and `(42,64,91)`, with no fill moving anywhere but its lit
  end.
- And the hand-over follows the seam: a sweep of the top row from x=348 to x=408 is 42 home columns then 19 away at 0°,
  the change at x=390 (the bar's middle), and 33 then 28 at 12° — the change at x=381, which is 389.5 less half the bar's
  height times tan 12° (8.9), the seam's own crossing.
- 0.51.1 — the same feature, corrected before it shipped: one colour became a pair. 197 Core + 47 Overlay + 215
  Controller, 0 warnings.

### 2026-11-28 — The bar's light can be a colour of its own

- The fills' light end was a neutral lift: `shade(bg, 36 * depth)` added the same amount to each channel, so every half
  was lit by white whatever the theme. `ColorTheme.LightColor` (`#ffffff` by default) is that light as a colour, and the
  page adds it channel by channel (`lighter(bg, 36 * depth, light)`): white adds the same amount to all three, which is
  the arithmetic the hardcoded shade did, so an untouched theme draws exactly the bar it drew before. The dark end stays
  a neutral `shade(bg, -44 * depth)`, being the absence of light rather than a tint of it.
- The 1px rim takes that same colour, because the rim *is* this light. `--rim` was a hardcoded `rgba(255,255,255,…)`, so
  an amber-lit fill under a white hairline would have been the two-lights bug the angle work fixed, in colour.
- One colour for both halves rather than a pair per side: the angle and the depth are already one light across the bar.
- Read from the page's pixels at 100%, upright, depth 50. With white the rim over the black band is `(64,64,64)` — its
  whole 0.25 — and the home fill's lit end `(68,77,92)`; with `#ffb066` the rim is `(64,44,26)`, which is 0.25 of that
  light over black exactly, the lit end warms to `(68,64,67)` (red unmoved, green and blue scaled by the light's own
  channels), and the ramp's middle stays the fill's colour.
- Field: "Bar Light" in the setup screen's colour block, with the same hex box, swatch and dialog as its neighbours. It
  travels as `colors.lightColor` and is saved with the theme through `ColorTheme.Copy`, so `settings.json` and setup
  presets carry it without either file learning about it. `UAT.md` OL-7.
- Tests: the theme's default and its copy, the view model's field reaching state without disturbing a half's fill, the
  settings round trip, the payload, and the page's use of it at both the ramp's light end and the rim. 0.51.0; 197 Core
  + 47 Overlay + 215 Controller, 0 warnings.

### 2026-11-28 — The rim check tells the ring from a fill by the accent it already has

- The exemption added with the corner fix guessed the ring from a hue (`B > 150`, `G > 120`, `R < 120`), which is this
  theme's cyan and no other: an operator whose accent is orange would have been back to the -9/-17 lift at the ring's
  stroke, and a fill of that cyan would have been exempted instead. The ring's border is
  `var(--accent-home)`/`var(--accent-away)`, and `applyTheme` sets those from `colors.homeAccent`/`colors.awayAccent`,
  so the probe now takes the payload's own accent for the shooting side and compares the two deep pixels against it
  (`Test-Colour`, 24 of 255 either way) — no hue guessed, and any theme's accent reads the same.
- The count of exempt columns is no longer asserted. It was there for two things: the lift already fails on any column
  that lost its rim, which is the first, and the second — that the count witnesses the corner — turned out to be false:
  with the rounding put back on both sides it reads 4, so the scenario passes either way. The count stays in the printed
  line (`6 of them under the ring`), and a bar whose ring covered every column still throws rather than pass empty.
- Re-ran green: exempt 6 upright, 7 at 200%, 4 leaning; band 64/64/32/64 and weakest lift 28/23/32/27. Mutation-proved,
  then reverted: `.pill::after` capped to `inset: 0 40%` fails with "weakest lift 0 of 255" at x=340 while the same six
  columns are exempt, so the fill columns are still judged.
- No version bump — the app's code and pages are unchanged; this is the live-check script and the docs.

### 2026-11-28 — The shooter's ring stops square where a cap is the end of the bar

- With an end cap showing, the shooting half's glow bowed away from the fill instead of holding its edge. Each side
  carried the bar's own rounding — `calc(42px * var(--end-scale, 1)) 0 0 calc(...)` on `.side-home`, mirrored on
  `.side-away` — but with a cap on the end the side stops at the cap's straight side 34px inside the bar, not at the
  bar's end. The ring (`.side.active::before`) curves to `border-radius: inherit`, so it drew that 42px corner there.
  Read from the page's pixels at 100%, upright, caps `Dot`: the accent's top row held the bar's top edge (row 28, one
  device pixel per CSS pixel) along the half and then climbed to 35-37 by x=676, while the bar's own edge there was at
  ~29 — the stroke 6-8px inside the bar, with the cap's black between them and the ring.
- The corners now live on `.caps-hidden .side-home` / `.caps-hidden .side-away`, the page's own cap switch, and the
  plain rules are `border-radius: 0`. With the caps hidden the half does reach the bar's end, so that is the one case
  that rounds (and it still takes `--end-scale`, so a lean squares it). Re-read after the change: caps `Dot`, the accent
  holds row 28 to x=694 — the cap's inner edge of a bar ending at 728 — and stops square; caps `Hidden` is unchanged
  (28 → 43 near the end, then gone, following the capsule). Both sides' computed radii read 0 at caps `Dot` and 0/42
  with them hidden; the 12° lean already read 0 and still does. `UAT.md` OL-3 has the step and the numbers.
- Guard: `TheShootersRingIsSquareWhereTheCapIsTheEndOfTheBar` — the plain side rules carry `border-radius: 0`, the
  `calc(42px * var(--end-scale, 1))` end shape exists only under `.caps-hidden`, and that class is the page's cap
  switch. Mutation-proved, then reverted: putting the radius back on `.side-home` alone fails it, which is the state
  the pixel read above came from.
- `rim-look` failed on the new corner: the ring's 3px stroke now reaches the bar's top row at the cap's edge, so the
  three columns there have the accent under the rim instead of a fill, and their lift read -9 to -17 (25% white over a
  saturated accent is not the lift a dark fill gives, and the darkest row below is the accent). `Get-RimColumn` marks a
  column whose rows 10 and 14 below the top edge are both the accent — deep enough that the ring's 3px band, which runs
  the length of the half, is not mistaken for the stroke — and `Show-Rim` leaves those columns out of the lift, counts
  them, and reports the count (6 upright, 3 at 50%, 7 at 200%, 5 leaning). Mutation-proved, then reverted: `.pill::after`
  capped to `inset: 0 40%` still fails — "weakest lift 0 of 255" at x=340, a fill column — so the exemption does not
  blind the check to a missing rim.
- The scenario no longer distinguishes the two corners: with the rounding put back on both sides, `rim-look` passes
  (4 columns exempt, weakest lift 28), because a bowed ring still puts a stroke or two under the rim on its way round.
  The corner is pinned by the sheet guard above, which does fail on that mutation. The assertion that replaced the old
  accidental failure says only what it measures: the ring lies under the rim at 1-10 columns, so the exemption is not
  dead code and a mis-identified accent cannot leave the reading vacuous.
- 0.50.5. 196 Core + 46 Overlay + 214 Controller, 0 warnings; `rim-look` green (all five scenarios last ran green
  together). Checked in headless Edge (Chromium); OBS's CEF was not exercised.

### 2026-11-28 — Every column of the rim, and the band named where it is read

- `rim-look` sampled five fixed fractions of the bar, so a gap between two of them was invisible to it. It now reads
  every column of the bar's flat top — 610 of 678 at 100%, 1210 of 1356 at 200% — the flat top being the columns whose
  own top edge is the bar's highest row, which leaves the rounded ends out by their own geometry rather than a fraction.
- The first all-column run failed on a column near the right end, and its pixels said why: the rim was there
  (`117,124,135` — the fill lightened a quarter toward white) but the shooter's ring started one row below it and was
  brighter, so comparing the rim with "the row three down" measured whichever surface happened to sit under the line.
  Each column is judged now against the darkest row a few rows further down — past the line at any scale and past the
  ring's 3px band — which is the colour the rim is actually drawn on. Weakest lift: 25 upright, 12 at 50%, 23 at 200%,
  25 leaning, against thresholds of 15/8/15; a missing line reads 0. The weakest column is reported with its x, since it
  is always one where the rim is over a cap's flag or the band's edge rather than a flat fill.
- The band is no longer assumed to be the 50% column. The middle column of the flat top is taken as it and then
  asserted: within 2 px of the bar's centre, and black beneath the rim. A setup screen with uneven halves now fails
  naming that, instead of reading a fill as the band and reporting a different number.
- Mutation-proved, then reverted: `.pill::after`'s `inset: 0` capped to `inset: 0 40%` — the band still reads 64, and
  the check fails on "the rim runs along every column of the bar … (weakest lift 0 of 255)" at x=341, just outside the
  capped layer.
- No version bump — nothing the app ships changed. 196 Core + 45 Overlay + 214 Controller, 0 warnings.

### 2026-11-28 — The rim check reads the whole bar, not one column

- `rim-look` read one column at the page's centre, so a rim that lived only over the band — the exact symptom of the
  inset-shadow bug the rim layer exists to fix — would have passed it. It now finds the bar's own span and reads five
  columns of that: 15% and 85% past the end caps, 30% and 70% over the fills, 50% over the band. The band column keeps
  the absolute thresholds, the other four are judged by the light their rim adds over the row below (weakest lift 46
  upright, 28 at 50%, 25 at 200%), and the 12° capture has to match every column read upright.
- Reading the edge and the rows as luminance rather than red was forced by the first widened run: the shooting half is
  ringed in the accent, this theme's ring is cyan, and its red is 0 — the ringed columns failed on a lift of -5 while
  the rim row there was the brightest in the column (179 against 76). Red over black reads the same either way, so the
  band's thresholds did not move.
- Mutation-proved, then reverted: `.pill::after`'s `inset: 0` capped to `inset: 0 40%` leaves the rim over the band
  alone — the band still reads 64, and the check fails on "the rim runs the whole bar … (weakest lift 2 of 255)".
- `-Scenario all` ran end to end in one pass for the first time with all five: port-change, crash-resume, banner-retry,
  leftover, then rim-look, whose readings are unchanged by the four before it.
- No version bump — nothing the app ships changed. 196 Core + 45 Overlay + 214 Controller, 0 warnings.

### 2026-11-28 — The rim check says what it is measuring

- `rim-look` had four ways of doing one thing and two layers watching each other: the page was `Page.enable`d and
  brought to the front although nothing reads page events or needs the tab in front, `Invoke-Cdp` carried a 30 s
  deadline on top of the 15 s one in `Receive-CdpFrame`, `Get-RimProfile` returned a `Height` nobody used and a `Rim`
  that was `Rows[0]` under a second name, `Get-BarWidth` took a row count no caller passed, and the "move two sliders,
  wait for the payload" block was written out four times — now `Set-Style`. Both removals were re-checked live rather
  than assumed: with `Page.enable` and `bringToFront` gone the capture still comes back.
- It now asserts the two defaults its thresholds are arithmetic on — Light Angle 180°, where one edge carries the rim's
  whole 0.25 and so draws 64 of 255 over black, and a black centre band, which is what the rim is read over — so a
  changed default fails naming that default instead of arriving as a strange pixel count.
- Mutation-proved, then reverted: `ScoreboardStyle.GradientAngleDegrees` 180 -> 135 fails "Light Angle is 180 degrees,
  so the top edge carries the rim's whole 0.25 (got 135)"; `ColorTheme.CenterBackground` `#000000` -> `#101010` fails
  "the centre band is black, so the row under the rim is the rim alone (got #101010)".
- No version bump — nothing the app ships changed. 196 Core + 45 Overlay + 214 Controller, 0 warnings; `rim-look` passes.

### 2026-11-28 — The rim's scale check is a script, not a session

- The rim had only ever been looked at at 100%, and a 1px line under a transform scale is exactly where it could thin
  out — but nothing about it is measurable from state: a transform never changes layout, so every number the overlay
  reports is identical whether the rim was painted or clipped away. `tools/verify-live.ps1 -Scenario rim-look` now
  rasterises the page and reads the rows down a column: 100% (top row 64/255 over the black band), 50% (32/255, one
  device row at one device pixel per CSS pixel), 200% in a source wide enough to hold the bar (64/255 over its 2 px),
  and 12° against 0° for equality of those rows.
- The capture is driven over the DevTools protocol on a throwaway Edge profile, because the CLI's `--screenshot` fires
  before the stream delivers the frame that carries the style — the pixels it gave were of the *default* scale, 678 px
  wide where 50% asks for 339 — and `--virtual-time-budget` never expires while that stream is open. Each capture waits
  on the page's own `--ui-scale` and `--skew`, and the bar's rendered width is asserted against the upright capture, so a
  stale draw fails loudly rather than being read as a rim.
- Mutation-proved, then reverted: the rim's `box-shadow` set to `none` — the scenario fails on "the rim is a bright line
  on the bar's top row (0 of 255)".
- Recorded as UAT `OL-6`, with the two limits found while doing it: the preview capture caps at 944 px, so the 200%
  board (1240 px) could only be read downscaled there, and a 604 px source caps even 100% to 89.7% by the bar's 620 px
  minimum.
- No version bump — nothing the app ships changed. 196 Core + 45 Overlay + 214 Controller, 0 warnings; `rim-look` passes.

### 2026-11-28 — One share of rim light, and it runs to the ends

- The rim's alphas were per edge (`0.25 × each weight`), and the weights sum above 1 off an axis, so a diagonal light
  came out brighter than a square-on one: 0.354 across two edges at 45° against 0.25 on one. The 0.25 is shared out now
  (`0.25 * weight / lit`), so the total is the same at every angle — 0.25 on one edge square on, 0.125 + 0.125 at 45°.
- Decided on the end caps: the rim keeps running over them. The bar is one capsule and the light falls on its edge, so a
  rim stopping at the caps would break exactly where that edge curves, and they are 34px of a 556px bar — the difference
  is a hairline on the black plate rather than a shape. Left as a documented decision, not a setting.
- Mutation-proved, then reverted: the normalisation dropped back to `0.25 * weight`.
- 0.50.3 -> 0.50.4. 196 Core + 45 Overlay + 214 Controller, 0 warnings. Checked live on the relaunched build: at 45° the
  page's `--rim` is two edges at 0.125 each (0.25 in all, where it was 0.354) and at 180° the single top edge at 0.25;
  magnified 6x at 180°, the rim runs along the cap's top edge and round its rounded end as one line with the fill's.

### 2026-11-28 — The bar's rim light turns with the fills

- The light was applied to the fills only. Light Angle turned the ramp while the bar's 1px rim highlight stayed hardcoded
  on the top edge, so at 0° or 90° the fills were lit from the side with a highlight still along the top — the bar lit
  from two directions at once.
- Worse, the rim was hidden where it mattered: it was an inset shadow on the pill, which paints *under* the pill's
  children, so the two halves' fill layers covered it and only the centre band's slice of it ever showed. It is a layer
  of its own now (`.pill::after`, `z-index: 2` over `.center`) and reads along the bar's real edge, over the fills.
- The page publishes `--rim` from the same angle, in the function that sets `--gradient-angle`: the edge or pair of edges
  the ramp's bright end faces, at the rim's 0.25 alpha shared in proportion on an off-axis angle — the top at 180°, the
  bottom at 0°, the left at 90°, the right at 270°, and the two nearest edges between those. One custom property holding
  a shadow list, so the pill's rule is `var(--rim, inset 0 1px 0 rgba(255,255,255,0.25))` and a page whose script never
  ran keeps the top highlight. The drop shadow is untouched: the bar standing off the page, not the light.
- Mutation-proved, then reverted: the rim hardcoded to the top edge, the page no longer publishing `--rim`, the right
  edge dropped from the list, the angle read but not used, the rim put back on the pill's own shadow, and the rim layer
  dropped below the band.
- 0.50.2 -> 0.50.3. 196 Core + 45 Overlay + 214 Controller, 0 warnings. Checked live on the relaunched Debug build by
  reading the page's own `--rim` through a sweep of the Light Angle slider: 180° gives `inset 0 1px 0` alone, 90°
  `inset 1px 0 0` alone, 0° `inset 0 -1px 0` alone, 270° `inset -1px 0 0` alone, and 45° the bottom and left edges at
  0.177 each. Magnified 7x, 90° shows the highlight along the bar's left end with none along the top, and 180° shows it
  along the top across the away fill. The angle was left at 180°, where it was.

### 2026-11-28 — One gradient rule at the seam, and less machinery around it

- Fresh eyes on the seam now that the fills, the ring, the line and the triangle all meet there. `flat-finish` was the
  one thing not earning its place: a class toggled by the page plus two rules restating each side's fill, when a depth of
  0 already collapses the three stops onto the side's own colour — `shade(colour, 0)` returns the colour unchanged. The
  finish now goes into the depth (`glossyFinish ? gradientDepthPercent : 0`), so one gradient rule draws both and the
  flag the sliders obey is the flag the fill obeys; the class and its two rules are gone.
- Two smaller duplications: each side's pair of corner radii is one `border-radius` shorthand in the outer-corners
  order, and the triangle's `border: 8px solid transparent` sits on the shared rule rather than on both side rules.
- Tried and put back: reading the seam line's 1.5px straddle as `translate(-50%, -50%)` with the turn, which looked
  like the same duplications going. It is not the same: with `left: 0` the box's *edge* lands on the seam, so the
  translate carried it a half-width into the band and left a 1.5px strip of band between the line and the fill's edge —
  a gap under the triangle at any angle. The margin is what straddles the seam; the pixel row through the seam said so
  (line, then band, then fill) after the 12° check stopped looking right.
- Left alone because each earns its place: the fill layer's overhang (a background cannot paint past its box, and the
  ring's bottom corner needs the reach to the seam), the ring's zero seam border (with that overhang it would otherwise
  show a 3px spur past the seam in the lower half), `--seam-pad` beside `--seam` (signed for the clips, unsigned for the
  reaches past a box either way), and `border-radius: inherit` on the ring (its outer corner follows the side's, or its
  inner edge would cross the pill's own curve).
- 0.50.1 -> 0.50.2. 196 Core + 45 Overlay + 214 Controller, 0 warnings. Checked live at 0° magnified 9x: the triangle
  sits flush on the upright line and reads as one shape with it, its base a stretch of the line, the tip pointing at the
  away name. Checked the flat finish on the relaunched build: unticked, each half still renders as its own solid colour
  with both gradient sliders greyed and their values kept.

### 2026-11-28 — The shooter's triangle merges with the glow line

- With the indicator on `Both` the 3px triangle stood 2px clear of the centre band, on a level base, while the seam line
  leans with the skew: at 12° the two parted company, widest at the base's ends, which read as a gap under the indicator.
- The pointer now turns with the line about the middle of its own base — the point where the two meet — so its base is a
  stretch of the line and the pair read as one shape. The margin that stood it clear is gone, so it meets the band's edge
  at 0° too, and the tip leans by the same angle while still pointing across at the shooting player's name.
- `transform-origin` is per side (`100% 50%` home, `0% 50%` away): the box is 0×0 with the triangle drawn by its
  borders, so each side's base centre is its own edge — pivoting about the middle instead would have been the tip.
- Mutation-proved, then reverted: the turn removed, the away pointer pivoting about its middle rather than its base, and
  the 2px margin put back.
- 0.50.0 -> 0.50.1. 196 Core + 45 Overlay + 214 Controller, 0 warnings. Checked live on the relaunched Debug build at
  12° with the away half shooting and with the home half stood in, and at 0°, magnified 8x: the triangle's base lay
  along the line both ways with the tip pointing at the right name, and upright it sat flush on the vertical line.

### 2026-11-28 — The centre band takes its own colours

- `ColorTheme` gains `CenterBackground` and `CenterText` for the band between the halves — the Race-To segment, which
  belongs to neither half. The defaults are the bar's own `#000000` and `#ffffff`, so an unstyled state renders as it
  always did and a profile saved before this change deserializes to the same pair.
- The band is painted by the pill (`.pill { background: var(--bg-center) }`) rather than by the centre's own box: the
  halves' fill layers reach the seams, so what is left of the pill is exactly the band, and its edges stay the fills'
  slants — a rectangle on the centre would have brought back the black wedge from the other side of the same seam. The
  label reads `--text-center`.
- Two fields on Match Setup, **Centre Background** and **Centre Text**, in the COLOR THEME group with the same hex box
  and swatch picker as the halves, routed through `PickColor` by those names.
- Mutation-proved, then reverted: the page setting a variable name nothing reads, the pill back to a hardcoded black,
  the label back to a hardcoded white, `ColorTheme.Copy()` dropping a field, and the view model leaving the centre
  background out of the theme it sends.
- 0.49.2 -> 0.50.0. 196 Core + 45 Overlay + 214 Controller, 0 warnings. Checked live on the relaunched Debug build: the
  two new boxes are the last pair in the colour group and read `#000000`/`#ffffff`; typing `#400000` and `#ffddaa` put
  both in the payload with both halves unchanged, and the page painted `--bg-center`/`--text-center` — the band dark red
  behind pale-yellow "RACE TO 3", and at 12° its edges were still the two fills' slants with no black wedge. The boxes
  were put back to the defaults afterwards, so the operator's saved theme is where it was.

### 2026-11-28 — The centre band leans with the seam

- The black band between the halves kept vertical edges while the fills leaned, so a wedge of it stuck out over each
  half — near the top on one side of the seam and near the bottom on the other. A `clip-path` could cut a fill back to
  the slant, but nothing paints a *background* outside the box it belongs to: the strip between the box's edge and the
  seam showed the bar's black however the polygon was written.
- Each half's fill is now a layer of its own (`::after`) that overhangs the seam side by `--seam-pad` and is clipped
  with the side, so it reaches the seam exactly — the centre band's edges are the two fills' slants, and the band is the
  parallelogram the rest of the bar already was. The side is a stacking context (`z-index: 0`) so that layer paints
  under the name and score rather than over them, and the flat finish's rule follows the fill to the layer.
- Mutation-proved, then reverted: the seam-side overhang removed, the layer's `z-index: -1` removed, a background put
  back on the side itself, and the flat-finish rule pointed back at the side instead of its fill layer.
- 0.49.1 -> 0.49.2. 195 Core + 44 Overlay + 213 Controller, 0 warnings. Checked live on the relaunched Debug build at
  12° and -12° through the real overlay page, magnified 5x on the seam: each fill runs to the seam the whole height, the
  band's edges lean with it in both directions, and no wedge of black is left between a half and the band. At 0° the
  bar is the capsule it was, ring closed and band edges vertical, so the layer costs nothing upright.

### 2026-11-28 — The seam line leans with the seam

- The glow's seam line was turning the wrong way. A positive `--seam` leans the seam from top left to bottom right,
  while CSS `rotate(+12deg)` turns a vertical line from top right to bottom left — its mirror. The 3px line therefore
  crossed the seam at mid height, and its top half slid underneath the away half's fill: the glow line the skew kept
  appearing to clip, even after the seam itself was cut rather than transformed.
- It turns against the angle now (`rotate(calc(-1 * var(--skew)))`), running the seam's whole length from the bar's top
  edge to its bottom edge and meeting the shooter's ring at both corners.
- The centre band also sits above both halves (`z-index: 1`). The line straddles their boundary, and the away half's
  fill — a later sibling — ate the half of the line on its side, so even a correctly turned line arrived at mid height
  as 1.5px. That also lets the shooter's triangle draw over the neighbouring fill rather than under it.
- The turn was wrong in the seam-line commit (0.48.2) itself and survived that session's check, which compared CSS
  values and screenshots at 12° and read the line as lying along the seam: the numbers agreed with each other, and a
  mirrored line only parts company with the fill near the ends of the seam.
- Mutation-proved, then reverted: the rotation back to `rotate(var(--skew))`, and the centre back to no `z-index`.
- 0.49.0 -> 0.49.1. 195 Core + 44 Overlay + 213 Controller, 0 warnings. Checked live on the relaunched Debug build at
  12°, -12° and 0°, with the seam magnified 5x in the real overlay page in Chromium: the line is a 3px band of even
  width from the bar's top edge to its bottom edge, parallel to the seam and joined to it at both corners, mirrored at
  -12°, and vertical at 0° with the ring still closing on the shooting half. The home-shooting frame was stood in on
  the live page — the setup screen's toggle route is a no-op here, and starting a match would rewrite the saved
  roster — and the line moved to the centre band's left edge, leaning the other way with that seam.

### 2026-11-28 — The glow's machinery pared back, and the side fills get their light

- A fresh-eyes review of the skew/glow rework. Four things were not pulling their weight and are gone: the `.band`
  wrapper (it only ever existed for a transform that no longer exists), the `skewed` class (every rule it gated was the
  zero-angle case of something that is now always true, so the upright bar was a second shape to keep in step), the
  duplicate soft-vignette rule for the two halves, and the separate "skew section" — the clips now sit on the side
  rules they shape. The ring layer and the seam line stay: they are what keeps the ring on the bar's end and closed
  along a slanted seam, and dropping them is what produced the cut corner in the first place.
- What replaced the class is `--end-scale`, set once per frame beside `--radius-scale`: the operator's roundness, or 0
  while a lean is set. Upright is now the zero-angle case — `--seam: 0px` makes both polygons the plain rectangle and
  the seam line vertical, exactly where the ring's missing border was.
- The gradients half of the styling idea, which the skew work never got to: `ScoreboardStyle.GradientAngleDegrees`
  (0-360, default 180) and `GradientDepthPercent` (0-100, default 50), clamped in `GameManager.SetScoreboardStyle` like
  the rest of the style and carried to the page as `gradientAngleDegrees`/`gradientDepthPercent`. Both side fills take
  one direction (`--gradient-angle`), because one light falls across the bar rather than each half being lit on its
  own; depth scales the two stops either side of each side's own colour, so 50 is the ±18/−22 the page hardcoded
  before, 0 a flat fill and 100 twice the ramp.
- Two sliders on Match Setup: Light Angle (15° steps) and Light Depth, greyed out with Glossy Finish off — that is what
  chooses a gradient over a flat fill — with their values kept, so ticking it back restores the light that was set. The
  dim-when-disabled slider style moved into `Themes/Default.xaml` now that three sliders share it.
- Mutation-proved, then reverted: the pill's radius back to `--radius-scale`, a side's clip removed, the ring's
  seam-side border put back, the seam line's rotation fixed at `0deg`, `.skewed` reintroduced on one rule, the gradient
  angle fixed at `180deg` in the CSS, the angle variable renamed, the gradient fields dropped from the mapper, the angle
  clamp narrowed to 0..100, `CanSetGradient` made always true, and each of the four depth-scaled stops hardcoded in
  turn. One guard was too weak to kill the last of those: it looked for `36 * depth` anywhere in the file, which the
  other half's copy satisfied, so it now asserts each stop and the kills were re-proven.
- 0.48.2 -> 0.49.0. 195 Core + 44 Overlay + 213 Controller, 0 warnings. Checked live on the relaunched Debug build
  through the real overlay page in Chromium: the new sliders appeared as the only 0-360 slider and the second 0-100 one
  (Light Angle and Light Depth, above Glossy Finish). At 90°/100% the payload carried both numbers and all four side
  stops moved (`#1a2332` to `#767f8e` at the light end, the dark end clamped at `#000000`), with both halves on that
  one direction; unticking Glossy Finish left both sliders `enabled=False` with 90 and 100 still in their fields and in
  state. Ticking it back and returning them to 180°/50% gave each side the ramp it had before the feature (`#485160`,
  `#1a2332` at 55%, `#000000`), and the screenshot matched the pre-feature bar. The upright and 12° bars were re-checked
  after the simplification: pill radius 42 upright and 0 leaning, badges 14 and clock 18 in both, the clips at
  `calc(100% ± 8.93px)` with the seam line turned 12° and the ring's seam-side border at 0. As before, the home half's
  frame was stood in on the live page, because starting a match here would rewrite the saved roster.

### 2026-11-28 — A lean cuts the seam, and the shooter's glow keeps the bar's shape

- The `Glow` shooter indicator was a 3px inset shadow on the side it marks, and the sides leaned with the band: the
  ring's outer end leaned across the bar's square end, so it came out cut open at one corner with a wedge of bar colour
  beside it.
- The skew no longer transforms the bands. Each half is clipped to the slanted seam, which keeps the bar's outer edges
  vertical — so the fills land on the bar's own square ends without the wedge the transform left in each outer corner,
  and the names and scores need no counter-skew, because nothing moves.
- The ring is a 3px layer inside each side, clipped with it: square at the bar's end, on the slant at the seam. Each
  half gives up its seam edge to a single 3px line the centre band draws across it, turned by the angle and hung on the
  edge that half meets it on.
- `--seam` — half the bar's height times tan of the angle — is computed once per frame in `scoreboard.js` and read by
  the clips, the ring and that line, so the three cannot disagree about where the seam falls.
- Two mistakes of my own, both found by looking rather than by a test: the ring's skew rules were written
  `.skewed .shooter-glow …`, a descendant selector for two classes on the same element, so they never matched; and the
  seam line was drawn on the centre band's left edge for both halves, putting the away half's line beside the half that
  was not shooting. Both have guards now, and both guards were mutation-proved.
- Mutation-proved, then reverted: the clip removed, the ring back to `border: 0`, the line's rotation fixed at `0deg`,
  the page's seam offset set to 0, the compound selector back to a descendant one, and the away line moved back to the
  left edge.
- 0.48.1 -> 0.48.2. 190 Core + 43 Overlay + 212 Controller, 0 warnings. Checked live on the relaunched Debug build at
  12° and -12° through the real overlay page in Chromium: both clips read `calc(100% ± 8.93px)`, the shooting half's
  ring had its seam-side border at 0 with its box reaching 8.93px past the side, and the line sat on `right: 0` for the
  away half and `left: 0` for the home half, turned 12°/-12°. The screenshots showed the ring closing on the shooting
  half with no cut corner and no wedge of bar colour in either outer corner. The home half's frame was stood in on the
  live page rather than sent by the app, because starting a match here would rewrite the saved roster.

### 2026-11-28 — A lean squares only the bar's own ends

- 0.48.0 squared the whole board with a lean, because it zeroed `CornerRoundness` in Core: the operator's value was
  thrown away, and the score badges, the end caps and the shot clock went square with the pill.
- The roundness is now kept in state through a lean. Only the bar is squared: `skewAngleDegrees` puts a `skewed`
  class on the board, which overrides the pill's radius and the two side corners that follow it, while everything
  else keeps drawing from `--radius-scale`.
- The Roundness slider is still taken away while a skew is set, and now dims to 0.35 opacity as it goes — the stock
  slider's disabled chrome is easy to miss on this dark theme — while keeping the value it had, so it reads 100 and
  the ends return to 100's rounding at zero.
- Mutation-proved, then reverted: Core zeroing the roundness again, `.skewed .pill` losing its override, the class
  never being put on, and the slider staying enabled.
- 0.48.0 -> 0.48.1. 190 Core + 42 Overlay + 212 Controller, 0 warnings. Checked live on the relaunched Debug build:
  driving the real Skew slider to 6° through UI Automation made the Roundness slider's `IsEnabled` false with its
  value still 100, and the overlay page then reported `--skew: 6deg`, a band matrix of `0.1051` (tan 6°), the centre
  label at `-0.1051`, `skewed` on the board, pill and side corners `0px`, tags and caps as before — badge 14px, cap
  17px, clock 18px, both caps `transform: none` — and a 620x84 pill, unchanged by the lean. Back at 0° the slider was
  enabled again and the ends returned to 42px without touching the roundness. The operator's saved profile ended at
  skew 0, roundness 100, where it started.

### 2026-11-28 — A skew turns the seam, and a skew has no round ends

- New **Skew** slider on Match Setup, -12° to +12° in whole degrees: the pill's three interior bands — both sides
  and the centre, wrapped in a new `.band` — lean together by `ScoreboardStyle.SkewAngleDegrees`, so the seam
  between the halves slants while the capsule outline and its two end caps stay upright. Names, scores and the
  centre label are counter-skewed, so only the shape leans. This is variant 2 of the throwaway `skew-lab.html`
  comparison, which was deleted once the variant was picked.
- Roundness and a lean are mutually exclusive shapes, so the rule lives in `GameManager.SetScoreboardStyle`: while
  the angle is non-zero the stored roundness is 0. That squares the ends through the same `--radius-scale` the rest
  of the board already used, and means a saved profile, a setup preset and the Controller's slider all agree with
  what is drawn. `GameViewModel.CanSetCornerRoundness` greys the Roundness slider out while the bar leans and drops
  the value with it, so the number on screen is the one being used.
- A lean paints nothing outside the pill's own box — `.pill` already clips it — so the 0.47.1 scale cap needed no
  change: a leaning bar measures and fits exactly as an upright one does.
- Mutation-proved, then reverted: Core keeping the roundness while skewed; the payload dropping the angle; the CSS
  leaning the bands with `skewY` instead of `skewX`; the page writing `0deg` instead of reading the angle; the
  slider staying enabled. Each failed the guard that covers it.
- 0.47.1 -> 0.48.0. 190 Core + 42 Overlay + 212 Controller, 0 warnings. Checked in Chromium against a copy of the
  assets the build now serves: at 12° the band's matrix is `0.2126` (tan 12°), the centre label and name blocks are
  `-0.2126`, both caps keep `transform: none` where they were, and the pill stays 678x84 with its radius going
  42px -> 0px. Not looked at: the Controller window, so the new Skew slider and the greyed-out Roundness slider are
  unchecked by eye — UAT OL-2 is the hand check for them.

### 2026-11-28 — A bigger overlay stays centred, and never past its source

- The Scale slider scaled the board from its top-left corner, so everything above 100% grew to the right and was
  cropped by the browser source: the left edge never moved, which reads as the overlay being left-aligned.
- The board now scales about its top centre, on a `.stack` wrapper that shrink-wraps it — the page itself is
  exactly as wide as the source, which is why the old comment pointed at the source rather than at the board.
- The requested scale is also capped at what the source can show, on both axes, recomputed per frame and on
  resize: a transform does not grow the page's layout, so an uncapped board is simply not drawn past the edge.
  50-200% is now a request rather than a guarantee — a source sized exactly to the board caps it at 100%.
- Mutation-proved, then reverted: the origin back to `top left`, and the cap removed (`Math.min(requestedScale,
  fit)` reduced to the plain request). Both are source guards in `OverlayHttpTests`, because the behaviour itself
  needs a browser.
- 0.47.0 -> 0.47.1. 186 Core + 40 Overlay + 211 Controller, 0 warnings. Checked in Chromium against the running
  app: at 1400 px wide and 200% the board drew 1240 px wide with 80 px either side and no overflow; the same
  200% setting in a 700 px source produced 1.05x — 652 px, the padding each side, nothing cropped — and back at
  1400 px it was 2x again. Not exercised: the height cap, because the preview's viewport never went below 564 px
  tall, so width was always the axis that fitted first.

### 2026-11-28 — The stream says who still has an extension

- A small `EXT` tag under each player's name on the score bar, in that side's accent colour, greyed in place once
  that player has called their extension. The once-per-rack rule was legible only on the operator's header — a chip
  per player — while the people the rule is for watched the stream and saw nothing.
- Carried as `shotClockExtensionUsed` on each player in the payload, mapped from the state's two flags, so a new
  rack (which hands both back) or a Stream Deck call reads the same way a button press does. A spent tag follows
  the ball tracker's rule for a pocketed ball: kept on screen and greyed rather than removed, so a viewer who
  tunes in mid-rack can tell an extension already taken from one never offered.
- Shown only while a rack is being played: at setup there is nothing to spend one in, and once there is a winner
  the rack is over.
- Mutation-proved, then reverted, four ways: the mapper dropping the flag, the mapper swapping the two sides, the
  page reading the other side's flag, and the markup losing one tag. The first two fail the payload test, the last
  two the new source guard — which reads the two `classList.toggle('used', …)` lines out of `scoreboard.js` and
  both ids out of the page's markup, because the payload guard only proves that the paths the page asks for
  resolve, so a page wired to the wrong player would otherwise pass.
- 0.46.0 -> 0.47.0. 186 Core + 39 Overlay + 211 Controller, 0 warnings. Checked live in Chromium against the
  running app: both tags lit in the accent colour on a fresh rack, the shooter's fading to 0.5 opacity with a
  neutral outline after the extension route while the other stayed lit — with the header's `Test 1: used` /
  `Test 2: 1 left` agreeing — both lit again after a new rack, both gone the moment a winner appeared, and both
  gone at setup after a reset.
- Not this change, but found by the check: starting a match from the prefilled setup screen rewrote both roster
  entries without the icons they had saved, so the `roster.json` from before the run was put back and the app
  relaunched. Left as it was rather than fixed here.

### 2026-11-28 — The clock can be held, not only stopped

- **PAUSE / RESUME** sits beside the live view's shot-clock readout and does one thing: a running clock freezes at
  whatever time it had left — `0:23 · paused` in the header, dimmed numbers with a `PAUSED` badge on the overlay — and
  a held one counts down from that same time, not from the full length. `H` does the same on the live view and
  `Ctrl+Shift+H` from anywhere else, both unavailable while there is no clock showing, so the key cannot do what the
  greyed button will not. The Stream Deck gets two routes, `/api/control/shotclock/pause` and `/resume`, split the way
  start and clear already are: a button that sometimes does the opposite of what it says is worse than two buttons.
- `GameState.ShotClockPausedRemaining` (`TimeSpan?`) is the held time, and a paused clock has no `ShotClockEndsAt` —
  which is exactly how the page knows not to count, since it only ticks a clock with a deadline. The pause belongs
  to the shot it froze: a point, a pocketed ball or a shooter toggle starts the next shot from the full length, and a
  clear, a won match, the money ball or a new rack takes it off the screen with the clock. An extension called while
  paused lands on the held time and is still spent, so the once-per-rack rule does not pause with the clock.
- Help, the Stream Deck tables and `UAT.md` (SC-19, plus the `Ctrl+Shift+H` step in SC-18) all say what the button and
  the key do; the Help page's endpoint list grew by the two routes, and its pinned URL count went 16 -> 18.
- Mutation-proved, then reverted, eight ways: pausing without a running clock, resuming with nothing paused, a fresh
  start leaving the pause behind, an extension refusing a paused clock, a clear refusing one, a shot ending over a
  paused clock, hiding the clock keeping the pause, and the button staying live once the clock is gone. Each failed the
  fact that covers it; the eighth only failed once the test also asserted the rule it was there to protect.
- Checked in the window with UI Automation, driving the app's own buttons and routes: a new rack shows `0:40 · waiting`
  with PAUSE greyed out, a started clock reads `0:39 · running` with PAUSE live, pressing it gives `0:39 · paused` and
  **RESUME**, three seconds later it still reads `0:39 · paused`, pressing again resumes at `0:38 · running`, and a
  clear while held takes both the readout and the button off the screen. The overlay's `PAUSED` badge itself was not
  watched in a browser in this pass; the payload it draws from is covered by the HTTP tests.
- 0.45.0 -> 0.46.0. 186 Core + 37 Overlay + 211 Controller, 0 warnings.

### 2026-11-28 — The archive now answers the question people actually ask

- **Records**, beside History in the top bar, opens a window built from `history.json`: one row per name that has
  played — matches, won, lost, win % — and, under two pickers, how any two of them stand against each other
  ("Alice 1 – 1 Bob", "2 matches · last played 2026-11-27 15:50, Alice 2 – 1 Bob"). It opens with the two who have won
  the most already picked, and says so plainly when the history is empty.
- `MatchArchive.PlayerRecords()` is the table: every name that played, including one that has only ever lost (the
  History window's chips list winners only), ordered by wins, then matches played, then name. `Players()` feeds the
  pickers, alphabetical in each name's latest spelling. `HeadToHead(first, second)` counts only the matches those two
  played each other, and refuses a blank name or the same name twice — nobody plays themselves, and `PlayerRecords`
  already answers what one name has done.
- The identity rules are the ones already in the file: a name is its spelling ignoring case and surrounding space,
  shown as last typed, and a blank side counts for nobody. A record whose two sides hold one name is one player who
  played one match, not two rows for the same person.
- Nothing is stored for any of it: the counts are derived from the matches every time the window opens, so a
  hand-edited or older-version file cannot carry a total that disagrees with the matches beside it.
- Mutation-proved, then reverted, five ways: counting one name on both sides twice, crediting a head-to-head win to the
  home side rather than to the name, allowing a name against itself, reading the oldest spelling instead of the newest,
  and naming the wrong side's wins in the scoreline. Each failed the fact that covers it.
- Checked in the window with UI Automation: the button sits beside History with the bar still fitting, the window opens
  and closes with the Controller still running, an empty history shows its placeholder and "No two players to compare
  yet." rather than asking for picks it cannot offer, and over a seeded three-match history the rows read Alice 3/2/1 67%, Bob 2/1/1 50%, Carol 1/0/1 0% with
  Alice and Bob picked and "Alice 1 – 1 Bob" under them. The seeded file was put back afterwards.
- 0.44.1 -> 0.45.0. 179 Core + 36 Overlay + 209 Controller, 0 warnings.

### 2026-11-28 — A venue is a name now, not a retype

- Match Setup opens with a **SETUP PRESET** row: a picker, a name box, **SAVE PRESET** and **Delete**, and a line of
  status text ("Saved 'House A'.", "Applied 'House B'.", "Deleted 'House A'."). No dialog — this is mid-setup and
  nothing here should have to be dismissed.
- A preset is the look (colour theme, scoreboard style, the three show/hide flags, how the clock is drawn, the stale
  cue), the per-match choices that used to reset at every launch (game type and Race-To mode), both shot-clock lengths
  and the overlay port. Not the players: a preset describes how a venue is dressed and timed, and names baked into one
  would hand the next player the last one's slot.
- `SetupPreset` and `PresetLibrary` live in Core with no file access, so capture and the picker's rules are unit-tested:
  one entry per name ignoring case, the newest spelling winning, a blank name refused, 50 presets with a new name
  refused when the list is full rather than dropping one already saved. `SetupPresetStore` owns `presets.json` under
  `%AppData%`, written through `DurableFile`; an unreadable file is kept as `presets.corrupt.json` and a file from
  another version is left in place and ignored. After every save and delete the picker is rebuilt from the file, so it
  lists what the next launch will read.
- Applying a preset goes through the screen's own values — the assignments a typed edit makes — so the ball layout, the
  match preview, the clock lengths and the look reach `GameManager` by the paths they already use. The five that are
  buttons on the live view (three show/hide flags, the clock's drawing, the stale cue) are written through `GameManager`
  the way those buttons do, and the screen's mirrors are set too, because at setup no state event fills them back in.
  The port is applied last, since changing it rebinds the host.
- SAVE PRESET is disabled without a name, a repeated name replaces rather than duplicating, and Delete acts on the
  picked preset and says so. A preset's port that could not be bound is captured as the default instead.
- Mutation-proved, then reverted, four ways: capture dropping the shot length, a repeated name appending a second entry,
  applying skipping the stale cue, and the picker not being reloaded after a save. Each failed the fact that covers it.
- Applying goes through one route: `SetupPreset.ApplyTo` writes all of it — the look, the game type, Race-To mode,
  both lengths and the five button settings — through `GameManager`, the route `OperatorProfile` also uses, and the
  screen re-reads state afterwards instead of pushing its own copy of those five back. Two paths there is how the
  screen and the overlay come to disagree. Saving no longer leaves the name picked, because a name already selected
  cannot be picked again — and that pick is the only gesture that puts the saved values back after an edit.
- Checked in the real window with UI Automation (not just the suite): the row lays out as one band above the scroll
  area with nothing overlapping, SAVE PRESET and Delete are disabled while nothing is picked, a preset saved at 35/25
  puts 35 back on the screen *and* into the state the overlay is served after an edit to 50, and Delete empties the
  file. The suite could not have seen the last of those: the first attempt at applying was a silent no-op, because
  the picker was still sitting on the name it had just saved.
- 0.44.0 -> 0.44.1. 172 Core + 36 Overlay + 206 Controller, 0 warnings.

### 2026-11-28 — The startup order is a test, not a live check

- `OnStartup` ran four steps inline — the saved port, the saved profile, the match in progress, the overlay host
  — and the only thing that could catch them in the wrong order was `verify-live.ps1`, which needs a window and a
  socket and so never runs in CI. They now live in `Startup/StartupWiring`, which `App` builds and runs. What
  startup does is unchanged; only where the sequence is written down.
- The order is argued in the class rather than inferred from the call site: the port first, because setting it
  stops a running host; then the profile, because the window reads state when `StartupUri` builds it after
  `OnStartup` returns; then the match, because the profile supplies the players and Race-To targets its scores are
  judged against; then the overlay, the only step that binds a socket.
- `StartupWiringTests` (6 facts) pins it three ways. Two facts follow recording delegates and fail on any
  reordering. Three run the real pieces with only the file and the socket faked: the session is already on 51241
  when the overlay starts, the profile's players and targets are in state when the match is resumed, and a real
  `MatchAutosave` has the saved 2–1 match on screen before the host starts. The sixth is the one thing that cannot
  be run — "profile before window" — so it reads `App.xaml.cs` (no window constructed there, the work handed to
  `StartupWiring`) and `App.xaml` (`StartupUri` still names `MainWindow.xaml`).
- Mutation-proved, then reverted, four ways: the single resume call moved above the profile (the behavioural fact
  failed, which is the bug this was written for), the resume duplicated before it, the port applied after the
  profile, and `StartupUri` removed from `App.xaml`. The last two failed only the order fact and the guard
  respectively, which is what each one is for. A first attempt at moving the call was written wrongly enough to
  truncate the file; it was restored from the comment and the tests rebuilt, and the run above is from the fixed
  script.
- No version bump: test-only extraction, nothing the app does changed. 155 Core + 36 Overlay + 195 Controller (was
  189), 0 warnings. Not checked live: the app was not restarted on this build, so the wiring is proven by the tests
  rather than by a launch.

### 2026-11-28 — A tag publishes the build, and has to match the version

- `.github/workflows/release.yml` runs on any `v*` tag and on nothing else: it checks the tag against
  `Directory.Build.props`, publishes the Phase 6 single-file win-x64 build with the command Phase 6 documented,
  zips the one exe that publish produces and attaches it to a GitHub release named after the tag. A re-run
  uploads over the same release instead of failing on a second one.
- A suffixed tag is published as a prerelease, so `v0.43.0-beta` cannot take the "Latest" badge from a finished
  version. The rule reads the tag rather than looking for the literal `-beta`, so a later `-rc.2` behaves the same
  way; `v0.43.0-beta` itself was flipped to prerelease afterwards, because the first run had published it as a
  final release.
- The check is `tools/check-release-tag.ps1`, because CLAUDE.md's rule that `VersionPrefix` keeps in step with the
  `v0.<major>.<ui>-beta` tags was written down and never enforced. It accepts `v<major>.<minor>.<patch>` with an
  optional suffix (`-beta`, `-beta.2`), compares the number against the props file, and refuses anything else
  rather than guessing; a failure names both numbers and says to bump before tagging. Run by hand it takes only
  `-Tag`, defaulting to this repository's own props file.
- The publish is the documented command and nothing more: the Controller's csproj turns on `PublishSingleFile` and
  its two companions for a self-contained publish, so the workflow adds no `-p:` flags that could drift from a real
  release. Before zipping, the job fails if the exe is missing or any `.dll` was left beside it, so a lost switch is
  a red run rather than a download that needs more than the exe.
- The job builds and runs the whole suite before it publishes, with the same two commands `ci.yml` uses. The first
  cut published straight from `Restore`, on the reasoning that `ci.yml` also starts on a tag push — but two
  workflows start together and neither waits for the other, so a red suite could turn up after the release was
  already downloadable. The release is the one build nobody looks at again, so it verifies its own commit.
- Nothing in the app changed — build tooling only — so there is no version bump, and no shipped code path can be
  affected by it.
- Checked locally: the script against the real props file exits 0 for `v0.43.0-beta`, `v0.43.0`, `v0.43.0-rc.2` and
  `v0.43.0-beta.2`, exits 1 naming both numbers for `v0.42.0-beta` (the assertion that matters), and refuses
  `0.43.0`, `v0.43.0.1`, `v0.43-beta` and `vv0.43.0` as malformed. The publish command was run here into a temp
  directory: one 87 MB `PoolScoreboard.Controller.exe`, no `.dll` beside it, and the zip step packed it — and threw
  as intended when run at a directory holding a `.dll`. The Release build and the whole suite were run here with the job's own
  commands — 155 Core + 36 Overlay + 189 Controller, 0 warnings — and the workflow file parses as YAML with the
  ten steps it should have. **Not checked:** the workflow has never run on GitHub — no tag was pushed, so the runner,
  `gh release create` and the `contents: write` permission are unproven until the first release; and the script was
  exercised under Windows PowerShell 5.1, while the runner uses PowerShell 7.

### 2026-11-28 — The global chords no longer eat AltGr characters

- The chords were `Ctrl+Alt`, which is wrong on any non-US layout: Windows reports AltGr as Ctrl+Alt, so `Ctrl+Alt+Q`
  took the `@` a German keyboard types with AltGr+Q (and the `EUR` sign it types with AltGr+E) away from every program on
  the machine for the whole match. The rule now lives in one place, `GlobalHotkeys.ChordModifiers`, and it is
  `Ctrl+Shift`.
- `Ctrl+Shift` types no character at all, so nothing anybody types is intercepted. The price moved to the other side: a
  program whose own `Ctrl+Shift+letter` shortcut is pressed mid-match gets a point scored instead, which is recorded as
  the reason for the choice rather than left to be discovered. `Win+Alt` was not taken instead because Windows reserves
  part of that space, and a chord it refuses registers nothing and would need another rule.
- `EveryChordLeavesAltOut_SoAltGrCharactersAreStillTyped` holds it: every chord equals `ChordModifiers` and carries no
  Alt bit. Mutation-proved, then reverted: putting `Ctrl+Alt` back on all seven fails it.
- 0.42.0 -> 0.43.0. 155 Core + 36 Overlay + 189 Controller, 0 warnings. Not checked live: no key was pressed, so what a
  chord does with AltGr held on this machine's layout was not observed — the case rests on Windows' own definition of
  AltGr plus the table test.

### 2026-11-28 — The keys work while OBS has focus

- The seven live-view actions have global twins: `Ctrl+Alt+Q/P/A/Space/N/T/E`, from `Hotkeys/GlobalHotkeys.cs`. They
  run the same view-model command the window's key runs, so a chord can never do something the window cannot.
- `Hotkeys/GlobalHotkeySession` registers them with `RegisterHotKey` against the window only while a match is running:
  `GameInitialized` flips them on at the start of a match and off at a reset, and closing the window disposes the
  session. Attaching an already-running match registers at once, which is the normal case — the autosave restores a
  match before the window exists. Registration sits behind `IHotkeyRegistration` so that rule is tested with a fake
  rather than by taking chords from the machine running the tests.
- Deliberately not the bare letters the window uses: registering those system-wide would take Q/P/A/N/T/E and the
  spacebar from every other program for the length of a match, including the text boxes an operator types into in OBS.
  `Ctrl+Alt` is the combination almost nothing claims, and Windows reports a chord someone else owns instead of
  stealing it — a refusal is logged through `Trace` and simply does nothing.
- `WM_HOTKEY` arrives through an `HwndSource` hook; an id the session is not holding reaches nothing, and the command's
  `CanExecute` is honoured, so `Ctrl+Alt+E` refuses exactly when the greyed button does.
- `GlobalHotkeyTests` covers the table (one chord per action, unique ids and keys, `Ctrl+Alt` on every one), each chord
  driving its command against a real `GameManager`, the lifecycle with a fake registrar (nothing at setup, all on at a
  match, all released on reset and on dispose, attaching after activation, a refused chord leaving the rest working),
  and a drift guard that reads `case Key.X:` out of `MainWindow.xaml.cs` and fails if a window shortcut has no global
  twin.
- Mutation-proved, then reverted, six ways: registering at setup, an attach that registers nothing, a refused chord
  counted as registered, a dispose that leaves them behind, a chord pointed at the wrong command, and a window
  shortcut with no global twin.
- 0.41.0 -> 0.42.0. 155 Core + 36 Overlay + 189 Controller, 0 warnings. Checked live from outside the app: at setup
  another process could register `Ctrl+Alt+Q`; once START MATCH was pressed all seven chords came back "already
  registered" (win32 1409) while `Ctrl+Alt+K`, which is not ours, stayed free; and after RESET MATCH `Ctrl+Alt+Q` was
  free again. What that does not show is a chord being pressed — cutting the letters says the app holds them, not what
  a press does, and pressing them needs input this machine is not driven by.


- `UndoPoint` and its stack of who-scored-what are gone. Undo is now a stack of `GameState` snapshots — the state as
  it was before each command — so a wrong shooter, group or ball is taken back the same way a wrong point is, which
  was the most frequent real mistake mid-stream and the one the ranked list put second.
- Commands recorded: `AddPoint`, `SubtractPoint` (only when it takes a point off), `ToggleCurrentShooter`,
  `AssignBallGroup` (only when it changes the group), `PocketBall`/`UnpocketBall`/`ToggleBall`. Look and clock
  settings are not commands: changing the accent colour should not become the thing undo takes back first.
- Snapshots rather than one inverse per command, so a command added later is covered without writing its own. The
  cost is a rule about what a snapshot may restore: `RestoreMatchShape` puts back scores, shooter, groups, balls and
  winner, and leaves the clock and the look alone, because a deadline restored from a minute ago would draw a clock
  that had already expired. Players are updated in place rather than swapped, since the Controller holds the ones it
  was set up with (and the shooter/winner sides are translated, because a snapshot holds copies).
- Bounded at `MaxUndoDepth` = 50, oldest dropped first, and cleared by a match starting, a reset, a resume or a new
  rack — walking back into the previous rack would put its balls on a table that has just been cleared.
- No new UI: the `A` key, the existing undo command and `/api/control/score/undo` all now reach `Undo()`; the Help
  line and the Stream Deck table say what it covers now. `UndoPoint`/`UndoLastPointCommand` are renamed
  `Undo`/`UndoLastActionCommand`, since they no longer name what they do.
- One existing test was replaced rather than adjusted: `SubtractPoint_DoesNotMakeALaterUndoGoNegative` pinned the old
  rule (undo the last *point*, floored) and the new rule makes undo take back the minus instead, which is the point
  of the change. Its replacement pins that, then the point under it, then an empty history.
- Mutation-proved, then reverted, six ways: a shooter toggle not recorded, a group assignment not recorded, a pocketed
  ball not recorded, the history unbounded, the clock rewound with the rest, and a new rack keeping the old rack
  undoable. The last one first came back **NOT CAUGHT**: the pocket a test used as its witness sat *before* the
  snapshot, so both worlds looked identical — the test was rewritten around a point, where the difference shows, and
  the mutation then failed.
- 0.40.0 -> 0.41.0. 155 Core + 36 Overlay + 174 Controller, 0 warnings. Checked live against the running app through
  the control API: a point, a shooter toggle and ball 3 pocketed, then four undos put the ball back, the shooter back
  and the score back to 0–0, with the fourth doing nothing.


- The ranked follow-ups list was brought up to date first: #7 (true striped balls) is struck because it shipped on
  2026-08-15, before the list was written, and #4 now records the whole of today's shot-clock work instead of only
  the first cut.
- #8, the opt-in stale cue: a `Stale Cue: Off / On` button in the shared OVERLAY row turns it on. It travels to the
  page as `staleCueEnabled`, so it is one more look setting rather than a URL an operator has to remember to edit.
- With it on, the page starts a four-second timer when the `EventSource` errors and shows a `SIGNAL LOST` badge, with
  the board dimmed and drained of colour, if it has not reconnected by the end. A frame or a reconnect clears both, so
  a blip is not marked and the first frame after a relaunch undoes it with no refresh.
- Deliberately a timer on the error rather than a watchdog on frames: the host sends one frame per change, not a
  heartbeat, so "no frames for four seconds" describes a quiet table exactly as well as a dead host.
- The cue-ball page is not marked — its payload carries no look settings — and the cue is off by default, so the
  overlay behaves exactly as before until someone asks otherwise.
- Mutation-proved, then reverted, four ways: `CarryOperatorStyling` dropping the flag (a new rack turned the cue off
  behind the operator's back), the profile forgetting it, the mapper never sending it, and the toggle negating its own
  property — that last one was a real bug, caught by the new test before the commit rather than found afterwards.
- 0.39.0 -> 0.40.0. 149 Core + 35 Overlay + 174 Controller, 0 warnings. Checked live in Chromium against the running
  app: the button read `Stale Cue: Off` and the payload carried false; pressing it through UI Automation made it `On`
  and the payload true; with the page loaded and unmarked, killing the Controller marked it after four seconds — the
  target styles read back as badge opacity 1 and board `saturate(0.3) brightness(0.7)` — and relaunching the Controller
  cleared the mark on the next frame, with no reload. The fade itself was not seen: the preview tab is hidden and
  Chromium freezes transitions there, so the end state was read with the transitions removed. The cue-off case rests on
  the payload test rather than a second live kill, and the setting was turned back off afterwards so the operator's
  saved profile is as it was.

### 2026-11-28 — A spent extension cannot be called

- CALL EXTENSION now greys out — window-coloured fill, secondary text, arrow cursor — while the player at the table
  has already spent theirs, and the `E` key checks the same rule instead of running the command regardless. The
  header chip already said `used`; a button that looked live and did nothing was still a wasted press.
- The rule is the command's `CanExecute`, from a `CanCallExtension` that follows the *current shooter's* flag, so a
  toggle across to the other player makes the button usable again and neither the button nor the key can disagree
  with the other. CommunityToolkit's `Execute` does not consult `CanExecute`, which is why the key handler checks it
  explicitly — otherwise the key would quietly do what the greyed button refuses.
- Mutation-proved, then reverted: `CanCallExtension` forced true (a spent extension left the button live), and the
  readable side swapped for the other one (the button followed the wrong player). Not proven: the key's check needs
  real key input, which the tests cannot send and this machine is not driven by hand — the call it guards is one Core
  already refuses, so the only thing at stake is the key agreeing with the button.
- 0.38.0 -> 0.39.0. 147 Core + 34 Overlay + 173 Controller, 0 warnings. Checked in the running window through UI
  Automation: the button reports itself disabled (`IsEnabled=false`) after the extension route, enabled again when
  the shooter is toggled to the player who still has one, disabled once more toggled back, and enabled after a new
  rack — which is also what proves the `CanExecuteChanged` notification reaches the binding. What was not checked:
  the greyed fill itself (read as state, not pixels) and the `E` key's refusal.

### 2026-11-28 — The live view says who still has an extension

- A chip per player sits beside the shot-clock readout — `Alice: 1 left`, or `Alice: used` once she has called it —
  because the extension is once per player per rack and the second call returns silently. The operator was pressing
  a button that sometimes did nothing, with nothing on screen to explain it.
- Both sides are shown rather than only the shooter's: the CALL EXTENSION button spends the *current shooter's*
  extension, so knowing the other player's is what tells the operator the button will work after the toggle.
- Built from the state's `HomeShotClockExtensionUsed`/`AwayShotClockExtensionUsed` on every push, so a new rack (which
  hands both back) or a Stream Deck call reads the same way as a button press. A spent chip dims through a
  `DataTrigger` on its own bool rather than by matching the text.
- Mutation-proved, then reverted: the status strings left unset (the chips went to "1 left" for a player who had
  spent theirs), and the used flag ignored in the text (it read "1 left" to an operator who had already called it).
- 0.37.0 -> 0.38.0. 147 Core + 34 Overlay + 172 Controller, 0 warnings. Checked in the running window (read
  through UI Automation, not by eye): both chips `1 left` on a fresh rack, the shooter's turning to `used` after the
  extension route while the other stayed `1 left`, the clock gaining its 30 s at the same time, and both back to
  `1 left` after a new rack.

### 2026-11-28 — The live view reads out the shot clock

- The header now carries `0:32 · running`, `0:40 · waiting` (after a new rack) or `0:00 · time up`, and nothing at
  all when no clock is showing — so the operator can tell where the shot stands without looking at the overlay,
  which is the whole reason it exists.
- The number has to move on its own: a deadline is a single instant and `GameStateChanged` never fires as it passes,
  so a 250 ms `DispatcherTimer` calls `GameViewModel.RefreshShotClockReadout`, which recomputes from the injected
  clock. No dispatcher (the tests) means no timer, and the facts call the refresh directly — which is also what
  keeps the formatting, rounding and state wording testable without a window.
- Rounded up, so the readout only says `0:00` once the time really has run out, and past the deadline it says
  `time up` rather than going blank, matching an overlay whose clock stays on screen at zero.
- Mutation-proved, then reverted: the waiting branch dropped (a rack left the readout blank instead of showing the
  allowance) and the deadline branch reading the length instead of the remaining time.
- 0.37.0, 147 Core + 34 Overlay + 171 Controller, 0 warnings. Checked in the running window (read through UI
  Automation, not by eye): nothing while no clock is showing, `0:40 · waiting` after a new rack, then `0:31` and
  `0:23 · running` two probes apart with nothing else touching the app — the tick really moves it — and hidden
  again after the clear route.

### 2026-11-28 — A new rack resets the clock without starting it

- `ResetBalls` used to clear the clock, so a fresh rack showed nothing at all. It now clears the deadline and sets
  `GameState.ShotClockArmed`: the clock sits on screen at its full length, dimmed and not counting, and the operator
  starts it after the break with `T`, the extension button's neighbour on the deck, or the start route. Nothing else
  starts it — a potted ball and a shooter toggle leave it waiting.
- `StartShotClock` takes the clock out of that state, `ClearShotClock` hides a waiting clock as well as a running
  one (its guard now covers both, so the hide route is not a no-op after a new rack), and a won match and the money
  ball leave neither a deadline nor an armed flag.
- The overlay learned one more state: `shotClockArmed` in the payload draws the full length with no countdown, no
  colour change and 55% opacity, so a waiting clock cannot be read as one already running. The line is full, the
  numbers read the shot's length.
- Mutation-proved, then reverted, seven ways: the armed flag dropped from `ResetBalls` (the clock vanished instead of
  waiting), starting leaving it armed, a reset carrying it onto the setup screen, the clear route ignoring it, a won
  match keeping it, the money ball keeping it, and the payload dropping `shotClockArmed`. The last two mutating
  cleanly meant the first drafts of two tests were wrong — they started the clock before the reset and the win, so
  the flag was already false and the mutation proved nothing. Both were tightened until the mutation failed.
- 0.35.0 -> 0.36.0. 147 Core + 34 Overlay + 170 Controller, 0 warnings. Not checked by hand: the waiting clock has
  not been seen in the window or in OBS.

### 2026-11-28 — The money ball stops the clock

- Potting the ball the rack is counting towards ends the game, so the shot clock now stops with it instead of
  restarting over the end of it. `GameState.MoneyBallNumber` derives that ball from the game type — 8 in 8-ball, 9 in
  9-ball, 10 in 10-ball — so the ball row and the clock read one rule rather than two.
- Both ball routes go through one `GameManager.BallLeftTheTable`, so the Controller's ball buttons and the Stream
  Deck's per-ball toggle cannot disagree: any other ball still restarts a running clock for the next shot, the money
  ball clears it (a null deadline, which is how the overlay hides the clock), and bringing a ball back still leaves
  the clock alone.
- "Stop" is the clock's existing stop: the countdown disappears, exactly as it does for a new rack, a reset or a won
  match. There is no paused state to add, and a frozen number on the overlay would claim a shot is still live.
- Mutation-proved, then reverted: the money-ball branch removed from `BallLeftTheTable` (the clock restarted over the
  end of the rack). Covered from both sides — the Core theory over the three game types, and the Overlay's route test
  reading the payload the page draws from, in the fixture's 9-ball match.
- 0.34.1 -> 0.35.0. 145 Core + 33 Overlay + 170 Controller, 0 warnings. Not checked by hand: no money ball has been
  potted in the running window or in OBS.

### 2026-11-28 — An expired line still says the shot ran out

- The line's fill shrinks to nothing at 0:00, so an expired shot left an empty grey track — indistinguishable from a
  clock that was never started. `.shot-clock.expired` now colours the track itself red, matching the numbers, which
  read a red `0:00`: the shot ran out, and the overlay keeps saying so until the next clock.
- Checked in the browser at 0:00 with the classes the page really applies. No test covers it: the rule is one CSS
  selector on classes the page already toggles, which the HTTP tests keep honest at the payload level but cannot
  see painted.
- 0.34.0 -> 0.34.1. 141 Core + 32 Overlay + 170 Controller still green, 0 warnings.

### 2026-11-28 — The countdown can be a line instead of numbers

- `GameState` gained `ShotClockDisplay` (`Time` or `Line`), set through `GameManager.SetShotClockDisplay` and carried
  by `CarryOperatorStyling` into a reset and the next match — it describes the show rather than the match, so unlike
  the two lengths it is allowed mid-match. The profile captures and applies it, so the choice survives a relaunch
  like the theme and the show/hide settings.
- The Overlay draws both: `scoreboard.js` toggles `line-display` from the payload's new `shotClockDisplay`, renders
  the line's width as the fraction of the shot left against `shotClockSeconds`, and takes its green/red from the
  same `low`/`expired` classes the numbers use — so the line turns red at exactly five seconds, not at a second
  threshold that could drift from the numbers'. An extension pushes the remaining time past the length, so the
  fraction is capped at a full line rather than overflowing the track.
- The operator swaps it with **Shot Clock: Time / Line** at the end of the shared OVERLAY row, which is on both
  screens and persists the profile when pressed. The button names the drawing currently on screen; the Help page's
  OVERLAY bullet explains the swap.
- No new route, so the Stream Deck docs and the route guard are untouched by this one — the display is a look
  setting, not a button an operator would press mid-shot from a deck.
- Mutation-proved, then reverted: the mapper dropping the field (the payload path the page reads), `Clone` dropping
  it, `CarryOperatorStyling` dropping it, and the profile's capture dropping it. Each failed the fact covering it.
  The five-second colour threshold itself lives in CSS/JS and is not unit-tested: it reuses the classes the numbers
  already had, which is the reason it cannot drift.
- 0.33.0 -> 0.34.0. Full suite 141 Core + 32 Overlay + 170 Controller, 0 warnings. Not checked by hand: neither
  drawing has been seen in OBS, and the line's proportions are the page's own arithmetic rather than a measurement.

### 2026-11-28 — The clock's length is the operator's, and each player gets an extension

- Both lengths moved to Match Setup. `ShotClockSeconds` (40) and the new `ShotClockExtensionSeconds` (30) are still
  defaults on `GameState`; `SetShotClockLengths` takes them from the screen, clamps rather than refuses (5-300 s, so a
  slipped digit still leaves a usable clock), and a started match, a reset and a resumed match all carry them, so
  START MATCH cannot quietly fall back to forty. The fields are lost-focus bindings that show back what Core
  accepted, so the screen never claims a length the clock is not using.
- The extension is the player's, called by the operator: `ExtendShotClock` adds the extension time to the clock that
  is already running for the current shooter — more time on the shot in progress, not a fresh shot. One per player
  per rack, held by two flags on the state, and a new rack hands both of them one back. A call with no clock running
  is ignored rather than spent. Reached by `/api/control/shotclock/extension`, `E` on the live view, and a CALL
  EXTENSION button beside the shooter toggle.
- The restart rules widened to what the developer asked for: a ball leaving the table (either ball route) and a
  Home/Away shooter toggle now restart a running clock the way a point does. Putting a ball back does not — that is
  the operator correcting a mistake, not a shot — and marking a ball already marked pocketed is not one either.
- A point that wins the match now clears the clock instead of restarting it, and both `StartShotClock` and
  `ExtendShotClock` are ignored while a winner is up: a countdown behind the winner banner was timing nothing.
- The route guard failed first, naming `/api/control/shotclock/extension` as a route no button could be built for,
  until both Stream Deck docs gained their row — the guard doing exactly its job. The Help page gained the endpoint
  and the `E` shortcut, so its pinned URL count moved 15 -> 16.
- Mutation-proved, then reverted, eight ways: the winning point restarting instead of clearing, the per-rack
  used-flag not consulted, the shooter toggle leaving the clock counting, pocketing leaving it counting, putting a
  ball back restarting it, the match not carrying the setup lengths, the win guard dropped from `StartShotClock`, and
  the extension computed from now instead of added to the deadline. Each failed the fact that covers it.
- 0.32.0 -> 0.33.0. Full suite 139 Core + 31 Overlay + 169 Controller, 0 warnings, and the extension route is read
  back through the payload the page renders. Not checked by hand: neither length, nor the button, has been used in
  the running window or seen in OBS.

### 2026-11-27 — A per-shot countdown on the overlay

- Decided, since it was open: **per shot, with a restart**, not a continuous match clock. `GameState` gained
  `ShotClockEndsAt` (a deadline, or null for no clock) and `ShotClockSeconds` (40, fixed), and `GameManager` gained
  `StartShotClock`/`ClearShotClock`. The `now` comes from a clock injected into the constructor, so the deadline
  arithmetic is asserted exactly rather than slept through.
- The deadline is the design: one frame when the clock starts, and the page counts down on its own — forty frames a
  shot would be a lot of traffic for a number a browser can subtract. `scoreboard.js` re-reads the instant on every
  state frame and ticks four times a second, reads red under five seconds, and hides the element when the payload
  carries null rather than sitting at 0:00.
- A running clock restarts on every point, because a point ends one shot and begins the next; a clock nobody started
  is never started by a point. A new rack and a reset hide it — a countdown belongs to a game still being played —
  and a repeated clear raises nothing, so a Stream Deck button held down cannot flood the pages.
- The operator starts it with `T` (live view) or `/api/control/shotclock/start`, and hides it with
  `/api/control/shotclock/clear`. Both routes are in the Help window and both Stream Deck docs, which the route
  guard enforces: it failed first with "no button could be built for them: /api/control/shotclock/start,
  /api/control/shotclock/clear" until the docs gained their rows.
- Mutation-proved, then reverted: the setup guard dropped (a clock started at setup), the point restart removed
  (the restarted deadline stopped moving), the new-rack clear removed, and the deadline written as `now` instead
  of `now + ShotClockSeconds`. Each failed the fact that covers it.
- 0.31.1 -> 0.32.0. Full suite 131 Core + 30 Overlay + 168 Controller, 0 warnings. Not checked by hand: the clock
  has not been seen in OBS or in the running window; the payload and the page's reads are what the tests pin.

### 2026-11-27 — The live view stops claiming a save that was deleted

- The save control re-read the file once per match, when its winner appeared, so a record deleted from the History
  window left "Saved to history" on a banner whose match was no longer in the file. The reading moved into
  `GameViewModel.RefreshSavedMatch(state, reread)`: the state path still looks once per match, and `ShowHistory`
  calls it again after the dialog closes, because that is the only moment the answer can change behind a banner
  nobody can see yet.
- Mutation-proved, then reverted: the force re-read ignored (`reread` dropped from the guard), and the lookup
  pinned to true. The first failed `DeletingTheSavedMatch_ClearsTheSavedMark`, the second failed the resumed-match
  fact.
- 0.31.0 -> 0.31.1. Full suite 126 Core + 29 Overlay + 167 Controller, 0 warnings. Not covered by a test: that
  `ShowHistory` makes that call — the dialog is modal, so the refresh is tested through the method it shares.
- Deletion is still final in the other direction: nothing files a match on its own, so the deleted record cannot
  come back until the operator presses the button again or relaunches with the match still won.

### 2026-11-27 — A match is saved when the operator says so, and a saved match can be deleted

- Saving is now a decision. `MatchHistoryRecorder` is gone: nothing files a match on its own. The live view gained
  **SAVE TO HISTORY** beside "Saved to history", shown with the winner banner, enabled only while that match is not
  yet in the file, and gone again after RESET MATCH. `GameViewModel.SaveMatch` archives through the same
  `MatchHistoryStore.TryArchive` the recorder used, so the id rule still stops a second press, a relaunch of the
  same won match and the corrected winning point from making a duplicate.
- Deletion is per match, not a wipe. `MatchArchive.Forget` and `MatchStanding` recounting come from the remaining
  records; `MatchHistoryStore.TryDelete` rewrites the file through the same durable temporary-file move.
  `HistoryWindow` now takes the store rather than a loaded archive, shows a Delete button per row behind a
  confirmation, and reloads list and chips from what is left — so the screen cannot drift from the file. It is
  still read-and-delete only.
- A match saved before a relaunch shows as saved: the view model looks the archive up once per match, when the
  winner appears, instead of remembering the save in memory only.
- Mutation-proved, then reverted: `Forget` not matching the id, `Contains` not matching it, the archive's dedupe
  neutered (twice — Core and view-model facts), `TryDelete` forgetting to write, the resumed-match lookup pinned to
  false, the button left enabled after saving, the reset leaving the saved mark, and the delete confirmation
  ignored. Each failed the fact that covers it.
- 0.30.0 -> 0.31.0. Full suite 126 Core + 29 Overlay + 165 Controller, 0 warnings. Not checked by hand: the save
  button and the Delete column were never seen in the running app; the window tests show it off the visible desktop
  and read it back.

### 2026-11-27 — The match-history checks are written down, and a stale gap is corrected

- `UAT.md` now holds the match-history scenarios (MH-1 to MH-12) with preconditions, steps and expected results,
  written the way they were run by hand when the window landed: the empty state, a first record, newest-first
  order, one record per match after later changes and across a relaunch, a rematch, a corrected winning point, one
  player across spellings, a split race with an unnamed side, read-only and modal behaviour, a damaged file, and
  that the setup and live-view screens did not move. It also says how to reset the history between runs.
- Corrected the Known Gaps bullet that still said scores, ball groups and pocketed balls were in-memory only: they
  have been in `match.json` since the crash-resume work, and the bullet now says so, keeping `history.json` as the
  separate record of play. The stale wording survived several passes because nothing reads Known Gaps; it is the
  sort of claim worth checking whenever it is touched.
- Docs only; no code changed. No version bump.

### 2026-11-27 — A read-only window for the recorded matches

- The history can be read. `HistoryWindow` lists the archive newest first — when, both names, the score and who
  won — with `MatchArchive.Standings()` above it as one chip per name and its win count. It is a window of its
  own, opened from a History button beside Help, so the live view and the setup screen are untouched: no screen
  toggle, no XAML moved, and nothing new in the view model beyond the command that opens it.
- Standings are computed in Core, where they can be tested: the winner is credited rather than the side that
  lost, the most wins come first with names alphabetical within a tie, one player across two spellings counts
  once under the newest spelling, and a nameless side credits nobody. Names are compared ignoring case and
  surrounding space the way the roster compares them; a record carries no roster id, so deleting a saved player
  cannot take their wins with it.
- Formatting lives in the window, not in the record: local time, and a dash for a side the operator never named.
- Mutation-proved, then reverted: crediting the loser, reversing the wins order, comparing names case-sensitively,
  showing the list oldest first, and pinning the empty-history placeholder to hidden — each failed the fact that
  covers it.
- 0.29.0 -> 0.30.0. Full suite 123 Core + 29 Overlay + 161 Controller, 0 warnings. Not checked by hand: the window
  was never opened in the running app; the tests show it off the visible desktop and read it back.

### 2026-11-27 — A finished match is filed once, through the history store

- The history is wired in. `MatchHistoryRecorder` (Controller) starts in `OnStartup` immediately after
  `MatchAutosave.Restore()` and subscribes to `GameStateChanged`, so a match played in the window, on the keyboard
  or through the Stream Deck is filed by the same path. It touches `MatchHistoryStore.TryArchive` only when the
  state carries a winner. No XAML, layout or view-model change.
- Filed once, without bookkeeping in the caller: `GameState.MatchId` is assigned by `InitializeGame` and carried
  into `ResumableMatch`, so `MatchArchive` can tell a repeated event for a match it already holds — the winner stays
  in state while the banner is up, so a ball toggle, a rack reset and a relaunch restoring the same match all
  arrive with it — from a rematch that ends with the same names and score. The check reads the file, so it survives
  a restart; the recorder also remembers the last id it filed so the common case costs no file read.
- A state with no id — hand-made, or from a file older than the field — is still filed: a possible duplicate
  record beats a silently missing win.
- Mutation-proved, then reverted: the archive's id check neutered, and the same-match and relaunch facts failed;
  `MatchRecord` no longer copying the id, and dedupe never applied (four facts failed, the rematch one included);
  `RestoreMatch` assigning a fresh id, and `Restore_KeepsTheMatchIdSoTheSameMatchIsNotFiledTwice` failed;
  `InitializeGame` leaving the id empty, and both id facts failed with "Strings are equal".
- 0.28.0 -> 0.29.0. Full suite 119 Core + 29 Overlay + 159 Controller, 0 warnings. Still open: nothing reads the
  history back — no screen shows it, and a record is per match rather than per player. Also fixed here: the
  previous entry had repeated the Change Log heading, leaving two of them.

### 2026-11-27 — A finished match becomes a record, in Core and in a crash-safe file

- First slice of the first ranked follow-up, and the gap the Known Gaps section has carried the longest.
  `MatchRecord` (Core) is one finished match as it was played — both sides' names, teams and own Race-To targets,
  the final scores, game type, mode, when the winning point landed and who won — and `MatchArchive` (Core) files it
  newest first under a 200-record cap. Both are I/O-free and unit-tested, the way `ResumableMatch` and
  `PlayerRoster` are.
- What counts as finished is the state's own winner, not a second comparison against the Race-To targets:
  `GameManager` recomputes the winner after every score change, so a corrected score takes it away again and a match
  in progress has none. That is also why the archive call returns null instead of writing a blank entry.
- `MatchHistoryStore` (Controller) keeps it as `history.json` beside `settings.json`, written through `DurableFile`
  and read-modified-written under one lock, so a crash or a power cut leaves the previous history rather than a
  truncated one. An unreadable file is moved to `history.corrupt.json`; one written by another version is left in
  place and ignored, the rule `match.json` already follows.
- Mutation-proved, then reverted: dropping the winner condition recorded an unfinished match ("Value is not null");
  loosening the cap kept 201 ("Values differ"); appending instead of inserting lost the newest-first order (two
  facts failed); deleting an unreadable file instead of keeping it failed the recovery test; and reading a file
  with an unknown version failed with "Collection was not empty".
- Not wired yet, as asked: nothing calls `TryArchive`, so the app does not record matches and no UI or `App` code
  changed. New functionality rather than tests only, so 0.27.0 -> 0.28.0.

### 2026-11-27 — The live check's ports and scenario names are held to the app

- The parked note's last open item. `tools/verify-live.ps1` is the second place the ports are written down — it
  launches the Controller on a port of its own and moves the overlay to a second one — and CI only proves it parses,
  so a default that drifted from `OperatorProfile.DefaultOverlayPort` would be found at the next manual run, if at
  all. `LiveCheckParametersTests` reads the script instead of repeating it: the `-Port` default has to be
  `DefaultOverlayPort` (otherwise every scenario launches on a port the app never binds), the port-change step's
  `$Port + 7` has to agree with the offset its own help states and land on a port `IsUsablePort` accepts, and the
  scenarios it runs have to be the ones `-Scenario` accepts and the ones CLAUDE.md names.
- Every value is extracted, and every extraction asserts it matched exactly once: a guard that quietly read an empty
  set would pass for the wrong reason, which is how the first draft of `LiveCheckUiTextTests` was fooled.
- Mutation-proved, then reverted: `-Port = 51235` failed naming both ports; `$Port + 8` failed with "moves 8 above
  -Port, but its help says 7"; renaming `leftover` to `leftovers` in the run list only failed with "never run:
  leftover; not accepted: leftovers"; removing one scenario's backticks from CLAUDE.md failed with "CLAUDE.md never
  names them: banner-retry"; and a duplicated `[int]$Port` line failed the extraction with "no longer states its
  -Port default once, but 2 time(s)".
- Tests and docs only: no version bump.

### 2026-11-27 — Ten green re-runs of the window test's job, on the commit that fixed it

- Two passes after `9c2dcaf` did not answer the question the flake raised: at the rate it was failing before (~2
  failures in 6 runs, about 1 in 3), two passes are the expected outcome 44% of the time whether or not anything was
  fixed. So the job was re-run until that commit had ten attempts behind it.
- Ten runs of run 46072310460's `build-and-test` job on `9c2dcaf` (`attempt=10`) — the original push and nine
  `gh run rerun`s: **10 passed, 0 failed**. Every attempt is a fresh execution: the job rebuilds and runs all three
  test projects, and the last attempt reports `Total tests: 141`.
- Ten consecutive passes are about 1.7% likely if the old ~1/3 rate still held, so the flake is very unlikely to be
  there at its old rate. It is not proof it is gone: ten runs put a rough 26% upper bound on any remaining per-run
  failure rate (95% confidence), a rarer failure would still slip through, and every attempt shares one runner image
  and one commit rather than an independent environment.
- Kept as the check on a recurrence: in the passing attempt this assertion took **14 ms** (`HelpWindowTests`, on the
  same shared thread, 4 s) against the 10-19 s the old flake spent failing, so a repeat is still legible from the
  duration column, and the bounded waits name their stage — `did not run its work within 15s` for a thread that never
  ran, versus a window that was shown and not reported.
- Docs only; no code changed. No version bump.

### 2026-11-27 — The window test shares the WPF thread that already shows windows

- CI on the trim commit (`28a280a`) failed the same test again, and the diagnostic added an hour earlier named the
  stage: `Windows reported no window 15s after the window thread started (Show() returned: no, thread state:
  Background)` — `Window.Show()` itself never returned on that agent — while the next push of identical test code
  passed. The earlier change had only made the flake legible; the test still created the fragile thing.
- The difference from `HelpWindowTests`, whose window has never stalled there, was the thread. That test shows its
  window on a thread that has an `Application` and the app's theme merged; this one created a fresh STA thread with
  neither, in a process that already had an `Application`. WPF allows one `Application` per process, so
  `WpfTestThread` is now the single UI thread both tests use — extracted from `HelpWindowTests` rather than duplicated —
  and the window test shows its window there. `TestWindow` (its own thread, dispatcher reference, start handshake and
  disposal) is gone.
- Calls into that thread are bounded (`InvokeWithin`): a `Show()` that wedges fails the assertion with
  `the WPF test thread did not run its work within 15s` instead of holding the test run open, and one that throws
  surfaces as itself (`System.InvalidOperationException : mutation: Show() failed`), not wrapped in an
  `AggregateException`. The assertion still polls `StaleController.Observe(ProcessId)` and says what it saw.
- Tried and rejected on the way: showing the window in a child process (`notepad`), which on this machine starts as the
  packaged app whose `MainWindowHandle` stays 0, so it is not a dependable subject for "a process with a window".
- Mutation-proved, then reverted: a throwing `Show()` and a `Show()` sleeping 40 s both failed as described, the second
  in about 17 s rather than 40. Full suite 109 Core + 29 Overlay + 141 Controller, 0 warnings. Tests only: no version
  bump.

### 2026-11-27 — The window test waits on the window, not on Show()

- `StaleControllerTests.Observe_SeesTheWindowAProcessShows` failed once on CI with "the test window never appeared"
  after 10 s, then passed on a re-run of the same commit — 122 ms in the passing run, so the deadline was not being
  grazed by a slow machine. The helper finished one handshake only after `Window.Show()` returned, and from the test
  thread three different things looked identical: the thread never started, `Show()` threw, or `Show()` stalled.
  `Show()` is the fragile half — it creates the process's first window (theme, HWND) and, with the default
  `ShowActivated`, asks the session for the foreground, which a CI agent's input queue can withhold indefinitely.
- The wait is now on what the test asserts. `TestWindow.Start` only starts the thread — starting it is not the
  subject — and the window is shown with `ShowActivated = false`, the way `HelpWindowTests` already shows its own;
  the test polls `StaleController.Observe(ProcessId)` until Windows reports the window. A `Show()` that throws is
  carried back through a `TaskCompletionSource` and rethrown with its own stack; a `Show()` that has not returned
  by the deadline fails naming the stage (`Show() returned: yes|no`, thread state). The 15 s
  budget is the old 10 s + 5 s, not a longer one.
- The handshake signal is no longer a `ManualResetEventSlim` in a `using`: a wait that timed out used to dispose it
  while the UI thread might still `Set()` it, turning a failed test into an `ObjectDisposedException` on that thread.
  Cleanup ends the dispatcher and joins the thread with a bound, so a stuck `Show()` cannot hang the run after the
  assertion has already failed.
- Mutation-proved, then reverted: a `Show()` that throws failed at once with
  `System.InvalidOperationException : mutation: Show() failed`; a `Show()` that sleeps past the deadline failed with
  `Windows reported no window 15s after the window thread started (Show() returned: no, thread state: Background,
  WaitSleepJoin)`. Both restored, then 8 consecutive runs of the test and the full suite passed.
- Found while proving it: `ShowInTaskbar = false`, which `HelpWindowTests` uses, gives the window an owner, and
  `Process.MainWindowHandle` only considers a process's unowned visible windows — the first version of this test could
  never have passed with it, so the test window stays in the task bar.
- Reviewed once more after pushing, and cut what the test never reads: the start handshake (its own
  `TaskCompletionSource`, the dispatcher and window fields, the "did not start" throw), the dead-thread branch, and the
  queued `Close` with its bounded wait and `AggregateException` catch. `Dispatcher.FromThread` finds the dispatcher at
  cleanup time, a thread that exits takes its window with it, and the timeout message already carries the thread state
  — so the helper is now the thread plus one task that completes when `Show()` has returned or thrown. Re-proved after
  the cut: the throwing `Show()` and the stalled one still fail with their own messages, 8 consecutive passes and
  109/29/141.
- Full suite 109 Core + 29 Overlay + 141 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The overlay's base address announces the port it follows

- `GameViewModel.OverlayBaseUrl` is computed from `OverlayPort`, and the `[ObservableProperty]` generator raises only
  for the port, so the address never announced its own change. Nothing bound to it yet — `ShowHelp()` reads it fresh
  at click time, which is why this was invisible — but the first XAML binding that did would have kept naming the old
  port until something unrelated refreshed it.
- The fix is one `OnPropertyChanged(nameof(OverlayBaseUrl))` at the top of `OnOverlayPortChanged`, ahead of the early
  return for a view model with no session: that shape, which the tests build, has an address that moves too.
- The test was written first and failed on the unfixed code — `Assert.Contains() Failure: Item not found in
  collection` — then passed with the line in place. It moves the port through a fake session and asserts the address
  was announced and reads `http://127.0.0.1:51240`, so it cannot pass on the notification the port already raised.
- Full suite 109 Core + 29 Overlay + 141 Controller, 0 warnings. A notification nothing binds to yet, so no visible
  change: no version bump.

### 2026-11-27 — Every mapped control route has to stay in the Stream Deck docs

- The guard only went one way: a path named in `streamdeck/README.md` or `SETUP.md` had to be a mapped route. Deleting
  a table row — or a whole table — therefore passed, because the check had one less path to look at. The reverse fact
  now holds every mapped `/api/control` route to the two docs between them: README carries all thirteen, SETUP the
  eleven it walks through, and a route neither names fails naming its own path.
- Mutation-proved, then reverted: deleting README's `Home -1` row (`/api/control/score/home/subtract`, which SETUP
  does not list) failed with `these mapped control routes are in neither Stream Deck doc, so no button could be built
  for them: /api/control/score/home/subtract`, while the path→route fact and the coverage fact both stayed green.
  Restoring the row returned 5/5.
- Full suite 109 Core + 29 Overlay + 140 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The Stream Deck mapping is held to the mapped routes

- The two files the operator follows — `streamdeck/README.md`'s endpoint table and `SETUP.md`'s walkthrough — spell
  every control endpoint again, as full URLs. They were the one place `OverlayRouteTests` did not read, so renaming a
  `/api/control` route left a dead button with CI green. The guard now reads both and fails on any `/api/control/…`
  path there that is not a mapped route.
- Two shapes those docs use needed handling: the ball number is `<N>` in `SETUP.md` and `N` in `README.md`, so `<…>`
  joins a route's `{…}` and the Help page's capital `N` as a placeholder for one segment; and `/api/control/*` names
  the family rather than an endpoint, so a wildcard tail is skipped. Everything else still has to line up, which is
  where a typo shows.
- A second fact covers the guard itself: if either file stops naming a control path, it fails naming that file
  instead of passing on nothing.
- Mutation-proved, then reverted. Renaming `rack/new` → `rack/fresh` in `ControlEndpoints.cs` failed with
  `streamdeck/README.md names /api/control/rack/new; streamdeck/SETUP.md names /api/control/rack/new` (and took the
  existing `/overlay`-path fact with it, as it should). Turning `README.md`'s `api/control` into `api%control` failed
  only the coverage fact — `… stopped covering them: streamdeck/README.md` — while the route fact still passed.
  Reverting both restored 4/4.
- Full suite 109 Core + 29 Overlay + 139 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The full live check runs green on the guarded build

- `tools/verify-live.ps1` with no `-Scenario`, against the build from `073668b`: all four scenarios passed, 59
  assertions, no `FAIL` line, exit 0. This is the run the parked note had left outstanding — the previous full run
  predated the `OverlayHost.Build` split and the whole HTTP-test batch, so nothing had driven the real window and
  sockets since.
- `port-change` (24): the field moves the overlay to 51241 with no restart, 51234 stops answering,
  `settings.json` records it, a relaunch returns on 51241, Help lists the overlay on 51241 and shows nothing on
  51234, and a foreign listener on the *configured* port is named in the banner with Retry recovering.
  `crash-resume` (12): 2-1 survives a `Stop-Process` kill with no `OnExit` and the file is not deleted at startup,
  then RESET deletes it. `banner-retry` (11) still names the foreign holder and recovers on Retry. `leftover` (12)
  still leaves the windowed copy from pre-guard `1acddbd` alone and names its PID, then closes it and takes the
  port once its window is hidden.
- The two checks that mattered most here still bite: the Help window is read on a non-default port and asserts no
  stale `51234` (the one place a hard-coded overlay URL could hide), and the `leftover` scenario's worktree build of
  `1acddbd` succeeded, so the single-instance guard is checked against a genuinely older binary, not a mock.
- The run cleaned up after itself — `git status` clean, its temporary worktree gone, no listener on 51234, and the
  operator's `%APPDATA%\PoolScoreboard` restored with their own `settings.json`. Checks only: no version bump.

### 2026-11-27 — Every Stream Deck route's effect is read back through the payload

- The HTTP tests checked `score/home/add` and nothing else, so eleven control routes could have been no-ops (or moved
  the wrong side) with CI green and only a Stream Deck button to notice. All thirteen are now covered, each asserted
  through `/overlay/api/scoreboard/state` — the payload the pages render, not the manager's internals.
- Score controls are one theory over home/away × add/subtract with *both* sides arranged at one, so a no-op, the
  wrong side and a flipped sign are each distinguishable. Undo is arranged H, H, A so it has to remove the away point
  (the last), not just any point. The shooter control is asserted to flip and flip back. Ball groups are a theory over
  the four routes, after switching to 8-ball, asserting the named group *and* the complement on the other side. The
  ball toggle, the 400 for a ball number outside 1–15, new rack (clears the tracker, keeps the score) and reset
  (scores, groups and balls cleared, chosen game type kept) each have their own fact.
- Mutation-proved, then reverted: swapping the two subtract routes' sides failed both subtract cases
  (`Expected: 1 / Actual: 0` and the reverse), and making `shooter/toggle` a no-op failed with
  `Expected: False, Actual: True`. Reverting restored 29/29.
- Full suite 109 Core + 29 Overlay + 137 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The new stream and icon assertions are mutation-proved

- Broke the scoreboard stream's first frame (`Serialize` returning `"{}"`): the frame test failed naming all 23 paths
  the page reads (`raceToMode, home.raceToTarget, … visibility.winnerBannerVisible`). Broke the icon route
  (`Results.Bytes(Array.Empty<byte>(), …)`): `Assert.Equal() Failure: Collections differ` with `Expected: [137, 80, 78,
  71, 13, ···]  Actual: []`. Both reverted.
- New `AControlCallPushesTheNextStateOnTheOpenStream`: the stream was only tested at connect, but a page that never
  receives the second frame shows the score from connect time until it reloads. The test reads the first frame, calls
  `/api/control/score/home/add`, reads the next frame off the same body and asserts the score moved by one.
- Reading consecutive frames needed a small `EventFrames` reader: it keeps the bytes that arrived past the frame it
  returned (one read can span two frames), and scans bytes rather than text so a character is never decoded across a
  read boundary.
- Mutation-proved too: making the stream stop after its snapshot failed that test immediately rather than waiting out
  its 10 s timeout, because the response ends and the second read sees EOF.
- Full suite 109 Core + 15 Overlay + 137 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The stream's first frame and the icon's 200 are tested too

- Two gaps the HTTP tests left. The streams were only checked for status and content type, which is the wrong half:
  an `EventSource` page never requests `/overlay/api/scoreboard/state`, so what it renders comes from the first
  `data:` frame. Both streams now have their first frame read off the response, parsed, and held to the same `state.…`
  paths their pages read — the assertion walks the frame's own JSON, so a frame that is empty, malformed, or carrying
  the other page's payload fails.
- The icon route only had its 404 tested. `APlayerIconIsServedAsItsOwnBytes` now sets a real data URI through
  `SetPlayerDetails` and asserts 200, the stored mime type, and the exact bytes back.
- Reading a frame needs the body, which `HttpClient.Timeout` does not cover once headers have arrived with
  `ResponseHeadersRead` — so both stream cases carry their own 10 s `CancellationTokenSource` and still cannot hang a
  runner.
- Full suite 109 Core + 14 Overlay + 137 Controller, 0 warnings. Tests only: no version bump.

### 2026-11-27 — The overlay's routes and payload get an HTTP-level test

- New `PoolScoreboard.Overlay.Tests` (net8.0, `Microsoft.AspNetCore.TestHost`): the guards in `Controller.Tests`
  read source text and prove the strings agree, which cannot tell a working route from a registered one. These 12
  tests drive the real endpoints over HTTP with no socket bound — nothing to leave behind on a runner.
- `OverlayHost.Build` is the host with every page and endpoint mapped but nothing started; `Start` is that plus the
  loopback address and `app.Start()`. One mapping list serves the app and the tests, and the split is what makes
  `UseTestServer` possible without touching production wiring.
- Covered: all six pages/assets answer 200 with their content type; the scoreboard and cue-ball payloads carry every
  `state.…` path their pages read (the paths are extracted from the embedded assets the server actually serves, so
  renaming a DTO property fails with the path the page wanted); `home/add` moves the score the page renders; the
  cue-ball contact round-trips through the request and payload names the page uses; an unknown player 404s; the SSE
  route opens as `text/event-stream`.
- Mutation-proved, then reverted: `PlayerDto.Score` → `Points` failed with
  `the payload no longer carries them: home.score, away.score` (and took the canvas/control tests with it), and
  turning `/overlay/cueball` into `MapPost` failed with `Expected: OK, Actual: MethodNotAllowed`. Reverting restored
  12/12.
- Full suite 109 Core + 12 Overlay + 137 Controller, 0 warnings. Tests plus a no-behaviour-change split of
  `OverlayHost`: no version bump.

### 2026-11-27 — The live check's grip on the window's text is now a CI test

- `LiveCheckUiTextTests` (2 facts) covers what the parse check cannot: that the script is valid PowerShell says
  nothing about the text it looks for. It reads the literals the script hands UI Automation —
  `Invoke-WindowButton` labels (`Retry`, `START MATCH`), `Wait-WindowText` patterns and their `|` alternatives
  (`overlay is off`, `could not start`), `NameProperty` lookups (`Retry`, `Help`, `PoolScoreboard Help`) and
  `AutomationIdProperty` lookups (`OverlayPortBox`) — and fails if the Controller stops showing any of them. The
  literals come from the script, not from a list in the test, so the guard follows it; each extraction asserts it
  found something, so a rewrite of the script's helpers fails loudly instead of guarding an empty set.
- The first draft was too loose, and the mutation run showed it: it searched the Controller's sources for each word,
  so renaming the Retry button still passed — `Retry` survived in a `ToolTip` and in
  `Command="{Binding RetryOverlayCommand}"`, neither of which is a control name, and `overlay is off` survived in the
  same tooltip. Now control names must *equal* the value of an attribute that becomes one (`Content`, `Text`,
  `Title`, `Header`, `AutomationProperties.*`, `x:Name`), and waited-for phrases must appear in a `Text` value or a
  C# string literal — never in a comment or a tooltip.
- Mutation-proved, then reverted: renaming `Content="Retry"` to "Try Again", rewording the banner to "The overlay is
  not running:", and pointing the script at `'PortFieldBox'` produced
  `button label 'Retry'; element name 'Retry'; automation id 'PortFieldBox'` and `overlay is off`. Reverting restored
  2/2.
- Full suite 109 Core + 137 Controller, 0 warnings. Tests only, no behaviour change: no version bump.

### 2026-11-27 — The overlay's assets are held to "works with no network"

- `NoExternalOverlayAssetTests` (2 facts) covers the one rule in CLAUDE.md that CI never looked at: the overlay must
  render with no network, and nothing was checking the six files under `PoolScoreboard.Overlay/Assets`. An absolute
  URL anywhere in them now fails, and so does a scheme-less `//host/…` reference in an attribute, `url(…)`,
  `@import`, `fetch(` or `EventSource(` — that form has no scheme but still resolves off this machine.
- The rule is the whole scheme rather than a list of CDN hosts: no asset needs one today, so a host list would only
  be a thing to keep up to date. If a data-URI SVG ever needs `xmlns="http://www.w3.org/2000/svg"`, that namespace is
  an identifier no browser fetches and belongs in the test as a precise, documented exception.
- Mutation-proved, then reverted: a `fonts.googleapis.com` stylesheet in `scoreboard.html` failed naming the URL, and
  an `@import url(//cdn.example.com/reset.css)` in `cueball.css` failed naming the reference. Reverting restored 2/2.
- Full suite 109 Core + 135 Controller, 0 warnings. Tests only, no behaviour change: no version bump.

### 2026-11-27 — The five copies of an overlay path are now checked against each other

- `OverlayRouteTests` (2 facts). `Endpoints/*.cs` chooses the 26 routes; `HelpWindow.xaml` (13 URLs),
  `scoreboard.js`, `cueball.js` and `OverlayHostSession`'s health probe each spell paths again, and nothing connected
  them — a rename left CI green while the probe reported "overlay stopped serving" every 3 s, Help advertised 404s
  and the OBS pages retried forever. The guard reads the mapped routes and fails on any used path that is not one,
  comparing segment-wise: a route's `{number:int}`/`{id}` and the Help page's `N` placeholder match a single segment,
  everything around them must still line up. A second fact fails if one of those four sources stops naming a path at
  all, so the check cannot pass for the wrong reason.
- `OverlayLoopbackBindTests` (2 facts). The Overlay's `UseUrls("http://127.0.0.1:…")` is the only thing keeping this
  app off the network, and no live check could catch a change — they all connect from this machine. So: no wildcard
  (`0.0.0.0`, `AnyIP`, `http://+`, `http://*`, `https://*`, `[::]`) anywhere in the Overlay's sources, and a *string
  literal* handing Kestrel a loopback address. Literals rather than raw text matters: the class comment already says
  "127.0.0.1 only", and a comment must not be able to stand in for the address actually asked for.
- Both scan through a new shared `RepositorySources` (repository root walk, `bin`/`obj` filter, string-literal
  regex); `NoHardCodedOverlayAddressTests` was moved onto it with no change in what it checks.
- Mutation-proved, each reverted: renaming `/overlay/api/scoreboard/state` to `…/snapshot` failed the route guard
  with `OverlayHostSession.cs uses /overlay/api/scoreboard/state`; widening the bind to `0.0.0.0` failed both bind
  facts; a `/overlay/cue-ball` typo in `HelpWindow.xaml` failed the route guard naming the markup. Reverting restored
  6/6.
- Full suite 109 Core + 133 Controller, 0 warnings. Tests only, no behaviour change: no version bump.

### 2026-11-27 — Two guards: the overlay address can't be hard-coded, and the live check can't rot unnoticed

- `NoHardCodedOverlayAddressTests` (2 tests) fails if the Controller's own sources hard-code the overlay address or
  the default port. Markup is checked as raw text; C# only inside string literals, so `$"http://127.0.0.1:{Port}/…"`
  (the Help base URL and every banner message) passes while an address with a port baked in (`127.0.0.1:` followed
  by a digit) or a literal `51234` fails. Comments stay out of scope — they name both, and they are documentation
  rather than behaviour. Proven by mutation: a `$"http://127.0.0.1:51234"` in `GameViewModel` and a `Title="… 51234"`
  in `MainWindow.xaml` each failed their test, and reverting them restored 2/2.
- CI now parses `tools/verify-live.ps1` (`Parse the live-check script`, `shell: pwsh`). The script drives the real
  window and sockets, so it can never run on a runner; a syntax error would otherwise sit until the next manual run.
  On failure the step annotates the file, line and message and exits non-zero. The exact workflow block was run
  locally both ways: `tools/verify-live.ps1 parses.` (exit 0) on the real script, and
  `::error file=tools/verify-live.ps1,line=2::Missing ')' in function parameter list.` (exit 1) on a deliberately
  broken copy. The pre-push hook runs the same check when PowerShell is on PATH and says so when it is not, keeping
  the hook's "mirrors CI" promise true.
- Writing the step turned up a real bug in its first draft: `foreach ($error in $errors)` collides with PowerShell's
  read-only `$Error` automatic variable, so the loop threw instead of reporting. Renamed to `$problem` and re-tested
  before committing.
- Full suite 109 Core + 129 Controller, 0 warnings. Tests and CI wiring only, no behaviour change: no version bump.

### 2026-11-27 — The App port wiring gets tests, and App gets two lines shorter

- The last part of the port work that only the live check covered was in `App`: applying a saved port before
  anything binds, and writing the port in use when the profile is saved. Both now live in
  `Persistence/OverlayPortSettings`, extracted the way `MatchAutosave` was. `ApplySavedPort(profile)` normalizes and
  hands the port to the session; `RecordPortInUse(profile)` stamps the session's port onto a profile about to be
  written. `App` keeps what only it can know — the ordering, one call before `OverlaySession.Start` and one inside
  `SaveOperatorProfile` — and nothing else.
- `OverlayPortSettingsTests` drives both directions with a session that records what it was asked for and binds
  nothing: the saved port reaches the session, a theory covers the range (0, 80, 1023, 65536 → the default; 1024,
  51241, 65535 kept as given), a save records the port the session is on rather than the stale one in the profile,
  and the choice survives apply-then-save. Dropping the normalization from `ApplySavedPort` fails four of the ten, so
  they are not decorative.
- Verified live after the refactor, since this is the wiring a save and a relaunch go through:
  `verify-live.ps1 -Scenario port-change` still passes all 25 assertions — the app comes up on the port the file
  records, saves the one it served on, and Help lists it. Full suite: 109 Core + 127 Controller.
- Refactor plus tests, no behaviour change: no version bump.

### 2026-11-27 — The Help page and the saved port get CI tests

- Two things the live checks had been covering by hand are now asserted on every push. `HelpWindowTests` builds the
  real `HelpWindow` at 51241, reads its 13 URL lines back through the logical tree, and asserts every one carries
  that port and none carries 51234 — so a re-hard-coded address fails in CI, not only when someone remembers to run
  `verify-live.ps1 -Scenario port-change` on a non-default port. `OperatorSettingsStoreTests` round-trips 51241
  through `settings.json` and pins that a file written before the port was a setting (no `overlayPort` key) gives
  `OperatorProfile.DefaultOverlayPort`; the round-trip test it already had never set the port, so the contract was
  asserted nowhere.
- The window test needed two things that are easy to get wrong. A full `pack://` URI in a static initializer throws
  `UriFormatException` because the scheme is only registered once WPF has been touched, so the app's theme is loaded
  by its relative `/Assembly;component/` form. And a window's bindings do not resolve off a constructed-but-unshown
  window — the tree has to be loaded — so the test shows it at (-20000, -20000) with `ShowActivated` off, which gives
  it a handle without taking the desktop.
- Checked that the new test has teeth rather than trusting a green run: hard-coding 51234 back into one Help URL
  line makes it fail (12 URL lines instead of 13), then the line was restored.
- Tests, not product behaviour: no version bump.

### 2026-11-27 — The full live run catches one scenario leaking into the next

- Running `tools/verify-live.ps1` with no `-Scenario` failed three of the four: `port-change` leaves
  `overlayPort: 51241` in `settings.json`, and `crash-resume`, `banner-retry` and `leftover` all assume a Controller
  that opens on 51234 — so each of them launched a Controller already moved to another port and tested the wrong
  thing. The run is only useful as a whole if the scenarios cannot see each other's leftovers.
- Each scenario now starts from no saved `settings.json`: the runner deletes it before every one (the operator's own
  file is the backup taken at the start and restored on exit). That also removes the reset `port-change` carried,
  which only protected itself, and it makes the other three robust to an operator who has saved a port of their own.
- Verified live: the full run with no `-Scenario` now passes all four back to back — 25 assertions in `port-change`
  (`Help shows Scoreboard: http://127.0.0.1:51241/overlay/scoreboard` and `.../cueball`), then `crash-resume`
  answering on 127.0.0.1 and resuming 2-1, `banner-retry`, and `leftover`.
- Developer tooling only, so no version bump.

### 2026-11-27 — The port change becomes a live check, and Help is read on screen

- The port work above had only been proven by hand, in scripts that died with `%TEMP%`. `tools/verify-live.ps1
  -Scenario port-change` now repeats it: starting from no saved settings (so the field has the default to move away
  from), it moves the port from the OVERLAY PORT field to 51241 and asserts the overlay follows without a restart,
  that 51234 stops answering and that `settings.json` records the choice; it kills and relaunches and asserts the
  saved port comes back; it opens Help and asserts the page lists `http://127.0.0.1:51241/overlay/scoreboard` and
  nothing on 51234; then it holds 51241 with a foreign listener and asserts the banner names the *configured* port
  (not the default), offers Retry, and that Retry serves 51241 once the port is free.
- That closes the one gap the port change left: the Help page's URLs had never been read on screen. Doing it needed
  two things the script now carries. UIA's `Invoke` on the button that opens the modal Help window does not run its
  command reliably, so the window is raised the way the operator raises it — minimize and restore to take the
  foreground, focus the button, press space. And the dialog is an automation child of the Controller as often as a
  sibling of it, so it is looked for in both places; searching only the desktop children is what made every earlier
  attempt look like "the window never opened" while Win32 could see it.
- The foreign listener is a shared helper now (`Start-ForeignHolder`, also used by `banner-retry`), and the port
  helpers take the port they watch, so one scenario can work on two. `crash-resume`, `banner-retry` and `leftover`
  were re-run after the refactor.
- Reviewed with fresh eyes after the first green run and cut what the run had made unnecessary: the UIA `Invoke`
  retry behind the keyboard path (which proves reliable once the window has the foreground), the `AppActivate`
  belt-and-braces, two banner assertions that duplicate `banner-retry`'s (the advice rule and that Retry is
  offered — pressing it already proves it), and the magic sleeps, which are now `WaitForExit`.
- Developer tooling only, so no version bump.

### 2026-11-27 — The overlay port is the operator's, not a constant

- 51234 was hard-coded: another program holding it left the overlay and the Stream Deck API dead for the whole
  session, with a banner that could only name the holder. The port is now a setting — an **OVERLAY PORT** field in
  the window's top bar (1024–65535) and a value in `settings.json`.
- `OperatorProfile.OverlayPort` owns the default (51234), `IsUsablePort` and `NormalizePort`; it lives in the profile
  because it is the operator's choice for this machine, not part of a match. `App` hands it to the session before
  anything binds and writes what the session is actually using on every save. A settings file without the value, or
  with one that cannot be bound, falls back to 51234 rather than failing to start.
- `IOverlaySession` gained `Port` and `SetPort`: changing the port stops a running host (a listening socket cannot be
  moved) and clears the failure reason, because the old reason names a port the app no longer uses. The window's
  `OverlayPort` property rebinds and saves on change; a value outside the range snaps back to the port in use instead
  of leaving the field advertising something that was never tried. `OverlayHostSession`'s probe, banner texts and
  leftover-controller lookups all follow the current port.
- The Help window's URLs are built from the port now (`HelpWindow(overlayBaseUrl)` and one `OverlayBaseUrl` binding
  with a `StringFormat` per line), so it cannot list an address the app is not serving on. README and the
  `streamdeck/` setup guide say 51234 is the default and to substitute the configured port.
- Tests (new): `OperatorProfileTests` covers the default, the accepted range and the fallback; `OverlayHostSessionTests`
  covers a failed start re-reported on the newly set port, `SetPort` clearing the old reason, and a serving host being
  stopped by the move; `GameViewModelTests` covers the field rebinding and saving, and an unusable port snapping back.
- Verified live: changed the port to 51241 in the running Controller, the banner cleared, the overlay answered on
  51241 and no longer on 51234, `settings.json` recorded 51241, and a relaunch came up on it. Pointing a second
  Controller at a port a foreign listener held showed that port in the banner.
- Version 0.26.0 → 0.27.0.

### 2026-11-27 — The live checks become a script instead of temp-folder history

- The three things no unit test reaches — a mid-match crash resuming, the overlay banner and its Retry, and the
  leftover-Controller port rule — had only ever been proven with throwaway scripts in `%TEMP%` (`uia-click.ps1`,
  `hide-window.ps1`, `win-mode-retry.ps1`, `pool-block.ps1` ...), which nobody else could run and which died with the
  folder. They are now one script, `tools/verify-live.ps1`, with a scenario per check and a `-Scenario` switch.
- `crash-resume`: starts a match, scores 2–1 over the control API, waits out the debounce, asserts the snapshot holds
  those scores, kills the process with no `OnExit` (that is the crash), relaunches and asserts the overlay serves 2–1
  again *and* that the resume did not delete the file it read, then asserts RESET deletes it.
- `banner-retry`: holds 51234 with a `TcpListener` in another process, launches the Controller, asserts the window says
  the overlay is off, names the port, offers Retry and does *not* give the close-that-window advice meant for this
  app; frees the port, presses Retry and asserts the overlay serves and the banner is gone.
- `leftover`: builds a Controller from `1acddbd` (before the single-instance guard) in a temp git worktree and runs it.
  The current build must refuse to close it while it has a window — asserting the process is still alive and the
  banner carries "Close that Controller window, then choose Retry" — then hiding its window (handle 0) and pressing
  Retry must close it and take the port. Both halves of the rule in one run.
- Safety, because this drives the real app over the operator's own `%APPDATA%`: the profile folder is copied first and
  restored afterwards, only processes the script started are stopped (never by name), the port must be free to start
  rather than some holder being killed, and the worktree is removed. Each assertion prints an `ok` line; a failure
  names the scenario and assertion and the script exits 1.
- Two bugs the repeatable version exposed: git writes progress to stderr, which becomes a terminating error under
  `$ErrorActionPreference = 'Stop'` (one helper runs native commands and reports the exit code instead), and an
  interrupted `git worktree add` leaves a locked registration `git worktree remove` refuses — cleanup now unlocks,
  deletes the folder and prunes.
- Verified by running it three times: the first full run found the git/worktree bugs (both fixed); after that all
  three scenarios passed in one run, then again after the review pass below. `%AppData%\PoolScoreboard` comes back as
  it was, no worktree is left registered and no Controller is left running.
- Review pass, once it was working: the exe existence check now runs before `Resolve-Path`, so a missing build prints
  "run dotnet build first" instead of a raw resolver error; three copies of "stop the Controller and wait for the port"
  are gone, since the per-scenario teardown already does exactly that; the duplicated teardown in the outer `finally`
  is gone for the same reason; and the foreign-listener script is deleted in the outer `finally` rather than at the end
  of a scenario that could fail before reaching it. The leftover scenario also asserts the hidden window's handle is
  zero, since "windowless now" is the precondition the rest of it depends on.
- No version bump: developer tooling, nothing the shipped app changes.

### 2026-11-27 — End-cap icons are written the way the files that name them are

- The icons under `icons\` were the last in-place write: `File.WriteAllBytes` straight onto the final name, so a
  power cut mid-write left a truncated image that `settings.json` or `roster.json` still pointed at — a broken end
  cap the overlay would serve and nothing would detect.
- `DurableFile` now has `WriteAllBytes`, sharing one private write with `WriteAllText`; `OperatorSettingsStore`'s
  icon write and `PlayerRosterStore.SetIcon` both use it. Every saved file in the app now goes: write the temporary
  name, flush it to the disk, move it into place.
- Tests: `WriteAllBytes` puts exact binary bytes on the disk (including `0x00`/`0xFF`) with no `.tmp` left, replaces
  a 4 KB icon with a 3-byte one without leaving a tail, and the two stores' "leaves no temporary file behind" tests
  now cover the icon they save as well as the JSON.
- Version 0.25.0 → 0.26.0.

### 2026-11-27 — The profile files get the same flushed write as the match

- `settings.json` and `roster.json` had exactly the gap `match.json` just lost: `File.WriteAllText` to a temporary
  file, then a move, with nothing asking the OS to put the bytes on the disk. A killed process kept the previous
  file, but a power cut could publish a name whose contents were still in the cache — a half-written profile or
  player list, read back as `.corrupt.json` on the next launch.
- Rather than a third copy of the flush block, the write lives in `Persistence/DurableFile`: encode, write under
  `path + ".tmp"`, `Flush(flushToDisk: true)`, then move. `MatchStateStore`, `OperatorSettingsStore` and
  `PlayerRosterStore` all use it, so the three files cannot drift apart on this again. The rename's metadata is
  still left to NTFS; the guarantee is about the contents.
- Tests (3 new, `DurableFileTests`): the text lands exactly as given (UTF-8, no BOM, length checked in bytes), no
  `.tmp` is left, replacing a 5 KB file with a short one leaves no tail, and a write into a missing folder throws
  an `IOException` so a store's `TrySave` reports a failed save instead of a silent success. The existing store
  round-trip tests now run through it. The match test's length check moved to `Encoding.UTF8.GetByteCount` so it is
  right for non-ASCII content too.
- Not covered: the icon files are still written in place with `File.WriteAllBytes` — not atomic at all, so an
  interrupted icon write can leave a truncated image the roster points at. Separate fix, noted in CLAUDE.md.
- Version 0.24.0 → 0.25.0.

### 2026-11-27 — The saved match survives a power cut, not just a killed process

- `MatchStateStore.TrySave` serialized straight through `File.WriteAllText` and then moved the file into place: a
  process kill was safe (the previous snapshot stayed whole, and the live check killed the app and resumed 2–1), but
  nothing ever asked the OS to put the bytes on the disk. After a power cut the rename could be recorded while the
  contents were still in the cache — `match.json` present, empty or half written, and the match gone.
- The snapshot is now written through a `FileStream` and `Flush(flushToDisk: true)` before the move publishes it, so
  the name cannot point at bytes that are not on the disk yet. The rename itself is metadata, which NTFS journals
  rather than anything this code can flush; the guarantee is about the snapshot's contents.
- Test (1 new): `TrySave_LeavesTheWholeSnapshotOnDisk_SoAFreshReadLoadsIt` reopens the published file through a
  handle of its own with no sharing, asserts its length is exactly the serialized payload's, parses it back with all
  15 balls and leaves no `.tmp`. The flush call is not observable from a test — what is pinned is the published file
  being complete — so power-loss tolerance remains an argument plus the live process-kill proof, not a measurement.
- Version 0.23.1 → 0.24.0 (a durability change in behaviour, the same bucket as the corrupt-file and leftover-port
  fixes).

### 2026-11-26 — Crash-safety has tests instead of a hand-run

- The match autosave — debounce timer, `OnExit` snapshot, delete when back at setup, resume, unreadable file — lived
  in `App`, so a live run was its only proof. It is now `Persistence/MatchAutosave`, taking a `GameManager`, an
  `IMatchSnapshotStore` (which `MatchStateStore` implements) and an optional delay: the real timer can be driven with
  a 40 ms delay, and a store that counts writes replaces watching a file's timestamp.
- `App` keeps only the wiring — it builds one after `SharedGameManager` exists, calls `Restore()` where
  `RestoreMatch()` was, and `SaveNow()`/`Dispose()` in `OnExit`.
- Watching starts at `Restore()`, not in the constructor. A first cut subscribed on construction, which is before
  `OnStartup` applies the operator profile; those `ApplyTo` calls fire `GameStateChanged` five times while the match
  is still at setup, so the timer they armed would run `SaveNow()` → `Delete()` — deleting `match.json` in the 500 ms
  window before `Restore()` read it, and losing the resume it was there to perform. Starting to watch at the resume
  removes the race and also stops a fresh launch scheduling a pointless delete. Dropped the `_disposed` flag with it:
  `Timer.Dispose` and `-=` are both idempotent, so it guarded nothing.
- Tests (8 new): a 20-point burst is one write carrying the latest score; a reset is one delete and no write; the
  exit snapshot writes immediately despite a 30 s delay; a change after `Dispose` writes nothing; a profile applied
  before `Restore()` leaves the saved match on disk and the resume then finds it; a saved 8-ball split match comes
  back with its scores, groups and balls; a fresh install stays at setup; a hand-broken `match.json` leaves the game
  at setup and is kept as `match.corrupt.json`.
- Mutation check: replacing the timer re-arm with an immediate `SaveNow()` fails four of them (burst, reset, exit and
  dispose), so they pin the debounce instead of restating it.
- Verified live against the real app: START MATCH plus two home points produced one 241-byte `match.json` with
  `"homeScore": 2`; `/api/control/match/reset` deleted it; `Stop-Process -Force` (no `OnExit`) then a relaunch served
  2–0 from the restored snapshot.
- Build 0 warnings; 200/200 tests (97 Core + 103 Controller). No version bump: no behaviour change.

### 2026-11-26 — The banner says what to do about the window it cannot close

- A Controller that still has a window is left running by design, but the banner only named it — the operator had to
  work out that closing that window is what frees the port. It now ends with "Close that Controller window, then
  choose Retry to take the port back." The sentence is built from the same `StaleController.Observation` the close
  attempt made, so the banner and the decision cannot disagree about who holds the port; it appears only for another
  copy of this app with a window — a windowless leftover has already been dealt with, and another program's window is
  not ours to instruct on.
- `DescribeFailure` is separated from the session (static, taking the port, the owner description and the
  observation) so the wording is asserted without a socket: a windowed Controller gets the advice, a windowless
  leftover and another program do not, and nothing listening still says the port could not be taken.
- The banner's text block now wraps instead of trimming with "…", because two sentences do not fit the one line the
  old message needed; `Observation` carries the PID so the message and the decision name the same process.
- Build 0 warnings; 193/193 tests (97 Core + 96 Controller). Version 0.23.1 (UI copy).

### 2026-11-26 — The leftover signal, checked rather than assumed

- Review of the window-aware leftover close. `Process.MainWindowHandle` is the right signal: it enumerates the
  process's visible top-level windows without sending it a message, so a minimized Controller (proved live:
  `iconic=True` with its handle intact) and a hung one both still count as windowed and are left alone, while a
  hidden window counts as none — which is the only case the port is taken back from. A packaged build would report
  its exe name the same way, since this app is unpackaged.
- Two things were wrong. An unreadable process — gone, or protected by a higher integrity level — used to fall
  through as "no window", so the app would try to close something it could not see and log that it was doing so;
  "cannot tell" is now its own answer, nothing is closed on it, and the banner goes on naming the holder. And the
  name came from one `Process` open and the window from another, so the holder exiting in between could have the
  second look describe a recycled PID; both now come from one `Observe(pid)` snapshot, and `TryClose` re-checks the
  name on its own handle before killing.
- The log only states what happened now: "closed it" is written after the close and after the exit was waited for, a
  holder that refused to close says so, and the old "closing it …" line that ran before the attempt is gone.
- Trimmed: `PortOwner.FindOwner`/`Owner` went away again — nothing needed the name and the PID from two places — so
  `Describe` is back to its single lookup and the session asks `PortOwner` only for the PID.
- Tests: `Observe_*` covers one snapshot, a real window, no window and an unreadable PID; `TryClose_*` covers the
  real kill and the recycled-PID guard (a mismatched name leaves the process running). Build 0 warnings; 190/190
  (97 Core + 93 Controller).
- Verified live against the pre-guard build on the port as PID 14544: minimized (handle 4 327 624, `iconic=True`) →
  Retry logged "still has a window; leaving it alone." and 14544 kept serving; hidden (handle 0) → Retry logged "was
  held by a leftover … closed it so the overlay can start.", closed it, and the new PID served 200 with the banner
  cleared. Version stays 0.23.0: this is a correction to the same unreleased feature.

### 2026-11-26 — The overlay banner is tested, and a leftover Controller no longer keeps the port

- `GameViewModel` now depends on `IOverlaySession` instead of the concrete `OverlayHostSession`, so the top bar's
  banner and Retry can be driven with no socket. `OverlayBannerTests` uses a fake session: the reason the session
  reports is exactly what the window shows (the view model does not re-word it), Retry goes back to the session and
  clears the banner when the start succeeds, and a retry that fails again keeps the session's new reason.
- The dispatcher hop is asserted, not just observed: a real `Dispatcher` runs on its own STA thread, `Stopped` is
  raised from the test thread, and the test checks the banner's `PropertyChanged` arrived on the dispatcher's thread
  and not the reporting one. Before this, only a hand-run outage proved that.
- A leftover Controller on `127.0.0.1:51234` used to make the banner permanent — its Retry could never win, because
  the holder has no window for the operator to close. `OverlayHostSession` now closes such a holder and retries the
  bind once (`Diagnostics/StaleController`, using `PortOwner.FindOwner`), but only when it runs this app's own
  executable **and shows no window**. A copy that still shows a window is somebody's session — an older build in
  use, or an instance that was never shut down — so it is left running and only named; closing it would end their
  window mid-match. Anything that is not this app, and this process itself, are never targets either.
- Verified live, both ways, against a pre-guard build (`1acddbd`, no single-instance mutex) holding the port as PID
  18476. With its window up, this build logged `… which still has a window; leaving it alone.`, kept 18476 running
  and showed `The overlay is off: 127.0.0.1:51234 is held by PoolScoreboard.Controller (PID 18476).` with its Retry
  button. Hiding that window and pressing Retry logged `… is held by a leftover PoolScoreboard.Controller (PID
  18476); closing it so the overlay can start.`, closed 18476, bound the port as the new PID, served
  `/overlay/api/scoreboard/state` with 200 and cleared the banner.
- Build 0 warnings; 188/188 tests (97 Core + 91 Controller).

### 2026-11-26 — The window's startup state is testable, and tested

- `GameViewModel` built its own `PlayerRosterStore` (reading `%AppData%`) and read `Application.Current` for its
  dispatcher and its dialogs' owner, so nothing about what the window shows could be asserted. There is now one
  internal wiring constructor taking the roster store, dispatcher and owner; `MainWindow`, its only producer, passes
  itself and its dispatcher. A null dispatcher means "no UI thread", so state handlers run inline, which is what a
  test wants. It is internal so no caller can leave the dispatcher out and end up writing bound state from a Kestrel
  control thread — the convenience public overload it replaced had no callers left. The view model no longer reads
  `Application.Current` at all (the flag picker's owner came from it too, which is why that method stopped being
  static).
- Tests: `GameViewModelTests` builds the view model with a roster store in a throwaway folder, no dispatcher and no
  window. A fresh launch must stay on 9-ball (a state at setup carries the 8-ball enum default, which is not a
  choice anyone made), and a resumed 8-ball match must come up on the live view with its restored scores, its
  `Solids`/`Stripes` groups, the 7+7 group layout, the single centre 8-ball and no numeric row.
- Re-introducing the unconditional "take the choices from state" line makes the first of those fail with
  `Expected: NineBall / Actual: EightBall`, so the test guards the regression rather than restating the code.
- Build 0 warnings; 171/171 tests (97 Core + 74 Controller).

### 2026-11-26 — A crash mid-match no longer costs the scores

- A match lived only in memory, so a crash or a forced restart mid-stream lost the scoreboard with it — the app
  already had crash hooks precisely because it can die. `App` now subscribes to `GameStateChanged` and re-arms a
  pool timer, so the burst of changes a point produces becomes one small `match.json` write 500 ms later (never
  on the UI thread: the event arrives inside `GameManager`'s lock, often from the Stream Deck's HTTP calls); a
  final snapshot is written in `OnExit`. A state back at setup deletes the file, so a reset match is not resumed.
- `Core.Persistence.ResumableMatch` captures what a resumed overlay would otherwise get wrong: scores, game type
  and Race-To mode, ball groups, pocketed balls and whose turn it is. The players' names, Race-To targets and
  artwork are not duplicated — the operator profile carries them and is restored first, which is what the scores
  are judged against.
- `GameManager.RestoreMatch` puts a saved match back atomically: scores floored at zero, ball numbers outside
  1-15 dropped, ball groups only on 8-ball, the winner recomputed from the scores instead of trusted from the
  file, and the undo history cleared — the points it would undo are no longer on screen, so the first undo after
  a restart does nothing rather than removing a point the resumed match never recorded.
- `GameViewModel` takes the game type and Race-To mode from state — but only when a match was actually resumed,
  so a resumed 8-ball match shows its groups and its ball layout — and fills the live view from the restored
  snapshot, because no event fires until the operator touches something. A state at setup holds the 8-ball enum
  default, which is not a choice anyone made, so a fresh launch keeps the screen's own 9-ball default. Restore
  is automatic, not prompted: RESET MATCH returns to setup and clears the file.
- `Persistence/MatchStateStore` writes through a temporary file and moves it into place, as the other stores do,
  and serializes its saves and deletes: the debounce timer and `OnExit` can both reach it when a point is scored
  just before the app closes, and two writers sharing one temporary file would lose one of the snapshots.
  An unreadable `match.json` is kept as `match.corrupt.json`; a file written by another version is left where it
  is and ignored, so a newer build can still read it.
- Tests: Core covers capture before a match starts, a full capture/restore round trip, winner recomputation with
  junk ball numbers and a negative score, and the cleared undo history; the Controller store covers round trip,
  delete (including when there is nothing to delete), the preserved corrupt file and the version mismatch.
- Build 0 warnings; 169/169 tests (97 Core + 72 Controller).

### 2026-11-26 — An overlay that dies mid-session shows the banner again

- The banner only reflected startup and manual retries: a host that came up and then stopped serving left the
  window advertising a dead overlay for the rest of the match. `OverlayHostSession` now probes the running
  host's `/overlay/api/scoreboard/state` every 3 s (2 s timeout) and, after a confirming retry 250 ms later
  fails too, reports `The overlay stopped serving on 127.0.0.1:51234.` in the same top-bar banner, with the
  same **Retry** that starts the host again.
- The probe rather than `IHostApplicationLifetime.ApplicationStopped`: the host is started with `Start()`, not
  `Run()`, so nothing stops it when its stopping token is cancelled — a listener fault would never produce that
  event. Probing the endpoint also catches a host that is still bound but no longer answering.
- A round can outlast the interval (two 2 s timeouts plus the pause), so a tick that arrives while a round is
  still running is skipped instead of stacking more requests on a host already suspected of being down.
- A stop the app asked for is not a failure: `Stop` disables the timer before the host goes down, and a probe
  already in flight is ignored because the session no longer holds that host by the time it reports.
- The dead host is stopped and disposed before the event is raised, so the port is already free when the
  operator's Retry arrives, and the stop leaves one `Trace` entry in `controller.log`.
- The view model subscribes to the session's new `Stopped` event and hops to the WPF dispatcher before
  refreshing the banner, the same way game-state events already do.
- Tests: a real Kestrel host is stopped out from under the session without calling `Stop` — the session
  reports the port, and Retry serves again on the same port; a host left serving through several probes raises
  nothing, and a plain `Stop` leaves no reason; the existing port-taken/retry test still covers startup.
- The Controller test assembly now runs its classes one at a time: several of them attach and detach
  process-wide `Trace.Listeners` while `TraceLogFileTests` enumerates that collection, which made it fail
  intermittently with "Collection was modified" — unrelated to this feature, but it had to stop flaking for the
  suite to mean anything.
- Build 0 warnings; 160/160 tests (93 Core + 67 Controller).

### 2026-11-26 — A dead overlay is visible in the window, named, and retryable

- A failed overlay start was only a log line: the window kept showing overlay URLs that answered nothing, and
  the only way back was to restart the whole app. `OverlayHostSession` now owns the host and the reason it is
  not running, and the main window's top bar shows that reason (visible on both the setup and live screens)
  with a **Retry** button that starts the host again.
- The reason names the process on the port: `Diagnostics/PortOwner` reads the listener table through
  `GetExtendedTcpTable` (no managed API maps a port to a process) and formats "PoolScoreboard.Controller
  (PID 21940)", falling back to the bare pid, or to a generic message when nothing listens. The same name is
  added to the startup error in `controller.log`.
- `OverlayHostRunner.Start` takes an optional port (tests use a throwaway one) and the retry path was verified
  to free the port on stop. The Retry button is a no-op while the host is already running.
- Tests: `PortOwnerTests` binds a listener in-process and asserts the lookup returns this process;
  `OverlayHostSessionTests` holds a port with a `TcpListener`, asserts a failed start reports the port and
  owning pid, then releases it and asserts Retry starts a real Kestrel host and stop releases it.
- Build 0 warnings; 158/158 tests (93 Core + 65 Controller).

### 2026-11-26 — A second Controller launch brings the running window forward and exits

- Two copies of the app shared `%AppData%\PoolScoreboard` (settings and roster are last-writer-wins) and both
  wanted 127.0.0.1:51234, so the second could not host its overlay and could overwrite the first's saved setup.
  `SingleInstanceGuard` now holds a session-scoped named mutex; a launch that finds it taken signals a named
  auto-reset event, which the running instance listens on and turns into `Activate()` — restoring a minimized
  window, with a topmost flick to raise one that is behind another app — then logs "Another PoolScoreboard
  Controller is already running…" and shuts down.
- The duplicate exits through `OnExit` without restoring or saving the profile: saving there would replace the
  running instance's settings with defaults, so `OnExit` has an explicit early path that only closes the log.
  The guard is created right after the log attaches, so the exit reason is in `controller.log`.
- The activation callback runs on a pool thread, so it checks that the dispatcher has not begun shutting down
  and that the window is still loaded before posting: a signal arriving as the Controller closes is dropped
  instead of throwing into a closed window or a dead dispatcher.
- Election is `Local\`-scoped: another Windows session cannot raise this session's window, and this is a
  single-operator console. The kernel object disappears with its last handle, so a crashed Controller leaves no
  stale lock; if the running instance has not created its event yet, the duplicate retries for up to 500 ms and
  then exits anyway.
- Tests: a second guard is refused and wakes the first, a released guard lets the next launch become primary,
  and a duplicate whose activation event does not exist still exits instead of throwing. Window activation
  itself is WPF-only and was checked by hand.
- Build 0 warnings; 156/156 tests (93 Core + 63 Controller).

### 2026-11-26 — A rejected roster keeps its artwork too

- The recovery path from the previous entry preserved `roster.corrupt.json` but left its icons in `icons\`, where
  the next roster save pruned them as orphans — the preserved entries pointed at artwork that no longer existed.
  `PlayerRosterStore.Load` now moves every `icons\roster-*` file into `roster.corrupt.icons\` (same file names)
  right after preserving the JSON, and says so in the warning. Recovering a roster means renaming
  `roster.corrupt.json` back to `roster.json` and moving the files from `roster.corrupt.icons\` into `icons\`.
- Only runs when the JSON itself was moved aside, and each icon is moved independently: one that cannot be moved
  is left for the usual pruning instead of failing the load. The files are moved rather than copied, so startup
  does not duplicate up to 1.5 MB per saved player.
- Tests: the corrupt-roster test now also asserts the icon left `icons\` for the archive and is named in the log;
  two more cover the save that used to prune the artwork and a locked icon that must not break the fallback.
- Build 0 warnings; 153/153 tests (93 Core + 60 Controller).

### 2026-11-26 — A rejected settings or roster file is kept for recovery

- `OperatorSettingsStore.Load` and `PlayerRosterStore.Load` used to leave an unreadable `settings.json` or
  `roster.json` in place after the warning, where the very next save replaced it with defaults — so the setup
  the operator had was gone exactly when they most needed it back. Both now move the rejected file to
  `settings.corrupt.json` / `roster.corrupt.json` (replacing an older rejected copy) before falling back, and
  the warning names the file that was kept. A file that cannot be moved — still held by whatever made the read
  fail — stays where it is and the warning is unchanged.
- Tests: the corrupt-file read tests now assert the original path is gone, the `.corrupt.json` copy holds the
  original bytes and the log names it; two more cover a second rejection replacing the earlier copy and a file
  locked with no sharing, where the preserve step must fail quietly and the load still fall back.
- Known gap (closed by the next entry): roster icon files were not moved with the JSON, so the next roster save
  pruned artwork no saved player referenced.
- Build 0 warnings; 151/151 tests (93 Core + 58 Controller).

### 2026-11-26 — Crashes and unreadable settings leave evidence in controller.log

- Unhandled exceptions now reach the log: `App.OnStartup` subscribes to `DispatcherUnhandledException`,
  `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException`, each recording through the new
  `Diagnostics/UnhandledExceptionLog` (source, exception type and message, stack trace, inner exceptions) as a
  `TraceError`. None of the handlers marks the exception handled, so the app still fails exactly as it did —
  the difference is that the log now ends with *why* instead of stopping at the last warning. A dispatcher
  failure reaches the CLR as well, so the AppDomain handler skips the exception the UI handler already
  recorded: one crash writes one entry, while a different thread's failure still gets its own.
- `OperatorSettingsStore.Load` and `PlayerRosterStore.Load` used to return defaults/empty on a `JsonException`,
  `IOException` or `UnauthorizedAccessException` without a word, so a hand-edited or truncated `settings.json`
  looked like a fresh install and the next save replaced it. Both now log "Could not read the operator
  settings/player roster: …" and still fall back, so a bad file cannot block startup.
- Settings writes get the treatment the roster already had: `OperatorSettingsStore.TrySave` logs
  "Could not write the operator settings: …" and returns false, and `App.SaveOperatorProfile` calls it instead
  of swallowing the exception. A save that silently did not happen now says so.
- Tests: three for the crash entry (type/message/stack, inner exceptions, and the UI-then-AppDomain duplicate
  being suppressed) against a real `TraceLogFile`, the read tests for both stores now also assert the warning
  line, and one for the settings save (a failure reports and logs instead of throwing).
- Build 0 warnings; 149/149 tests (93 Core + 56 Controller).

### 2026-11-26 — Overlay host errors reach the log, and a taken port no longer kills startup

- New `PoolScoreboard.Overlay/Diagnostics/TraceLoggerProvider` forwards the host's `ILogger` records at Warning
  and above to `Trace` — errors as `TraceError`, with the exception type and message appended — registered
  in `OverlayHost.Start` next to the existing minimum level. Until now Kestrel's failures and endpoint faults
  went only to the Console and Debug providers, and a WPF process has no console, so a control-API 500 or a
  failed bind left no evidence anywhere.
- `OverlayHostRunner.Start` returns `IHost?` and catches a bind failure (`IOException`/`SocketException`,
  including one wrapped in an `AggregateException`), tracing "Overlay host could not start on
  127.0.0.1:51234: …" and letting the app open without the overlay. Previously that exception escaped
  `App.OnStartup`, so a leftover Controller holding the port meant no window, no log line and no explanation.
- Deliberately narrow: only IO/socket failures are absorbed; any other exception still surfaces rather than
  being disguised as "couldn't start".
- Tests: three for the provider (warning keeps its category, error carries the exception and reads as Error,
  Information/Debug are dropped) and one for the start path that holds the port with a `TcpListener`, asserts
  `Start` returns null and that the log names the port and the reason.
- Verified live in the real app: one instance bound 51234 and served state 200, then a second was launched — it
  opened its window and logged both `Microsoft.Extensions.Hosting.Internal.Host: Hosting failed to start
  [IOException: Failed to bind to address http://127.0.0.1:51234 …]` (the bridge working) and `Overlay host
  could not start on 127.0.0.1:51234: …` (the new guard), while the first kept serving 200.
- Build 0 warnings; 145/145 tests (93 Core + 52 Controller).
- Known gap: a failed start is only logged — the Controller still shows the overlay URLs in Help as if they
  worked, and there is no retry short of restarting with the port free.

### 2026-11-26 — controller.log can be read while the Controller runs

- `TraceLogFile` used to hold one writer open for the whole session, so a reader that asks for the ordinary
  `FileShare.Read` — `File.ReadAllText`, and plenty of editors — got a sharing violation until the app
  exited. Each line is now opened, appended and closed with `FileShare.ReadWrite | FileShare.Delete`, so no
  handle outlives a single write: the log reads normally mid-session, and a crash cannot leave a locked file.
- Cold cost is one open/close per line, which is irrelevant at the volume this log sees (warnings only), and
  the lock around writes stays so rotation or a second instance can never interleave a half line.
- The header line lost its duplicated timestamp (`--- Controller started ---`), since every line is stamped.
- Fixed while verifying: Trace raises a warning as a `Write` prefix ("… Warning: 0 :") and then the message
  through `WriteLine`, so every warning had been producing a stray half-line above it. The prefix is now
  buffered and emitted with its message — the live log reads
  `2026-11-26 15:31:58 PoolScoreboard.Controller Warning: 0 : VERIFY shutdown probe` on one line.
- Tests: a new one reads the log with plain `File.ReadAllText` while the listener is still attached; the
  end-to-end shutdown-warning test dropped its `FileShare.ReadWrite` workaround and now reads the same way.
- The buffered warning prefix is bounded (512 characters): a `Write` with no `WriteLine` behind it is written
  out on its own instead of accumulating for the life of the process or gluing itself to an unrelated later
  line. Tested both ways — the fragment reaches the file, and the next warning does not carry it.
- Verified in the running Controller: the log reads with a plain reader mid-session, a warning written during
  `OnExit` (a temporary probe, then removed) was on disk after the process exited, and the file deleted
  cleanly afterwards.
- Build 0 warnings; 141/141 tests (93 Core + 48 Controller).

### 2026-11-26 — End-to-end coverage for the shutdown warning reaching the log

- One test joins the two halves that were only tested apart: a hung host (its stop never completes) goes
  through `OverlayHostRunner.StopAndDispose` with a real `TraceLogFile` attached, then the log file is read
  back *while the listener is still attached* — in a real shutdown the process exits right after, so a line
  buffered only in memory would be lost. The same test asserts the call still returns `false` inside its
  bound (under two seconds for a 100 ms timeout plus the settle margin), which is what stops a hung host from
  turning the log listener into a hang.
- Build 0 warnings; 139/139 tests (93 Core + 46 Controller).

### 2026-11-26 — Cap controller.log and rotate the previous run

- `TraceLogFile.Attach` now checks the log's size before opening it: over 1 MiB, the file moves to
  `controller.old.log` (replacing whatever previous run was there) and a fresh log starts. Keeping exactly
  one previous run is the point — the cap exists so a long-lived install cannot accumulate an unbounded
  file, not to bound any realistic session.
- Rotation failure is not fatal: if the move is blocked, the session appends to the large log instead.
  Losing the log or refusing to start would both be worse than an oversized file.
- Three tests (`TraceLogFileTests`) use a small cap so the fixtures stay tiny: an oversized log moves to
  `controller.old.log` and the new session starts clean, a second rotation discards the older previous run,
  and a log under the cap is appended to with no previous-run file created.
- Verified in the running Controller: a 1.1 MiB `controller.log` became `controller.old.log` on launch with a
  fresh 55-byte log beside it, and the next launch appended without rotating again.
- Build 0 warnings; 138/138 tests (93 Core + 45 Controller).

### 2026-11-26 — Trace output goes to a log file

- `Diagnostics/TraceLogFile` is a `TraceListener` that appends to `%AppData%\PoolScoreboard\controller.log`,
  opening with a timestamped "Controller started" line so runs can be told apart. `App` attaches it first in
  `OnStartup` and disposes it last in `OnExit`, which is what puts the overlay host's give-up warnings
  somewhere readable after the process is gone. Writes are locked and flushed per line, since the last
  warning is raised from a background thread during shutdown.
- It never throws: an unopenable log (permissions, or a folder sitting where the file should be) leaves the
  listener attached but silent, and a failed write loses that line rather than the app. Logging is
  diagnostics — it must not be able to break startup or exit.
- Four tests (`TraceLogFileTests`) write real files in a temp folder: a `Trace.TraceWarning` reaches the
  file with its timestamped start line, a second session appends instead of truncating, disposing both
  stops listening and releases the handle (the file can be deleted), and an unopenable path stays quiet.
- Verified in the running Controller: `controller.log` is created on startup with the session header and is
  closed cleanly at exit. The warning path itself is covered by the unit tests, not triggered live — forcing
  sealed-host failure needs a hung host, which is exactly what the give-up path exists to avoid in production.
- Build 0 warnings; 135/135 tests (93 Core + 42 Controller).
- Known gap at the time: no rotation or size cap — capped by the rotation entry above.

### 2026-11-26 — Deleting saved players, and a trace when the overlay host outlives its timeout

- `PlayerRoster.Forget(id)` returns whether an entry went, and each side's picker gained a **Delete**
  button (one `ForgetSavedPlayerCommand` taking the picked entry as its parameter) that drops the entry,
  rewrites `roster.json` and lets the store's existing pruning remove that player's icon file. Deleting
  does not clear the setup fields, so a mis-picked player is not wiped mid-prep; the entry only returns
  to the roster if a match starts with that name again.
- `OverlayHostRunner.StopAndDispose` now writes `Trace.TraceWarning` when the host misses its timeout,
  and when the stop throws (including the exception message), so a shutdown that gives up is no longer
  silent. Tests capture `Trace` output through a listener and assert both messages.
- `PlayerRosterStore.TrySave` (and both roster writes, at match start and at close) tolerates a locked or
  full disk, matching the settings store: the entry still leaves the picker for that session, a failed
  write traces a warning, and clicking Delete can no longer crash the app. The test blocks the write by
  turning `roster.json` into a directory and asserts `false` plus the warning instead of an exception.
- Restored `SavedPlayerOption.ToString()`: the ComboBox's item template reads the item's text from it, so
  without the override the picker listed `SavedPlayerOption { Id = …, … }` instead of the player's name.
  The previous commit removed it as dead code; the running app showed it was load-bearing.
- Verified in the running Controller: seeded two players (one with a PNG icon), selected the second in
  the HOME picker and pressed Delete — it disappeared from `roster.json` and from the picker; deleted the
  remaining player and their `roster-*.png` went too while the unrelated `home.png` stayed.
- Build 0 warnings; 130/130 tests (93 Core + 37 Controller).

### 2026-11-26 — The Controller now exits when its window closes

- Cause: `App.OnExit` stopped the in-process overlay host on the WPF UI thread with
  `StopAsync(2s).GetAwaiter().GetResult()`. ASP.NET Core's shutdown path awaits without
  `ConfigureAwait(false)`, so its continuations — including the one that would honour the two-second
  timeout — were posted to WPF's `SynchronizationContext` while the same thread sat blocked inside
  `OnExit`. The stop therefore never completed: the server had already stopped listening, which is why
  the port looked closed, but the process stayed alive with ~58 threads until killed. Instrumented
  `OnExit` marked "stopping host" and never reached the other side.
- Fix: `OverlayHostRunner` starts and stops the host on the thread pool, where there is no UI context to
  capture, and bounds the stop at the requested timeout plus a second — giving up rather than hanging
  shutdown, since the abandoned stop runs on a background thread that cannot keep the process alive.
- Tests: three in `PoolScoreboard.Controller.Tests`. A host whose shutdown captures the ambient context
  (with a stalled `SynchronizationContext` standing in for a blocked Dispatcher) stops successfully; a
  host that never stops makes the call return false within the bound; a throwing stop returns false.
  Reverting `StopAndDispose` to the old blocking shape makes the first test hang and take the test host
  down with it, so the regression is genuinely covered.
- Verified in the running Controller: closing the window exits the process about two seconds later, the
  overlay port is free, and `settings.json`/`roster.json` are written at close.
- Build 0 warnings; 123/123 tests (89 Core + 34 Controller).

### 2026-11-26 — Roster review: names can't duplicate, unused API removed

- `Remember` now removes *every* entry matching the name before inserting the updated one. Repeated
  remembers (START MATCH, then the window closing) were already idempotent — the match kept the entry
  and its id — but a roster file that already held the same name twice, hand-edited or written before
  the rule existed, would have kept the stale copy forever.
- Removed what nothing used: `PlayerRoster.Find`/`Forget`/`Search`, `PlayerRosterStore.ForgetIcon`
  (now private) and its `RootFolder` property, `SavedPlayerOption.ToString`, and the roster JSON's
  unread `version` field. Their tests went with them; one test was added for the duplicate collapse.
- Verified in the running Controller: typed both sides without starting a match and closed the
  window — `roster.json` appeared only at that point, with both players, so the `Closed` handler is
  what wrote it; a second remember (START MATCH on the restored roster) left the file identical in
  content, ids and order.
- Found while checking, and left alone as a separate issue: the process does not exit after its window
  closes. `OnExit` runs (both JSON files are written at close time) and the overlay port stops
  answering, but the process lingers with ~58 threads until killed. Pre-existing — the same thing was
  seen earlier in the session before the roster existed.
- Build 0 warnings; 120/120 tests (89 Core + 31 Controller).

### 2026-11-26 — A saved player roster instead of only the last two players

- `PlayerRoster` (Core, `Persistence/`) is the saved-player list: `Remember` adds or updates a player
  and moves them to the front, matching on name ignoring case and surrounding space so a returning
  player keeps one entry (and one icon) when their team or Race-To changes. Blank names are ignored,
  entries keep their id when updated, and the list is capped at 100. `Find`, `FindByName`, `Forget`
  and `Search` (name or team, case-insensitive, recency order) round it out — all pure and unit-tested.
- `PlayerRosterStore` (Controller) writes `roster.json` plus `icons/roster-{id}.{ext}` per player.
  Icons are read lazily, one at a time, so picking a player decodes only that player's artwork; entry
  ids are sanitised before use as file names, the mime is re-validated on load, and a forgotten player
  (or a hand-copied leftover file) loses its artwork on the next save.
- Match Setup gained a "Saved Player" dropdown per side. `GameViewModel.RememberPlayers` writes both
  sides (with their current icon) into the roster when a match starts and when the window closes;
  picking an entry fills name, team, Race-To and the remembered icon in a single push to state.
- Tests: 12 in Core for the roster rules and 15 in `PoolScoreboard.Controller.Tests` for the store
  (round trip, per-player icons, mime change, clearing, pruning, orphan files, missing/corrupt file,
  path-escape and non-image mime, cap, temp file). 121/121 overall, 0 warnings.
- Verified in the running Controller: typed both sides, started a match, saw `roster.json` list Bob
  then Alice; relaunched, both dropdowns listed "Bob - Red Rackers" and "Alice - Blue Cuers"; picking
  Bob filled his name/team, and picking Alice restored her name, team, Race-To 7 and a served icon
  matching the saved 16,877-byte PNG byte for byte.

### 2026-11-26 — Cover the settings store in CI, plus review fixes for the gate commit

- Added `PoolScoreboard.Controller.Tests` (`net8.0-windows`, references the WPF project, no UI in the
  tests) with 16 tests over `OperatorSettingsStore` against a throwaway temp folder: full profile and
  both icons round-tripping, icons written as files with no base64 in the JSON, SVG mime preserved,
  an unchanged icon not rewritten, a mime change replacing the old file, clearing removing it,
  unusable data treated as no icon, no `.tmp` left behind, missing/corrupt/empty settings, a missing
  icon file, a hand-edited `../escape.png` path and a `text/html` mime both ignored, overwriting, and
  `ApplyTo` writing the loaded profile into a real `GameManager`.
- The CI test step and the pre-push hook now run `dotnet test PoolScoreboard.sln`, so the new project
  is gated in both places. `InternalsVisibleTo` is what lets the tests reach the internal store.
- Review of `9339fc4` caught two smaller things: `HasSameBytes` swallowed only `IOException`, so a
  file locked by another process threw `UnauthorizedAccessException` out of the save instead of being
  treated as "different, rewrite"; and `EndCapIconData.TryParse` accepted a mime with stray spaces,
  which would have produced a data URI the browser rejects. Both fixed, the latter with a test.
- Build 0 warnings; 92/92 tests (76 Core + 16 Controller).

### 2026-11-26 — Block a red build at push time, and harden icon persistence on review

- GitHub cannot reject a *direct push* on a check that runs after that push, so the required
  `build-and-test` check only gates merges. `.githooks/pre-push` now runs the same Release build and
  Core tests as CI before anything leaves the machine; enabled per clone with
  `git config core.hooksPath .githooks`, bypass with `git push --no-verify`. Verified all three ways:
  green run exits 0, `git hook run pre-push` finds it, and a deliberately broken `Core` file exits 1
  with `BUILD FAILED` before tests run.
- Review found `WriteIcon` deleted the previously saved icon file *before* validating the new data
  URI, so one unparseable icon would destroy a good one. It now writes the new bytes first and prunes
  stale files afterwards, and skips the write when the bytes are unchanged.
- `ReadIcon` used the JSON's file name verbatim; it now goes through `Path.GetFileName` and
  re-validates the mime as `image/*`, so a hand-edited settings file cannot point the loader outside
  the icons folder or have a non-image type echoed back into a data URI. Confirmed in the running app:
  a tampered `"../escape.png"` and a `text/html` icon both load as no icon while the rest of the
  profile still restores.
- The data-URI parsing moved from the Controller to `Core/Persistence/EndCapIconData`, where it is
  I/O-free and covered by 19 new test cases (round trips, missing marker, malformed base64, non-image
  mime, extension mapping). Build 0 warnings, 76/76 tests.
- Re-verified the whole save/load path afterwards: seeded profile with a PNG icon → app served the
  original 16,877 bytes, and a graceful exit re-saved the JSON still pointing at `home.png`.

### 2026-11-26 — Remember the operator's look and the last two players between runs

- `OperatorProfile` (Core, `Persistence/`) is the saveable slice of a state snapshot: `ColorTheme`,
  `ScoreboardStyle`, element visibility and both players' name/team/Race-To. `Capture` reads it from
  a snapshot, `ApplyTo` writes it back through `GameManager`'s mutation methods so the overlay sees
  restored values by the same path as operator edits. Scores, ball groups and pocketed balls stay
  per-match and are deliberately not saved.
- `OperatorSettingsStore` (Controller) writes `%AppData%\PoolScoreboard\settings.json` and keeps
  end-cap icons as files under `icons/`. Icons stay out of the JSON on purpose: a logo can be ~1.5 MB
  of base64 while the settings file is rewritten whenever a colour or a name changes. Writes go to a
  temp file and are moved into place, and an unreadable/unparseable file is ignored rather than
  blocking startup.
- Saves are debounced 750 ms (`App.RequestProfileSave`) and flushed on exit, so dragging a slider or
  typing a name produces one write, not one per keystroke.
- `App` restores the profile into `SharedGameManager` before any window exists; `GameViewModel` and
  `PlayerViewModel` then seed their fields from that state with their change handlers suppressed,
  since those values came out of state and pushing them back would be a burst of no-op mutations.
  Game type and Race-To mode remain per-match choices and are not saved.
- Verified against the running Controller, not just unit tests: set names/teams/colours and toggled
  Score Bar off from the setup screen and confirmed `settings.json` matched; relaunched and got back
  both names and teams, Race-To 7/5, all six colours, roundness 40 / scale 130 / glossy off / Both
  shooter indicator, `scoreBarVisible: false`, and a served end-cap icon URL whose bytes are the
  original 16,877-byte PNG. Toggling visibility again rewrote the JSON and kept the icon. Build 0
  warnings, 57/57 tests (3 new).

### 2026-11-26 — Normalise names once, in Core, instead of in every consumer

- Names are now trimmed in `SetPlayerDetails` — the single path operator-typed names take into
  state — so a spaces-only name is stored as `""`. Before this, three surfaces each decided for
  themselves what blank meant (overlay pills, winner banner, Controller winner line) and two of
  them got it wrong: both bugs found in the previous entries were the same missing rule.
- Consumers keep only their display fallback, which is presentation rather than normalisation:
  the overlay's `displayText` lost its `.trim()`, its team-name lines lost their trim, and the
  Controller's check became `IsNullOrEmpty` instead of `IsNullOrWhiteSpace`.
- The rule is pinned by a Core test (`SetPlayerDetails_TrimsNamesAndStoresWhitespaceOnlyAsEmpty`),
  which is the only place in the solution with a harness — the JS and the ViewModel have none, so
  a rule living there was untestable by construction.
- Deliberately unchanged: `Player.Name` itself is not trimmed, so a future writer that sets it
  directly would bypass the rule; and the HOME/AWAY fallback strings stay in the UI, because state
  should record what the operator typed, not a display placeholder.
- Verified live: three spaces typed into the home Player Name field now arrive in state as `""`,
  and the overlay shows "HOME"/"AWAY" pills with "HOME WINS!". Build clean, 53/53 tests.

### 2026-11-26 — Whitespace-only names fall back like empty ones on the overlay

- The name pills used `state.home.name || 'HOME'`, which treats a name of only spaces as present, so
  the pill rendered blank; the winner label went through the same check, so a race-to win by a
  spaces-only name read " WINS!" instead of a side. Both now share one `displayText(value,
  fallback)` helper that trims before deciding, giving HOME/AWAY pills and "HOME WINS!" /
  "AWAY WINS!" — the same fallback the Controller applies with `IsNullOrWhiteSpace`.
- Team names are trimmed as well, so a spaces-only team name renders nothing instead of blank
  layout space above the score.
- Verified live with the home player's name set to three spaces: state carried `'   '` in both
  `home.name` and `winnerName`, and the overlay showed "HOME"/"AWAY" pills with "HOME WINS!".
  (The Core does not trim names, so this state really is reachable from the setup screen.)

### 2026-11-26 — Controller winner line falls back to the side, never a blank name

- `GameViewModel.WinnerAnnouncement` was `$"{state.Winner.Name} wins!"`, so with the name fields
  left blank the live view read " wins!". It now mirrors the overlay's fallback: an empty or
  whitespace-only name renders the winner's side ("Home wins!" / "Away wins!"), chosen with
  `ReferenceEquals(winner, state.Player1)` against the snapshot's own player instances.
- Also corrected the comment above `GameInitialized`, which still said a finished match sets
  `IsGameActive` false — since the origin/master merge a win only sets the winner.
- Verified in the running Controller with both names blank: "Home wins!" for a home win,
  "Away wins!" after the scores were moved to the other side, and no line at all once the winning
  point was subtracted again.
- Build clean, 52/52 tests. The view model has no automated coverage — this check was live, not
  unit-tested.

### 2026-11-26 — Winner banner shows for players left unnamed

- The overlay gated the banner on `if (state.winnerName)`, but the mapper sends `""` — not null —
  for a winning player with no name. A race-to win with both name fields left empty therefore set
  the winner in state and painted nothing, which reads as the banner being broken. Presence is now
  decided by null-ness (`state.winnerName != null`; the DTO only sends null when there is no
  winner at all) and the label falls back to HOME/AWAY, mirroring the name pills beside it.
- Verified against a running Controller with both players unnamed: a home win shows "HOME WINS!",
  an away win shows "AWAY WINS!" with the away tint, and subtracting the winning point hides the
  banner again (`sb-hidden`) — the clearing behaviour is unchanged, only the empty-name case is.
- No C# change. The script is an embedded resource, so this needs a rebuild, not an asset copy,
  and it has no unit test — the check was done in the browser against the live app.

### 2026-11-26 — Merge origin/master: editable after a win, per-side minus, per-side text

- Merged `58cc003` ("Keep match editable after a win; add score-subtract and per-side text color")
  into the local 17-commit series instead of pushing over it. Six files conflicted; both sides'
  intent was kept, and their `SubtractPoint`/`UpdateWinner` model now runs inside the single lock
  and raises its snapshot inside it, exactly like every other mutation — none of the thread-safety
  work was given up to take their feature.
- Behaviour now: reaching a Race-To target only sets `Winner`, recomputed after every score change,
  and the match stays active — so +/−, undo, shooter toggle and ball buttons all keep working after
  a win, and a mistaken final point can be corrected without a Reset. `EndGame` and its
  `IsGameActive = false` are gone; adopted deliberately over the previous "a win ends the match"
  rule, and the help window, both Stream Deck docs and the tests now say the win only shows the
  banner.
- `UndoPoint` gained a floor at zero. It could not go negative before only because it was the one
  way to lower a score; now that a per-side minus can remove a point that is still on the undo
  history, a later undo would have driven the score to −1. Pinned by a test.
- `ColorTheme.Text` split into `HomeText`/`AwayText` (their change), threaded through
  `ColorTheme.Copy()`, the DTO/mapper and the overlay CSS; tests assert both sides separately.
- One of their doc lines did not survive review: "Reset Match is destructive, clears the loaded
  players, theme and style" is the stale claim this branch had already corrected — `ResetGame`
  keeps players, theme, style and visibility, and the merged docs say so.
- Tests 47 → 52 (their four cases adapted to `NewMatch`/snapshots, plus one for the undo floor),
  all passing; build clean, 0 warnings.

### 2026-11-26 — Remove GameState.StartTime

- `StartTime` was stamped with `DateTime.UtcNow` whenever `InitializeGame` built a new state, and
  carried through `Clone()`, but nothing read it: the overlay DTO has no start time, neither
  Controller screen shows one, and no test asserted on it. No match-duration display is planned, so
  it is gone rather than left as a field that reads like a feature.
- If a duration or shot clock ever lands, it needs more than the field back: a DTO property and a
  render spot on the overlay page, a decision on what a pause or a re-rack does to it, and the fact
  that `ResetGame` already returns to setup (so the clock would restart on the next
  `InitializeGame`, not continue across a "reset").
- Build clean, 47/47 tests — no test referenced the field.

### 2026-11-26 — Remove the unsynchronised state accessor and the unused state id

- `GameManager.GetCurrentGameState()` returned the live `GameState` with no lock. Its last three
  callers (the icon route and the two SSE connect frames) moved to `GetStateSnapshot()` during the
  review, leaving it test-only — and it was the exact footgun that produced those unlocked reads, so
  it is gone rather than documented. The tests now read `GetStateSnapshot()` too: the identity
  assertions they depend on still hold, because `Clone()` remaps `CurrentShooter` and `Winner` onto
  its own player copies, and `Assert.NotSame(snapshot, raised)` still proves the event payload is a
  separate object.
- `GameState.Id` (a `Guid` string regenerated per state) had no reader anywhere — not in the DTO,
  the SSE payload, the pages or the tests; only `Player.Id` is actually used, by the end-cap icon
  URL. Removed, along with its copy line in `Clone()`.
- Net effect: every path to state is now either a lock-taking mutation or `GetStateSnapshot()`; there
  is no way to hold the live object from outside the class.
- Tests: 39 call sites switched, 47/47 still pass, build clean.
- Reviewing that switch turned up two assertions that had quietly gone vacuous, since a snapshot
  always hands out fresh copies: `Assert.NotSame(snapshot, raised)` in the payload-isolation test
  and `Assert.NotSame(theme, stored)` in the colour-theme test. Both could only have failed for a
  different reason than the one they were written for. They are replaced by value checks that still
  bite — a later point and a later pocket must not reach the captured payload, and mutating the
  caller's theme must not reach state — and the single-use `CreatePlayer` test helper is inlined.
- `GameState.StartTime` was left in place at the time of this entry as a candidate for the same
  treatment as `Id`; it was removed in the entry above once no match-duration display turned out to
  be planned.

### 2026-11-26 — README/CLAUDE.md drift: overlay URL, control API, GameState shape

- README's Quick Start pointed OBS at `http://localhost:5000/...`, which is neither the port nor
  the address the app uses: the server binds `127.0.0.1:51234` (`OverlayHost.Port`), and that is
  what the Controller prints. Both browser-source examples now use the real URL.
- README and CLAUDE.md both described the control API as "increment/decrement score". There is no
  decrement route — it is `/api/control/score/{home,away}/add` plus `/api/control/score/undo`,
  and undo now reverses the most recently scored point whichever side scored it, including one
  that ended the match. Both now list add/undo, and the per-ball pocketed toggle that was missing
  from the summary.
- CLAUDE.md's `GameState` shape was missing `ScoreboardStyle`, `Visibility` and `CueBallSpin`,
  which have been part of the model since the styling, show/hide and cue-ball work.
- Docs only; no code changed.

### 2026-11-26 — Docs catch-up: reset behaviour, overlay toggles, current status

- "Reset Match" stopped being destructive to the operator's setup when `ResetGame` began carrying
  the players, styling and chosen game/Race-To over, but three places still said otherwise:
  `streamdeck/README.md` and both Reset Match notes in `HelpWindow.xaml` (Live View and Stream
  Deck tabs). They now say it ends the match and clears scores, undo history, pocketed balls and
  the winner while keeping player details, end-cap icons, colours, style, show/hide settings and
  the game/Race-To choices.
- The in-app help described the OVERLAY row only under Live View, after it became available on
  Match Setup too. It is now described on both screens, with a note that the choices carry
  through START MATCH and RESET MATCH, and the Live View bullet refers back to it.
- `PROGRESS.md`'s Current Status block was stale in several ways: it listed the deleted
  `SetCurrentShooter`, said state was "recreated only implicitly via `ResetGame`", described
  `PlayerViewModel` as owning players and omitted its end-cap icon fields, still said the control
  API and `streamdeck/` docs were missing, and quoted 18/18 tests. It now matches the code — the
  locked, snapshot-raising manager, `SetPlayerDetails`/`ToggleCurrentShooter`, both exits keeping
  the players and settings, and 47/47.
- Known Gaps: the flag bullet claimed flag end-caps were not implemented, but "Choose Flag..."
  with bundled country and US-state SVGs shipped on 2026-08-14. It now records what is actually
  missing: no nationality/flag field on `Player`, so a flag is re-picked each match.
- Documentation and help text only; no behaviour change. Build clean, 0 warnings; 47/47 tests.

### 2026-11-26 — One embedded-asset reader for both overlay page endpoints

- `ScoreboardEndpoints` and `CueBallEndpoints` each had their own private `ReadEmbeddedAsset`, the
  same six lines apart from the type used to reach the assembly. Moved to `EmbeddedAsset.Read`,
  which both now call for their HTML/CSS/JS routes; the two private copies are gone, and with them
  `ScoreboardEndpoints`'s `using System.Reflection;`, which only existed for that method.
- Checked on the running app: all six page routes (`/overlay/scoreboard`, its `style.css` and
  `app.js`, `/overlay/cueball`, its `style.css` and `app.js`) return 200 with the expected content
  types and non-empty bodies. Build clean, 0 warnings; 47/47 tests, which do not cover the Overlay.

### 2026-11-26 — One SSE implementation for both overlay streams

- `ScoreboardEndpoints` and `CueBallEndpoints` each carried a copy of the same ~30-line stream: set
  `no-cache`/`text/event-stream`, open a per-connection channel so the raising thread never writes to
  the response, replay the current snapshot on connect, forward every `GameStateChanged`, swallow the
  `OperationCanceledException` from a closed OBS source, then unsubscribe. Only the serializer
  differed — each page maps the same state differently — so that is now the only thing the endpoints
  pass in: `GameStateEventStream.WriteAsync(context, gameManager, serialize)`.
- The two properties worth keeping are preserved in the helper: the connect frame comes from
  `GetStateSnapshot()` rather than the live instance, and the channel keeps the writer (inside
  `GameManager`'s lock) off the response stream.
- Checked on a running app, not just compiled: `/overlay/api/scoreboard/stream` sent its connect
  frame plus one frame per mutation (`POST /overlay/api/cueball/contact`), and
  `/overlay/api/cueball/stream` sent three across contact and clear — `{"x":null,"y":null}` →
  `{"x":0.2,"y":0.9}` → `{"x":null,"y":null}`. A shooter toggle with no match running correctly
  produced no frame (the manager early-returns, so nothing is raised). Build clean; Core tests
  unchanged at 47/47.
- Still duplicated, left alone: `ReadEmbeddedAsset` in both endpoint classes.

### 2026-11-26 — Drop the player-carrying InitializeGame overload

- `InitializeGame(Player, Player, GameType, RaceToMode)` had no production caller once START MATCH
  began starting from the players already in state, so it only existed to let the tests inject their
  own — a second entry point whose players had to be built outside the lock, next to the
  `SetPlayerDetails` path the app actually uses. Both it and the private `InitializeGameLocked`
  helper are gone; `InitializeGame(gameType, raceToMode)` does the work directly.
- The tests now build matches the way the setup screen does: a `NewMatch(...)` helper writes both
  players through `SetPlayerDetails`, then calls `InitializeGame`. That also means every
  `InitializeGame` test exercises the adoption of the state players rather than a bypass of it.
- Two assertions changed meaning as a result: `Assert.Same(player1, state.Player1)` in the setup test
  and `Assert.Same(player1, state.Winner)` in the split-mode test. The first is now covered by the
  names/shooter assertions (plus `SetPlayerDetails_ValuesSurviveStartingTheMatchFromTheStatePlayers`),
  the second compares `state.Player1` to `state.Winner` instead of to a locally held player.
- Build clean, 0 warnings; 47/47 tests, same names and same coverage otherwise.

### 2026-11-26 — Reset keeps the chosen game type and Race-To mode

- `ResetGame` builds a fresh state, and `GameType`/`RaceToMode` were going back to the enum defaults
  (`EightBall`/`Single`) while the setup screen kept showing whatever was selected. `ResetMatch`
  therefore had to re-push a preview with `SetMatchPreview`, and a reset from
  `/api/control/match/reset` — which has no screen behind it to re-push anything — left the overlay
  previewing 8-ball until the operator started a new match.
- Reset now carries both alongside the players and the styling, so "keep what the operator
  configured, clear what was played" holds for every field, and `ResetMatch` is one call to
  `ResetGame()`. The review entry above still says `ResetMatch` keeps `ApplyMatchPreview()`; that was
  true when written and is superseded here.
- Test: `ResetGame_KeepsTheChosenGameTypeAndRaceToMode` starts a NineBall/Split match, scores,
  resets, and asserts the inactive state still reports NineBall/Split (the old defaults were
  `EightBall`/`Single`, so the assertion would have failed before this change). 46 → 47 tests.
- Not done, deliberately: an early return in `SetPlayerDetails` when all four fields are unchanged.
  No caller can produce that call any more — the per-keystroke preview push is gone (see the review
  entry) and the view model's settable properties skip equal values — so the comparison would be
  untested dead code in the state lock.

### 2026-11-26 — OVERLAY show/hide toggles also on the match-setup screen

- The three toggles (Score Bar, Ball Tracker, Winner Banner) only existed on the live view, so the
  operator couldn't set the show up hidden and then start: the moment the match began the only
  controls that could hide anything were on the screen that had just replaced the setup one. That
  also made the earlier "starting a match keeps the operator's visibility" fix unreachable from a
  fresh launch — there was no way to be hidden while still on the setup screen.
- The panel is now one `OverlayVisibilityTogglesTemplate` in `MainWindow.xaml`, instantiated by a
  `ContentControl` on both screens and bound to the same three view-model booleans, so the two
  copies can't drift apart. On the setup screen it sits bottom-left of the `START MATCH` row, one
  click away from starting.
- Verified on the running app: the setup screen now exposes `Score Bar`, `Ball Tracker` and
  `Winner Banner`; clicking Score Bar and Ball Tracker with no match running set
  `scoreBarVisible: false, ballTrackerVisible: false`; `START MATCH` kept both false, and both
  copies of the panel render them in the off style. The overlay page loaded in Chromium afterwards
  has `#scorePill` and `#ballTracker` at `display: none`. Build clean, 0 warnings; 46/46 tests (no
  test covers XAML).

### 2026-11-26 — Review pass: reads back under the lock, one styling rule for both exits

- Three overlay endpoints read `GetCurrentGameState()` — the live instance, no lock — from Kestrel
  threads: the end-cap icon route (picking a player, then decoding their icon) and the initial
  frame of both SSE streams (serialising the live `PocketedBalls` set). All three now take
  `GetStateSnapshot()`, which is what the doc comment on `GetCurrentGameState()` already said to
  do for anything that copies, serialises or runs off the UI thread. Left as-is: the Core tests,
  which read single fields on one thread.
- Starting a match and resetting one now follow the same rule about the operator's look.
  `InitializeGame` builds a fresh state like `ResetGame` does, and both move the colour theme,
  scoreboard style and show/hide settings onto it as copies (one shared
  `CarryOperatorStyling(from, to)`). That fixes a real gap: pressing START MATCH after hiding the
  score bar silently brought it back, because the view model only re-applied the theme and style,
  never the visibility.
- Because state now carries the styling, `StartMatch`'s theme/style re-push and `ResetMatch`'s
  theme/style re-push, score/group/winner/pocketed-ball re-zeroing and `RefreshBallLayout()` are
  gone — `ResetGame` raises a snapshot synchronously on the UI thread, so `ApplyGameState` has
  already done exactly that by the time `ResetMatch` continues. `ResetMatch` keeps only
  `ApplyMatchPreview()`, which is still needed because a reset state goes back to the default
  8-ball while the setup screen may be showing 9-ball.
- Dropped the match-preview push from both `PlayerViewModel.PropertyChanged` handlers. Player
  fields already reach state (and the overlay) through `SetPlayerDetails`; the extra
  `SetMatchPreview` only re-wrote an unchanged game type and Race-To mode, doubling the SSE
  traffic for every keystroke. The away handler had nothing left, so it and its subscription are
  gone; the home one now only mirrors Race-To in single mode.
- `SetColorTheme` now copies the incoming theme the way `SetScoreboardStyle` already did, so a
  caller that keeps its reference can't keep mutating state off the lock and without an event.
- Tests (48 total): added `InitializeGame_KeepsTheOperatorsColorThemeStyleAndVisibility` next to
  the reset one; the rest of the suite was unchanged and still passes.
- `SetCurrentShooter(Player)` and its two tests are gone (48 → 46 tests). Production only ever
  called `ToggleCurrentShooter`; the setter was a test-only way to write the shooter from a
  `Player` the caller had to read outside the lock first — the same read-then-act shape that
  ball-group assignment already dropped. CLAUDE.md's list of `GameManager` operations and the
  control API's comment about the atomic toggle now name `ToggleCurrentShooter`.

### 2026-11-26 — Setup-screen player fields now write through GameManager

- `PlayerViewModel` no longer owns a `Player`. It holds the manager plus which side it edits, and
  every name/team/Race-To/icon edit calls the new
  `GameManager.SetPlayerDetails(isHome, name, teamName, raceToTarget, endCapIcon)` — so those writes
  take the same lock as scoring, ball groups and styling, and a snapshot being serialized for an
  overlay can no longer catch a player mid-edit (most visibly an icon version bumped while the
  artwork bytes were still the old ones).
- The players in state *are* the setup players now: `InitializeGame(gameType, raceToMode)` starts
  the match with the `Player`s already in state, and `SetMatchPreview(gameType, raceToMode)` takes
  no players either. The four-argument `InitializeGame` stays for callers that bring their own
  players (the tests).
- `SetPlayerDetails` assigns `EndCapIcon` only when the artwork actually changed, so typing a name
  doesn't bump `EndCapIconVersion` and make every overlay re-download an unchanged icon.
- `ResetGame` keeps what the operator set up rather than played: the two players, the colour theme,
  the scoreboard style and the show/hide settings. Only match state is cleared — scores, undo
  history, pocketed balls, winner, and the players' ball groups. The players matter because a reset
  from `/api/control/match/reset` has no setup screen behind it to re-type anything (that HTTP path
  is what surfaced the problem); the styling matters because a reset ends a match, it doesn't
  restyle the show. The carried objects are copies, so a later styling edit can't rewrite an
  already-delivered snapshot.
- Tests (47 total): setup fields land in `GetStateSnapshot()` including the icon version; they
  survive `InitializeGame` from state; the icon version only moves when the artwork changes;
  snapshots stay detached from later edits; a reset keeps the players but clears their groups; a
  reset keeps the theme, style and visibility while clearing the match; and a concurrent
  writers/readers case asserts no snapshot ever pairs one player's name with the other artwork.
- Verified by hand on the real app: typing name/team/Race-To in Match Setup appeared in
  `/overlay/api/scoreboard/state`, survived an HTTP reset, and carried into START MATCH. Choosing
  `overlay-endcap-a.png` through `Choose Icon...` produced
  `/overlay/api/players/{id}/icon?v=1` (200, `image/png`, 16 877 bytes, byte-identical to the file);
  renaming kept `v=1`; an HTTP reset kept `v=1`; picking `overlay-endcap-b.png` bumped to `v=2`
  (16 894 bytes, byte-identical). No exceptions in the app log. Build clean, 0 warnings, 47/47
  tests.

### 2026-11-26 — Verification correction: group-assignment routes exercised under EightBall

- The earlier 1070-request stress ran a **NineBall** match, so `/api/control/balls/{side}/{group}`
  hit `AssignBallGroup`'s `GameType != EightBall` early return. The routes answered 200 but never
  mutated anything, so the side-based refactor's real mutation path was untested under load (the
  Core xUnit cases were the only coverage). No code change — the gap was in the verification.
- Re-ran against a live EightBall match (setup screen's Game combo switched to EightBall before
  START MATCH; state confirmed `"gameType":"EightBall"`, `"isGameActive":true`):
  - **Functional:** `home/solids` → home `Solids`, away `Stripes`; then `away/solids` → home
    `Stripes`, away `Solids`. The complement flip works through the HTTP routes, on the real app.
  - **Under load:** 1330 requests, all 200 — 680 group-assignment, 240 ball-toggle, 120 score,
    120 shooter-toggle, 120 state reads, 50 match resets — including a phase with resets
    interleaved with assignments. The final state after the run still held `Solids`/`Stripes` (not
    `Unassigned`), so the last assignment wrote rather than early-returning, and the app log had no
    exceptions.
- Build and unit tests stand unchanged from the entry below (clean build, 41/41).

### 2026-11-26 — Thread-safety follow-up: in-lock delivery, side-based group assignment

- **Snapshot ordering fixed.** Raising `GameStateChanged` after leaving the lock let a later mutation
  notify before an earlier one (thread A snapshots, thread B snapshots, B raises first), so the UI or
  an overlay could apply an older snapshot last and show stale scores until the next event. The event
  is now raised *inside* the mutation lock, which makes delivery order match mutation order without
  sequence numbers; subscribers just must not block (the current ones marshal to a dispatcher or
  write into an SSE channel). Covered by
  `ConcurrentPoints_RaiseSnapshotsInMutationOrder`: 200 parallel points must arrive as 1..200, so any
  backwards step fails the test.
- **Last read-then-act race in the control API closed.** `/api/control/balls/{side}/{group}` used to
  read `GetCurrentGameState()`, pick the player by side, then call `AssignBallGroup(player, group)` —
  a reset in between meant acting on a player that had already been replaced (silent no-op).
  `AssignBallGroup(bool isHome, BallGroup)` now resolves the side inside the lock, the endpoints call
  it directly, the private `AssignGroup` helper and the player-based overload are gone.
- **Simplifications in the committed change:** every mutator raises `_currentGame.Clone()` inline
  instead of the `GameState snapshot; … snapshot = …; } Raise(snapshot);` dance; `GameState.Clone`
  inlines its player-reference remapping instead of a helper method; `GetCurrentGameState()` no longer
  takes the lock for what is only a reference return (it's documented as the live view, and
  production code now goes through `GetStateSnapshot()`); and `GameViewModel` lost its
  `_homePlayerModel`/`_awayPlayerModel` fields plus its own `AssignGroup` wrapper now that shooter
  toggling and group assignment are atomic, side-based calls.
- Verified: `dotnet build` clean, `dotnet test` 41/41, and a 1070-request concurrent stress across
  ball toggles, shooter, score, reset, group assignment and state reads returned zero non-200s.

### 2026-11-26 — Fixed: HTTP control API 500s from cross-thread UI updates

**Root cause.** The Stream Deck endpoints run on Kestrel threads and call straight into the shared
`GameManager`, which raises `GameStateChanged` synchronously on the calling thread. `GameViewModel`
handled that event on the same thread and raised `PropertyChanged`, and `MainWindow`'s handler for
`HomeIsCurrentShooter` writes `CurrentShooterToggleButton.Content` — a `DependencyObject` — so WPF's
thread-affinity check threw `InvalidOperationException: The calling thread cannot access this object
because a different thread owns it`, from `MainWindow.UpdateCurrentShooterButton`, up through
`GameViewModel.OnGameStateChanged` and `GameManager.RaiseGameStateChanged`, and back out of the
endpoint as HTTP 500. Worse than a failed request: the throw aborted `OnGameStateChanged` partway,
so the live view could be left half-updated (score changed, ball layout not).

**Reproduced** by hammering `/api/control/*` and `/overlay/api/*` concurrently: 6 of 1480 requests
failed — `shooter/toggle` ×4, `balls/{n}/toggle` ×1, `match/reset` ×1 — matching the one-off 500
noted during the end-cap verification. The exception text came from a throwaway request-logging
middleware (removed again once captured).

**Fix, in three layers.**
- `GameManager` serializes every mutation on a private lock (one instance is driven by the WPF UI,
  keyboard shortcuts and HTTP at once) and `GameStateChanged` now carries a `GameState.Clone()`
  snapshot taken under that lock instead of the live instance. Subscribers can hold and read it on
  any thread, which also removes the latent "Collection was modified" race where an SSE handler
  enumerated `PocketedBalls` while another request mutated it.
- `ScoreboardEndpoints`/`CueBallEndpoints` state routes map `GetStateSnapshot()`, not the live object.
- `GameViewModel.OnGameStateChanged` marshals to `Application.Current.Dispatcher` when the event
  arrives off the UI thread (`ApplyGameState` holds the former body), so bound properties and
  `MainWindow`'s dependency-object writes happen where they're allowed.
- Two read-then-write races closed at the source: new `GameManager.ToggleCurrentShooter()` and
  `ToggleBall(int)` perform the toggle atomically under the lock, and `ControlEndpoints` call them
  instead of reading state and then calling `SetCurrentShooter`/`PocketBall`.

**Verified** after the fix, same hammering with zero non-200 responses: 1480 mixed requests, 860
with a match active, and 1000 shooter-heavy requests with no resets (the path that used to throw) —
3340 requests, 0 failures. Tests added: `GameStateChanged_CarriesASnapshotThatLaterMutationsCannotChange`
and `ConcurrentMutations_AreSerializedAndEveryEventCarriesAConsistentSnapshot` (400 parallel mutations
with an enumerating subscriber). `dotnet build` clean; `dotnet test` 40/40.

**Not changed:** `Player` field writes from the match-setup screen still bypass the lock (atomic
reference/value writes only — a subscriber can see a stale name/icon for one event, but nothing
throws), and UI updates now take one dispatcher hop, so a remote change lands a frame later than
before.

### 2026-11-26 — End-cap icons moved out of the SSE state payload

- `ScoreboardStateDto.PlayerDto` no longer carries the base64 data URI (`EndCapIcon`); it carries
  `EndCapIconUrl`, a relative reference to the new `GET /overlay/api/players/{id}/icon` endpoint
  (or `null` when that player has no icon). The icon bytes are decoded from the player's data URI
  and served with their declared MIME type by a small `EndCapIconDataUri` helper; unknown player
  ids and players without an icon both answer `404`.
- `Player.EndCapIcon` gained a custom setter that bumps a new `EndCapIconVersion`, and the DTO
  appends it as a `?v=` query. That's cache-busting only — the browser can cache the image across
  score updates, and picking new artwork gives the page a new URL so a stale logo can't stick. An
  old `?v=` URL still serves the current bytes, so the query is never load-bearing.
- `scoreboard.js` reads `endCapIconUrl` and only reassigns `img.src` when that reference changes,
  so a score click no longer re-requests an unchanged image.
- **Measured** with a throwaway harness (Core + Overlay, real Kestrel on a scratch port, not
  committed): with a 400,174-character inline data URI, one `/overlay/api/scoreboard/state`
  snapshot — the same serialization the SSE stream pushes on every operator action — is now
  **776 bytes**, down from ~400 KB, and contains no `data:image` substring. The icon endpoint
  returned `200 image/svg+xml` with bytes identical to the original (300,110), `404` for an
  unknown player id, and `404` for a player with no icon. Changing the artwork moved the URL
  `?v=1` → `?v=2` while the old URL still returned the new bytes. Payload size was unchanged
  (776 bytes) after scoring a point.
- Trimmed after a review pass: the setter no longer carries an equality guard (the Controller
  only assigns from `PlayerViewModel`, which raises change notifications solely on a real change,
  so the branch was unreachable), the endpoint looks the player up directly instead of allocating
  a LINQ array, the decoder no longer treats an empty payload as a separate case, and
  `scoreboard.js` compares the `src` attribute to the URL directly instead of via a temp variable.
- Core test added: `EndCapIconVersion_BumpsWheneverIconIsAssigned`. `dotnet build` clean
  (0 warnings, 0 errors); `dotnet test` 38/38.
- Verified end to end in the real Controller and a browser (2026-11-26), replacing the earlier
  "not verified visually" caveat: a player's end cap was set through the app's own "Choose
  Icon..." file dialog, after which the state payload carried
  `/overlay/api/players/{playerId}/icon?v=1` (and no data URI). The endpoint answered
  `200 image/png` with bytes identical to the picked file (`cmp` clean, 910 bytes), and the
  already-open `/overlay/scoreboard` page rendered the logo at that end cap — `src` set to that
  URL, natural 128×128, rendered 28×28, the accent-colored `.cap-dot` hidden — with the browser
  network log showing only the icon request and no page reload. Picking different artwork moved
  the URL to `?v=2`; the page fetched it over the existing SSE connection without reloading and
  the rendered pixels changed (canvas centre pixel (20,40,110) blue → (150,20,30) red), so the
  logo updates live rather than sticking on the cached one. Unknown player id still answered
  `404`. Verification captures: `overlay-endcap-a.png` / `overlay-endcap-b.png` in the repo root
  (screenshots only, not committed assets).
- Observed while driving that check, unrelated to this change: `GET /api/control/match/reset`
  returned `500` once, then `200` on three consecutive retries, with nothing in the app's console
  log. Not reproduced, so not investigated further. The plausible shape is a cross-thread race —
  the Stream Deck endpoints mutate `GameManager` from a Kestrel thread while
  `GameViewModel.OnGameStateChanged` runs synchronously on that thread and touches WPF-bound
  state. Worth a look if it recurs.

### 2026-11-26 — Undo reverses the most recent point

- `GameManager.UndoPoint()` used to decrement whichever player was *ahead*, which was wrong
  whenever the trailing player had scored last (2–0 → away scores → undo gave 1–1 instead of
  2–0) and did nothing at all at a tie. It now records which player scored each point in a
  private `List<bool> _pointHistory` and pops the most recent entry, so undo always reverses the
  action the operator actually took. The history is internal to `GameManager` — not on
  `GameState` or the overlay DTO, so the SSE payload is unchanged — and is cleared by
  `InitializeGame` and `ResetGame`.
- Undo now also reverses the point that *ended* the match, clearing `Winner` and re-enabling
  `IsGameActive`. The old `if (!IsGameActive) return;` guard meant the `Winner = null;
  IsGameActive = true;` lines already sitting inside `UndoPoint` were unreachable; recovering
  from a mis-clicked winning point no longer requires a full Reset Match (which also drops the
  players and styling).
- Tests: replaced `UndoPoint_DecrementsLeadingPlayersScore` with
  `UndoPoint_ReversesTheMostRecentlyScoredPoint_NotTheLeader`, and added coverage for walking
  back points in reverse order, undoing at a tie, undoing the winning point (match resumes), and
  undo after `ResetGame` (a reset match can't be resurrected).
- Docs updated to match: the endpoint table in `streamdeck/README.md`, the Step 5 test pass in
  `streamdeck/SETUP.md`, and the in-app Help window's "Score + / −" bullet.
- `dotnet build` clean (0 warnings, 0 errors); `dotnet test` 37/37 (was 33/33 — five new undo
  cases replace the one old leader-decrement test). The Controller/overlay behavior itself was
  not exercised by hand this pass; the change is confined to `GameManager.UndoPoint` and the
  docs, and `GameViewModel`/`ControlEndpoints` both just call through to it.

### 2026-11-26 — Removed unused `GameViewModel.MatchTitle`

- Deleted the `[ObservableProperty] private string? matchTitle;` field from `GameViewModel`. It
  was never bound in `MainWindow.xaml`, never copied into `Player`/`GameState`, and never included
  in `ScoreboardStateDto`, so it was dead state that suggested a per-match title feature existed
  when nothing displayed one. Removing it rather than wiring it through — no doc, mockup, or
  changelog entry ever called for a match title on the overlay. No version bump (trivial removal,
  no behavior change).

### 2026-08-15 — Single-file self-contained publish (Phase 6)

- Added `<RuntimeIdentifiers>win-x64</RuntimeIdentifiers>` to `PoolScoreboard.Controller.csproj`
  plus a `Condition="'$(SelfContained)' == 'true'"` property group
  (`PublishSingleFile`/`IncludeNativeLibrariesForSelfExtract`/`EnableCompressionInSingleFile`) so
  these only kick in for a real publish, not `dotnet build`/`dotnet run` — confirmed a plain
  `dotnet build` still produces the normal multi-file Debug output afterward.
  `IncludeNativeLibrariesForSelfExtract` matters specifically for WPF: a few native dependencies
  (e.g. `PenIMC`, `wpfgfx`) can't be merged into the single file, so without it they'd still land
  next to the exe instead of self-extracting from it at runtime.
- Verified end-to-end: `dotnet publish -c Release -r win-x64 --self-contained true
  -p:PublishSingleFile=true` produces one ~84MB `PoolScoreboard.Controller.exe` (plus `.pdb`
  symbol files, which aren't needed for distribution) with no other runtime files. Launched the
  published exe directly (not `dotnet run`), confirmed the process starts and stays up, and
  confirmed the in-process overlay/control Kestrel server comes up correctly on the packaged
  build too — `GET /overlay/scoreboard` returned 200 and
  `GET /overlay/api/scoreboard/state` returned a valid `GameState` JSON snapshot — before
  tearing the test process and output down.
- Also added `You Chalkin To Me.png` (developer-supplied mascot art, background removed via a
  connected-component flood fill so only the small interior details like teeth/eye-highlight
  stayed opaque) as `Assets\Icon\AppIcon.ico`, wired via `ApplicationIcon`, ahead of this phase
  so the packaged exe carries a real icon rather than the default WinExe placeholder.

### 2026-08-14 — In-app Help modal

- Added `HelpWindow.xaml`/`.xaml.cs`: a modal (opened via `ShowDialog`) with a left-hand nav
  (Overview / Using the Controller / OBS Studio Setup / Stream Deck Setup) and a scrollable
  content panel on the right, styled to match the app's existing dark theme (reuses
  `BackgroundBrush`/`TextPrimaryBrush`/`TextSecondaryBrush`/`AccentBrush`/`ActiveButtonStyle`/
  `InactiveButtonStyle` from `Themes/Default.xaml` — no new global resources). Content is
  self-contained (not just links to the repo's markdown docs) since a packaged/distributed build
  won't necessarily ship the source repo — it condenses CLAUDE.md's feature set, every Match
  Setup/Live View control, the OBS Browser Source + Interact-mode workflow, and the full Stream
  Deck endpoint table from `streamdeck/README.md`/`SETUP.md` into one place.
- `GameViewModel` gained a `ShowHelpCommand` (`new HelpWindow { Owner = ... }.ShowDialog()`).
  `MainWindow.xaml` was restructured slightly: the root `Grid` now has a persistent top row (an
  "Help" button, top-right, visible on both the Match Setup and Live View screens) above the
  existing two-screen content, rather than adding it to just one screen — the outer content that
  used to be the root Grid's direct children moved one level deeper into row 1.
- `dotnet build` clean, `dotnet test` 33/33 (no Core/Overlay logic changed — a new WPF window and
  one command). Verified live in two ways: a real screenshot of the Controller confirming the
  Help button's placement doesn't disturb the existing Match Setup layout, and a throwaway WPF
  render harness (a small `net8.0-windows` console app referencing the Controller project) that
  constructs `HelpWindow` directly, merges `Themes/Default.xaml` into a minimal `Application` so
  `StaticResource` lookups resolve, and renders each of the four nav panels to PNG via
  `RenderTargetBitmap` — switching panels by raising each nav button's `Click` routed event
  in-process (not OS-level input simulation) rather than driving the mouse, consistent with
  earlier feedback in this session about not simulating clicks on the app under test. All four
  panels confirmed to render correctly: text wraps, headings/body/code styling reads clearly, the
  active nav button highlights correctly, and the content `ScrollViewer` scrolls independently of
  the fixed nav column.

### 2026-08-14 — Stream Deck control for the ball display

- Added `GET /api/control/balls/{number}/toggle` (number 1-15) to `ControlEndpoints` — toggles
  that ball's pocketed state, mirroring the exact toggle semantics of clicking a ball in the
  Controller's live view (pocket it if live, un-pocket it if already marked). Returns `400` for
  numbers outside 1-15, since this is an external-facing API boundary unlike `GameManager`'s
  internal `PocketBall`/`UnpocketBall` (which don't validate, since the Controller only ever
  calls them with real ball numbers from its own view models).
- Updated `streamdeck/README.md` and `streamdeck/SETUP.md` with the new endpoint: a worked
  example of wiring up per-ball buttons, guidance on only wiring the balls actually in play for
  the current game type (1-9 for 9-ball, 1-10 for 10-ball, 1-7/9-15 plus 8 for 8-ball), and a
  note that 15 individual buttons may be more than fits on smaller Stream Deck models — suggesting
  a dedicated folder/page or skipping them in favor of clicking balls directly in the Controller.
- `dotnet build` clean, `dotnet test` 33/33 (no Core changes — thin routing wrapper over
  already-tested `PocketBall`/`UnpocketBall`). Verified live with a throwaway console harness
  (same pattern as the rest of Phase 5): toggled ball 9 on then off, toggled balls 1 and 15 on,
  and confirmed `GameManager.GetCurrentGameState().PocketedBalls` reflected each change correctly,
  plus confirmed ball numbers 0 and 16 are rejected with `400`.

### 2026-08-14 — Stream Deck setup walkthrough

- Added `streamdeck/SETUP.md`: a step-by-step guide to actually wiring up the Phase 5
  `/api/control/*` endpoints in the Stream Deck app (creating a profile, adding a "Website"
  action per button, the background-fetch setting so buttons don't pop open browser windows,
  a full button-by-button test pass, and troubleshooting). `streamdeck/README.md` stays the
  reference table of endpoints/effects and now links to `SETUP.md` at the top. Documentation
  only — no code changed.

- New `PoolScoreboard.Overlay.Endpoints.ControlEndpoints` maps ten `/api/control/*` routes onto
  the shared `GameManager` instance: score add (home/away), undo, shooter toggle, 8-ball group
  assignment (home/away × solids/stripes), new rack, and reset match. All are `GET` routes, not
  `POST` — per CLAUDE.md's "no custom Elgato SDK plugin" design, Stream Deck buttons are meant to
  hit these via the built-in "Website" action in background mode, which has no way to configure a
  request body or verb. Registered in `OverlayHost.Start` alongside the existing
  `ScoreboardEndpoints`/`CueBallEndpoints` calls.
- Added `streamdeck/README.md`: a table mapping a suggested button layout to each endpoint and
  its effect, plus notes on safe no-op behavior pre-match, what "Reset Match" actually does (full
  reset back to the Match Setup screen, not a mid-rack undo), and why the cue-ball "Clear" button
  is deliberately left off the table (meant to be clicked directly on the OBS browser source via
  Interact mode).
- **Found and fixed a real desync bug** while wiring this up: `GameViewModel.GameInitialized`
  (which toggles the Controller between the Match Setup and Live View screens) was previously
  only ever set by the local `StartMatch`/`ResetMatch` button-click commands, never derived from
  `GameManager` state. Since the whole point of `/api/control/match/reset` is to let an operator
  reset the match from a physical Stream Deck button without touching the WPF window, hitting it
  would have reset `GameManager`'s state correctly but left the Controller's own screen stuck on
  the (now-stale) Live View. Fixed by deriving `GameInitialized` in `OnGameStateChanged` instead:
  `state.IsGameActive || state.Winner != null` (the `Winner != null` half keeps the live view
  showing the winner banner after a race is won, until the operator resets or starts a new rack —
  matching existing behavior). Removed the now-redundant explicit `GameInitialized = true/false`
  assignments from `StartMatch`/`ResetMatch`, since the derived value already covers both.
- `dotnet build` clean across all four projects; `dotnet test` 33/33 (no Core logic changed —
  `ControlEndpoints` are thin routing wrappers over already-tested `GameManager` methods).
  Verified live end-to-end with a throwaway console harness (Core + Overlay only, referencing
  both projects directly, no WPF) that starts a real match via `GameManager.InitializeGame`,
  starts `OverlayHost` on a scratch port, and hits every `/api/control/*` endpoint via `HttpClient`
  while asserting on `GameManager.GetCurrentGameState()` after each call — confirmed score
  add/undo, shooter toggle, ball-group auto-flip, new-rack pocketed-ball clearing, and match reset
  (`IsGameActive` flips to `false`, players reset to blank) all work correctly. Also confirmed via
  a full `dotnet clean && dotnet build` + Controller relaunch that the app still starts cleanly on
  the Match Setup screen with correct defaults after these changes. Actually wiring a physical
  Stream Deck device to these URLs is still owed by the developer — no such hardware is available
  in this environment.

### 2026-08-14 — Confirmed in real OBS Studio: both overlay pages verified as browser sources

- The developer added `/overlay/scoreboard` and `/overlay/cueball` as actual OBS Studio browser
  sources (not just curl/screenshot checks from this environment) and confirmed both render
  correctly. This closes out the "visual QA in an actual browser/OBS browser source is still
  owed by the developer" caveat noted on every overlay changelog entry back through Phase 3 —
  no code change, just closing the loop on outstanding manual verification.

### 2026-08-14 — Cue ball overlay: training cross + larger contact dot

- Added a `.cross-pattern` element (CSS `::before`/`::after` lines) through the center of the
  cue-ball graphic, mimicking the cross printed on real spin-training cue balls, per developer
  request. Sized after a few rounds of live feedback: short lines spanning only the center ~22%
  of the ball (`inset` at 39%/61%) so it reads as a small reference cross rather than dividing
  the ball into quadrants.
- Enlarged `.contact-dot` from 20px to 34px for better visibility, again per live feedback.
- CSS/HTML-only change, no Core/Overlay-API logic touched; `dotnet test` unaffected (33/33).
  Verified live across three iterations: launched the Controller, opened `/overlay/cueball` in a
  browser, and refreshed after each CSS tweak per the developer's visual feedback.

### 2026-08-14 — Phase 4: Cue Ball Spin Overlay

- Added `PoolScoreboard.Core.Models.CueBallSpin` (`X`/`Y`, each a 0.0-1.0 fraction relative to
  the cue-ball graphic) as a nullable `GameState.CueBallSpin` — `null` means no contact point is
  currently placed. `GameManager` gained `SetCueBallSpin(x, y)` (clamps both into `[0, 1]`) and
  `ClearCueBallSpin()`, both following the existing "live, mid-match" mutation lifecycle
  (`RaiseGameStateChanged()` after every change, same as `PocketBall`/`SetCurrentShooter`).
- Per the developer's choice between manual-clear-only, auto-clear-on-score-only, or both: went
  with **both** — `AddPoint` now clears `CueBallSpin` unconditionally as its first action (before
  the score/win-check logic), and the overlay page carries its own "Clear" button for an early
  manual reset (e.g. after a foul, before the next point is scored).
- New `PoolScoreboard.Overlay.Endpoints.CueBallEndpoints` mirrors `ScoreboardEndpoints`'s
  pattern exactly: serves `/overlay/cueball` (HTML), `/overlay/cueball/style.css`,
  `/overlay/cueball/app.js` (all embedded resources), `GET /overlay/api/cueball/state` (one-shot
  JSON snapshot via new `CueBallStateDto`/`CueBallStateMapper`), and
  `GET /overlay/api/cueball/stream` (SSE, same per-connection `Channel<string>` relay off
  `GameManager.GameStateChanged`). Also adds two write endpoints specific to this page —
  `POST /overlay/api/cueball/contact` (body `{x, y}`, binds to a `CueBallContactRequest` record)
  and `POST /overlay/api/cueball/clear` — since the cue-ball page is the first overlay page that
  needs to *write* state rather than just read it; these aren't considered part of Phase 5's
  Stream Deck `/api/control/*` surface, which is for external button-triggered actions rather
  than a page's own click handler.
- The page itself (`Assets/CueBall/cueball.html/.css/.js`) renders the cue ball as a pure-CSS
  radial-gradient sphere (no bundled image needed, keeping with the offline/no-external-asset
  rule) with a red `.contact-dot` positioned via `left`/`top` percentages from the SSE-pushed
  `x`/`y` fractions. Clicking the ball computes the click position relative to the ball's
  bounding circle and clamps it to the circle's radius (so a corner-of-the-bounding-box click
  can't place the dot visually outside the sphere) before `POST`ing to `/overlay/api/cueball/contact`.
  Independent of the scoreboard page's SSE connection and DOM entirely — a separate OBS browser
  source pointed at `/overlay/cueball`, sized/positioned on its own.
- Registered `CueBallEndpoints.Map(app, gameManager)` in `OverlayHost.Start` alongside the
  existing `ScoreboardEndpoints.Map` call; added `Assets\CueBall\*` to the `Overlay.csproj`'s
  `EmbeddedResource` items (mirroring the existing `Assets\Scoreboard\*` entry).
- `dotnet build` clean across all four projects; `dotnet test` 33/33 (4 new tests: setting/
  clamping `CueBallSpin`, clearing it directly, and confirming `AddPoint` clears it). Verified
  live: launched the Controller and confirmed `/overlay/cueball` + its CSS/JS return 200, and
  exercised the full read/write/clear cycle via `curl` against `/overlay/api/cueball/state`,
  `/contact`, and `/clear` — state round-trips correctly through all three. Visual QA of the
  cue-ball graphic and dot placement in an actual browser/OBS browser source (including using
  OBS's "Interact" mode to click the source, since browser sources aren't normally
  mouse-interactive in a live scene) is still owed by the developer — no browser-rendering
  tooling is available in this environment.

### 2026-08-14 — Fix: ComboBoxes not displaying selected item text

- Root cause of the pre-existing bug noted in the previous entry: the four style/game-type
  `ComboBox`es had their items declared as plain `<system:String>` literals (e.g. `"EightBall"`)
  while bound via `SelectedValue` to enum-typed `GameViewModel` properties (`GameType`,
  `RaceToMode`, `EndCapStyle`, `ShooterIndicatorStyle`). WPF's `Selector` matches `SelectedValue`
  against each item's `SelectedValuePath`-resolved value using `Equals`; with `SelectedValuePath`
  unset, that resolved value is the item itself, so an enum instance was never `.Equals()` to a
  `string`, and the match silently failed — `SelectedItem`/`SelectionBoxItem` never got set, so
  the selection box always rendered blank even though the underlying property held the correct
  value (the reverse direction worked because selecting a string item let WPF's default
  `EnumConverter` parse it back into the enum when writing to the bound property).
- Fixed by changing each `ComboBox`'s child items from `<system:String>` literals to
  `<x:Static Member="enums:GameType.EightBall" />`-style references (added an `enums:` xmlns for
  `PoolScoreboard.Core.Enums` in `MainWindow.xaml`), so the items are actual enum instances of the
  same type as the bound property — `SelectedValue` matching now compares enum-to-enum and
  succeeds, and the default `ContentPresenter` still displays the enum's `ToString()` (e.g.
  "NineBall"), so the visible text is unchanged from before.
- `dotnet build` clean, `dotnet test` 29/29 (no logic changed — XAML-only fix). Verified live via
  a screenshot of the Controller's Match Setup screen: all four combo boxes (Game, Race-To Mode,
  End-Cap Style, Shooter Indicator) now display their selected text ("NineBall", "Single", "Dot",
  "Glow") instead of a blank selection box.

### 2026-08-14 — Bundled flag icon set (country + US state flags) for end-cap icons

- Downloaded and embedded 249 country/territory flag SVGs from
  [lipis/flag-icons](https://github.com/lipis/flag-icons) (MIT) — the `iso:true` subset of its
  `country.json`, renamed from ISO codes to display names (e.g. `us.svg` → `United States of
  America.svg`) — and 56 US state/territory/DC flag SVGs from
  [nibsbin/us-state-flags-svg](https://github.com/nibsbin/us-state-flags-svg) (no explicit repo
  license, but its README states the artwork is pulled from Wikipedia's public-domain holdings and
  frames the repo as "a public resource for artists" — flagged transparently in NOTES.md since it's
  a softer legal basis than flag-icons' explicit MIT license, proceeding since the developer named
  this source directly). Both sets live under `PoolScoreboard.Controller/Assets/Flags/{Countries,States}/`
  as WPF `Resource` build items (`pack://application:,,,/...`-addressable), not `EmbeddedResource`s
  — the idiomatic WPF way to bundle images, versus the manifest-stream approach used for the
  Overlay's HTML/CSS/JS text assets.
- Generated `PoolScoreboard.Controller/Assets/Flags/FlagCatalog.cs`: a static, hardcoded
  `FlagIconEntry` list (`Label`, `Group`, `PackUri`) per flag, sorted alphabetically within each of
  the two groups — no runtime resource-enumeration needed, so ordering and completeness aren't
  dependent on how the build packs resources.
- Added the `SharpVectors.Reloaded` NuGet package — WPF can't render SVG natively. It's a
  build-time/offline dependency only (same category as `CommunityToolkit.Mvvm`, not a CDN/runtime
  fetch), verified via a throwaway console probe that `FileSvgReader.Read(stream)` →
  `new DrawingImage(drawing)` correctly converts real downloaded flag files (including Nepal's
  non-rectangular flag) before wiring it into the app.
- New `FlagPickerWindow` (+ `.xaml.cs`): a modal thumbnail grid using SharpVectors'
  `SvgViewbox` bound directly to each entry's pack URI, grouped "STATES" (alphabetical) then
  "COUNTRIES" (alphabetical) per the developer's spec, each tile a borderless button with the flag
  image + name label. Selecting a tile sets `DialogResult = true` and exposes the chosen
  `FlagIconEntry`.
- `GameViewModel` gained `PickHomeFlagCommand`/`PickAwayFlagCommand`: opens the picker, and on
  selection reads the chosen flag's SVG bytes via `Application.GetResourceStream(entry.PackUri)`,
  base64-encodes them, and sets `player.EndCapIconDataUri = "data:image/svg+xml;base64,..."` —
  reusing the exact same property and live-preview pipeline the custom-file "Choose Icon..." picker
  already uses, so no Core, DTO, or Overlay changes were needed at all. A new "Choose Flag..."
  button sits alongside the existing "Choose Icon..."/"Clear" pair in each player's End-Cap Icon
  row in `MainWindow.xaml`.
- Extended `DataUriToImageSourceConverter` to branch on the data URI's declared MIME type:
  `image/svg+xml` → decode + `FileSvgReader` → `DrawingImage`; anything else (the existing raster
  file-picker path) keeps today's `BitmapImage` behavior. This one converter still backs the
  existing circular preview swatch for both icon sources.
- `dotnet build` clean, `dotnet test` 29/29 (unaffected — no Core/Overlay logic changed). Verified
  live: launched the Controller and confirmed it starts cleanly with the new package and ~305
  embedded assets (no missing-resource or XAML-parse errors), confirmed via a standalone probe that
  SharpVectors correctly converts real flag files at runtime. Full interactive verification of the
  picker grid itself (opening it, confirming STATES-then-COUNTRIES ordering and thumbnail
  rendering visually) is owed by the developer — this pass avoided driving the picker's file/window
  dialogs via UI automation per earlier feedback in this session about not wanting the mouse/
  keyboard driven directly.

### 2026-08-14 — Per-side backgrounds, always-black center, cap-dot roundness, real ball rendering fix

- `ColorTheme.Background` split further into `HomeBackground`/`AwayBackground` (mirroring the
  earlier `Accent` → `HomeAccent`/`AwayAccent` split) so each side's segment of the bar can be a
  distinct color, or the same color if the operator sets both equal. `.side-home`/`.side-away` in
  `scoreboard.css` now each carry their own glossy/flat gradient (`--bg-home*`/`--bg-away*` CSS
  vars); the outer `.pill` no longer paints a shared background since its children fully tile it.
- The center "Race To" segment (`.center`) is now hardcoded `background: #000000` — not driven by
  `ColorTheme` at all, per explicit instruction that it should always be black regardless of theme.
- Fixed `.cap-dot`'s roundness (`border-radius`) to scale with `--radius-scale` like every other
  rounded element (`calc(50% * var(--radius-scale))`) — previously it stayed a fixed circle even
  when the corner-roundness slider was turned down to a squared-off look.
- **Found and fixed a real rendering bug** while verifying the above (via a screenshot — the first
  in this project since none of the earlier UI work had ever been visually confirmed): the
  Controller's ball buttons showed correct *colors* but no digit and no stripe banding at all, for
  every ball. Root cause was two-fold: (1) `Text="{TemplateBinding Content}"` doesn't reliably
  convert a boxed `int` to a string in this context; (2) a `ControlTemplate.Triggers` `DataTrigger`
  toggling the stripe-vs-solid `Visibility` wasn't taking effect. Both were replaced with direct
  `{Binding Number}` / `{Binding IsStripe}` bindings (using the already-proven-working
  `{Binding Color}` Style-setter pattern) feeding `BoolToVisibilityConverter`/
  `InverseBooleanToVisibilityConverter`. Fixing this then surfaced a second bug: those two
  converters are declared in `App.xaml`, which *merges in* `Themes/Default.xaml` — but
  `StaticResource` lookups from *within* a merged dictionary's own Styles can't see the dictionary
  that merged them in, only their own keys and dictionaries they themselves merge. Fixed by
  declaring both converters locally in `Default.xaml` too.
- Widened the Color Theme label column (90px → 120px) so "Home Background"/"Away Background"
  don't truncate.
- `dotnet build` clean, `dotnet test` 29/29 (`SetColorTheme` test updated for
  `HomeBackground`/`AwayBackground`). Verified live with actual screenshots this time (via a
  PowerShell UI-Automation + `Graphics.CopyFromScreen` harness, since no dedicated screenshot tool
  is available in this environment): confirmed ball numbers and real stripe banding render
  correctly in both the Controller and the overlay ball tracker, confirmed the center segment
  renders black, and confirmed setting Home/Away Background to different hex values live-updates
  the overlay with two visibly distinct side colors before any match is (re)started.
- **Known pre-existing issue noticed, not fixed (out of scope for this pass):** none of the four
  `ComboBox`es bound via `SelectedValue` to an enum property (`Game`, `Race-To Mode`, and the two
  new Scoreboard Style dropdowns) visibly display their selected item's text — the dropdown arrow
  shows but the selection box itself renders blank, even though the underlying property value is
  set correctly. Likely a `SelectedValue`/string-item type-mismatch in `StandardComboBoxStyle`
  predating this session's changes (Game/Race-To Mode use the exact same pattern and are also
  affected). Flagging for a future pass since it wasn't part of what was reported this round.

### 2026-08-14 — Live match-setup preview, team names, visibility hierarchy, per-side colors + picker

- Added `GameManager.SetMatchPreview(player1, player2, gameType, raceToMode)` — updates
  `GameState.Player1`/`Player2`/`GameType`/`RaceToMode` without touching scores/`IsGameActive`
  (guarded to no-op while a game is active). `GameViewModel` calls it from every relevant setup
  field's `partial void On<Property>Changed` hook (`SelectedGameType`, `SelectedRaceToMode`, and
  now both `HomePlayer`/`AwayPlayer` `PropertyChanged` — previously only `HomePlayer` was
  subscribed) plus once in the constructor and after `ResetMatch()`, so player names, team names,
  game type, and Race-To all preview live on the overlay before "Start Match" is clicked, the same
  way `ScoreboardStyle` already did.
- The overlay now displays each player's team name (already present in the DTO, just never
  rendered): `scoreboard.html`/`.css`/`.js` gained a `.name-block` wrapping a `.team-name` line
  above `.name`, hidden automatically via `:empty` when a player has no team name set.
- Fixed the ball tracker and winner banner to depend on the score bar's visibility: hiding the
  score bar now hides both, regardless of their own individual toggle, since showing them without
  the bar they're anchored to doesn't make sense. Plain AND logic in `scoreboard.js`'s `render()`.
- `ColorTheme.Accent` split into `HomeAccent`/`AwayAccent` so each side's shooter-glow, shooter
  triangle, and end-cap dot can carry a different color (or the same, if both are set equal —
  the default). The winner banner now tints itself with the winning side's accent (`WinnerIsHome`
  added to the DTO/mapper). `GameManager.SetColorTheme`'s existing lifecycle is unchanged, but
  `GameViewModel` now applies it live the same way as `ScoreboardStyle` (previously it only
  applied at "Start Match", an oversight from the earlier styling work).
- Color entry got a picker: swatch squares next to each hex `TextBox` (Background, Home Accent,
  Away Accent, Text) are now `Button`s wired to a new `PickColorCommand` that opens
  `System.Windows.Forms.ColorDialog` and writes the chosen color back as hex (the hex `TextBox`
  is still there for direct entry/paste). Referencing WinForms via `UseWindowsForms=true` turned
  out to inject implicit global usings (`System.Windows.Forms`, `System.Drawing`) that collide
  with WPF's own `Application`/`Brush`/`Color`/`TextBox`/etc. across the whole project — resolved
  by referencing `Microsoft.WindowsDesktop.App.WindowsForms` directly via `<FrameworkReference>`
  instead, which pulls in `ColorDialog` without the colliding implicit usings.
- `dotnet build` clean (0 warnings), `dotnet test` 29/29 (2 new `SetMatchPreview` tests; existing
  `SetColorTheme` test updated for `HomeAccent`/`AwayAccent`). Verified live: launched the
  Controller and confirmed the pre-match `/overlay/api/scoreboard/state` snapshot already reflects
  the ViewModel's default game type/race-to (proving the preview path fires from construction, not
  just on edits) and that the served HTML/CSS/JS contain the team-name markup, the score-bar
  dependency logic, and the home/away accent split. Manually operating the new color-picker dialog
  and confirming the visual result in a browser is still owed by the developer (no GUI-automation
  tooling available in this environment).

### 2026-08-14 — Fixes: shooter-pointer direction, realistic ball rendering, live style preview

- Fixed the shooter-indicator triangle's direction: `shooter-pointer-home`/`shooter-pointer-away`
  had their `border-left-color`/`border-right-color` swapped, so each pointer's tip pointed *into*
  the center Race-To segment instead of out toward the shooting player's name/score. Corrected in
  `scoreboard.css`.
- Balls (both the Overlay's ball tracker and the Controller's ball buttons) now render like real
  pool balls instead of flat colored circles with plain text: a white number badge in the center,
  and for 9-15 a white ball body with a colored stripe band instead of a solid fill. Overlay:
  `ballElement()` in `scoreboard.js` builds a `.solid`/`.stripe` div with a nested `.ball-badge`
  span, using a `--ball-color` custom property; `scoreboard.css` draws the stripe via a
  `background-image`/`background-size` band clipped to the circle. Controller: `BallItemViewModel`
  gained an `IsStripe` (`Number > 8`) property; `BallButtonStyle` in `Themes/Default.xaml` now
  clips a `Grid` to a circle and layers a stripe-band `Rectangle` (shown only when `IsStripe`) or a
  solid `Ellipse`, plus a white badge `Ellipse` and the number `TextBlock` on top.
- `ScoreboardStyle` changes (corner roundness, scale, glossy/flat, end-cap, shooter-indicator mode)
  now apply immediately as the operator adjusts them in Match Setup, instead of waiting for
  "Start Match". `GameViewModel` gained `partial void On<Property>Changed` hooks for each style
  property that call a new `ApplyScoreboardStyle()` helper, which `StartMatch()` and `ResetMatch()`
  now call too (so a match reset re-applies the operator's chosen style instead of leaving the
  overlay on `GameManager`'s freshly-reset defaults until the next match start).
- `dotnet build` clean, `dotnet test` 27/27 (no test changes needed — these were rendering/wiring
  fixes, not new game-logic behavior). Verified live: launched the Controller, confirmed
  `/overlay/api/scoreboard/state`'s `style` field reflects defaults before any match is started
  (proving the live-apply path is reachable pre-match), and confirmed the served CSS/JS contain
  the corrected pointer directions and the new ball-rendering markup. Visually confirming the
  triangle direction and ball appearance in an actual browser is still owed by the developer (no
  screenshot/browser tooling available in this environment).

### 2026-08-14 — Configurable overlay styling + live show/hide animation

- Added `PoolScoreboard.Core.Models.ScoreboardStyle` (`CornerRoundness` 0-100, `OverallScale`
  50-200, `GlossyFinish`, `EndCapStyle`, `ShooterIndicatorStyle`) and `ScoreboardVisibility`
  (`ScoreBarVisible`/`BallTrackerVisible`/`WinnerBannerVisible`), plus the new `EndCapStyle`
  (`Dot`/`Hidden`) and `ShooterIndicatorStyle` (`Triangle`/`Glow`/`Both`) enums. Both live on
  `GameState` with defaults that reproduce the overlay's original hardcoded look exactly, so
  nothing changes visually until an operator touches the new controls.
- `GameManager` gained `SetScoreboardStyle` (clamps `CornerRoundness`/`OverallScale` into range)
  and `SetScoreBarVisible`/`SetBallTrackerVisible`/`SetWinnerBannerVisible` — the style setter
  follows `SetColorTheme`'s "set once at match setup" lifecycle, the three visibility setters
  follow `PocketBall`/`SetCurrentShooter`'s "live, mid-match" lifecycle.
- `/overlay/scoreboard` now reads these through new `ScoreboardStyleDto`/`ScoreboardVisibilityDto`
  fields on `ScoreboardStateDto`. `scoreboard.css`/`.js` apply corner roundness and overall scale
  as CSS-variable multipliers/transforms (`--radius-scale`, `--ui-scale`) rather than fixed
  pixels, add a glossy/flat toggle and a hideable end-cap, add a new triangle shooter-pointer
  (from the 2026-08-14 WNT screenshot) as a selectable alternative to the existing accent-glow —
  see PROGRESS.md's "Pending: WNT visual reference" above — and introduce a generic
  `.sb-hideable`/`.sb-hidden` slide+fade mechanism (inspired by overlays.uno's Billiards
  Scoreboard "scorebug" transitions) applied to the score bar, ball tracker, and winner banner
  independently. The winner banner's own win-detection visibility now combines with the new
  operator toggle (`winnerName present AND operator hasn't hidden it`) instead of the old
  bespoke CSS-only fade, which was removed to avoid two conflicting transitions on one element.
  A `hasRenderedOnce` flag in `scoreboard.js` snaps all three elements to their correct state
  instantly (no animation) on the very first SSE message of a connection — needed because the
  server resends the full snapshot on every reconnect (e.g. an OBS scene switch mid-match), not
  just true first page load.
- `GameViewModel`/`MainWindow.xaml`: a new "SCOREBOARD STYLE" section (roundness/scale sliders,
  glossy-finish checkbox, end-cap and shooter-indicator combo boxes) sits below the existing
  "COLOR THEME" section in match setup, applied via `SetScoreboardStyle` in `StartMatch()`
  alongside the existing `SetColorTheme` call. Three new live-view toggle buttons ("Score Bar" /
  "Ball Tracker" / "Winner Banner") call the three new `GameManager` visibility setters; a new
  `BoolToButtonStyleConverter` picks `ActiveButtonStyle`/`InactiveButtonStyle` to show each
  toggle's on/off state, reusing the existing button styles rather than adding new ones.
- `dotnet build` clean across all four projects; `dotnet test` 27/27 (9 new tests covering style
  defaults, `SetScoreboardStyle` value updates and range-clamping, and the three visibility
  setters). Verified live: launched the Controller and confirmed
  `/overlay/api/scoreboard/state` includes the new `style`/`visibility` JSON fields with correct
  defaults, and that `/overlay/scoreboard`'s HTML/CSS/JS serve the new markup/classes/functions
  (`sb-hideable`, `shooterPointerHome`/`Away`, `--radius-scale`/`--ui-scale`, `flat-finish`,
  `caps-hidden`, `shooter-glow`, `applyStyle`, `setElementVisible`, `hasRenderedOnce`). Full
  visual QA of the animations/sliders in an actual browser is still owed by the developer (no
  screenshot/browser-automation tooling available in this environment).

### 2026-08-13 — Phase 3: OBS overlay

- Added `PoolScoreboard.Overlay.OverlayHost` (`OverlayHost.Start(gameManager, port)`): builds a
  minimal `WebApplication`, binds Kestrel to `127.0.0.1:51234` explicitly (never `0.0.0.0`), and
  starts it synchronously via the `IHost.Start()` extension so WPF's `App.OnStartup` doesn't need
  to go `async void`.
- Added `ScoreboardEndpoints.Map`, serving `/overlay/scoreboard`, `/overlay/scoreboard/style.css`,
  `/overlay/scoreboard/app.js` (HTML/CSS/JS read from embedded resources, not physical `wwwroot`
  files — avoids copy-output/single-file-publish complications later), `/overlay/api/scoreboard/state`
  (JSON snapshot), and `/overlay/api/scoreboard/stream` (SSE: subscribes to
  `GameManager.GameStateChanged`, relays each change through a per-connection `Channel<string>`
  so the event-handler thread never touches the HTTP response stream directly, unsubscribes on
  client disconnect via `HttpContext.RequestAborted`).
- Added `PoolScoreboard.Overlay.Models.ScoreboardStateDto`/`ScoreboardStateMapper`: a JSON wire
  contract separate from `Core.Models.GameState`, camelCased via `JsonSerializerDefaults.Web`.
- `App.xaml.cs` now owns `SharedGameManager` (one `GameManager` for the app's lifetime, created
  before `OnStartup` runs) and starts/stops the Overlay host in `OnStartup`/`OnExit`.
  `GameViewModel`'s constructor now takes a `GameManager` instead of `new`-ing its own, and
  `MainWindow` passes `((App)Application.Current).SharedGameManager` — the Controller UI and the
  Overlay page now read/write the exact same game state, per CLAUDE.md's "never a second copy of
  state" rule.
- Built `/overlay/scoreboard`'s look from the WNT design tokens recorded in CLAUDE.md/NOTES.md:
  glossy violet pill bar (gradient computed at runtime from `ColorTheme.Background` via a small
  JS shade() helper, so any operator-chosen color still gets a lit-top/darker-bottom gradient),
  white rounded score badges with dark digits, a darker center "RACE TO N" segment (or "N / M"
  in Split mode), black circular end-caps with an accent-colored dot placeholder, a ball tracker
  row (home group — 8 — away group for 8-ball; numeric 1-9/1-10 row otherwise) with pocketed
  balls greyed out, and a current-shooter glow on the active side — the shooter-highlight and
  ball-tracker look aren't from a screenshot (none supplied yet), so these are reasonable
  defaults, revisable once more WNT references arrive.
- `dotnet build` clean across all four projects; `dotnet test` 18/18 (no new tests needed — no
  Core logic changed). Verified live: launched the Controller, confirmed `GET
  /overlay/scoreboard` and its CSS/JS return 200, confirmed `127.0.0.1`-only binding, and used a
  standalone harness (Core + Overlay only, no WPF) to confirm the SSE stream actually pushes a
  fresh JSON snapshot on `InitializeGame`, `AddPoint`, and `PocketBall` — not just on connect.
  Full visual QA in an actual browser/OBS browser source is still owed (no screenshot tooling in
  this environment).

### 2026-08-13 — Phase 2: Scoreboard UI

- `GameManager` gained `SetColorTheme`; `GameViewModel` now creates one `GameManager` in its
  constructor and keeps it for the app's lifetime (previously a new instance was created on
  every match start, which would have broken the single-shared-instance assumption Phase 3
  needs for the Overlay host).
- `PlayerViewModel` trimmed to setup-only fields (team/player name, Race-To target); live
  state (score, ball group, current shooter, pocketed balls) now lives on `GameViewModel`,
  mirrored from `GameManager.GameStateChanged` — the UI no longer keeps a second, disconnected
  copy of game state.
- Added `BallItemViewModel` (number, color, pocketed) and a `BallButtonStyle` (circular,
  colored, greys out via a `DataTrigger` on `IsPocketed`) shared by the 8-ball group displays,
  the center 8-ball, and the 9/10-ball numeric row.
- `MainWindow.xaml` now has two screens toggled by `GameInitialized`: match setup (game type,
  Race-To mode, player fields, color theme hex fields with swatch previews, Start Match) and
  live view (score +/-, current-shooter toggle, ball-group buttons, ball display, new-rack /
  reset-match). Added `InverseBooleanToVisibilityConverter` and `HexColorToBrushConverter`.
- Added live-view-only keyboard shortcuts in `MainWindow.xaml.cs`: Q/P score home/away, A
  undoes the last point, Space toggles shooter, N starts a new rack (guarded against
  `TextBox` focus and inactive outside the live view).
- `dotnet build` clean across all four projects; `dotnet test` 18/18. Launched the Controller
  to confirm it starts without a runtime binding/XAML crash — full visual QA of the live view
  is still owed since no screenshot tooling was available in this pass.

### 2026-08-13 — Phase 1: Core unit tests

- Added `PoolScoreboard.Core.Tests` (xUnit), referenced from and added to the solution.
  17 tests cover `GameManager` initialization, scoring (single and split Race-To modes),
  win detection, undo/reset, current-shooter toggling (including the no-op after a game
  ends), 8-ball ball-group assignment (auto-flip to the complementary group, no-op outside
  8-ball), and pocketed-ball tracking. `dotnet test` passes 17/17; `dotnet build` is clean
  across all four projects.

### 2026-08-13 — Phase 0: league system removed, domain model reworked

- Deleted `Enums/League.cs` and `Rules/RaceRules.cs`. Added `Enums/BallGroup.cs` and
  `Models/ColorTheme.cs`. Reworked `Player` (`RaceToTarget`/`BallGroup` replace
  `League`/`SkillLevel`), `GameState` (`RaceToMode`, `CurrentShooter`, `ColorTheme`,
  `PocketedBalls`), and `GameManager` (win detection off each player's own `RaceToTarget`;
  added `AssignBallGroup`, `SetCurrentShooter`, `PocketBall`/`UnpocketBall`/`ResetBalls`).
- Reworked `GameViewModel`/`PlayerViewModel` and `MainWindow.xaml`/`.xaml.cs`: dropped
  league/skill-level/Fargo-rating UI, added Race-To mode toggle (single mode mirrors Home's
  target to Away), 8-ball ball-group buttons, and a current-shooter toggle in place of the old
  at-table toggle.
- Fixed `PoolScoreboard.Overlay.csproj`: `Microsoft.NET.Sdk.Web` with `OutputType=Library`
  (it has no `Main` — hosted in-process by the Controller) and a `ProjectReference` to Core.
- `dotnet build` is clean across all three projects (0 warnings, 0 errors).

### 2026-08-13 — Scope reset

- Discarded the league-based design (APA/USAPL/BCA/TAP, skill level, Fargo rating) in favor
  of a general-purpose, operator-controlled scoreboard. Rewrote CLAUDE.md, NOTES.md,
  README.md, and this file to reflect the new target design and the Phase 0 rework needed to
  get the existing code there. No source code changed yet — see Phase 0 above.

### v0.0 — 2026-07-12 (superseded)

- Original project setup: PoolScoreboard.sln with three projects (Core, Controller, Overlay).
- League-based Core game logic (`GameManager`, `RaceRules`, `Player`, `GameState`).
- Documentation (CLAUDE.md, NOTES.md, PROGRESS.md, README.md) — since superseded by the
  2026-08-13 reset above.
- (Not previously logged here, found via `git log`: manual Race-To entry replacing
  auto-calculation, and an MVVM Controller UI foundation — both still league-aware and in
  scope for Phase 0 rework.)
