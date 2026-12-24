# Changelog

Release notes come from the section that matches the version being tagged.

## [Unreleased]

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
