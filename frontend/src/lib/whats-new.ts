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
  | "pulse";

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
  // Второй выпуск дня: добавлен «Пульс компании» — окно появится ещё раз и у тех, кто закрыл выпуск 06.12.
  version: "2026-12-06.2",
  date: "2026-12-06",
  steps: [
    {
      id: "pulse",
      title: "Пульс компании",
      tag: "new_section",
      icon: "pulse",
      color: "violet",
      heading: "Главное за день по всем отделам",
      description:
        "Каждое утро OneBase собирает главные события дня: продажи, финансы, производство, склад, HR и задачи. Только то, что изменилось, — без повторов вчерашнего. У каждого события цифра, причина по данным и что сделать.",
      descriptionShort: "Главные события дня по всем отделам — каждое утро новые.",
      bullets: [
        "На компьютере — карусель событий в меню слева",
        "Вместо фото — инфографика из цифр события",
        "«+ Задача» и план на день в один клик",
        "PDF и «Обсудить с AI»",
      ],
      path: ["Аналитик", "Пульс компании"],
      route: "/analytik/pulse",
      alt: "События дня с уровнями «Критично» и «Хорошо» и инфографикой",
      need: { section: "/analytik" },
    },
    {
      id: "shipments",
      title: "График отгрузок",
      tag: "new_section",
      icon: "shipments",
      color: "accent",
      heading: "Когда едут машины и что производить",
      description:
        "Календарь постоянных дилеров на месяц: что уже отгружено, какие рейсы впереди и какие сорвались. Состав каждого рейса считается по остаткам региона и завода, а «Ближайшая неделя» показывает, сколько нужно произвести.",
      descriptionShort: "Рейсы дилеров по дням, состав машин и что произвести на неделю.",
      bullets: [
        "Клик по клетке — состав рейса по товарам",
        "Акт приёма-передачи в Excel — по рейсу",
        "«Дефицит по SKU»: чего не хватит на заводе",
        "Автозаказ «по графику» в «Рек. остатке»",
      ],
      path: ["Продажи", "Первичка", "График отгрузок"],
      route: "/sales/primary/schedule",
      alt: "Календарь отгрузок: дилеры по строкам, дни месяца по столбцам",
      need: { section: "/sales", salesLevels: ["Organization"] },
    },
    {
      id: "sku-dmp",
      title: "Продажи по SKU и ДМП",
      tag: "improved",
      icon: "skuDmp",
      color: "accent",
      heading: "SKU и ДМП: сравнение и динамика",
      description:
        "В «Продажах по SKU» можно выбрать нужные SKU, сравнить с прошлым периодом той же длины и посмотреть динамику по месяцам. В ДМП — месяцы с 5-го по 4-е, колонка «Не сходится», стеллажи на маршруте ТП и закуп Twizos по неделям.",
      descriptionShort: "Выбор SKU, прошлый период и динамика; ДМП по месяцам и маршрутам.",
      bullets: [
        "«К прош. периоду» — кг в день, колонка и плитка",
        "«Динамика по месяцам» — по выбранным SKU",
        "«ДМП на маршруте» — по регионам, ТП и дням",
        "Кнопка «Excel» у таблиц — с правом на выгрузку",
      ],
      path: ["Продажи", "Продажи по SKU"],
      route: "/sales/sku-sales",
      alt: "Динамика продаж SKU по месяцам и сравнение с прошлым периодом",
      need: { section: "/sales", salesLevels: ["Organization"] },
    },
    {
      id: "outstock",
      title: "Аутсток и Рек. остаток",
      tag: "improved",
      icon: "outstock",
      color: "warn",
      heading: "Аутсток и автозаказ — точнее",
      description:
        "«В нуле» — остаток меньше 10 кг, а чья потеря, завода или дилера, решает остаток завода в этот день и за два дня до него: OneBase сам запоминает его каждое утро. В «Рек. остатке» — ТОП от 21.11 и без выведенных SKU.",
      descriptionShort: "Аутсток от 10 кг, точнее «чья потеря»; ТОП от 21.11 в автозаказе.",
      bullets: [
        "Утренние снимки остатков завода — своя история",
        "Выведенные SKU не рекомендуются к заказу",
        "Новинкам без продаж — стартовый заказ до 10 коробок",
      ],
      path: ["Продажи", "Аутсток"],
      route: "/sales/outstock",
      alt: "Дни без товара по товарам и чья потеря: завод или дилер",
      need: { section: "/sales", salesLevels: ["Organization", "Rm"] },
    },
    {
      id: "agents-kpi",
      title: "Страйк и проблемные агенты",
      tag: "improved",
      icon: "agentsKpi",
      color: "violet",
      heading: "Страйк и проблемные агенты — точнее",
      description:
        "Страйк — заказы месяца ÷ выполненные визиты, «Без заказа» — визиты минус заказы. В «Проблемных агентах» «Заказов больше визитов» — весомый флаг, а медиана региона считается без таких ТП. KPI прошлого месяца обновляется при каждом пересчёте.",
      descriptionShort: "Страйк по заказам и визитам, флаги проблемных агентов и свежий KPI.",
      bullets: [
        "«Узкий ассортимент» — с учётом региона, темп — по выручке",
        "Прогноз премии KPI считается точнее",
        "ТП, которых нет в справочнике Linko, — по визитам",
      ],
      path: ["Продажи", "Проблемные агенты"],
      route: "/sales/problems",
      alt: "Список проблемных агентов с флагами",
      need: { section: "/sales" },
    },
    {
      id: "hh-vacancies",
      title: "Вакансии с hh.uz",
      tag: "new",
      icon: "vacancySync",
      color: "accent",
      heading: "Вакансии hh.uz — в общем списке",
      description:
        "Опубликованные на hh.uz вакансии сами появляются в «Подбор → Вакансии» с источником «HeadHunter» и без дублей. Закрыли вакансию на HH — она закрывается и уходит в архив, отклики остаются. Закрыть можно сразу и в OneBase, и на HH.",
      descriptionShort: "Вакансии hh.uz в общем списке: статусы и архив — сами.",
      bullets: [
        "Фильтры по источнику и статусу, отдельный архив",
        "Журнал синхронизации в карточке вакансии",
        "«Закрыть и на HH» — в том же окне",
        "Вместо кода «V12» — название вакансии",
      ],
      path: ["HR", "Подбор", "Вакансии"],
      route: "/hr/recruitment",
      alt: "Список вакансий с колонкой «Источник»: OneBase и HeadHunter",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "hh-resume",
      title: "Кандидат из HH",
      tag: "improved",
      icon: "resume",
      color: "violet",
      heading: "Резюме как на hh.uz и отраслевой разбор",
      description:
        "Карточка кандидата из HH — одна страница, как резюме на hh.uz: опыт по местам работы, навыки, языки и образование, справа — оценка OneBase и действия. Match Score учитывает отрасль, товары и каналы продаж: семь критериев с весами под роль.",
      descriptionShort: "Резюме одной страницей и Match Score с отраслевым анализом.",
      bullets: [
        "Опыт из близкой отрасли засчитывается",
        "Группы A–D, пороги задаёт HR",
        "Платные контакты — только подходящим кандидатам",
        "«Проверено — допустить» — вручную, с причиной",
      ],
      path: ["HR", "Подбор", "HeadHunter AI Search"],
      route: "/hr/recruitment/hh-search",
      alt: "Резюме кандидата из HH с панелью «Оценка OneBase»",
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
