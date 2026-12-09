# What a narrow tape shows — design

Approved by the owner on 2026-12-08. A small change to the main design
(`2026-12-07-hcalc-design.md`, §7.1 tape lines, §14 Settings).

## Why

A tape line has three columns: the entry (operator and value), the name (label) and the
running total. The entry and the total have fixed widths and the name takes what is left,
so on a narrow tape the names silently squeezed to nothing. The owner wants to choose
what stays.

## Decisions

- **Wide tape:** all three columns, as before.
- **Narrow tape:** when the name column would be narrower than a minimum (about 4.5× the
  tape's small font size, roughly 7 characters), a setting picks what stays beside the
  entry:
  - **Names** (default): the running total column is hidden; the names get its space.
  - **Running totals:** the names are hidden (the old behaviour).
  - **Entries only:** both are hidden.
- Re-evaluated whenever the tape's width or the tape text size changes.
- A line whose name is being edited, or typed with Tab, always shows its name column.
- Setting `NarrowTapeShows` (`Names` / `RunningTotals` / `EntriesOnly`), default `Names`;
  Settings → Layout → "When the tape is narrow", a drop-down.
- The rule (`TapeColumns.For`) lives in Core with tests; the view measures and applies it.

## Approaches

Hiding columns by per-line view-model flags bound in the line template (chosen), rather
than swapping column widths from code-behind: bindings keep the editors' own visibility
rules intact and the rule stays testable.

## Left to the builder

The exact minimum name width, judged on screen.
