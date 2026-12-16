# Changelog

Release notes come from the section that matches the version being tagged.

## [Unreleased]

## [0.1.4]

- New: errors and crashes are recorded in `keyguard.log` next to your settings.
- New: update downloads show progress and can be cancelled.
- Change: the updater only accepts the installer with the exact versioned file name.

## [0.1.3]

- New: automatic update check against GitHub Releases, with a dashboard banner, one-click install for the installed copy (size and SHA-256 verified), skip, and Settings → Updates.
- New: short, reduced-motion-aware animations (key press decay, key inspector, update banner, Settings window, status changes). Windows "Animation effects" off turns them off.
- Fix: the Settings window failed to open because of a missing resource.
- Fix: a failed update check no longer reports "up to date".
