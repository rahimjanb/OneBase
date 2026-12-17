import type { NeedBrief } from "./production-needs";
import type { ProductionOrderStatus } from "./production";

/**
 * «Производство → План»: недельный план цеха по версиям, дневные планы, смены, предложения мастеров (API /api/production/plans, workshops).
 * Здесь — типы ответов и чистые помощники экрана (недели, точность количества, метки); права и проверки — на сервере.
 */

/** Версия недельного плана: черновик → утверждён; корректировка утверждённого — новая версия, прежняя «заменена». */
export type PlanStatus = "Draft" | "Approved" | "Superseded" | "Cancelled";
export type ProposalKind = "DayQuantity" | "Move" | "Extra" | "WeekChange";
export type ProposalStatus = "Pending" | "Accepted" | "Rejected" | "Withdrawn";

export type PlanPerson = { id: string; name: string };

export type WorkshopView = {
  departmentId: string;
  code: string;
  name: string;
  isWorkshop: boolean;
  isActive: boolean;
  /** 1 — понедельник … 7 — воскресенье. */
  workDays: number[];
  shiftsPerDay: number;
  masters: PlanPerson[];
  heads: PlanPerson[];
  /** Сотрудники отдела — кандидаты в мастера (только начальнику производства). */
  staff: PlanPerson[];
  /** Начало первой смены «ЧЧ:ММ» и часов в смене — время смен на доске и проверка пересечений (этап 3). */
  firstShiftStart?: string;
  shiftHours?: number;
  /** Сотрудники цеха (этап 11): закреплены за цехом — видят и работают только в своих цехах. */
  members?: PlanPerson[];
  /** Подразделения Verifix цеха и работающих в них с дочерними — только начальнику производства («Настройки производства»). */
  divisionIds?: number[] | null;
  verifixEmployees?: number | null;
};

/** Подразделение Verifix: к какому отделу OneBase привязано сейчас, работающих (без дочерних). */
export type PlanDivision = { id: number; name: string; parentId: number | null; departmentCode: string | null; departmentName: string | null; employees: number };

/**
 * Справочник цехов. Только начальнику производства: divisions — подразделения Verifix для привязки, productionDivisionIds — подразделения всего
 * отдела «Производство», productionEmployees — работающих сотрудников Verifix в производстве (отдел и цехи, с дочерними): из них мастер
 * набирает смену.
 */
export type WorkshopDirectory = {
  items: WorkshopView[];
  people: PlanPerson[];
  canEdit: boolean;
  divisions?: PlanDivision[] | null;
  productionDivisionIds?: number[] | null;
  productionEmployees?: number | null;
};

/**
 * Работающих в подразделении вместе с дочерними (по списку подразделений справочника). include — какие дочерние считать: для производства
 * дочернее подразделение другого отдела не входит (как на сервере, ProductionCrewScope).
 */
export function divisionTotal(all: PlanDivision[], id: number, include: (d: PlanDivision) => boolean = () => true): number {
  const children = new Map<number, PlanDivision[]>();
  for (const d of all) if (d.parentId !== null) children.set(d.parentId, [...(children.get(d.parentId) ?? []), d]);
  const seen = new Set<number>();
  const walk = (x: number): number => {
    if (seen.has(x)) return 0;
    seen.add(x);
    const own = all.find((d) => d.id === x)?.employees ?? 0;
    return own + (children.get(x) ?? []).filter(include).reduce((sum, c) => sum + walk(c.id), 0);
  };
  return walk(id);
}

/** Код отдела «Производство» (сервер: ProductionOrderService.ProductionDepartment). */
export const productionDepartment = "production";

/** Что можно привязать ко всему «Производству»: свободные подразделения и уже привязанные к нему (подразделения цехов — и так в производстве). */
export function productionDivisionChoices(all: PlanDivision[]): PlanDivision[] {
  return all.filter((d) => d.departmentCode === null || d.departmentCode === productionDepartment);
}

