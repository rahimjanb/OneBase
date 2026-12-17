// «Продажи → Рабочее время» (рабочее время ТП): типы ответов /api/sales/worktime/* и подписи. Все расчёты — на сервере
// (SalesWorkTimeService / WorkTimeMath): экран только показывает. Тест: node --test src/lib/sales-worktime.test.mjs.

/** Отметка факта: визит Linko (первый — начало, последний — окончание) или исправление руководителя. */
export type WorkMark = { time: string; source: "linko" | "correction" };

export type WorkDayRow = {
  agentId: number;
  name: string;
  regionId: string | null;
  regionName: string;
  directionName: string | null;
  supervisor: string | null;
  date: string;
  planBasis: "none" | "schedule" | "override" | "holiday";
  planTitle: string | null;
  planStart: string | null;
  planEnd: string | null;
  start: WorkMark | null;
  end: WorkMark | null;
  lastLinkoMark: string | null;
  status: WorkStatus;
  lateMinutes: number | null;
  earlyLeaveMinutes: number | null;
  overtimeMinutes: number | null;
  workedMinutes: number | null;
  plannedMinutes: number | null;
  fullDay: boolean;
  lateNowMinutes: number | null;
  remainingMinutes: number | null;
};

export type WorkStatus =
  | "no_schedule"
  | "day_off"
  | "day_off_work"
  | "future"
  | "upcoming"
  | "not_started"
  | "waiting_data"
  | "working"
  | "finished"
  | "no_end"
  | "absent";

export type WorkOption = { id: string; name: string };
export type WorkFilterOptions = { regions: WorkOption[]; directions: WorkOption[]; supervisors: string[]; agents: WorkOption[] };

export type WorkSettings = {
  lateGraceMinutes: number;
  earlyLeaveGraceMinutes: number;
  overtimeMinMinutes: number;
  holidaysOff: boolean;
  notifyManagersLate: boolean;
  notifyManagersEarlyLeave: boolean;
  remindBeforeStartMinutes: number;
  remindBeforeEndMinutes: number;
  updatedAt: string | null;
  updatedBy: string | null;
};

export type WorkDayCounts = {
  agents: number;
  planned: number;
  working: number;
  finished: number;
  notStarted: number;
  late: number;
  earlyLeave: number;
  absent: number;
  dayOff: number;
  noSchedule: number;
};

export type WorkDayTable = {
  date: string;
  now: string | null;
  rows: WorkDayRow[];
  counts: WorkDayCounts;
  options: WorkFilterOptions;
  settings: WorkSettings;
  linkoSyncedAt: string | null;
};

export type WorkReportRow = {
  agentId: number;
  name: string;
  regionName: string;
  directionName: string | null;
  supervisor: string | null;
  plannedDays: number;
  startedDays: number;
  fullDays: number;
  lateCount: number;
  lateMinutes: number;
  earlyLeaveCount: number;
  earlyLeaveMinutes: number;
  workedMinutes: number;
  plannedMinutes: number;
  absences: number;
  overtimeMinutes: number;
  dayOffWorkDays: number;
  noEndDays: number;
  noScheduleDays: number;
};

export type WorkReport = {
  from: string;
  to: string;
  rows: WorkReportRow[];
  total: WorkReportRow;
  days: WorkDayRow[];
  options: WorkFilterOptions;
  settings: WorkSettings;
  linkoSyncedAt: string | null;
};

export type WorkShiftView = { start: string; end: string; breakStart: string | null; breakEnd: string | null };

export type WorkScheduleView = {
  id: string;
  validFrom: string;
  cleared: boolean;
  days: (WorkShiftView | null)[];
  title: string;
  note: string | null;
  createdBy: string | null;
  createdAt: string;
  current: boolean;
};

export type WorkOverrideView = {
  id: string;
  date: string;
  works: boolean;
  shift: WorkShiftView | null;
  reason: string | null;
  createdBy: string | null;
  createdAt: string;
  removedAt: string | null;
  removedBy: string | null;
};

/** Исправление руководителя (с отменёнными — история). */
export type WorkEventView = {
  id: string;
  date: string;
  kind: "start" | "end";
  time: string;
  at: string;
  createdAt: string;
  by: string | null;
  reason: string | null;
  cancelledAt: string | null;
  cancelledBy: string | null;
  cancelReason: string | null;
};

export type WorkAgentRef = {
  id: number;
  name: string;
  regionId: string | null;
  regionName: string;
  directionId: string | null;
  directionName: string | null;
  supervisor: string | null;
};

