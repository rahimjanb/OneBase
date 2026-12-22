// HR → «Оргструктура» → «Штат и норматив»: типы ответа /api/hr/org/staffing и чистые помощники экрана (подписи ячеек норматива, фильтры,
// группы по PM, итоги показанных строк, проверка ввода, «сверх норматива» при открытии ставки, сводка «по факту»). Модуль без «@/»-импортов —
// его проверяет node --test src/lib/hr-staffing.test.mjs.
import type { T } from "../i18n/core.ts";

export type StaffingRole = "svr" | "tp_candy" | "tp_twizos";
export const ROLES: readonly StaffingRole[] = ["svr", "tp_candy", "tp_twizos"];

/**
 * Должность участка: norm — норматив; slots — ставок в штатке (без замороженных и снятых по нормативу); busy — занято (в наличии, на замену,
 * стажировка); vacancies — открытые вакансии; replacing — работают, но ищем замену; gap — нет ставки до норматива; cut — вакантных ставок
 * снято по нормативу; over — занятых сверх норматива.
 */
export type RoleStat = { norm: number; slots: number; busy: number; vacancies: number; replacing: number; gap: number; cut: number; over: number };

/** Агент Linko за 30 дней: linkoUserId — он же «код CRM» штатки; type — tp или svr; inStaff — есть в штатке; job — должность Linko, если не «агент». */
export type StaffingAgent = {
  linkoUserId: number;
  name: string;
  type: "tp" | "svr";
  orders: number;
  kg: number;
  kgMonth: number;
  lastOrder: string | null;
  active: boolean;
  inStaff: boolean;
  job: string | null;
};

/** Ставка ТП «работает» по штатке, но у человека нет заказов в Linko за 30 дней. */
export type SilentSlot = { code: string; role: StaffingRole; personName: string | null; linkoUserId: number };

export type StaffingRow = {
  regionId: string;
  title: string;
  dealer: string | null;
  pmId: string | null;
  pmTitle: string | null;
  pmPerson: string | null;
  svr: RoleStat;
  tpCandy: RoleStat;
  tpTwizos: RoleStat;
  norm: number;
  slots: number;
  busy: number;
  vacancies: number;
  replacing: number;
  gap: number;
  tpBusy: number;
  /** ТП по факту — агенты с заказом в Linko за 30 дней; null — филиал не сопоставлен или данных Linko нет. */
  linkoTp: number | null;
  linkoBranches: string[];
  agents: StaffingAgent[];
  silent: SilentSlot[];
  canOpenSlots: boolean;
};

export type StaffingTotals = {
  regions: number;
  svr: RoleStat;
  tpCandy: RoleStat;
  tpTwizos: RoleStat;
  norm: number;
  slots: number;
  busy: number;
  vacancies: number;
  replacing: number;
  gap: number;
  tpBusy: number;
  linkoTp: number | null;
};

export type NormLog = { at: string; by: string | null; regionId: string; region: string; role: StaffingRole; from: number; to: number };

/** scope: all — HR, все участки; rm — свои участки РМ. canEditNorm — норматив правит HR; canOpenSlots — «+ ставка» (HR и РМ своих участков). */
export type Staffing = {
  scope: "all" | "rm";
  canEditNorm: boolean;
  canOpenSlots: boolean;
  linkoAvailable: boolean;
  linkoFrom: string;
  linkoTo: string;
  rows: StaffingRow[];
  totals: StaffingTotals;
  history: NormLog[];
};

export type StaffingOpened = { codes: string[]; staffing: Staffing };

export type StaffingFilter = "all" | "gap" | "vacancies" | "over";

/** Предел норматива и сколько ставок можно открыть за раз (как на сервере). */
export const MAX_NORM = 999;
export const MAX_OPEN = 10;

const same: T = (text, vars) => (vars ? text.replace(/\{(\w+)\}/g, (m, k: string) => (k in vars ? String(vars[k]) : m)) : text);
const ruPlural = new Intl.PluralRules("ru-RU");
const pick = (n: number, one: string, few: string, many: string) => {
  const k = ruPlural.select(n);
  return k === "one" ? one : k === "few" ? few : many;
};

