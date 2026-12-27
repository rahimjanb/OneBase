import type { AgentCardRow } from "./agents";
import type { Period, TargetLevel, UnitRow } from "./types";

/**
 * «Продажи → Все РМ» (GET /api/sales/rms): каждый РМ — итог его регионов, статус, регионы с супервайзерами и ТП с прогрессом.
 * Вся организация видит всех РМ, РМ — только себя (сервер), СВР и ТП — «Нет доступа».
 */
export type RmTeam = {
  /** ТП без вакансий. */
  agents: number;
  /** ТП по прогнозу выполнения своего плана: в графике, отстаёт, сильно отстаёт. */
  onTrack: number;
  behind: number;
  lagging: number;
  noPlan: number;
  vacancies: number;
  supervisors: number;
  critical: number;
  risk: number;
};

export type RmRegionRow = { row: UnitRow; supervisor: string | null; dealer: string | null };

/**
 * Участок HR («Численность по регионам»), с которым совпали регионы продаж РМ по названию: план ТП (норматив кондитерки + Twizos), факт
 * (вводят РМ и HR), нехватка = max(0, план − факт), открытые вакансии; то же по СВР.
 */
export type RmStaffRegion = {
  nodeId: string;
  title: string;
  salesRegions: string[];
  tpPlan: number;
  tpFact: number;
  tpShortage: number;
  tpVacancies: number;
  svrPlan: number;
  svrFact: number;
  svrShortage: number;
  factUpdatedAt: string | null;
};

/** Кадры РМ — сумма его участков HR (нехватка — сумма нехваток участков). */
export type RmStaff = Omit<RmStaffRegion, "nodeId" | "title" | "salesRegions" | "factUpdatedAt"> & { regions: RmStaffRegion[] };

/** Опоздания команды за месяц по сегодня («Рабочее время»): ТП с графиком, из них опаздывали, опозданий, минут, прогулов, ранних уходов. */
export type RmLates = { agents: number; lateAgents: number; lateCount: number; lateMinutes: number; absences: number; earlyLeaves: number };

/** ТП в «Рабочем времени» за месяц: schedule — есть график (без него опоздание не считается). */
export type RmAgentWork = { agentId: number; schedule: boolean; lateCount: number; lateMinutes: number; absences: number; earlyLeaves: number };

export type RmRow = {
  /** Направление-РМ из «Настроек продаж». */
  id: string;
  name: string;
  /** Имя РМ из настроек направления; null — не заведено. */
  manager: string | null;
  unit: UnitRow;
  /** По выполнению на дату (в начале месяца — по прогнозу); null — плана нет. */
  status: TargetLevel | null;
  team: RmTeam;
  regions: RmRegionRow[];
  /** ТП и вакансии его регионов: сначала сильнее отстающие. */
  agents: AgentCardRow[];
  /** Страница направления открыта зрителю (РМ — если у него все регионы направления); нет — ссылки «Страница РМ» не показываем. */
  directionPage: boolean;
  /** Кадры по HR; null — его регионы не совпали ни с одним участком HR (или HR недоступен). */
  staff: RmStaff | null;
  /** Опоздания команды; null — «Рабочее время» недоступно или месяц ещё не начался. */
  lates: RmLates | null;
  work: RmAgentWork[] | null;
};

export type RmsView = {
  period: Period;
  total: UnitRow;
  totalTeam: RmTeam;
  managers: RmRow[];
  totalStaff: RmStaff | null;
  totalLates: RmLates | null;
  /** Окно опозданий «ГГГГ-ММ-ДД» (месяц по сегодня); null — опозданий нет на экране. */
  workFrom: string | null;
  workTo: string | null;
};

export type RmSortKey = "status" | "toDate" | "forecast" | "fact" | "deviation" | "staff" | "lates" | "name";

/** Сортировки списка РМ — подписи переводятся на странице. */
export const RM_SORTS: { key: RmSortKey; label: string }[] = [
  { key: "status", label: "Сначала отстающие" },
  { key: "toDate", label: "Выполнение на дату" },
  { key: "forecast", label: "Прогноз" },
  { key: "fact", label: "Факт, кг" },
  { key: "deviation", label: "Отклонение от плана на дату" },
  { key: "staff", label: "Больше нехватка людей" },
  { key: "lates", label: "Больше опозданий" },
  { key: "name", label: "По имени" },
];

const statusRank: Record<TargetLevel, number> = { Bad: 0, Warning: 1, Good: 2 };
const rankOf = (level: TargetLevel | null) => (level ? statusRank[level] : 3);

/** Выполнение на дату, а пока его нет — прогноз, затем выполнение месяца: чем меньше, тем сильнее отставание. */
export const rmProgress = (rm: RmRow): number | null => rm.unit.executionToDate ?? rm.unit.forecastExecution ?? rm.unit.execution;

const byNumber = (a: number | null | undefined, b: number | null | undefined, desc: boolean) => {
  if (a == null && b == null) return 0;
  if (a == null) return 1; // без значения — в конце при любом порядке
  if (b == null) return -1;
  return desc ? b - a : a - b;
};

/** Не хватает людей у РМ (ТП + СВР) по HR; null — участков HR нет. */
export const staffShortage = (rm: RmRow): number | null => (rm.staff ? rm.staff.tpShortage + rm.staff.svrShortage : null);

/** Опозданий команды; null — нет данных или ни у кого нет графика (опоздание без графика не считается). */
export const lateCount = (rm: RmRow): number | null => (rm.lates && rm.lates.agents > 0 ? rm.lates.lateCount : null);

const byName = (a: RmRow, b: RmRow) => (a.manager ?? a.name).localeCompare(b.manager ?? b.name, "ru");

