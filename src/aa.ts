// AA battery compiler: many calibres, many mount types, one pair of game counters.
//
// Input rows are chosen by bore diameter in integer millimetres (12..40).
//   Light  = 12..26 mm  -> LAA
//   Medium = 27..40 mm  -> MAA
// Each calibre may appear only once; within that row you may declare several
// mount groups (e.g. Yamato 25 mm: 52 mounts x 3 barrels + 6 mounts x 1 barrel).
// Barrels are summed per band: the game does not model mounts, only gun counts.

import { AA_BOUNDS } from "./schema.ts";

export interface AaGroupInput { mounts: number; barrels: number }
export interface AaCalibreInput { mm: number; groups: AaGroupInput[] }

export type AaBand = "light" | "medium";

export interface AaEntryResult {
  mm: number;
  band: AaBand | null;
  barrels: number;
  mounts: number;
  groups: AaGroupInput[];
}

export interface AaResult {
  ok: boolean;
  errors: string[];
  entries: AaEntryResult[];
  lightBarrels: number;
  mediumBarrels: number;
  LAA: number;
  MAA: number;
}

export function aaBand(mm: number): AaBand | null {
  if (!Number.isInteger(mm)) return null;
  if (mm < AA_BOUNDS.minMm || mm > AA_BOUNDS.maxMm) return null;
  return mm <= AA_BOUNDS.lightMaxMm ? "light" : "medium";
}

export function aaBandLabel(mm: number): string {
  const band = aaBand(mm);
  if (band === "light") return "Light";
  if (band === "medium") return "Medium";
  if (mm > AA_BOUNDS.maxMm) return "over 40 mm — Secondary/Tertiary";
  if (mm < AA_BOUNDS.minMm) return "below 12 mm — out of contract";
  return "integer 12–40 mm only";
}

export function compileAa(input: unknown): AaResult {
  const errors: string[] = [];
  const entries: AaEntryResult[] = [];
  let light = 0;
  let medium = 0;
  const list: unknown[] = Array.isArray(input) ? input : [];
  const seen = new Map<number, number>();

  list.forEach((raw, idx) => {
    const rowNo = idx + 1;
    const row = (raw ?? {}) as Record<string, unknown>;
    const mm = Number(row.mm);
    const mmValid = Number.isInteger(mm) && mm >= AA_BOUNDS.minMm && mm <= AA_BOUNDS.maxMm;
    const band = mmValid ? aaBand(mm) : null;
    let rowOk = mmValid;

    if (!Number.isInteger(mm)) {
      errors.push(`AA row ${rowNo}: calibre must be a whole number of millimetres (got ${String(row.mm)}).`);
    } else if (mm > AA_BOUNDS.maxMm) {
      errors.push(`AA row ${rowNo}: ${mm} mm is above the AA battery's 12–40 mm contract — anything over 40 mm belongs in the Secondary or Tertiary battery.`);
    } else if (mm < AA_BOUNDS.minMm) {
      errors.push(`AA row ${rowNo}: ${mm} mm is below the AA battery's 12–40 mm contract (smaller than a .50 cal).`);
    }

    if (mmValid) {
      const prev = seen.get(mm);
      if (prev !== undefined) {
        rowOk = false;
        errors.push(`AA row ${rowNo}: calibre ${mm} mm is already declared in row ${prev}. One row per calibre — add another mount type to that row instead.`);
      } else {
        seen.set(mm, rowNo);
      }
    }

    const rawGroups: unknown[] = Array.isArray(row.groups) ? row.groups : [];
    const groups: AaGroupInput[] = [];
    let rowBarrels = 0;
    let rowMounts = 0;

    if (rawGroups.length === 0) {
      errors.push(`AA row ${rowNo}: declare at least one mount type (mounts × barrels per mount).`);
      rowOk = false;
    }

    rawGroups.forEach((gRaw, gi) => {
      const g = (gRaw ?? {}) as Record<string, unknown>;
      const mounts = Number(g.mounts);
      const barrels = Number(g.barrels);
      let gOk = true;
      if (!Number.isInteger(mounts) || mounts < 0 || mounts > AA_BOUNDS.maxMounts) {
        errors.push(`AA row ${rowNo}, mount type ${gi + 1}: mounts must be a whole number between 0 and ${AA_BOUNDS.maxMounts} (got ${String(g.mounts)}).`);
        gOk = false;
      }
      if (!Number.isInteger(barrels) || barrels < AA_BOUNDS.minBarrelsPerMount || barrels > AA_BOUNDS.maxBarrelsPerMount) {
        errors.push(`AA row ${rowNo}, mount type ${gi + 1}: barrels per mount must be a whole number between ${AA_BOUNDS.minBarrelsPerMount} and ${AA_BOUNDS.maxBarrelsPerMount} (got ${String(g.barrels)}).`);
        gOk = false;
      }
      if (!gOk) { rowOk = false; return; }
      groups.push({ mounts, barrels });
      rowMounts += mounts;
      rowBarrels += mounts * barrels;
    });

    if (band === "light") light += rowBarrels;
    else if (band === "medium") medium += rowBarrels;

    entries.push({ mm, band, barrels: rowBarrels, mounts: rowMounts, groups });
    void rowOk;
  });

  if (light > AA_BOUNDS.maxBarrels) {
    errors.push(`Light AA total is ${light} barrels, above the game's LAA spinner limit of ${AA_BOUNDS.maxBarrels}.`);
  }
  if (medium > AA_BOUNDS.maxBarrels) {
    errors.push(`Medium AA total is ${medium} barrels, above the game's MAA spinner limit of ${AA_BOUNDS.maxBarrels}.`);
  }

  return {
    ok: errors.length === 0,
    errors,
    entries,
    lightBarrels: light,
    mediumBarrels: medium,
    LAA: light,
    MAA: medium,
  };
}
