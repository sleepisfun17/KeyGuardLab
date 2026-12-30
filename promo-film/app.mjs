// What the videos say about KeyGuard Lab.
import { mkdirSync, mkdtempSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

export const promo = fileURLToPath(new URL("./", import.meta.url));
export const sound = process.argv.find((word) => word.startsWith("--sound="))?.slice(8) ?? "thock";
/** With --ja the captions and the end card are Japanese. The app itself is only in English, so the scenes are the same. */
export const japanese = process.argv.includes("--ja");
export const product = {
  id: "keyguardlab", name: "KeyGuard Lab", icon: "keyguard.png", sound, // one of the sets in sounds.mjs
  line: "Stops a worn keyboard<br>from typing double.", more: "Free and open source, for Windows.", link: "github.com/sleepisfun17/KeyGuardLab",
};
if (japanese) Object.assign(product, { line: "古くなったキーボードの<br>二重入力を防ぐ。", more: "無料・オープンソース。<br>アプリの表示は英語です。" });
export function newRun() {
  mkdirSync(join(promo, ".work"), { recursive: true });
  return mkdtempSync(join(promo, ".work/run-"));
}
