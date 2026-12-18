// Bounds extracted from the executable's own DFM resources (TFRMDESIGNMAIN2, v1.00.78).
// These are the limits the game's Ship Design screen enforces, not guesses.

export interface Bounds { min: number; max: number; step: number; decimals: number }

export const SPEED_BOUNDS: Bounds = { min: 0, max: 40, step: 1, decimals: 1 };

export interface ArmourSlotDef { key: string; label: string; max: number }

export const ARMOUR_STEP_IN = 0.5;

// Max values are the last item of each combobox in TFRMDESIGNMAIN2:
// cbB 20, cbBE 16, cbBU 16, cbD 16, cbDE 16, cbCT 21, cbT 26, cbTT 16, cbSEC 16.
export const ARMOUR_SLOTS: ArmourSlotDef[] = [
  { key: "B", label: "Belt", max: 20 },
  { key: "BE", label: "Belt (extended)", max: 16 },
  { key: "BU", label: "Upper belt", max: 16 },
  { key: "D", label: "Deck", max: 16 },
  { key: "DE", label: "Deck (extended)", max: 16 },
  { key: "CT", label: "Conning tower", max: 21 },
  { key: "T", label: "Turrets", max: 26 },
  { key: "TT", label: "Turret top", max: 16 },
  { key: "SEC", label: "Secondary guns", max: 16 },
];

export interface GunCalibreDef { key: string; tdfKey: string; label: string; min: number; max: number; decimals: number }

// seMainCal 2..20, seSecCal 2..16, seTerCal 2..6 (integer inches in the game).
export const GUN_CALIBRES: GunCalibreDef[] = [
  { key: "main", tdfKey: "Main", label: "Main calibre", min: 2, max: 20, decimals: 1 },
  { key: "secondary", tdfKey: "Secondary", label: "Secondary calibre", min: 2, max: 16, decimals: 1 },
  { key: "tertiary", tdfKey: "Tertiary", label: "Tertiary calibre", min: 2, max: 6, decimals: 1 },
];

// seSecondaries 0..24, seTertiaries 0..24.
export const GUN_COUNT_BOUNDS: Record<string, { min: number; max: number; tdfKey: string; label: string }> = {
  secondary: { min: 0, max: 24, tdfKey: "SecNo", label: "Secondary battery guns" },
  tertiary: { min: 0, max: 24, tdfKey: "TerNo", label: "Tertiary battery guns" },
};

// AA battery contract: integer bore in millimetres.
// Light = 12..26 mm, Medium = 27..40 mm (midpoint split of 12..40).
// Over 40 mm is outside this contract: those guns belong in Secondary/Tertiary.
// LAA/MAA are barrel counts; the game's spinners allow 0..1000 (seLAA / seMAA in the DFM).
export const AA_BOUNDS = {
  minMm: 12,
  maxMm: 40,
  lightMaxMm: 26,
  maxBarrels: 1000,
  minBarrelsPerMount: 1,
  maxBarrelsPerMount: 8,
  maxMounts: 1000,
};
