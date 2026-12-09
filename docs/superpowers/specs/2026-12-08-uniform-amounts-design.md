# Uniform amounts on the tape — design

Approved by the owner on 2026-12-08. A small change to the main design
(`2026-12-07-hcalc-design.md`, §5 tape panel, §9 number display, §14 Settings).

## Why

The tape is mostly money. With decimal places on Auto, a column like 4.84, 2, 5.6 reads
oddly even when right-aligned with the points lined up; the owner wants 4.84, 2.00, 5.60,
and chose to have the whole digits padded too (045.00 beside 120.00).

## Decisions

- **Tape header button ".00"** (a toggle beside ✎ ⧉ ☰), shown only when at least one
  committed amount on the tape has decimals. On: every amount in a column is shown with
  the column's most decimals (2 → 2.00, 5.6 → 5.60). Off: the aligned view as before.
- **Leading zeros** (the owner's choice (b)): while the button is on, whole digits are
  padded with zeros to the column's widest (45.00 → 045.00 beside 120.00). A separate
  option, Settings → Numbers → "Pad whole digits with zeros", default **on**.
- Values and running totals are made uniform separately; `=` lines included.
- Thousands separators group the padding zeros (₹0,045.00); currency prefix and sign as
  usual (-₹045.00).
- Not padded: the amount being typed (so it does not jump), percent entries (not money),
  "Error". They are still decimal-aligned.
- Display only: the big display, copies and tape files are unchanged.
- Settings: `UniformAmounts` (default off), `UniformLeadingZeros` (default on); remembered,
  for every tape. The rule (`UniformAmounts.Format`) lives in Core with tests.

## Left to the builder

The button's look, judged on screen.
