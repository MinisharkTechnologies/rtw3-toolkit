// Resolve decimal ship parameters into the integer/step values Rule the Waves III stores.
// Shared by the live reflection path and the .tdf template compiler.

import { ARMOUR_SLOTS, ARMOUR_STEP_IN, SPEED_BOUNDS, GUN_CALIBRES, GUN_COUNT_BOUNDS } from "./schema.ts";
import { quantiseValue, hasAtMostDecimals } from "./quantise.ts";
import type { QuantMode, QuantResult } from "./quantise.ts";
import { compileAa } from "./aa.ts";
import type { AaCalibreInput, AaResult } from "./aa.ts";

export interface GunsInput {
  main: number | null;
  secondary: number | null;
  tertiary: number | null;
  secondaryCount?: number | null;
  tertiaryCount?: number | null;
}

export interface ResolveInput {
  mode?: QuantMode;
  className?: string;
  speed: number | null;
  armour: Record<string, number | null>;
  guns: GunsInput;
  aa: AaCalibreInput[];
  /** When provided, LAA/MAA are taken from here instead of compiling aa rows. */
  aaOverride?: { light: number; medium: number } | null;
}

export interface QuantLogEntry {
  key: string;
  label: string;
  requested: number;
  realised: number;
  unit: string;
  delta: number;
  clamped: boolean;
}

export interface CompileValues {
  speed: number;
  armour: Record<string, number>;
  guns: { main: number; secondary: number; tertiary: number; secondaryCount: number; tertiaryCount: number };
  aa: { LAA: number; MAA: number };
}

export interface ResolveResult {
  ok: boolean;
  errors: string[];
  warnings: string[];
  logs: QuantLogEntry[];
  aa: AaResult;
  values: CompileValues | null;
}

export interface CountDefaults { secondaryCount?: number; tertiaryCount?: number }

function asNumber(raw: unknown): number | null {
  if (raw === null || raw === undefined || raw === "" || typeof raw === "boolean") return null;
  const n = typeof raw === "number" ? raw : Number(raw);
  return Number.isFinite(n) ? n : null;
}

