// «Продажи → ТП → Показатели → Аналитика за период» (/api/sales/agents/{id}/period): период из адреса, тонны и доли категорий, подпись
// периода. Цифры считает сервер (AgentPeriodService): работа ТП — взятые заказы по дню ввода, как «День ТП»; АКБ — по правилу «Продаж».
// Без интерфейса — проверяется тестами (sales-agent-period.test.mjs).

import { shiftDay } from "./agent-day.ts";

export type AgentPeriodKpi = {
  visited: number;
  visitMarks: number;
  withSale: number;
  withoutSale: number;
  conversion: number | null;
  orders: number;
  ordersWithoutVisit: number;
  kg: number;
  sum: number;
  akb: number;
};

export type AgentPeriodCategory = { name: string; kg: number; sum: number; share: number | null; markets: number; other: boolean };

export type AgentPeriodAkb = {
  base: number;
  active: number;
  activeInBase: number;
  activeOutsideBase: number;
  activeShare: number | null;
  withSales: number;
  withSalesInBase: number;
  /** Точки вне АКБ с заказом «отдан» (у курьера) идущего месяца — войдут в АКБ после доставки. */
  inTransit: number;
};

export type AgentPeriodView = {
  agentId: number;
  agent: string;
  from: string;
  to: string;
  kpi: AgentPeriodKpi;
  categories: AgentPeriodCategory[];
  notSold: string[];
  akb: AgentPeriodAkb;
  salesThrough: string | null;
  ordersAsOf: string | null;
  visitsAsOf: string | null;
};

export type PeriodPreset = "today" | "yesterday" | "week" | "month" | "custom";

export const PERIOD_PRESETS: { key: PeriodPreset; label: string }[] = [
  { key: "today", label: "Сегодня" },
  { key: "yesterday", label: "Вчера" },
  { key: "week", label: "Эта неделя" },
  { key: "month", label: "Этот месяц" },
  { key: "custom", label: "Период" },
];

/** Самый длинный период — как у сервера (AgentPeriodService.MaxDays). */
export const MAX_PERIOD_DAYS = 92;

const ISO = /^\d{4}-\d{2}-\d{2}$/;

/** Настоящая дата yyyy-mm-dd (не «2026-02-31»). */
export function isDay(v: unknown): v is string {
  if (typeof v !== "string" || !ISO.test(v)) return false;
  const d = new Date(`${v}T00:00:00Z`);
  return !Number.isNaN(d.getTime()) && d.toISOString().slice(0, 10) === v;
}

const first = (v: string | string[] | undefined): string | undefined => (Array.isArray(v) ? v[0] : v);
/** Готовый период (не свой): сегодня, вчера, неделя, месяц. */
const isReady = (v: unknown): v is Exclude<PeriodPreset, "custom"> => v !== "custom" && PERIOD_PRESETS.some((p) => p.key === v);

/** Дней в периоде включительно. */
export function daysBetween(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000) + 1;
}

/** Последний день месяца даты yyyy-mm-dd. */
function monthEnd(day: string): string {
  const [y, m] = day.split("-").map(Number);
  return new Date(Date.UTC(y, m, 0)).toISOString().slice(0, 10);
}

/** Отрезок готового периода по сегодняшнему дню: неделя — с понедельника, месяц — с 1-го числа, оба — по сегодня. */
export function presetRange(preset: Exclude<PeriodPreset, "custom">, today: string): { from: string; to: string } {
  switch (preset) {
    case "today":
      return { from: today, to: today };
    case "yesterday": {
      const y = shiftDay(today, -1);
      return { from: y, to: y };
    }
    case "week": {
      const weekday = (new Date(`${today}T00:00:00Z`).getUTCDay() + 6) % 7; // понедельник — 0
      return { from: shiftDay(today, -weekday), to: today };
    }
    default:
      return { from: `${today.slice(0, 7)}-01`, to: today };
  }
}

export type PeriodChoice = { preset: PeriodPreset; from: string; to: string; error: string | null };

