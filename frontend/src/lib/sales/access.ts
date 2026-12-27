// Охват «Продаж» в интерфейсе (уровень и своя страница — из /api/auth/me): какие вкладки раздела видны и куда ведёт «Вторичка». Только
// интерфейс — каждый запрос всё равно проверяет сервер (чужой регион, ТП, магазин — 404, страницы страны — 403 → «Нет доступа»).
// Тест: node --test src/lib/sales-access.test.mjs.

export type SalesScopeLevel = "Organization" | "Rm" | "Supervisor" | "Agent";
/**
 * team — СВР со своей командой (ТП отмечены в окне пользователя): регионов целиком у него нет — ни страниц регионов, ни «Моих регионов», ни
 * «Ассортимента» по регионам. regions — сколько регионов открыто целиком (РМ и СВР без команды).
 */
export type SalesScopeInfo = { level: SalesScopeLevel; home: string; team?: boolean; regions?: number };

/**
 * Вкладки, открытые своей части оргструктуры: вторичка (своя страница), агенты, ассортимент (не ТП), планы, KPI, проблемные агенты, рабочее
 * время (ТП — «Мой рабочий график»). РМ — ещё
 * «Выполнение плана», «Все РМ» (только он сам), «Рек. остаток», аутсток, акции, ДМП и «Система» по своим регионам (как сборка РМ «Полевого контроля»; сервер отдаёт
 * только его регионы) и «Численность по регионам» (страница HR: факт ТП и СВР своих регионов; кнопка — ещё и по признаку hr.headcount).
 */
const LIMITED: Record<Exclude<SalesScopeLevel, "Organization">, readonly string[]> = {
  Rm: ["analytics", "planExecution", "rms", "agents", "assortment", "plans", "kpi", "problems", "worktime", "stock", "outstock", "promo", "dmp", "system", "headcount"],
  Supervisor: ["analytics", "agents", "assortment", "plans", "kpi", "problems", "worktime"],
  Agent: ["analytics", "agents", "plans", "kpi", "problems", "worktime"],
};

export const isLimited = (scope: SalesScopeInfo | null | undefined): boolean => !!scope && scope.level !== "Organization";

/** «Мои регионы» — своя страница РМ и СВР с несколькими регионами (у РМ сервер отдаёт её в home). */
export const MY_REGIONS = "/sales/my";
/** «Моя команда» — главная СВР: его ТП, их продажи, точки и свой KPI. */
export const MY_TEAM = "/sales/team";
/** СВР со своей командой — без регионов целиком. */
export const hasTeam = (scope: SalesScopeInfo | null | undefined): boolean => isLimited(scope) && scope!.level === "Supervisor" && !!scope!.team;
/** Несколько регионов целиком — «Мои регионы»: РМ (его главная) и СВР без команды. */
export const hasMyRegions = (scope: SalesScopeInfo | null | undefined): boolean =>
  isLimited(scope) && (scope!.home === MY_REGIONS || (scope!.level === "Supervisor" && !scope!.team && (scope!.regions ?? 0) > 1));
const pathOf = (href: string): string => href.split("?")[0];
const queryOf = (href: string): string => href.slice(pathOf(href).length);

/** Видна ли вкладка «Продаж» при этом охвате (вся организация или нет охвата — как раньше: решают права). СВР с командой — без «Ассортимента». */
export function salesTabAllowed(tab: string, scope: SalesScopeInfo | null | undefined): boolean {
  if (!scope || scope.level === "Organization") return true;
  if (tab === "assortment" && hasTeam(scope)) return false;
  return LIMITED[scope.level].includes(tab);
}

/** Адрес вкладки: «Вторичка» у РМ / СВР / ТП — своя страница («Мои регионы», направление, «Моя команда», карточка ТП), остальное — как есть. */
export function salesTabHref(tab: string, href: string, scope: SalesScopeInfo | null | undefined): string {
  return tab === "analytics" && isLimited(scope) ? scope!.home : href;
}

/** Страница раздела открыта охвату? Своя страница и разрешённые вкладки — да; страницы страны — нет (их всё равно закроет сервер). */
export function salesPathAllowed(pathname: string, scope: SalesScopeInfo | null | undefined): boolean {
  if (!isLimited(scope)) return true;
  // «Мои регионы» и направление — уровень РМ (мои регионы — и СВР без команды), регион — РМ и СВР без команды, «Моя команда» — СВР, карточка
  // ТП и магазин — всем (чей именно — проверяет сервер).
  if (pathname === MY_REGIONS) return scope!.level === "Rm" || (scope!.level === "Supervisor" && !hasTeam(scope));
  if (pathname === MY_TEAM) return scope!.level === "Supervisor";
  if (pathname.startsWith("/sales/directions/")) return scope!.level === "Rm";
  if (pathname.startsWith("/sales/regions/")) return scope!.level === "Rm" || (scope!.level === "Supervisor" && !hasTeam(scope));
  if (pathname.startsWith("/sales/agents/") || pathname.startsWith("/sales/stores/")) return true;
  for (const [tab, prefix] of [
    ["planExecution", "/sales/plan-execution"],
    ["rms", "/sales/rms"],
    ["agents", "/sales/agents"],
    ["assortment", "/sales/assortment"],
    ["plans", "/sales/plans"],
    ["kpi", "/sales/kpi"],
    ["problems", "/sales/problems"],
    ["worktime", "/sales/worktime"],
    ["stock", "/sales/stock"],
    ["outstock", "/sales/outstock"],
    ["promo", "/sales/promo"],
    ["dmp", "/sales/dmp"],
    ["system", "/sales/system"],
  ] as const) {
    if (pathname === prefix || pathname.startsWith(`${prefix}/`)) return salesTabAllowed(tab, scope);
  }
  return false;
}

/**
 * Крошки страницы без ссылок, которые охвату не открыты (страна, чужой уровень): ссылка на «Нет доступа» не нужна. mine — подпись
 * «Мои регионы»: у РМ и СВР с несколькими регионами крошка страны заменяется ею (с тем же периодом).
 */
export function visibleCrumbs(
  crumbs: { label: string; href?: string }[],
  scope: SalesScopeInfo | null | undefined,
  mine?: string,
): { label: string; href?: string }[] {
  return crumbs
    .map((c) => (mine && c.href && hasMyRegions(scope) && pathOf(c.href) === "/sales/republic" ? { label: mine, href: MY_REGIONS + queryOf(c.href) } : c))
    .filter((c) => !c.href || salesPathAllowed(pathOf(c.href), scope));
}

/** «Назад»: если адрес охвату закрыт — своя страница раздела («Мои регионы» вместо страны, если они есть), с тем же периодом. */
export function visibleBack(href: string, scope: SalesScopeInfo | null | undefined): string {
  if (salesPathAllowed(pathOf(href), scope)) return href;
  return (hasMyRegions(scope) && pathOf(href) === "/sales/republic" ? MY_REGIONS : scope!.home) + queryOf(href);
}
