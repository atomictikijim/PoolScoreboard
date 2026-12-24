# User Acceptance Tests

Manual checks for behaviour a unit test cannot see: what a window looks like, what survives closing the app, and
what a person would call wrong. The automated suite covers the logic behind each of these (see CLAUDE.md,
"Testing Notes"); this file is the part that still needs eyes and a mouse.

Run them against a Debug build of the Controller:

```powershell
dotnet build
PoolScoreboard.Controller\bin\Debug\net8.0-windows\PoolScoreboard.Controller.exe
```

Record the outcome next to each scenario when you run it, and add a scenario here when you add a behaviour worth
checking by hand. Match history is filed to `%AppData%\PoolScoreboard\history.json`; deleting that file (with the
app closed) resets every scenario below to a blank history.

## Match history

A finished match records itself the moment it is won: "Saved to history" appears beside the winner banner, and
**RESET MATCH** loses nothing. **SAVE TO HISTORY** appears only if that write failed, as a retry. The **History**
button in the top bar, beside **Help**, lists what has been saved, newest first, with each name's wins, and lets a
single match be deleted behind a confirmation.

### MH-1 — Empty history

*Precondition:* no `history.json` (or delete it with the app closed, then relaunch).

1. Click **History** before playing anything.

*Expected:* the window opens at once with no win chips and the sentence "No matches recorded yet — finish a match
and it appears here." No rows, no header over an empty table. Close returns to whichever screen was behind it.

### MH-2 — A win records itself

*Precondition:* empty history; two different player names filled in; 8-Ball, Race-To 2.

1. Press **START MATCH** and score Home to 2 so the winner banner appears.
2. Click **History** without pressing anything.
3. Close it, then press **RESET MATCH**.

*Expected:* at step 2 the history already holds the match, with no button pressed: "Saved to history" is beside
the banner, `history.json` exists and is readable JSON with a `matches` list and `"fileVersion": 1`, and **History**
shows one row: today's local date and time, the Home name, `2 – 0`, the Away name, **Won by** the Home name, and one
win chip reading the Home name with 1. Step 3 leaves that row in place.

### MH-3 — The save button is absent unless a write failed

*Precondition:* any.

1. Look at the live view at match setup, again mid-match at 1–0, and again once the winner banner is up.
2. Press **RESET MATCH**.

*Expected:* no save button at any of the three, because the win files itself; "Saved to history" appears with the
winner banner and goes again after **RESET MATCH**.

### MH-4 — One record per match

*Precondition:* MH-2 done, with the winner banner still showing.

1. Toggle the shooter, pocket two balls, press **NEW RACK**.
2. Click **History**, close it, and click it again.

*Expected:* "Saved to history" stays up and there is no save button; steps 1 and 2 leave exactly one row for that
match — same time, same score, every time.

### MH-5 — A saved match stays saved across a relaunch

*Precondition:* a saved match still showing with its banner (do not press RESET).

1. Close the window, relaunch the app.
2. Look at the live view, then click **History**.

*Expected:* the banner and "Saved to history" are both there, no save button is offered, and History shows the same
single row — the app read the file rather than filing the match a second time.

### MH-6 — A rematch is a new record

*Precondition:* MH-2 done, same two players.

1. **RESET MATCH**, start again, and win 2–0 the same way.

*Expected:* the new match files itself — "Saved to history" is up with its banner and no button is offered — and
History shows two rows with identical names and score but different times; the Home chip reads 2.

### MH-7 — Correcting the winning point does not need a second save

*Precondition:* a match just saved, Home won at 2–0.

1. Press Home **−** (the banner clears), then Home **+** (the banner returns).
2. Open **History**.

*Expected:* "Saved to history" goes with the cleared banner and comes back with it, no save button appears, and
History still has one row for that match — the correction did not make a new match.

### MH-8 — One player across spellings

*Precondition:* empty history.

1. Play and save three matches, typing the same person's name as `Bob`, then `bob`, then `Bob ` (trailing space).

*Expected:* one chip for that person with 3 wins, not three chips. The spelling shown is the one from the most
recent match.

### MH-9 — Split race, and a side with no name

*Precondition:* empty history; Race-To **Split** with Home 7 and Away 5; Away's name left blank.

1. Start the match, let Home win 7–4, and save it.
2. Click **History**.

*Expected:* the row reads `7 – 4`, the Away cell shows `—` rather than being blank or crashing, **Won by** names
Home, and only Home appears in the chips.

### MH-10 — Deleting one match

*Precondition:* at least two saved matches with different players.

1. Open **History** and press **Delete** on the newest row.
2. Answer **No** to the confirmation.
3. Press **Delete** again and answer **Yes**.
4. Close the window, reopen it, and look at the win chips.
5. If you deleted the match still won behind the dialog, look at the live view after closing it.

*Expected:* step 2 changes nothing. Step 3 removes just that row — the others stay in their order, and any chip
that existed only because of the deleted match is gone while the rest keep their counts. Step 4 shows the same:
the deletion is in the file, not just on screen. `history.json` no longer contains that match. At step 5 the
banner is still up but "Saved to history" is gone and **SAVE TO HISTORY** is offered again, because the record it
was reporting has been deleted.

### MH-11 — Deleting the last match

*Precondition:* exactly one saved match.

1. Open **History**, delete it, and confirm.

*Expected:* the placeholder sentence from MH-1 comes back, the chips are empty, and the window does not close or
error.

### MH-12 — Read-and-delete only, and modal

*Precondition:* at least one saved match.

1. Open **History**: try to edit anything, click a row's text, and try to use the window behind it.
2. Close with the button, then reopen and close with the title-bar X.

*Expected:* nothing is editable, row text does nothing when clicked, Delete and Close are the only controls, the
main window does not respond while the history is open, and both ways of closing work — the app and the overlay
keep running.

### MH-13 — A damaged history file

*Precondition:* app closed; `history.json` replaced with the text `{ not json`.

1. Relaunch and click **History**.

*Expected:* the empty-state sentence rather than a crash, and the bad file preserved as `history.corrupt.json`.
Opening History must not create a new `history.json` on its own, and saving a new match afterwards starts a fresh
history.