/**
 * Подсказка, если к «Производству» ещё ничего не привязано: верхнее подразделение со словом «производств» в названии (его родитель — без этого
 * слова), с наибольшим числом работающих.
 */
export function productionDivisionSuggestion(all: PlanDivision[]): PlanDivision | null {
  const match = (d: PlanDivision) => /производств/i.test(d.name);
  const byId = new Map(all.map((d) => [d.id, d]));
  const top = productionDivisionChoices(all).filter((d) => match(d) && !(d.parentId !== null && byId.has(d.parentId) && match(byId.get(d.parentId)!)));
  return top.sort((a, b) => b.employees - a.employees || a.name.localeCompare(b.name))[0] ?? null;
}

export type WorkshopCreated = { departmentId: string; directory: WorkshopDirectory };

/** Где настраивают цехи: «Настройки → Отделы → Производство → Цехи» (начальник производства попадает сюда кнопкой «Цехи» в плане). */
export const workshopSettingsHref = "/settings/departments/production";

/** Основные отделы компании: цехом их не делают и здесь не переименовывают (сервер: WorkTaskService.Order). */
export const mainDepartments: readonly string[] = ["sales", "production", "supply", "finance", "marketing", "hr"];

/** Часов в смене по умолчанию — как на сервере: одна-две смены — по 12 часов, больше — сутки поровну. */
export const defaultShiftHours = (shifts: number) => (shifts <= 2 ? 12 : Math.floor(24 / shifts));

/** Время смен цеха: «08:00–20:00» для каждой смены по началу первой и часам в смене (ночная — до утра следующего дня). */
export function shiftTimes(start: string, shifts: number, hours: number): string[] {
  const [h, m] = start.split(":").map(Number);
  const base = (Number.isFinite(h) ? h : 8) * 60 + (Number.isFinite(m) ? m : 0);
  const clock = (minutes: number) => {
    const x = ((minutes % 1440) + 1440) % 1440;
    return `${String(Math.floor(x / 60)).padStart(2, "0")}:${String(x % 60).padStart(2, "0")}`;
  };
  return Array.from({ length: shifts }, (_, i) => `${clock(base + i * hours * 60)}–${clock(base + (i + 1) * hours * 60)}`);
}

/** Подразделения, которые можно привязать к цеху: свободные, уже его и привязанные к другим цехам (их можно забрать); чужие отделы — нет. */
export function divisionChoices(all: PlanDivision[], code: string, workshopCodes: ReadonlySet<string>): PlanDivision[] {
  return all.filter((d) => d.departmentCode === null || d.departmentCode === code || workshopCodes.has(d.departmentCode));
}

export type PlanUnitTotal = { unit: string; planned: number; days: number; extra: number; fact: number };

export type PlanWeekRow = {
  departmentId: string;
  name: string;
  approvedId: string | null;
  number: string | null;
  approvedVersion: number | null;
  draftId: string | null;
  draftVersion: number | null;
  lines: number;
  totals: PlanUnitTotal[];
  mismatches: number;
  pendingProposals: number;
  isMaster: boolean;
};

export type PlanWeekOverview = { weekStart: string; days: string[]; workshops: PlanWeekRow[]; canPlan: boolean; today: string };

export type PlanShift = { shiftNo: number; quantity: number };

export type PlanOrderRef = { id: string; number: string; status: ProductionOrderStatus; plannedQty: number; fact: number | null };

export type PlanDay = {
  id: string;
  key: string;
  /** Строка недели; null — дополнительное задание со своим продуктом. */
  lineKey: string | null;
  date: string;
  quantity: number;
  recipeCode: string | null;
  productName: string | null;
  unit: string | null;
  comment: string | null;
  shifts: PlanShift[];
  shiftsTotal: number;
  order: PlanOrderRef | null;
  /** Задание по дню уже исполняется — объём дня не меняют. */
  locked: boolean;
};

