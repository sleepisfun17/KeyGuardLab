# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

KeyGuard Lab is a Windows x64 WPF app that detects and filters keyboard switch chatter with per-key debounce, using a low-level keyboard hook. See [AGENTS.md](AGENTS.md) for the stack guardrails and workflow rules; they apply here too.

## Commands

Run from the repository root. The SDK is pinned by `global.json` (10.0.405, rollForward latestFeature), and `dotnet test` uses **Microsoft.Testing.Platform** (xunit.v3), so use MTP-style arguments, not VSTest `--filter`.

```powershell
dotnet build KeyGuardLab.sln
dotnet test --solution KeyGuardLab.sln
# One test class / method (xunit.v3 MTP filters)
dotnet test --project tests/KeyGuard.Tests/KeyGuard.Tests.csproj --filter-class "KeyGuard.Tests.ChatterFilterEngineTests"
dotnet test --project tests/KeyGuard.Tests/KeyGuard.Tests.csproj --filter-method "*BounceGapSuppressesDown*"
# Release build + test (as in README)
dotnet build KeyGuardLab.sln -c Release
dotnet test --solution KeyGuardLab.sln --configuration Release --no-build
```

- `publish.bat --no-pause` (wraps `publish.ps1`) publishes a self-contained single-file EXE to `src/KeyGuard.App/bin/Release/net10.0-windows/win-x64/phase3-publish`, cleanly closes a running copy at that path via the named event `Local\KeyGuardLab.PublishExit.<pid>`, and refreshes `KeyGuard Lab.lnk`.
- `.\installer\build-installer.ps1 -Version <x.y.z>` builds the Inno Setup per-user installer into `installer/bin` (needs `ISCC.exe`; pass `-InnoCompiler` if not on PATH). Keep it equal to `<Version>` in `KeyGuard.App.csproj` (currently `0.5.1`).
- Release assets must be named `KeyGuardLab-<version>-win-x64-setup.exe`: the updater finds the installer by that name. To release: set `<Version>`, rename the `Unreleased` section of `CHANGELOG.md` to `## [x.y.z]`, point the download links at the top of `README.md` and `README.id.md` to the new version, commit, then push tag `vx.y.z`. `release.yml` **publishes** the release with no manual step, so test the app before tagging (versions with a `-` suffix are marked pre-release; leave the README links on the last stable version for those). Add user-visible changes to `Unreleased` as you make them.
- NuGet versions are locked (`packages.lock.json`) and CI restores in locked mode: after changing a package, run `dotnet restore KeyGuardLab.sln --force-evaluate` and commit the lock files.
- Set `KEYGUARD_DATA_DIRECTORY` to run the app against a scratch data folder instead of `%LOCALAPPDATA%\KeyGuardLab` (`settings.json` + `health.db`). Single-instance detection is keyed on this directory, so a different directory allows a second instance alongside the installed one.
- `promo-film/` makes the promo videos from the real app, drawn off-screen with made-up key presses. It is not in the solution; see [promo-film/README.md](promo-film/README.md).

## Architecture

Two projects plus tests: `KeyGuard.Core` (engine + all Win32 interop, no WPF) and `KeyGuard.App` (WPF/WPF-UI shell, persistence, ViewModels). Both expose internals to `KeyGuard.Tests`, which references both.

### Input pipeline (hot path)

