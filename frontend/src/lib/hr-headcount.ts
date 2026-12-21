// HR → «Оргструктура» → «Численность по регионам»: типы ответа /api/hr/org/headcount и чистые помощники экрана (нехватка, фильтры, поиск,
// сортировка, итоги показанных строк, проверка ввода). Модуль без «@/»-импортов — его проверяет node --test src/lib/hr-headcount.test.mjs.
import type { T } from "../i18n/core.ts";

/**
 * Регион: ТП — ставки региона (план, факт, нехватка = max(0, план − факт), открытые вакансии), СВР — план, факт, нехватка. linkoAgents — сколько
 * ТП работает в филиалах Linko региона в этом месяце (подсказка; null — нет данных или филиал не сопоставлен). canEditFact — может ввести
 * факт (HR и РМ региона), canEditPlan — план (только HR).
 */
export type HeadcountRow = {
  nodeId: string;
  title: string;
  pmId: string | null;
  pmTitle: string | null;
  pmPerson: string | null;
  svrName: string | null;
  tpPlan: number;
  tpFact: number;
  tpShortage: number;
  tpVacancies: number;
  svrPlan: number;
  svrFact: number;
  svrShortage: number;
  linkoAgents: number | null;
  linkoBranches: string[];
  factUpdatedAt: string | null;
  factUpdatedBy: string | null;
  canEditFact: boolean;
  canEditPlan: boolean;
};

export type HeadcountTotals = {
  regions: number;
  tpPlan: number;
  tpFact: number;
  tpShortage: number;
  tpVacancies: number;
  svrPlan: number;
  svrFact: number;
  svrShortage: number;
  regionsWithShortage: number;
  regionsWithTpShortage: number;
  regionsWithSvrShortage: number;
};

/** scope: all — HR, все регионы; rm — свои регионы регионального менеджера. */
export type Headcount = {
  scope: "all" | "rm";
  canEditPlan: boolean;
  linkoAvailable: boolean;
  rows: HeadcountRow[];
  totals: HeadcountTotals;
  updatedAt: string | null;
};

/** Тело PUT /api/hr/org/nodes/{id}/fact: только изменённые поля; план — только HR. */
export type HeadcountInput = { tpFact?: number; svrFact?: number; tpPlan?: number; svrPlan?: number };

export type HeadcountFilter = "all" | "tp" | "svr";
export type HeadcountSort = "tree" | "shortage" | "title";
export type HeadcountField = "tpFact" | "svrFact" | "tpPlan" | "svrPlan";
export type HeadcountDraft = Record<HeadcountField, string>;

/** Предел численности региона (как на сервере). */
export const MAX_COUNT = 999;

const same: T = (text, vars) => (vars ? text.replace(/\{(\w+)\}/g, (m, k: string) => (k in vars ? String(vars[k]) : m)) : text);
const ruPlural = new Intl.PluralRules("ru-RU");
const pick = (n: number, one: string, few: string, many: string) => {
  const k = ruPlural.select(n);
  return k === "one" ? one : k === "few" ? few : many;
};

/** Не хватает до плана; больше плана — 0. */
export const shortage = (plan: number, fact: number) => Math.max(0, plan - fact);
/** Сверх плана; меньше плана — 0. */
export const surplus = (plan: number, fact: number) => Math.max(0, fact - plan);
/** Нехватка региона: ТП + СВР. */
export const rowShortage = (r: Pick<HeadcountRow, "tpShortage" | "svrShortage">) => r.tpShortage + r.svrShortage;

/** Укомплектованность в процентах (факт ÷ план, не больше 100); плана нет — null. */
export const staffedPct = (plan: number, fact: number): number | null => (plan > 0 ? Math.round(Math.min(1, fact / plan) * 100) : null);

/** Итоги строк — как на сервере: нехватка — сумма нехваток регионов (лишние люди одного региона не закрывают нехватку другого). */
export function totalsOf(rows: HeadcountRow[]): HeadcountTotals {
  const sum = (f: (r: HeadcountRow) => number) => rows.reduce((s, r) => s + f(r), 0);
  return {
    regions: rows.length,
    tpPlan: sum((r) => r.tpPlan),
    tpFact: sum((r) => r.tpFact),
    tpShortage: sum((r) => r.tpShortage),
    tpVacancies: sum((r) => r.tpVacancies),
    svrPlan: sum((r) => r.svrPlan),
    svrFact: sum((r) => r.svrFact),
    svrShortage: sum((r) => r.svrShortage),
    regionsWithShortage: rows.filter((r) => r.tpShortage > 0 || r.svrShortage > 0).length,
    regionsWithTpShortage: rows.filter((r) => r.tpShortage > 0).length,
    regionsWithSvrShortage: rows.filter((r) => r.svrShortage > 0).length,
  };
}