### MH-14 — Nothing else moved

*Precondition:* any.

1. Compare the setup screen and the live view with how they looked before the history existed.

*Expected:* unchanged, except that the live view says "Saved to history" when a match is won, and the top bar gains
**History** next to **Help**. History still opens while the overlay is off (for example with another program
holding the overlay port).

## Shot clock

The overlay draws a countdown only while a shot's clock is showing. It is started by `T` on the live view or by the
Stream Deck start button, at the length chosen in Match Setup, and it is not the same thing as a match timer: a new
rack, a reset or a won match hides it. Each player can call one extension per rack with `E`, the CALL EXTENSION
button, or the Stream Deck button. It can be held where it is with `H` — or the PAUSE / RESUME button beside the
readout — and counts down from that same time when released.

### SC-1 — Nothing before a match

1. At Match Setup, press `T`.

*Expected:* nothing happens — no clock on the overlay, nothing in the Controller. The key is live-view only, like
the others.

### SC-2 — A countdown, started by hand

*Precondition:* a match running, the overlay open in a browser.

1. Press `T`.
2. Watch the overlay without touching anything else for the full countdown.

*Expected:* a "SHOT 0:40" pill appears under the score bar and counts down on its own to 0:00, turning red for the
last five seconds. It reaches 0:00 and stays there — OBS keeps showing it, the app is not frozen.

### SC-3 — Pressing again restarts the whole shot

1. Start the clock, wait about 15 seconds, then press `T` again.

*Expected:* the display jumps back to 0:40 rather than continuing from 0:25 — each press is a fresh shot.

### SC-4 — A point starts the next shot's clock

*Precondition:* a clock running.

1. Score a point (keyboard `Q` or `P`, or the Stream Deck).

*Expected:* the clock restarts from 0:40 for the next shot. A match where the clock was never started must not sprout
one when a point is scored.

### SC-5 — Hiding it

1. Start the clock, then press **NEW RACK**.
2. Start it again, then **RESET MATCH**.
3. Start it once more, then press the Stream Deck hide button (`/api/control/shotclock/clear`).

*Expected:* each of the three removes the clock from the overlay at once. Steps 1 and 2 also do what they already
did to the score and balls; nothing else on the overlay changes.

### SC-6 — What is written down

1. Open **Help** and read the Stream Deck endpoint list, then the shortcut list.

*Expected:* all three shot-clock endpoints appear with the current port, and both `T — start or restart the shot
clock` and `E — call the current shooter's extension` are listed with the other shortcuts.

### SC-7 — The lengths come from Match Setup

*Precondition:* the Controller on Match Setup.

1. Set **Shot length** to `20` and **Extension** to `10`, then START MATCH and press `T`.
2. Watch a full countdown, letting the field lose focus before starting.
3. Set **Shot length** to `2`, tab away, and start a match.

*Expected:* the pill counts down from 0:20 rather than 0:40. The `2` snaps back to `5` as soon as the field loses
focus, because that is the shortest length the clock will use — the field never claims a length the clock is not on.

### SC-8 — An extension, once each

*Precondition:* a match running with a clock started, extension set to 10.

1. Press `E` (or CALL EXTENSION).
2. Press it again straight away.
3. Toggle the shooter, then press `E`.
4. Press NEW RACK, start the clock, and press `E`.

*Expected:* step 1 adds 10 seconds to the countdown that is already running — it does not jump back to the full shot.
Step 2 changes nothing, because that player has had theirs. Step 3 adds 10 seconds for the other player, whose
extension was still there. Step 4 adds another 10, because a new rack gives both of them one back.

### SC-9 — A ball or a shooter change starts the next shot

*Precondition:* a clock running with a few seconds spent.

1. Click a ball in the live view to mark it pocketed.
2. Click the same ball again to bring it back.
3. Press Space to toggle the shooter.

*Expected:* step 1 restarts the countdown at the full length; step 2 changes nothing, because putting a ball back is
a correction rather than a shot; step 3 restarts it again. Nothing happens to the clock in any of the three if it was
never started.

### SC-10 — A won match has no clock

*Precondition:* a clock running, and a match one point from its target.

1. Score the winning point.
2. Press `T`, then `E`.

*Expected:* the clock disappears as the winner banner appears, rather than restarting behind it, and neither key
brings it back while the banner is up. RESET MATCH returns to setup with no clock.

### SC-18 — The keys work while OBS has focus

*Precondition:* a match running, OBS in front, the Controller behind it but visible so its score can be watched.

1. With OBS focused, press `Ctrl+Shift+Q` and `Ctrl+Shift+P`.
2. Press `Ctrl+Shift+Space`, then `Ctrl+Shift+A`.
3. Press `Ctrl+Shift+T`, then `Ctrl+Shift+E`, then `Ctrl+Shift+H` twice.
4. Press `Ctrl+Shift+N`.
5. Click RESET MATCH in the Controller, click back into OBS, and press `Ctrl+Shift+Q` again.
6. Type into any text field in OBS while the chords are registered (during step 3, for instance), including an
   AltGr character such as `@` or `€` if the keyboard has one.

*Expected:* every chord in steps 1-4 changes the Controller exactly as its own key does — a point each side, the
shooter flipped and then put back by the undo, a clock started and then given its extension, held and released
again, a new rack leaving the Clock waiting. Step 5 does nothing at all, because the chords are released at setup. Step 6 types normally: only
Ctrl+Shift+letter is taken, never a bare letter, the spacebar, or anything AltGr types.

### SC-21 — A chord moved because another program uses it

*Precondition:* a match running, OBS in front, and a program on the machine whose own `Ctrl+Shift+Q` shortcut does
something visible — a browser's reopened tab, for instance.

1. At Match Setup, click **CHORDS**, and pick **Z** for **Home point**.
2. With the Controller in front, press `Ctrl+Shift+Z`, then press `Ctrl+Shift+Q`.
3. Close the app and reopen it, start a match, and press `Ctrl+Shift+Z` with OBS focused.
4. Back on **CHORDS**, put **Away point** on the chord **Home point** holds.

