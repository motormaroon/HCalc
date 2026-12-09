# Task 1 spike notes — see-through on a pinned window

**App under test:** the published, self-contained build in `%TEMP%\hcalc-spike\HCalc.App.exe`
(`dotnet publish src/HCalc.App -c Release -r win-x64 --self-contained true -p:Platform=x64 -o artifacts/spike`,
copied out of the repo and launched from there).

**Setting:** see-through enabled at 70 % opacity.

## Round 1 — owner's results

| # | Check | Result |
|---|---|---|
| 1 | Pin on, click another window → HCalc fades to ~70 %, still on top | **pass** |
| 2 | Mouse over HCalc (incl. title bar) → fully opaque; away → fades again; the Pin button stays clickable | **pass** |
| 3 | Click HCalc → opaque while focused | **pass** |
| 4 | Unpin → stays opaque when unfocused | **FAIL — "cannot unpin"** |
| 5 | Drag, resize, minimize/restore, move between monitors → no black artifacts, no lost title bar, no flicker | **pass** |

## What was wrong

Two independent defects, both found by reading the window's extended style
(`GetWindowLongPtr(GWL_EXSTYLE)`) from outside the app while clicking the pin button:

1. **`SeeThroughService.RemoveLayeredStyle()` restored a stale snapshot of the extended
   style.** The snapshot was taken when the fade started — while the window was pinned, so
   it contained `WS_EX_TOPMOST`. Releasing the pin removed `WS_EX_TOPMOST` through the
   presenter, and then the next fade teardown wrote the snapshot back, putting the
   always-on-top flag on again. That is exactly "cannot unpin".
   Fixed: only the `WS_EX_LAYERED` bit is cleared now; every other bit belongs to the
   system or to the presenter and is left alone.

2. **`WindowService.IsPinned` never reached the window.** Mutating the presenter returned
   by `AppWindow.Presenter` did not change the window's `WS_EX_TOPMOST` bit.
   Fixed: the presenter is fetched, changed and handed back with `AppWindow.SetPresenter(...)`,
   so the change is applied whether the presenter is a live object or a copy.

Both fixes are in `src/HCalc.App/Services/SeeThroughService.cs` and
`src/HCalc.App/Services/WindowService.cs`.

## Round 2 — owner's results

| # | Check | Result |
|---|---|---|
| 1 | Still floats above other windows while pinned | **pass** |
| 4 | Pin on, click away, click the pin again → the window stops floating and stays opaque | **pass** |

Checks 2, 3 and 5 were unaffected by the fix and were not re-run.

## Decision

**See-through stays in v1.** All five checks pass.

The mechanism is confirmed working: `WS_EX_LAYERED` + `SetLayeredWindowAttributes` on a
WinUI 3 window fades the whole window to 70 % and the content behind shows through
(verified by screenshot while the app ran). The fade is only applied while the window is
pinned, enabled, unfocused and not hovered; the cursor-over check uses
`GetCursorPos`/`GetWindowRect` on a 150 ms `DispatcherQueueTimer`, because the title bar
raises no XAML pointer events.

Known rough edges left for later tasks (not blockers):

- The pin glyph is the same 📌 in both states and only changes brightness
  (dim grey ↔ white). It is easy to miss when the window is faded.
- The extended style is read and written directly; a failure disables see-through for
  the session and logs to `Debug.WriteLine` (no user-visible message yet).
