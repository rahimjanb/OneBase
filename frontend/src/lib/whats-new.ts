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
  | "ordersCalendar"
  | "staffNorm"
  | "headcount"
  | "departmentPicker"
  | "openResumes"
  | "aiPause"
  | "salaryKpi"
  | "boardStages"
  | "training"
  | "multiAccount";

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
  version: "2026-12-22",
  date: "2026-12-22",
  steps: [
    {
      id: "hr-staffing",
      title: "Штат и норматив",
      tag: "new_section",
      icon: "staffNorm",
      color: "violet",
      heading: "Штат и норматив по участкам",
      description:
        "Норматив ТП кондитерки, Twizos и СВР по каждому участку, ставки штатки, вакансии и нехватка ставок. Лишние вакансии сверх норматива замораживаются сами. Рядом — сколько ТП реально работает по заказам Linko за 30 дней.",
      descriptionShort: "Норматив ТП и СВР, ставки, вакансии и ТП по факту из Linko.",
      bullets: [
        "Норматив меняет HR — прямо в таблице",
        "«+ ставка»: код, оклад и предупреждение сверх норматива",
        "Фильтры: не хватает ставок, с вакансиями, сверх норматива",
        "РМ видит свои регионы — кнопка на странице «Численность»",
      ],
      path: ["HR", "Штат и норматив"],
      route: "/hr/org/staffing",
      alt: "Таблица участков: норматив, ставки, работают и вакансии по должностям",
      need: { anyOf: ["hr.headcount"] },
    },
    {
      id: "hr-headcount",
      title: "Численность по регионам",
      tag: "new",
      icon: "headcount",
      color: "accent",
      heading: "Нехватка ТП и СВР по регионам",
      description:
        "План и факт ТП и СВР по каждому региону, нехватка, открытые вакансии и итог по компании. Факт своих регионов вводит региональный менеджер, план — HR. Каждое изменение сохраняется в истории.",
      descriptionShort: "План и факт ТП и СВР по регионам, нехватка и вакансии.",
      bullets: [
        "Лишние люди одного региона не закрывают нехватку другого",
        "Кто и когда последний раз вводил факт",
        "Подсказка: сколько ТП работает в Linko",
        "У РМ — вкладка «Численность» в «Продажах»",
      ],
      path: ["HR", "Численность по регионам"],
      route: "/hr/org/headcount",
      alt: "Регионы: план и факт ТП и СВР, нехватка, итог",
      need: { anyOf: ["hr.headcount"] },
    },
    {
      id: "my-department-admin",
      title: "Мой отдел",
      tag: "improved",
      icon: "departmentPicker",
      color: "ok",
      heading: "«Мой отдел» — и у администратора",
      description:
        "Кнопка «Мой отдел» справа в шапке: люди, смены, задания, статистика и кадровые заявки отдела. Руководитель видит свои отделы, администратор — все, со списком «Отдел». Руководителей назначают в «Настройки → Отделы».",
      descriptionShort: "Люди, смены и кадровые заявки отдела; у администратора — все отделы.",
      bullets: [
        "Заявка на вакансию, замену и увольнение — сразу в HR",
        "Пауза, возобновление и закрытие вакансий отдела",
        "Нет руководителя — подсказка, где его назначить",
        "На телефоне — в меню аватара",
      ],
      path: ["Мой отдел"],
      route: "/my-department",
      alt: "Список «Отдел»: администратор выбирает любой отдел",
      need: { section: "/my-department" },
    },
    {
      id: "open-resumes",
      title: "Открытые резюме",
      tag: "new",
      icon: "openResumes",
      color: "cyan",
      heading: "Поиск по всем резюме базы",
      description:
        "Новый раздел «Подбора»: поиск по тексту резюме, должности, навыкам, стажу, городу и району. Вкладка HeadHunter — ручной поиск без платных запросов, найденного можно сохранить в базу OneBase.",
      descriptionShort: "Поиск по резюме базы и ручной поиск HH без платных запросов.",
      bullets: [
        "«Сохранённые» — общая отметка рекрутеров",
        "«Комментарий» к кандидату — в карточке, диалоге и на доске",
        "«Первичный звонок пройден» — кандидат из HH сразу на доске",
      ],
      path: ["HR", "Подбор", "Открытые резюме"],
      route: "/hr/recruitment/resumes",
      alt: "Фильтры поиска и список резюме с отметкой «Сохранён»",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "ai-pause",
      title: "Пауза AI-рекрутера",
      tag: "improved",
      icon: "aiPause",
      color: "warn",
      heading: "Написал рекрутер — AI ждёт",
      description:
        "Рекрутер написал кандидату из OneBase или со своего телефона — AI-рекрутер в этом диалоге замолкает, даже если кандидат пишет снова. Вернуть AI — кнопкой «Передать AI»: он продолжит с учётом того, что написал рекрутер.",
      descriptionShort: "Рекрутер написал сам — AI молчит до «Передать AI».",
      bullets: [
        "Индикатор: «AI активен», «Рекрутер ведёт диалог», «AI на паузе»",
        "Индикатор — на доске, в карточке кандидата и в переписке",
        "Журнал переключений: кто и когда",
      ],
      path: ["HR", "Подбор", "Диалоги Telegram"],
      route: "/hr/recruitment/telegram",
      alt: "Переписка с кандидатом: AI на паузе и кнопка «Передать AI»",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "vacancy-salary",
      title: "Оклад, KPI и районы",
      tag: "improved",
      icon: "salaryKpi",
      color: "ok",
      heading: "Оклад, KPI и районы в вакансии",
      description:
        "В вакансии — оклад, переменная часть и как считается KPI. AI-рекрутер называет зарплату только так: сначала оклад, потом KPI, сумм вне вакансии не обещает. Районы работы — в ответах AI, публикации и фильтрах доски.",
      descriptionShort: "Оклад, KPI и районы вакансии — AI называет только их.",
      bullets: [
        "«Фиксированная» сумма без оклада в ответе AI не уходит",
        "Районы берутся из оргструктуры при утверждении заявки",
        "Фильтр «Район» на доске — по вакансии и по кандидату",
      ],
      path: ["HR", "Подбор", "Вакансии"],
      route: "/hr/recruitment",
      alt: "Вакансия: оклад, переменная часть и районы работы",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "kanban-stages",
      title: "Доска подбора",
      tag: "improved",
      icon: "boardStages",
      color: "accent",
      heading: "Доска подбора — шесть колонок",
      description:
        "Кандидаты, Собеседование 1, Собеседование 2, Стажер, Принят и Отказ. «Кандидаты» делятся на Telegram, HeadHunter и «Ожидание ответа». Второе приглашение само переводит кандидата во второе собеседование.",
      descriptionShort: "Шесть колонок, разделы «Кандидатов» и новые фильтры.",
      bullets: [
        "Фильтры: регион, район и статус",
        "У отказа — причина, кто и с какого этапа",
        "«Оффер» и «ждёт решения» — отметки на карточке",
      ],
      path: ["HR", "Подбор", "Kanban"],
      route: "/hr/recruitment/kanban",
      alt: "Шесть колонок доски подбора с карточками кандидатов",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "trainee-training",
      title: "Обучение стажёров",
      tag: "new",
      icon: "training",
      color: "violet",
      heading: "Материалы стажёру — сразу и один раз",
      description:
        "Перевели кандидата в «Стажер» — он сразу получает в Telegram ссылку на обучающие материалы. Ссылка задаётся у вакансии или общая для доски. Сама повторно не уходит — только кнопкой «Отправить ещё раз».",
      descriptionShort: "Ссылка на обучение уходит стажёру в Telegram один раз.",
      bullets: [
        "Статус отправки — в карточке кандидата на доске",
        "Нет Telegram-диалога — уведомление ответственному",
        "Свой текст сообщения с именем и вакансией",
      ],
      path: ["HR", "Подбор", "Kanban"],
      route: "/hr/recruitment/kanban",
      alt: "Стажёр получает ссылку на обучение: отправлено один раз",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "telegram-accounts",
      title: "Несколько номеров Telegram",
      tag: "new",
      icon: "multiAccount",
      color: "cyan",
      heading: "Отчёты и рассылки — с нескольких номеров",
      description:
        "У получателя автоотчётов и в рассылке номера Telegram выбираются галочками: сообщение уходит с каждого отмеченного номера в тот же чат. Без галочек — как раньше, с основного номера.",
      descriptionShort: "Автоотчёты и рассылки — с нескольких номеров Telegram.",
      bullets: [
        "Номер не видит чат — причина видна у получателя",
        "В рассылке — охват и фильтр по номеру",
        "Смена основного номера больше не сбрасывает чаты получателей",
      ],
      path: ["Telegram", "Автоотчёты", "Получатели"],
      route: "/settings/telegram/reports?tab=recipients",
      alt: "Получатель автоотчётов: галочки номеров «Отправлять через»",
      need: { section: "/sales", anyOf: ["telegram.manage"] },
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
