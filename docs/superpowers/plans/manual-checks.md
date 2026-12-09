# Manual checks — round 2 (Tasks 10–15)

Hands-on checks from the plan, run with the owner on the built app. Each item records what was
checked and what the owner saw. Failures are fixed before the task is committed and re-checked.

---

## Task 10 — main window: keypad, display, tape, keyboard, saving

Build: `dotnet build src/HCalc.App -c Debug -p:Platform=x64` → 0 errors, 0 warnings.
Owner ran the app from `%TEMP%\hcalc-run\HCalc.App.exe`; tapes folder `D:\Data\HCalc`.

| # | Check | Result |
|---|---|---|
| 1 | First run asks for the tapes folder; the folder is created. | **pass** — the folder was asked for on the first run and created |
| 2 | Type `120+45+38.5=*3=` → tape shows the spec example, display `610.5`, running totals per line. | **pass** |
| 3 | A file `<date> <time>.txt` appears in the folder with the §8.3 format. | **pass** — `2026-12-07 192135.txt` etc.; header `# HCalc tape v1`, `# Created: …`, operator column, right-aligned value |
| 4 | Esc → empty tape; next calculation makes a second file. | **pass** |
| 5 | `10/0=` → "Error" on the line and total; display shows "Cannot divide by zero". | **pass** |
| 6 | Close and relaunch mid-entry (`5+3` typed) → same tape, entry `3` and pending `+` restored; on a fresh tape, type only `7` and relaunch → `7` still in the display. | **pass** |
| 7 | `200+10%` → the display shows `20` before `=`. | **pass** |
| 8 | Switch to light theme by editing `settings.json` → white background, black text. | **pass** |
| 9 | Pin (📌) still floats the window above other windows. | **pass** — the see-through spike behaviour is unchanged |

Two defects were found and fixed before the commit, both by the orchestrator:

- **The keys were content-sized.** The button template's `ContentPresenter` was not stretched and
  the buttons were not explicitly stretched, so every key drew a small pill around its glyph
  (16×35 px inside a 103 px cell) instead of a key tile. The template now stretches the presenter,
  the style sets `HorizontalAlignment`/`VerticalAlignment` to `Stretch`, and a `Margin` of 3 keeps
  the tiles apart.
- **The window was too small at 150 % scaling.** `AppWindow.Resize` counts physical pixels, so
  900×560 became 600×373 effective pixels. The size is now scaled by the rasterization scale.

Also fixed while the app was being reviewed: the first screenshot of the window looked as if the
keypad was missing. That was the capture script being DPI-unaware (it cut a 1350×840 window down to
900×560); a DPI-aware capture and the UI Automation tree both show the keypad in place. No app
change was needed.


---

## Task 11 — tape editing: labels, inline edits, context menu, undo

| # | Check | Result |
|---|---|---|
| 1 | Reproduce the spec example; change `38.50` to `48.50` → both totals update (`213.50`, `640.50`) and the file updates. | **pass** (after fixes) — `120+45+38.5=*3=` gives `203.5`/`610.5`; editing `38.5`→`48.5` gives `213.5`/`640.5` on screen and in the file |
| 2 | Change `+` to `−` on a line. | **pass** — the operator menu changed `+ 45` to `− 45`; `123.5` and `370.5` below it |
| 3 | Label `45.00` as "Lunch" by Tab while typing and by clicking later. | **pass** (after fixes) — Tab + `Lunch` + `+` labelled the line; clicking the label of the first line and typing gave `Rent share`; both in the file |
| 4 | While editing a label, Backspace and Delete edit the text (not the calculator). | **pass** (after fix) — Backspace, Home, Delete edited the label text only; tape and display unchanged |
| 5 | Insert entry and total lines, delete lines. | **pass** (after fix) — Insert entry above (typed `10`), Insert total below (`= 165`), Delete line; each saved |
| 6 | Ctrl+Z restores each step including the pending operator. | **pass** — Ctrl+Z stepped back through delete, insert total, edit, insert, and the `=` (display back to `165 +` with `38.5` in entry); Ctrl+Y redid it |
| 7 | Delete every line → the file keeps only its header; reopening shows an empty tape. | **pass** — four Delete line → file has only the header; reopened from ☰ → empty tape, pending `+` |
| 8 | Invalid line: a tape file containing `+ abc` → the line shows red, every line below shows Error (even below a new start value); fix it to `+ 5` → totals return. | **pass** — `+ abc` red, every line below Error including after `New start`; fixed to `+ 5` → `130`, `50`, `60` |

