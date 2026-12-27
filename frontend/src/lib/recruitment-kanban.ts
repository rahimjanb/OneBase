import { bff } from "@/lib/bff";

/*
 * Доска подбора (HR → Подбор → Kanban): шесть колонок поверх заявок — Кандидаты (разделы Telegram, HeadHunter, другие, «Ожидание ответа»),
 * Собеседование 1, Собеседование 2, Стажер, Принят, Отказ; карточка кандидата, переносы, офферы, стажировки и обучающие материалы,
 * «Неразобранные», показатели. Backend — api/hr/recruitment/kanban (KanbanService): правила переходов и права проверяет сервер.
 */

export type ColumnKey = "candidates" | "interview1" | "interview2" | "internship" | "hired" | "rejected";

export const COLUMN_KEYS: ColumnKey[] = ["candidates", "interview1", "interview2", "internship", "hired", "rejected"];

/** Колонки активной воронки (без «Принят» и «Отказ»). */
export const ACTIVE_COLUMNS: ColumnKey[] = ["candidates", "interview1", "interview2", "internship"];

/** Разделы колонки «Кандидаты»: по источнику и «Ожидание ответа». */
export type SectionKey = "all" | "telegram" | "hh" | "other" | "waiting";

export type KanbanQuery = {
  search?: string;
  vacancyId?: string;
  source?: string;
  assignedTo?: string;
  from?: string;
  to?: string;
  minScore?: number;
  unread?: boolean;
  reason?: string;
  departmentId?: string;
  view?: string;
  /** Раздел «Кандидатов». */
  section?: SectionKey;
  region?: string;
  district?: string;
  /** Статус — одна колонка доски. */
  status?: ColumnKey;
};

export type KanbanCard = {
  applicationId: string;
  candidateId: string;
  name: string;
  vacancyId: string;
  vacancy: string;
  source: string;
  stage: string;
  column: ColumnKey;
  score: number | null;
  appliedAt: string;
  stageChangedAt: string;
  lastActivityAt: string;
  assignedToId: string | null;
  assignedTo: string | null;
  unread: number;
  messages: number;
  aiActive: boolean;
  autoMovesOff: boolean;
  interview: { startsAt: string | null; status: string; confirmation: string; format: string | null } | null;
  waiting: { since: string; author: string; followUpAt: string } | null;
  offerStatus: string | null;
  internshipEnd: string | null;
  reason: string | null;
  reasonSource: string | null;
  needsHr: boolean;
  moves: ColumnKey[];
  /** Фото профиля Telegram (версия для адреса картинки); null — инициалы. */
  avatarAt?: string | null;
  city?: string | null;
  /** Кто ведёт диалог: ai — AI активен, recruiter — рекрутер, paused — AI на паузе, null — диалога нет. */
  aiState?: "ai" | "recruiter" | "paused" | null;
  /** Районы работы по вакансии. */
  districts?: string[] | null;
  /** Номер собеседования (1 или 2), в колонке которого карточка. */
  round?: number;
  /** Собеседование прошло — ждёт решения. */
  decisionPending?: boolean;
  /** С какого этапа отказ. */
  rejectedFrom?: string | null;
  closedAt?: string | null;
};

export type KanbanColumn = { key: ColumnKey; title: string; total: number; cards: KanbanCard[] };
export type Option = { id: string; name: string };
export type ReasonOption = { code: string; label: string };

export type KanbanBoard = {
  columns: KanbanColumn[];
  unsorted: number;
  canManage: boolean;
  canOffer: boolean;
  automation: boolean;
  internshipAfterOffer: boolean;
  vacancies: Option[];
  recruiters: Option[];
  departments: Option[];
  sources: { key: string; label: string }[];
  reasons: ReasonOption[];
  sections?: { key: SectionKey; title: string; total: number }[] | null;
  regions?: string[] | null;
  districts?: string[] | null;
};

/** Управление AI в диалоге: состояние, подпись, почему, с какого времени, кто переключил, вернётся ли AI сам. */
export type AiControl = { state: "ai" | "recruiter" | "paused"; title: string; detail: string | null; since: string | null; by: string | null; returnsByItself: boolean };