export type WorkAgentView = {
  agent: WorkAgentRef;
  current: WorkScheduleView | null;
  history: WorkScheduleView[];
  overrides: WorkOverrideView[];
  from: string;
  to: string;
  days: WorkDayRow[];
  totals: WorkReportRow;
  events: WorkEventView[];
  today: WorkDayRow;
  now: string;
  isMe: boolean;
  canManage: boolean;
  settings: WorkSettings;
  linkoSyncedAt: string | null;
};

export type Tone = "ok" | "warn" | "bad" | "accent" | "muted";

/** Подпись и цвет статуса дня — те же подписи, что в Excel (WorkTimeWorkbook.StatusTitle). */
export const STATUS: Record<WorkStatus, { label: string; tone: Tone }> = {
  no_schedule: { label: "Нет графика", tone: "muted" },
  day_off: { label: "Выходной", tone: "muted" },
  day_off_work: { label: "Работа в выходной", tone: "accent" },
  future: { label: "Впереди", tone: "muted" },
  upcoming: { label: "Смена не началась", tone: "muted" },
  not_started: { label: "Не начал", tone: "bad" },
  waiting_data: { label: "Ждём данные Linko", tone: "muted" },
  working: { label: "Работает", tone: "accent" },
  finished: { label: "Завершил", tone: "ok" },
  no_end: { label: "Нет окончания", tone: "warn" },
  absent: { label: "Отсутствовал", tone: "bad" },
};

export const toneClass: Record<Tone, string> = {
  ok: "bg-ok-soft text-ok",
  warn: "bg-warn-soft text-warn",
  bad: "bg-bad-soft text-bad",
  accent: "bg-accent-soft text-accent-strong",
  muted: "bg-muted text-ink-2",
};

/** Источник отметки: визит Linko или исправление руководителя. */
export const SOURCE: Record<WorkMark["source"], string> = {
  linko: "визит Linko",
  correction: "исправление",
};

/** Фильтр статуса: «опоздание» и «ранний уход» — признаки, остальные — статусы дня. */
export const STATUS_FILTERS: { value: string; label: string }[] = [
  { value: "", label: "Все статусы" },
  { value: "late", label: "Опоздание" },
  { value: "early", label: "Ранний уход" },
  { value: "overtime", label: "рабочее время::Переработка" },
  { value: "not_started", label: "Не начал" },
  { value: "working", label: "Работает" },
  { value: "finished", label: "Завершил" },
  { value: "absent", label: "Отсутствовал" },
  { value: "no_end", label: "Нет окончания" },
  { value: "day_off", label: "Выходной" },
  { value: "no_schedule", label: "Нет графика" },
];

export const WEEKDAYS = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"] as const;

/** Переводчик подписей: экран передаёт t из useT, тесты — подстановку без перевода. */
export type Tr = (key: string, vars?: Record<string, string | number>) => string;
export const fill: Tr = (key, vars) => key.replace(/\{(\w+)\}/g, (_, k) => String(vars?.[k] ?? `{${k}}`));

/** «1 ч 05 мин», «45 мин», «—». */
export function duration(minutes: number | null | undefined, tr: Tr = fill): string {
  if (minutes == null) return "—";
  const m = Math.max(0, Math.round(minutes));
  const h = Math.floor(m / 60);
  const r = m % 60;
  if (h === 0) return tr("{n} мин", { n: r });
  return r === 0 ? tr("{h} ч", { h }) : tr("{h} ч {m} мин", { h, m: String(r).padStart(2, "0") });
}

/** Часы с одной цифрой после запятой: 7,5. */
export function hours(minutes: number | null | undefined): string {
  if (minutes == null) return "—";
  return (Math.round((minutes / 60) * 10) / 10).toLocaleString("ru-RU");
}

/** Строка запроса из непустых значений (порядок ключей сохраняется). */
export function query(params: Record<string, string | number | null | undefined>): string {
  const pairs = Object.entries(params).filter(([, v]) => v !== null && v !== undefined && v !== "");
  return pairs.length ? `?${pairs.map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join("&")}` : "";
}

export const isDay = (v: unknown): v is string => typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v);

/** Сегодня по Ташкенту (UTC+5), yyyy-mm-dd — как «сегодня» сервера. */
export const tashkentToday = (now = Date.now()) => new Date(now + 5 * 3600_000).toISOString().slice(0, 10);

