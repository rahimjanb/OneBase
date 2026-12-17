import type { DayCode } from "./my-department";
import type { Named, ProductionOrderStatus, ShiftStatus } from "./production";

/**
 * «Производство → Смены» (этап 3): доска смен цехов, открытие смены с составом, явка, простои, сводка. Время смены — по Ташкенту (+05:00):
 * сервер хранит UTC, подписи и поля ввода — по времени компании.
 */

export type Attendance = "Unchecked" | "Present" | "Late" | "Absent";
export type DowntimeReason = "Equipment" | "RawMaterial" | "Power" | "Staff" | "Organization" | "Quality" | "Other";

export const attendanceOrder: Attendance[] = ["Present", "Late", "Absent"];

export const attendanceLabel: Record<Attendance, string> = {
  Present: "На месте",
  Late: "Опоздал",
  Absent: "Отсутствует",
  Unchecked: "Не проверено",
};

export const attendanceTone: Record<Attendance, string> = {
  Present: "bg-ok-soft text-ok",
  Late: "bg-warn-soft text-warn",
  Absent: "bg-bad-soft text-bad",
  Unchecked: "bg-muted text-ink-2",
};

export const downtimeReasons: DowntimeReason[] = ["Equipment", "RawMaterial", "Power", "Staff", "Organization", "Quality", "Other"];

export const downtimeReasonLabel: Record<DowntimeReason, string> = {
  Equipment: "Оборудование",
  RawMaterial: "Нет сырья",
  Power: "Электричество",
  Staff: "Нехватка людей",
  Organization: "Организация",
  Quality: "Качество",
  Other: "Другое",
};

export type ShiftWindow = { shiftNo: number; startsAt: string; endsAt: string };
export type PlanShift = { shiftNo: number; quantity: number };

export type BoardShift = {
  id: string;
  number: string;
  kind: "Regular" | "Correction";
  shiftNo: number;
  status: ShiftStatus;
  opened: boolean;
  orderId: string;
  orderNumber: string;
  productName: string;
  unit: string;
  planQty: number | null;
  goodOutput: number | null;
  masterId: string | null;
  masterName: string | null;
  startsAt: string | null;
  endsAt: string | null;
  crew: number;
  present: number;
  absent: number;
  unchecked: number;
  downtimeMinutes: number;
};

export type BoardTask = {
  orderId: string;
  number: string;
  productName: string;
  unit: string;
  plannedQty: number;
  status: ProductionOrderStatus;
  shifts: PlanShift[];
  openedShiftNos: number[];
};

export type BoardWorkshop = {
  departmentId: string;
  name: string;
  shiftsPerDay: number;
  windows: ShiftWindow[];
  shifts: BoardShift[];
  tasks: BoardTask[];
  canOpen: boolean;
  isMaster: boolean;
};

export type ShiftBoard = { date: string; today: string; workshops: BoardWorkshop[]; planner: boolean };

export type OpenOrder = {
  id: string;
  number: string;
  recipeId: string;
  recipeCode: string;
  productName: string;
  unit: string;
  plannedQty: number;
  plannedDate: string;
  status: ProductionOrderStatus;
  shifts: PlanShift[];
  openedShiftNos: number[];
};

export type CrewSeed = { employeeId: string | null; userId: string | null; name: string; position: string | null; attendance: Attendance };

export type SlotTemplate = { shiftNo: number; shiftId: string; number: string; masterId: string | null; startsAt: string; endsAt: string; crew: CrewSeed[] };

export type OpenForm = {
  departmentId: string;
  departmentName: string;
  date: string;
  today: string;
  shiftsPerDay: number;
  windows: ShiftWindow[];
  orders: OpenOrder[];
  masters: Named[];
  defaultMasterId: string | null;
  canPickMaster: boolean;
  canOverlap: boolean;
  slots: SlotTemplate[];
};

export type ShiftBusy = { shiftId: string; number: string; departmentName: string; date: string; shiftNo: number; startsAt: string; endsAt: string };

