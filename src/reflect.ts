// Node-side bridge to the PowerShell UIA helper (reflect.ps1).
// Reads the live Ship design screen and writes compiled values into its controls.

import { execFile } from "node:child_process";
import { promisify } from "node:util";
import { mkdtemp, writeFile, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { ARMOUR_SLOTS } from "./schema.ts";

const execFileAsync = promisify(execFile);
const SCRIPT = path.join(import.meta.dirname, "reflect.ps1");

export interface LiveDesign {
  className: string;
  speed: number;
  armour: Record<string, number>;
  guns: { main: number; secondary: number; tertiary: number; secondaryCount: number; tertiaryCount: number };
  aa: { light: number | null; medium: number | null };
}

export interface ReadDesignerResult {
  ok: boolean;
  connected?: boolean;
  error?: string;
  windowTitle?: string;
  hwnd?: number;
  aaAvailable?: boolean;
  values?: LiveDesign;
}

export interface ApplyPayload {
  className?: string;
  speed: number;
  armour: Record<string, number>;
  guns: { main: number; secondary: number; tertiary: number; secondaryCount: number; tertiaryCount: number };
  aa: { LAA: number; MAA: number };
}

export interface ApplyDesignerResult {
  ok: boolean;
  error?: string;
  aaAvailable?: boolean;
  readback?: LiveDesign;
}

export interface VerificationEntry { field: string; expected: string | number; actual: string | number | null; ok: boolean }

async function runHelper(args: string[]): Promise<any> {
  const { stdout } = await execFileAsync("powershell.exe", [
    "-NoProfile", "-ExecutionPolicy", "Bypass", "-STA", "-File", SCRIPT, ...args,
  ], { encoding: "utf8", timeout: 90000, windowsHide: true, maxBuffer: 1024 * 1024 });
  const lines = stdout.split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
  const last = lines[lines.length - 1] ?? "";
  try {
    return JSON.parse(last);
  } catch {
    return { ok: false, error: "PowerShell helper returned invalid JSON: " + last.slice(0, 200) };
  }
}

export async function readDesigner(): Promise<ReadDesignerResult> {
  try {
    const res = await runHelper(["-Mode", "read"]);
    return res as ReadDesignerResult;
  } catch (err) {
    return { ok: false, connected: false, error: "Could not run the reflection helper: " + String((err as Error)?.message ?? err) };
  }
}

export async function applyDesigner(payload: ApplyPayload): Promise<ApplyDesignerResult> {
  const dir = await mkdtemp(path.join(os.tmpdir(), "rtw3-reflect-"));
  const file = path.join(dir, "payload.json");
  try {
    await writeFile(file, JSON.stringify(payload), "utf8");
    const res = await runHelper(["-Mode", "apply", "-PayloadFile", file]);
    return res as ApplyDesignerResult;
  } catch (err) {
    return { ok: false, error: "Could not run the reflection helper: " + String((err as Error)?.message ?? err) };
  } finally {
    await rm(dir, { recursive: true, force: true }).catch(() => {});
  }
}

export function verifyReflection(
  readback: LiveDesign,
  expected: ApplyPayload,
  aaAvailable: boolean,
): VerificationEntry[] {
  const out: VerificationEntry[] = [];
  const num = (field: string, exp: number, act: number) => {
    out.push({ field, expected: exp, actual: act, ok: Number.isFinite(act) && Math.abs(act - exp) < 1e-6 });
  };
  num("Speed", expected.speed, readback.speed);
  for (const slot of ARMOUR_SLOTS) {
    num(slot.label, expected.armour[slot.key], readback.armour?.[slot.key]);
  }
  num("Main calibre", expected.guns.main, readback.guns.main);
  num("Secondary calibre", expected.guns.secondary, readback.guns.secondary);
  num("Tertiary calibre", expected.guns.tertiary, readback.guns.tertiary);
  num("Secondary count", expected.guns.secondaryCount, readback.guns.secondaryCount);
  num("Tertiary count", expected.guns.tertiaryCount, readback.guns.tertiaryCount);
  if (aaAvailable) {
    if (readback.aa?.light !== null && readback.aa?.light !== undefined) num("Light AA (LAA)", expected.aa.LAA, readback.aa.light);
    if (readback.aa?.medium !== null && readback.aa?.medium !== undefined) num("Medium AA (MAA)", expected.aa.MAA, readback.aa.medium);
  }
  if (expected.className !== undefined && expected.className !== "") {
    out.push({ field: "Class name", expected: expected.className, actual: readback.className ?? null, ok: readback.className === expected.className });
  }
  return out;
}
