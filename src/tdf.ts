// rtw3-toolkit — reader/writer for Rule the Waves III design files (.tdf / .ttp)
// Format: INI-like, latin-1, one key=value per line.
//
// Units used by the game (verified against the executable's DFM and 1,230 stock designs):
//   armour  : stored as an INDEX into a 0.5-inch combobox  (25 -> 12.5 in)
//   speed   : integer knots
//   calibre : integer inches
//   LAA/MAA : integer barrel counts (spinner range 0..1000)

export type Sections = Map<string, Map<string, string>>;

const BOM_FEFF = "\uFEFF";
const BOM_LATIN1 = "ï»¿";

export function stripBom(raw: string): string {
  if (raw.startsWith(BOM_FEFF)) return raw.slice(1);
  if (raw.startsWith(BOM_LATIN1)) return raw.slice(3);
  return raw;
}

export function parseDesign(raw: string): Sections {
  const text = stripBom(raw);
  const out: Sections = new Map();
  let cur: Map<string, string> | null = null;
  for (const line of text.split(/\r?\n/)) {
    const t = line.trim();
    if (!t) continue;
    const s = t.match(/^\[(.+)\]$/);
    if (s) {
      cur = new Map();
      out.set(s[1], cur);
      continue;
    }
    if (!cur) continue;
    const eq = t.indexOf("=");
    if (eq < 0) continue;
    cur.set(t.slice(0, eq).trim(), t.slice(eq + 1).trim());
  }
  return out;
}

const int = (s?: string, dflt = 0): number => {
  const n = Number(s);
  return Number.isFinite(n) ? Math.trunc(n) : dflt;
};
const num = (s?: string, dflt = 0): number => {
  const n = Number(s);
  return Number.isFinite(n) ? n : dflt;
};

export const ARMOUR_STEP_IN = 0.5;

export interface ArmourSlot { key: string; label: string; inches: number }

export class ShipDesign {
  readonly s: Sections;
  readonly source: string;
  constructor(source: string, raw: string) {
    this.source = source;
    this.s = parseDesign(raw);
  }
  get(section: string, key: string): string | undefined { return this.s.get(section)?.get(key); }
  i(section: string, key: string, dflt = 0): number { return int(this.get(section, key), dflt); }
  f(section: string, key: string, dflt = 0): number { return num(this.get(section, key), dflt); }
  get name() { return this.get("Data", "Name") ?? ""; }
  get type() { return this.get("Data", "ShipType") ?? "?"; }
  get year() { return this.i("Data", "BuildYear"); }
  get tons() { return this.i("Data", "Displacement"); }
  get speed() { return this.i("Data", "Speed"); }
  get hp() { return this.i("Data", "Hp"); }
  get cost() { return this.i("Data", "Cost"); }
  get upkeep() { return this.i("Data", "Maintenance"); }

  armour(): ArmourSlot[] {
    const labels: Record<string, string> = {
      B: "Belt", BE: "Belt (extended)", BU: "Upper belt", D: "Deck",
      DE: "Deck (ext.)", CT: "Conning tower", T: "Turrets", TT: "Turret top", SEC: "Secondary",
    };
    return Object.entries(labels).map(([key, label]) => ({ key, label, inches: this.i("Armor", key) / 2 }));
  }

  guns() {
    return {
      main: this.i("Guns", "Main"),
      secondary: this.i("Guns", "Secondary"),
      tertiary: this.i("Guns", "Tertiary"),
      mainQuality: this.i("Guns", "MQ"),
      secQuality: this.i("Guns", "SQ"),
      terQuality: this.i("Guns", "TQ"),
      secondaryCount: this.i("Guns", "SecNo"),
      tertiaryCount: this.i("Guns", "TerNo"),
    };
  }

  aa() {
    return {
      light: this.i("Data", "LAA"),
      medium: this.i("Data", "MAA"),
      lightDir: this.i("Data", "AADir"),
      mediumDir: this.i("Data", "MAADir"),
    };
  }

  weights() {
    return {
      hull: this.i("Weights", "HullWeight"),
      armour: this.i("Weights", "ArmorWeight"),
      engines: this.i("Weights", "EngineWeight"),
      total: this.i("Data", "WeightResult"),
    };
  }

  turrets() {
    const out: { idx: number; guns: number; pos: string; nominal: number }[] = [];
    for (let i = 0; i < 20; i++) {
      const sec = `Turret${i}`;
      if (!this.s.has(sec)) continue;
      out.push({ idx: i, guns: this.i(sec, "Guns"), pos: this.get(sec, "Pos") ?? "?", nominal: this.i(sec, "Nominal") });
    }
    return out;
  }
}

/** Legacy helper: stored value -> inches (half-inch step). */
export function quantise(inches: number, step = ARMOUR_STEP_IN) {
  const raw = inches / step;
  const stored = Math.round(raw);
  const realised = stored * step;
  return { requested: inches, stored, realised, delta: +(realised - inches).toFixed(4) };
}

/** Line-preserving editor for a design file. */
export class TdfDocument {
  private lines: string[];
  private eol: string;
  private bom: string;

  constructor(raw: string) {
    this.bom = raw.startsWith(BOM_FEFF) ? BOM_FEFF : raw.startsWith(BOM_LATIN1) ? BOM_LATIN1 : "";
    const body = raw.slice(this.bom.length);
    this.eol = body.includes("\r\n") ? "\r\n" : "\n";
    this.lines = body.split(/\r?\n/);
  }

  private locate(section: string): [number, number] | null {
    let start = -1;
    for (let i = 0; i < this.lines.length; i++) {
      const m = this.lines[i].match(/^\[(.+?)\]\s*$/);
      if (!m) continue;
      if (start >= 0) return [start, i];
      if (m[1] === section) start = i;
    }
    return start >= 0 ? [start, this.lines.length] : null;
  }

  get(section: string, key: string): string | undefined {
    const loc = this.locate(section);
    if (!loc) return undefined;
    const prefix = key + "=";
    for (let i = loc[0] + 1; i < loc[1]; i++) {
      if (this.lines[i].startsWith(prefix)) return this.lines[i].slice(prefix.length);
    }
    return undefined;
  }

  set(section: string, key: string, value: string | number): void {
    const loc = this.locate(section);
    if (!loc) throw new Error(`Section [${section}] not found in design file`);
    const prefix = key + "=";
    for (let i = loc[0] + 1; i < loc[1]; i++) {
      if (this.lines[i].startsWith(prefix)) {
        this.lines[i] = prefix + String(value);
        return;
      }
    }
    let insertAt = loc[1];
    while (insertAt > loc[0] + 1 && this.lines[insertAt - 1] === "") insertAt--;
    this.lines.splice(insertAt, 0, prefix + String(value));
    if (insertAt === this.lines.length) this.lines.push("");
  }

  toString(): string {
    return this.bom + this.lines.join(this.eol);
  }
}
