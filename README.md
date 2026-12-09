# HCalc

The **history calculator**: a small Windows 11 calculator that keeps the history
of every calculation, so you can always see where a total came from.

The history is a **running tape** next to the keypad. Every step is written to it
as you go, each line can carry a note (typed or spoken) saying what the amount was
for, and subtotals close their groups. A tape can be named, corrected (everything
below recalculates), reopened later, and its result copied in one action. It is
saved automatically as a readable text file, so no history is ever lost.

- Windows 11, x64. WinUI 3, unpackaged and self-contained - no runtime install needed.
- Dark theme by default, high-contrast text, no gray-on-gray.
- Pinned on top, optional see-through when unfocused, optional close-to-tray.
- No network access, no telemetry. Numbers always use `.` decimal and `,`
  thousands separator, regardless of the system locale.

## Screenshot

The main window: the tape on the left, the keypad on the right. Each line has a note
and its running total; the subtotals (bold, in blue) close their groups, and the
last line is still being typed, waiting for its note.

![HCalc main window](docs/screenshot.png)

## Install

Download `HCalc-Setup-<version>.exe` from the GitHub releases and run it.

- Per-user install to `%LOCALAPPDATA%\Programs\HCalc` - **no admin prompt**.
- Creates a Start menu shortcut, a desktop shortcut, and an optional
  "start with Windows" entry.
- Uninstalling removes the app and the shortcuts, but **keeps your tapes and
  `%LOCALAPPDATA%\HCalc\settings.json`**.

### SmartScreen

The installer is **unsigned**. Windows SmartScreen warns once per download
("Windows protected your PC"). Choose *More info* → *Run anyway*.

## Build from source

Requirements: .NET 10 SDK, Windows 11 x64.

```powershell
dotnet build src/HCalc.App -c Debug -p:Platform=x64
dotnet test tests/HCalc.Core.Tests
```

## Release

```powershell
pwsh build/release.ps1 -Version 0.1.0
```

The script runs the tests, publishes `HCalc.App` self-contained for `win-x64`,
zips it and compiles the Inno Setup installer. Output lands in `artifacts/`:

| File | Purpose |
| --- | --- |
| `HCalc-0.1.0-win-x64.zip` | portable build - unzip and run `HCalc.App.exe` |
| `HCalc-Setup-0.1.0.exe` | installer |

Inno Setup's compiler path defaults to
`D:\Dev\KBBackLight\.tools\InnoSetup\ISCC.exe`; override it with
`-IsccPath <path to ISCC.exe>`.

## Layout

```
src/HCalc.Core/         tape model, calculator engine, formatting, files, settings
src/HCalc.App/          WinUI 3 shell over HCalc.Core
tests/HCalc.Core.Tests/ xUnit tests for HCalc.Core
installer/HCalc.iss     Inno Setup script
build/release.ps1       release script
docs/design.md          how HCalc behaves and why; the code cites its sections as §8.4
```

## Where data lives

| What | Where |
| --- | --- |
| Settings | `%LOCALAPPDATA%\HCalc\settings.json` |
| Session state | `%LOCALAPPDATA%\HCalc\session.json` |
| Unsaved-tape recovery | `%LOCALAPPDATA%\HCalc\recovery\` |
| Tapes | a folder you choose (default suggestion: `Documents\HCalc Tapes`) |

## License

HCalc is released under the [MIT License](LICENSE): you may use, copy, change and
share it freely, as long as the copyright notice comes along. It comes with no
warranty.
