# KeyGuard Lab

**English** · [Bahasa Indonesia](README.id.md)

**Windows x64**

KeyGuard Lab helps you find and filter keyboard switch chatter. It measures fast repeat presses, shows how often you use each key, and lets you tune debounce one key at a time. Use it to diagnose a suspect switch, keep a separate gaming profile, or find a rarely used key you could swap with a worn one on a hot-swappable board.

[**Download the Windows x64 installer**](https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.5.0/KeyGuardLab-0.5.0-win-x64-setup.exe) · [v0.5.0 release](https://github.com/sleepisfun17/KeyGuardLab/releases/tag/v0.5.0)

![KeyGuard Lab showing the default debounce slider, usage heatmap, chatter marks, and N key inspector](docs/images/keyguard-dashboard.png)

*Dashboard shown with sample data.*

## Quick start

1. Download the Windows x64 installer above.
2. Run the setup EXE. It installs for your Windows account and bundles .NET.
3. Open **KeyGuard Lab** from the Start menu, choose your keyboard layout, and select a key to inspect.

Filtering starts with the saved profile. Built-in profiles start at **0 ms** per key, so you can collect baseline measurements before applying debounce. The dashboard opens on **All Time**.

## Read the heatmap

The selected profile, layout, and date range apply to the same keyboard map. Choose from ANSI **65%**, **75%**, **TKL**, **96%**, and **Full-Size** layouts.

| On a key | Meaning |
| --- | --- |
| Blue fill and count | Presses in the selected period. Brighter blue means more use relative to the most-used key in the displayed layout. |
| Mint left edge | The app blocked chatter on this key in the selected period. |
| Coral triangle | Suspected chatter: repeats within 20 ms of release that the key's current debounce does not block. Uses all saved history, and clears when the debounce covers them or you reset Auto-Detect. |
| Mint flash | Chatter on this key was blocked just now. A normal press lights up white. Needs **Highlight key presses on the heatmap**; the desktop overlay flashes too. |
| Amber dot | Auto-Detect has an unapplied debounce suggestion. |
| Lilac corner | Debounce is above 0 ms for this key in the active profile. Hover to see the value. |
| Two arrows | The switch was swapped or replaced, and its counts start at that time. Hover to see when and where it came from. |

Hover for exact press and blocked counts. Click a key to see its debounce, bounce rate, and saved timing histogram. The bounce rate is all chatter per press: what was blocked plus what still gets through. The **Live Chatter Tester** shows recent same-key intervals up to 120 ms and whether they passed or were blocked. The histogram uses all saved intervals for that key and profile.

## Rank the keys

The **Ranking** tab lists keys that chatter or have a debounce, worst first. **Blocked** is what KeyGuard stopped in the selected period. **Gets through** counts repeats within 20 ms of release that the current debounce does not block; one or two on a busy key can be fast taps. Click a column to sort by it, a row to inspect the key, or **Apply** to use a suggestion. **Apply all suggestions** shows the changes before making them.

Versions up to 0.1.5 did not save the date of repeats that got through, so those appear only under **All Time**.

## Tune a key

1. Tap the suspect key one press at a time in a scratch text field. Watch for unexpected repeats.
2. Set a profile-wide **Default debounce** on the dashboard (or under **Settings → Profiles**) if many keys chatter, or apply the **Auto-Detect Assistant** suggestion / move the per-key slider from **0 to 120 ms**.
3. Type normally and check whether duplicates stop while deliberate double taps still work.

A positive setting blocks a new press within that interval after the preceding release. The first press and Windows held-key repeat pass through. If a key chatters as you press it and you keep holding it, KeyGuard presses it again for you: Ctrl, Shift and Alt when the interval ends, other keys after the Windows repeat delay so a normal tap is not doubled. Caps Lock, Num Lock and Scroll Lock are left alone. For gaming, keep healthy keys at 0 ms and use the smallest effective value on a chattering key to preserve quick re-presses.

Auto-Detect uses saved timings across sessions. It suggests a debounce when a key repeats within 10 ms of its release at least five times, and at least once per 1,000 presses. Fast double taps are slower than that, so they do not trigger it. Once a debounce is active, it suggests a longer one (up to 24 ms) only when at least three repeats within 20 ms get past it. After you clean a switch, **Reset Auto-Detect** starts a fresh sample for that key in the active profile. Its press history, histogram, and applied debounce stay available.

### Swap or replace a switch

To find out whether a chattering key has a bad switch or a bad socket, swap its switch with one from a key you rarely use. For a key with clear chatter (at least 10 repeats and 1% of its presses), the Key Inspector suggests up to three keys that are rarely used, have no chatter and are safe to tap many times. After the swap choose **I swapped them**, or **Switch changed…** for any other key or a new switch. Check the time of the swap, and keep **Move the debounce with the switch** on. Both keys start new counts in every profile, and **Switch history** keeps the old ones for comparison. Use both keys until each has enough presses: 100, or more when the chatter was rare. KeyGuard then tells you the result. If the chatter moved to the other key, the switch is bad. If it stayed, check the socket or solder.

The total cards still count every press. The interval histogram has no dates, so it starts when you record the change. **Undo last change** joins the counts again.

If isolated taps still miss in local Notepad with KeyGuard paused, check the key’s actuation or switch. KeyGuard can only filter events Windows receives.

## Profiles and local data

- Use the profile picker to switch between **Typing**, **Gaming**, and profiles you create in Settings.
- **Settings → Profiles** also renames or deletes the active profile. Deleting asks whether to keep or remove its saved history.
- **Settings → Profiles → Export active profile** saves the layout and debounce settings to JSON. Importing creates a new profile on the destination PC.
- **Export report** saves a JSON or CSV summary for the active profile and date range, including the ranking.
- KeyGuard stores per-key counts and timings locally. The live feed starts fresh each session.

| File in `%LOCALAPPDATA%\KeyGuardLab` | Contents |
| --- | --- |
| `settings.json` | Profiles, per-key debounce, app preferences, window placement, and Key Inspector width |
| `health.db` | Press totals, blocked chatter, and saved interval counts |
| `keyguard.log` | Errors and crashes, kept under about 512 KB with `keyguard.log.old`. It can contain file paths with your Windows user name, so check it before attaching it to a bug report. |

Rebuilding and uninstalling preserve these files.

## Windows integration

- **Start with Windows** opens KeyGuard in the tray, or minimized on the taskbar when **Minimize to tray** is off, and starts filtering with the saved profile.
- **Minimize to tray** hides the window while the filter keeps running. A Windows notification tells you so the first time. Use the tray menu to reopen it, switch profiles, pause, or exit. Opening the shortcut again brings the running copy forward.
- The dot on the tray icon and beside the status line shows the filter state: **green** is filtering, **amber** is bypassed, waiting, or only measuring because every key is at 0 ms, **grey** is paused. Hover over the tray icon to see the profile and how many keys are protected. Keys at 0 ms are never filtered.
- **Game Auto-Bypass** pauses filtering and capture while a listed game is in the foreground. Edit the list in Settings.
- **Ctrl+Alt+Shift+F10** is the emergency stop shortcut.
- **Highlight key presses on the heatmap** toggles live key highlights in Settings.

### Remote Desktop

Run KeyGuard on the PC your keyboard is plugged into. Enable **Settings → Remote Desktop → Re-arm filter for Remote Desktop Connection** for the classic Windows client, `mstsc.exe`. To check filtering, tap in a remote scratch field and compare what appears there with the local **Live Chatter Tester**. Full-screen use with remote Alt+Tab was tested with the classic client. Other clients may handle keyboard input differently.

### Keyboard overlay and OBS

Enable **Settings → Keyboard overlay → Show keyboard overlay**, or toggle it from the tray. The overlay shows held keys and quick taps, and you can adjust its opacity, size, and corner.

- **Display Capture.** Leave **Solid background for recording** off to capture the transparent overlay as it appears on your display.
- **Game Capture.** Enable **Solid background for recording**, add **KeyGuard Keyboard Overlay** as an OBS **Window Capture** source above the game, then apply a **Color Key** filter for magenta (`#FF00FF`). Set the recording opacity in OBS.

The overlay can still show presses while filtering is paused or auto-bypassed. Those presses are omitted from saved statistics.

## Updates

KeyGuard Lab checks GitHub Releases for a newer version a few seconds after start and then once a day. When one exists, a banner appears on the dashboard.

- **Install** (installed copy only) asks you to confirm, then downloads the setup EXE with a progress bar and a **Cancel** button. After checking its size and SHA-256 checksum (when GitHub publishes one), it closes KeyGuard, installs silently and relaunches it. A portable EXE shows **View release** instead and opens the release page.
- **Skip** hides that version. **Settings → Updates** turns automatic checks off, includes or excludes pre-releases, and has a **Check for updates** button.
- Pre-releases are included by default. GitHub's pre-release flag on the release, not the version number, decides what counts as one.
- The installer is not code-signed, so Windows SmartScreen may warn when you run it by hand.

## Build and package

Install a .NET 10 SDK that satisfies [global.json](global.json), then run the build and tests from the repository root.

```powershell
dotnet build KeyGuardLab.sln -c Release
dotnet test --solution KeyGuardLab.sln --configuration Release --no-build
```

For a self-contained Windows x64 EXE, run [publish.bat](publish.bat) with `--no-pause` or double-click it. The script builds the replacement, closes a running copy at the publish path cleanly, and refreshes **KeyGuard Lab.lnk**. If an older copy cannot receive the exit request, choose **Exit** in its tray menu once. The EXE is in `src/KeyGuard.App/bin/Release/net10.0-windows/win-x64/phase3-publish` and runs without a separate .NET installation.

To build a per-user installer, install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) on the build PC and run the installer script. Pass `-InnoCompiler` with the full path to `ISCC.exe` if it is outside your `PATH`.

```powershell
.\installer\build-installer.ps1 -Version 0.5.0
```

The setup EXE is created under `installer/bin`. It adds a Start menu shortcut and can be removed from Windows Settings.

| Project | Purpose |
| --- | --- |
| [KeyGuard.Core](src/KeyGuard.Core/) | Debounce engine, Windows keyboard hook, foreground watcher, and telemetry |
| [KeyGuard.App](src/KeyGuard.App/) | WPF dashboard, overlay, tray, JSON profiles, and SQLite history |
| [KeyGuard.Tests](tests/KeyGuard.Tests/) | xUnit coverage for filtering, telemetry, profiles, and foreground rules |

## License

KeyGuard Lab source code is available under the [MIT License](LICENSE). Third-party components retain their own licenses.