const ROLE_LABEL: Record<StaffingRole, string> = { svr: "СВР", tp_candy: "ТП кондитерка", tp_twizos: "ТП Twizos" };
export const roleLabel = (role: string, t: T = same) => (role in ROLE_LABEL ? t(ROLE_LABEL[role as StaffingRole]) : role);

/** Показатели должности строки. */
export const statOf = (r: Pick<StaffingRow, "svr" | "tpCandy" | "tpTwizos">, role: StaffingRole): RoleStat =>
  role === "svr" ? r.svr : role === "tp_candy" ? r.tpCandy : r.tpTwizos;

export type NotePart = { text: string; tone: "plain" | "bad" | "warn" | "muted" };

/**
 * Подпись под нормативом (как в «Полевом контроле»): «ставок 16 · занято 14 · вак. 2 · нет ставки 1 · снято по нормативу 1 · сверх норматива 2».
 * Нули после «занято» не показываются; ставок нет и снятых нет — пусто.
 */
export function noteParts(s: RoleStat, t: T = same): NotePart[] {
  if (s.slots === 0 && s.cut === 0 && s.gap === 0) return [];
  const parts: NotePart[] = [
    { text: t("ставок {n}", { n: s.slots }), tone: "plain" },
    { text: t("занято {n}", { n: s.busy }), tone: "plain" },
  ];
  if (s.vacancies > 0) parts.push({ text: t("вак. {n}", { n: s.vacancies }), tone: "plain" });
  if (s.replacing > 0) parts.push({ text: t("на замену {n}", { n: s.replacing }), tone: "warn" });
  if (s.gap > 0) parts.push({ text: t("нет ставки {n}", { n: s.gap }), tone: "bad" });
  if (s.cut > 0) parts.push({ text: t("снято по нормативу {n}", { n: s.cut }), tone: "muted" });
  if (s.over > 0) parts.push({ text: t("сверх норматива {n}", { n: s.over }), tone: "warn" });
  return parts;
}

const sumStat = (list: RoleStat[]): RoleStat =>
  list.reduce(
    (a, s) => ({
      norm: a.norm + s.norm,
      slots: a.slots + s.slots,
      busy: a.busy + s.busy,
      vacancies: a.vacancies + s.vacancies,
      replacing: a.replacing + s.replacing,
      gap: a.gap + s.gap,
      cut: a.cut + s.cut,
      over: a.over + s.over,
    }),
    { norm: 0, slots: 0, busy: 0, vacancies: 0, replacing: 0, gap: 0, cut: 0, over: 0 },
  );

/** Итоги строк — как на сервере; ТП по факту — null, если Linko недоступен. */
export function totalsOf(rows: StaffingRow[], linko: boolean): StaffingTotals {
  const sum = (f: (r: StaffingRow) => number) => rows.reduce((s, r) => s + f(r), 0);
  return {
    regions: rows.length,
    svr: sumStat(rows.map((r) => r.svr)),
    tpCandy: sumStat(rows.map((r) => r.tpCandy)),
    tpTwizos: sumStat(rows.map((r) => r.tpTwizos)),
    norm: sum((r) => r.norm),
    slots: sum((r) => r.slots),
    busy: sum((r) => r.busy),
    vacancies: sum((r) => r.vacancies),
    replacing: sum((r) => r.replacing),
    gap: sum((r) => r.gap),
    tpBusy: sum((r) => r.tpBusy),
    linkoTp: linko ? sum((r) => r.linkoTp ?? 0) : null,
  };
}

/** Есть ли у участка занятые ставки сверх норматива. */
export const hasOver = (r: StaffingRow) => ROLES.some((role) => statOf(r, role).over > 0);