export type Candidate = {
  key: string;
  employeeId: string | null;
  userId: string | null;
  name: string;
  position: string | null;
  schedule: string | null;
  inWorkshop: boolean;
  day: DayCode | null;
  dayReason: string | null;
  planBegin: string | null;
  firstIn: string | null;
  experience: number;
  workshopShifts: number;
  busy: ShiftBusy | null;
  inShift: boolean;
  suggested: boolean;
  /** Подразделение Verifix сотрудника (у людей не из цеха — показывается в списке). */
  division?: string | null;
};

/**
 * Кандидаты в состав: только работающие сотрудники Verifix из подразделений производства. workshopLinked — у цеха привязаны подразделения
 * Verifix; productionLinked — производство вообще связано с Verifix (без этого ставить в смену некого).
 */
export type Candidates = {
  startsAt: string;
  endsAt: string;
  items: Candidate[];
  defaultCount: number;
  suggested: number;
  canOverlap: boolean;
  workshopLinked: boolean;
  productionLinked: boolean;
};

export type CrewView = {
  id: string;
  employeeId: string | null;
  userId: string | null;
  name: string;
  position: string | null;
  attendance: Attendance;
  verifixDay: DayCode | null;
  replacesId: string | null;
  replacesName: string | null;
  replacedByName: string | null;
  auto: boolean;
  comment: string | null;
  overlapReason: string | null;
  addedByName: string;
};

export type DowntimeView = { id: string; startedAt: string; minutes: number; reason: DowntimeReason; comment: string | null; createdByName: string };

export type RawView = { itemId: string; name: string; unit: string; required: number; issued: number; returned: number; used: number; thisShift: number; remains: number };

export type ShiftSummary = {
  planQty: number | null;
  orderQty: number;
  unit: string;
  goodOutput: number | null;
  planPercent: number | null;
  defectKg: number;
  wasteKg: number | null;
  evaporationKg: number | null;
  evaporationPercent: number | null;
  downtimeMinutes: number;
  crew: number;
  present: number;
  late: number;
  absent: number;
  unchecked: number;
  raw: RawView[];
  at: string | null;
};

export type ShiftOps = {
  departmentId: string;
  departmentName: string;
  startsAt: string | null;
  endsAt: string | null;
  openedAt: string;
  openedByName: string;
  crew: CrewView[];
  downtimes: DowntimeView[];
  wasteKg: number | null;
  noDowntime: boolean;
  summary: ShiftSummary;
  frozen: boolean;
  canCrew: boolean;
  canDowntime: boolean;
  canMaster: boolean;
  canOverlap: boolean;
};

/** Человек в составе при открытии: из кандидата, с явкой и заменой (ключ заменяемого). */
export type CrewPick = {
  key: string;
  employeeId: string | null;
  userId: string | null;
  name: string;
  position: string | null;
  day: DayCode | null;
  attendance: Attendance;
  auto: boolean;
  replaces: string | null;
  busy: ShiftBusy | null;
};

const OFFSET_MS = 5 * 60 * 60 * 1000;

/** Время «ЧЧ:ММ» по Ташкенту из ISO-времени (любой пояс). */
export function clock(iso: string | null | undefined): string {
  if (!iso) return "";
  const d = new Date(new Date(iso).getTime() + OFFSET_MS);
  return `${String(d.getUTCHours()).padStart(2, "0")}:${String(d.getUTCMinutes()).padStart(2, "0")}`;
}

/** Дата «ГГГГ-ММ-ДД» по Ташкенту из ISO-времени. */
export function localDate(iso: string): string {
  return new Date(new Date(iso).getTime() + OFFSET_MS).toISOString().slice(0, 10);
}

/** «07:00–19:00». */
export const windowLabel = (start: string | null | undefined, end: string | null | undefined) => (start && end ? `${clock(start)}–${clock(end)}` : "");

