// Отходы по цехам (этап 8 модуля производства): категории и нормативы цеха, факт смены, сравнение с нормой. Правила — как на сервере
// (ProductionWasteRules), с тестами (production-waste.test.mjs).
import { parseNumber, quantity } from "./procurement.ts";
import type { RequestEvent } from "./procurement";
import type { ShiftStatus } from "./production";

export type WasteBasis = "Percent" | "PerShift";

export const wasteBasisLabel: Record<WasteBasis, string> = { Percent: "% от годного выпуска", PerShift: "на смену" };

export type WasteCategory = {
  id: string;
  name: string;
  unit: string;
  basis: WasteBasis;
  norm: number;
  responsibleId: string | null;
  responsibleName: string | null;
  isActive: boolean;
  comment: string | null;
  version: number;
};

export type WasteWorkshop = { workshopId: string; departmentId: string; name: string; categories: WasteCategory[]; history: RequestEvent[] };

export type WasteJournalRow = {
  shiftId: string;
  shiftNumber: string;
  shiftDate: string;
  shiftNo: number;
  departmentId: string;
  departmentName: string;
  product: string;
  category: string;
  unit: string;
  quantity: number;
  allowedQty: number | null;
  basis: WasteBasis;
  norm: number;
  exceeded: boolean;
  reason: string | null;
  responsibleName: string | null;
  shiftStatus: ShiftStatus;
};

export type WasteDirectory = {
  workshops: WasteWorkshop[];
  people: { id: string; name: string }[];
  canEdit: boolean;
  units: string[];
  journal: WasteJournalRow[];
  from: string;
  to: string;
};

export type ShiftWasteRow = {
  categoryId: string;
  name: string;
  unit: string;
  basis: WasteBasis;
  norm: number;
  responsibleName: string | null;
  isActive: boolean;
  quantity: number | null;
  allowedQty: number | null;
  exceeded: boolean;
  reason: string | null;
};

export type ShiftWaste = { rows: ShiftWasteRow[]; outputUnit: string; pieceKg: number | null };

/** Ввод отходов в форме смены: категория → количество строкой (с запятой) и причина. */
export type WasteEntry = Record<string, { qty: string; reason: string }>;

const unitOf = (u: string) => u.trim().toLowerCase();
const r3 = (n: number) => Math.round((n + Number.EPSILON) * 1000) / 1000;

/** Количество в кг для единиц массы; другие единицы в массу не переводятся. */
export function wasteKg(q: number, unit: string): number | null {
  const u = unitOf(unit);
  return u === "кг" ? q : u === "г" ? q / 1000 : u === "т" ? q * 1000 : null;
}

/** Годный выпуск в единице категории: та же единица — как есть; масса — через кг; штуки — через массу штуки техкарты. */
export function outputIn(unit: string, goodOutput: number | null, outputUnit: string, pieceKg: number | null): number | null {
  if (goodOutput === null) return null;
  if (unitOf(unit) === unitOf(outputUnit)) return goodOutput;
  const kg = unitOf(outputUnit) === "шт" ? (pieceKg && pieceKg > 0 ? goodOutput * pieceKg : null) : wasteKg(goodOutput, outputUnit);
  if (kg === null) return null;
  const u = unitOf(unit);
  return u === "кг" ? kg : u === "г" ? kg * 1000 : u === "т" ? kg / 1000 : null;
}

/** Допустимое количество: на смену — норматив; процент — от выпуска в единице категории. Пусто — не сравнить. */
export function wasteAllowed(basis: WasteBasis, norm: number, unit: string, goodOutput: number | null, outputUnit: string, pieceKg: number | null): number | null {
  if (basis === "PerShift") return norm;
  const out = outputIn(unit, goodOutput, outputUnit, pieceKg);
  return out === null ? null : r3((out * norm) / 100);
}

/** Норматив словами для перевода: «{n} % от годного выпуска» или «{n} {unit} на смену». */
export function wasteNormText(basis: WasteBasis, norm: number, unit: string): { text: string; vars: Record<string, string> } {
  return basis === "Percent" ? { text: "{n} % от годного выпуска", vars: { n: quantity(norm) } } : { text: "{n} {unit} на смену", vars: { n: quantity(norm), unit } };
}

/** Ввод из смены: внесённые количества и причины. */
export function wasteEntryOf(view: ShiftWaste | null | undefined): WasteEntry {
  return Object.fromEntries(
    (view?.rows ?? []).map((r) => [r.categoryId, { qty: r.quantity === null ? "" : String(r.quantity).replace(".", ","), reason: r.reason ?? "" }]),
  );
}

/** Строки с текущим вводом формы: количество, допустимое по текущему выпуску (черновик), превышение. */
export function liveWaste(view: ShiftWaste, entry: WasteEntry, goodOutput: number | null, draft: boolean): ShiftWasteRow[] {
  return view.rows.map((r) => {
    const e = entry[r.categoryId];
    const raw = e?.qty.trim() ?? "";
    const q = raw ? parseNumber(raw) : null;
    const allowed = draft ? wasteAllowed(r.basis, r.norm, r.unit, goodOutput, view.outputUnit, view.pieceKg) : r.allowedQty;
    return { ...r, quantity: q, allowedQty: allowed, exceeded: q !== null && allowed !== null && q > allowed, reason: (e?.reason ?? "").trim() || null };
  });
}

/** Тело для сохранения смены: по каждой категории — количество (пусто — не внесено) и причина. */
export function wasteBody(view: ShiftWaste, entry: WasteEntry) {
  return view.rows.map((r) => {
    const e = entry[r.categoryId];
    const raw = e?.qty.trim() ?? "";
    return { categoryId: r.categoryId, quantity: raw ? parseNumber(raw) : null, reason: (e?.reason ?? "").trim() || null };
  });
}
