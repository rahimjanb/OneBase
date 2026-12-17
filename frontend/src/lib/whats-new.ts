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
  | "productionSettings";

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

/** Кто видит вкладки «Производства» (как productionViewers в components/shell/sections.ts). */
const PRODUCTION_VIEWERS = ["production.read", "production.manage", "production.recipes", "production.operate", "procurement.warehouse", "procurement.read", "procurement.manage", "quality.check"];

export const TAG_LABEL: Record<WhatsNewTag, string> = { new_section: "Новый раздел", new: "Новое", improved: "Улучшено" };

/** Текущий релиз. Новый релиз — новая версия и свои шаги: окно появится у всех ещё раз. Прошлые релизы — в docs/whats-new.md. */
export const CURRENT_RELEASE: WhatsNewRelease = {
  version: "2026-12-17",
  date: "2026-12-17",
  steps: [
    {
      id: "my-department",
      title: "Мой отдел",
      tag: "new_section",
      icon: "myDepartment",
      color: "accent",
      heading: "Свой отдел — на одной странице",
      description:
        "У руководителей подразделений в шапке — кнопка «Мой отдел»: люди отдела с явкой по табелю, вакансии, смены, задания и статистика. Отсюда же — заявки на сотрудника, на замену и на увольнение с историей решений HR.",
      descriptionShort: "Люди с явкой, вакансии и кадровые заявки отдела — в одном месте.",
      bullets: [
        "Явка сегодня: на месте, опоздал, отпуск",
        "Вакансию можно приостановить, возобновить или закрыть",
        "Увольнение и замена — одной заявкой",
        "Пока HR не решил — заявку можно отозвать",
      ],
      path: ["Мой отдел"],
      route: "/my-department",
      alt: "Страница отдела: люди с явкой, вакансии и кадровые заявки",
      need: { section: "/my-department" },
    },
    {
      id: "dismissals",
      title: "Заявки на увольнение",
      tag: "new",
      icon: "dismissals",
      color: "warn",
      heading: "Увольнение — через заявку в HR",
      description:
        "Руководитель подаёт заявку на увольнение: причина, желаемая дата, комментарий и «нужна замена». HR берёт её в работу, согласует или отклоняет с причиной, руководителю приходит уведомление. Сама заявка человека не увольняет.",
      descriptionShort: "Руководитель подаёт, HR согласует или отклоняет — с историей.",
      bullets: [
        "Вкладки: ждут решения, решённые, все",
        "Видно, работает ли сотрудник в Verifix",
        "Связанная заявка на замену — рядом",
        "Увольнение оформляет HR в кадровой системе",
      ],
      path: ["HR", "Заявки на увольнение"],
      route: "/hr/dismissals",
      alt: "Список заявок на увольнение: причина, статус и решение HR",
      need: { anyOf: ["hr.read"] },
    },
    {
      id: "production-plan",
      title: "План производства",
      tag: "new_section",
      icon: "productionPlan",
      color: "violet",
      heading: "Недельный план цеха — с версиями",
      description:
        "Начальник производства составляет план цеха на неделю: продукты из техкарт, количество, ответственный и нужное сырьё. Утверждённый план раскладывается по дням, меняется только корректировкой с причиной, а из дня выпускается задание.",
      descriptionShort: "План цеха на неделю и по дням; изменения — корректировкой с причиной.",
      bullets: [
        "Мастер делит день по сменам и предлагает изменения",
        "Сырьё под план: нужно, есть, не хватает",
        "Версии и история: было → стало",
        "План дня не выполнен — уведомление",
      ],
      path: ["Производство", "План"],
      route: "/production/plan",
      alt: "Календарь недели: продукты по дням и итог недели",
      need: { anyOf: [...PRODUCTION_VIEWERS, "production.plan", "production.planview"] },
    },
    {
      id: "production-shifts",
      title: "Смены цеха",
      tag: "new",
      icon: "productionShifts",
      color: "accent",
      heading: "Смена: состав, явка и закрытие",
      description:
        "Доска смен по цехам за день. Мастер открывает смену по шагам: задание, состав из работников производства в Verifix, явка по табелю. При закрытии вносит факт, брак, простои, испарение на выпечке и отходы по категориям цеха; выше нормы — с причиной.",
      descriptionShort: "Открытие по шагам, состав и явка; при закрытии — факт, отходы, испарение.",
      bullets: [
        "Автоподбор людей с опытом на продукте",
        "Один человек — не в двух сменах сразу",
        "Закрывает только мастер смены или начальник",
        "Испарение подтверждает технолог или начальник",
      ],
      path: ["Производство", "Смены"],
      route: "/production/shifts",
      alt: "Доска смен: смены цеха по номерам, явка и статус",
      need: { anyOf: [...PRODUCTION_VIEWERS, "production.plan", "production.shiftview"] },
    },
    {
      id: "material-needs",
      title: "Потребности в сырье",
      tag: "new",
      icon: "materialNeeds",
      color: "warn",
      heading: "Сырьё под план — одним реестром",
      description:
        "Снабжение видит, какое сырьё нужно под утверждённые планы цехов: на неделю и по дням, чем покрыто — остаток, приёмка, в пути, заказано, заявки — и чего не хватает. Заявка на закупку создаётся из строки без дублей.",
      descriptionShort: "Нужно, покрыто и не хватает по неделям; заявка на закупку без дублей.",
      bullets: [
        "Статусы: от «Требуется закупка» до «Готово к производству»",
        "Приоритет и день, к которому нужно",
        "Отметка «В пути» у поставки",
        "Нехватка и поступление — уведомлением",
      ],
      path: ["Снабжение", "Потребности"],
      route: "/procurement/needs",
      alt: "Реестр потребностей: позиция сырья, сколько нужно, чем покрыто и статус",
      need: { anyOf: ["procurement.read", "procurement.manage", "procurement.warehouse"] },
    },
    {
      id: "raw-substitutes",
      title: "Замена сырья",
      tag: "new",
      icon: "substitutes",
      color: "cyan",
      heading: "Замена сырья — после подтверждения",
      description:
        "В техкарте технолог задаёт альтернативы: коэффициент замены, допустимую долю и предел. При нехватке задание само считает, сколько можно заменить, но меняется только после подтверждения технолога или начальника производства.",
      descriptionShort: "Альтернативы в техкарте; замена в задании — после подтверждения.",
      bullets: [
        "Не больше нехватки, доли и свободного остатка",
        "Отклонить можно только с причиной",
        "Склад выдаёт замену обычной выдачей",
        "В отчёте норма переходит на замену",
      ],
      path: ["Производство", "Задания", "Замена сырья"],
      route: "/production/orders",
      alt: "Замена в задании: основное сырьё, альтернатива и количество",
      need: { anyOf: PRODUCTION_VIEWERS },
    },
    {
      id: "output-checks",
      title: "Проверка продукции",
      tag: "new",
      icon: "outputCheck",
      color: "ok",
      heading: "Готовая продукция — через проверку",
      description:
        "Закрыли задание с выпуском — появляется проверка готовой продукции, контролёру приходит уведомление. Он отмечает внешний вид, вес, качество, соответствие техкарте и объём, прикладывает фото. Без одобрения выход не приходуется.",
      descriptionShort: "Пять пунктов проверки и фото; без одобрения выход не приходуется.",
      bullets: [
        "«На доработку» — и повторная проверка",
        "Решение получают начальник и мастер",
        "Кладовщику — «выход можно оприходовать»",
        "Проверки сырья — с понятными статусами",
      ],
      path: ["Производство", "Качество"],
      route: "/production/quality",
      alt: "Проверка продукции: пять пунктов с отметками «соответствует»",
      need: { anyOf: PRODUCTION_VIEWERS },
    },
    {
      id: "production-dashboard",
      title: "Показатели производства",
      tag: "new_section",
      icon: "productionDashboard",
      color: "violet",
      heading: "Неделя производства — в цифрах",
      description:
        "План и факт недели, выполнение, брак, отходы, испарение, простои и нехватка сырья — плитками со сравнением с прошлой неделей. Ниже — план и факт по дням, цех к цеху, результаты смен, расход сырья и работники.",
      descriptionShort: "План и факт, брак, отходы и простои — со сравнением недель.",
      bullets: [
        "Выполнение от 100 % — зелёным",
        "Смены, ждущие утверждения, — отдельно",
        "Каждая смена — ссылкой на карточку",
      ],
      path: ["Производство", "Показатели"],
      route: "/production/dashboard",
      alt: "Плитки недели и столбики плана и факта по дням",
      need: { anyOf: [...PRODUCTION_VIEWERS, "production.plan", "production.shiftview"] },
    },
    {
      id: "production-settings",
      title: "Настройки производства",
      tag: "new",
      icon: "productionSettings",
      color: "ok",
      heading: "Цехи настраиваются в одном месте",
      description:
        "В «Настройки → Отделы → Производство» — работники производства в Verifix (из них мастер набирает смену) и цехи: создать цех или сделать цехом отдел, рабочие дни, время смен, мастера, сотрудники цеха, подразделения Verifix и нормативы отходов. План, смены и отходы берут данные отсюда.",
      descriptionShort: "Цехи, время смен, мастера, сотрудники и нормативы — в настройках.",
      bullets: [
        "Новый цех — сразу с отделом OneBase",
        "Сотрудник цеха видит только свои цехи",
        "Роли «Мастер смены» и «Работник производства»",
        "На «Плане» — ссылка «Цехи»",
      ],
      path: ["Настройки", "Отделы", "Производство"],
      route: "/settings/departments/production",
      alt: "Карточка цеха: время смен, мастера, сотрудники и нормативы отходов",
      need: { anyOf: ["production.settings"] },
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