/** Отправка обучающих материалов стажёру. */
export type TrainingDelivery = {
  status: "none" | "queued" | "sent" | "failed" | "no_channel" | "blocked";
  url: string | null;
  at: string | null;
  sentAt: string | null;
  error: string | null;
  attempts: number;
  noLink: boolean;
};

export type KanbanSettings = { automation: boolean; internshipAfterOffer: boolean; trainingUrl: string | null; trainingMessage: string | null };

export type KanbanInterview = {
  id: string;
  startsAt: string | null;
  status: string;
  confirmation: string;
  format: string | null;
  location: string | null;
  interviewer: string | null;
  feedback: { author: string; result: string; technical: number | null; communication: number | null; professional: number | null; comments: string | null; recommendation: string | null }[];
};

export type KanbanOffer = {
  id: string;
  position: string;
  salary: number | null;
  currency: string;
  conditions: string | null;
  sentAt: string;
  expiresOn: string | null;
  status: string;
  approvedBy: string;
  messageSent: boolean;
  respondedAt: string | null;
  responseNote: string | null;
};

export type KanbanInternship = {
  id: string;
  startOn: string;
  endOn: string | null;
  supervisor: string | null;
  supervisorId: string | null;
  department: string | null;
  status: string;
  score: number | null;
  result: string | null;
  supervisorComment: string | null;
  completedAt: string | null;
};

export type KanbanDetail = {
  card: KanbanCard;
  city: string | null;
  contacts: { kind: string; value: string; verified: boolean }[];
  hhUrl: string | null;
  desiredPosition: string | null;
  experienceMonths: number | null;
  lastJob: string | null;
  education: string | null;
  salaryExpectation: string | null;
  skills: string[];
  resumeSummary: string | null;
  resumeId: string | null;
  notes: string | null;
  score: { overall: number; confidence: number | null; summary: string | null; at: string } | null;
  rejectReasonText: string | null;
  others: { applicationId: string; vacancy: string; stage: string; column: ColumnKey }[];
  dialogs: { id: string; mode: string; held: boolean; heldBy: string | null; lastAt: string | null; unread: number; control?: AiControl | null }[];
  interviews: KanbanInterview[];
  offers: KanbanOffer[];
  internships: KanbanInternship[];
  canManage: boolean;
  canOffer: boolean;
  consent: boolean;
  vacancyDistricts?: string[] | null;
  training?: TrainingDelivery | null;
};

/** Комментарий сотрудников из ленты кандидата: applicationId и vacancy — если написан на доске подбора по заявке; null — к кандидату без заявки. */
export type KanbanComment = {
  id: string;
  authorId: string;
  author: string;
  text: string;
  createdAt: string;
  updatedAt: string | null;
  edits: number;
  deleted: boolean;
  canEdit: boolean;
  applicationId?: string | null;
  vacancy?: string | null;
};
export type KanbanHistory = { at: string; kind: string; text: string; actor: string | null; source: string };
export type UnsortedItem = {
  conversationId: string;
  candidateId: string;
  name: string;
  username: string | null;
  lastText: string | null;
  lastAt: string | null;
  messages: number;
  intent: "job" | "vacancy" | "question" | "unknown";
  suggestedVacancyId: string | null;
  suggestedVacancy: string | null;
  mode: string;
};

export type KanbanKpi = {
  columns: Record<ColumnKey, number>;
  total: number;
  received: number;
  reachedInterview: number;
  reachedOffer: number;
  hired: number;
  rejected: number;
  toInterview: number | null;
  interviewToOffer: number | null;
  offerToHire: number | null;
  rejectShare: number | null;
  daysToHire: number | null;
  daysToCloseVacancy: number | null;
  sources: { source: string; received: number; interviews: number; hired: number }[];
  recruiters: { userId: string | null; name: string; applications: number; interviews: number; offers: number; hired: number }[];
  ai: { scored: number; suitable: number; movedByAi: number; invitedByAi: number; hiredAfterAi: number };
  /** В работе — без «Принят» и «Отказ». */
  active?: number;
};

