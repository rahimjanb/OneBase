// Учёт испарения (этап 7 модуля производства): норматив из выхода этапа выпечки, факт смены, подтверждение. Чистые расчёты — с тестами
// (production-evaporation.test.mjs).
import { parseNumber, quantity } from "./procurement.ts";
import type { RequestEvent } from "./procurement";
import { bakeResult } from "./production.ts";
import type { ShiftStatus } from "./production";

export type EvaporationStatus = "Pending" | "Confirmed" | "Returned";

export type EvaporationRow = {
  id: string | null;
  stageNo: number;
  stageName: string;
  inputKg: number | null;
  outputKg: number | null;
  actualKg: number | null;
  actualPercent: number | null;
  normPercent: number;
  minPercent: number | null;
  maxPercent: number | null;
  deviationPercent: number | null;
  outOfRange: boolean;
  reason: string | null;
  comment: string | null;
  responsibleName: string | null;
  status: EvaporationStatus | null;
  recordedByName: string | null;
  recordedAt: string | null;
  decidedByName: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  version: number;
};

export type ShiftEvaporation = {
  shiftId: string;
  shiftNumber: string;
  shiftStatus: ShiftStatus;
  rows: EvaporationRow[];
  can: { enter: boolean; confirm: boolean };
  confirmers: string[];
  history: RequestEvent[];
};

export type EvaporationListRow = {
  id: string;
  shiftId: string;
  shiftNumber: string;
  shiftDate: string;
  shiftNo: number;
  departmentName: string;
  product: string;
  stageName: string;
  actualPercent: number;
  actualKg: number;
  normPercent: number;
  minPercent: number | null;
  maxPercent: number | null;
  deviationPercent: number;
  outOfRange: boolean;
  reason: string | null;
  responsibleName: string | null;
  status: EvaporationStatus;
  recordedAt: string;
};

export type EvaporationList = { items: EvaporationListRow[]; pending: number; confirms: boolean };

export const evaporationStatusLabel: Record<EvaporationStatus, string> = {
  Pending: "Ждёт подтверждения",
  Confirmed: "Подтверждено",
  Returned: "Возвращено на уточнение",
};

export const evaporationStatusTone: Record<EvaporationStatus, string> = {
  Pending: "bg-warn-soft text-warn",
  Confirmed: "bg-ok-soft text-ok",
  Returned: "bg-bad-soft text-bad",
};

/** Норматив испарения из выхода этапа выпечки: норма = 100 − выход; минимум — от максимального выхода, максимум — от минимального. */
export function evaporationNorm(yieldPercent: number, yieldMin: number | null, yieldMax: number | null): { percent: number; min: number | null; max: number | null } {
  const r = (n: number) => Math.round(n * 100) / 100;
  return { percent: r(100 - yieldPercent), min: yieldMax === null ? null : r(100 - yieldMax), max: yieldMin === null ? null : r(100 - yieldMin) };
}

/** Допуск словами для перевода: текст с переменными {a} и {b} (пусто — допуск не задан). */
export function evaporationRange(min: number | null, max: number | null): { text: string; vars: Record<string, string> } | null {
  if (min !== null && max !== null) return { text: "допуск {a}–{b} %", vars: { a: quantity(min), b: quantity(max) } };
  if (min !== null) return { text: "не меньше {a} %", vars: { a: quantity(min) } };
  if (max !== null) return { text: "не больше {a} %", vars: { a: quantity(max) } };
  return null;
}

/** Отклонение со знаком: «+7,14», «−0,45», «0». */
export function signedPoints(value: number): string {
  const v = Math.round(value * 100) / 100;
  return v > 0 ? `+${quantity(v)}` : v < 0 ? `−${quantity(-v)}` : "0";
}

/** Ввод этапа в форме смены: массы строкой (с запятой), причина, комментарий. */
export type BakeEntry = { inputKg: string; outputKg: string; reason: string; comment?: string };

/**
 * Черновик смены: строки испарения по текущему вводу формы — блок «Испарение» меняется вместе с массами, не дожидаясь перезагрузки страницы.
 * Записанные строки (после закрытия) не трогает: там снимок с сервера. Норматив и допуск — из строки (техкарта), расчёт — как на сервере.
 */
export function liveEvaporation(rows: EvaporationRow[], stages: Record<number, BakeEntry | undefined>): EvaporationRow[] {
  const num = (v: string | undefined) => (v && v.trim() ? parseNumber(v) : null);
  return rows.map((row) => {
    const e = stages[row.stageNo];
    if (row.status !== null || !e) return row;
    const inputKg = num(e.inputKg);
    const outputKg = num(e.outputKg);
    const text = (v: string | undefined) => (v ?? "").trim() || null;
    const base = { ...row, inputKg, outputKg, reason: text(e.reason), comment: text(e.comment) };
    if (inputKg === null || inputKg <= 0 || outputKg === null || outputKg < 0)
      return { ...base, actualKg: null, actualPercent: null, deviationPercent: null, outOfRange: false };
    const yieldNorm = 100 - row.normPercent;
    const bake = bakeResult(inputKg, outputKg, yieldNorm, row.maxPercent === null ? null : 100 - row.maxPercent, row.minPercent === null ? null : 100 - row.minPercent);
    return {
      ...base,
      actualKg: bake.lossKg,
      actualPercent: bake.lossPercent,
      deviationPercent: Math.round((bake.lossPercent - row.normPercent) * 100) / 100,
      outOfRange: bake.outOfRange,
    };
  });
}
