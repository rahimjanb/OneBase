// Показатели производства (этап 9): неделя к неделе, день к дню, цех к цеху, план к факту. Типы ответа GET /api/production/dashboard и
// чистые функции сравнения (тесты — production-dashboard.test.mjs).
import { quantity } from "./procurement.ts";
import type { ShiftStatus } from "./production";

export type DashUnit = { unit: string; plan: number; fact: number; percent: number | null };

export type DashTotals = {
  units: DashUnit[];
  defectKg: number;
  defectPercent: number | null;
  wasteKg: number;
  wasteExceeded: number;
  evaporationKg: number;
  evaporationPercent: number | null;
  evaporationOut: number;
  downtimeMinutes: number;
  shifts: number;
  pending: number;
  crew: number;
  present: number;
  late: number;
  absent: number;
};

export type DashDay = { date: string; totals: DashTotals };
export type DashWorkshop = { departmentId: string; name: string; week: DashTotals; previous: DashTotals };

export type DashShift = {
  id: string;
  number: string;
  date: string;
  shiftNo: number;
  departmentId: string;
  workshop: string;
  product: string;
  unit: string;
  masterName: string | null;
  status: ShiftStatus;
  plan: number | null;
  fact: number | null;
  percent: number | null;
  defectKg: number;
  wasteKg: number | null;
  wasteExceeded: boolean;
  evaporationPercent: number | null;
  evaporationOut: boolean;
  downtimeMinutes: number;
  crew: number;
  present: number;
};

export type DashRaw = { itemId: string; name: string; unit: string; used: number; previous: number };
export type DashShortage = {
  itemId: string;
  name: string;
  unit: string;
  shortage: number;
  uncovered: number;
  neededBy: string | null;
  late: boolean;
  workshops: string;
  status: "PurchaseRequired" | "Ordered" | "InTransit" | "Arrived" | "Ready";
};
export type DashDowntime = { reason: string; label: string; minutes: number; count: number };
export type DashWorker = {
  name: string;
  position: string | null;
  workshop: string;
  shifts: number;
  late: number;
  absent: number;
  planPercent: number | null;
  outputPerShift: number | null;
  unit: string | null;
};

export type DashScope = "all" | "workshops" | "shifts";

export type ProductionWeekDashboard = {
  weekStart: string;
  days: string[];
  today: string;
  scope: DashScope;
  departmentId: string | null;
  workshops: { departmentId: string; name: string }[];
  week: DashTotals;
  previous: DashTotals;
  byDay: DashDay[];
  byWorkshop: DashWorkshop[];
  shifts: DashShift[];
  raw: DashRaw[];
  shortages: DashShortage[];
  downtime: DashDowntime[];
  workers: DashWorker[];
};

export const shortageStatusLabel: Record<DashShortage["status"], string> = {
  PurchaseRequired: "Нужна закупка",
  Ordered: "Заказано",
  InTransit: "В пути",
  Arrived: "Поступило",
  Ready: "Готово",
};

/** Строка единицы из итогов: та же единица из другого периода (или пустая — плана и факта не было). */
export function unitOf(totals: DashTotals, unit: string): DashUnit {
  return totals.units.find((u) => u.unit === unit) ?? { unit, plan: 0, fact: 0, percent: null };
}

/** Основная единица периода — первая (с наибольшим планом, затем фактом); нет — null. */
export const mainUnit = (totals: DashTotals): string | null => totals.units[0]?.unit ?? null;

/** Разница «стало − было» со знаком: «+150», «−20», «0»; округление до тысячных. */
export function signed(value: number): string {
  const r = Math.round(value * 1000) / 1000;
  if (r === 0) return "0";
  return `${r > 0 ? "+" : "−"}${quantity(Math.abs(r))}`;
}

/** Направление изменения для цвета: больше — хорошо (выпуск, % плана) или плохо (брак, отходы, простои). */
export function trend(current: number | null, previous: number | null, moreIsBetter: boolean): "up-good" | "up-bad" | "down-good" | "down-bad" | "same" | null {
  if (current === null || previous === null) return null;
  const d = Math.round((current - previous) * 1000) / 1000;
  if (d === 0) return "same";
  return d > 0 ? (moreIsBetter ? "up-good" : "up-bad") : moreIsBetter ? "down-bad" : "down-good";
}

/** Простои словами для перевода: «{h} ч {m} мин», «{h} ч», «{m} мин». */
export function minutesText(minutes: number): { text: string; vars: Record<string, string> } {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h > 0 && m > 0) return { text: "{h} ч {m} мин", vars: { h: String(h), m: String(m) } };
  if (h > 0) return { text: "{h} ч", vars: { h: String(h) } };
  return { text: "{m} мин", vars: { m: String(m) } };
}

/**
 * День к дню: факт дня в основной единице недели и разница с предыдущим днём (у первого дня недели разницы нет). Будущие дни (позже today)
 * ещё не наступили: процента и разницы у них нет, только план.
 */
export function dayRows(byDay: DashDay[], unit: string | null, today?: string) {
  return byDay.map((d, i) => {
    const u = unit ? unitOf(d.totals, unit) : null;
    const prev = i > 0 && unit ? unitOf(byDay[i - 1].totals, unit) : null;
    const future = today !== undefined && d.date > today;
    return {
      date: d.date,
      future,
      plan: u?.plan ?? 0,
      fact: u?.fact ?? 0,
      percent: future ? null : (u?.percent ?? null),
      delta: !future && prev && u && (u.fact > 0 || prev.fact > 0) ? u.fact - prev.fact : null,
      shifts: d.totals.shifts,
      defectKg: d.totals.defectKg,
      downtimeMinutes: d.totals.downtimeMinutes,
    };
  });
}

/** Масштаб графика: верх шкалы «круглый» (1 / 2 / 2,5 / 5 × 10ⁿ), около четырёх делений. */
export function niceTop(max: number): { top: number; step: number } {
  if (max <= 0) return { top: 4, step: 1 };
  const rough = max / 4;
  const pow = 10 ** Math.floor(Math.log10(rough));
  const step = [1, 2, 2.5, 5, 10].map((m) => m * pow).find((s) => s >= rough) ?? 10 * pow;
  return { top: Math.ceil(max / step) * step, step };
}

/** Есть ли за неделю хоть что-то: план, смены, сырьё, недостаток или простои. */
export const hasData = (d: ProductionWeekDashboard) =>
  d.week.units.length > 0 || d.week.shifts > 0 || d.raw.length > 0 || d.shortages.length > 0 || d.previous.shifts > 0 || d.previous.units.length > 0;