const base = "hr/recruitment/kanban";
const post = (body?: unknown): RequestInit => ({ method: "POST", body: JSON.stringify(body ?? {}) });

export function kanbanQs(q: KanbanQuery, extra?: Record<string, string | number>): string {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries({ ...q, ...extra })) {
    if (v === undefined || v === null || v === "" || v === false) continue;
    p.set(k, String(v));
  }
  const s = p.toString();
  return s ? `?${s}` : "";
}

export const kanbanApi = {
  board: (q: KanbanQuery) => bff<KanbanBoard>(`${base}${kanbanQs(q)}`),
  column: (key: ColumnKey, q: KanbanQuery, offset: number) => bff<KanbanColumn>(`${base}/columns/${key}${kanbanQs(q, { offset })}`),
  kpi: (q: KanbanQuery) => bff<KanbanKpi>(`${base}/kpi${kanbanQs(q)}`),
  getSettings: () => bff<KanbanSettings>(`${base}/settings`),
  /** trainingUrl/trainingMessage: undefined — не менять, "" — убрать. */
  settings: (automation: boolean, internshipAfterOffer: boolean, trainingUrl?: string, trainingMessage?: string) =>
    bff<KanbanSettings>(`${base}/settings`, { method: "PUT", body: JSON.stringify({ automation, internshipAfterOffer, trainingUrl: trainingUrl ?? null, trainingMessage: trainingMessage ?? null }) }),
  training: (id: string) => bff<KanbanDetail>(`${base}/cards/${id}/training`, post()),
  card: (id: string) => bff<KanbanDetail>(`${base}/cards/${id}`),
  move: (id: string, column: ColumnKey, expectedStage: string | null, reason?: string | null, comment?: string | null) =>
    bff<KanbanCard>(`${base}/cards/${id}/move`, post({ column, expectedStage, reason: reason ?? null, comment: comment ?? null })),
  reopen: (id: string, column: "candidates" | "new", comment: string | null) => bff<KanbanCard>(`${base}/cards/${id}/reopen`, post({ column, comment })),
  assign: (id: string, userId: string | null) => bff<KanbanCard>(`${base}/cards/${id}/assign`, post({ userId })),
  vacancy: (id: string, vacancyId: string) => bff<KanbanCard>(`${base}/cards/${id}/vacancy`, post({ vacancyId })),
  automation: (id: string, off: boolean) => bff<KanbanCard>(`${base}/cards/${id}/automation`, post({ off })),
  ai: (id: string, mode: "manual" | "ai") => bff<KanbanDetail>(`${base}/cards/${id}/ai`, post({ mode })),
  reserve: (id: string) => bff<KanbanCard>(`${base}/cards/${id}/reserve`, post()),
  comments: (id: string) => bff<KanbanComment[]>(`${base}/cards/${id}/comments`),
  addComment: (id: string, text: string) => bff<KanbanComment[]>(`${base}/cards/${id}/comments`, post({ text })),
  editComment: (id: string, text: string) => bff<KanbanComment[]>(`${base}/comments/${id}`, { method: "PUT", body: JSON.stringify({ text }) }),
  deleteComment: (id: string) => bff<KanbanComment[]>(`${base}/comments/${id}`, { method: "DELETE" }),
  history: (id: string) => bff<KanbanHistory[]>(`${base}/cards/${id}/history`),
  offer: (id: string, input: { position: string; salary: number | null; currency: string; conditions: string | null; expiresOn: string | null; sendMessage: boolean; message: string | null }) =>
    bff<KanbanDetail>(`${base}/cards/${id}/offer`, post(input)),
  offerResponse: (offerId: string, input: { status: string; note: string | null; startOn: string | null; endOn: string | null; supervisorId: string | null }) =>
    bff<KanbanDetail>(`${base}/offers/${offerId}/response`, post(input)),
  internship: (id: string, input: { startOn: string; endOn: string | null; supervisorId: string | null; comment: string | null }) =>
    bff<KanbanDetail>(`${base}/cards/${id}/internship`, post(input)),
  internshipResult: (internshipId: string, input: { passed: boolean; score: number | null; result: string | null; supervisorComment: string | null }) =>
    bff<KanbanDetail>(`${base}/internships/${internshipId}/result`, post(input)),
  unsorted: () => bff<UnsortedItem[]>(`${base}/unsorted`),
  unsortedVacancy: (conversationId: string, vacancyId: string) => bff<UnsortedItem[]>(`${base}/unsorted/${conversationId}/vacancy`, post({ vacancyId })),
  unsortedLink: (conversationId: string, candidateId: string) => bff<UnsortedItem[]>(`${base}/unsorted/${conversationId}/link`, post({ candidateId })),
  unsortedClose: (conversationId: string) => bff<UnsortedItem[]>(`${base}/unsorted/${conversationId}/close`, post()),
};

