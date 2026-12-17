// «Выполнение плана» (GET /api/sales/plan-execution; зеркало OneBase.Application.Sales.Metrics.PlanExecution): типы ответа и логика
// страницы без React — фильтр «регион / ТП», сортировка, плитки KPI и строки выгрузки. Тест: node --test src/lib/sales-plan-execution.test.mjs.

import type { Period, TargetLevel } from "./types";

/**
 * Строка: plan — план месяца; dailyPlan — план ÷ рабочих дней; planToDate — план на отчётный день; fact; factShare = факт ÷ план;
 * lag = факт − план на дату (минус — отстаём); lagShare = lag ÷ план; requiredDaily = (план − факт) ÷ оставшиеся рабочие дни (0 — план
 * выполнен); forecast = факт ÷ план на дату; forecastAmount = forecast × план; level — цвет по порогам. Без плана — только факт.
 */
export type PlanExecutionRow = {
  plan: number | null;
  dailyPlan: number | null;
  planToDate: number | null;
  fact: number;
  factShare: number | null;
  lag: number | null;
  lagShare: number | null;
  requiredDaily: number | null;
  forecast: number | null;
  forecastAmount: number | null;
  level: TargetLevel | null;
};

/** ТП в регионе: home — его регион месяца этот (план ТП — только там; в чужом регионе — только факт). */
export type PlanExecutionAgent = { agentId: number; name: string; job: string | null; isVacancy: boolean; home: boolean; row: PlanExecutionRow };

/** planFrom: region — план региона (РОП / «Завод»), agents — сумма планов ТП, null — плана нет. other — продажи не ТП команды. */
export type PlanExecutionRegion = {
  id: string;
  name: string;
  supervisor: string | null;
  direction: string | null;
  planFrom: "region" | "agents" | null;
  row: PlanExecutionRow;
  agentsPlan: number | null;
  other: number;
  agents: PlanExecutionAgent[];
};

/** Рабочие дни (пн–сб без праздников справочника): прошло целиком, доля идущего сегодняшнего, осталось (с сегодняшним). */
export type PlanWorkDays = {
  total: number;
  passed: number;
  todayInProgress: boolean;
  todayShare: number;
  elapsed: number;
  remaining: number;
  reportDay: string;
  holidays: { date: string; name: string }[];
};

export type PlanMetric = "kg" | "sum";

export type PlanExecutionView = {
  period: Period;
  metric: PlanMetric;
  planSource: "rop" | "factory" | "linko";
  days: PlanWorkDays;
  thresholds: { good: number; bad: number };
  total: PlanExecutionRow;
  regions: PlanExecutionRegion[];
};

export const NO_REGION = "00000000-0000-0000-0000-000000000000";

/** Сортировка регионов и ТП: lag — по отставанию, fact — по продажам, exec — по % выполнения плана, name — по названию. */
export type PlanSortKey = "lag" | "fact" | "exec" | "name";
export type PlanSort = { key: PlanSortKey; dir: "asc" | "desc" };

/** По умолчанию — сильнее всех отстающие сверху. */
export const DEFAULT_SORT: PlanSort = { key: "lag", dir: "asc" };

/** Направление при выборе ключа: отставание и % плана — худшие сверху, продажи — больше сверху, название — по алфавиту. */
const FIRST_DIR: Record<PlanSortKey, "asc" | "desc"> = { lag: "asc", exec: "asc", fact: "desc", name: "asc" };

/** Тот же ключ — сменить направление, другой — его направление по умолчанию. */
export function nextPlanSort(current: PlanSort, key: PlanSortKey): PlanSort {
  if (current.key === key) return { key, dir: current.dir === "asc" ? "desc" : "asc" };
  return { key, dir: FIRST_DIR[key] };
}

const valueOf = (row: PlanExecutionRow, key: PlanSortKey): number | null =>
  key === "lag" ? row.lag : key === "fact" ? row.fact : key === "exec" ? row.factShare : null;

/** Сортировка; строки без значения (нет плана) — всегда в конце, при равенстве — по названию. */
export function sortPlanRows<T>(items: readonly T[], rowOf: (item: T) => PlanExecutionRow, nameOf: (item: T) => string, sort: PlanSort): T[] {
  const factor = sort.dir === "asc" ? 1 : -1;
  const byName = (a: T, b: T) => nameOf(a).localeCompare(nameOf(b), "ru");
  return [...items].sort((a, b) => {
    if (sort.key === "name") return byName(a, b) * factor;
    const x = valueOf(rowOf(a), sort.key);
    const y = valueOf(rowOf(b), sort.key);
    if (x == null && y == null) return byName(a, b);
    if (x == null) return 1;
    if (y == null) return -1;
    return x === y ? byName(a, b) : (x - y) * factor;
  });
}

