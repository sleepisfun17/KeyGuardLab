// What the videos say about KeyGuard Lab.
import { mkdirSync, mkdtempSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

export const promo = fileURLToPath(new URL("./", import.meta.url));
export const sound = process.argv.find((word) => word.startsWith("--sound="))?.slice(8) ?? "thock";
export const product = {
  id: "keyguardlab", name: "KeyGuard Lab", icon: "keyguard.png", sound, // one of the sets in sounds.mjs
  line: "Stops a worn keyboard<br>from typing double.", more: "Free and open source, for Windows.", link: "github.com/sleepisfun17/KeyGuardLab",
};
export function newRun() {
  mkdirSync(join(promo, ".work"), { recursive: true });
  return mkdtempSync(join(promo, ".work/run-"));
}
