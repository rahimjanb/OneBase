import { bff } from "@/lib/bff";
import type { Freshness } from "@/lib/hh-freshness";
import { type HhSearchForm, type HhStatus, type ResumeFilters, hhSearchBody, resumeQuery } from "@/lib/open-resumes";
import type { Stage } from "@/lib/recruitment";
import type { KanbanComment } from "@/lib/recruitment-kanban";

/** HR → «Подбор» → «Открытые резюме»: запросы к backend (api/hr/recruitment/resumes, комментарий и «Сохранённые» кандидата, первичный звонок HH). */

export type OpenResumeApplication = { id: string; vacancyId: string; vacancyCode: string; vacancyTitle: string; stage: Stage; source: string };

export type OpenResumeRow = {
  id: string;
  fullName: string;
  desiredPosition: string | null;
  lastJob: string | null;
  experienceMonths: number | null;
  city: string | null;
  district: string | null;
  /** «Ташкент · Чиланзарский район»: район Ташкента из поля «Город» показан районом. */
  place: string | null;
  skills: string[];
  skillsTotal: number;
  sources: string[];
  saved: boolean;
  savedAt: string | null;
  comment: string | null;
  commentUpdatedAt: string | null;
  commentUpdatedBy: string | null;
  applications: OpenResumeApplication[];
  resumes: number;
  lastActivityAt: string;
  /** Отрывок текста резюме вокруг найденного слова. */
  snippet: string | null;
  doNotContact: boolean;
  /** Когда открыли контакты в HeadHunter AI Search (null — не открывали). */
  contactsOpenedAt?: string | null;
  /** Сколько комментариев в ленте сотрудников (без удалённых) и последний из них — вся лента грузится по запросу. */
  comments?: number;
  lastComment?: LastComment | null;
};

export type LastComment = { author: string; text: string; at: string; vacancy: string | null };

export type OpenResumePage = { items: OpenResumeRow[]; total: number; page: number; pageSize: number; canManage: boolean };

export type OpenResumeOptions = {
  regions: string[];
  districts: string[];
  skills: string[];
  sources: string[];
  vacancies: { id: string; name: string; code: string | null }[];
  canManage: boolean;
  hh: HhStatus;
};

export type CommentView = { candidateId: string; text: string | null; updatedAt: string | null; updatedBy: string | null; canEdit: boolean; maxLength: number };

export type SavedView = { candidateId: string; saved: boolean; savedAt: string | null; savedBy: string | null };

export type HhFoundRow = {
  prospectId: string;
  name: string | null;
  title: string | null;
  area: string | null;
  experienceMonths: number | null;
  salaryAmount: number | null;
  salaryCurrency: string | null;
  skills: string[];
  jobs: string[];
  status: "New" | "Viewed" | "InBase" | "Dismissed";
  doNotContact: boolean;
  candidateId: string | null;
  saved: boolean;
  hhUpdatedAt: string | null;
  jobSearchStatus: string | null;
  freshness: Freshness | null;
  resumeAgeDays: number | null;
  siteUrl: string | null;
  /** Оценка для выбранной вакансии (по правилам, без AI); без вакансии — лучшая из уже посчитанных. */
  score: number | null;
  /** Впервые найден этим поиском. */
  new: boolean;
};

/** status: ok; not_connected — HH не подключён или выключен; no_access — нет доступа к базе резюме; blocked — лимит или пауза; failed — HH не ответил. */
export type HhSearchResult = {
  status: "ok" | "not_connected" | "no_access" | "blocked" | "failed";
  message: string | null;
  notice: string | null;
  found: number;
  page: number;
  pages: number;
  skipped: number;
  items: HhFoundRow[];
  searchesLeftToday: number;
};

export type PrimaryCallResult = {
  candidateId: string;
  applicationId: string;
  vacancyId: string;
  vacancyTitle: string;
  addedToBase: boolean;
  applicationCreated: boolean;
  reopened: boolean;
  alreadyRecorded: boolean;
  stage: Stage;
  applicationSource: string;
  doNotContact: boolean;
};

const base = "hr/recruitment";
const send = (method: string, data?: unknown): RequestInit => ({ method, body: JSON.stringify(data ?? {}) });

export const openResumesApi = {
  search: (f: ResumeFilters, pageSize = 30) => bff<OpenResumePage>(`${base}/resumes${resumeQuery(f, pageSize)}`),
  options: () => bff<OpenResumeOptions>(`${base}/resumes/options`),
  searchHh: (f: HhSearchForm, page = 0) => bff<HhSearchResult>(`${base}/resumes/hh-search`, send("POST", hhSearchBody(f, page))),
  /** «Сохранить» найденного в HH: в базу OneBase (с вакансией — сразу заявка) и в «Сохранённые». */
  saveHh: (prospectId: string, vacancyId: string | null) => bff<SavedView>(`${base}/resumes/hh/${prospectId}/save`, send("POST", { vacancyId })),
  primaryCall: (prospectId: string, vacancyId: string | null) =>
    bff<PrimaryCallResult>(`${base}/hh-search/prospects/${prospectId}/primary-call`, send("POST", { vacancyId })),
  comment: (candidateId: string) => bff<CommentView>(`${base}/candidates/${candidateId}/comment`),
  saveComment: (candidateId: string, text: string | null) => bff<CommentView>(`${base}/candidates/${candidateId}/comment`, send("PUT", { text })),
  /** Лента комментариев сотрудников о кандидате: и с доски подбора (с вакансией), и без заявки. Править и удалять — kanbanApi.editComment / deleteComment. */
  comments: (candidateId: string) => bff<KanbanComment[]>(`${base}/candidates/${candidateId}/comments`),
  addComment: (candidateId: string, text: string) => bff<KanbanComment[]>(`${base}/candidates/${candidateId}/comments`, send("POST", { text })),
  setSaved: (candidateId: string, saved: boolean) =>
    bff<SavedView>(`${base}/candidates/${candidateId}/saved`, saved ? send("POST") : { method: "DELETE" }),
};
