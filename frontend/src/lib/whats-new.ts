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
  | "officeLocation";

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
  version: "2026-12-14",
  date: "2026-12-14",
  steps: [
    {
      id: "agent-route",
      title: "Маршрут и GPS",
      tag: "new",
      icon: "gpsRoute",
      color: "accent",
      heading: "Где был ТП и во сколько — на карте",
      description:
        "У каждого ТП — вкладка «Маршрут и GPS»: визиты дня на карте по порядку и со временем отметки, пропуски и место оформления заказа. Рядом — хронология до секунды, таблица точек, сводка за неделю или месяц.",
      descriptionShort: "Визиты дня на карте по порядку и со временем, пропуски и GPS заказов.",
      bullets: [
        "Заказ дальше 300 м от точки — «Далеко от точки»",
        "«Сравнить с днём» — два дня рядом",
        "Чего нет в Linko — «Нет данных», без догадок",
        "Проверка сопоставления ТП и точек — в настройках Linko",
      ],
      path: ["Продажи", "Агенты", "Карточка ТП", "Маршрут и GPS"],
      route: "/sales/agents",
      alt: "Карта дня ТП: пронумерованные визиты, пропущенная точка и место заказа",
      need: { section: "/sales", salesLevels: ["Organization", "Rm", "Supervisor"] },
    },
    {
      id: "primary-reconcile",
      title: "Сверка с Linko",
      tag: "new",
      icon: "reconcile",
      color: "violet",
      heading: "Первичка: Linko сверяется с таблицей ГП",
      description:
        "Блок «Сверка с Linko» сравнивает перемещения «Завод → склад региона» в Linko с таблицей отгрузок дилерам (ГП): по регионам и по каждому товару, в килограммах и в сумах. Сразу видно, где разница, в какие дни была отгрузка и что ещё в пути.",
      descriptionShort: "Linko и таблица ГП по регионам и товарам: кг, сумы и разница.",
      bullets: [
        "Дни отгрузки в Linko и в первичке — рядом",
        "«В пути» и возвраты — отдельными столбцами",
        "Сверка по весу и артикулу товара",
        "Тот же блок — на странице «Первичка»",
      ],
      path: ["Продажи", "Первичка", "Республика"],
      route: "/sales/primary/republic",
      alt: "Таблица сверки: регион, кг Linko, кг первички и разница",
      need: { section: "/sales", salesLevels: ["Organization"] },
    },
    {
      id: "month-pace",
      title: "Прогноз по ходу месяца",
      tag: "improved",
      icon: "monthPace",
      color: "ok",
      heading: "Прогноз учитывает день месяца",
      description:
        "Прогноз и «должно быть к дате» считаются по обычному ходу месяца: в начале месяца и по воскресеньям продают меньше. В первые дни вместо красного — «Начало месяца — рано судить», а погрешность прогноза сужается к концу месяца.",
      descriptionShort: "Без ложной тревоги в начале месяца; прогноз с погрешностью.",
      bullets: [
        "Этап: начало, середина или конец месяца",
        "Прогноз на конец месяца — с погрешностью ±",
        "Красный — только если отстаём даже с запасом",
      ],
      path: ["Продажи", "Вторичка"],
      route: "/sales",
      alt: "Полоса выполнения плана: факт, «должно быть к дате» и прогноз с погрешностью",
      need: { section: "/sales" },
    },
    {
      id: "plan-sources",
      title: "План РОП и «Завод»",
      tag: "new",
      icon: "planSources",
      color: "warn",
      heading: "Планы РОП и «Завод» — из Google-таблиц",
      description:
        "План РОП и план «Завод» подтягиваются из Google-таблиц через «Источники данных» по расписанию. Переключатель «План РОП / План «Завод»» на вторичке, в республике, у РМ и в регионе показывает выполнение по выбранному плану.",
      descriptionShort: "Оба плана — из Google-таблиц; переключатель на страницах вторички.",
      bullets: [
        "Итоги «Завода» по категориям раскладываются по регионам",
        "Закрытые месяцы — с планом, даже если филиал Linko переименован",
        "Узбекские ў, қ, ғ, ҳ в именах дилеров не мешают",
      ],
      path: ["Продажи", "Вторичка", "План «Завод»"],
      route: "/sales?plan=factory",
      alt: "Переключатель «План РОП / План «Завод»» над выполнением плана",
      need: { section: "/sales", salesLevels: ["Organization", "Rm"] },
    },
    {
      id: "plan-units",
      title: "План в кг и в сумах",
      tag: "improved",
      icon: "planUnits",
      color: "cyan",
      heading: "План в кг — без сумм, план в сумах — рядом",
      description:
        "Сумма, записанная в Linko в весовой план ТП, больше не превращается в миллионы «кг»: такой план не входит в кг и помечается. Под планом в кг — план в сумах. ТП с планом только в сумах считаются по выручке, а не «Без плана».",
      descriptionShort: "Суммы не попадают в план в кг; ТП с планом в сумах — с планом.",
      bullets: [
        "Пометка: у скольких ТП в весе стоит сумма",
        "«Выручка / план» в «Команде ТП»",
        "В карточке ТП — «План по выручке»",
        "Цвет — по прогнозу, у закрытого месяца — по факту",
      ],
      path: ["Продажи", "Вторичка", "Выполнение плана"],
      route: "/sales",
      alt: "Выполнение плана: строка в кг и под ней план в сумах",
      need: { section: "/sales" },
    },
    {
      id: "kanban",
      title: "Kanban подбора",
      tag: "new_section",
      icon: "kanban",
      color: "ok",
      heading: "Весь найм — на одной доске",
      description:
        "Девять колонок от заявки на вакансию до найма — с ожиданием отклика, решением, оффером и стажировкой. Карточка сама переходит дальше после оценки AI, приглашения и итога собеседования. Обращения без вакансии — в «Неразобранных».",
      descriptionShort: "Девять этапов найма с перепиской, офферами и стажировками.",
      bullets: [
        "В карточке — переписка, комментарии и история",
        "«Взять под ручное управление» — ведёт HR, AI молчит",
        "Офферы и стажировки с итогом",
        "Конверсии, дни до найма и доля отказов",
      ],
      path: ["HR", "Подбор", "Kanban"],
      route: "/hr/recruitment/kanban",
      alt: "Доска подбора: колонки этапов с карточками кандидатов",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "ai-qualification",
      title: "AI-рекрутер: отбор",
      tag: "improved",
      icon: "qualification",
      color: "violet",
      heading: "Сначала вопросы — потом приглашение",
      description:
        "AI-рекрутер зовёт на собеседование, только когда узнал главное: опыт по роли, регион и ожидания по зарплате. Выбрал кандидат другую вакансию — спрашивает по ней. Зарплату называет по условиям вакансии, на новый день здоровается заново.",
      descriptionShort: "Приглашение — только после главных вопросов; зарплата — по вакансии.",
      bullets: [
        "«Квалификация» в карточке: что известно и чего не хватает",
        "Голосовые сообщения — расшифровываются в текст",
        "Фото кандидата из Telegram",
        "Время собеседования — ближайшее свободное по календарю",
      ],
      path: ["HR", "Подбор", "Диалоги Telegram"],
      route: "/hr/recruitment/telegram",
      alt: "Карточка квалификации: опыт, регион и зарплата отмечены",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "ai-conversation",
      title: "AI-рекрутер: общение",
      tag: "improved",
      icon: "recruiterTalk",
      color: "cyan",
      heading: "Пишет как внимательный рекрутер",
      description:
        "На несколько сообщений подряд — один ответ. На «Хорошо, спасибо» AI не пишет лишнего, язык не скачет от «ок» и пересланного текста. Зарплата — вилкой из вакансии, без обещаний максимума. В журнале — «Почему» и «На основе».",
      descriptionShort: "Один ответ на серию сообщений, вилка зарплаты, без лишних сообщений.",
      bullets: [
        "До приглашения — 3–5 вопросов, не допрос",
        "Два ближайших времени собеседования на выбор",
        "Регион работы — из данных вакансии",
        "«Без ответа» в журнале — AI решил подождать",
      ],
      path: ["HR", "Подбор", "Диалоги Telegram"],
      route: "/hr/recruitment/telegram",
      alt: "Переписка: три сообщения кандидата подряд и один ответ рекрутера",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "office-location",
      title: "Локация офиса",
      tag: "new",
      icon: "officeLocation",
      color: "warn",
      heading: "Адрес офиса — ссылкой и точкой на карте",
      description:
        "Когда кандидат спрашивает, где офис, и в подтверждении записи на собеседование AI присылает адрес, ссылку на Яндекс Карты и точку Telegram — её можно открыть в навигаторе. В подтверждении написано и то, кто проводит собеседование.",
      descriptionShort: "Адрес, ссылка на карту и точка Telegram — в подтверждении записи.",
      bullets: [
        "Напоминание за сутки и перенос — тоже со ссылкой",
        "У вакансии может быть своя точка",
        "Онлайн и по телефону — без карты",
      ],
      path: ["HR", "Подбор", "Настройки"],
      route: "/hr/recruitment/settings",
      alt: "Сообщение кандидату: адрес офиса, ссылка на карту и точка",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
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
