# Separate tape text size, compact Settings window — design

Approved by the owner on 2026-12-08. A small change to the main design
(`2026-12-07-hcalc-design.md`, §5 Text size, §14 Settings, the shortcut table).

## Why

One zoom setting scaled the whole window. At the size where the keypad felt right
(80 %), the tape text was too small to read. The Settings window looked oversized and
made for touch: rows of radio buttons, switches with headers and On/Off text, a fixed
470×780 window, and labels that borrowed the tape's font sizes.

## Approaches

- **Two independent sizes (chosen).** Calculator size scales the window, keypad,
  display and expression; tape text size scales only the tape's text.
- One zoom plus a tape-text multiplier: rejected, the tape size would still move with
  the calculator, which is what the owner wanted to stop.
- For Settings, WinUI 3's touch-first default sizing is not something to fight: the
  framework ships a Compact density (`ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml`),
  and the Windows 11 Settings app's row layout is the native idiom for mouse and keyboard.

## Decisions

- **Tape text size:** new setting `TapeTextPercent`, 80–200 % in 10 % steps, default
  100 %, clamped on load. Scales the tape title, headers, lines and footer only. Does not
  resize the window. **Ctrl +, Ctrl −, Ctrl 0** change and reset it (the owner's choice).
- **Calculator size:** the existing `ZoomPercent` (name kept, so old settings files
  keep their value), shown as "Calculator size". Scales the window, keypad, display and
  expression line, never the tape text. Set only in Settings.
- **Settings window:** fixed font sizes of its own, not changed by either size; about
  420×560 and scrolls. Windows 11 Settings-style rows (label left, control right);
  drop-downs for theme, tape side, decimal places; switches without On/Off text; small
  accent swatches with the hex box beside them; Compact density; 14 px body text. Same
  sections as before.
- Tests for the new setting's default, clamp and loading an older file without it.

## Left to the builder

Exact spacing, row heights and the window's final size, judged on screen.
