# Deviations from the plan

Changes made where the plan could not be followed literally, with the reason and the task
they belong to. Everything here keeps the plan's intent intact.

## Task 1 — WinUI app project scaffold

### 1. `Microsoft.Windows.SDK.BuildTools` pinned to `10.0.26100.8249`

**Plan said:** the template's "pin to latest stable" (today `10.0.28000.3231`).
**What we did:** pinned `10.0.26100.8249`, the newest stable build that matches the Windows
SDK actually installed on this machine (`10.0.26100.0`).
**Why:** the plan's Global Constraints name Windows SDK 10.0.26100 as the dev machine's SDK;
a BuildTools package from the 28000 line expects a newer Windows SDK than the one present.

### 2. `dotnet new sln` produced `HCalc.slnx`

**Plan said:** `dotnet new sln -n HCalc`, file structure lists `HCalc.slnx`.
**What we did:** ran the command as written; the .NET 10 SDK's solution template defaults to
the `slnx` format, so the result matches the plan's file structure. No change needed.

### 3. XAML resources are not published by `dotnet publish` (real bug, had to work around)

**Symptom:** the published app crashed on launch with `0xc000027b`
(`STATUS_STOWED_EXCEPTION`) in `Microsoft.UI.Xaml.dll`, before showing a window. The
`dotnet build` output ran fine; only the `dotnet publish` output crashed.

**Cause:** for an unpackaged app (`EnableMsixTooling=false`) the Windows App SDK writes the
app's XAML resources — `HCalc.App.pri` (2.3 MB) and the compiled `App.xbf` / `MainWindow.xbf` —
straight into the build output with a plain `Copy`/`MakePri` task. The MSBuild target that
adds them to the publish set (`AddProjectPriToResolvedFileToPublish`, in
`Microsoft.Windows.SDK.BuildTools.MSIX.Pri.targets`) is only imported when MSIX packaging
tooling is enabled, which an unpackaged app must not turn on. So `dotnet publish` silently
dropped the XAML resources and the app died loading its own XAML.

**Fix:** added a small target in `src/HCalc.App/HCalc.App.csproj`
(`HCalcAddXamlResourcesToPublish`, after `ComputeResolvedFilesToPublishList`) that adds
`$(TargetDir)$(TargetName).pri` and `$(TargetDir)**\*.xbf` to `ResolvedFileToPublish`.
The publish output now matches the build output.

**Why it is a deviation:** the plan does not mention this step; the published app simply has
to work for the spike and the release.

### 4. Title-bar inset is converted from physical pixels to effective pixels

**Plan said:** content leaves `RightInset` free.
**What we did:** `AppWindow.TitleBar.RightInset` is in physical pixels, while XAML layout is
in effective pixels (DIP). The inset is divided by `XamlRoot.RasterizationScale` before it
is used as the title row's right padding, otherwise the pin button lands ~70 px too far
left on a 150 % display.

### 5. `XamlRoot.RasterizationScaleChanged` does not exist in WinAppSDK 2.7.0

**Plan said:** passthrough regions are recomputed on size, DPI and zoom changes.
**What we did:** recompute on size changes (`AppWindow.Changed` → `DidSizeChange`) and on
rasterization-scale changes detected by comparing the current scale against the last applied
one; the public `WindowService.ApplyPassthroughRegions()` stays available for the zoom
implementation (Task 13). Zoom does not exist yet, so no behaviour is lost today.

### 6. Two see-through defects found by the spike and fixed inside Task 1

The owner's spike check 4 ("unpin") failed. Two separate defects caused it:

1. `SeeThroughService.RemoveLayeredStyle()` restored a **stale snapshot** of the window's
   extended style, taken when the fade started. Because the snapshot was taken while the
   window was pinned, it contained `WS_EX_TOPMOST`, so ending the fade put the always-on-top
   flag back — the window could not be unpinned.
   **Fix:** clear only the `WS_EX_LAYERED` bit and leave every other bit alone.
2. `WindowService.IsPinned` set `IsAlwaysOnTop` on the presenter returned by
   `AppWindow.Presenter` without handing it back to the window, so the change never
   reached `WS_EX_TOPMOST`.
   **Fix:** fetch the presenter, change it and re-apply it with `AppWindow.SetPresenter(...)`.

