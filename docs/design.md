# HCalc — Design

How HCalc behaves and why. The code refers to this document by section number (`§8.4`).
When behaviour changes, change this document with it.

## 1. What it is, and why

HCalc is the **history calculator**: a small, simple Windows 11 calculator that keeps the history of every calculation. The history is a **running tape** beside the keypad: every step is written to it as you go, each line can carry a note saying what the amount was for, and subtotals close their groups. The history can be named, corrected (everything below recalculates), saved and reopened later, and its result copied in one action. The H stands for history.

It is for one person to keep **pinned on top** while working from other files: reading numbers off documents and adding them up, then keeping the history as a record of where the total came from. Most of those numbers are money. Existing tape calculators were too heavy, locked basics like always-on-top behind paid tiers, or stored tapes in their own formats.

Release builds go on GitHub so it can be reinstalled on any machine. There is no Store listing.

### Success looks like

- It replaces the built-in Windows Calculator for everyday sums.
- No history is ever lost: every tape is saved automatically as a readable text file, and can be read and checked months later.
- Reading it is effortless in both themes: high contrast, no gray-on-gray, amounts that read down the tape like a ledger.

## 2. Goals, non-goals, anti-goals

**Goals**
- Basic calculator: `+ − × ÷`, `=`, `%`, `±`, `C`, `CE`, backspace, decimal point, `00`. Full keyboard operation.
- Running tape that records every step, with an optional text label on each line.
- Edit any earlier line (number, operator, label), insert and delete lines; everything below recalculates.
- Each tape auto-saved as a `.txt` file in a user-chosen folder; reopen, rename, copy results.
- Compact window that can be pinned on top, with a collapsible tape panel and swappable sides.
- Windows 11 native look (WinUI 3), dark by default, user-selectable accent color and sizes.
- Installer with Start menu and desktop shortcuts; optional close-to-tray.

**Non-goals**
- Scientific, programmer, date or unit-conversion functions. Memory keys (`M+`, `MR`…). Parentheses or operator precedence.
- A global hotkey.
- Multiple tapes open side by side; tabs.
- Excel export, printing, PDF.
- Sync, accounts, cloud. (The tape folder can live in OneDrive.)
- Microsoft Store / MSIX packaging, code signing.
- Localization: English UI; numbers use `.` decimal and `,` thousands separator regardless of system locale (§11).

**Anti-goals** — it fails if any of these happen, even if it technically works:
- **A tape is lost or corrupted**, by a crash, a rename, a bad parse, an external edit, or a stray key.
- **Text is hard to read**: gray text on gray background, low-contrast "subtle" UI.
- **It grows clutter**: features that make the default window busier.
- **It's slow to start or sluggish to type into.**

## 3. Constraints

- Windows 11, x64.
- **WinUI 3** (Windows App SDK) on **.NET 10**, C#.
- **Unpackaged and self-contained** (`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`): runs from a folder with no runtime installs.
- All arithmetic uses `System.Decimal` (never `double`), so `0.1 + 0.2 = 0.3`.
- No network access, no telemetry.

## 4. Platform

WinUI 3 gives the genuine Windows 11 look and controls. Its costs are a large output (~60–80 MB), no built-in window opacity or tray icon (both solved: §12, §13), and MSIX packaging, which HCalc avoids by running unpackaged with an Inno Setup installer (§15). WPF would have been simpler but only looks close to Windows 11; Electron is far too heavy for an always-open calculator.

## 5. The window

```
┌──────────────────────────────────────────────────────┐
│ HCalc                              📌  ⇄  ◧  ⚙  ─  ✕ │  custom title bar
├──────────────────────────────┬───────────────────────┤
│ March bills   [.00][✎][⧉][☰]│             610.50 +   │  ← expression line
│      120.00  Rent share  120.00│                 52   │  ← display
│ +     45.00  Lunch       165.00│ [C ][CE][⌫ ][÷ ]      │
│ +     38.50  Electricity 203.50│ [7 ][8 ][9 ][× ]      │
│ =    203.50                  │ [4 ][5 ][6 ][− ]      │
│ ×      3     3 months        │ [1 ][2 ][3 ][+ ]      │
│ =    610.50                  │ [% ][0 ][. ][= ]      │
│ +     52     Internet  ▏     │ [± ][00][₹ ]          │
│ 6 lines      ↶ ↷     Saved ✓ │                       │
└──────────────────────────────┴───────────────────────┘
```