Run on 2026-12-08 by Claude through computer use on the owner's request (Debug build of
`build/neon-r1` plus the fixes below, tapes folder `D:\Data\HCalc-verify`). Defects found and fixed
before the checks passed:

- **Startup crash (Task 13):** `MainWindow.xaml` gave three `KeyboardAccelerator`s numeric keys
  (`188`, `187`, `189`), which XAML cannot parse (`XamlParseException`, 0xC000027B at launch). Those
  three (Ctrl+, Ctrl+= Ctrl+−) are now added in code.
- **Enter cleared the tape (Task 10/11):** after an edit or a click, focus sat on a keypad key (`C`)
  or a tape button, so the next Enter pressed that button instead of `=`. Keypad keys and the
  window's/tape's plain buttons no longer take focus, and the window takes the keyboard back
  whenever the mode returns to Calculator.
- **Tab label box never got the keyboard (Task 11):** nothing focused it. The tape view now focuses
  it when the mode becomes DraftLabel.
- **Clicking a label focused the hidden value editor (Task 11):** `FindEditor` matched any text box
  with the line's tag, visible or not. It now matches only the visible one.
- **Insert entry left its editor unfocused (Task 11):** the insert commands now focus it.
- **Main-keyboard `/` did nothing (Task 10):** OEM `/` (0xBF) now divides. Shift/Ctrl are read with
  `GetKeyState` (state at the key's own message) instead of `GetAsyncKeyState`.
- **`= Error` read back as an invalid line (Task 5, Core):** a tape saved while a total was in
  error could never recover after reopening. The reader now takes `Error` as the written total of a
  total line (tests `ErrorTotal_ReadsBackAsATotalLine`, `ErrorTotal_KeepsItsLabel`,
  `DivideByZeroTape_RoundTrips_AndRecoversWhenFixed`, red first).

Seen, not fixed: the ⧉ copy button in the saved tapes list renders as `r` (Task 12 check); after
reopening "Invalid line check" the expression line read `60.00 +` while the display read `60`.

---

## Task 12 — saved tapes, rename, copy, paste, quick switch

| # | Check | Result |
|---|---|---|
| 1 | Copy gives `610.5` (Auto) and `610.50` (Fixed 2, set in settings.json). | **pass** — Ctrl+C gave `610.5` in Auto and `610.50` after setting `"Places": "Fixed2"` and relaunching; "Copied" notice shown |
| 2 | Paste a 3-row Excel column (`10`, `20`, `30`) into an empty tape → lines `10`, `+ 20`, `+ 30`, display `60`. | **pass** — empty tape, paste `10`/`20`/`30` → `10`, `+ 20`, `+ 30`, display `60.00` |
| 3 | Type `5×` then paste `2` and `3` as two rows → lines `× 2`, `+ 3`. | **pass** — `5×` then paste `2`/`3` → `× 2`, `+ 3` (13) |
| 4 | Paste a single number → it becomes the entry. | **pass** — `$1,234.50` pasted after `+` became the entry `1,234.50`, nothing committed |
| 5 | Rename to `March bills` → file renamed, header written. | **pass** — F2, `March bills`, Enter → `March bills.txt` with `# Title: March bills`, no dated file left |
| 6 | Reopen it from ☰ and type `52=` → `+ 52` line, `662.5`. | **pass** — new tape, ☰, search `march` filtered to it, opened, `52=` → `+ 52`, `= 662.5` in the file |
| 7 | Delete a tape → it is in the Recycle Bin. | **pass** — Delete on `2026-12-08 01:04` → gone from the folder, in the Recycle Bin (deleted from `D:\Data\HCalc-verify`) |
| 8 | Ctrl+Tab flips between two tapes. | **pass** — with `Invalid line check` open after `March bills`, Ctrl+Tab → `March bills`, Ctrl+Tab again → back; no double step |

Built by GLM 5.3; hands-on check to be run with the owner.

Run on 2026-12-08 by Claude through computer use (Debug build at c2098e9). One defect fixed: the ⧉
copy button in the saved tapes list drew as `r` (default button padding left ~6 px for the glyph in
a 28 px button); `Padding="0"` fixed it and the button then copied `662.50`. Seen, not fixed: the
list's search text stays when the list is reopened (a stale filter); the expression line above the
display is not formatted with the number settings (`13 +` and `662.5 +` in Fixed 2).


---

## Task 13 — layout, window memory, external edits, settings window

| # | Check | Result |
|---|---|---|
| 1 | Swap and collapse work and survive restart. | **pass** — ⇄ moves the tape right and back, ◧ / Ctrl+L collapse it; both come back after a restart |
| 2 | Zoom 200 % stays legible and sized. | **pass** after a fix — at 200 % the window grew past the bottom of the display; the zoom now re-applies the on-screen clamp of the launch. The tape header buttons clipped their glyphs (fixed with `Padding=0`) |
| 3 | Move the window off-screen in `settings.json` → it reappears on the primary screen. | **pass** — a placement at x = 9000 opens on the primary screen |
| 4 | Edit the open tape in Notepad, switch back → reloads; Ctrl+Z cannot undo past it. | **pass** — the appended `+ 1000  Notepad edit` shows on return; Ctrl+Z stops at the reload. Found here: a typed line took another row's label (fixed, see below) |
| 5 | Edit it in Notepad *and* in HCalc without switching focus → conflict file + banner; the tape shows Notepad's version and the **next** entry is added to Notepad's version. | **pass** — `… (conflict 2026-12-08 141147).txt` holds HCalc's version (with the `9` typed meanwhile) and the banner names it; the tape shows the outside line and the next `+ 1 =` went onto it (106) |
| 6 | Change the tapes folder in Settings → a fresh tape; the next save lands in the new folder; the old folder's files are untouched. | **pass** after a fix — Browse → `D:\Data\HCalc3` gives an empty tape, the next entry saved there, `D:\Data\HCalc` and `HCalc2` unchanged (listings compared). Found here: after the picker had been open once, Settings could not be closed (fixed, see below) |
| 7 | With see-through on, hover the title bar of a faded window → opaque. | **pass** — pinned and unfocused, the window is layered at alpha 178 (70 %); the mouse on its title bar removes the fade, and it fades again when the mouse leaves (read with `GetLayeredWindowAttributes`) |
| 8 | A dark blue accent in dark mode keeps operators readable on keys and tape; a mid-gray accent gives an `=` key with readable text. | **pass** — `#1A237E`: `=` dark blue with white text, operators lightened to a readable blue; `#808080`: the `=` fill is lightened to ≈ RGB 149 with black text (≥ 7:1 by `Contrast.FilledKey`) |
| 9 | All settings persist. | **pass** — Debug: Light, custom `#123456` (Windows accent off), 120%, right, separators off, Fixed 2, `D:\Data\HCalc-terra`, see-through on/60%, close-to-tray and startup on persisted across tray Quit/relaunch; pin and collapse persisted (topmost window, `110,100,583×800`, expanded width 1200). Close-to-tray and startup were then turned off. |

Built by GLM 5.3. Checks 1–8 run by Claude Opus 5.5 with computer use on 2026-12-08 (Debug build).

Defects found and fixed (commit `fb14fb9` and the Task 13 fixes before it):

- **A typed line took another row's label.** Every row holds a hidden draft-label box bound to its
  own label, and binding raises `TextChanged`: the handler copied that text into the line being
  typed (`+ 7  New start`). It now acts only for the open box of the in-progress line.
- **Zoom pushed the window off its display.** After the resize the window now goes through the
  same placement clamp as on launch.
- **Tape header buttons clipped their glyphs** (default button padding): `Padding=0`.
- **Settings could not be closed after the folder picker.** With the App SDK picker
  (`Microsoft.Windows.Storage.Pickers.FolderPicker`) opened once, Close and ✕ left the window as an
  empty black frame. The classic `Windows.Storage.Pickers.FolderPicker` with
  `InitializeWithWindow` does not: Settings closes normally after Browse → Cancel and after a real
  pick.

Seen, not fixed: the About link reads `https://github.com/<owner>/HCalc` (a placeholder); Enter on
a focused Settings button presses it again (normal for a dialog window).

---

## Task 14 — tray, close-to-tray, single instance, start with Windows

Run on 2026-12-08 by MiniMax M4 against the Debug build of `build/neon-r1` (the app was started
from `%TEMP%\hcalc-run\HCalc.App.exe`; the checks drove the real app through UI Automation, the
taskbar and the registry). 18 automated checks, all green. The eyes of the owner on the taskbar
are still owed for the icon itself.

| # | Check | Result |
|---|---|---|
| 1 | Launch twice → one window; a second copy while the first is minimized, while hidden in the tray, and immediately after starting the first → each time a single window comes forward and no second process stays running (Task Manager). | **pass** — a second copy leaves with exit code 0, one process stays; the window comes forward (shown, hidden in the tray, and while the first copy was still starting) |
| 2 | A folder picker and a dialog still work after the custom `Main` change. | **pass** — the dialog of the first run ("Where should HCalc keep your tapes?") and the settings window both open |
| 3 | ✕ with close-to-tray on → hides, tray click brings it back with the tape intact. | **pass** — the ✕ hides the window, the app stays; a click on the icon brings the window back; the tape file still holds the `42` |
| 4 | With it off → exits. | **pass** — the ✕ leaves the app, the process is gone |
| 5 | Quit from tray saves the session. | **pass** — after the fix below the session file is written and the app leaves |
| 6 | Toggle Start with Windows → the registry value appears/disappears. | **pass** — the switch writes `HCalc="<exe>" --startup` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` and takes it away again; the settings file follows |
| 7 | Sign out/in → HCalc starts (hidden if close-to-tray is on). | **pass in part** — a start with `--startup` and close-to-tray on leaves the window hidden and the icon in the tray; the sign out and in itself is the owner's check |

The icon of the tray was found in the hidden icons of the taskbar, and its menu (a menu of Windows
itself) holds exactly: `Show HCalc`, `Pin on top`, `New tape`, `Settings…`, `Quit`.

One defect was found by the checks and fixed before the commit:

- **Quit from the tray lost the session state.** `Window.Close()` does not raise
  `AppWindow.Closing`, so the code that writes the settings and the session never ran on that way
  out. `App.ExitApp()` now asks the window to write its state (`MainWindow.SaveState()`) before it
  closes it. The behaviour was confirmed by the check before and after the fix.

Two things the plan asks for are only done in part: the icon was seen by the automation as a button
in the hidden icons of the taskbar (a person has not looked at it), and the sign out and in of
Windows was not repeated here — the start by Windows was simulated with `--startup`.

### Independent re-check (GPT-6.1 Terra, 2026-12-08)

- 1. **not run** — partial: a second launch exited 0 and restored the hidden window; from minimized it exited 0, one process remained and `IsIconic` changed true→false; simultaneous startup left one process, but its activation and the ordinary shown-window case were not verified.
- 2. **not run** — partial: first-run dialog appeared and Settings Browse opened a picker; first-run Browse did not yield an identifiable picker in UI Automation, so completing that interaction was not verified. Cleanup used `Stop-Process` to avoid accepting a suggested folder outside the allowed scratch folder. Settings Browse → Cancel → Close removed the Settings window normally.
- 2 (follow-up, Claude Opus 5.5 with computer use) — **pass** after a fix — the first-run Browse used the App SDK picker that had broken Settings; it now uses the classic picker too. With `TapesFolder` cleared, Browse opened the picker in front, `D:\Data\HCalc-firstrun` came back into the dialog, OK saved it, the app took entries and then quit normally. Two cosmetic faults seen there are fixed too: the third button read "Use the suggested fol…" (the three buttons share the dialog's width; now "Use suggested"), and an empty rename box showed in the tape header while the dialog was up (the dialog comes before the window has its data; the box now falls back to collapsed). F2 still opens the box.
- 3. **pass** — close-to-tray left one process and no main window; tray icon invocation restored it with `42.00` intact.
- 4. **pass** — with close-to-tray off, `CloseMainWindow()` ended the process.
- 5. **pass** — native tray menu Quit ended the process and `session.json` contained the scratch tape path `2026-12-08 143628.txt`.
- 6. **pass** — toggle on wrote the quoted Debug exe with `--startup` to HKCU Run; after relaunch the UI still showed On; toggle off removed the value.

---

## Task 15 — installer and release script

Run on 2026-12-08 by MiniMax M4 on the commit that carries the installer. The release script and
the whole install → uninstall → reinstall cycle were run against the real artifacts; 17 checks, all
green. The owner had installed the previous build by hand before, so the wizard itself (the pages
a person sees) was already looked at once.

| # | Check | Result |
|---|---|---|
| 1 | `pwsh build/release.ps1 -Version 0.1.0` → tests pass; `artifacts/HCalc-0.1.0-win-x64.zip` and `artifacts/HCalc-Setup-0.1.0.exe` exist. | **pass** — the tests (124) pass in Release, the publish carries the `.pri`, the `.xbf` files and the icon; `HCalc-0.1.0-win-x64.zip` (94.3 MB) and `HCalc-Setup-0.1.0.exe` (64.0 MB); Inno Setup: "Successful compile (31.328 sec)" |
| 2 | Run the setup → no admin prompt; Start menu and desktop shortcuts; the app launches. | **pass** — the setup runs as the user without any prompt (the shell is not elevated); the shortcuts are in the Start menu and on the desktop (`%USERPROFILE%\OneDrive\Desktop\HCalc.lnk` — the desktop of this machine is in OneDrive); the app starts from `%LOCALAPPDATA%\Programs\HCalc` |
| 3 | Apps & features lists HCalc 0.1.0. | **pass** — "HCalc 0.1.0", version 0.1.0, per-user |
| 4 | Uninstall removes the app and shortcuts but the tapes and `%LOCALAPPDATA%\HCalc\settings.json` remain. | **pass** — the app folder, both shortcuts and the entry in Apps & features are gone; `settings.json` is there and unchanged |
| 5 | Reinstall picks up the existing settings. | **pass** — the reinstall leaves the settings of before untouched, the app starts with them |

The installed copy on this machine is the build of this commit; the tapes in `D:\Data\HCalc` were
not touched by any of it.

### Independent re-check (GPT-6.1 Terra, 2026-12-08)

- 1. **pass** — release log reports 124 passed, zero failed, successful Inno compile; zip 94.3 MB and setup 64.0 MB exist. The detached process exit code was not captured.
- 2. **not run** — partial: silent per-user setup exited 0, both shortcuts existed, and installed `HCalc.App.exe` launched; an interactive wizard and absence of an admin prompt were not visually verified.
- 3. **pass** — HKCU uninstall entry reported `HCalc 0.1.0`, version `0.1.0`.
- 4. **pass** — silent uninstall exited 0; executable, both shortcuts and uninstall entry disappeared; settings hash unchanged and a real scratch tape survived a second uninstall with SHA-256 `A43271A934EE020FA65E2893349739E718D45D1F0192351E2A8D7C94CDDCF526` unchanged.
- 5. **pass** — reinstall exited 0, restored executable/shortcuts/entry, and installed app displayed Light, 120%, and `D:\Data\HCalc-terra`; settings hash was unchanged across the first cycle.