const clean = (s: string) => s.toLowerCase().replace(/ё/g, "е").replace(/[«»"'’`]/g, "").replace(/\s+/g, " ").trim();

/** Фильтр «Все / Не хватает ставок / С вакансиями / Сверх норматива» и поиск по участку, дилеру и PM; порядок строк не меняется. */
export function filterStaffing(rows: StaffingRow[], filter: StaffingFilter, query: string): StaffingRow[] {
  const q = clean(query);
  return rows.filter(
    (r) =>
      (filter === "all" || (filter === "gap" ? r.gap > 0 : filter === "vacancies" ? r.vacancies > 0 : hasOver(r))) &&
      (q.length === 0 || [r.title, r.dealer, r.pmTitle, r.pmPerson].some((v) => v && clean(v).includes(q))),
  );
}

export const filterCounts = (rows: StaffingRow[]): Record<StaffingFilter, number> => ({
  all: rows.length,
  gap: rows.filter((r) => r.gap > 0).length,
  vacancies: rows.filter((r) => r.vacancies > 0).length,
  over: rows.filter(hasOver).length,
});

export type PmGroup = { key: string; title: string | null; person: string | null; rows: StaffingRow[] };

/** Группы по PM в порядке строк (порядок «Оргструктуры»); участок без PM — своя группа. */
export function groupByPm(rows: StaffingRow[]): PmGroup[] {
  const groups: PmGroup[] = [];
  for (const r of rows) {
    const key = r.pmId ?? "";
    const last = groups[groups.length - 1];
    if (last && last.key === key) last.rows.push(r);
    else groups.push({ key, title: r.pmTitle, person: r.pmPerson, rows: [r] });
  }
  return groups;
}

/** Подпись PM: «PM 1 · Аваз»; без PM — null. */
export const pmLine = (g: { title: string | null; person: string | null }) => [g.title, g.person].filter(Boolean).join(" · ") || null;

/** Норматив из поля ввода: целое от 0 до 999 (пробелы по краям — можно); иначе null. */
export function parseNorm(text: string): number | null {
  const v = text.trim();
  if (!/^\d{1,3}$/.test(v)) return null;
  const n = Number(v);
  return n <= MAX_NORM ? n : null;
}

/** «Сколько ставок открыть»: целое 1–10; иначе null. */
export function parseOpenCount(text: string): number | null {
  const v = text.trim();
  if (!/^\d{1,2}$/.test(v)) return null;
  const n = Number(v);
  return n >= 1 && n <= MAX_OPEN ? n : null;
}

/** Сколько из открываемых ставок окажутся сверх норматива — их сразу снимет норматив, пока HR его не поднимет. */
export const beyondNorm = (s: Pick<RoleStat, "norm" | "slots">, count: number) => Math.max(0, Math.min(count, s.slots + count - s.norm));

/** Участок для «+ ставки» по умолчанию: первый свой, где не хватает ставок; иначе первый свой. */
export function defaultOpenRegion(rows: StaffingRow[]): { regionId: string; role: StaffingRole } | null {
  const own = rows.filter((r) => r.canOpenSlots);
  const withGap = own.find((r) => r.gap > 0);
  const row = withGap ?? own[0];
  if (!row) return null;
  return { regionId: row.regionId, role: ROLES.find((role) => statOf(row, role).gap > 0) ?? "tp_candy" };
}

/** Сводка «Агенты по факту» участка: ТП по факту, из них в штатке и не в штатке; в штатке работают, но заказов нет. */
export function factSummary(r: Pick<StaffingRow, "agents" | "silent" | "linkoTp">) {
  const tp = r.agents.filter((a) => a.type === "tp");
  return {
    fact: r.linkoTp,
    inStaff: tp.filter((a) => a.inStaff).length,
    notInStaff: tp.filter((a) => !a.inStaff).length,
    silent: r.silent.length,
    svr: r.agents.length - tp.length,
  };
}

/** «4 участка». */
export const regionsLabel = (n: number, t: T = same) => t(pick(n, "{n} участок", "{n} участка", "{n} участков"), { n });

/** «Открыта 1 ставка: U01-K17» / «Открыто 2 ставки: U01-K17, U01-K18». */
export const openedLabel = (codes: string[], t: T = same) =>
  t(pick(codes.length, "Открыта {n} ставка: {codes}", "Открыто {n} ставки: {codes}", "Открыто {n} ставок: {codes}"), { n: codes.length, codes: codes.join(", ") });

/** Процент: занято ÷ норматив (не больше 100); норматива нет — null. */
export const coverPct = (norm: number, busy: number): number | null => (norm > 0 ? Math.round(Math.min(1, busy / norm) * 100) : null);
