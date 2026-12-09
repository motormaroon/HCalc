# HCalc — Design

**Date:** 2026-12-07
**Status:** Reviewed, awaiting the owner's approval

## 1. What it is, and why

HCalc is a small, simple Windows 11 calculator with a **running tape** beside the keypad. Every step of a calculation is written to the tape. Tapes can be named, labeled line by line, edited, saved and reopened, and their result copied in one action.

It is for one person (the owner) to keep **pinned on top** while working from other files: reading numbers off documents and adding them up, then keeping the calculation as a record. Existing tape calculators (CalcTape, DeskCalc, ExpressCalc) were tried and not liked; they are too heavy, lock basics like always-on-top behind paid tiers, or store tapes in their own formats. HCalc is a toy-sized project shaped to its owner's habits, and will be iterated on as it is used.

Distribution is a public GitHub repo with release builds, so the owner can reinstall it on any machine. There is no Store listing and no other audience.

### Success looks like

- It replaces the built-in Windows Calculator for everyday sums.
- No calculation is ever lost: every tape is saved automatically as a readable text file.
- Reading it is effortless in both themes: high contrast, no gray-on-gray.

## 2. Goals, non-goals, anti-goals

**Goals**
- Basic calculator: `+ − × ÷`, `=`, `%`, `±`, `C`, `CE`, backspace, decimal point. Full keyboard operation.
- Running tape that records every step, with an optional text label on each line.
- Edit any earlier line (number, operator, label), insert and delete lines; everything below recalculates.
- Each tape auto-saved as a `.txt` file in a user-chosen folder; reopen, rename, copy results.
- Compact window that can be pinned on top, with a collapsible tape panel and swappable sides.
- Windows 11 native look (WinUI 3), dark by default, user-selectable accent color and text size.
- Installer with Start menu and desktop shortcuts; optional close-to-tray.

