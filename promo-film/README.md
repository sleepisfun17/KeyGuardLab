# KeyGuard Lab promo film

Makes two videos from the real app with made-up key presses: a vertical short (1080 × 1920, 32 s) and a wide tour (1920 × 1080, 57 s), each with English or Japanese captions.

KeyGuard Lab itself is never started. `film/` loads its window content off-screen and draws it one frame at a time. The keyboard hook stays off, no real key press is read, and the data lives in a temporary folder that is deleted afterwards.

## Make the videos

Needs the .NET SDK from `global.json`, Node.js 22+ and FFmpeg on PATH. From this folder in PowerShell:

```powershell
dotnet build film -c Release -o film/bin/out
$film = "film/bin/out/KeyGuard.Tests.exe"
"doubles","heatmap","bounce","fix","clean","ranking" | ForEach-Object { & $film clips --scale=2.5 $_ }
"doubles","heatmap","bounce","fix","clean","ranking","all","game","overlay","local" | ForEach-Object { & $film clips --scale=2 "tour-$_" }

npm ci
node build.mjs short --draft   # half size, to look at first
node build.mjs short
node build.mjs tour
node build.mjs tour --ja       # Japanese captions, also for the short
```

The videos land in `out/`. Render one at a time. For a quick look at one scene, film it with `--scale=1`.

`node sounds.mjs` makes three sets of sounds (`thock`, `click`, `linear`). `thock` is the chosen one; add `--sound=click` to the build for another.

## Make the screenshot

`& $film clips --scale=2 shot` draws the whole window with N selected and saves it as `clips/shot.png` (2920 × 1792). It is the picture in the main README (`docs/images/keyguard-dashboard.png`) and, made smaller, on the website.

## Files

| File | What it does |
| --- | --- |
| `film/Scenes.cs` | The scenes |
| `film/Lab.cs` | The off-screen app and its sample data |
| `film/Stage.cs` | The frame-by-frame clock, the desktop behind the app and the film itself |
| `app.mjs`, `build.mjs` | Texts, order, camera and render (HyperFrames and GSAP) |
| `sounds.mjs` | The sounds, made in code |
| `video/` | Look, motion and icon |

## Good to know

- **Never call `MainViewModel.InitializeAsync` here.** It turns on the keyboard hook, the update check and the startup repair.
- The film project is not in `KeyGuardLab.sln`, so CI does not build it. Its assembly is named `KeyGuard.Tests` because the app shares its internals only with that name.
- The typing scenes run through the real `ChatterFilterEngine` and stop with an error if it blocks anything else than expected.
- Drawn for the film: the title bar, the note, the game, the file list and the "Apply suggestions" box, which uses the app's own text.
- The app is English only, so the Japanese videos show the same scenes with other captions (the end card says so). They use Noto Sans JP, which comes with Windows 11.
- After a change, check the result for black frames, for flicker (compare each frame with the ones around it; sampled stills miss it) and for sound level (peak around -16 dB).
- `clips/`, `out/`, `.work/` and `node_modules/` stay out of git. The finished videos are on the website (`dist/video/keyguardlab-tour.mp4` and `keyguardlab-short.mp4`, with `-ja` for Japanese).