/** Цвет колонки: точка в заголовке и полоска карточки. */
export const columnTone: Record<ColumnKey, string> = {
  candidates: "bg-accent",
  interview1: "bg-violet",
  interview2: "bg-accent-strong",
  internship: "bg-warn",
  hired: "bg-ok",
  rejected: "bg-bad",
};

/** Что спросить у HR перед переносом (форма), иначе null — переносим сразу. Зеркало KanbanRules.Requirement на сервере. */
export function requirementOf(card: KanbanCard, to: ColumnKey): "reason" | "interview" | "internship" | "internship_result" | "offer_accepted" | "reopen" | null {
  if (card.column === "rejected" || card.column === "hired") return "reopen";
  if (to === "rejected") return "reason";
  const live = card.interview && ["Proposed", "Awaiting", "Confirmed", "Rescheduled"].includes(card.interview.status);
  if (to === "interview1" && !live && (card.stage === "New" || card.stage === "Screening")) return "interview";
  if (to === "interview2" && !live) return "interview";
  if (to === "internship") return "internship";
  if (to === "hired" && card.stage === "Offer" && card.offerStatus !== "Accepted") return "offer_accepted";
  if (to === "hired" && card.stage === "Internship") return "internship_result";
  return null;
}

/** Подпись индикатора AI на карточке. */
export const aiStateLabel: Record<"ai" | "recruiter" | "paused", string> = {
  ai: "AI активен",
  recruiter: "Рекрутер ведёт диалог",
  paused: "AI на паузе",
};

/** Подпись статуса отправки обучающих материалов. */
export const trainingStatusLabel: Record<TrainingDelivery["status"], string> = {
  none: "Не отправлялись",
  queued: "В очереди на отправку",
  sent: "Отправлены",
  failed: "Не ушли — ошибка",
  no_channel: "Нет Telegram-диалога — отправьте сами",
  blocked: "Кандидат просил не писать",
};

export const intentLabel: Record<UnsortedItem["intent"], string> = {
  job: "Ищет работу",
  vacancy: "Про вакансию",
  question: "Общий вопрос",
  unknown: "Неизвестно",
};

export const offerStatusLabel: Record<string, string> = {
  Pending: "Ожидает ответа",
  Accepted: "Принят",
  Declined: "Отклонён",
  Negotiation: "Требует переговоров",
  Withdrawn: "Отозван",
};

export const authorLabel: Record<string, string> = { ai: "AI", user: "HR", phone: "HR (телефон)", system: "Система" };

/** «10 мин назад», «3 ч назад», «2 дн назад». */
export function ago(iso: string, now = Date.now()): { key: string; vars?: Record<string, number> } {
  const min = Math.max(0, Math.round((now - new Date(iso).getTime()) / 60000));
  if (min < 1) return { key: "только что" };
  if (min < 60) return { key: "{n} мин назад", vars: { n: min } };
  const h = Math.round(min / 60);
  if (h < 24) return { key: "{n} ч назад", vars: { n: h } };
  return { key: "{n} дн назад", vars: { n: Math.round(h / 24) } };
}