/** Порядок РМ. «Сначала отстающие» — статус (сильно отстаёт → отстаёт → в графике → без плана), внутри — меньший прогресс выше. */
export function sortRms(rows: RmRow[], key: RmSortKey): RmRow[] {
  const list = [...rows];
  const cmp: Record<RmSortKey, (a: RmRow, b: RmRow) => number> = {
    status: (a, b) => rankOf(a.status) - rankOf(b.status) || byNumber(rmProgress(a), rmProgress(b), false),
    toDate: (a, b) => byNumber(a.unit.executionToDate ?? a.unit.execution, b.unit.executionToDate ?? b.unit.execution, true),
    forecast: (a, b) => byNumber(a.unit.forecastExecution, b.unit.forecastExecution, true),
    fact: (a, b) => byNumber(a.unit.factKg, b.unit.factKg, true),
    deviation: (a, b) => byNumber(a.unit.deviationKg, b.unit.deviationKg, false),
    staff: (a, b) => byNumber(staffShortage(a), staffShortage(b), true),
    lates: (a, b) => byNumber(lateCount(a), lateCount(b), true),
    name: () => 0,
  };
  return list.sort((a, b) => cmp[key](a, b) || byName(a, b));
}

/** Прогресс ТП (как на сервере): прогноз выполнения по весу, у ТП с планом только в сумах — по выручке; без плана — null. */
export function agentProgress(a: AgentCardRow): number | null {
  if (a.planKg != null && a.planKg > 0) return a.forecastExecution ?? a.execution;
  if (a.revenuePlan != null && a.revenuePlan > 0) return a.revenueForecastExecution ?? a.revenueExecution;
  return null;
}

/** Статус ТП: уровень прогноза по весу (у плана в сумах — по выручке); null — плана нет. */
export function agentStatus(a: AgentCardRow): TargetLevel | null {
  if (a.planKg != null && a.planKg > 0) return a.forecastExecutionLevel ?? a.executionLevel;
  if (a.revenuePlan != null && a.revenuePlan > 0) return a.revenueLevel ?? null;
  return null;
}

export type TeamFilter = "all" | "Bad" | "Warning" | "Good" | "noPlan" | "late" | "vacancy";

/** Фильтры списка ТП в карточке РМ — подписи переводятся на странице. */
export const TEAM_FILTERS: { key: TeamFilter; label: string }[] = [
  { key: "all", label: "Все" },
  { key: "Bad", label: "Сильно отстают" },
  { key: "Warning", label: "Отстают" },
  { key: "Good", label: "В графике" },
  { key: "noPlan", label: "Без плана" },
  { key: "late", label: "Опаздывают" },
  { key: "vacancy", label: "Вакансии" },
];

/** «Рабочее время» ТП команды по id ТП. */
export const workOf = (rm: RmRow): Map<number, RmAgentWork> => new Map((rm.work ?? []).map((w) => [w.agentId, w]));

/** ТП под фильтром; «Опаздывают» — ТП, у которых в месяце есть опоздания (work — «Рабочее время» команды). */
export function filterTeam(agents: AgentCardRow[], filter: TeamFilter, work?: Map<number, RmAgentWork>): AgentCardRow[] {
  if (filter === "all") return agents;
  if (filter === "vacancy") return agents.filter((a) => a.isVacancy);
  const reps = agents.filter((a) => !a.isVacancy);
  if (filter === "late") return reps.filter((a) => (work?.get(a.agentId)?.lateCount ?? 0) > 0);
  if (filter === "noPlan") return reps.filter((a) => agentStatus(a) == null && agentProgress(a) == null);
  return reps.filter((a) => agentStatus(a) === filter);
}

/** Сколько ТП под каждым фильтром — числа на кнопках. */
export function teamCounts(rm: RmRow): Record<TeamFilter, number> {
  return {
    all: rm.agents.length,
    Bad: rm.team.lagging,
    Warning: rm.team.behind,
    Good: rm.team.onTrack,
    noPlan: rm.team.noPlan,
    late: rm.lates?.lateAgents ?? 0,
    vacancy: rm.team.vacancies,
  };
}

/** Подпись статуса (переводится на странице). */
export const statusLabel = (level: TargetLevel | null): string =>
  level === "Good" ? "В графике" : level === "Warning" ? "Отстаёт" : level === "Bad" ? "Сильно отстаёт" : "Нет плана";

/** Поиск: РМ, направление, регион, супервайзер или ТП. Пустой запрос — все. */
export function matchesRm(rm: RmRow, query: string): boolean {
  const q = query.trim().toLocaleLowerCase("ru");
  if (!q) return true;
  const texts = [rm.name, rm.manager, ...rm.regions.flatMap((r) => [r.row.name, r.supervisor]), ...rm.agents.map((a) => a.name)];
  return texts.some((s) => s?.toLocaleLowerCase("ru").includes(q));
}

/** ТП, подходящие под поиск; если запрос нашёл РМ, регион или супервайзера — вся команда. */
export function agentsMatching(rm: RmRow, query: string): AgentCardRow[] {
  const q = query.trim().toLocaleLowerCase("ru");
  if (!q) return rm.agents;
  const own = [rm.name, rm.manager].some((s) => s?.toLocaleLowerCase("ru").includes(q));
  if (own) return rm.agents;
  const regions = new Set(rm.regions.filter((r) => [r.row.name, r.supervisor].some((s) => s?.toLocaleLowerCase("ru").includes(q))).map((r) => r.row.id));
  return rm.agents.filter((a) => (a.regionId != null && regions.has(a.regionId)) || a.name.toLocaleLowerCase("ru").includes(q));
}