/**
 * Период блока из адреса: ?period=today|yesterday|week|month|custom, у custom — ?from=&to= (yyyy-mm-dd). Без period — «Этот месяц», а если
 * карточка открыта на прошлом месяце (?year=&month=) — этот месяц целиком. Неверный свой период (конец позже сегодня, начало позже конца,
 * длиннее 92 дней, не дата) — «Этот месяц» и текст ошибки (ключ перевода).
 */
export function readPeriod(sp: Record<string, string | string[] | undefined>, today: string): PeriodChoice {
  const preset = first(sp.period);
  if (preset === "custom") {
    const from = first(sp.from);
    const to = first(sp.to);
    const error = !isDay(from) || !isDay(to)
      ? "Укажите начало и конец периода."
      : to > today
        ? "Период не может заканчиваться позже сегодняшнего дня."
        : from > to
          ? "Начало периода позже конца."
          : daysBetween(from, to) > MAX_PERIOD_DAYS
            ? "Период — не больше 92 дней."
            : null;
    if (!error) return { preset, from: from!, to: to!, error: null };
    return { preset: "month", ...presetRange("month", today), error };
  }
  if (isReady(preset)) return { preset, ...presetRange(preset, today), error: null };

  const year = Number(first(sp.year));
  const month = Number(first(sp.month));
  if (Number.isInteger(year) && Number.isInteger(month) && month >= 1 && month <= 12) {
    const start = `${String(year).padStart(4, "0")}-${String(month).padStart(2, "0")}-01`;
    if (start.slice(0, 7) < today.slice(0, 7)) return { preset: "custom", from: start, to: monthEnd(start), error: null };
  }
  return { preset: "month", ...presetRange("month", today), error: null };
}

/** Адрес карточки с периодом блока: параметры карточки (year, month, plan) сохраняются, свой период — с датами. */
export function periodHref(path: string, query: string, preset: PeriodPreset, range?: { from: string; to: string }): string {
  const q = new URLSearchParams(query);
  q.delete("from");
  q.delete("to");
  q.set("period", preset);
  if (preset === "custom" && range) {
    q.set("from", range.from);
    q.set("to", range.to);
  }
  return `${path}?${q}`;
}

/**
 * Подпись периода: «17 декабря 2026», «1–17 декабря 2026», «25 октября – 20 ноября 2026», через год — обе даты с годом.
 * genitive — название месяца в родительном падеже (с переводом).
 */
export function periodTitle(from: string, to: string, genitive: (month: number) => string): string {
  const [fy, fm, fd] = from.split("-").map(Number);
  const [ty, tm, td] = to.split("-").map(Number);
  if (from === to) return `${td} ${genitive(tm)} ${ty}`;
  if (fy === ty && fm === tm) return `${fd}–${td} ${genitive(tm)} ${ty}`;
  if (fy === ty) return `${fd} ${genitive(fm)} – ${td} ${genitive(tm)} ${ty}`;
  return `${fd} ${genitive(fm)} ${fy} – ${td} ${genitive(tm)} ${ty}`;
}

const ru = (digits: number) => new Intl.NumberFormat("ru-RU", { minimumFractionDigits: 0, maximumFractionDigits: digits });

/** Тонны из кг: до 10 т — два знака, до 100 т — один, дальше целые («8,3», «0,15», «12,4», «130»). */
export function tons(kg: number | null | undefined): string {
  if (kg == null || Number.isNaN(kg)) return "—";
  const t = kg / 1000;
  const abs = Math.abs(t);
  return ru(abs < 10 ? 2 : abs < 100 ? 1 : 0).format(t);
}

/** Доля 0..1 в процентах: меньше 10% — с одним знаком («5%», «0,4%»), дальше целые («83%»). */
export function sharePct(share: number | null | undefined): string {
  if (share == null || Number.isNaN(share)) return "—";
  return `${ru(Math.abs(share) < 0.1 ? 1 : 0).format(share * 100)}%`;
}

/** Ширина полосы категории, %: доля, не меньше 0 и не больше 100; у ненулевой доли — не тоньше 1%, чтобы полоса была видна. */
export function barWidth(share: number | null | undefined): number {
  if (share == null || Number.isNaN(share) || share <= 0) return 0;
  return Math.min(100, Math.max(1, share * 100));
}