export type PlanLine = {
  id: string;
  key: string;
  lineNo: number;
  recipeCode: string;
  recipeId: string;
  recipeVersion: number;
  productName: string;
  unit: string;
  quantity: number;
  responsibleId: string | null;
  responsibleName: string | null;
  comment: string | null;
  daysTotal: number;
  /** Разложено по дням минус план недели: 0 — сходится. */
  gap: number;
  fact: number;
  days: PlanDay[];
  /** В корректировке: added — новая строка, changed — другое количество или техкарта. */
  change: "added" | "changed" | null;
  previousQuantity: number | null;
};

/** Сырьё плана; need — статус в реестре потребностей снабжения (у утверждённого плана). */
export type PlanMaterial = { itemId: string; sku: string; name: string; unit: string; required: number; available: number; shortage: number; need?: NeedBrief | null };

export type PlanVersionRef = { id: string; versionNo: number; status: PlanStatus; createdAt: string; approvedAt: string | null; reason: string | null };

export type PlanProposal = {
  id: string;
  kind: ProposalKind;
  status: ProposalStatus;
  productName: string | null;
  unit: string | null;
  date: string | null;
  toDate: string | null;
  quantity: number | null;
  current: number | null;
  text: string;
  authorName: string;
  createdAt: string;
  deciderName: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  canWithdraw: boolean;
};

export type PlanEvent = { id: string; action: string; text: string; actorName: string; comment: string | null; createdAt: string; versionNo: number };

export type PlanAbilities = {
  edit: boolean;
  approve: boolean;
  revise: boolean;
  cancel: boolean;
  days: boolean;
  shifts: boolean;
  propose: boolean;
  decide: boolean;
  createOrders: boolean;
};

export type PlanView = {
  id: string;
  number: string;
  departmentId: string;
  departmentName: string;
  weekStart: string;
  versionNo: number;
  status: PlanStatus;
  revisesId: string | null;
  revisesVersion: number | null;
  reason: string | null;
  comment: string | null;
  createdByName: string;
  createdAt: string;
  approvedByName: string | null;
  approvedAt: string | null;
  cancelReason: string | null;
  version: number;
  days: string[];
  workDays: number[];
  shiftsPerDay: number;
  lines: PlanLine[];
  extras: PlanDay[];
  totals: PlanUnitTotal[];
  materials: PlanMaterial[];
  materialProblems: string[];
  versions: PlanVersionRef[];
  approvedId: string | null;
  draftId: string | null;
  proposals: PlanProposal[];
  history: PlanEvent[];
  can: PlanAbilities;
  people: PlanPerson[];
  isMaster: boolean;
  today: string;
};

export type PlanProduct = { id: string; code: string; name: string; unit: string; versionNo: number };

export const planStatusLabel: Record<PlanStatus, string> = { Draft: "Черновик", Approved: "Утверждён", Superseded: "Заменён", Cancelled: "Отменён" };

export const planStatusTone: Record<PlanStatus, string> = {
  Draft: "bg-warn-soft text-warn",
  Approved: "bg-ok-soft text-ok",
  Superseded: "bg-muted text-ink-3",
  Cancelled: "bg-bad-soft text-bad",
};

export const proposalKindLabel: Record<ProposalKind, string> = {
  DayQuantity: "Количество за день",
  Move: "Перенос между днями",
  Extra: "Дополнительное задание",
  WeekChange: "Изменение недельного плана",
};

export const proposalStatusLabel: Record<ProposalStatus, string> = { Pending: "Ждёт решения", Accepted: "Принято", Rejected: "Отклонено", Withdrawn: "Отозвано" };

export const proposalStatusTone: Record<ProposalStatus, string> = {
  Pending: "bg-warn-soft text-warn",
  Accepted: "bg-ok-soft text-ok",
  Rejected: "bg-bad-soft text-bad",
  Withdrawn: "bg-muted text-ink-3",
};

