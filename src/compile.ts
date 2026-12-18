// Compile decimal ship parameters into a Rule the Waves III template (.tdf).
// This is the file-based path; the live
// reflection path lives in reflect.ts and shares resolveShip().

import { TdfDocument, parseDesign } from "./tdf.ts";
import { ARMOUR_SLOTS, ARMOUR_STEP_IN } from "./schema.ts";
import { resolveShip } from "./resolve.ts";
import type { ResolveInput, QuantLogEntry, CompileValues } from "./resolve.ts";
import type { AaResult } from "./aa.ts";

export interface CompileInput extends ResolveInput {
  baseFile: string;
  baseText: string;
}

export interface FieldChange { section: string; key: string; from: string | null; to: string }

export interface CompileResult {
  ok: boolean;
  errors: string[];
  warnings: string[];
  logs: QuantLogEntry[];
  changes: FieldChange[];
  fileName: string;
  tdf?: string;
  values?: CompileValues;
  aa: AaResult;
}

export function sanitizeFileBase(name: string): string {
  const cleaned = name.replace(/[^A-Za-z0-9 _.-]+/g, "_").replace(/^[ .]+|[ .]+$/g, "").slice(0, 48);
  return cleaned || "design";
}

export function compileDesign(input: CompileInput): CompileResult {
  const base = parseDesign(input.baseText);
  const baseGuns = base.get("Guns");
  const baseData = base.get("Data");
  const baseSecCount = Number(baseGuns?.get("SecNo") ?? 0) || 0;
  const baseTerCount = Number(baseGuns?.get("TerNo") ?? 0) || 0;

  const resolved = resolveShip(input, { secondaryCount: baseSecCount, tertiaryCount: baseTerCount });
  const warnings = [...resolved.warnings];
  const errors = [...resolved.errors];

  const rawClassName = typeof input.className === "string" ? input.className.trim() : "";
  const baseStem = input.baseFile.replace(/\.tdf$/i, "");
  const desiredName = rawClassName || baseStem + "-mod";
  const fileName = sanitizeFileBase(desiredName) + ".tdf";
  if (rawClassName && sanitizeFileBase(rawClassName) !== rawClassName) {
    warnings.push(`Class name "${rawClassName}" was adjusted to "${sanitizeFileBase(rawClassName)}" for the output file name (Name field keeps the original).`);
  }

  const baseLAA = Number(baseData?.get("LAA") ?? 0) || 0;
  const baseMAA = Number(baseData?.get("MAA") ?? 0) || 0;
  if ((input.aa?.length ?? 0) === 0 && !input.aaOverride && (baseLAA > 0 || baseMAA > 0)) {
    warnings.push(`Base design carries LAA=${baseLAA}, MAA=${baseMAA}; with no AA rows this template will set both to 0.`);
  }

  if (!resolved.ok || !resolved.values) {
    return { ok: false, errors, warnings, logs: resolved.logs, changes: [], fileName, aa: resolved.aa };
  }
  const values = resolved.values;
  const doc = new TdfDocument(input.baseText);
  const changes: FieldChange[] = [];
  const apply = (section: string, key: string, value: string | number): void => {
    const to = String(value);
    const from = doc.get(section, key) ?? null;
    if (from === to) return;
    doc.set(section, key, to);
    changes.push({ section, key, from, to });
  };

  if (rawClassName) apply("Data", "Name", rawClassName);
  apply("Data", "Speed", values.speed);
  apply("Data", "DesignSpeed", values.speed);
  for (const slot of ARMOUR_SLOTS) apply("Armor", slot.key, Math.round(values.armour[slot.key] / ARMOUR_STEP_IN));
  apply("Guns", "Main", values.guns.main);
  apply("Guns", "Secondary", values.guns.secondary);
  apply("Guns", "Tertiary", values.guns.tertiary);
  apply("Guns", "SecNo", values.guns.secondaryCount);
  apply("Guns", "TerNo", values.guns.tertiaryCount);
  apply("Data", "LAA", values.aa.LAA);
  apply("Data", "MAA", values.aa.MAA);

  const tdf = doc.toString();
  return { ok: true, errors: [], warnings, logs: resolved.logs, changes, fileName, tdf, values, aa: resolved.aa };
}