/** ТП для списка «ТП»: выбранного региона или всех; ТП в двух регионах — один раз, по своему региону. */
export function agentOptions(view: Pick<PlanExecutionView, "regions">, regionId: string | null): { id: number; name: string; region: string }[] {
  const seen = new Map<number, { id: number; name: string; region: string; home: boolean }>();
  for (const region of view.regions) {
    if (regionId && region.id !== regionId) continue;
    for (const a of region.agents) {
      const known = seen.get(a.agentId);
      if (!known || (!known.home && a.home)) seen.set(a.agentId, { id: a.agentId, name: a.name, region: region.name, home: a.home });
    }
  }
  return [...seen.values()].map(({ id, name, region }) => ({ id, name, region })).sort((a, b) => a.name.localeCompare(b.name, "ru"));
}

export type PlanSelection = {
  /** Регионы таблицы (у выбранного ТП — только его строка). */
  regions: PlanExecutionRegion[];
  /** Строка для плиток KPI: итог, выбранный регион или ТП. */
  kpi: PlanExecutionRow;
  /** Что в плитках: all — весь охват, region, agent. */
  level: "all" | "region" | "agent";
  regionId: string | null;
  agentId: number | null;
};

/**
 * Фильтр страницы. Регион — только он и его ТП, плитки — по нему. ТП — его регион (свой, иначе первый, где он продавал) с одной его строкой,
 * плитки — по ТП. Неизвестный регион или ТП (другой месяц) — как без фильтра.
 */
export function selectPlan(view: Pick<PlanExecutionView, "regions" | "total">, regionId: string | null, agentId: number | null): PlanSelection {
  const region = regionId ? view.regions.find((r) => r.id === regionId) ?? null : null;
  const pool = region ? [region] : view.regions;
  if (agentId != null) {
    const holder = pool.find((r) => r.agents.some((a) => a.agentId === agentId && a.home)) ?? pool.find((r) => r.agents.some((a) => a.agentId === agentId));
    const agent = holder?.agents.find((a) => a.agentId === agentId);
    if (holder && agent) {
      return { regions: [{ ...holder, agents: [agent] }], kpi: agent.row, level: "agent", regionId: region ? region.id : null, agentId };
    }
  }
  if (region) return { regions: [region], kpi: region.row, level: "region", regionId: region.id, agentId: null };
  return { regions: view.regions, kpi: view.total, level: "all", regionId: null, agentId: null };
}

/** Число со знаком: «+1 200», «−350», «0»; format — kg или money. */
export function signed(value: number | null | undefined, format: (v: number) => string): string {
  if (value == null || Number.isNaN(value)) return "—";
  const text = format(Math.abs(value));
  return value > 0 ? `+${text}` : value < 0 ? `−${text}` : text;
}

/**
 * Строки выгрузки «Excel» / «Копировать»: шапка, регионы с их ТП (ТП — с отступом и регионом), «Прочие продажи», итог. Числа — как есть
 * (без сокращений), доли — в процентах с одним знаком.
 */
export function exportRows(
  regions: readonly PlanExecutionRegion[],
  total: PlanExecutionRow | null,
  labels: { header: string[]; total: string; other: string },
): (string | number | null)[][] {
  const round = (v: number | null, digits = 0) => (v == null ? null : Math.round(v * 10 ** digits) / 10 ** digits);
  const share = (v: number | null) => (v == null ? null : Math.round(v * 1000) / 10);
  const cells = (row: PlanExecutionRow) => [
    round(row.plan),
    round(row.dailyPlan),
    round(row.planToDate),
    round(row.fact),
    share(row.factShare),
    round(row.lag),
    share(row.lagShare),
    round(row.requiredDaily),
    share(row.forecast),
  ];
  const rows: (string | number | null)[][] = [labels.header];
  for (const r of regions) {
    rows.push([r.name, r.name, ...cells(r.row)]);
    for (const a of r.agents) rows.push([`  ${a.name}`, r.name, ...cells(a.row)]);
    if (r.other !== 0) rows.push([`  ${labels.other}`, r.name, null, null, null, round(r.other), null, null, null, null, null]);
  }
  if (total) rows.push([labels.total, "", ...cells(total)]);
  return rows;
}