1. `LowLevelKeyboardHook` (Core/Windows) owns one *hook session*: a dedicated highest-priority STA thread that installs `WH_KEYBOARD_LL` and pumps its own `GetMessage` loop. Sessions are single-use — stop and create a new one to re-arm. Control messages (`WM_APP+1` stop, `WM_APP+2` re-arm) arrive via `PostThreadMessage`.
2. The hook callback ignores `LLKHF_INJECTED`, checks the emergency chord (Ctrl+Alt+Shift+F10 disarms the hook), optionally gates on the approved foreground window, then calls `ChatterFilterEngine.Process`. Returning `1` suppresses the key.
3. `ChatterFilterEngine` (Core/Filtering) keys state by `PhysicalKey` (scan code + extended flag → index 0–511; Right Shift is normalized to non-extended). A down is suppressed if it follows a release of the same key within the threshold (0–120 ms); a down with no intervening up (typematic repeat) always passes, and the up matching a suppressed down is also suppressed while updating the release timestamp. A blocked down that stays held is restored by `RestoreHeldKeys` (a thread timer in the hook's message loop, `SendInput`, never inside the callback): Ctrl/Shift/Alt when the window ends, other keys after the Windows repeat delay, lock keys never. Thresholds are `Volatile`-written from the UI thread; key state is touched only on the hook thread.
4. Telemetry leaves the hook thread without allocation or blocking: `KeyboardActivity` accumulates per-key press/blocked counts and pushes recent same-key intervals (including blocked chatter) into a `DropOldestChannel`. The callback must never touch the Dispatcher, SQLite, files, or logging (see `.agents/skills/win32-keyboard-hook/SKILL.md`).

### App layer

- `MainViewModel` is one `partial` class split by concern: core state/telemetry ingest (`MainViewModel.cs`), hook lifecycle + Game Auto-Bypass + Remote Desktop re-arm (`.Filtering.cs`), settings/profiles (`.Settings.cs`), overlay (`.Overlay.cs`), live heatmap highlights (`.KeyHighlights.cs`). Hook start/stop is reconciled against desired policy (`WantsHook` / `HookMatchesPolicy` / `ReconcileCaptureAsync`) rather than toggled imperatively; any change to profile, armed state, or bypass setting triggers a reconcile.
- Telemetry ingest: the VM drains `KeyboardActivity` into `TelemetryBatch`es and `TelemetryStore.Append` writes them to SQLite; each batch has an id recorded in `ingest_batch` so re-appending is idempotent. `TelemetryStore` also owns schema creation/migration, totals by date range, interval histograms, and Auto-Detect suggestions (with per-key reset baselines). `TelemetryStore.Switches.cs` holds recorded switch changes, which apply to all profiles: every per-key read starts at the key's latest change unless it asks for earlier switches. `key_interval_count` has no dates, so a change saves a baseline of it. `SwapAdvisor` (pure) picks the keys to swap with and decides a swap test from counts of all profiles.
- `ProfileStore` persists `AppSettings` (profiles, per-key debounce, preferences, window placement) as JSON; `KeyGuard.Core/Profiles` holds the built-in profile catalog.
- `ForegroundProcessWatcher` (`SetWinEventHook` on foreground changes) drives Game Auto-Bypass (`ForegroundBypassRules`) and the `mstsc.exe` re-arm, which unhooks/rehooks to move KeyGuard to the front of the hook chain.
- `KeyboardOverlayWindow` reads input independently through Raw Input (`RawKeyboardInput`), so it still shows presses when filtering is paused or bypassed; those presses are not saved.
- Auto-updater: `Updates/UpdateService` reads the GitHub Releases API (`AppVersion` handles SemVer pre-release ordering), picks the newest release (skipping drafts, the skipped tag, and pre-releases when disabled), and for an installed copy (`%LOCALAPPDATA%\Programs\KeyGuard Lab`) downloads the installer to `%TEMP%\KeyGuardLab`, checks the URL is under this repo's `releases/download/`, the size and the GitHub `sha256:` digest, then runs it with `/VERYSILENT /SUPPRESSMSGBOXES` and exits the app. State and commands live in `MainViewModel.Updates.cs`; the installer is unsigned. A failed check must throw, never read as "up to date".
- Motion lives in `Animation/`: `Motion` (tokens, finite one-shot animations, `IsEnabled` reads `SystemParameters.ClientAreaAnimation`) and `Presence` (attached `IsPresent` show/hide with a generation counter). Animate only `Opacity`/`RenderTransform`, no new timers, nothing on the hook thread or in `KeyboardOverlayWindow`. Plan and exclusions: [docs/MOTION_PLAN.md](docs/MOTION_PLAN.md).
- Errors are recorded by `Diagnostics/AppLog` to `keyguard.log` in the data directory. `App.xaml.cs` logs unhandled exceptions but does not swallow them. Add `AppLog.Error` where an exception is caught and only shown as status text. Never call it from the hook thread.
- `App.xaml.cs` enforces a single instance per user/session/data-directory via a named `EventWaitHandle` (second launch signals the first to show its window) and listens for the publish-exit event. `--minimized` is used by Start with Windows (`StartupRegistration`).

## Conventions

- All Win32 interop goes through CsWin32: add the API/struct/constant name to `src/KeyGuard.Core/NativeMethods.txt` and use the generated `Windows.Win32.PInvoke`; no hand-written `[DllImport]`.
- ViewModels use CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`); keep code-behind minimal. Pin `WPF-UI`/`WPF-UI.Tray` at >= 4.3.0 (never 4.1.0/4.2.0).
- Colors live only in `Theme.xaml`; views and code refer to them by key (`ThemeBrush` converter for keys supplied by a view model). `ThemeTests` fails on a hex color in any other XAML file. The overlay's magenta recording background stays in code: it is the OBS color key.
- Chatter colors: `AccentBrush` (mint) is blocked, `GetsThroughBrush` (coral) is chatter that still gets through. Presses light up white. Keep this the same in every view.
- `StaticResource` keys resolve at runtime, so a missing key passes build and unit tests but crashes the window. `tests/KeyGuard.Tests/WpfHost.cs` hosts an STA thread with the app resources; `MotionTests` loads `SettingsWindow` and `MainWindow` through it. Add new windows there.
- Screen readers name list items with `ToString()`, so override it on any model shown in a list. To read a message aloud, set `a11y:Announce.On` (bind it to the state, not to text that changes on every slider step) plus `AutomationProperties.LiveSetting`. `AccessibilityTests` fails on unnamed controls.
- Logic intended for unit tests is exposed as `internal static` helpers on the VM or stores (e.g. `MainViewModel.ShouldRearmForForeground`) rather than requiring a running window or hook.