/** Действия истории плана (procurement.AuditLog, DocType production_plan). */
export const planEventLabel: Record<string, string> = {
  created: "Создан",
  lines: "Строки плана",
  approved: "Утверждён",
  revision: "Корректировка",
  revision_started: "Начата корректировка",
  superseded: "Заменён новой версией",
  cancelled: "Отменён",
  days: "Дневной план",
  distributed: "Распределение по дням",
  moved: "Перенос между днями",
  extra: "Дополнительное задание",
  shifts: "Смены",
  order: "Задание на выпуск",
  proposal: "Предложение мастера",
  proposal_accepted: "Предложение принято",
  proposal_rejected: "Предложение отклонено",
  proposal_withdrawn: "Предложение отозвано",
  day_missed: "Не выполнен план дня",
};

export const weekdayShort = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"] as const;
export const weekdayLong = ["Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье"] as const;

const toDate = (iso: string) => new Date(`${iso.slice(0, 10)}T00:00:00Z`);
const toIso = (d: Date) => d.toISOString().slice(0, 10);

export function addDays(iso: string, days: number): string {
  const d = toDate(iso);
  d.setUTCDate(d.getUTCDate() + days);
  return toIso(d);
}

/** Индекс дня недели: 0 — понедельник … 6 — воскресенье. */
export const weekdayIndex = (iso: string) => (toDate(iso).getUTCDay() + 6) % 7;

/** Понедельник недели даты (yyyy-MM-dd). */
export const weekStartOf = (iso: string) => addDays(iso, -weekdayIndex(iso));

/** «14.12 — 20.12.2026» (год — по воскресенью недели). */
export function weekLabel(weekStart: string): string {
  const [, m, d] = weekStart.split("-");
  const end = addDays(weekStart, 6).split("-");
  return `${d}.${m} — ${end[2]}.${end[1]}.${end[0]}`;
}

/** «16.12» — день в шапке календаря. */
export const dayMonth = (iso: string) => `${iso.slice(8, 10)}.${iso.slice(5, 7)}`;

/** Штучное — целым, остальное — до 0,001 (как ProductionCalc.Counted на сервере). */
export const countedUnits = ["шт", "упак", "пачка", "коробка", "компл"];
export const unitDigits = (unit: string | null | undefined) => (unit && countedUnits.includes(unit) ? 0 : 3);

export const maxQuantity = 1_000_000_000;

/** Количество в единице: больше нуля (или не меньше, allowZero), не больше предела, с точностью единицы. */
export function validQuantity(value: number | null, unit: string | null | undefined, allowZero = false): boolean {
  if (value === null || !Number.isFinite(value)) return false;
  if (allowZero ? value < 0 : value <= 0) return false;
  if (value > maxQuantity) return false;
  const factor = 10 ** unitDigits(unit);
  return Math.abs(Math.round(value * factor) - value * factor) < 1e-6;
}

/** Сумма с точностью до 0,001 без хвостов двоичной арифметики. */
export const sum = (values: readonly number[]) => Math.round(values.reduce((a, b) => a + b, 0) * 1000) / 1000;

/**
 * Нужна ли причина изменения дня: в утверждённом плане — сегодняшний и прошедшие дни и дни с заданием на выпуск
 * (в черновике и на будущие дни — без причины). Сервер проверяет то же самое.
 */
export function reasonNeeded(status: PlanStatus, date: string, today: string, hasOrder: boolean): boolean {
  return status === "Approved" && (date <= today || hasOrder);
}

/** Строки с расхождением «дни ≠ неделя». */
export const mismatched = (lines: readonly PlanLine[]) => lines.filter((l) => Math.abs(l.gap) > 0.0005);

/** Ссылка экрана: неделя, цех и (необязательно) версия плана. */
export function planHref(week: string, workshop?: string | null, plan?: string | null): string {
  const q = new URLSearchParams({ week });
  if (workshop) q.set("workshop", workshop);
  if (plan) q.set("plan", plan);
  return `/production/plan?${q.toString()}`;
}

/** Какая версия показывается по умолчанию: действующая, иначе черновик. Корректировка видна ссылкой из действующей. */
export const defaultPlanId = (row: PlanWeekRow | undefined) => row?.approvedId ?? row?.draftId ?? null;