*Expected:* step 1 saves as it is made — the row reads `Ctrl+Shift+Z` and the status line says so. Step 2 gives Home one
point, and the chord it used to be on does nothing. Step 3 still answers on the new chord, because it was saved in the
profile. Step 4 is refused in the status line, naming both rows and the chord, and neither chord changes.

### SC-17 — Undo takes back more than a point

*Precondition:* a match running, the live view in front, nothing scored yet.

1. Press `Space` to put the other player at the table, then press `A`.
2. In 8-ball, press a group button (SOLIDS or STRIPES), then press `A`.
3. Pocket a ball on the tracker, then press `A`.
4. Score a point, then press `A`.
5. Press `A` five more times with nothing left to undo.

*Expected:* each `A` puts the screen back to before the press in front of it — the shooter returns to where it was,
both groups read unassigned again, the ball comes back on the table, the score drops by one. Step 5 changes nothing
and does not crash: an empty history is simply ignored.

### SC-16 — The overlay says when its stream is dead

*Precondition:* the Controller running with a match up, OBS (or a browser) showing both `/overlay/scoreboard` and
`/overlay/cueball` side by side, and `Stale Cue: Off` on the OVERLAY row.

1. With the cue off, close the Controller and watch both overlays for ten seconds.
2. Relaunch the Controller, press `Stale Cue` so it reads `On`, and confirm both overlays look normal.
3. Close the Controller again and watch.
4. Relaunch and watch.

*Expected:* step 1 leaves both overlays exactly as they were — frozen numbers and a frozen cue ball, no mark, by
design. Step 3 shows the board dimmed and drained of colour after about four seconds, with a red `SIGNAL LOST` badge
at the bottom, and the cue ball dims and drains with its own badge at the same moment, so the two pages name one
fault rather than one page naming it. Both stay that way. Step 4 brings both back to full colour and takes both badges
away on the first frame, with no refresh.

### SC-22 — Help names the build that is running