/** Сдвиг даты yyyy-mm-dd на n дней. */
export function shiftDay(day: string, n: number): string {
  const d = new Date(`${day}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

/** Первое число месяца даты. */
export const monthStart = (day: string) => `${day.slice(0, 7)}-01`;

/** «дд.мм.гггг». */
export const dmy = (day: string) => `${day.slice(8, 10)}.${day.slice(5, 7)}.${day.slice(0, 4)}`;

export type DayInput = { works: boolean; start: string; end: string; breakStart: string; breakEnd: string };

/** Пресеты сетки для назначения графика (только заполняют форму — данные не создают). */
export const PRESETS: { key: string; label: string; days: () => DayInput[] }[] = [
  {
    key: "5x2",
    label: "Пн–Пт 09:00–18:00",
    days: () => WEEKDAYS.map((_, i) => ({ works: i < 5, start: "09:00", end: "18:00", breakStart: "13:00", breakEnd: "14:00" })),
  },
  {
    key: "6x1",
    label: "Пн–Сб 09:00–18:00",
    days: () => WEEKDAYS.map((_, i) => ({ works: i < 6, start: "09:00", end: "18:00", breakStart: "13:00", breakEnd: "14:00" })),
  },
  {
    key: "6x1short",
    label: "Пн–Пт 09:00–18:00, Сб 09:00–14:00",
    days: () =>
      WEEKDAYS.map((_, i) => ({ works: i < 6, start: "09:00", end: i === 5 ? "14:00" : "18:00", breakStart: i === 5 ? "" : "13:00", breakEnd: i === 5 ? "" : "14:00" })),
  },
];

/** Сетка формы из версии графика (или пустая — все выходные). */
export function daysOf(schedule: WorkScheduleView | null | undefined): DayInput[] {
  return WEEKDAYS.map((_, i) => {
    const s = schedule?.days[i];
    return s
      ? { works: true, start: s.start, end: s.end, breakStart: s.breakStart ?? "", breakEnd: s.breakEnd ?? "" }
      : { works: false, start: "09:00", end: "18:00", breakStart: "", breakEnd: "" };
  });
}

/** Ввод сетки для API: пустой перерыв — null. */
export const apiDays = (days: DayInput[]) =>
  days.map((d) => ({ works: d.works, start: d.start, end: d.end, breakStart: d.breakStart || null, breakEnd: d.breakEnd || null }));

/** Минуты опоздания для колонки: уже опаздывает (не начал) — «уже N мин». */
export function lateText(row: Pick<WorkDayRow, "lateMinutes" | "lateNowMinutes" | "status">, tr: Tr = fill): string {
  if (row.status === "not_started" && row.lateNowMinutes != null) return tr("уже {d}", { d: duration(row.lateNowMinutes, tr) });
  return row.lateMinutes ? duration(row.lateMinutes, tr) : "—";
}

/** План дня для таблицы: «09:00–18:00», «Выходной», «Выходной (разово)», «Праздник: …», «Нет графика». */
export function planText(row: Pick<WorkDayRow, "planBasis" | "planStart" | "planEnd" | "planTitle">, tr: Tr = fill): string {
  if (row.planStart && row.planEnd) return `${row.planStart}–${row.planEnd}`;
  // Праздник — готовый текст сервера «Праздник: …» (переводится шаблоном словаря).
  if (row.planBasis === "holiday") return tr(row.planTitle ?? "Праздник");
  if (row.planBasis === "override") return tr("Выходной (разово)");
  if (row.planBasis === "schedule") return tr("Выходной");
  return tr("Нет графика");
}

/** Неделя графика коротко: «Пн–Пт 09:00–18:00, Сб 09:00–14:00» (одинаковые соседние дни — диапазоном). */
export function weekText(days: (WorkShiftView | null)[], tr: Tr = fill): string {
  const same = (a: WorkShiftView | null, b: WorkShiftView | null) =>
    !!a && !!b && a.start === b.start && a.end === b.end && a.breakStart === b.breakStart && a.breakEnd === b.breakEnd;
  const parts: string[] = [];
  for (let i = 0; i < 7; ) {
    const d = days[i];
    if (!d) {
      i++;
      continue;
    }
    let j = i;
    while (j + 1 < 7 && same(days[j + 1] ?? null, d)) j++;
    parts.push(`${i === j ? tr(WEEKDAYS[i]) : `${tr(WEEKDAYS[i])}–${tr(WEEKDAYS[j])}`} ${d.start}–${d.end}`);
    i = j + 1;
  }
  return parts.length ? parts.join(", ") : tr("Все дни выходные");
}

/** Время ISO (UTC) по Ташкенту: «ЧЧ:ММ». */
export const tashkentTime = (iso: string) => new Date(new Date(iso).getTime() + 5 * 3600_000).toISOString().slice(11, 16);

/** Дата и время ISO по Ташкенту: «дд.мм.гггг ЧЧ:ММ». */
export const tashkentDateTime = (iso: string) => {
  const s = new Date(new Date(iso).getTime() + 5 * 3600_000).toISOString();
  return `${dmy(s.slice(0, 10))} ${s.slice(11, 16)}`;
};
