# Changelog

Release notes come from the section that matches the version being tagged.

## [Unreleased]

- New: drag the handle on the left edge of the Key Inspector to change its width. The width is remembered, and a double-click restores the default.
- Change: the keyboard heatmap grows with a taller window instead of stopping at a fixed height.
- Change: in **Switch changed**, the date and time can be typed short. 1231 becomes the latest December 31, and 1730 becomes 17:30.
- Fix: the calendar in **Switch changed** was see-through and hard to read.

## [0.5.0]

- New: **Switch changed…** in the Key Inspector records a swapped or new switch, now or on an earlier date. The heatmap, **Ranking**, suggestions and report then count only the current switch, in every profile.
- New: **Switch history** in the Key Inspector compares presses, blocked chatter and bounce rate before and after each change. **Undo last change** joins the counts again.
- New: a swap can move the per-key debounce with the switch.
- New: for a key that keeps chattering, the Key Inspector suggests up to three rarely used keys to swap its switch with. After the swap it says how many presses are still needed, then whether the switch or the key's socket is the likely fault.
- New: two small arrows on the heatmap mark a key whose switch was changed. Hover to see when and where it came from. The exported report has the same in two new columns.

## [0.4.0]

- New: the first time the window goes to the tray, a Windows notification says KeyGuard is still running and how to open or exit it.
- New: better screen reader support. Keys, layouts, recent intervals, histogram bars and ranking buttons have readable names, titles are headings, and errors, export results, update steps and filter changes are read aloud.
- Change: errors and export results appear in a bar under the header instead of at the bottom of the page.
- Change: closing **Settings** saves edits to the Game Bypass list, and **Restore defaults** asks before replacing a list you changed.
- Change: a click on the **Default debounce** bar moves it by 5 ms instead of jumping to the pointer, and values above 40 ms show a warning about quick double taps.
- Change: when every key is at 0 ms, the status says **Measuring only** with an amber dot instead of a green **Active**.
- Change: keyboard focus is clearly visible, and the heatmap is one Tab stop with arrow keys to move between keys.
- Change: clearer first-run texts, and a portable copy shows one **View release** button for an update instead of two.
- Change: colors mean the same everywhere. Mint is chatter that was blocked, coral is chatter that gets through. Normal presses on the heatmap and overlay light up white.
- Change: buttons, checkboxes and sliders use the app's mint instead of the Windows accent color.
- Change: in a narrow window the heatmap and ranking use the full width, and the Key Inspector opens over them. Close it with × or Esc.
- Change: the debounce **− / +** buttons are larger, and holding one down keeps changing the value.
- Change: **Settings** labels the new profile box and shows the overlay size in pixels.
- Fix: the Game Bypass list in Settings was a white box in 0.3.0. It is dark again.
- Fix: **Settings** said the app starts minimized on the taskbar, even when **Minimize to tray** hides it in the tray.
- Fix: the Key Inspector and the exported report now count chatter that gets through in the **Bounce rate**, the same as the **Ranking** tab. They counted only blocked chatter, so a key you had not set a debounce for showed 0.0%.
- Fix: scroll bars no longer cover content, and the mouse wheel keeps scrolling the page over the Live Chatter Tester.
- Fix: row numbers in the **Ranking** tab could skip ahead (for example from 5 to 44) for a key with a per-key debounce and no chatter left.

## [0.3.0]

- New: the Key Inspector's interval histogram now draws a dashed debounce threshold marker, dims bars above the threshold, and adds a **Clear history** button for resetting a single key's saved stats after swapping a switch.
- New: **Live Chatter Tester** now keeps up to 100 intervals with **All / Selected key / Blocked** filters, a **Clear** button, and clickable rows that jump straight to inspecting that key.
- New: compact **− / +** 1 ms stepper buttons beside both the Default debounce and Per-key debounce sliders.
- Change: **Settings** is now organized into clean section tabs (**General**, **Profiles**, **Overlay**, **Updates**, **Game Bypass**) with no scrolling needed, and clears stale footer messages on reopen.
- Change: the heatmap lilac corner now marks per-key overrides instead of lighting up every key when a profile default debounce is active; tooltips clearly label `(default)` vs. override values.
- Change: moved the dashboard update banner above the top metrics so available updates stay above the fold, unified all confirmation dialogs onto the dark WPF-UI theme, and wired left-click / double-click on the tray icon to open the window (with a live status header in the tray menu).
- Change: refined narrow-window truncation, Ranking tab copy/selection sync/rounded bars, reduced-motion startup timing, and idle highlight timer throttling.

## [0.2.1]

- Change: when an update is found in **Settings → Updates**, you can now install, cancel, view, or skip it directly inside Settings without closing the window first.

## [0.2.0]

- New: a per-profile **Default debounce** slider on the dashboard and under **Settings → Profiles** applies a baseline debounce to every key without a per-key override, with live status and Key Inspector hints.

## [0.1.7]

- Fix: release chatter right after a suppressed bounce (such as a key that chattered on press and stayed held past its debounce window) could pass through even when well below the key's debounce threshold.

## [0.1.6]

- New: a key flashes coral, on the heatmap and the desktop overlay, the moment its chatter is blocked.
- New: a colored state dot in the window and on the tray icon: green while filtering, amber while bypassed or waiting, grey while paused. The status line and tray tooltip also say how many keys have debounce, because a key at 0 ms is never filtered.
- New: a Ranking tab beside the heatmap lists keys by chatter, with what was blocked, what still gets through, and the suggested debounce. Sort by any column, and apply suggestions one at a time or all at once.
- New: the exported report includes each key's rank, repeats that get through, and suggested debounce.
- Fix: "Suspected chatter" was hidden on any key with a debounce above 10 ms. It now counts repeats within 20 ms that the key's current debounce does not block.
- Fix: Auto-Detect stopped at a value that covers most chatter. When three or more repeats get past an active debounce, it now suggests a value that covers them, up to 24 ms, and it no longer suggests more when nothing gets through.
- Change: the heatmap marks are larger. Blocked chatter is now a coral edge along the full height of the key.
- Fix: filtering could stay off in a window, while still showing "Active", when Windows reported the focus change early or not at all.

## [0.1.5]

- New: a "Suspected chatter" mark on keys where chatter gets through because their debounce is off or too low.
- Fix: a key that chatters as you press it and is then held no longer stays dropped. Ctrl, Shift and Alt come back when the debounce window ends, other keys after the Windows repeat delay.
- Fix: Auto-Detect no longer mistakes fast double taps for chatter. It now needs repeats within 10 ms of release, at a meaningful share of the key's presses.
- Change: the heatmap has seven press levels and brighter colors, so differences between keys stay visible when one key (usually Space) is used far more than the rest. The live press highlight is stronger too.

## [0.1.4]

- New: errors and crashes are recorded in `keyguard.log` next to your settings.
- New: update downloads show progress and can be cancelled.
- Change: the updater only accepts the installer with the exact versioned file name.

## [0.1.3]

- New: automatic update check against GitHub Releases, with a dashboard banner, one-click install for the installed copy (size and SHA-256 verified), skip, and Settings → Updates.
- New: short, reduced-motion-aware animations (key press decay, key inspector, update banner, Settings window, status changes). Windows "Animation effects" off turns them off.
- Fix: the Settings window failed to open because of a missing resource.
- Fix: a failed update check no longer reports "up to date".