*Precondition:* a build from a release download (not the repository's own), installed or unzipped and running.

1. Open **Help** from the top bar.
2. Read the bottom-left of the window, beside **Close**, without changing page.
3. Click through all four pages and read the same line on each.
4. Compare it with the release the install came from.

*Expected:* the footer reads `Version …` and the number is the release's, without the tag's `v`, its `-beta` suffix or
the commit hash the build carries; the line is in the same place on all four pages and never moves with the page's
scroll. A build whose footer names a different number from the download it came in is the fault this check exists for.

### SC-23 — The cue-ball dot from the Controller

*Precondition:* a match running, the Controller's live view in front, and OBS (or a browser) showing `/overlay/cueball`.

1. Click the upper-left part of the **CUE BALL** pad beside the ball display.
2. Click the pad again near a corner, outside the circle.
3. Press **Clear** beside the pad.
4. Click the pad again, then click the ball on `/overlay/cueball` itself (via OBS Interact) and look at the Controller.
5. Score a point with `Q`.

*Expected:* step 1 puts a red dot on the cue ball in the Controller and at the same spot on `/overlay/cueball`. Step 2
pulls the dot onto the rim in the direction of the click instead of placing it off the ball. Step 3 removes the dot from
both screens. Step 4 shows the page's click on the Controller's pad at the same point. Step 5 clears both dots as the
next shot begins.

### SC-15 — The live view says who still has an extension

*Precondition:* a match running, the Controller's live view in front, the header readable.

1. Read the two chips after `EXTENSIONS` before anything is called.
2. Press `T`, then CALL EXTENSION once for the current shooter.
3. Toggle the shooter to the other player and press CALL EXTENSION.
4. Toggle back to the first player and press CALL EXTENSION again.
5. Press NEW RACK.

*Expected:* step 1 reads `Home: 1 left  Away: 1 left` and CALL EXTENSION is live. Step 2 leaves the shooter's chip at
`Home: used`, dimmed, with the other side still `1 left`, and CALL EXTENSION greys out — it does not respond to a
click, and `E` does nothing either. Step 3 spends `Away` the same way, so the button is live again after the toggle
and grey again after the call. Step 4 leaves the greyed button alone, because there is nothing to press. Step 5 puts
both back to `1 left` with the button live again.

### SC-14 — The Controller reads the clock out too

*Precondition:* a match running, the Controller's live view in front.

1. Without starting anything, look at the top left of the live view.
2. Press NEW RACK.
3. Press `T` and watch for about five seconds.
4. Let the shot run past zero.

*Expected:* step 1 shows nothing — there is no clock. Step 2 shows `SHOT CLOCK 0:40 · waiting`. Step 3 changes to
`0:32 · running` and counts down on its own, second by second, without touching the overlay. Step 4 settles on
`0:00 · time up`, which stays until the clock is hidden or the rack is reset.

### SC-13 — A new rack resets the clock but does not start it

*Precondition:* a match running with a clock started, and the overlay open in a browser.

1. Press `N` (NEW RACK), then wait about fifteen seconds without touching anything.
2. Press `T`.
3. Press NEW RACK again, then press the Stream Deck hide button (`/api/control/shotclock/clear`).

*Expected:* step 1 leaves the clock on screen at the full shot length, dimmed and not counting — a fresh rack's
allowance, waiting. Step 2 starts it from the full time. Step 3 removes the waiting clock, so hiding works on a
clock that was never started.

### SC-12 — The money ball stops the clock

*Precondition:* a match running with a clock started, and a rack where the money ball is still on the table.

1. Mark any other ball pocketed.
2. Start the clock again, then mark the money ball pocketed (the 8 in 8-Ball, 9 in 9-Ball, 10 in 10-Ball).
3. Start the clock, then click the money ball again to bring it back, and start it once more.

*Expected:* step 1 restarts the countdown for the next shot. Step 2 removes the clock from the overlay instead of
restarting it, because the rack is over. Step 3 shows the same "bring it back and restart" behaviour as any other
ball — the clock only stops when the money ball leaves the table, not when it is put back.

### SC-11 — The countdown as a line, or as numbers

*Precondition:* a match running with the overlay open in a browser.

1. Press **Shot Clock: Time** in the OVERLAY row, then start the clock with `T`.
2. Watch the shot out.
3. Press the button again (it now reads **Shot Clock: Line**) and start another shot.
4. Restart the Controller and read the button's label.

*Expected:* step 1 swaps the pill's numbers for a green line that drains from the right and runs out as the time
does. Step 2 turns it red for the last five seconds, and at 0:00 the whole track fills red rather than going
empty — an empty line would look like a clock nobody started. Step 3 brings the numbers back, and both drawings
agree about when the clock is nearly up. Step 4 still shows **Shot Clock: Line**,
because the choice is saved with the rest of the look.


### SC-19 — A clock that can be held

*Precondition:* a match running, the overlay open in a browser, and the Controller's live view in front.

1. Press `T`, let a few seconds run, then press `H`.
2. Wait ten seconds without touching anything.
3. Press `H` again.
4. Press `H`, score a point, then look at the clock.
5. Start the clock again, press `H`, and press the Stream Deck hide button.
6. Press `N`, then look at the PAUSE button.
7. With OBS focused, press `Ctrl+Shift+H` twice.

*Expected:* step 1 freezes the clock — the header reads `0:3x · paused`, the button says **RESUME**, and the overlay
keeps the same numbers, dimmed, with a `PAUSED` badge instead of counting down. Step 2 changes nothing: the time is
held, not spent. Step 3 counts down from that same number rather than from 0:40, and the button reads **PAUSE**
again. Step 4 starts the next shot at its full length from the point instead of resuming the held one. Step 5
leaves no clock on screen and no PAUSE button beside it. Step 6 shows the dimmed `0:40 · waiting` clock with the
button greyed out, because there is nothing to freeze. Step 7 holds and releases the clock from the global chord,
exactly as `H` does, and the button's own state agrees.

### SC-20 — The overlay says who still has an extension

*Precondition:* a match running, the overlay open in a browser beside the Controller's live view.

1. After the break, look at the overlay's score bar and the Controller's live view.
2. Start the clock, then press CALL EXTENSION (or `E`).
3. Press `N` (new rack) and look at the overlay again.
4. Score out the match, then press RESET MATCH.

*Expected:* step 1 shows a small `EXT` tag under each player's name, outlined in that side's accent colour,
matching a `1 left` chip for each player in the header. Step 2 greys the shooter's tag in place — neutral outline,
half faded — while the other player's stays lit, and the header chip reads `used`. Step 3 lights both tags again,
because a new rack hands each player one back. Step 4 hides both tags: nothing is left to spend once the match is
over, and at setup there is no rack to spend it in, while the score bar itself stays on screen.

### SC-24 — The shot clock comes back with the resumed match

*Precondition:* a match running with the overlay open in a browser and the Controller's live view in front.

1. Start the clock with `T`, let about ten seconds run, press CALL EXTENSION, then close the Controller.
2. Relaunch the Controller at once and look at the overlay and the header.
3. Press `H`, wait, then press `H` again.
4. Close the Controller while the clock is running, wait longer than a full shot, relaunch, then press `T`.
5. Start the clock, press `H`, close the Controller, wait a minute, relaunch, then press `H`.
6. Press `N`, close the Controller, and relaunch.

*Expected:* step 2 shows the clock still counting down the same shot, at the time really left rather than at
`0:40` or not at all, and the shooter's chip still reads `used` with CALL EXTENSION greyed. Step 3 holds that
number and counts down from it, not from the full shot. Step 4 shows `0:00 · time up` on both screens — the shot
did run out while the app was closed — and `T` starts a fresh shot. Step 5 comes back still held at the same
number, with `RESUME` beside it, and step 5's `H` counts down from it. Step 6 shows `0:40 · waiting`, still not
counting.

## Setup presets

The **SETUP PRESET** row at the top of Match Setup saves the screen's setup under a name and puts it back with one
pick: the look, the game type, the Race-To mode, both shot-clock lengths and the overlay port. Player names are not
part of a preset. The row is a picker, a name box, **SAVE PRESET**, **Delete** and a line of status text — there is no
dialog anywhere in it. Presets live in `%AppData%\PoolScoreboard\presets.json`; deleting that file with the app closed
gives every scenario below a blank list.

### SP-1 — Saving what is on screen

*Precondition:* no `presets.json`; nothing started.

1. Set 8-Ball, Split, a shot length of 35 and an extension of 25, and change one colour.
2. Type `House A` in the name box and press **SAVE PRESET**.

*Expected:* the status line reads `Saved 'House A'.`, the picker now lists `House A` but is not left showing it as
picked, and `presets.json` exists with one entry holding those four values and the colour. **SAVE PRESET** is
disabled while the name box is empty or blank, and **Delete** is disabled until a preset is picked.

### SP-2 — Applying a preset

*Precondition:* SP-1 done.

1. Change the game type to 10-Ball, the shot length to 60 and the colour back.
2. Pick `House A` in the picker.

*Expected:* the screen returns to 8-Ball, Split, 35/25 and the saved colour, the status line reads `Applied 'House A'.`,
and the overlay preview follows — the ball layout swaps to the 8-ball display without pressing anything else.

### SP-3 — A second preset, and a repeated name

1. With SP-1 done, change the setup, type `House B` and save.
2. Change the setup again, type `house a` and save.
3. Pick `House A`.

*Expected:* after step 1 the picker lists both names alphabetically. After step 2 there are still two entries — the
second save replaced `House A` with the new values, and the picker keeps one entry per name. At step 3 the shot
lengths and the rest of the setup show the values from step 2, and the status line reads `Applied 'House A'.`

### SP-4 — Deleting

1. Pick `House A` and press **Delete**.

*Expected:* it disappears from the picker and from `presets.json`, the other preset is untouched, **Delete** is
disabled while nothing is picked, and relaunching does not bring it back.

### SP-5 — The setup comes back after a relaunch

*Precondition:* no match started; the app open on Match Setup.

1. Set 8-Ball, Split, a shot length of 35 and an extension of 25 (or pick a preset that holds them).
2. Close the app and relaunch.

*Expected:* Match Setup opens on 8-Ball, Split, 35/25 — the choices last used are saved in `settings.json`, not
only in a preset. Reset Match keeps them. Starting a match, closing mid-match and relaunching resumes that match
with its own choices instead.

### SP-6 — A damaged preset file

*Precondition:* the app closed.

1. Replace `presets.json` with the text `{ not json` and relaunch.

*Expected:* Match Setup opens normally with an empty picker, and the bad file is preserved as `presets.corrupt.json`.
Saving a preset afterwards starts a fresh list.

## Player records

The **Records** button on the top bar opens a read-only view of `history.json`: one row per name that has played, and
how any two picked names stand against each other. It deletes nothing and files nothing — a match enters the history
when it is won, and the History window is still the only place one is removed.

### PR-1 — An empty history

*Precondition:* no `history.json` (or delete it with the app closed, then relaunch).

1. Click **Records**.

*Expected:* the window opens at once with no rows, the sentence "No matches recorded yet — finish a match and its
players appear here.", both pickers empty and "No two players to compare yet." in the panel — an empty list is not a
choice it can ask for. Close returns to whichever screen was behind it.

### PR-2 — Every name that played, not just the winners

*Precondition:* three matches filed: Alice beat Bob 2–1, Bob beat Alice 2–0, Alice beat Carol 3–2.

1. Click **Records**.

*Expected:* three rows — Alice 3 played / 2 won / 1 lost / 67%, Bob 2 / 1 / 1 / 50%, Carol 1 / 0 / 1 / 0% — most wins
first. Carol's row is there even though she has won nothing. The two who have won the most, Alice and Bob, are already
picked, and the panel reads "Alice 1 – 1 Bob" with "2 matches" and the date and score of the last one they played.

### PR-3 — Picking a different pair

1. With PR-2 done, pick `Carol` in the lower picker.

*Expected:* the panel reads "Alice 1 – 0 Carol" with "1 match" and the score of the one match they played. Picking
`Alice` in the lower picker as well changes nothing but the wording — the panel says "Pick two different players."

### PR-4 — Dragging the windows short

1. With PR-2 done, drag the Records window's bottom edge upwards as far as it will go.
2. Do the same to History and to Help.
3. Do the same to the main window, on the setup screen and again during a match.
4. Do the same to the flag picker, opened from Choose Flag.
5. Now drag each window's right edge inwards as far as it will go, on the main window with a match set up.

*Expected:* each window stops at its own floor rather than going shorter — Records with the whole head-to-head panel,
border and both lines, still inside it; History with two match rows and their Delete buttons beside them; Help with all
four nav buttons — and **Close** still on the window in every case. Before this, dragging could leave a blank history
with no bar, half a head-to-head panel, or a nav button sliced in two. The main window stops with its top bar, the form
still scrolling behind it and **START MATCH** on the window, and during a match with **NEW RACK** and **RESET MATCH**
still on it, and the flag picker with the STATES heading and two whole rows of flags above **Cancel**.
Narrowed, Records stops while a name in its table still reads as a name — whole, with clear space before the PLAYED
count, the PLAYED/WON/LOST/WIN % headings still apart, and both head-to-head pickers beside it — and History while each
match's two names still read, each with clear space before the score and before the winner's name, every **Delete** and
**WON BY** inside the window and the sentence above the list wrapped onto two lines rather than cut off, the main window
with the whole setup table still on it, and Help stopping with its page beside the nav still a column you can read —
lines of a sentence or two rather than three words —
while the flag picker goes narrower still, its tile grid giving way rather than anything being cut off. Before the
readability pass, History's floor left four characters of a name and Records' one; nothing was cut off, and nothing on
either row could be read. A name that ends in an ellipsis on either row shows all of itself when the pointer rests on
it, which is the only way to tell two long names apart at a floor.
With a match running, the main window narrowed to its floor still shows both player names in full, both scores between
their − and +, and the shot clock's reading beside its label rather than under **CALL EXTENSION** — the screen an
operator watches, which no check covered before.

## Overlay look

The overlay is a browser source, so its size is whatever OBS (or the browser window) gives it. The board's own
scale is the Scale slider on Match Setup: it grows about its top centre and never past the edge of the source it
is captured in.

### OL-1 — A bigger board stays centred and whole

*Precondition:* the overlay open in a browser window wider than the board, and the Controller's setup screen open.

1. Drag the Scale slider to 200%, then look at the overlay.
2. Start a match and its shot clock, so the board is at its tallest.
3. Make the browser window narrower than the board at that scale, without touching the slider.

*Expected:* step 1 doubles the board and it stays centred — the same space either side — with nothing cut off at
either edge. Step 2 keeps it that way as the board gains the clock. Step 3 shrinks the board until it fits rather
than cropping it: everything on screen and still centred, while the slider still reads the 200% that was asked
for.

### OL-2 — A lean squares only the bar's own ends

*Precondition:* the overlay open in a browser window, and the Controller's setup screen open with Roundness at 100
and Skew at 0.

1. Drag the Skew slider to 12°, then look at the Roundness slider and at the overlay.
2. Drag Skew back to 0°.

*Expected:* step 1 slants the seam between the two halves — the bar's outline and its two end caps stay upright, and
the names, scores and centre label still read straight rather than leaning with the bar. The bar's own ends are
square in the overlay, while the white score badges, the dark end caps and the shot clock keep the rounding they had.
The black band in the middle leans with them: its two edges are the halves' slants, with no wedge of black left
sticking out between a half and the band.
Roundness is greyed out — dimmed, not merely unclickable — and still reads 100, because that is the value that comes
back. Step 2 rounds the ends again by itself, with the seam upright and the slider live at the same 100.

### OL-3 — The shooter's glow keeps the bar's shape when it leans

*Precondition:* the overlay open in a browser window, a match started, Shooter Indicator set to `Glow`, and Skew at 0.

1. Note the accent ring around the shooting player's half, then drag Skew to 12°.
2. Drag Skew to -12°, then back to 0° and toggle the shooter to the other player.
3. Set Shooter Indicator to `Both` and look at the triangle where it meets the glow line, at 12° and then at 0°.
4. Toggle the shooter to the other player and repeat that look — 0° first, then 12° — at the triangle on the other
   side of the band.
5. With the caps showing (`End Caps` = `Dot`) and Skew at 0, look at the ring's outer corner where the half meets the
   cap; then set `End Caps` to `Hidden` and look at the same corner again.

*Expected:* upright, the ring is 3px of that side's accent right round the shooting half — following the rounded end
where the half is the bar's end (caps `Hidden`), and stopping square at the cap's straight edge where it is not (caps
`Dot`), with no curve bowing inward over the fill and no black of the cap left between the stroke and that edge.
Leaning, it still closes round the whole half: its outer end is square where the bar's end is square, its top and
bottom run to the seam, and the seam edge is a single 3px line lying along the slant — no cut corner, no wedge of black
between the ring and the bar's end, and no gap where the ring meets the seam. The gradient halves meet on the same
slant, with no wedge of bar colour in either outer corner. Step 2 does the same mirrored, and the ring never appears on
the half that is not shooting.

Look at the seam's own line while you are there: it runs the seam's whole length, from the bar's top edge to its bottom
edge, 3px wide all the way and joined to the ring at both corners. A stretch of it narrower than the rest — or missing
above the middle, where the half that leans over it covers it — is the line leaning the wrong way, which looks like the
skew clipping the glow. Step 3's triangle hangs on that line with no gap between them at any angle: its base lies along
the line rather than across it, so the two read as one shape, and its tip still points at the name of the player who is
shooting. Upright it sits flush against the vertical line. The line also has to cover the seam rather than sit inside
the band: a strip of black between it and a half's fill is the gap coming back under the triangle, which is what the
line's half-width margin is for. Step 4 is the same two checks mirrored — the pointer on the home side behaves
identically, base along the line and tip at the home name, because the two are one shape each turned about its own
base rather than one shape and one exception.

*Result (0.50.2):* passes on both sides — the away half and then the home half, at 0° and at 12°, magnified: the
triangle's base lies along the line with no gap at either angle, the tip points at the name of the player who is
shooting, and the line covers the seam (a pixel row through the bar reads fill, line, band — no black between the fill
and the line). The home side was stood in on the overlay page rather than reached by starting a match, since no match
was running. Checked in Chromium; OBS's CEF was not exercised.

*Result (0.50.5):* step 5 was read from the page's pixels in headless Edge at 100% (one device pixel per CSS pixel), not
by hand. Caps `Dot`: the ring's top stroke held the bar's top row along the half and then ran square to the cap's inner
edge — x=694 of a bar ending at 728 — where before the fix it climbed to the cap's corner and left the cap's black in
the gap between the stroke and the bar's edge. Caps `Hidden`: unchanged, still following the capsule's curve down to the
bar's end (row 28 → 43, then gone). Both sides read 0 radius at caps `Dot`, and the lean still reads 0. Steps 1-4 were
not re-read by hand this time — the ring's corner is what changed, and the two sides' radii were read directly.
OBS's CEF was not exercised.

### SET-1 — The setup form keeps its shape

*Precondition:* the Controller at Match Setup.

1. Note the width of the Game combo, of a Player Name box and of the shot-clock number box, then maximise the window
   and look again.
2. Look down the left edge of the match's own column, then across each row of the player table.
3. Click into HOME's Saved Player picker and press Tab until focus leaves the table, naming each field it lands on.

*Expected:* nothing stretches when the window does. The Game and Race-To combos stay one field wide, HOME's and AWAY's
Team and Player Name boxes stay the same width as each other, and every number box (Race To, Shot length, Extension)
stays short and beside its own label, rather than at the far edge of a row stretched across the window. Each player
field's name is written once, at the left of its row, with HOME's field and AWAY's beside it — so the two players are
compared across a row instead of down two separate forms — and the two columns keep the same width and gap as each
other. The block keeps
its width and its place at the left under **MATCH SETUP**, so a maximised window gains empty space on the right instead
of six different widths for the same form, and the match's column, HOME's and AWAY's all start on the same left edge.
Step 3 keeps to that order with the keyboard: each row is HOME's field then AWAY's — the picker, then its Delete, then
AWAY's picker, then Team Name on both sides, and so on down to the two end-cap rows — rather than one whole side and
then the other, and the two sides' pickers offer the same roster because they are the same cell.

### SET-2 — Both sides' shared cells

*Precondition:* the Controller at Match Setup, at least two saved players in the roster, each remembered with an
end-cap icon (if the list is empty, give both sides a name and an icon, press **START MATCH** and reset the match), and
an image file to use as an end-cap icon.

1. On HOME's **Saved Player** picker choose a name, and note HOME's Team Name, Player Name, Race To and circle. Do the
   same on AWAY's picker with a different name.
2. Open each side's picker in turn and look at the list it offers, then at the name each side is showing.
3. Press **Delete** beside HOME's picker, then **Choose Icon...** under AWAY and pick the image.
4. Press **Clear** under AWAY's circle.
5. Press **Choose Icon...** under HOME, type the path of a `.webp` — or any file the picker's list does not offer —
   into the file name box, and press Open.

*Expected:* step 1 changes only the side whose picker was used — the four fields across that row take the saved
player's name, team, Race To and icon, and the other side keeps what it had — and step 2 offers the same roster in both
lists while each side still shows its own pick, because the two pickers are one cell drawn twice rather than a copy
each. Step 3's Delete drops the entry HOME had picked out of the roster itself: it leaves both lists at once, HOME's
picker goes blank while the names it filled stay in their boxes, and AWAY's pick is untouched. The artwork that entry
owned goes with it: `%AppData%\PoolScoreboard\icons` loses that player's `roster-<id>` file, while the file belonging to
the other saved player is still there — and AWAY's circle still shows the image picked in step 3. AWAY's **Choose
Icon...** puts the image in AWAY's circle and leaves HOME's as it was. Step 4 empties AWAY's circle alone. No label in the left
margin repeats HOME or AWAY beside a field name, and neither end-cap row carries a second set of buttons.
Step 5 raises one warning headed **Icon not used** — *That file cannot be used: choose a PNG, JPEG, GIF or BMP image.* —
and dismissing it leaves HOME's circle exactly as it was, icon and all: a refused file is never written to the side, so
nothing else on the screen moves either. Choosing a file of 2 MB or more is the same, with *Please choose an image
smaller than 1.5 MB.*

### OL-0 — The look is a screen of its own

*Precondition:* the Controller at Match Setup, and the overlay open in a browser window.

1. Look at Match Setup: the game, the Race-To mode, both clock lengths, the two players — and one **LOOK** button beside
   the title.
2. Press LOOK. Note the window, then set Home Background to a strong colour and drag Skew to 12° while watching the
   overlay.
3. Press Close, press LOOK again, and note what the controls read.

*Expected:* the setup screen carries no colours and no style controls at all — setting up a match is the four choices it
is left with — and the window holds the lot: down the left, HOME's four colours (background, accent, text, light),
then AWAY's four, then the centre band's pair — each group headed **HOME**, **AWAY** or **CENTRE BAND** in a smaller,
heavier label with a hairline running out to the column's edge, so the three read as groups inside COLOR THEME rather
than as headings level with SCOREBOARD STYLE — every one of those ten rows is on the window as it opens, the centre pair at the bottom included, still on it at the narrowest the window goes — where the sentence under LOOK wraps to a second line, both lines still shown and still above HOME — and a window dragged shorter reaches them by scrolling, with the Close button still on the window at the bottom, though not so short that a centre row no longer fits whole — and down the right the bar's shape and light. Every label reads in full beside its control with room to spare — **Centre Background** included, which is the longest — and each hex box shows all seven characters of its colour rather than cutting the last one off, and each style readout shows its value in full beside its slider — `-12°` and `200%` included, which are the longest it has. The window will not narrow past the point where both columns' rows still have room for their hex boxes, swatches and sliders. Step 2
changes the overlay as each value is set, with the window still open: there is no OK button, because the colour has
already gone through `GameManager` to the bar, and nothing to accept or cancel. Step 3 comes back to the same values,
including the lean, since the window reads the state rather than keeping a copy of it. Escape closes it as Close does,
and while it is open the setup screen behind it is disabled.

### OL-5 — The centre band takes its own colours

*Precondition:* the overlay open in a browser window, the LOOK screen open from Match Setup (`LOOK`) with the theme at its defaults
(Centre Background `#000000`, Centre Text `#ffffff`).

1. Set Centre Background to a strong red and Centre Text to a pale yellow, then look at the overlay.
2. Change Home Background and Away Background to two other colours, then set Skew to 12°.

*Expected:* step 1 turns the middle band — behind "RACE TO N" — red with pale-yellow text, and touches neither half.
Step 2 leaves the band red while the halves change colour, and keeps it that way under the lean: the red band's two
edges are the halves' slants, as though the black band had been painted red, with no square corner and no strip of
black left between the band and a half. A light centre colour does not reach the end caps or the score badges, which
keep their own colours.

### OL-4 — The side fills take their light from the operator

*Precondition:* the overlay open in a browser window, the LOOK screen open from Match Setup (`LOOK`) with Glossy Finish
ticked, Light Angle at 180° and Light Depth at 50%.

1. Look at the bar, then drag Light Angle through 0°, 90° and 300°.
2. Drag Light Depth to 0%, then to 100%.
3. Untick Glossy Finish, then look at the two light sliders and the overlay. Tick it again.

*Expected:* at 180° and 50% the bar looks exactly as it did before this setting existed — lightest at the top,
darkest at the bottom. Step 1 turns that light round both halves together, so the two sides are lit as one bar rather
than each on its own axis, and at 0° and 90° the shading runs side to side. The bar's own 1px rim light turns with it, so the bright edge is the top at 180°, the bottom at 0°, the
left at 90°, and at 300° the two edges the light comes from share it — never a top rim over fills lit from the side —
while the drop shadow under the bar stays where it is. The rim is drawn over the fills, so at 180° the top edge
reads lit along the whole bar rather than only across the band. Step 2 flattens it to nothing at 0% and
doubles it at 100%, with each side's own colour still the base of its ramp — the dark end of a dark theme reaches black
and stops there rather than wrapping bright. Step 3 greys out both sliders — dimmed, not merely unclickable — and the
bar goes flat; ticking the finish again brings back the angle and depth that were set, not 180° and 50%.

### OL-6 \u2014 The rim survives the board's own scale

*Precondition:* the overlay open in a browser window, Overall Scale at 100, Skew at 0 and Light Angle at 180\u00b0, on a
theme dark enough that the bar's band is black under the top edge.

1. Look along the bar's top edge (magnified if you can), then drag Overall Scale to 50% and look again.
2. Drag Overall Scale to 200% and look at the same edge, in a source wide enough to hold the bar.
3. Back at 100%, drag Skew to 12\u00b0 and look at the edge where it crosses the band.

*Expected:* one bright hairline along the top, above the fills and above the band. At 50% it is thinner but still
there \u2014 a grey row rather than a white one \u2014 and never absent at any point along the bar. At 200% it is thicker.
Step 3 leaves it exactly as it was upright: the lean turns the bar, not its rim, so the line neither fades nor lands on
a half pixel, and where the shooter's ring runs along the edge the rim brightens the ring's top row.

*Result (0.50.4):* passes on the current build, read as pixel rows down columns through the bar rather than by eye.
Upright, the top row reads 64/255 over the black band and 118 over the home fill above its 91 (read on a 604 px
source, which the page's own fit rule caps to 89.7%). At 50% the same column reads 50/255 in one device row over the
band and lifts the fill's top row from `70,79,94` to `108,114,127` at a 1.5625 device pixel ratio (32/255 at 1:1,
which is what the script below captures) \u2014 thinner, not gone. At 12\u00b0, and at the same
scale, four probe columns (band, home fill, either side of the seam, away fill) are pixel-identical to the 0\u00b0 capture,
so the lean neither thins nor moves the line; over the shooter's ring it brightens the ring's top row to
`104,224,255`. Two limits worth knowing: the preview capture caps at 944 px wide, so the 200% board (1240 px) could
only be read downscaled \u2014 it showed a thicker, unbroken rim, but not at native resolution; and at a 604 px source
even 100% is capped to 89.7% by the bar's 620 px minimum, so a narrow source never shows the scale that was asked for.
`tools\verify-live.ps1 -Scenario rim-look` now covers all three at native resolution, with the bar's rendered width
proving each capture drew the style it asked for, asserts the 180° light and the black band its thresholds ride on at
the start, and reads every column along the bar instead of a handful, so a rim that survives only over the band, or
that fades anywhere along it, fails there. It also asserts the assumption the band reading rests on: that the middle of
the bar is the band, with black beneath the rim.
Checked in Chromium; OBS's CEF was not exercised.

### OL-7 — Each half's light has a colour

*Precondition:* the overlay open in a browser window, the LOOK screen open from Match Setup (`LOOK`) with Glossy Finish
ticked, Light Angle at 180°, Light Depth at 50%, and Home Light and Away Light at `#ffffff`.

1. Note the lit top of each half and the hairline along the bar's top edge, then set Home Light to a strong warm colour
   such as `#ffb066` and Away Light to a cool one such as `#66b0ff`.
2. Look along the whole top edge, then give the two players very different name lengths (for example `Al` and
   `Alexandra`) and look along it again.
3. Set both lights to the same colour, such as `#ffb066`, and look at the hairline again.
4. Drag Light Angle to 90°, then back to 180°, and set Light Depth to 0% and back to 50%.

*Expected:* at `#ffffff` the bar is exactly what it was before the setting existed — a neutral lift at the lit end and a
white hairline along the edge it faces. Step 1 warms the home half's lit end and cools the away half's, each in its own
colour: a warm lit fill on one side, a cool one on the other, and neither half's own fill colour moves anywhere but that
end. The hairline is *one* colour the whole way along — the two lights mixed — so there is no place where it changes over
one half's side of the band, and step 2 leaves it exactly as it was: the fills' own lights stop where the fills stop, at
the two edges of the band, but the line above them does not change colour anywhere, whatever the names do to the
layout. Step 3 turns the hairline amber, since a bar lit by one colour everywhere should have a hairline of it. Step 4
carries both fills round with the direction — at 90° the lifts are on the left — and then removes them, leaving the
hairline as it was, because the light's strength for the rim is not the gradient's depth.

## OBS connection

The top bar's line about who is watching — `OBS: scoreboard 1 · cue ball 1` — counts the pages connected to each
overlay event stream, because an overlay server that is up and an OBS browser source that never loaded look the same
from the Controller until a point fails to appear on stream. It needs OBS, so it is here rather than in the suite. What
it cannot say is that OBS is *showing* the page: a source kept loaded while its scene is hidden still holds its stream
open, which is why OC-3 exists.

### OC-1 — Both sources connected

*Precondition:* the Controller running on its usual port, OBS open with a scene holding both browser sources
(`http://127.0.0.1:51234/overlay/scoreboard` and `.../overlay/cueball`), and that scene selected.

1. Look at the top bar, then score a point.

*Expected:* the line reads `OBS: scoreboard 1 · cue ball 1` in the ordinary text colour, and the point appears on
both pages. The number is one per source, not per scene or per OBS.

### OC-2 — One source shut down

1. In OBS, open the scoreboard source's properties and press **Shut Down Source**, then look at the top bar.
2. Press **Refresh** on that source.

*Expected:* the line turns to the warning colour and reads `OBS: scoreboard 0 · cue ball 1` within a second or two of
the source going, and returns to `1 · 1` and the ordinary colour when it comes back. Nothing needs pressing in the
Controller — the count is the page's connection, not a poll.

### OC-3 — A source kept loaded but hidden

*Precondition:* as for OC-1, with **Shut down source when not visible** unticked on the scoreboard source.

1. Switch OBS to a scene that does not hold the scoreboard source.

*Expected:* the line still reads `OBS: scoreboard 1` — the page is connected even though it is not on screen, and the
Controller must not be read as saying the overlay is visible. This is the line's stated limit, not a fault.

## Installing and uninstalling

The download is one exe that installs for the current Windows account, so none of this needs an administrator password.
Build it with `./tools/build-installer.ps1` and run `dist\PoolScoreboard-Setup-<version>-win-x64.exe`. The packaging
script already proves the files, the Settings entry and a clean removal; what needs eyes is the window, the shortcuts
and what an uninstall leaves behind.

### IN-1 - Install with both shortcuts

1. Run the setup and press **Install**, leaving both boxes ticked.

*Expected:* the window's last view says PoolScoreboard is installed and tells you where it can be started from. A
`PoolScoreboard` shortcut is on the desktop and one is in the Start menu, each opening the Controller. Settings → Apps
lists PoolScoreboard with the version the setup named, and **Uninstall** there opens the same window in its uninstall
form - not a second installer.

### IN-2 - A reinstall with a shortcut declined

1. Run the setup again over the existing install, untick the **desktop** box, and press **Install**.
2. Look at the desktop, then at the Start menu.

*Expected:* the desktop shortcut is gone rather than duplicated, the Start menu one is still there, and the rest of the
window reads as a normal install. Nothing asks about the copy already installed.

### IN-3 - An uninstall keeps the season

1. With a match history saved, open Settings → Apps, pick PoolScoreboard, press **Uninstall**, leave "Also delete saved
   settings, presets, icons and match history" unticked, and confirm.
2. Look at the desktop, the Start menu, `%LocalAppData%\Programs\PoolScoreboard` and `%AppData%\PoolScoreboard`.

*Expected:* the window says it is uninstalled; the install folder, both shortcuts and the Settings entry are gone; the
scores, presets, end-cap icons and history in `%AppData%` are still there, so a reinstall comes back to the same
players and the same archive. Running the setup again from the Downloads folder installs cleanly over the absence.
Ticking the box instead removes that folder too - the check for handing the machine on - and is the one step here that
cannot be undone.
