/**
 * HR → «Подбор» → «Открытые резюме» (21.12.2026): поиск кандидатов по резюме в базе OneBase (слова, должность, стаж, город и район, навыки,
 * «Сохранённые») и ручной поиск в базе резюме HeadHunter. Здесь — типы, фильтры ⇄ адрес страницы и подписи. Без React и запросов — node --test.
 */

export type ExperienceChip = "" | "none" | "1" | "3" | "6";

/** Быстрые чипы стажа; те же коды уходят в HH (none — без опыта, 1 — от 1 года …). */
export const EXPERIENCE_CHIPS: { code: ExperienceChip; label: string }[] = [
  { code: "", label: "Любой опыт" },
  { code: "none", label: "Без опыта" },
  { code: "1", label: "От 1 года" },
  { code: "3", label: "От 3 лет" },
  { code: "6", label: "От 6 лет" },
];

/** Стаж чипа в месяцах для поиска по базе OneBase: «без опыта» — до 11 месяцев включительно. */
export function experienceRange(chip: ExperienceChip): { min: number | null; max: number | null } {
  switch (chip) {
    case "none":
      return { min: null, max: 11 };
    case "1":
      return { min: 12, max: null };
    case "3":
      return { min: 36, max: null };
    case "6":
      return { min: 72, max: null };
    default:
      return { min: null, max: null };
  }
}

export const SORTS: { code: string; label: string }[] = [
  { code: "activity", label: "Сначала недавние" },
  { code: "experience", label: "Больше опыта" },
  { code: "saved", label: "Сначала сохранённые" },
  { code: "name", label: "По имени" },
];

export type ResumeFilters = {
  q: string;
  position: string;
  experience: ExperienceChip;
  region: string;
  district: string;
  skills: string[];
  onlySaved: boolean;
  /** Только те, кому открыли контакты в HeadHunter AI Search (они здесь, а не в списках найденных HH). */
  contacts: boolean;
  source: string;
  sort: string;
  page: number;
};

export const EMPTY_FILTERS: ResumeFilters = {
  q: "",
  position: "",
  experience: "",
  region: "",
  district: "",
  skills: [],
  onlySaved: false,
  contacts: false,
  source: "",
  sort: "activity",
  page: 1,
};

const MAX_SKILLS = 10;
const CHIPS = new Set<string>(["none", "1", "3", "6"]);

/** Добавить навыки из поля ввода: через запятую, без пустых и повторов (без учёта регистра), не больше 10. */
export function addSkills(list: string[], raw: string): string[] {
  const out = [...list];
  for (const part of raw.split(/[,;\n]/)) {
    const skill = part.trim().replace(/\s+/g, " ");
    if (!skill || out.length >= MAX_SKILLS) continue;
    if (out.some((s) => s.toLowerCase() === skill.toLowerCase())) continue;
    out.push(skill);
  }
  return out;
}

export const removeSkill = (list: string[], skill: string) => list.filter((s) => s.toLowerCase() !== skill.toLowerCase());

/** Сколько фильтров задано (для подписи «Сбросить (N)»); сортировка и страница не считаются. */
export function activeFilters(f: ResumeFilters): number {
  return (
    [f.q, f.position, f.experience, f.region, f.district, f.source].filter((v) => v.trim() !== "").length +
    (f.skills.length > 0 ? 1 : 0) +
    (f.onlySaved ? 1 : 0) +
    (f.contacts ? 1 : 0)
  );
}

/** Строка запроса к GET api/hr/recruitment/resumes: стаж — в месяцах, навыки — повтором skills=. */
export function resumeQuery(f: ResumeFilters, pageSize = 30): string {
  const p = new URLSearchParams();
  const set = (k: string, v: string | number | null) => {
    if (v !== null && String(v).trim() !== "") p.append(k, String(v).trim());
  };
  set("q", f.q);
  set("position", f.position);
  const { min, max } = experienceRange(f.experience);
  set("minExperience", min);
  set("maxExperience", max);
  set("region", f.region);
  set("district", f.district);
  for (const s of f.skills) set("skills", s);
  if (f.onlySaved) p.set("onlySaved", "true");
  if (f.contacts) p.set("contacts", "true");
  set("source", f.source);
  if (f.sort && f.sort !== "activity") p.set("sort", f.sort);
  if (f.page > 1) p.set("page", String(f.page));
  p.set("pageSize", String(pageSize));
  return `?${p.toString()}`;
}

