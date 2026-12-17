// Окно «Что нового» после обновления 1Base: содержимое релиза и правила показа. Тексты — по-русски, перевод — словарь i18n/uz/whatsNew.ts
// (интерфейс переводит их через t). Окно — components/whats-new/WhatsNew.tsx; отметку «просмотрено» хранит сервер (POST /api/auth/whats-new).
// Тест: node --test src/lib/whats-new.test.mjs.
import { canOpen } from "./navigation.ts";
import type { SalesScopeLevel } from "./sales/access.ts";

export type WhatsNewTag = "new_section" | "new" | "improved";
export type WhatsNewColor = "violet" | "accent" | "ok" | "warn" | "cyan";
export type WhatsNewIcon =
  | "battle"
  | "salesData"
  | "agentDay"
  | "assortment"
  | "forecast"
  | "screening"
  | "recipients"
  | "hhSearch"
  | "matchScore"
  | "hhCard"
  | "contacts"
  | "questions"
  | "interview"
  | "intents"
  | "shipments"
  | "skuDmp"
  | "outstock"
  | "agentsKpi"
  | "vacancySync"
  | "resume"
  | "pulse"
  | "orgStructure"
  | "replacements"
  | "orgVacancies"
  | "staffing"
  | "hhRefresh"
  | "freshness"
  | "telegramHr"
  | "weeklyPdf"
  | "gpsRoute"
  | "reconcile"
  | "monthPace"
  | "planSources"
  | "planUnits"
  | "kanban"
  | "qualification"
  | "recruiterTalk"
  | "officeLocation"
  | "myDepartment"
  | "dismissals"
  | "productionPlan"
  | "productionShifts"
  | "materialNeeds"
  | "substitutes"
  | "outputCheck"
  | "productionDashboard"
  | "productionSettings"
  | "workTime"
  | "planLag"
  | "myTeam"
  | "teamPicker"
  | "periodStats"
  | "returns"
  | "weekCompare"
  | "regionsTotal"
  | "ordersCalendar";

/**
 * Кому видна карточка: раздел меню (canOpen), любое из прав, «ИИ-агенты» (отделы, агентами которых управляет пользователь) и уровень охвата
 * «Продаж» (salesLevels; нет охвата — «Organization»: вся организация). Охват нужен, чтобы РМ и ТП не видели карточек страниц, закрытых им.
 */
export type WhatsNewNeed = { section?: string; anyOf?: string[]; agents?: boolean; salesLevels?: SalesScopeLevel[] };

export type WhatsNewStep = {
  id: string;
  /** Короткое имя — список шагов слева. */
  title: string;
  tag: WhatsNewTag;
  /** Иконка шага и схема превью (без данных: только подписи и формы). */
  icon: WhatsNewIcon;
  color: WhatsNewColor;
  heading: string;
  description: string;
  /** Описание на телефоне — короче. */
  descriptionShort: string;
  bullets: string[];
  /** «Где найти»: последний чип — ссылка на route. */
  path: string[];
  route: string;
  /** Подпись превью для экранного диктора. */
  alt: string;
  need: WhatsNewNeed;
};

export type WhatsNewRelease = {
  /** Ключ «показано / не показано»: дата релиза, второе обновление за день — «2026-11-13.2» (сервер: WhatsNew.Normalize). */
  version: string;
  /** День релиза (Ташкент): пользователям, созданным с этого дня, окно не показывается — для них всё и так новое. */
  date: string;
  steps: WhatsNewStep[];
};

export const TAG_LABEL: Record<WhatsNewTag, string> = { new_section: "Новый раздел", new: "Новое", improved: "Улучшено" };

