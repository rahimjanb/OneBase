import { bff } from "./bff";

/** «Мой отдел» и HR → «Заявки на увольнение»: типы ответов API (/api/my-department, /api/hr/dismissals) и вызовы. */

export type DepartmentRef = { id: string; code: string; name: string };

export type DepartmentHead = { userId: string; name: string; position: string | null };

/** Итог дня по посещаемости HR; null — человека нет в Verifix (только пользователь OneBase). */
export type DayCode = "present" | "late" | "absent" | "leave" | "expected" | "dayoff" | "noschedule" | "unknown";

export type DepartmentPerson = {
  key: string;
  employeeId: string | null;
  userId: string | null;
  name: string;
  position: string | null;
  schedule: string | null;
  phone: string | null;
  hiringDate: string | null;
  isHead: boolean;
  /** verifix — только сотрудник Verifix, onebase — только пользователь, both — сведены. */
  source: "verifix" | "onebase" | "both";
  today: DayCode | null;
  todayNote: string | null;
  firstIn: string | null;
  lastOut: string | null;
  lateMinutes: number | null;
  /** Номер действующей заявки на увольнение. */
  openDismissal: number | null;
};

export type DepartmentCount = { name: string; people: number };

export type DepartmentShift = {
  id: string;
  number: string;
  date: string;
  shiftNo: number;
  line: string | null;
  status: "Draft" | "Closed" | "Approved" | "Superseded" | "Cancelled";
  kind: "Regular" | "Correction";
  orderId: string;
  orderNumber: string;
  product: string;
  unit: string;
  operator: string | null;
  supervisor: string | null;
  goodOutput: number | null;
};

export type DepartmentOrder = {
  id: string;
  number: string;
  product: string;
  plannedDate: string;
  plannedQty: number;
  outputQty: number | null;
  unit: string;
  status: "Draft" | "Released" | "InProgress" | "Completed" | "Cancelled";
  responsible: string | null;
};

export type DepartmentTask = {
  id: string;
  title: string;
  status: "New" | "InProgress" | "Review" | "Done" | "Cancelled";
  priority: "Low" | "Medium" | "High" | "Urgent";
  assignee: string | null;
  due: string | null;
  overdue: boolean;
};

export type DepartmentStats = {
  people: number;
  present: number;
  late: number;
  absent: number;
  onLeave: number;
  notYet: number;
  openVacancies: number;
  vacancyHeadcount: number;
  requestsWaiting: number;
  openTasks: number;
  overdueTasks: number;
  openOrders: number;
  shiftsWeek: number;
};

export type StaffEvent = { at: string; action: string; from: string | null; to: string | null; comment: string | null; actor: string | null };

export type VacancyState = "Draft" | "Open" | "Paused" | "Closed";

export type DepartmentVacancy = {
  id: string;
  code: string;
  title: string;
  status: VacancyState;
  headcount: number;
  activeCandidates: number;
  openedAt: string | null;
  closedAt: string | null;
  recruiter: string | null;
  /** Что может руководитель: Paused — приостановить, Open — возобновить, Closed — закрыть. */
  actions: ("Paused" | "Open" | "Closed")[];
  history: StaffEvent[];
};

export type RequestType = "hiring" | "replacement" | "dismissal";

export type DepartmentRequest = {
  id: string;
  type: RequestType;
  number: number;
  title: string;
  person: string | null;
  status: "Submitted" | "InReview" | "Approved" | "Rejected" | "Cancelled";
  headcount: number;
  reason: string | null;
  reasonKind: string | null;
  comment: string | null;
  requirements: string | null;
  desiredDate: string | null;
  createdBy: string | null;
  createdAt: string;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  vacancyId: string | null;
  vacancyCode: string | null;
  needReplacement: boolean;
  replacementNumber: number | null;
  canCancel: boolean;
  history: StaffEvent[];
};

export type MyDepartmentView = {
  department: DepartmentRef;
  departments: DepartmentRef[];
  heads: DepartmentHead[];
  today: string;
  hrLinked: boolean;
  stats: DepartmentStats;
  people: DepartmentPerson[];
  positions: DepartmentCount[];
  schedules: DepartmentCount[];
  shifts: DepartmentShift[];
  orders: DepartmentOrder[];
  tasks: DepartmentTask[];
  vacancies: DepartmentVacancy[];
  requests: DepartmentRequest[];
  /** Администратор: в списке все отделы, а не только те, которыми он руководит. */
  allDepartments?: boolean;
};

export type DismissalInput = {
  employeeId: string | null;
  userId: string | null;
  reasonKind: string;
  reason: string;
  comment: string | null;
  desiredDate: string | null;
  needReplacement: boolean;
};

export type ReplacementInput = {
  employeeId: string | null;
  userId: string | null;
  reason: string;
  comment: string | null;
  requirements: string | null;
  desiredStart: string | null;
};

export type DismissalRow = {
  id: string;
  number: number;
  departmentId: string;
  department: string;
  employeeName: string;
  position: string | null;
  /** Статус сотрудника в Verifix сейчас: W — работает, D — уволен, U — не принят; null — не сотрудник Verifix. */
  employeeStatus: string | null;
  reasonKind: string;
  reason: string;
  comment: string | null;
  desiredDate: string | null;
  needReplacement: boolean;
  replacementNumber: number | null;
  status: DepartmentRequest["status"];
  createdBy: string | null;
  createdAt: string;
  reviewer: string | null;
  reviewStartedAt: string | null;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  canReview: boolean;
  canDecide: boolean;
  canCancel: boolean;
  history: StaffEvent[];
};

