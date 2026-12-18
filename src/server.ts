// RTW3 Shipyard — tiny zero-dependency local web app.
// Live reflection: compiles decimal inputs and writes them straight into the open
// Rule the Waves III Ship design screen via Windows UI Automation (reflect.ps1).
// Also still serves the .tdf template compiler API used in the first iteration.

import http from "node:http";
import path from "node:path";
import { readFile, readdir, writeFile, mkdir } from "node:fs/promises";
import { ShipDesign } from "./tdf.ts";
import { ARMOUR_SLOTS, ARMOUR_STEP_IN, SPEED_BOUNDS, GUN_CALIBRES, GUN_COUNT_BOUNDS, AA_BOUNDS } from "./schema.ts";
import { compileDesign } from "./compile.ts";
import type { CompileInput } from "./compile.ts";
import { resolveShip, buildExportJson } from "./resolve.ts";
import type { ResolveInput } from "./resolve.ts";
import { readDesigner, applyDesigner, verifyReflection } from "./reflect.ts";
import type { ApplyPayload } from "./reflect.ts";

const ROOT = path.resolve(import.meta.dirname, "..");
const PUBLIC_DIR = path.join(ROOT, "public");
const OUT_DIR = path.join(ROOT, "out");
const GAME_DIR = path.resolve(ROOT, "..", "Rule The Waves III");
const IDES_DIR = path.join(GAME_DIR, "Data", "IDes");
const BASE_PORT = Number(process.env.PORT ?? 0);
const HOST = "127.0.0.1";

const STATIC: Record<string, { file: string; type: string }> = {
  "/": { file: "index.html", type: "text/html; charset=utf-8" },
  "/index.html": { file: "index.html", type: "text/html; charset=utf-8" },
  "/app.js": { file: "app.js", type: "text/javascript; charset=utf-8" },
  "/style.css": { file: "style.css", type: "text/css; charset=utf-8" },
};

interface BaseInfo { file: string; type: string; name: string; tons: number; year: number; speed: number }
let baseCache: BaseInfo[] | null = null;

async function listBases(): Promise<BaseInfo[]> {
  if (baseCache) return baseCache;
  const names = (await readdir(IDES_DIR)).filter((n) => /\.tdf$/i.test(n));
  const out: BaseInfo[] = [];
  for (const file of names) {
    try {
      const txt = await readFile(path.join(IDES_DIR, file), "latin1");
      const d = new ShipDesign(file, txt);
      out.push({ file, type: d.type, name: d.name || file.replace(/\.tdf$/i, ""), tons: d.tons, year: d.year, speed: d.speed });
    } catch { /* skip unreadable design */ }
  }
  out.sort((a, b) => a.type.localeCompare(b.type) || a.year - b.year || a.file.localeCompare(b.file));
  baseCache = out;
  return out;
}

function sendJson(res: http.ServerResponse, status: number, payload: unknown): void {
  const body = JSON.stringify(payload);
  res.writeHead(status, { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" });
  res.end(body);
}

function readJsonBody(req: http.IncomingMessage): Promise<any> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;
    req.on("data", (chunk: Buffer) => {
      size += chunk.length;
      if (size > 1024 * 1024) { reject(new Error("Request body too large")); req.destroy(); return; }
      chunks.push(chunk);
    });
    req.on("end", () => {
      try { resolve(JSON.parse(Buffer.concat(chunks).toString("utf8") || "{}")); }
      catch { reject(new Error("Invalid JSON body")); }
    });
    req.on("error", reject);
  });
}

// Serialise reflection helper calls so two UI requests never fight over the window.
let reflectLock: Promise<void> = Promise.resolve();
function withReflectLock<T>(fn: () => Promise<T>): Promise<T> {
  const run = reflectLock.then(fn, fn);
  reflectLock = run.then(() => undefined, () => undefined);
  return run;
}

function liveResolve(body: any): any {
  const input: ResolveInput = {
    mode: body?.mode,
    className: typeof body?.className === "string" ? body.className : "",
    speed: body?.speed ?? null,
    armour: body?.armour ?? {},
    guns: body?.guns ?? {},
    aa: Array.isArray(body?.aa) ? body.aa : [],
    aaOverride: body?.aaOverride ?? null,
  };
  return input;
}

