# KeyGuard Lab

KeyGuard Lab is a Windows x64 utility for diagnosing and filtering keyboard switch chatter. It lets you measure the timing of unexpected repeat presses, set debounce per key, and see which switches have generated the most blocked chatter.

## Build and run

On Windows, install a .NET 10 SDK that satisfies [global.json](global.json). From the repository root, double-click [publish.bat](publish.bat) or run it in PowerShell:

```powershell
.\publish.bat --no-pause
```

The script creates or refreshes **KeyGuard Lab.lnk** in the repository root. It points to the self-contained executable at `src/KeyGuard.App/bin/Release/net10.0-windows/win-x64/phase3-publish/KeyGuard.App.exe`. You can copy that EXE to another Windows x64 PC and run it without installing .NET there. Use **Exit** in the tray menu before republishing over a running copy.

### Build the beta installer

On the build PC, install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) and run this command from the repository root. Pass `-InnoCompiler` with the full path to `ISCC.exe` if it is outside your `PATH`.

```powershell
.\installer\build-installer.ps1 -Version 0.1.0-beta.1
```

The installer is `installer/bin/KeyGuardLab-0.1.0-beta.1-win-x64-setup.exe`. It installs KeyGuard Lab for the current Windows user and adds a Start menu shortcut. Testers can uninstall it from Windows Settings. Profiles and switch history stay in `%LOCALAPPDATA%\KeyGuardLab`.

## Diagnose a key and set debounce

1. Open KeyGuard Lab, choose a profile such as **Typing**, and click **Resume filter**. Each launch starts paused.
2. Choose an ANSI layout on the keyboard heatmap and select the key you want to inspect. Tap that key in a scratch text field, one press at a time, and watch for unintended repeats.
3. Use the **Live Chatter Tester** to see recent same-key intervals up to 120 ms. The **Key Inspector** shows press totals, blocked chatter, and a saved interval histogram. The heatmap colors keys by blocked chatter in the selected date range.
4. If **Auto-Detect Assistant** suggests a value, **Apply suggestion** saves it for the selected key in the active profile. You can also set the slider manually from 0 to 120 ms.

The built-in profiles start with 0 ms debounce. At 0 ms, the running app counts presses and observes short intervals while letting the key through. A positive threshold blocks a new press if the time since the preceding accepted release is below that key’s threshold. Holding down a key still allows Windows auto-repeat.

The heatmap briefly highlights each detected press while capture is active. Turn this effect off under **Settings → General → Highlight key presses on the heatmap**.

Auto-Detect uses saved samples for the selected key and profile across sessions. It starts suggesting a threshold once it has at least five intervals of 35 ms or less. An amber marker on a key means it has an unapplied suggestion, even at 0 ms. Hover over the key for the suggested value or click it to review and apply the value. The histogram uses all saved intervals, even when the heatmap shows blocked counts for a shorter date range.

If a rapid-tapping test skewed a suggestion, select that key and choose **Reset Auto-Detect**. Future suggestions for that key in the active profile will use new samples. The histogram, press counts, blocked counts, and applied debounce setting are preserved. To collect fresh samples, tap with one finger and leave a pause between deliberate presses.

## Tray, startup, and games

- With **Minimize to tray when closing or minimizing** enabled, closing the window hides it and the current filter keeps running. Use the tray menu to open the window, pause or resume, switch profiles, or exit.
- Opening KeyGuard Lab again in the same Windows session brings back the running copy.
- KeyGuard remembers the main window’s size, position, and maximized state. It fits the window to the current work area and uses the primary display if the saved monitor is disconnected.
- **Start with Windows** opens KeyGuard Lab in the tray with filtering paused.
- **Game Auto-Bypass** pauses filtering and capture while a listed executable has focus. Edit the list under **Settings → Game Auto-Bypass**.
- **Ctrl+Alt+Shift+F10** is the emergency stop shortcut.

## Remote Desktop

Run KeyGuard Lab on the PC your physical keyboard is plugged into. Leave **Settings → Remote Desktop → Re-arm filter for Remote Desktop Connection** enabled when using the classic Windows RDP client (`mstsc.exe`). KeyGuard re-arms its hook when the client gains focus so it can filter before the client forwards input.

The full-screen setup was verified with remote **Alt+Tab** enabled. To check your own connection, resume filtering, switch into RDP, tap a key in a scratch field, and check that its **Presses** counter rises. You can use the same local profile for different destinations reached through this client. Other Remote Desktop clients can handle keyboard input differently.

## Keyboard overlay and recording

Enable **Settings → Keyboard overlay → Show keyboard overlay**, or toggle it from the tray. The overlay follows the active ANSI layout and uses the display that contains the main window. Set its size, corner, and desktop opacity in Settings. The transparent desktop overlay is click-through and works best over windowed or borderless games.

The overlay highlights held keys and briefly flashes quick taps. While the filter runs, the overlay displays the same key events that feed KeyGuard's counts. While filtering is paused or Game Auto-Bypass is active, a separate passive input feed drives the overlay without saving those presses. Hide the overlay before typing anything you want to keep out of a stream or recording.

- **Display capture** captures the overlay as it appears on your display. Leave **Solid background for recording** off.
- **OBS Game Capture** captures the game. Turn on **Solid background for recording**, then add **Window Capture** for **KeyGuard Keyboard Overlay** above the Game Capture source. Add a **Color Key** filter using magenta (`#FF00FF`) and adjust the filter’s opacity. Keep the overlay window open while recording. Other apps with window capture and color keying can use the same approach.

## Profiles and history

- **Settings → Profiles → Export active profile** writes a JSON file with the layout, default debounce, and per-key overrides. **Import profile** creates and selects a new profile on the destination PC while preserving profiles already there.
- **Export report** saves a JSON or CSV summary for the active profile and selected date range.
- KeyGuard stores its data under `%LOCALAPPDATA%\KeyGuardLab` by default. `settings.json` contains profiles and app settings. `health.db` contains activity totals, aggregated interval counts, and blocked-chatter events. Ordinary rebuilds use the same data directory.
- KeyGuard stores per-key statistics and timings. It does not assemble typed text. The live feed starts empty after a restart, while saved history and per-key overrides carry forward. Older versions saved exact timings for blocked chatter only, so historical passed intervals from those versions cannot be recovered from press totals.

## Development

```powershell
dotnet build
dotnet test
```

| Project | Purpose |
| --- | --- |
| [KeyGuard.Core](src/KeyGuard.Core/) | Per-key debounce, Win32 keyboard hook and foreground watcher, telemetry |
| [KeyGuard.App](src/KeyGuard.App/) | WPF dashboard, settings, system tray, and local persistence |
| [KeyGuard.Tests](tests/KeyGuard.Tests/) | xUnit tests for the engine, telemetry, profiles, and foreground policy |