const norm = (s: string) => s.toLowerCase().replace(/ё/g, "е").replace(/[«»"'’`]/g, "").replace(/\s+/g, " ").trim();

/** Фильтр «Все / С нехваткой ТП / С нехваткой СВР» и поиск по региону, PM и СВР; порядок строк не меняется. */
export function filterHeadcount(rows: HeadcountRow[], filter: HeadcountFilter, query: string): HeadcountRow[] {
  const q = norm(query);
  return rows.filter(
    (r) =>
      (filter === "all" || (filter === "tp" ? r.tpShortage > 0 : r.svrShortage > 0)) &&
      (q.length === 0 || [r.title, r.pmTitle, r.pmPerson, r.svrName].some((v) => v && norm(v).includes(q))),
  );
}

/** Сортировка: tree — порядок оргструктуры (по PM), shortage — больше нехватка выше (ТП + СВР, при равенстве — ТП), title — по алфавиту. */
export function sortHeadcount(rows: HeadcountRow[], sort: HeadcountSort): HeadcountRow[] {
  if (sort === "tree") return rows;
  const indexed = rows.map((r, i) => ({ r, i }));
  indexed.sort((a, b) =>
    sort === "title"
      ? a.r.title.localeCompare(b.r.title, "ru") || a.i - b.i
      : rowShortage(b.r) - rowShortage(a.r) || b.r.tpShortage - a.r.tpShortage || a.i - b.i,
  );
  return indexed.map((x) => x.r);
}

/** Число из поля ввода: целое от 0 до 999 (пробелы по краям — можно); иначе null. */
export function parseCount(text: string): number | null {
  const v = text.trim();
  if (!/^\d{1,3}$/.test(v)) return null;
  const n = Number(v);
  return n >= 0 && n <= MAX_COUNT ? n : null;
}

/** Поля строки для ввода. */
export const draftOf = (r: HeadcountRow): HeadcountDraft => ({
  tpFact: String(r.tpFact),
  svrFact: String(r.svrFact),
  tpPlan: String(r.tpPlan),
  svrPlan: String(r.svrPlan),
});

const VALUE: Record<HeadcountField, (r: HeadcountRow) => number> = {
  tpFact: (r) => r.tpFact,
  svrFact: (r) => r.svrFact,
  tpPlan: (r) => r.tpPlan,
  svrPlan: (r) => r.svrPlan,
};

/** Можно ли править поле: факт — HR и РМ региона, план — только HR. */
export const editable = (r: HeadcountRow, field: HeadcountField) => (field === "tpPlan" || field === "svrPlan" ? r.canEditPlan : r.canEditFact);

/**
 * Что сохранить: изменённые поля, которые пользователю можно править. Неверное число — error (текст для t), body = null; без изменений —
 * body = null без ошибки.
 */
export function headcountPatch(r: HeadcountRow, draft: HeadcountDraft): { body: HeadcountInput | null; error: string | null } {
  const body: HeadcountInput = {};
  for (const field of ["tpFact", "svrFact", "tpPlan", "svrPlan"] as const) {
    if (!editable(r, field)) continue;
    if (draft[field].trim() === String(VALUE[field](r))) continue;
    const n = parseCount(draft[field]);
    if (n === null) return { body: null, error: "Введите целое число от 0 до 999." };
    if (n !== VALUE[field](r)) body[field] = n;
  }
  return { body: Object.keys(body).length > 0 ? body : null, error: null };
}

/** Строка с введёнными, но не сохранёнными изменениями. */
export const isDirty = (r: HeadcountRow, draft: HeadcountDraft | undefined) =>
  !!draft && (["tpFact", "svrFact", "tpPlan", "svrPlan"] as const).some((f) => editable(r, f) && draft[f].trim() !== String(VALUE[f](r)));

/** «Linko: 7 активных ТП». */
export const linkoLabel = (n: number, t: T = same) => t(pick(n, "Linko: {n} активный ТП", "Linko: {n} активных ТП", "Linko: {n} активных ТП"), { n });
export const regionsCountLabel = (n: number, t: T = same) => t(pick(n, "{n} регион", "{n} региона", "{n} регионов"), { n });

/** Подпись PM строки: «PM 1 · Аваз»; PM без человека — только название. */
export const pmLine = (r: Pick<HeadcountRow, "pmTitle" | "pmPerson">) => [r.pmTitle, r.pmPerson].filter(Boolean).join(" · ") || null;

/** Фильтр из адреса (?filter=tp|svr) — ссылки «Обзора» и «Оргструктуры»; неизвестный — «Все». */
export const filterFrom = (value: string | null | undefined): HeadcountFilter => (value === "tp" || value === "svr" ? value : "all");
