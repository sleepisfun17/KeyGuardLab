# Motion plan

Status (Phase 1): implemented and covered by headless STA tests. Frame pacing and idle CPU in the running app still need a human check.

## Rules

- Only `Opacity` and `RenderTransform` animate, never Width, Height or `LayoutTransform`.
- Every run is finite (`HoldEnd`, then settled). No `RepeatBehavior.Forever`, no new timers.
- `SystemParameters.ClientAreaAnimation` is read on every run (`Motion.IsEnabled`). When off, everything snaps to its final state.
- Nothing runs on the keyboard hook thread or the hot path. The overlay window is untouched (its refresh was slowed on purpose in 2108db6).
- Code lives in `src/KeyGuard.App/Animation/`: `Motion` (tokens, one-shot helpers) and `Presence` (attached show/hide behavior with a generation counter).

## Placement

| Area | Primitive | Behavior |
| --- | --- | --- |
| Main window, first load | Stagger | First 3 panels fade and rise 8 px, 35 ms apart. Cold visible start only (not `--minimized`, not tray restore). |
| Heatmap key press | Asymmetric exit | Instant on, 160 ms opacity decay (`Presence`, `InstantEnter`). Uses the existing 32 ms highlight timer; no new work. |
| Key Inspector | Asymmetric exit | 200 ms in (16 px slide + fade), 130 ms out. Visibility held until the exit ends. |
| Profile / range / layout change | Cross-fade | Heatmap panel dips to 0.5 and recovers in 160 ms. |
| Update banner | Asymmetric exit | 200 ms in, 130 ms out, 6 px slide. Install button text becomes "Installing…". |
| Check for updates | Morph-lite | Button reads "Checking…" and stays busy at least 400 ms. |
| Settings window | Entrance | Content rises 8 px and fades in. Closing stays instant. |
| Capture status, toggle button, bypass badge | Morph | 120 ms dip-and-recover when the text changes. |
| Key buttons | Pressed state | Static `IsPressed` dimming. |

## Not animated

- Hook thread, `ChatterFilterEngine`, `KeyboardActivity`.
- Overlay window (no storyboards, timers or extra redraws).
- Live Chatter Tester feed, live heatmap fills and counts, Key Inspector values, histogram, debounce slider.
- Tray icon and menu, native `MessageBox`, window placement/restore logic.
- Rolling numbers and a sliding layout-picker pill were considered and dropped.

## Human runtime checks

- Idle CPU stays near zero with the window open and no typing.
- Fast typing with highlights on stays smooth; the overlay is unchanged.
- Windows "Animation effects" off: everything snaps.
- Inspector open and close, update banner (needs a newer release), Settings open.
