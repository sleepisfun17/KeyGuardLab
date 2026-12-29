// Makes KeyGuard Lab's own sounds, soft key presses, from sine waves and filtered noise: three sets to choose from. Usage: node sounds.mjs
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { promo } from "./app.mjs";

const RATE = 44_100;
const PEAK = 0.9;
/** The last part fades out, so no sound ends in a click. */
const FADE = 0.012;

let seed = 7;
const noise = () => {
  seed = (seed * 1_664_525 + 1_013_904_223) % 4_294_967_296;
  return seed / 2_147_483_648 - 1;
};
/** Noise through a band-pass filter. `hz` and `level` get how far along the sound is (0 to 1) and the seconds so far. */
function rustle(seconds, hz, width, level) {
  let low = 0, band = 0;
  return Float32Array.from({ length: Math.round(RATE * seconds) }, (_, i) => {
    const t = i / RATE;
    const f = 2 * Math.sin((Math.PI * hz(t / seconds)) / RATE);
    band += f * (noise() - low - band / width);
    low += f * band;
    return band * level(t / seconds, t);
  });
}
const swell = (part) => Math.sin(Math.PI * part ** 0.6) ** 2;
const tap = (length) => (_, t) => Math.exp(-t / length);
/** parts: [seconds from the start, volume, sound][] */
function mix(seconds, parts) {
  const out = new Float32Array(Math.round(RATE * seconds));
  for (const [at, volume, sound] of parts) sound.forEach((value, i) => { const k = Math.round(at * RATE) + i; if (k < out.length) out[k] += value * volume; });
  return out;
}
function save(name, sound) {
  const peak = sound.reduce((most, value) => Math.max(most, Math.abs(value)), 0);
  const data = Buffer.alloc(44 + sound.length * 2);
  data.write("RIFF", 0); data.writeUInt32LE(36 + sound.length * 2, 4); data.write("WAVEfmt ", 8);
  data.writeUInt32LE(16, 16); data.writeUInt16LE(1, 20); data.writeUInt16LE(1, 22);
  data.writeUInt32LE(RATE, 24); data.writeUInt32LE(RATE * 2, 28); data.writeUInt16LE(2, 32); data.writeUInt16LE(16, 34);
  data.write("data", 36); data.writeUInt32LE(sound.length * 2, 40);
  sound.forEach((value, i) => data.writeInt16LE(Math.round((value / peak) * PEAK * Math.min(1, (sound.length - 1 - i) / (FADE * RATE)) * 32_767), 44 + i * 2));
  mkdirSync(join(promo, "video/assets", name, ".."), { recursive: true });
  writeFileSync(join(promo, "video/assets", `${name}.wav`), data);
  console.log(`${name}: ${(sound.length / RATE).toFixed(2)}s`);
}

/** A tone that starts softly and rings out. `hz` gets the seconds so far; `ring` is how long it rings; `over` adds overtones. */
function tone(seconds, hz, ring, over = [], attack = 0.004) {
  let phase = 0;
  return Float32Array.from({ length: Math.round(RATE * seconds) }, (_, i) => {
    const t = i / RATE;
    phase += (2 * Math.PI * (typeof hz === "number" ? hz : hz(t))) / RATE;
    const wave = Math.sin(phase) + over.reduce((sum, [times, level]) => sum + level * Math.sin(phase * times) * Math.exp(-t * times / ring), 0);
    return wave * Math.min(1, t / attack, (seconds - t) / Math.min(0.12, seconds / 3)) * Math.exp(-t / ring);
  });
}

/** A note that drops from `times` its pitch in the first moments, like something soft being pressed. */
const press = (seconds, hz, times, drop, ring, over = [], attack = 0.004) => tone(seconds, (t) => hz * (1 + (times - 1) * Math.exp(-t / drop)), ring, over, attack);

/** A key: a short noise for the plastic, a low note for the case and, on the way back up, a fainter one. */
const key = ({ hz, ring, snap, snapHz, body = 1, up = 0.25 }) => mix(0.12, [
  [0, body, press(0.11, hz, 1.5, 0.006, ring, [[2.3, 0.18]], 0.001)],
  [0, snap, rustle(0.04, () => snapHz, 1.4, tap(0.005))],
  [0.058, up, rustle(0.03, () => snapHz * 1.3, 1.6, tap(0.004))],
]);
const sets = {
  // Deep and round, like a heavy board on a mat.
  thock: { key: { hz: 175, ring: 0.03, snap: 0.5, snapHz: 1300 }, block: 330, notes: [196, 294, 392] },
  // Crisp, with a clear click.
  click: { key: { hz: 420, ring: 0.012, snap: 1.1, snapHz: 3600, body: 0.5, up: 0.5 }, block: 620, notes: [392, 523, 784] },
  // Quiet and dry.
  linear: { key: { hz: 260, ring: 0.014, snap: 0.32, snapHz: 1900, up: 0.12 }, block: 440, notes: [262, 349, 523] },
};
for (const [name, set] of Object.entries(sets)) {
  save(`${name}/key`, key(set.key));
  // The second, unwanted press: thinner and a little higher.
  save(`${name}/bounce`, key({ ...set.key, hz: set.key.hz * 1.35, body: (set.key.body ?? 1) * 0.6 }).slice(0, RATE * 0.1));
  // A bounce that was stopped: a small muted "tk" with a falling note.
  save(`${name}/block`, mix(0.12, [[0, 1, press(0.12, set.block, 1.9, 0.01, 0.016, [], 0.002)]]));
  save(`${name}/tap`, key({ ...set.key, hz: set.key.hz * 1.8, up: 0.5 }));
  save(`${name}/page`, rustle(0.4, (part) => 500 + 900 * part, 1.1, swell));
  save(`${name}/end`, mix(1.4, [...set.notes.map((hz, i) => [i * 0.12, 0.7 + i * 0.1, press(1.4 - i * 0.12, hz, 1.2, 0.012, 0.16 + i * 0.08, [[2, 0.12]], 0.002)]), ...[0, 0.12, 0.24].map((at) => [at, 0.35, key(set.key)])]));
}