type ParamsLike = { get(name: string): string | null; getAll(name: string): string[] };

/** Фильтры из адреса страницы (?q=&position=&exp=3&region=&district=&skill=&skill=&saved=1&contacts=1&source=&sort=&page=). */
export function filtersFromParams(params: ParamsLike): ResumeFilters {
  const exp = params.get("exp") ?? "";
  const page = Number(params.get("page"));
  return {
    q: params.get("q") ?? "",
    position: params.get("position") ?? "",
    experience: (CHIPS.has(exp) ? exp : "") as ExperienceChip,
    region: params.get("region") ?? "",
    district: params.get("district") ?? "",
    skills: addSkills([], params.getAll("skill").join(",")),
    onlySaved: params.get("saved") === "1",
    contacts: params.get("contacts") === "1",
    source: params.get("source") ?? "",
    sort: SORTS.some((s) => s.code === params.get("sort")) ? (params.get("sort") as string) : "activity",
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** Адрес страницы по фильтрам — чтобы поиском можно было поделиться и вернуться к нему кнопкой «Назад». */
export function filtersToParams(f: ResumeFilters, tab: "base" | "hh" = "base"): string {
  const p = new URLSearchParams();
  if (tab === "hh") p.set("tab", "hh");
  const set = (k: string, v: string) => {
    if (v.trim() !== "") p.append(k, v.trim());
  };
  set("q", f.q);
  set("position", f.position);
  set("exp", f.experience);
  set("region", f.region);
  set("district", f.district);
  for (const s of f.skills) set("skill", s);
  if (f.onlySaved) p.set("saved", "1");
  if (f.contacts) p.set("contacts", "1");
  set("source", f.source);
  if (f.sort !== "activity") set("sort", f.sort);
  if (f.page > 1) p.set("page", String(f.page));
  const s = p.toString();
  return s ? `?${s}` : "";
}

export type HhSearchForm = {
  keywords: string;
  position: string;
  skills: string[];
  experience: ExperienceChip;
  region: string;
  district: string;
  vacancyId: string;
};

/** Тело POST resumes/hh-search: пустые поля — null; HH ищет по тексту, поэтому нужны слова, должность или навыки. */
export function hhSearchBody(f: HhSearchForm, page = 0) {
  const text = (v: string) => (v.trim() === "" ? null : v.trim());
  return {
    keywords: text(f.keywords),
    position: text(f.position),
    skills: f.skills.length > 0 ? f.skills : null,
    experience: f.experience === "" ? null : f.experience,
    region: text(f.region),
    district: text(f.district),
    vacancyId: f.vacancyId === "" ? null : f.vacancyId,
    page,
  };
}

export const hhFormReady = (f: HhSearchForm) => f.keywords.trim() !== "" || f.position.trim() !== "" || f.skills.length > 0;

/** Форма HH из фильтров «Нашей базы»: перенести поиск одной кнопкой. */
export const hhFormFrom = (f: ResumeFilters, vacancyId = ""): HhSearchForm => ({
  keywords: f.q,
  position: f.position,
  skills: f.skills,
  experience: f.experience,
  region: f.region,
  district: f.district,
  vacancyId,
});

/** Стаж для перевода: «{y} г. {m} мес.» с подстановкой; 0 — «без опыта»; нет данных — null. */
export function experienceShort(months: number | null | undefined): { key: string; vars?: Record<string, number> } | null {
  if (months == null) return null;
  if (months <= 0) return { key: "без опыта" };
  const y = Math.floor(months / 12);
  const m = months % 12;
  return y > 0 ? (m > 0 ? { key: "{y} г. {m} мес.", vars: { y, m } } : { key: "{y} г.", vars: { y } }) : { key: "{m} мес.", vars: { m } };
}

/** Состояние HH для вкладки: ok — можно искать; иначе — что показать и куда вести. */
export type HhGate = { ok: true } | { ok: false; reason: "not_connected" | "no_access" | "quota" | "read_only"; message: string };

export type HhStatus = { connected: boolean; enabled: boolean; canSearch: boolean | null; searchesLeftToday: number; canManage: boolean; message: string | null };

export function hhGate(s: HhStatus): HhGate {
  if (!s.connected || !s.enabled)
    return { ok: false, reason: "not_connected", message: s.message ?? "HH.uz не подключён. Подключите его в «Настройки → Интеграции → HR → HH.uz»." };
  if (s.canSearch === false)
    return { ok: false, reason: "no_access", message: s.message ?? "У аккаунта работодателя на HH нет доступа к поиску по базе резюме." };
  if (s.searchesLeftToday <= 0) return { ok: false, reason: "quota", message: s.message ?? "Лимит поисков в HH на сегодня исчерпан." };
  if (!s.canManage) return { ok: false, reason: "read_only", message: s.message ?? "Искать в HH может HR с правом «Подбор персонала: управление»." };
  return { ok: true };
}

/** Где подключается HH.uz: «Настройки → Интеграции → HR». */
export const HH_SETTINGS_HREF = "/settings/integrations/hr/hh";

/** Итог ручного поиска HH: статус сервера → тон сообщения. */
export const hhResultTone = (status: string): "ok" | "warn" | "bad" =>
  status === "ok" ? "ok" : status === "failed" ? "bad" : "warn";

/** Подсказки, отсутствующие среди выбранного: для datalist навыков. */
export const skillSuggestions = (all: string[], chosen: string[], typed: string) => {
  const t = typed.trim().toLowerCase();
  return all.filter((s) => !chosen.some((c) => c.toLowerCase() === s.toLowerCase()) && (t === "" || s.toLowerCase().includes(t))).slice(0, 20);
};

/** Длина комментария к кандидату (как на сервере). */
export const COMMENT_MAX = 4000;

const shortDate = (iso: string) =>
  new Date(iso).toLocaleString("ru-RU", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" });

/** «изменил {who}, {date}»; автор неизвестен (система, старые данные) — «изменён {date}»; даты нет — null. */
export function commentMeta(updatedAt: string | null, updatedBy: string | null): { key: string; vars: Record<string, string> } | null {
  if (!updatedAt) return null;
  const date = shortDate(updatedAt);
  return updatedBy ? { key: "изменил {who}, {date}", vars: { who: updatedBy, date } } : { key: "изменён {date}", vars: { date } };
}

/** Лента комментариев: сколько живых (не удалённых) и последний из них — для строки списка после добавления, правки или удаления. */
export function feedSummary(
  rows: { author: string; text: string; createdAt: string; deleted: boolean; vacancy?: string | null }[],
): { count: number; last: { author: string; text: string; at: string; vacancy: string | null } | null } {
  const live = rows.filter((r) => !r.deleted);
  const last = live.reduce<(typeof live)[number] | null>((a, r) => (a === null || r.createdAt >= a.createdAt ? r : a), null);
  return { count: live.length, last: last ? { author: last.author, text: last.text, at: last.createdAt, vacancy: last.vacancy ?? null } : null };
}

/** Что сделал «Первичный звонок пройден»: текст для перевода; {vacancy} — вакансия, {stage} — этап (подпись подставляет экран). */
export function primaryCallNotice(r: { addedToBase: boolean; applicationCreated: boolean; reopened: boolean; alreadyRecorded: boolean }): string[] {
  if (r.alreadyRecorded) return ["Первичный звонок по «{vacancy}» уже отмечен — кандидат в подборе, этап «{stage}»."];
  const out: string[] = [];
  if (r.addedToBase) out.push("Кандидат добавлен в базу OneBase.");
  out.push(
    r.applicationCreated
      ? "Создан отклик на «{vacancy}»: источник HeadHunter, этап «Новые» — кандидат в Kanban «Кандидаты → HeadHunter»."
      : r.reopened
        ? "Отклик на «{vacancy}» возвращён в работу на этап «Новые»."
        : "Отклик на «{vacancy}» уже в работе (этап «{stage}») — звонок записан в историю.",
  );
  return out;
}

/** Вакансия для первичного звонка по умолчанию: выбранная оценка, если вакансия открыта; иначе единственная открытая; иначе — выбрать. */
export function primaryCallVacancy(matchVacancyId: string | null | undefined, open: { id: string }[]): string {
  if (matchVacancyId && open.some((v) => v.id === matchVacancyId)) return matchVacancyId;
  return open.length === 1 ? open[0].id : "";
}
