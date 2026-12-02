// Окно «Что нового» после обновления 1Base: содержимое релиза и правила показа. Тексты — по-русски, перевод — словарь i18n/uz/whatsNew.ts
// (интерфейс переводит их через t). Окно — components/whats-new/WhatsNew.tsx; отметку «просмотрено» хранит сервер (POST /api/auth/whats-new).
// Тест: node --test src/lib/whats-new.test.mjs.
import { canOpen } from "./navigation.ts";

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
  | "intents";

/** Кому видна карточка: раздел меню (canOpen), любое из прав или «ИИ-агенты» (отделы, агентами которых управляет пользователь). */
export type WhatsNewNeed = { section?: string; anyOf?: string[]; agents?: boolean };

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
  version: "2026-12-03",
  date: "2026-12-03",
  steps: [
    {
      id: "hh-search",
      title: "HeadHunter AI Search",
      tag: "new_section",
      icon: "hhSearch",
      color: "violet",
      heading: "Кандидаты из базы hh.uz — каждый час",
      description:
        "OneBase сам ищет резюме в базе hh.uz под каждую открытую вакансию: запрос составляет AI по обязанностям и требованиям вакансии, а повторный поиск берёт только новые и обновлённые резюме. Один человек — одна карточка, даже если он подходит под несколько вакансий.",
      descriptionShort: "Поиск резюме в базе hh.uz под каждую вакансию — каждый час и по кнопке.",
      bullets: [
        "Поиск каждый час и кнопкой «Запустить поиск сейчас»",
        "Свой запрос под каждую вакансию — от AI или от HR",
        "Фильтры: вакансия, процент, опыт, город, зарплата",
        "Уведомления о новых кандидатах и о соответствии 90 %+",
      ],
      path: ["HR", "Подбор", "HeadHunter AI Search"],
      route: "/hr/recruitment/hh-search",
      alt: "Список кандидатов из hh.uz: процент соответствия, вакансия и вывод AI",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "match-score",
      title: "AI Match Score",
      tag: "new",
      icon: "matchScore",
      color: "ok",
      heading: "Процент соответствия — с объяснением",
      description:
        "AI сравнивает резюме с вакансией по пяти критериям: навыки, опыт, обязанности, практические знания и дополнительные требования. Баллы считает сервер: без цитаты из резюме — не выше половины веса, а отсутствие сведений — не минус. Рядом видно, насколько полон анализ.",
      descriptionShort: "Пять критериев с весами вакансии, цитаты из резюме и полнота анализа.",
      bullets: [
        "Разбор по каждому критерию: «28 из 30» и цитата",
        "Веса критериев — свои у каждой вакансии",
        "Полнота анализа и неподтверждённые требования — отдельно",
        "Рекомендация AI — совет, решение принимает HR",
      ],
      path: ["HR", "Подбор", "HeadHunter AI Search"],
      route: "/hr/recruitment/hh-search",
      alt: "Разбор оценки: пять критериев с баллами и итог из 100",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "hh-card",
      title: "Карточка кандидата из HH",
      tag: "new",
      icon: "hhCard",
      color: "accent",
      heading: "Всё о кандидате — на девяти вкладках",
      description:
        "Обзор с заключением AI, опыт с общим и профильным стажем, образование, навыки — подтверждённые опытом или только перечисленные, зарплата против вилки вакансии, оригинал резюме и история. Оценку можно посмотреть для любой открытой вакансии.",
      descriptionShort: "Девять вкладок: опыт, навыки, AI-анализ, зарплата и история.",
      bullets: [
        "Переключение между вакансиями и оценка для другой",
        "Полное резюме — кнопкой, с подтверждением расхода",
        "«В базу OneBase и к вакансии» — без сообщений кандидату",
        "История: кто открывал карточку, решения и комментарии",
      ],
      path: ["HR", "Подбор", "HeadHunter AI Search"],
      route: "/hr/recruitment/hh-search",
      alt: "Карточка кандидата: процент, вкладки и решения HR",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "hh-contacts",
      title: "Платные контакты HH",
      tag: "new",
      icon: "contacts",
      color: "warn",
      heading: "Контакты — только после подтверждения",
      description:
        "Контакты HeadHunter открываются только кнопкой и после окна подтверждения: кандидат, вакансия, причина рекомендации и что будет списано. Один и тот же контакт дважды не списывается, двойное нажатие ничего не повторяет, а при сбое HH запрос вслепую не повторяется.",
      descriptionShort: "Открытие контактов с подтверждением и без двойного списания.",
      bullets: [
        "Отдельное право — например, для руководителя HR",
        "Скрытые соискателем контакты не открываются",
        "После сбоя — «Проверить», без нового списания",
        "Журнал: кто подтвердил, когда и с каким итогом",
      ],
      path: ["HR", "Подбор", "HeadHunter AI Search"],
      route: "/hr/recruitment/hh-search/settings",
      alt: "Окно подтверждения платного открытия контактов",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "ai-questions",
      title: "AI-вопросы вакансии",
      tag: "new",
      icon: "questions",
      color: "cyan",
      heading: "Свои вопросы для каждой вакансии",
      description:
        "AI разбирает обязанности и требования вакансии и составляет набор вопросов по категориям: общие, профессиональные, практические ситуации, поведенческие, а для нужных должностей — технические и управленческие. HR правит и утверждает вопросы, каждая правка — новая версия.",
      descriptionShort: "Вопросы под обязанности вакансии — с версиями и правкой HR.",
      bullets: [
        "Профиль должности: задачи, навыки, опыт, уровень",
        "Количество и категории вопросов — в настройках вакансии",
        "Утверждённые вопросы переходят в новые версии",
      ],
      path: ["HR", "Подбор", "Вакансии", "AI-вопросы"],
      route: "/hr/recruitment",
      alt: "Набор вопросов вакансии по категориям с отметкой «утверждён»",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "ai-interview",
      title: "AI-интервью и отчёт",
      tag: "new",
      icon: "interview",
      color: "violet",
      heading: "AI-рекрутер спрашивает и оценивает ответы",
      description:
        "В переписке AI-рекрутер задаёт вопросы из набора вакансии по одному, уточняет неполные ответы и оценивает каждый от 0 до 10 с обоснованием. В итоговом отчёте — средняя оценка, сильные стороны, пробелы и что проверить на собеседовании.",
      descriptionShort: "Вопросы в переписке, оценки от 0 до 10 и итоговый отчёт.",
      bullets: [
        "Вопросы — на языке кандидата и без повторов",
        "По каждому ответу: подтверждённые знания и пробелы",
        "Вкладка «AI-интервью» в карточке кандидата",
      ],
      path: ["HR", "Подбор", "Кандидаты", "AI-интервью"],
      route: "/hr/recruitment/candidates",
      alt: "Ответы кандидата с оценками и итоговый отчёт",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
    {
      id: "intents",
      title: "Намерения кандидата",
      tag: "new",
      icon: "intents",
      color: "ok",
      heading: "«Больше не пишите» — значит, не пишем",
      description:
        "Рекрутер распознаёт отказ, «нашёл другую работу», просьбу о паузе и просьбу позвать человека — по-русски и по-узбекски. После «не пишите» кандидату не уходит ни одно сообщение: проверка стоит прямо перед отправкой. Пауза возобновит общение в нужный день.",
      descriptionShort: "Отказы, пауза и запрет связи — распознаются и соблюдаются.",
      bullets: [
        "Запрет связи переживает удаление данных и новый отклик",
        "Неоднозначная фраза — уточняющий вопрос, а не запрет",
        "Журнал намерений и снятие запрета с основанием",
      ],
      path: ["HR", "Подбор", "Кандидаты"],
      route: "/hr/recruitment/candidates",
      alt: "Карточка «Связь с кандидатом»: запрет связи и журнал намерений",
      need: { anyOf: ["hr.recruitment.read", "hr.recruitment.manage"] },
    },
  ],
};

/** Права экрана (screenPermissions — с признаками из /api/auth/me) и отделы ИИ-агентов пользователя. */
export type WhatsNewAccess = { permissions: readonly string[]; agentDepartments?: readonly string[] | null };

/** Карточка открыта пользователю: нет доступа к разделу — её нет в окне, нумерация шагов пересчитывается. */
export function stepOpen(step: WhatsNewStep, access: WhatsNewAccess): boolean {
  const { section, anyOf, agents } = step.need;
  if (section && !canOpen(section, access.permissions)) return false;
  if (anyOf && !anyOf.some((p) => access.permissions.includes(p))) return false;
  if (agents && !(access.agentDepartments?.length ?? 0)) return false;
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