export type DismissalList = { rows: DismissalRow[]; canDecide: boolean };

/** Причины увольнения — коды сервера (HrDismissalReasons) и подписи. */
export const dismissalReasons: [string, string][] = [
  ["own", "По собственному желанию"],
  ["agreement", "По соглашению сторон"],
  ["performance", "Не справляется с работой"],
  ["discipline", "Нарушение дисциплины"],
  ["reduction", "Сокращение"],
  ["other", "Другое"],
];

export const reasonLabel = (code: string | null) => dismissalReasons.find(([c]) => c === code)?.[1] ?? code ?? "—";

export const requestStatusLabel: Record<DepartmentRequest["status"], string> = {
  Submitted: "Подана",
  InReview: "У HR в работе",
  Approved: "Согласована",
  Rejected: "Отклонена",
  Cancelled: "Отозвана",
};

export const requestStatusTone: Record<DepartmentRequest["status"], string> = {
  Submitted: "bg-warn-soft text-warn",
  InReview: "bg-accent-soft text-accent-strong",
  Approved: "bg-ok-soft text-ok",
  Rejected: "bg-bad-soft text-bad",
  Cancelled: "bg-muted text-ink-3",
};

export const requestTypeLabel: Record<RequestType, string> = {
  hiring: "Заявка на вакансию",
  replacement: "Замена",
  dismissal: "Увольнение",
};

export const vacancyStatusLabel: Record<VacancyState, string> = {
  Draft: "Черновик у HR",
  Open: "Открыта",
  Paused: "Приостановлена",
  Closed: "Закрыта",
};

export const vacancyStatusTone: Record<VacancyState, string> = {
  Draft: "bg-muted text-ink-2",
  Open: "bg-ok-soft text-ok",
  Paused: "bg-warn-soft text-warn",
  Closed: "bg-muted text-ink-3",
};

export const dayLabel: Record<DayCode, string> = {
  present: "На месте",
  late: "Опоздал",
  absent: "Нет на работе",
  leave: "Отпуск / больничный",
  expected: "Ещё не пришёл",
  dayoff: "Выходной",
  noschedule: "Нет графика",
  unknown: "Нет данных",
};

export const dayTone: Record<DayCode, string> = {
  present: "bg-ok-soft text-ok",
  late: "bg-warn-soft text-warn",
  absent: "bg-bad-soft text-bad",
  leave: "bg-muted text-ink-2",
  expected: "bg-muted text-ink-2",
  dayoff: "bg-muted text-ink-3",
  noschedule: "bg-muted text-ink-3",
  unknown: "bg-muted text-ink-3",
};

/** Подпись шага истории: «Подана», «Взята в работу», «Согласована», «Приостановлена»… */
export function eventLabel(e: StaffEvent): string {
  switch (e.action) {
    case "created":
      return "Подана";
    case "review":
      return "HR взял в работу";
    case "approved":
      return "Согласована";
    case "rejected":
      return "Отклонена";
    case "cancelled":
      return "Отозвана";
    case "status":
      return e.to === "Paused" ? "Приостановлена" : e.to === "Closed" ? "Закрыта" : e.to === "Open" ? (e.from === "Paused" ? "Возобновлена" : "Открыта") : "Черновик";
    default:
      return e.action;
  }
}

const json = (body: unknown): RequestInit => ({ method: "POST", body: JSON.stringify(body ?? {}) });

export const myDepartmentApi = {
  view: (department?: string) => bff<MyDepartmentView>(`my-department${department ? `?department=${encodeURIComponent(department)}` : ""}`),
  dismiss: (departmentId: string, input: DismissalInput) => bff<DepartmentRequest>(`my-department/${departmentId}/dismissals`, json(input)),
  replace: (departmentId: string, input: ReplacementInput) => bff<DepartmentRequest>(`my-department/${departmentId}/replacements`, json(input)),
  cancelDismissal: (id: string) => bff<DepartmentRequest>(`my-department/dismissals/${id}/cancel`, json({})),
  vacancyStatus: (id: string, status: "Paused" | "Open" | "Closed", reason: string | null) =>
    bff<DepartmentVacancy>(`my-department/vacancies/${id}/status`, json({ status, reason })),
  dismissals: (status?: string) => bff<DismissalList>(`hr/dismissals${status ? `?status=${status}` : ""}`),
  review: (id: string) => bff<DismissalRow>(`hr/dismissals/${id}/review`, json({})),
  approve: (id: string, comment: string | null) => bff<DismissalRow>(`hr/dismissals/${id}/approve`, json({ comment })),
  reject: (id: string, comment: string) => bff<DismissalRow>(`hr/dismissals/${id}/reject`, json({ comment })),
};

/** Дата «12.12.2026» без часового пояса браузера (DateOnly с сервера). */
export const dayText = (iso: string | null) => (iso ? `${iso.slice(8, 10)}.${iso.slice(5, 7)}.${iso.slice(0, 4)}` : "—");

/** Время «08:12» из локального времени сервера (без пояса). */
export const timeText = (iso: string | null) => (iso ? iso.slice(11, 16) : "—");