/** Текущий релиз. Новый релиз — новая версия и свои шаги: окно появится у всех ещё раз. Прошлые релизы — в docs/whats-new.md. */
export const CURRENT_RELEASE: WhatsNewRelease = {
  version: "2026-12-18",
  date: "2026-12-18",
  steps: [
    {
      id: "sales-worktime",
      title: "Рабочее время ТП",
      tag: "new_section",
      icon: "workTime",
      color: "accent",
      heading: "Рабочий день ТП — по визитам Linko",
      description:
        "Графики смен ТП с историей изменений. Начало дня — первый визит в Linko, окончание — последний визит после конца смены. Опоздания, ранний уход и переработку считает сервер, таблица дня — по всем ТП вашего охвата.",
      descriptionShort: "Графики ТП, начало и конец дня по визитам Linko, опоздания и ранний уход.",
      bullets: [
        "График — сразу нескольким ТП, с нужной даты",
        "Исправление руководителя — с причиной и историей",
        "Отчёт за период и выгрузка в Excel",
        "Уведомления: «не начал день» и «ранний уход»",
      ],
      path: ["Продажи", "Рабочее время"],
      route: "/sales/worktime",
      alt: "Таблица дня: смена, начало и окончание по визитам Linko, опоздания",
      need: { section: "/sales", salesLevels: ["Organization", "Rm", "Supervisor"] },
    },
    {
      id: "plan-execution",
      title: "Выполнение плана",
      tag: "new",
      icon: "planLag",
      color: "warn",
      heading: "Кто отстаёт от плана — регионы и ТП",
      description:
        "Новая вкладка после «Вторички»: план, факт, план на сегодня, отставание и прогноз по каждому региону, а внутри — по его ТП. Минус — отстаём, плюс — опережаем. Рабочие дни — пн–сб без праздников.",
      descriptionShort: "План, факт, отставание и прогноз по регионам и их ТП.",
      bullets: [
        "Сколько продавать в день, чтобы успеть",
        "Цвет по прогнозу: зелёный, жёлтый, красный",
        "кг или сумы, фильтр по региону и ТП",
        "Копирование и Excel",
      ],
      path: ["Продажи", "Выполнение плана"],
      route: "/sales/plan-execution",
      alt: "Таблица регионов: план, факт, отставание и прогноз",
      need: { section: "/sales", salesLevels: ["Organization", "Rm"] },
    },
    {
      id: "my-team",
      title: "Моя команда",
      tag: "new",
      icon: "myTeam",
      color: "violet",
      heading: "Супервайзеру — своя команда ТП",
      description:
        "Главная страница супервайзера: ТП команды, их продажи, план и АКБ за месяц, аналитика за период, категории, ваш KPI из Linko и точки, которые ещё не купили. Если ТП команды отмечены в настройках — видны только они.",
      descriptionShort: "ТП команды, продажи, план, АКБ и ваш KPI из Linko — на одной странице.",
      bullets: ["Таблица «Команда ТП» — сразу под плитками", "Ваш KPI супервайзера из Linko", "«Ещё не купили» и «Новые точки» команды"],
      path: ["Продажи", "Моя команда"],
      route: "/sales/team",
      alt: "Страница команды: плитки месяца, таблица ТП и KPI супервайзера",
      need: { section: "/sales", salesLevels: ["Supervisor"] },
    },
    {
      id: "supervisor-team",
      title: "Команда супервайзера",
      tag: "new",
      icon: "teamPicker",
      color: "cyan",
      heading: "Супервайзер видит только своих ТП",
      description:
        "В окне пользователя у роли «Супервайзер продаж» — блок «Команда супервайзера»: кто он в Linko и галочки по ТП. Отмечены ТП — в «Продажах» и аналитике он видит только их и себя; не отмечены — все ТП регионов, как раньше.",
      descriptionShort: "Галочки по ТП в окне пользователя: супервайзер видит только свою команду.",
      bullets: ["Два супервайзера в одном регионе — у каждого свои ТП", "«Все ТП региона» — одной галочкой", "Его KPI из Linko — на его странице"],
      path: ["Настройки", "Пользователи и роли"],
      route: "/settings/users",
      alt: "Окно пользователя: супервайзер в Linko и ТП команды галочками",
      need: { anyOf: ["users.manage"] },
    },
    {
      id: "agent-period",
      title: "Аналитика за период",
      tag: "improved",
      icon: "periodStats",
      color: "ok",
      heading: "Карточка ТП: показатели за любой период",
      description:
        "На вкладке «Показатели» карточки ТП — «Аналитика за период»: сегодня, вчера, неделя, месяц или свои даты. Посещённые точки, точки с продажами и без, объём, АКБ от клиентской базы и продажи по категориям с долями.",
      descriptionShort: "Сегодня, неделя, месяц или свои даты: точки, объём, АКБ и категории.",
      bullets: [
        "Конверсия в продажи: точки с заказом ÷ посещённые",
        "Категории: тонны, доля, точки и сумма",
        "«У курьера» — войдут в АКБ после доставки",
        "Свои даты — до 92 дней",
      ],
      path: ["Продажи", "Агенты", "Карточка ТП"],
      route: "/sales/agents",
      alt: "Блок «Аналитика за период»: плитки точек, объём, АКБ и категории",
      need: { section: "/sales" },
    },
    {
      id: "agent-returns",
      title: "Возвраты ТП",
      tag: "new",
      icon: "returns",
      color: "warn",
      heading: "Возвраты — прямо в карточке ТП",
      description:
        "В карточке ТП — плитка «Возвраты за месяц», документы возврата с товарами и таблица «Что возвращают» с долей возврата. Это те же возвраты, что вычитаются из факта ТП: видно, откуда разница между отгрузкой и фактом.",
      descriptionShort: "Плитка, документы возврата и «Что возвращают» — в карточке ТП.",
      bullets: ["Документ раскрывается в товары", "Доля возврата — от отгруженного этого товара", "Отгружено − возвраты = факт ТП"],
      path: ["Продажи", "Агенты", "Карточка ТП"],
      route: "/sales/agents",
      alt: "Таблица «Что возвращают»: товар, отгружено, возвращено и доля возврата",
      need: { section: "/sales" },
    },
    {
      id: "category-weeks",
      title: "Неделя к неделе",
      tag: "new",
      icon: "weekCompare",
      color: "accent",
      heading: "Категории: эта неделя против прошлой",
      description:
        "На «Ассортименте» — таблица «Неделя к неделе по категориям»: АКБ, объём в кг, сумма и заказы каждой категории за неделю (пн–вс) рядом с прошлой неделей и изменением в процентах.",
      descriptionShort: "АКБ, кг, сумма и заказы по категориям — к прошлой неделе.",
      bullets: [
        "Недели листаются стрелками",
        "Идущая неделя — против тех же дней прошлой",
        "Строка «Все категории» — без двойного счёта точек",
        "На телефоне — переключатель показателя",
      ],
      path: ["Продажи", "Ассортимент"],
      route: "/sales/assortment",
      alt: "Таблица категорий: АКБ, кг, сумма и заказы двух недель",
      need: { section: "/sales", salesLevels: ["Organization", "Rm", "Supervisor"] },
    },
    {
      id: "regions-total",
      title: "Итого и план на дату",
      tag: "improved",
      icon: "regionsTotal",
      color: "violet",
      heading: "Регионы: «Итого» и план на дату",
      description:
        "В таблице регионов — строка «Итого» и колонки «План на дату», «Отклонение» и «Вып. на дату»: сколько должно быть продано к выбранному дню по кривой месяца. Шапка и «Итого» не уезжают при прокрутке.",
      descriptionShort: "Строка «Итого», план на дату и отклонение в таблице регионов.",
      bullets: ["День плана выбирается над таблицей", "«Итого» — и в копировании, и в Excel", "Сумма строк теперь сходится с итогом"],
      path: ["Продажи", "Вторичка"],
      route: "/sales",
      alt: "Таблица регионов со строкой «Итого» и планом на дату",
      need: { section: "/sales", salesLevels: ["Organization", "Rm", "Supervisor"] },
    },
    {
      id: "calendar-orders",
      title: "Доставлено / Заявки",
      tag: "improved",
      icon: "ordersCalendar",
      color: "cyan",
      heading: "Календарь месяца — и по заявкам",
      description:
        "Над «Календарём месяца» — переключатель «Доставлено / Заявки». «Заявки» — всё, что ТП ввёл, по дню ввода, без отменённых и без возвратов: видно, как шли заказы ещё до доставки.",
      descriptionShort: "Календарь месяца по доставке или по заявкам — по дню ввода.",
      bullets: ["«Доставлено» — как раньше, по дню приёмки", "Таблица календаря пересчитывается сразу", "Переход в регион сохраняет выбор"],
      path: ["Продажи", "Вторичка", "Календарь месяца"],
      route: "/sales",
      alt: "Календарь месяца с переключателем «Доставлено / Заявки»",
      need: { section: "/sales" },
    },
  ],
};

