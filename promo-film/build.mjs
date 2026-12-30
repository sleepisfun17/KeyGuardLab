// Cuts the recorded scenes and renders a video. Usage: node build.mjs <short | tour> [--draft] [--ja] [--sound=thock | click | linear]
import { execFile, spawnSync } from "node:child_process";
import { cpSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { promisify } from "node:util";
import { japanese, newRun, product, promo } from "./app.mjs";

const draft = process.argv.includes("--draft");
const FPS = 30;
const OUTRO = 3.6;
/** How long a scene stays under the next one while that slides in. */
const TAIL = 0.4;

/**
 * from, to: seconds of the film. speed: how much faster it plays. hold: extra seconds on the last picture.
 * camera: [seconds of the film, zoom, x, y]. x and y are places on the filmed screen.
 */
const short = [
  { id: "doubles", heading: "Typing doublee<br>letters?", detail: "One press, two letters. That is key chatter.", camera: [[0, 1, 450, 432]] },
  { id: "heatmap", heading: "It's the switch,<br>not you.", detail: "KeyGuard Lab marks the keys that chatter.", camera: [[0, 1, 450, 432], [1.3, 2.3, 300, 500]] },
  { id: "bounce", heading: "See the bounce.", detail: "Repeats within 10 ms: too fast for any finger.", camera: [[0, 1, 450, 432], [0.7, 2.3, 703, 533]] },
  { id: "fix", heading: "One click<br>to fix it.", detail: "It suggests how long to ignore the repeats.", camera: [[0, 2.3, 703, 533]] },
  { id: "clean", heading: "Same key.<br>No doubles.", detail: "The bounces are blocked. Your typing is not.", camera: [[0, 1, 450, 432]] },
  { id: "ranking", heading: "Find the next one.", detail: "Keys that chatter, worst first.", camera: [[0, 1.05, 449, 432], [0.7, 1.85, 290, 440], [2.4, 1.85, 640, 440]] },
];
const tour = [
  { id: "tour-doubles", heading: "Typing doublee letters?", detail: "One press, two letters. That is key chatter.", camera: [[0, 1, 680, 423]] },
  { id: "tour-heatmap", heading: "It's the<br>switch,<br>not you.", detail: "KeyGuard Lab marks the keys that chatter.", camera: [[0, 1, 680, 423], [1.4, 2, 480, 500]] },
  { id: "tour-bounce", heading: "See the bounce.", detail: "Repeats within 10 ms: too fast for any finger.", camera: [[0, 1, 680, 423], [0.8, 2.1, 1036, 540]] },
  { id: "tour-fix", heading: "One click<br>to fix it.", detail: "It suggests how long to ignore the repeats.", camera: [[0, 2.1, 1036, 540]] },
  { id: "tour-clean", heading: "Same key.<br>No doubles.", detail: "The bounces are blocked. Your typing is not.", camera: [[0, 1, 680, 423]] },
  { id: "tour-ranking", heading: "Find the<br>next one.", detail: "Keys that chatter, worst first.", camera: [[0, 1, 680, 423], [0.8, 1.55, 450, 480]] },
  { id: "tour-all", heading: "Or fix<br>them all.", detail: "You see every change before it is made.", camera: [[0, 1.25, 816, 450], [2.2, 1.9, 700, 440], [4.9, 1.55, 450, 480]] },
  { id: "tour-game", heading: "Off while<br>you game.", detail: "The filter steps aside for the games you list.", camera: [[0, 1.5, 462, 285]] },
  { id: "tour-overlay", heading: "Keys on screen.", detail: "An overlay for streams and recordings.", camera: [[0, 1, 680, 423]] },
  { id: "tour-local", heading: "Stays on<br>your PC.", detail: "Counts and timings, not what you type.", camera: [[0, 1, 680, 423], [0.9, 1.5, 680, 425]] },
];

/** The same scenes in Japanese: [heading, line below it]. A tour heading fits about 8 letters on a line. */
const translated = {
  doubles: ["文字がが<br>二重に？", "1回押しただけで2文字。それがチャタリングです。"],
  heatmap: ["原因は指ではなく、<br>スイッチ。", "チャタリングするキーに印が付きます。"],
  bounce: ["チャタリングが<br>見える。", "10 ms以内の再入力。指では出せない速さです。"],
  fix: ["ワンクリックで<br>修正。", "再入力を無視する時間を、アプリが提案します。"],
  clean: ["同じキーでも、<br>二重にならない。", "止めるのは誤入力だけ。普段の入力はそのまま。"],
  ranking: ["次に直すキーも<br>わかる。", "チャタリングの多い順に表示。"],
  "tour-heatmap": ["原因は<br>指ではなく、<br>スイッチ。", "チャタリングするキーに印が付きます。"],
  "tour-all": ["まとめて<br>修正もできる。", "変更内容は、適用前にすべて確認できます。"],
  "tour-game": ["ゲーム中は<br>自動でオフ。", "登録したゲームの間は、フィルタが休みます。"],
  "tour-overlay": ["押したキーを<br>画面に表示。", "配信や録画に使えるオーバーレイ。"],
  "tour-local": ["データは<br>PCの中だけ。", "記録するのは回数と間隔。入力した文章は残しません。"],
};
if (japanese) for (const scene of [...short, ...tour]) [scene.heading, scene.detail] = translated[scene.id] ?? translated[scene.id.replace("tour-", "")];

/** frames: the size of the screen in the video. */
const formats = {
  short: { scenes: short, size: [1080, 1920], frames: { desktop: { width: 1000, height: 960 } }, leave: {}, arrive: {} },
  tour: { scenes: tour, size: [1920, 1080], frames: { desktop: { width: 1360, height: 846 } }, leave: {}, arrive: {} },
};
const name = process.argv[2] ?? "";
if (!Object.hasOwn(formats, name)) throw new Error(`Choose what to build: ${Object.keys(formats).join(" or ")}.`);
const { scenes, size: fullSize, frames, leave, arrive } = formats[name];

const run = newRun();
const folder = join(run, name);
cpSync(join(promo, "video"), folder, { recursive: true });
mkdirSync(join(folder, "assets"), { recursive: true });
cpSync(join(promo, "node_modules/gsap/dist/gsap.min.js"), join(folder, "assets/gsap.min.js"));

const frame = (seconds) => Math.round(seconds * FPS) / FPS;
let clock = 0;
const plan = scenes.map((scene) => {
  const { from = 0, speed = 1, hold = 0 } = scene;
  const info = JSON.parse(readFileSync(join(promo, "clips", `${scene.id}.json`), "utf8"));
  const to = Math.min(scene.to ?? info.length, info.length);
  const start = clock;
  clock = frame(start + (to - from) / speed + hold);
  return {
    ...scene, from, to, speed, start, end: clock, kind: "desktop", size: [info.width, info.height], pointer: info.pointer,
    moves: info.moves.filter(({ t }) => t >= from && t < to).map(({ t, length, x, y }) => ({ t: (t - from) / speed, length: length / speed, x, y })),
    cues: info.cues.filter(({ t }) => t >= from && t <= to).map(({ t, name }) => ({ t: (t - from) / speed, name })),
    camera: scene.camera.map(([t, ...rest]) => [(t - from) / speed, ...rest]),
    taps: info.taps.filter(({ t }) => t >= from && t <= to).map(({ t, x, y }) => ({ t: (t - from) / speed, x, y })),
  };
});
const outro = clock;
const total = frame(outro + OUTRO);

await Promise.all(plan.map(({ id, from, to, speed, start, end }) => promisify(execFile)("ffmpeg", ["-v", "error", "-y", "-ss", String(from), "-t", String(to - from), "-i", join(promo, "clips", `${id}.mp4`),
  "-vf", `setpts=(PTS-STARTPTS)/${speed},fps=${FPS},tpad=stop_mode=clone:stop_duration=6`, "-t", (end - start + TAIL).toFixed(3),
  "-an", "-c:v", "libx264", "-crf", "12", "-g", String(FPS), "-pix_fmt", "yuv420p", join(folder, "assets", `${id}.mp4`)])));

const time = (seconds) => seconds.toFixed(4);
const shot = ({ id, kind, size, pointer, taps, start, end }, index) => {
  const pixel = frames[kind].width / size[0];
  return `<div class="shot" id="shot-${id}"><div class="camera" style="width:${frames[kind].width}px;height:${size[1] * pixel}px">
  <video id="video-${id}" class="clip" src="assets/${id}.mp4" data-start="${time(start)}" data-duration="${time(end - start + TAIL)}" data-track-index="${1 + (index % 2)}" muted playsinline></video>
  ${taps.map(({ x, y }) => `<span class="tap" style="left:${(x * pixel).toFixed(1)}px;top:${(y * pixel).toFixed(1)}px"></span>`).join("")}
  ${pointer ? '<svg class="pointer" viewBox="0 0 24 24"><path d="M5 2.5v16.2l4.3-4 2.7 6.3 3-1.3-2.7-6.1h5.9z" /></svg>' : ""}</div></div>`;
};
const shots = (kind) => plan.map((scene, index) => (scene.kind === kind ? shot(scene, index) : "")).join("\n");
const captions = plan.map(({ id, heading, detail, start, end }) => `<section id="caption-${id}" class="clip caption" data-start="${time(start)}" data-duration="${time(end - start)}" data-track-index="3"><span class="heading">${heading}</span><span class="detail">${detail}</span></section>`);
/** Length and volume of each sound in video/assets/<product.sound>. */
const mixer = { tap: [0.12, 0.12], key: [0.12, 0.1], bounce: [0.1, 0.1], block: [0.12, 0.13], page: [0.4, 0.07], end: [1.4, 0.15] };
const sounds = [
  ...plan.slice(1).map(({ start }) => ["page", start]),
  ...plan.flatMap(({ start, taps }) => taps.map(({ t }) => ["tap", start + t])),
  ...plan.flatMap(({ start, cues }) => cues.map(({ t, name }) => [name, start + t])),
  ["end", outro],
].map(([sound, start], index) => `<audio id="sound-${index}" class="clip" src="assets/${product.sound}/${sound}.wav" data-start="${time(start)}" data-duration="${mixer[sound][0]}" data-volume="${mixer[sound][1]}" data-track-index="${{ page: 5, end: 5, tap: 6 }[sound] ?? 7 + (index % 5)}"></audio>`);

const [width, height] = draft ? fullSize.map((side) => side / 2) : fullSize;
const data = JSON.stringify({ outro, frames, leave, arrive, scenes: plan.map(({ id, start, end, kind, size, pointer, camera, moves, taps }) => ({ id, start, end, kind, size, pointer, camera, moves, taps })) });
writeFileSync(join(folder, "index.html"), `<!doctype html>
<html lang="${japanese ? "ja" : "en"}">
<head><meta charset="utf-8"><title>${product.name}</title><link rel="stylesheet" href="style.css">${draft ? "<style>:root { --canvas-scale: .5; } main#film { width: ${width}px; height: ${height}px; }</style>" : ""}</head>
<body>
<main id="film" class="${name}" data-composition-id="${product.id}-${name}" data-start="0" data-duration="${time(total)}" data-width="${width}" data-height="${height}" data-fps="${FPS}" data-plan='${data}'>
<div class="canvas">
<div class="steps" aria-hidden="true">${plan.map(() => "<i><b></b></i>").join("")}</div>
${captions.join("\n")}
<div class="desktop"><div class="screen">
${shots("desktop")}
</div></div>
<section id="outro" class="clip outro" data-start="${time(outro)}" data-duration="${time(OUTRO)}" data-track-index="4">
<img src="assets/${product.icon}" alt=""><div class="name">${product.name}</div>
<div class="line">${product.line}</div>
<div class="more">${product.more}<br><b>${product.link}</b></div>
</section>
${sounds.join("\n")}
</div>
</main>
<script src="assets/gsap.min.js"></script><script src="timeline.js"></script>
</body>
</html>
`);

mkdirSync(join(promo, "out"), { recursive: true });
const file = join(promo, "out", `${product.id}-${name}${japanese ? "-ja" : ""}${process.argv.some((word) => word.startsWith("--sound=")) ? `-${product.sound}` : ""}${draft ? "-draft" : ""}.mp4`);
console.log(`${total.toFixed(1)} seconds: ${plan.map(({ id, start }) => `${id} ${start.toFixed(1)}`).join(", ")}, outro ${outro.toFixed(1)}`);
// Fast capture is off because it leaves single empty frames where a scene should be.
const { status } = spawnSync(process.execPath, [join(promo, "node_modules/hyperframes/bin/hyperframes.mjs"), "render", folder, "-o", file, "--fps", String(FPS),
  "--quality", draft ? "draft" : "delivery", "--video-frame-format", "png", "--experimental-fast-capture=false", "--quiet"], { stdio: "inherit", env: { ...process.env, HYPERFRAMES_NO_TELEMETRY: "1" } });
if (status) process.exit(status);
console.log(file);