function exportJsonFor(resolved: any, className: string): string | null {
  if (!resolved.ok || !resolved.values) return null;
  return buildExportJson(resolved.values, className);
}

async function handleBase(url: URL, res: http.ServerResponse): Promise<void> {
  const file = url.searchParams.get("file") ?? "";
  const info = (await listBases()).find((b) => b.file === file);
  if (!info) { sendJson(res, 400, { ok: false, error: "Unknown base design." }); return; }
  const raw = await readFile(path.join(IDES_DIR, info.file), "latin1");
  const d = new ShipDesign(info.file, raw);
  const armour: Record<string, number> = {};
  for (const slot of ARMOUR_SLOTS) armour[slot.key] = d.i("Armor", slot.key) * ARMOUR_STEP_IN;
  const g = d.guns();
  const turrets = d.turrets();
  const mainGuns = turrets.reduce((s, t) => s + t.guns, 0);
  const a = d.aa();
  sendJson(res, 200, {
    ok: true,
    file: info.file,
    meta: {
      file: info.file, name: info.name, type: info.type, year: info.year, tons: info.tons,
      speed: d.speed, hp: d.hp, cost: d.cost, upkeep: d.upkeep, mainGuns, turretCount: turrets.length,
      turretSummary: turrets.map((t) => t.pos + t.guns).join(" "),
    },
    armour,
    guns: {
      main: g.main, secondary: g.secondary, tertiary: g.tertiary,
      secondaryCount: g.secondaryCount, tertiaryCount: g.tertiaryCount, mainGuns,
    },
    aa: { light: a.light, medium: a.medium },
  });
}

async function buildCompileInput(body: any): Promise<CompileInput | null> {
  const file = typeof body?.baseFile === "string" ? body.baseFile : "";
  const info = (await listBases()).find((b) => b.file === file);
  if (!info) return null;
  const baseText = await readFile(path.join(IDES_DIR, info.file), "latin1");
  return {
    baseFile: info.file,
    baseText,
    mode: body?.mode,
    className: typeof body?.className === "string" ? body.className : "",
    speed: body?.speed,
    armour: body?.armour ?? {},
    guns: body?.guns ?? {},
    aa: body?.aa ?? [],
    aaOverride: body?.aaOverride ?? null,
  } as CompileInput;
}