- **Title bar** (custom, `ExtendsContentIntoTitleBar`): app name; **Pin** (toggle always-on-top; an outline pin when off, a filled pin in the accent when on), **Swap sides**, **Collapse/expand tape**, **Settings**; then minimize and close. HCalc draws all of these itself (the title bar of Windows is turned off; the border stays for resizing). There is **no maximize**: a calculator kept beside other work has no use for it, and without it the title bar fits over the keypad at every calculator size.
- **Tape panel** (default left):
  - **Header:** the tape title (or its date/time if unnamed), then **.00** (§7.5), **Rename ✎**, **Copy result ⧉**, **Saved tapes ☰**.
  - **Lines:** each shows the operator, the amount, its name and the running total (§7.5). The entry being typed is shown as the last line but is not part of the tape yet (§8.4).
  - **Footer:** the number of tape lines (the entry being typed does not count; "1 line", "6 lines"), **Undo ↶** and **Redo ↷** (§7.4, greyed out when there is nothing to step), and the save status.
- **Narrow tape:** when the name column cannot hold the tape's longest note (counting at most its first 20 characters, and never less than about 7 characters), a setting (§14) picks what stays beside the amount:
  - **Names** (default): the running totals are hidden and the names get their space, so they show in full.
  - **Running totals:** the names are hidden.
  - **Entries only:** both are hidden.

  This is worked out again whenever the tape's width or text size changes. A line whose name is being edited, or typed with Tab, always shows its name.
- **Keypad panel** (default right): expression line, large display, a 4-column keypad. Operator keys are larger and semibold so they read at a glance. The bottom row is `±  00  ₹`:
  - **00** types two zeros. On an empty entry (or "-") it types one zero; after a lone 0 it does nothing, so there is never 000. The 16-digit limit still applies.
  - **The currency key** shows the current symbol (₹ by default). A click turns showing amounts as money on and off (§9); the key's text is in the accent while it is on. Press and hold (about half a second) or right-click for a menu of **₹ Rupee** and **$ Dollar**; picking one selects it and turns money on.
- **Collapsed**: tape hidden, window shrinks to the keypad width. The tape keeps recording while hidden. The keypad stays where it is on the screen: the tape slides out of and back into its own side. A tape that would open past the edge of the screen moves the window back just enough to be seen. Reopening the app puts the window back exactly where it was, collapsed or not.
- **Swapped**: tape right, keypad left. The keypad keeps its width on either side; the tape takes the rest.
- The window remembers **size, position, pinned, collapsed, side, theme, calculator size and tape text size** between launches. It remembers its last normal size and position, so closing it while minimized or maximized does not lose them. If the saved position is off-screen (monitor removed), it is moved back onto the primary screen.
- Minimum sizes keep everything legible and scale with the calculator size; the tape takes the rest of the window's width. The collapsed window is exactly as wide as the keypad (never narrower than the title bar buttons need), whatever width was saved, and cannot be dragged wider. When space is short the app name in the title bar gives way first.

## 6. Look and theming

- **Style:** Windows 11 controls, Segoe UI, rounded keys. Tape numbers use **Cascadia Mono**, a monospaced font, so digits line up in columns.
- **Background is solid**, not Mica/Acrylic: Mica tints toward gray with the wallpaper, which conflicts with the contrast rule and complicates see-through mode.
- **Dark (default):** background `#0D0D0D`, white text, secondary text `#D0D0D0`, keys `#202020`, borders `#4A4A4A`; operators in the accent color, `=` filled with the accent.
- **Light:** white background, black text, secondary text `#222222`, keys `#F2F2F2`; same accent rules.
- **Contrast rule:** all text that carries information meets **WCAG AAA (≥ 7:1)** against its background, including secondary text (labels, running totals, expression line, footer). Gray is used for borders and dividers only. If an accent would fail contrast as text, its lightness is adjusted for text use, checked against the key background (the lower-contrast one); text on the filled `=` key is black or white by contrast.
- **Accent color:** "Use Windows accent color" (default), or one of a small palette of presets, or a custom hex value.
- **Two sizes**, each 80–200 % in 10 % steps:
  - **Calculator size** scales the window, keypad, display and expression line, never the tape text. Set in Settings only.
  - **Tape text size** scales only the tape's text (title, lines, footer); the window keeps its size. Ctrl +, Ctrl − and Ctrl 0 (back to 100 %) change it; also in Settings.