/** Права экрана (screenPermissions — с признаками из /api/auth/me), отделы ИИ-агентов и уровень охвата «Продаж» (null — вся организация). */
export type WhatsNewAccess = { permissions: readonly string[]; agentDepartments?: readonly string[] | null; salesLevel?: SalesScopeLevel | null };

/** Карточка открыта пользователю: нет доступа к разделу — её нет в окне, нумерация шагов пересчитывается. */
export function stepOpen(step: WhatsNewStep, access: WhatsNewAccess): boolean {
  const { section, anyOf, agents, salesLevels } = step.need;
  if (section && !canOpen(section, access.permissions)) return false;
  if (anyOf && !anyOf.some((p) => access.permissions.includes(p))) return false;
  if (agents && !(access.agentDepartments?.length ?? 0)) return false;
  if (salesLevels && !salesLevels.includes(access.salesLevel ?? "Organization")) return false;
  return true;
}

export const visibleSteps = (release: WhatsNewRelease, access: WhatsNewAccess): WhatsNewStep[] => release.steps.filter((s) => stepOpen(s, access));

/** Как на сервере (WhatsNew.Compare): по дню, затем по номеру за день («2026-11-13.2» после «2026-11-13»). */
export function compareVersions(a: string, b: string): number {
  const [dayA, partA = "0"] = a.split(".");
  const [dayB, partB = "0"] = b.split(".");
  return dayA !== dayB ? (dayA < dayB ? -1 : 1) : Number(partA) - Number(partB);
}