async function handleRequest(req: http.IncomingMessage, res: http.ServerResponse): Promise<void> {
  try {
    const url = new URL(req.url ?? "/", `http://${HOST}`);
    const method = req.method ?? "GET";

    if (method === "GET" && STATIC[url.pathname]) {
      const entry = STATIC[url.pathname];
      const data = await readFile(path.join(PUBLIC_DIR, entry.file));
      res.writeHead(200, { "content-type": entry.type, "cache-control": "no-store" });
      res.end(data);
      return;
    }
    if (method === "GET" && url.pathname === "/favicon.ico") { res.writeHead(204); res.end(); return; }

    if (method === "GET" && url.pathname === "/api/meta") {
      sendJson(res, 200, {
        ok: true, armourSlots: ARMOUR_SLOTS, armourStep: ARMOUR_STEP_IN, speed: SPEED_BOUNDS,
        gunCalibres: GUN_CALIBRES, gunCounts: GUN_COUNT_BOUNDS, aa: AA_BOUNDS,
      });
      return;
    }
    if (method === "GET" && url.pathname === "/api/bases") {
      const bases = await listBases();
      sendJson(res, 200, { ok: true, count: bases.length, bases });
      return;
    }
    if (method === "GET" && url.pathname === "/api/base") {
      await handleBase(url, res);
      return;
    }

    // ---- live reflection ----
    if (method === "GET" && url.pathname === "/api/live/read") {
      const result = await withReflectLock(() => readDesigner());
      sendJson(res, 200, result);
      return;
    }
    if (method === "POST" && url.pathname === "/api/resolve") {
      const body = await readJsonBody(req);
      const resolved = resolveShip(liveResolve(body));
      const className = typeof body?.className === "string" ? body.className.trim() : "";
      sendJson(res, 200, { ...resolved, json: exportJsonFor(resolved, className) });
      return;
    }
    if (method === "POST" && url.pathname === "/api/reflect") {
      const body = await readJsonBody(req);
      const input = liveResolve(body);
      const resolved = resolveShip(input);
      const className = typeof body?.className === "string" ? body.className.trim() : "";
      const json = exportJsonFor(resolved, className);
      if (!resolved.ok || !resolved.values) {
        sendJson(res, 200, { ...resolved, json, verification: [], readback: null, aaAvailable: false });
        return;
      }
      const values = resolved.values;
      const payload: ApplyPayload = {
        speed: values.speed,
        armour: values.armour,
        guns: values.guns,
        aa: { LAA: values.aa.LAA, MAA: values.aa.MAA },
      };
      if (className) payload.className = className;
      const applied = await withReflectLock(() => applyDesigner(payload));
      if (!applied.ok || !applied.readback) {
        sendJson(res, 200, {
          ...resolved,
          ok: false,
          errors: [...resolved.errors, applied.error ?? "Reflection failed."],
          json,
          verification: [],
          readback: null,
          aaAvailable: applied.aaAvailable ?? false,
        });
        return;
      }
      const aaAvailable = applied.aaAvailable !== false;
      const verification = verifyReflection(applied.readback, payload, aaAvailable);
      const mismatches = verification.filter((v) => !v.ok);
      const warnings = [...resolved.warnings];
      if (!aaAvailable) warnings.push("AA controls are not available in this designer (this game year has no AA technology); AA values were not written.");
      if (mismatches.length > 0) warnings.push("Readback differed for: " + mismatches.map((m) => m.field).join(", "));
      sendJson(res, 200, {
        ...resolved,
        ok: mismatches.length === 0,
        errors: mismatches.length > 0 ? ["Reflection finished, but readback differed for: " + mismatches.map((m) => m.field).join(", ") + "."] : [],
        warnings,
        json,
        verification,
        readback: applied.readback,
        aaAvailable,
      });
      return;
    }

    // ---- legacy template compiler ----
    if (method === "POST" && url.pathname === "/api/compile") {
      const body = await readJsonBody(req);
      const input = await buildCompileInput(body);
      if (!input) { sendJson(res, 400, { ok: false, errors: ["Unknown base design."], warnings: [], logs: [], changes: [], fileName: "design.tdf", aa: { ok: false, errors: ["Unknown base design."], entries: [], lightBarrels: 0, mediumBarrels: 0, LAA: 0, MAA: 0 } }); return; }
      sendJson(res, 200, compileDesign(input));
      return;
    }
    if (method === "POST" && url.pathname === "/api/save") {
      const body = await readJsonBody(req);
      const input = await buildCompileInput(body);
      if (!input) { sendJson(res, 400, { ok: false, errors: ["Unknown base design."], warnings: [], logs: [], changes: [], fileName: "design.tdf" }); return; }
      const result = compileDesign(input);
      if (!result.ok || !result.tdf) { sendJson(res, 200, result); return; }
      await mkdir(OUT_DIR, { recursive: true });
      const savedTo = path.join(OUT_DIR, path.basename(result.fileName));
      await writeFile(savedTo, result.tdf, "latin1");
      sendJson(res, 200, { ...result, savedTo });
      return;
    }

    sendJson(res, 404, { ok: false, error: "Not found" });
  } catch (err) {
    sendJson(res, 500, { ok: false, error: String((err as Error)?.message ?? err) });
  }
}

function startServer(port: number): void {
  const server = http.createServer((req, res) => { void handleRequest(req, res); });

  server.once("error", (err: NodeJS.ErrnoException) => {
    process.stderr.write("Could not start RTW3 Shipyard: " + err.message + "\n");
    process.exitCode = 1;
  });

  server.listen(port, HOST, () => {
    const addr = server.address();
    const actualPort = typeof addr === "object" && addr !== null ? addr.port : port;
    process.stdout.write(`RTW3 Shipyard listening on http://${HOST}:${actualPort}\n`);
    process.stdout.write(`Game data: ${IDES_DIR}\n`);
    process.stdout.write("Open that URL in a browser. Keep this window open while you design.\n");
  });
}

startServer(BASE_PORT);