/** Время смены из полей «начало» и «конец»: конец не позже начала — следующий день (ночная смена). */
export function windowFromTimes(date: string, start: string, end: string): { startsAt: string; endsAt: string } | null {
  if (!/^\d{2}:\d{2}$/.test(start) || !/^\d{2}:\d{2}$/.test(end)) return null;
  const startsAt = new Date(`${date}T${start}:00+05:00`);
  let endsAt = new Date(`${date}T${end}:00+05:00`);
  if (Number.isNaN(startsAt.getTime()) || Number.isNaN(endsAt.getTime())) return null;
  if (endsAt <= startsAt) endsAt = new Date(endsAt.getTime() + 24 * 60 * 60 * 1000);
  return { startsAt: startsAt.toISOString(), endsAt: endsAt.toISOString() };
}

/** Начало простоя по времени «ЧЧ:ММ» внутри смены: раньше начала смены — уже следующий день (ночная смена). */
export function timeInShift(startsAt: string, time: string): string | null {
  if (!/^\d{2}:\d{2}$/.test(time)) return null;
  const date = localDate(startsAt);
  let at = new Date(`${date}T${time}:00+05:00`);
  if (at < new Date(startsAt)) at = new Date(at.getTime() + 24 * 60 * 60 * 1000);
  return at.toISOString();
}

/** Явка по дню табеля Verifix — как на сервере: пришёл — на месте, опоздал — опоздал, отсутствует или в отпуске — отсутствует, иначе проверяет мастер. */
export function attendanceFromDay(day: DayCode | null | undefined): Attendance {
  if (day === "present") return "Present";
  if (day === "late") return "Late";
  if (day === "absent" || day === "leave") return "Absent";
  return "Unchecked";
}

/** По табелю не работает в этот день — автоподбор его не берёт. */
export const away = (day: DayCode | null | undefined) => day === "leave" || day === "dayoff" || day === "absent";

/** Кандидат → человек состава (явка — по табелю). */
export function pickOf(c: Candidate, auto = false): CrewPick {
  return {
    key: c.key,
    employeeId: c.employeeId,
    userId: c.userId,
    name: c.name,
    position: c.position,
    day: c.day,
    attendance: attendanceFromDay(c.day),
    auto,
    replaces: null,
    busy: c.busy,
  };
}

/** Чего не хватает составу перед открытием: кто-то есть, явка отмечена у всех, кто-то на месте, замена — только отсутствующего. */
export function crewProblems(crew: CrewPick[]): string[] {
  const problems: string[] = [];
  if (crew.length === 0) return ["Выберите работников смены."];
  const unchecked = crew.filter((c) => c.attendance === "Unchecked").length;
  if (unchecked > 0) problems.push(`Проверьте явку: не отмечено у ${unchecked}.`);
  if (!crew.some((c) => c.attendance === "Present" || c.attendance === "Late")) problems.push("В смене нет ни одного работника на месте.");
  for (const c of crew.filter((x) => x.replaces)) {
    const target = crew.find((x) => x.key === c.replaces);
    if (!target || target.attendance !== "Absent") problems.push(`${c.name}: заменить можно только отсутствующего из состава.`);
  }
  return problems;
}

/** Состав для отправки на сервер: номер заменяемого — по позиции в списке. */
export function crewBody(crew: CrewPick[]) {
  return crew.map((c) => {
    const replaces = c.replaces ? crew.findIndex((x) => x.key === c.replaces) : -1;
    return { employeeId: c.employeeId, userId: c.userId, attendance: c.attendance, auto: c.auto, replaces: replaces >= 0 ? replaces : null };
  });
}

/** План смены по заданию: деление дня по сменам; нет — пусто. */
export const shiftPlan = (shifts: PlanShift[], shiftNo: number) => shifts.find((s) => s.shiftNo === shiftNo)?.quantity ?? null;

/** Ссылка доски смен: дата и вид (журнал). */
export function shiftsHref(date?: string | null, journal = false): string {
  const p = new URLSearchParams();
  if (journal) p.set("view", "journal");
  if (date) p.set("date", date);
  const s = p.toString();
  return `/production/shifts${s ? `?${s}` : ""}`;
}

/** Минуты простоя: «45 мин», «1 ч 30 мин». */
export function minutesText(total: number): { h: number; m: number } {
  return { h: Math.floor(total / 60), m: total % 60 };
}

export const addDay = (date: string, days: number) => {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
};