Both fixes keep the plan's intent; the spike then passed all five checks. See
`spike-notes.md`.

## Task 3 — calculator engine

### 7. No correction was needed

**Plan said:** the test `SpecExample_BuildsExpectedLines` feeds `"120+45+38.5=*3="` and expects the
lines `[Start, Add, Add, Total, Multiply, Total]` with a display value of `610.5`.
**What we did:** nothing. The plan's input already matches its expected result
(120 + 45 + 38.5 = 203.5, then 203.5 × 3 = 610.5), so there is no deviation here.

## Task 9 — settings, session state, recent list, contrast

### 8. `INormalizable<T>` was added to carry the clamping rule

**Plan said:** `ZoomPercent` is clamped to 80–200 and `SeeThroughPercent` to 30–90 *on load*, and
`JsonStore.Load<T>(string path, Func<T> fallback)` is the only way to read the file.
**What we did:** added the small interface `INormalizable<out T> { T Normalized(); }`.
`AppSettings` implements it, and `JsonStore.Load` applies `Normalized()` to whatever it just
deserialized. The public signatures the plan fixes are unchanged; the interface is the hook that
makes "clamp on load" happen in one place instead of at every call site.

## Task 14 — tray, close-to-tray, single instance, start with Windows

### 9. The tray service takes the app, the view model comes later

**Plan said:** "Produces: `TrayService(MainViewModel vm, App app)` with `Create()`, `Dispose()`" and
"**Step 2: Tray icon** (always while running, created in `OnLaunched` independent of the window
being shown)".

**What we did:** `TrayService(App app)` with `Create()`, `Dispose()` and `Attach(MainViewModel vm)`.
The icon is created in `OnLaunched` as the plan says; the view model of the window is handed over
with `Attach` once the window has loaded.

**Why:** the two requirements cannot both hold with one constructor. The view model only exists
after the window has loaded — and the window is not even loaded when it starts hidden in the tray
(`--startup` with close-to-tray on). If the icon waited for the view model, a start by Windows
would leave the app running with no icon at all. `Attach` keeps the icon alive from the first
moment and gives it the view model as soon as there is one; the "New tape" entry of the menu acts
on it only when it is there.

### 10. The `--startup` flag comes from the command line of the process

**Plan said:** "Launched with `--startup` and `CloseToTray` on → create the window but don't show
it (tray only)".

**What we did:** the flag is read from `Environment.GetCommandLineArgs()` (the launch arguments of
an app that is not installed as a package are empty, so `LaunchActivatedEventArgs.Arguments` never
carries it).

**Why:** with `args.Arguments` the check never matched, and the app showed its window on every
start by Windows. The behaviour itself is the one the plan describes: the window is created, the
tray icon is there, and the window stays away.

### 11. The app icon of the scaffold was replaced

**Plan said:** "**Step 5: App icon**: create a simple 16/32/48/256 px `.ico` (calculator glyph on
accent-blue rounded square) with any available tool (e.g. a small PowerShell `System.Drawing`
script kept out of the repo, or hand-made); use it for the window, tray and exe."

**What we did:** the scaffold already had an `Assets/HCalc.ico` (a white "H" in 16/32/48 px). It
was replaced with the icon the plan describes — a calculator glyph on the accent blue
(`#4CC2FF`) rounded square, in 16/32/48/256 px. The script that draws it lives outside the repo,
as the plan allows.

## Open item (not a deviation, needs a decision later)

`.gitignore` contained `build/` (from the Node section), which would have kept the plan's
`build/release.ps1` out of git. **Fixed in round 2:** the line is now `build/*` plus
`!build/release.ps1`, so the release script is tracked while the rest of `build/` stays out.

## Open item (not a deviation, a limit of the plan's stamp)

The plan's stamp is `(LastWriteUtc, Length)` (Task 7), so an external edit that keeps the file
the same length and happens inside one file-system timestamp tick is not detected: the tape on
disk looks unchanged. The Task 7 tests therefore write the external edit and then move the file's
last write time forward, which is what makes them deterministic. Nothing is lost today (any real
edit changes the length or the timestamp), but a same-length edit within the same tick is
invisible to `ChangedOnDisk` and to the conflict check.