## 7. Calculation behavior

HCalc behaves like a desk adding machine / the Windows Standard calculator: **immediate execution, left to right, no precedence**.

### 7.1 The tape model

A tape is an ordered list of **lines**. Each entry line has:
- `op`: none (start value), `+`, `−`, `×`, `÷`
- `value`: decimal, optionally flagged as a **percent** entry
- `label`: optional text

…and **total lines** (`=`) which have no value of their own; their displayed value is computed.

The **running total** is computed by walking the lines from the top:
- A line with no op sets the running total to its value (start of the calculation, or a new start after a total; see 7.2).
- `+ − × ÷` apply to the running total.
- `=` lines display the running total at that point.

Everything shown (running totals per line, `=` values, display) is **derived** from the lines. Editing any line recalculates all lines below it immediately.

### 7.2 Key behavior

| Input | Effect |
|---|---|
| Digits, `.`, `00` | Build the current entry (shown on the display, and as the in-progress last tape line). |
| `+ − × ÷` | Commit the current entry as a line with the *pending* operator, then the pressed operator becomes pending. If pressed with no new entry, it replaces the pending operator. |
| `=` / Enter | Commit the current entry (if any), then add a `=` total line. Pressing `=` again with no new entry does nothing (no repeat-last-operation). |
| After `=`, an operator | Continues from the total (the next entry gets that operator). |
| After `=`, a digit | Starts a new start-value line in the **same tape** (the tape is one session; only `C` ends a tape). |
| `C` / Esc / Ctrl+N | **Ends the current tape** (it is already saved) and starts a fresh, empty one. Empty tapes are never saved. Undo brings the ended tape back (§7.4), so there is no confirmation. |
| `CE` / Delete | Clears the current entry only (one undo step). |
| Backspace | Deletes the last digit of the current entry. |
| `±` / F9 | Negates the current entry (or the displayed result, which then becomes the entry). |
| `%` | With pending `+`/`−`: the entry becomes *entry % of the running total* (e.g. `200 + 10%` adds 20). With `×`/`÷`: the entry becomes *entry / 100*. The line is stored as a percent line (`+ 10%`) so it recalculates correctly when earlier lines change. |
| `÷ 0` | The line and every total below it show **Error**; the display shows "Cannot divide by zero". The tape is still saved. Editing the zero to something else fixes everything below. |

- **Precision:** `decimal` (28–29 significant digits). Entry limited to 16 digits. Results are displayed rounded to the display setting (§9) but stored and calculated at full precision; files store the values *as entered*.
- **Overflow:** shows **Error** like divide by zero.

### 7.3 Labels

Labels (notes) are meant to be typed or spoken with speech-to-text.

