# 00 key and currency key — design

Approved by the owner on 2026-12-08. A small change to the main design
(`2026-12-07-hcalc-design.md`, §5 keypad, §9 number display, §14 Settings).

## Why

The owner adds up money: typing amounts like 1500 or 20000 wants a 00 key, and seeing
the amounts as rupees (sometimes dollars) makes the tape read as money.

## Approaches

- **Show as money (chosen by the owner):** a display setting; the symbol goes in front of
  every shown amount, nothing about it is stored in the tape file.
- Mark each tape with a currency: rejected; a tape of plain numbers needs no currency in
  its file, and one display setting is simpler.

## Decisions

- **Keypad:** the bottom row becomes `±  00  ₹`.
- **00** types two zeros. On an empty entry (or "-") it types one zero; after a lone 0 it
  does nothing, so there is never 000. The 16-digit limit still applies.
- **Currency key:** shows the current symbol (₹ default). Click: symbol on/off; the key's
  text is the accent colour while on. Press and hold (~0.5 s, mouse timed by the app
  since WinUI's Holding is touch/pen only) or right-click: a menu with "₹ Rupee" and
  "$ Dollar"; picking one selects it and turns the symbol on.
- **Where the symbol shows:** display, expression line, tape values, running totals, `=`
  lines and the saved tapes list. Negative: `-₹1,250` (after the sign). `Error` stays as
  is. **Copying and tape files stay plain numbers.**
- **Settings:** `NumberDisplay` gains `ShowCurrency` (default off) and `Currency`
  (`Rupee` / `Dollar`, default `Rupee`); older settings files load with the defaults.
  Settings → Numbers gets a "Show currency" switch and a ₹/$ drop-down.
- **Grouping stays 1,000,000** (owner did not choose Indian grouping; a later setting).

## Left to the builder

Key glyph sizes and the hold time, judged on screen.
