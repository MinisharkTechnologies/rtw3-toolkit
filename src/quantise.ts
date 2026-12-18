// Quantiser: maps decimal ship-design values onto the lattice the game can store,
// showing the loss instead of hiding it.

export type QuantMode = "nearest" | "up" | "down";

export interface QuantSpec { step: number; min: number; max: number }

export interface QuantResult {
  requested: number;
  realised: number;
  delta: number;
  quanta: number;
  clamped: boolean;
  exact: boolean;
}

const EPS = 1e-9;

export function roundTo(value: number, decimals: number): number {
  const f = 10 ** decimals;
  return Math.round(value * f) / f;
}

export function hasAtMostDecimals(value: number, decimals: number): boolean {
  const scaled = value * 10 ** decimals;
  return Math.abs(scaled - Math.round(scaled)) < 1e-6;
}

export function quantiseValue(value: number, spec: QuantSpec, mode: QuantMode = "nearest"): QuantResult {
  const rawQ = value / spec.step;
  let q: number;
  if (mode === "up") q = Math.ceil(rawQ - EPS);
  else if (mode === "down") q = Math.floor(rawQ + EPS);
  else q = Math.floor(rawQ + 0.5 + EPS);
  const minQ = Math.round(spec.min / spec.step);
  const maxQ = Math.round(spec.max / spec.step);
  const outOfRange = value < spec.min - EPS || value > spec.max + EPS;
  const clampedQ = Math.min(maxQ, Math.max(minQ, q));
  const clamped = outOfRange || clampedQ !== q;
  const realised = roundTo(clampedQ * spec.step, 6);
  const delta = roundTo(realised - value, 6);
  return { requested: value, realised, delta, quanta: clampedQ, clamped, exact: Math.abs(delta) < EPS };
}
