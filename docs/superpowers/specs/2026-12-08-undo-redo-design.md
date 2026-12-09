# Undo and redo buttons — design

Approved by the owner on 2026-12-08. A small change to the main design
(`2026-12-07-hcalc-design.md`, §7 keys, §7.4 undo and redo, §5 tape panel).

## Why

The owner hit C by mistake (next to CE on the keypad) and the page was gone: C ended the
tape and wiped the undo history, so Ctrl+Z could not bring it back, and undo had no button.

## Decisions

- **↶ and ↷ buttons** in the tape footer, between the line count and the save state (the
  header is already full). Greyed out when there is nothing to step; tooltips give
  Ctrl+Z / Ctrl+Y.
- **C (and Esc, Ctrl+N) can be undone.** The tape C ends is kept with its own undo history
  and the entry that was being typed. Undo with nothing left to undo on the current tape goes
  back to it, as it was left; Redo past the last step ends it again. A new action on the
  tape that came back drops that redo, as with any undo. Up to 20 ended tapes are kept for
  the run; an empty one is not kept. Opening a saved tape or changing the tapes folder
  forgets them.
- **CE can be undone**: Undo brings the cleared entry back (one undo step, only when there
  was something to clear).
- No confirmation on C: undo is quicker than answering a question every time.
- The rules live in Core with tests: `CalcEngine.ClearEntry` records an undo step,
  `CanUndo` / `CanRedo` / `ActionRecorded` on the engine, and `UndoStack<T>` for the ended
  tapes.

## Approaches

Confirmation on C (rejected: friction on every C), a longer-lived trash of ended tapes
(rejected: the tapes are already saved and in Saved tapes), undo across tapes (chosen).