- **Tab** opens the note of the line being typed, before or after its amount: a note can be spoken first and the amount typed after it. Tab in the note goes back to the amount and keeps the note; Esc in the note drops the note only.
- In the note, **Enter**, **+** and **=** (main keyboard or numpad), the numpad's − × ÷, and the keypad's operators and = finish the line; the key is never typed into the note. The − / * of the main keyboard are typed into the note ("1/2 kg", "Coupon - store"), so a note is never cut off halfway. With no amount yet, the finishing keys go back to the amount instead.
- The note box spans the line's name and running-total columns (the line being typed has no total yet), so the note can be read while it is typed or spoken.
- The line being typed shows "Tab: note" in its note column until it has one; clicking that opens the note too.
- A note keeps no full stop at its end (dictation adds one); an ellipsis stays. Leading and trailing spaces are trimmed.
- Click a line's label area to add or edit its label later.
- An open editor of the tape (a note, an amount, the tape's title) saves when you click anywhere else in HCalc, as Enter does; the note of the line being typed is kept and you are back at the amount, as with Tab. When another app takes the focus (a speech-to-text tool, say), the editor stays open, so text typed into it when HCalc comes back still lands in it.
- Labels are single-line, max 100 characters.

### 7.4 Editing earlier lines, undo and redo

- **Click a number** → inline edit; Enter commits, Esc cancels.
- **Click an operator** → small menu of `+ − × ÷` (and "start value" for the first line).
- **Right-click a line** → Insert line above, Insert line below, Delete line, Copy this line's value, Copy whole tape.
- **Ctrl+Delete** deletes a line from the keyboard: the line whose amount or note is open, or else the last line of the tape. Like every edit, Ctrl+Z brings it back.
- Total lines (`=`) can be deleted or inserted like any line.
- **Undo / Redo** (Ctrl+Z / Ctrl+Y, or ↶ / ↷ in the tape footer) cover every tape edit and committed entry since the tape was opened. `CE` is one undo step when it cleared something.
- **`C` can be undone.** The tape `C` ends is kept with its own undo history and the entry that was being typed. Undo with nothing left to undo on the current tape goes back to it, as it was left; Redo past the last step ends it again. A new action on the tape that came back drops that redo, as with any undo. Up to 20 ended tapes are kept while the app runs; an empty one is not kept. Opening a saved tape or changing the tapes folder forgets them.
- Every committed edit saves the file (§8).

### 7.5 Amounts on the tape

- Each entry line shows its running total at the end of the line, in secondary text (still ≥ 7:1 contrast). `=` lines show their value in bold instead.
- A `=` line has a thin rule above it, like a till receipt, so subtotals close their groups. Its note, if it has one, is bold and in the accent text colour; entry notes stay in secondary text. A total named like an entry ("Curd, 400 g") then stands out at a glance. An unnamed total shows no note.
- Amounts and running totals are **right-aligned with their decimal points in one column**, whatever the number of decimals, so the tape reads like a ledger. Each column is as wide as the widest number in it (at least 6 characters), so small amounts leave room for the names and a large one widens the column for the whole tape. Lines that could not be read (§8.3) keep their raw text.
- **The ".00" button** in the tape header (shown only when some amount on the tape has decimals; remembered for every tape) makes amounts uniform: every amount in a column gets the column's most decimals (2 → 2.00 beside 4.84). With Settings → Numbers → **Pad whole digits with zeros** (default on), whole digits are also padded with zeros to the column's widest (045.00 beside 120.00).
  - Amounts and running totals are made uniform separately; `=` lines included.
  - Thousands separators group the padding zeros (₹0,045.00); the currency symbol and sign come first as usual (-₹045.00).
  - Not padded: the amount being typed (so it does not jump), percent entries (not money), and "Error". They are still decimal-aligned.
  - Display only: the big display, copies and tape files are unchanged.

## 8. Tapes on disk

### 8.1 Folder

- On first launch, HCalc asks for a tapes folder, suggesting `Documents\HCalc Tapes`. Changeable in Settings (existing files are not moved; the list just reads the new folder).
- If the folder is missing or unwritable at startup or on save, HCalc shows a clear banner and keeps the tape in memory and in an internal recovery copy (`%LOCALAPPDATA%\HCalc\recovery\`) until it can save.
- **Recovery at startup:** if recovery copies exist and the tapes folder is writable, HCalc moves each one into the tapes folder and shows a one-line notice ("Recovered 1 tape"). A recovered copy **never overwrites** an existing file: if the original still exists, the copy is saved next to it as `<name> (recovered).txt` (with the usual `(2)` suffix on collision). If the folder is still unwritable, the copies stay put and the banner remains.

### 8.2 File naming

- Unnamed tape: `2026-12-07 143205.txt` (creation time, seconds included to avoid collisions).
- Named tape: `<Title>.txt`, with characters illegal in file names replaced by `_`. On collision, `<Title> (2).txt`, `(3)`, …
- Renaming a tape renames its file. Clearing the title reverts to the timestamp name.
- **Which name is the real one:** the `# Title:` header is the source of truth. If there is no `Title` header and the file name is *not* a timestamp name (e.g. the user renamed it in Explorer), the file name (without `.txt`) is used as the title. Otherwise the tape is unnamed and shown by its `Created` date/time. HCalc never renames a file on its own when header and file name disagree; it only renames when the user renames in the app.
- The open tape is tracked by its file path. If that file is renamed or deleted outside HCalc while open, HCalc writes the tape to its original path on the next change (it never loses the content; at worst a duplicate appears, which the user can delete).

### 8.3 File format (v1)

UTF-8, plain text, readable in any text editor. Example:

```
# HCalc tape v1
# Title: March bills
# Created: 2026-12-07 14:32:05

      120.00  Rent share
+      45.00  Lunch
+      38.50  Electricity
=     203.50
×          3  3 months
=     610.50
+         52  Internet
+        10%  Tip
```

Rules:
- Header lines start with `#`. `Title` is optional (absent = unnamed). Unknown `#` lines are ignored.
- One tape line per text line: **operator column**, **value right-aligned**, then **two or more spaces**, then the optional label.
- Operators written: `+`, `-`, `×`, `÷`, `=`, or a space for a start value. The reader also accepts `*`, `x`, `X`, `/`, `−` (Unicode minus).
- Values are written **as entered** (no thousands separators, no currency symbol, `.` decimal). A trailing `%` marks a percent entry.
- The number after `=` is written for human readers only; the **reader ignores it** and recomputes.
- Blank lines are ignored.
- **On read**, a line that can't be parsed is not dropped. It becomes an **invalid line**: shown with a red marker and its original text, and written back to the file **verbatim** on every save, so a bad hand edit is never destroyed. In the maths an invalid line acts like an error: it and every line below it show **Error** until the user fixes it (click to edit, like any line) or deletes it. All other editing and saving keeps working normally.

### 8.4 Saving

- Saved after every committed change (entry line, edit, label, rename), not on each keystroke of an in-progress entry.
- **The in-progress entry is never written to the tape file.** It only becomes a line when committed (operator, `=`, Enter, Tab-then-commit). Losing focus, minimizing or hiding to tray changes nothing. On app exit, the in-progress entry, pending operator and open tape path are saved as **session state** in `%LOCALAPPDATA%\HCalc\session.json` and restored on next launch (§8.7).
- **Atomic writes:** write to a temp file in the same folder, then replace the original, so a crash never leaves a half-written tape.
- **External edits:** HCalc remembers the file's last-write time and size after each read or write. When the window is activated and they have changed, HCalc reloads the tape (recalculating). The in-progress entry on the display is kept. **Undo history is cleared at a reload**, so undo can never step back across someone else's edit.
- **Write conflict:** before each save, HCalc checks the file again. If it changed on disk since HCalc last read or wrote it (e.g. a OneDrive sync), HCalc does **not** overwrite it: it reloads the external version and saves its own version alongside as `<name> (conflict <yyyy-MM-dd HHmmss>).txt`, with a banner saying so. Nothing is lost either way.
- If the open tape's file has been deleted externally, HCalc writes it again on the next change.

### 8.5 Saved tapes list (☰, Ctrl+O)

A panel over the tape:
- Search box (filters by title, case-insensitive), then the list, **most recently modified first**.
- Each row: title (or date/time), last-modified date, final total, **copy ⧉** button.
- Click a row → opens that tape (the current tape is already saved).
- Right-click a row → Open, Rename, Delete (**to Recycle Bin**), Open in default text editor, Show in folder.
- Reads `*.txt` in the tapes folder that start with `# HCalc tape`; other files are ignored.

### 8.6 Quick switch (Ctrl+Tab)

Cycles through the most recently used tapes (up to 10), like Alt+Tab: hold Ctrl and press Tab repeatedly, release to open. Ctrl+Shift+Tab goes backwards.

### 8.7 Launch and reopening

- **On launch**, HCalc restores the session: the tape that was open (if it still exists), its in-progress entry and pending operator. If the last tape was ended with `C`, or the file is gone, it starts a fresh empty tape.
- **Reopening a saved tape** (☰, Ctrl+Tab, tray): the display shows the tape's final running total, and the **pending operator is `+`**, like an adding machine. Typing `52` adds a `+ 52` line. Pressing `−`, `×` or `÷` first replaces the pending `+`. Pressing `=` first adds a total line. This applies only to a reopened tape; after `=` in normal use, a digit still starts a new start value (§7.2). Session restore on launch (above) restores the exact pending operator instead.

## 9. Number display

- **Thousands separators** on/off (default **on**): `1,250.00`. Grouping is always by thousands.
- **Decimal places**: **Auto** (default: as many as needed, up to 10, trailing zeros trimmed) or **Fixed 2**.
- **Show amounts as money** (default off) and **Currency** (₹ Rupee, default, or $ Dollar), also set by the currency key (§5). When on, the symbol shows on the display, the expression line, tape amounts, running totals, `=` lines and the saved tapes list, after the sign for negatives (`-₹1,250`). Percent entries and "Error" never get a symbol.
- Applies to the display, tape and list. **Copies and tape files stay plain numbers** (§8.3, §10).

## 10. Clipboard

- **Ctrl+C** (or ⧉ in the tape header): copies the **current result** as a plain number — no thousands separators, no currency symbol, no `=`, no spaces, using the decimal places currently shown (`610.50` in Fixed 2, `610.5` in Auto). A brief "Copied" notice confirms it.
- **⧉ in the saved list:** copies that tape's final total the same way.
- **Right-click → Copy whole tape:** the tape as text in the file format (without the `#` header lines).
- **Ctrl+V (paste numbers in):**
  - A single number → becomes the current entry.
  - Several numbers (separated by newlines, tabs, or a column copied from Excel) → each becomes a committed `+` line (the first takes the pending operator, or is a start value if the tape is empty), ending with the running total on the display.
  - Parsing tolerates thousands separators, currency symbols (`$ € £ ₹`), surrounding spaces, and `(1,234.00)` as negative. Non-numeric cells are skipped. Labels are not pasted.

## 11. Keyboard

| Key | Action |
|---|---|
| `0–9`, `.` (and numpad) | Entry |
| `+ - * /` (and numpad) | Operators |
| Enter, `=` | Total |
| Esc | C (new tape) |
| Delete | CE |
| Ctrl+Delete | Delete the open line, or else the last line |
| Backspace | Delete last digit |
| `%` | Percent |
| F9 | ± |
| Tab | Note of the line being typed (again: back to the amount) |
| Ctrl+C / Ctrl+V | Copy result / paste numbers |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+N | New tape (same as C) |
| Ctrl+O | Saved tapes list |
| F2 | Rename tape |
| Ctrl+T | Pin / unpin |
| Ctrl+L | Collapse / expand tape |
| Ctrl+Tab | Quick switch tapes |
| Ctrl + / Ctrl − / Ctrl 0 | Tape text size (bigger / smaller / 100 %) |
| Ctrl+, | Settings (open / close) |
| F1 | These shortcuts (in Settings) |

- The list above is `KeyboardShortcuts.All` in HCalc.Core: the settings window shows it (§14), F1 opens the settings at it, and the README carries the same table. A test checks that this table and the README's match it row for row.
- The `,` key is ignored in entry (it is the thousands separator).
- Clicked buttons and keys never keep the keyboard: Enter always means `=` and Tab always means "label", wherever the mouse last clicked.

## 12. Pinning and see-through

- **Pin** toggles always-on-top (`OverlappedPresenter.IsAlwaysOnTop`).
- **See-through when pinned** (setting, default **on**, opacity default **70 %**, adjustable 30–90 %): when pinned and the window loses focus, it fades to that opacity; it returns to fully opaque when the mouse moves over it or it is activated.
- Implemented with `WS_EX_LAYERED` + `SetLayeredWindowAttributes` on the window handle.
- A window made bigger (by the calculator size) stays on its display, clamped like a restored position (§5).

## 13. Tray, single instance, startup

- **Close button minimizes to tray** (setting, default **off**). When on: ✕ hides the window; the app keeps running with a tray icon. When off: ✕ exits.
- A tray icon is shown whenever the app is running (via the **H.NotifyIcon.WinUI** library). Left-click shows/hides the window; right-click menu: Show, Pin on top, New tape, Settings, Quit. Quit saves the session like closing the window.
- **Single instance:** launching HCalc while it is running brings the existing window forward instead of opening a second one.
- **Start with Windows** (setting, default off): registered under `HKCU\…\Run` with `--startup`; it starts hidden to tray if close-to-tray is on, otherwise normally. The registry is the source of truth. The installer offers the same checkbox.

## 14. Settings

A settings window (⚙ / Ctrl+,), not modal, in the app's theme, its title bar included. ⚙ and Ctrl+, close it again when it is open, as do its own ✕ and Esc (there is no separate Close button); the tray menu's Settings only opens it. It opens right beside the app, on the side with more room on the screen (left of an app towards the right, right of one towards the left), as tall as the app, so top and bottom line up (if the screen edge moves it, its top stays in line with the app's in the upper half of the screen and its bottom in the lower half); it always stays on the screen. While it is open it **follows the app**: when the app is moved, resized or its tape slides in or out, the settings window moves with it, still beside it and as tall. It keeps the side it is on, so dragging the app past the middle of the screen does not flip it across; it changes side only when there is no room left. A minimized app or one hidden in the tray leaves it where it is. Every change applies at once and is stored as JSON in `%LOCALAPPDATA%\HCalc\settings.json`; an older file loads with defaults for anything it lacks.

- **Appearance:** Theme (Dark / Light / Follow Windows; default Dark), Use Windows accent, custom accent (preset swatches and a hex box), Calculator size, Tape text size.
- **Layout:** Tape side (Left / Right; default Left), When the tape is narrow (Show names / Show running totals / Entries only; default names; §5). Whether the tape is shown is remembered.
- **Numbers:** Thousands separators, Decimal places, Show amounts as money, Currency (§9), Pad whole digits with zeros (§7.5). Whether the tape's ".00" button is on is remembered with the settings, but it is set only from the tape.
- **Tapes:** Tapes folder (with Browse and Open folder buttons).
- **Window:** See-through when pinned (on/off, opacity), Close button minimizes to tray, Start with Windows.
- **About:** version, link to the GitHub repo, and, when a newer version is out, a link to its release page.
- **Check for updates** (on by default): once a day, when the app starts, HCalc asks GitHub for its latest release (`api.github.com/repos/motormaroon/HCalc/releases/latest`). The request carries no account and nothing about the owner or the tapes. A newer version shows a banner, "HCalc 0.1.20 is available." with a Download link to the release page, and the same link in About. Closing the banner hides it for that version only; a later one shows it again. HCalc never downloads or installs anything itself. Offline, or with no usable answer, it says nothing and asks again at the next start. Drafts and pre-releases are ignored, and only links to HCalc's own release pages are followed. What the check knows is kept in `update.json`, apart from the settings (the settings window writes the settings back whole). Turning the switch off hides the banner and the link and stops the checks. **Check now**, beside the switch, asks GitHub at once, whether the switch is on or off; a newer version gets its link in About (the banner is left to the daily check). A line under the row says what the last check found and when (\"Up to date. Checked today at 18:20.\", \"HCalc 0.1.20 is available. Checked yesterday at 09:05.\"), or \"Could not reach GitHub. Try again later.\" when Check now got no answer; a failed check keeps what the last good one found.
- **Keyboard shortcuts:** the list of §11, read-only, last in the window. F1 (in the calculator or here) opens the settings scrolled to it. Shortcuts cannot be changed: the set is small and follows the usual Windows keys.

Laid out like the Windows 11 Settings app, but dense, as a tool panel: one row per setting, label left, control right; drop-downs for the choices, switches without On/Off text, WinUI's Compact density, 32 px rows, fixed 13 px text that neither size setting changes. 360 px wide, as tall as the app, and scrolls.

## 15. Project structure, testing, release

- `HCalc.Core` (class library, no UI): tape model, calculation engine, undo, number formatting (including currency, decimal alignment and uniform amounts), tape columns, file reader/writer, session and store, paste parser, settings. **All behavior in §7–§10 lives here** and is covered by unit tests (xUnit), including round-trip read/write, hand-edited files, invalid lines, `%`, divide by zero, and paste parsing.
- `HCalc.App` (WinUI 3): UI, window management, tray, settings window, file I/O orchestration.
- `HCalc.Core.Tests`.
- **Release:** `build/release.ps1 -Version <x.y.z>` runs the tests, publishes `HCalc.App` self-contained for win-x64 stamped with that version, zips it, and runs Inno Setup (`installer/HCalc.iss`) to produce `HCalc-Setup-<version>.exe`. Both go on a GitHub Release.
- **Installer (Inno Setup):** per-user install to `%LOCALAPPDATA%\Programs\HCalc` (no admin prompt), Start menu shortcut, optional desktop shortcut, optional start-with-Windows, uninstaller. Uninstall leaves tapes and settings in place. The installer is unsigned; SmartScreen warns once per download.
- Version number: `MAJOR.MINOR.PATCH`.
