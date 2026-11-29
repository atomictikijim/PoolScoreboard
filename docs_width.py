import io


def read(path, bom=False):
    return io.open(path, encoding='utf-8-sig' if bom else 'utf-8').read()


def write(path, s, bom=False):
    io.open(path, 'w', encoding='utf-8-sig' if bom else 'utf-8', newline='').write(s)


def swap(path, old, new, bom=False):
    s = read(path, bom)
    if old not in s:
        raise SystemExit('missing in ' + path + ': ' + old[:110])
    write(path, s.replace(old, new, 1), bom)


# ------------------------------------------------------------------ the guard's own note
swap('PoolScoreboard.Controller.Tests/WindowFloorTests.cs',
     """/// where a floor is measured against what it must still show.
/// </para>
/// </summary>""",
     """/// where a floor is measured against what it must still show.
/// </para>
/// <para>
/// Heights only, and deliberately: a width floor is not the same promise. Measured, the Help window never spills a
/// control however narrow it gets and the flag picker wraps its tiles, so demanding a number from either would be
/// inventing one. The three windows that do spill — Match Setup, History and Records — have facts of their own.
/// </para>
/// </summary>""")

# ------------------------------------------------------------------ CLAUDE.md
swap('CLAUDE.md',
     """  removing Records' floor, which fails naming "PoolScoreboard.Controller\\RecordsWindow.xaml", and restoring it.
""",
     """  removing Records' floor, which fails naming "PoolScoreboard.Controller\\RecordsWindow.xaml", and restoring it.
  The other axis was swept too — every window from 1200 down to 260, 20 at a time and then at the break itself — and
  only three of the six spill a control when narrowed. `MainWindow` has `MinWidth="1060"`: its setup table is fixed
  columns 1022 across and below 1036 the AWAY column's box and Delete are drawn past the content's edge. `HistoryWindow`
  has `MinWidth="340"`: a row's columns need 276 and below 330 the Delete button goes past the edge; its subtitle is
  text, not a control, and clips below about 457, left as it is. `RecordsWindow` has `MinWidth="420"`: the head-to-head
  pickers need 354 and below 408 the second is drawn past the edge, a pair that can no longer be changed. `HelpWindow`
  and `FlagPickerWindow` get none — Help's page scrolls and its spills are body text, and the picker's tiles wrap, so
  neither loses a control however narrow it is, and a number there would be invented. The facts are one line each,
  `TheDeleteButtonsStayInsideANarrowWindow`, `TheTwoPickersStayInsideANarrowWindow` and
  `TheSetupFormStaysInsideANarrowWindow`, over two shared helpers: `AtItsNarrowest` sets the width from `MinWidth` and
  refuses a window without one, and `ControlsPastTheEdge` reports every visible control drawn past the content's right
  edge — the line a grid crosses by painting over its neighbours. `WindowFloorTests` stays a height guard on purpose: a
  width floor is only owed by a screen whose content has a fixed width, so requiring one everywhere would invent
  numbers for the two windows that need none. Proved by removing each of the three `MinWidth`s in turn, which fails the
  fact that owns it, and by removing Records' `MinHeight`, which still fails the height guard.
""",
     bom=True)

# ------------------------------------------------------------------ UAT.md
swap('UAT.md',
     '4. Do the same to the flag picker, opened from Choose Flag.\n',
     '4. Do the same to the flag picker, opened from Choose Flag.\n'
     '5. Now drag each window\'s right edge inwards as far as it will go, on the main window with a match set up.\n',
     bom=True)

swap('UAT.md',
     """but that button.
""",
     """but that button. Narrowed, Records stops with both head-to-head pickers still inside it, History with every match's
**Delete** beside it, and the main window with the whole setup table — while Help and the flag picker go narrower,
their page and their tile grid giving way rather than any control being cut off.
""",
     bom=True)

# ------------------------------------------------------------------ PROGRESS.md
swap('PROGRESS.md',
     '## Change Log\n\n',
     """## Change Log

### 2026-11-29 — The width axis, and a trim of the floor guard

- The guard was reviewed: its `double.TryParse` projection became one `Size(root, attribute)` helper used for the one
  attribute it reads. It stays a height guard on purpose — measured, only three of six windows spill a control when
  narrowed, so requiring a `MinWidth` everywhere would invent numbers for the Help window and the flag picker.
- Swept all five unwalled windows from 1200 down to 260 and then at each break: `MainWindow` spills below 1036 (its
  setup table's fixed columns are 1022 across, and the AWAY box and Delete go past the edge), `HistoryWindow` below 330
  (a row's columns need 276, so its Delete button is cut), `RecordsWindow` below 408 (the head-to-head pickers need
  354). `HelpWindow` never spills a control — only body text, which clips (worst at 337) — and `FlagPickerWindow`
  wraps its tiles (natural width 26924 in one row) and spills nothing at any width.
- Floors: 1060 / 340 / 420, each with a margin over its break (24 / 10 / 12) and a comment above the window. No floor
  for Help or the picker, with the reason written down.
- Three facts, one line each, over two new shared helpers: `AtItsNarrowest` (sets `Width` from `MinWidth`, refuses a
  window without one) and `ControlsPastTheEdge` (every visible control drawn past the content's right edge), so no fact
  repeats the measuring.
- 0.52.43 — 197 Core + 47 Overlay + 257 Controller, 0 warnings.


""")

swap('Directory.Build.props', '<VersionPrefix>0.52.42</VersionPrefix>', '<VersionPrefix>0.52.43</VersionPrefix>')
print('documented')