export function resolveShip(input: ResolveInput, defaults: CountDefaults = {}): ResolveResult {
  const mode: QuantMode = input.mode === "up" || input.mode === "down" ? input.mode : "nearest";
  const errors: string[] = [];
  const warnings: string[] = [];
  const logs: QuantLogEntry[] = [];

  // ---- Speed -------------------------------------------------------------
  let speedOut: QuantResult | null = null;
  const speedIn = asNumber(input.speed);
  if (speedIn === null) {
    errors.push("Speed: enter a number of knots (decimals allowed, 1 decimal place max).");
  } else if (!hasAtMostDecimals(speedIn, SPEED_BOUNDS.decimals)) {
    errors.push(`Speed: accepts at most ${SPEED_BOUNDS.decimals} decimal place (got ${speedIn}).`);
  } else {
    speedOut = quantiseValue(speedIn, SPEED_BOUNDS, mode);
    logs.push({ key: "Speed", label: "Speed", requested: speedIn, realised: speedOut.realised, unit: "kn", delta: speedOut.delta, clamped: speedOut.clamped });
    if (speedOut.clamped) warnings.push(`Speed ${speedIn} kn is outside the game's 0–40 kn range; clamped to ${speedOut.realised} kn.`);
  }

  // ---- Armour ------------------------------------------------------------
  const armourIn = (input.armour ?? {}) as Record<string, unknown>;
  const armourOut: Record<string, { q: QuantResult; stored: number }> = {};
  for (const slot of ARMOUR_SLOTS) {
    const raw = asNumber(armourIn[slot.key]);
    if (raw === null) {
      errors.push(`${slot.label}: enter an armour thickness in inches.`);
      continue;
    }
    if (!hasAtMostDecimals(raw, 2)) {
      errors.push(`${slot.label}: armour accepts at most 2 decimal places (got ${raw}).`);
      continue;
    }
    const q = quantiseValue(raw, { step: ARMOUR_STEP_IN, min: 0, max: slot.max }, mode);
    logs.push({ key: slot.key, label: slot.label, requested: raw, realised: q.realised, unit: "in", delta: q.delta, clamped: q.clamped });
    if (q.clamped) warnings.push(`${slot.label}: ${raw} in is outside the game's 0–${slot.max} in range; clamped to ${q.realised} in.`);
    armourOut[slot.key] = { q, stored: Math.round(q.realised / ARMOUR_STEP_IN) };
  }

  // ---- Gun calibres ------------------------------------------------------
  const gunsIn = (input.guns ?? {}) as unknown as Record<string, unknown>;
  const calibreOut: Record<string, { q: QuantResult; stored: number }> = {};
  for (const def of GUN_CALIBRES) {
    const raw = asNumber(gunsIn[def.key]);
    if (raw === null) {
      errors.push(`${def.label}: enter a calibre in inches.`);
      continue;
    }
    if (!hasAtMostDecimals(raw, def.decimals)) {
      errors.push(`${def.label}: accepts at most ${def.decimals} decimal place (got ${raw}).`);
      continue;
    }
    const q = quantiseValue(raw, { step: 1, min: def.min, max: def.max }, mode);
    logs.push({ key: def.key, label: def.label, requested: raw, realised: q.realised, unit: "in", delta: q.delta, clamped: q.clamped });
    if (q.clamped) warnings.push(`${def.label}: ${raw} in is outside the game's ${def.min}–${def.max} in range; clamped to ${q.realised} in.`);
    calibreOut[def.key] = { q, stored: Math.round(q.realised) };
  }

  // ---- Battery counts ----------------------------------------------------
  const countOut: Record<string, number> = {};
  for (const key of ["secondary", "tertiary"]) {
    const def = GUN_COUNT_BOUNDS[key];
    const rawField = key === "secondary" ? gunsIn.secondaryCount : gunsIn.tertiaryCount;
    if (rawField === undefined || rawField === null) {
      const dflt = key === "secondary" ? defaults.secondaryCount : defaults.tertiaryCount;
      if (dflt === undefined) {
        errors.push(`${def.label}: enter a whole number of guns.`);
      } else {
        countOut[key] = dflt;
      }
      continue;
    }
    const raw = asNumber(rawField);
    if (raw === null) {
      errors.push(`${def.label}: enter a whole number of guns.`);
      continue;
    }
    if (!Number.isInteger(raw)) {
      errors.push(`${def.label}: must be a whole number of guns (got ${raw}).`);
      continue;
    }
    const clamped = raw < def.min || raw > def.max;
    const v = Math.min(def.max, Math.max(def.min, raw));
    if (clamped) warnings.push(`${def.label}: ${raw} is outside the game's ${def.min}–${def.max} range; clamped to ${v}.`);
    logs.push({ key: key + "Count", label: def.label, requested: raw, realised: v, unit: "guns", delta: v - raw, clamped });
    countOut[key] = v;
  }

  // ---- AA battery --------------------------------------------------------
  let aa: AaResult;
  const override = input.aaOverride;
  if (override) {
    const L = Math.max(0, Math.min(1000, Math.round(override.light)));
    const M = Math.max(0, Math.min(1000, Math.round(override.medium)));
    aa = {
      ok: true, errors: [], entries: [], lightBarrels: L, mediumBarrels: M, LAA: L, MAA: M,
    };
  } else {
    aa = compileAa(input.aa ?? []);
    for (const e of aa.errors) errors.push(e);
  }
  if (aa.ok) {
    logs.push({ key: "LAA", label: override ? "Light AA (kept)" : "Light AA (12–26 mm)", requested: aa.lightBarrels, realised: aa.LAA, unit: "barrels", delta: 0, clamped: false });
    logs.push({ key: "MAA", label: override ? "Medium AA (kept)" : "Medium AA (27–40 mm)", requested: aa.mediumBarrels, realised: aa.MAA, unit: "barrels", delta: 0, clamped: false });
  }

  if (errors.length > 0) {
    return { ok: false, errors, warnings, logs, aa, values: null };
  }

  const values: CompileValues = {
    speed: speedOut ? speedOut.realised : 0,
    armour: Object.fromEntries(ARMOUR_SLOTS.map((s) => [s.key, armourOut[s.key].q.realised])),
    guns: {
      main: calibreOut.main.stored,
      secondary: calibreOut.secondary.stored,
      tertiary: calibreOut.tertiary.stored,
      secondaryCount: countOut.secondary,
      tertiaryCount: countOut.tertiary,
    },
    aa: { LAA: aa.LAA, MAA: aa.MAA },
  };
  return { ok: true, errors, warnings, logs, aa, values };
}

// ---- JSON export -----------------------------------------------------------

const ARMOUR_EXPORT_KEYS: Record<string, string> = {
  B: "belt", BE: "belt_extended", BU: "upper_belt", D: "deck", DE: "deck_extended",
  CT: "conning_tower", T: "turrets", TT: "turret_top", SEC: "secondary_guns",
};

export function buildExportJson(values: CompileValues, className?: string): string {
  const armourNames: Record<string, number> = {};
  const armourTdf: Record<string, number> = {};
  for (const slot of ARMOUR_SLOTS) {
    armourNames[ARMOUR_EXPORT_KEYS[slot.key]] = values.armour[slot.key];
    armourTdf[slot.key] = Math.round(values.armour[slot.key] / ARMOUR_STEP_IN);
  }
  const data: Record<string, string | number> = {
    Speed: values.speed,
    DesignSpeed: values.speed,
    LAA: values.aa.LAA,
    MAA: values.aa.MAA,
  };
  const name = (className ?? "").trim();
  if (name) data.Name = name;
  const out = {
    designer: {
      class_name: name || null,
      speed_kn: values.speed,
      armour_in: armourNames,
      guns: {
        main_calibre_in: values.guns.main,
        secondary_calibre_in: values.guns.secondary,
        tertiary_calibre_in: values.guns.tertiary,
        secondary_count: values.guns.secondaryCount,
        tertiary_count: values.guns.tertiaryCount,
      },
      aa: {
        light_barrels_LAA: values.aa.LAA,
        medium_barrels_MAA: values.aa.MAA,
      },
    },
    tdf_storage: {
      Data: data,
      Armor: armourTdf,
      Guns: {
        Main: values.guns.main,
        Secondary: values.guns.secondary,
        Tertiary: values.guns.tertiary,
        SecNo: values.guns.secondaryCount,
        TerNo: values.guns.tertiaryCount,
      },
    },
  };
  return JSON.stringify(out, null, 2);
}