/** Окно этой версии уже закрыто (на сервере или в этом браузере; закрыто более новое — тоже). */
export const seenRelease = (seen: string | null | undefined, version: string): boolean => !!seen && compareVersions(seen, version) >= 0;

/** Ключ браузера: свой у каждого пользователя (в одном браузере могут работать двое). */
export const seenKey = (userId: string) => `onebase.whatsNew.seen.${userId}`;

export type WhatsNewUser = { whatsNewSeen?: string | null; createdAt?: string | null };

/**
 * Показать окно самому (не по «Профиль → Что нового»): есть хоть одна открытая пользователю карточка, версия не закрыта ни на сервере, ни в
 * этом браузере (запрос мог не дойти — повторно окно не показывается), и пользователь пришёл до дня релиза (по Ташкенту).
 */
export function shouldShow(release: WhatsNewRelease, user: WhatsNewUser, localSeen: string | null, steps: number): boolean {
  if (steps === 0 || seenRelease(user.whatsNewSeen, release.version) || seenRelease(localSeen, release.version)) return false;
  return !user.createdAt || new Date(user.createdAt).getTime() < new Date(`${release.date}T00:00:00+05:00`).getTime();
}

/** Русское склонение: pluralRu(7, ["нововведение", "нововведения", "нововведений"]) → «нововведений»; по-узбекски форма одна (словарь). */
export function pluralRu(n: number, forms: [string, string, string]): string {
  const mod10 = n % 10;
  const mod100 = n % 100;
  if (mod10 === 1 && mod100 !== 11) return forms[0];
  if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return forms[1];
  return forms[2];
}