**Non-goals (v1)**
- Scientific, programmer, date or unit-conversion functions. Memory keys (`M+`, `MR`…). Parentheses or operator precedence.
- Global hotkey (explicitly declined; may come later).
- Multiple tapes open side by side; tabs.
- Excel export, printing, PDF.
- Sync, accounts, cloud. (The tape folder can live in OneDrive if the owner wants that.)
- Microsoft Store / MSIX packaging, code signing.
- Localization: English UI; numbers use `.` decimal and `,` thousands separator regardless of system locale (the owner's habit; see §11).

**Anti-goals** — it fails if any of these happen, even if it technically works:
- **A tape is lost or corrupted**, by a crash, a rename, a bad parse, or an external edit.
- **Text is hard to read**: gray text on gray background, low-contrast "subtle" UI.
- **It grows clutter**: features that make the default window busier than the mockup.
- **It's slow to start or sluggish to type into.**

## 3. Constraints

- Windows 11, x64. The dev machine has the .NET 10 SDK and Inno Setup installed.
- **WinUI 3** (Windows App SDK, current stable) on **.NET 10**, C#.
- **Unpackaged and self-contained** (`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`): runs from a folder with no runtime installs.
- All arithmetic uses `System.Decimal` (never `double`), so `0.1 + 0.2 = 0.3`.
- No network access, no telemetry.

## 4. Approaches considered

| Approach | Trade-offs | Verdict |
|---|---|---|
| **WinUI 3, unpackaged** | Genuinely native Windows 11 look and controls. Larger output (~60–80 MB), rougher tooling, no built-in window opacity or tray icon (both solvable). | **Chosen.** The owner picked the native style, and unpackaged + Inno Setup removes WinUI's main pain (MSIX packaging). |
| WPF on .NET 10 with the Fluent theme | Simplest to build; window opacity and topmost trivial; tiny single `.exe`. Looks close to, not exactly like, Windows 11. | Initially recommended; dropped once distribution was settled as personal GitHub releases. |
| Electron | Easiest styling; 100+ MB and hundreds of MB of RAM for an always-open calculator; not native. | Rejected. |

## 5. The window

Visual reference: the mockup "B — Windows 11 native" (`.superpowers/brainstorm/…/visual-style.html`, local only).

```
┌──────────────────────────────────────────────────────┐
│ HCalc                                    📌  ⇄  ◧  ⚙ │  custom title bar (+ min/close)
├──────────────────────────────┬───────────────────────┤
│ March bills       [✎][⧉][☰] │             610.50 +   │  ← expression line
│      120.00  Rent share  120.00│                 52   │  ← display
│ +     45.00  Lunch       165.00│ [C ][CE][⌫ ][÷ ]      │
│ +     38.50  Electricity 203.50│ [7 ][8 ][9 ][× ]      │
│ =    203.50                  │ [4 ][5 ][6 ][− ]      │
│ ×      3     3 months        │ [1 ][2 ][3 ][+ ]      │
│ =    610.50                  │ [% ][0 ][. ][= ]      │
│ +     52     Internet  ▏     │ [± ]                  │
│ 8 lines              Saved ✓ │                       │
└──────────────────────────────┴───────────────────────┘
```

- **Title bar** (custom, `ExtendsContentIntoTitleBar`): app name; **Pin** (toggle always-on-top), **Swap sides**, **Collapse/expand tape**, **Settings**; standard minimize and close.
- **Tape panel** (default left): header with tape title (or its date/time if unnamed), **Rename ✎**, **Copy result ⧉**, **Saved tapes ☰**. Then the lines, then a footer with the line count and save status.
- Each tape line shows the entry, its name and the running total. When the tape is too narrow for all three, a setting picks what stays beside the entry: names (default), running totals, or entries only (added 2026-12-08, see `2026-12-08-narrow-tape-columns-design.md`).
- **Keypad panel** (default right): expression line (dim), large display, 4-column keypad. `±` placement in the grid is the builder's call; keep the grid compact (e.g. 5 rows, `±` sharing a row). The bottom row is `±  00  ₹`: 00 types two zeros (never leading ones); the currency key shows amounts as money, press and hold to pick ₹ or $ (added 2026-12-08).
- **Collapsed**: tape hidden, window shrinks to the keypad width. The tape keeps recording while hidden.
- **Swapped**: tape right, keypad left.
- Window remembers **size, position, pinned, collapsed, side, theme, calculator size, tape text size** between launches. If the saved position is off-screen (monitor removed), it is moved back onto the primary screen.
- Minimum sizes keep everything legible; the tape panel is resizable (splitter or window width), the keypad has a fixed-ish width that scales with the calculator size.

## 6. Look and theming

- **Style:** Windows 11 controls, Segoe UI (tape numbers in a font with tabular figures so decimal points align; Segoe UI with tabular numerals or Cascadia Mono — builder's call after seeing both), rounded keys.
- **Background is solid**, not Mica/Acrylic: Mica tints toward gray with the wallpaper, which conflicts with the contrast requirement and complicates see-through mode. *(My call; easy to revisit.)*
- **Dark (default):** near-black background (`#0d0d0d`-ish), white text, keys a step lighter than the background, operators in the accent color, `=` filled with the accent.
- **Light:** white background, black text, same accent rules.
- **Contrast rule:** all text that carries information meets **WCAG AAA (≥ 7:1)** against its background, including secondary text (labels, running totals, expression line, footer). Gray is used for borders and dividers only. The accent color is used for operator text and the `=` key; if a user-picked accent would fail contrast as text on the background, the app adjusts its lightness for text use (and picks black or white text on the filled `=` key by contrast).
- **Accent color:** setting — "Use Windows accent color" (default) or pick from a small palette of preset colors, plus a custom hex field.
- **Text size:** two independent sizes, each 80 %–200 % in 10 % steps (changed 2026-12-08, see `2026-12-08-text-sizes-and-compact-settings-design.md`):
  - **Calculator size** scales the window, keypad, display and expression line. Set in Settings only.
  - **Tape text size** scales only the tape's text; the window keeps its size. Ctrl +, Ctrl − and Ctrl 0 (reset to 100 %) change it; also in Settings.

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
| Digits, `.` | Build the current entry (shown on the display, and as the in-progress last tape line). |
| `+ − × ÷` | Commit the current entry as a line with the *pending* operator, then the pressed operator becomes pending. If pressed with no new entry, it replaces the pending operator. |
| `=` / Enter | Commit the current entry (if any), then add a `=` total line. Pressing `=` again with no new entry does nothing (no repeat-last-operation). |
| After `=`, an operator | Continues from the total (the next entry gets that operator). |
| After `=`, a digit | Starts a new start-value line in the **same tape** (the tape is one session; only `C` ends a tape). |
| `C` / Esc | **Ends the current tape** (it is already saved) and starts a fresh, empty one. Empty tapes are never saved. Undo brings the ended tape back (§7.4). |
| `CE` / Delete | Clears the current entry only (one undo step). |
| Backspace | Deletes the last digit of the current entry. |
| `±` / F9 | Negates the current entry (or the displayed result, which then becomes the entry). |
| `%` | With pending `+`/`−`: the entry becomes *entry % of the running total* (e.g. `200 + 10%` adds 20). With `×`/`÷`: the entry becomes *entry / 100*. The line is stored as a percent line (`+ 10%`) so it recalculates correctly when earlier lines change. |
| `÷ 0` | The line and every total below it show **Error**; the display shows "Cannot divide by zero". The tape is still saved. Editing the zero to something else fixes everything below. |

- **Precision:** `decimal` (28–29 significant digits). Entry limited to 16 digits. Results are displayed rounded to the display setting (§9) but stored and calculated at full precision; files store the values *as entered*.
- **Overflow:** shows **Error** like divide by zero.

### 7.3 Labels

- While typing an entry, **Tab** moves to the label field for that line; Enter or an operator key commits the line and returns to number entry.
- Click a line's label area to add or edit its label later.
- Labels are single-line, max 100 characters.

### 7.4 Editing earlier lines

- **Click a number** → inline edit; Enter commits, Esc cancels.
- **Click an operator** → small menu of `+ − × ÷` (and "start value" for the first line).
- **Right-click a line** → Insert line above, Insert line below, Delete line, Copy this line's value, Copy whole tape.
- Total lines (`=`) can be deleted or inserted like any line.
- **Undo/Redo** (Ctrl+Z / Ctrl+Y) cover all tape edits and entries in the current session, back to when the tape was opened. The tape footer has ↶ / ↷ buttons for them. `CE` is one undo step, and `C` can be undone too: Undo with nothing left on the new tape goes back to the tape C ended, as it was left (added 2026-12-08, see `2026-12-08-undo-redo-design.md`).
- Every committed edit saves the file (§8).

### 7.5 Running total on every line

Each entry line shows its running total right-aligned at the end of the line, in secondary text (still ≥ 7:1 contrast). `=` lines show their value in bold instead.

Values and running totals are right-aligned with their decimal points in one column. The tape header's **".00"** button (shown only when some amount has decimals; remembered) gives every amount in a column the column's most decimals (2 → 2.00 beside 4.84) and, with Settings → Numbers → "Pad whole digits with zeros" (default on), pads the whole digits with zeros to the column's widest (045.00 beside 120.00). The amount being typed, percent entries and errors are left as they are; the display, copies and tape files are unchanged (added 2026-12-08, see `2026-12-08-uniform-amounts-design.md`).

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

UTF-8, plain text, readable in Notepad++. Example:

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
- Values are written **as entered** (no thousands separators, `.` decimal). A trailing `%` marks a percent entry.
- The number after `=` is written for human readers only; the **reader ignores it** and recomputes.
- Blank lines are ignored.
- **On read**, a line that can't be parsed is not dropped. It becomes an **invalid line**: shown with a red marker and its original text, and written back to the file **verbatim** on every save, so a bad hand edit is never destroyed. In the maths an invalid line acts like an error: it and every line below it show **Error** until the user fixes it (click to edit, like any line) or deletes it. All other editing and saving keeps working normally.

### 8.4 Saving

- Saved after every committed change (entry line, edit, label, rename), not on each keystroke of an in-progress entry.
- **The in-progress entry is never written to the tape file.** It only becomes a line when committed (operator, `=`, Enter, Tab-then-commit). Losing focus, minimizing or hiding to tray changes nothing. `C` discards it (that is what Clear means). On app exit, the in-progress entry, pending operator and open tape path are saved as **session state** in `%LOCALAPPDATA%\HCalc\session.json` and restored on next launch (§8.7).
- **Atomic writes:** write to a temp file in the same folder, then replace the original, so a crash never leaves a half-written tape.
- **External edits:** HCalc remembers the file's last-write time and size after each read or write. When the window is activated and they have changed, HCalc reloads the tape (recalculating). The in-progress entry on the display is kept. **Undo history is cleared at a reload**, so undo can never step back across someone else's edit.
- **Write conflict:** before each save, HCalc checks the file again. If it changed on disk since HCalc last read or wrote it (e.g. a OneDrive sync), HCalc does **not** overwrite it: it reloads the external version and saves its own version alongside as `<name> (conflict <yyyy-MM-dd HHmmss>).txt`, with a banner saying so. Nothing is lost either way.
- If the open tape's file has been deleted externally, HCalc writes it again on the next change.

### 8.5 Saved tapes list (☰, Ctrl+O)

A flyout over the tape panel:
- Search box (filters by title, case-insensitive), then the list, **most recently modified first**.
- Each row: title (or date/time), last-modified date, final total, **copy ⧉** button.
- Click a row → opens that tape (the current tape is already saved).
- Right-click a row → Open, Rename, Delete (**to Recycle Bin**), Open in default text editor, Show in folder.
- Reads `*.txt` in the tapes folder that start with `# HCalc tape`; other files are ignored.

### 8.6 Quick switch (Ctrl+Tab)

Cycles through the most recently used tapes (up to 10), like Alt+Tab: hold Ctrl and press Tab repeatedly, release to open. Ctrl+Shift+Tab goes backwards.

### 8.7 Launch and reopening

- **On launch**, HCalc restores the session: the tape that was open (if it still exists), its in-progress entry and pending operator. If the last tape was ended with `C`, or the file is gone, it starts a fresh empty tape.
- **Reopening a saved tape** (☰, Ctrl+Tab, tray): the display shows the tape's final running total, and the **pending operator is `+`**, like an adding machine. Typing `52` adds a `+ 52` line. Pressing `−`, `×` or `÷` first replaces the pending `+`. Pressing `=` first adds a total line. *(The owner's decision.)* This applies only to a reopened tape; after `=` in normal use, a digit still starts a new start value (§7.2). Session restore on launch (above) restores the exact pending operator instead.

## 9. Number display

Setting **Money formatting**:
- **Thousands separators** on/off (default **on**): `1,250.00`.
- **Decimal places**: **Auto** (default: as many as needed, up to 10, trailing zeros trimmed) or **Fixed 2**.
- Applies to the display, tape and list. Files always store values as entered (§8.3).

## 10. Clipboard

- **Ctrl+C** (or ⧉ in the tape header): copies the **current result** as a plain number — no thousands separators, no `=`, no spaces, using the decimal places currently shown (`610.50` in Fixed 2, `610.5` in Auto). A brief "Copied" toast confirms it.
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
| Backspace | Delete last digit |
| `%` | Percent |
| F9 | ± |
| Tab | Edit label of the current line |
| Ctrl+C / Ctrl+V | Copy result / paste numbers |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+N | New tape (same as C) |
| Ctrl+O | Saved tapes list |
| F2 | Rename tape |
| Ctrl+T | Pin / unpin |
| Ctrl+L | Collapse / expand tape |
| Ctrl+Tab | Quick switch tapes |
| Ctrl + / Ctrl − / Ctrl 0 | Tape text size (bigger / smaller / 100 %) |
| Ctrl+, | Settings |

The `,` key is ignored in entry (it is the thousands separator in the owner's convention).

## 12. Pinning and see-through

- **Pin** toggles always-on-top (`OverlappedPresenter.IsAlwaysOnTop`).
- **See-through when pinned** (setting, default **on**, opacity default **70 %**, adjustable 30–90 %): when pinned and the window loses focus, it fades to that opacity; it returns to fully opaque when the mouse moves over it or it is activated.
- Implementation via `WS_EX_LAYERED` + `SetLayeredWindowAttributes` on the window handle. **This is the riskiest piece in WinUI 3; build and test it first.** If it cannot be made reliable, the fallback is to drop the feature from v1 rather than ship it flaky.

## 13. Tray, single instance, startup

- **Close button minimizes to tray** (setting, default **off**). When on: ✕ hides the window; the app keeps running with a tray icon. When off: ✕ exits.
- A tray icon is shown whenever the app is running (via the **H.NotifyIcon.WinUI** library). Left-click shows/hides the window; right-click menu: Show, Pin on top, New tape, Settings, Quit.
- **Single instance:** launching HCalc while it is running brings the existing window forward instead of opening a second one.
- **Start with Windows** (setting, default off): registered under `HKCU\…\Run`, starts hidden to tray if close-to-tray is on, otherwise starts normally. The installer offers the same checkbox.

## 14. Settings

A settings page (⚙ / Ctrl+,), stored as JSON in `%LOCALAPPDATA%\HCalc\settings.json`:

- **Appearance:** Theme (Dark / Light / Follow Windows; default Dark), Accent color, Calculator size, Tape text size.
- **Layout:** Tape side (Left / Right; default Left), When the tape is narrow (Show names / Show running totals / Entries only; default names), Tape panel shown on launch (remember last).
- **Numbers:** Thousands separators, Decimal places, Show amounts as money (off by default) and Currency (₹ Rupee default / $ Dollar); the keypad's currency key does the same (added 2026-12-08, see `2026-12-08-double-zero-and-currency-design.md`); Pad whole digits with zeros (default on), used while the tape's ".00" button is on (2026-12-08, `2026-12-08-uniform-amounts-design.md`).
- **Tapes:** Tapes folder (with Browse and Open folder buttons).
- **Window:** See-through when pinned (on/off, opacity), Close button minimizes to tray, Start with Windows.
- **About:** version, link to the GitHub repo.

Laid out like the Windows 11 Settings app: one row per setting, label left, control right; drop-downs for the choices, switches without On/Off text, WinUI's Compact density, fixed 14 px text that neither size setting changes. About 440×600 and scrolls.

## 15. Project structure, testing, release

- `HCalc.Core` (class library, no UI): tape model, calculation engine, number formatting, file reader/writer, paste parser. **All behavior in §7–§10 lives here** and is covered by unit tests (xUnit), including round-trip read/write, hand-edited files, invalid lines, `%`, divide by zero, and paste parsing.
- `HCalc.App` (WinUI 3): UI, window management, tray, settings, file I/O orchestration.
- `HCalc.Core.Tests`.
- **Release:** a script (`build/release.ps1`) publishes `HCalc.App` self-contained for win-x64, zips it, and runs Inno Setup (`installer/HCalc.iss`) to produce `HCalc-Setup-<version>.exe`. Both go on a GitHub Release.
- **Installer (Inno Setup):** per-user install to `%LOCALAPPDATA%\Programs\HCalc` (no admin prompt), Start menu shortcut, optional desktop shortcut, optional start-with-Windows, uninstaller. Uninstall leaves tapes and settings in place. The installer is unsigned; SmartScreen will warn once per download (accepted).
- Version number: `MAJOR.MINOR.PATCH`, starting at `0.1.0`.

## 16. Left to the builder

- Exact sizes, spacing, key dimensions and minimum window sizes, matching the mockup's compactness.
- Tape font choice (tabular Segoe UI vs Cascadia Mono) and exact colors, within the contrast rule.
- The accent preset palette.
- MVVM structure, libraries other than H.NotifyIcon (e.g. CommunityToolkit.Mvvm), and test layout.
- How the in-progress entry is drawn on the tape.
- Toast/feedback styling.
- App icon.

## 17. My calls (made during design, open to change)

- Solid background instead of Mica (contrast).
- `C` ends a tape; a digit after `=` starts a new start-value within the same tape.
- No repeat-`=`; no operator precedence.
- `%` follows the Windows calculator's rules.
- Copy uses no thousands separators.
- Unparseable lines in a hand-edited file are kept and block overwriting until fixed.
- English-only, `.` decimal / `,` thousands regardless of system locale.
- Per-user install, no admin.
- See-through defaults to on at 70 %; close-to-tray defaults to off.
- Invalid lines in a file are kept verbatim and count as Error until fixed; they don't block saving.
- The half-typed number never goes into the file; it's kept as session state and restored on launch. `C` discards it.
- The `# Title:` header is the real name; a file renamed in Explorer (with no header title) takes the file name.
- Undo history is cleared when a tape is reloaded after an outside edit; on a save conflict, HCalc saves its own version as a separate `(conflict …)` file.
- Recovery copies are moved into the tapes folder at startup, never overwriting.
- HCalc reopens the last tape on launch.
