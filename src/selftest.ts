// Self-test for the RTW3 Shipyard core. Run with: npm test
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { quantiseValue } from "./quantise.ts";
import { compileAa, aaBand } from "./aa.ts";
import { compileDesign } from "./compile.ts";
import { parseDesign, TdfDocument } from "./tdf.ts";

const GAME = join(import.meta.dirname, "..", "..", "Rule The Waves III");
let passed = 0;
function check(name: string, fn: () => void) {
  try { fn(); passed++; } catch (err) {
    process.stderr.write("FAIL " + name + "\n" + String((err as Error).stack ?? err) + "\n");
    process.exitCode = 1;
  }
}

check("quantiser: speed 27.5 -> 28", () => {
  const q = quantiseValue(27.5, { step: 1, min: 0, max: 40 }, "nearest");
  assert.equal(q.realised, 28); assert.equal(q.delta, 0.5); assert.equal(q.clamped, false);
});

check("quantiser: armour 1.37 -> 1.5 (+0.13)", () => {
  const q = quantiseValue(1.37, { step: 0.5, min: 0, max: 20 }, "nearest");
  assert.equal(q.realised, 1.5); assert.equal(q.delta, 0.13);
});

check("quantiser: calibre 4.7 -> 5", () => {
  const q = quantiseValue(4.7, { step: 1, min: 2, max: 20 }, "nearest");
  assert.equal(q.realised, 5);
});

check("quantiser: up / down / clamp", () => {
  assert.equal(quantiseValue(27.1, { step: 1, min: 0, max: 40 }, "up").realised, 28);
  assert.equal(quantiseValue(27.9, { step: 1, min: 0, max: 40 }, "down").realised, 27);
  const c = quantiseValue(41, { step: 1, min: 0, max: 40 }, "nearest");
  assert.equal(c.realised, 40); assert.equal(c.clamped, true);
});

check("AA: Yamato-style light battery + medium battery", () => {
  const r = compileAa([
    { mm: 25, groups: [{ mounts: 52, barrels: 3 }, { mounts: 6, barrels: 1 }] },
    { mm: 13, groups: [{ mounts: 2, barrels: 2 }] },
    { mm: 40, groups: [{ mounts: 12, barrels: 2 }] },
    { mm: 28, groups: [{ mounts: 4, barrels: 1 }] },
  ]);
  assert.equal(r.ok, true);
  assert.equal(r.LAA, 162 + 4);
  assert.equal(r.MAA, 24 + 4);
});

check("AA: band split at 26 / 27 mm", () => {
  assert.equal(aaBand(12), "light"); assert.equal(aaBand(26), "light");
  assert.equal(aaBand(27), "medium"); assert.equal(aaBand(40), "medium");
  assert.equal(aaBand(11), null); assert.equal(aaBand(41), null);
  assert.equal(aaBand(25.5), null);
});

check("AA: duplicate calibre is refused", () => {
  const r = compileAa([
    { mm: 25, groups: [{ mounts: 1, barrels: 1 }] },
    { mm: 25, groups: [{ mounts: 2, barrels: 1 }] },
  ]);
  assert.equal(r.ok, false);
  assert.match(r.errors.join(" "), /already declared/);
});

check("AA: 127 mm is outside the contract", () => {
  const r = compileAa([{ mm: 127, groups: [{ mounts: 12, barrels: 2 }] }]);
  assert.equal(r.ok, false);
  assert.match(r.errors.join(" "), /Secondary or Tertiary/);
});

check("AA: 1000-barrel spinner limit is enforced", () => {
  const r = compileAa([{ mm: 20, groups: [{ mounts: 251, barrels: 4 }] }]);
  assert.equal(r.ok, false);
  assert.match(r.errors.join(" "), /1000/);
});

check("TDF: patch B3A0 and round-trip", () => {
  const raw = readFileSync(join(GAME, "Data", "IDes", "B3A0.tdf"), "latin1");
  const res = compileDesign({
    baseFile: "B3A0.tdf", baseText: raw, mode: "nearest", className: "Test Ship",
    speed: 27.5,
    armour: { B: 13.37, BE: 4, BU: 3, D: 2.5, DE: 1, CT: 12.5, T: 12.5, TT: 3, SEC: 6 },
    guns: { main: 14.7, secondary: 4.7, tertiary: 3, secondaryCount: 14, tertiaryCount: 8 },
    aa: [
      { mm: 25, groups: [{ mounts: 52, barrels: 3 }, { mounts: 6, barrels: 1 }] },
      { mm: 40, groups: [{ mounts: 10, barrels: 2 }] },
    ],
  });
  assert.equal(res.ok, true, res.errors.join(" | "));
  const s = parseDesign(res.tdf!);
  assert.equal(s.get("Data")?.get("Name"), "Test Ship");
  assert.equal(s.get("Data")?.get("Speed"), "28");
  assert.equal(s.get("Data")?.get("DesignSpeed"), "28");
  assert.equal(s.get("Data")?.get("LAA"), "162");
  assert.equal(s.get("Data")?.get("MAA"), "20");
  assert.equal(s.get("Armor")?.get("B"), "27");
  assert.equal(s.get("Guns")?.get("Main"), "15");
  assert.equal(s.get("Guns")?.get("Secondary"), "5");
  assert.equal(s.get("Guns")?.get("SecNo"), "14");
  assert.equal(s.get("Guns")?.get("TerNo"), "8");
  assert.equal(res.fileName, "Test Ship.tdf");
  assert.ok(res.changes.some((c) => c.key === "B" && c.from === "25" && c.to === "27"));
  // untouched hull data survives
  assert.equal(s.get("Data")?.get("Displacement"), "29000");
  assert.equal(s.get("Turret0")?.get("Guns"), "3");
  // CRLF preserved
  assert.ok(res.tdf!.includes("\r\n"));
});

check("TDF: decimal precision and range validation", () => {
  const raw = readFileSync(join(GAME, "Data", "IDes", "B3A0.tdf"), "latin1");
  const bad = compileDesign({
    baseFile: "B3A0.tdf", baseText: raw, speed: 27.55,
    armour: { B: 13.375, BE: 4, BU: 3, D: 2.5, DE: 1, CT: 12.5, T: 12.5, TT: 3, SEC: 6 },
    guns: { main: 14.7, secondary: 4.7, tertiary: 3, secondaryCount: 14, tertiaryCount: 8 }, aa: [],
  });
  assert.equal(bad.ok, false);
  assert.match(bad.errors.join(" "), /at most 1 decimal/);
  assert.match(bad.errors.join(" "), /at most 2 decimal/);
});

check("TDF document: preserves BOM and CRLF", () => {
  const d = new TdfDocument("\uFEFF[Data]\r\nSpeed=18\r\n");
  d.set("Data", "Speed", 21);
  assert.equal(d.toString(), "\uFEFF[Data]\r\nSpeed=21\r\n");
});

if (!process.exitCode) process.stdout.write(`all ${passed} checks passed\n`);
