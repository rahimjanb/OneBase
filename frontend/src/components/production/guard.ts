import { redirect } from "next/navigation";
import { canOpen, homeFor, screenPermissions } from "@/lib/navigation";
import type { ProductionNav } from "@/lib/production";
import { apiGet, apiSession } from "@/lib/server-api";
import type { Me } from "@/lib/users";

/**
 * Страницы «Производства» (обзор, задания, рецептуры, отчёты): раздел открыт и пользователь видит производство. Видит только контроль
 * качества — на «Качество»; иначе — на свою стартовую страницу.
 */
export async function requireProduction(path: string): Promise<ProductionNav> {
  const me = await apiSession<Me>("/api/auth/me");
  if (me && !canOpen("/production", screenPermissions(me))) redirect(homeFor(screenPermissions(me)));
  const nav = await apiGet<ProductionNav>("/api/production/nav", path);
  // Мастер цеха без прав производства видит только «План».
  if (!nav.sees) redirect(nav.quality ? "/production/quality" : me?.productionPlan ? "/production/plan" : me ? homeFor(me.permissions) : "/");
  return nav;
}

/**
 * Карточка задания на выпуск: всем, кто видит производство; мастеру цеха и мастеру смены (признаки productionPlan/productionShifts из
 * /api/auth/me) — без проверки раздела: своё задание (цеха или где он ответственный) сервер отдаёт, чужое — 403 и «Нет доступа».
 * Возвращает признаки раздела: без nav.sees ссылки на рецептуры в карточке не нужны.
 */
export async function requireOrder(path: string): Promise<ProductionNav> {
  const me = await apiSession<Me>("/api/auth/me");
  if (me && (me.productionPlan || me.productionShifts)) {
    if (!canOpen("/production", screenPermissions(me))) redirect(homeFor(screenPermissions(me)));
    return apiGet<ProductionNav>("/api/production/nav", path);
  }
  return requireProduction(path);
}

/**
 * «Производство → Смены»: всем, кто видит производство, начальнику производства, мастеру цеха и назначенному мастеру смены (признак
 * productionShifts из /api/auth/me); иначе — на свою стартовую страницу. Какие смены видно и что можно — решает сервер.
 */
export async function requireShifts(): Promise<Me | null> {
  const me = await apiSession<Me>("/api/auth/me");
  if (me && (!canOpen("/production", screenPermissions(me)) || me.productionShifts === false)) redirect(homeFor(screenPermissions(me)));
  return me;
}

/**
 * «Производство → План»: начальник производства, мастер цеха (признак productionPlan из /api/auth/me) или доступ к «Производству»;
 * иначе — на свою стартовую страницу. Что именно видно (цеха, действия) — решает сервер.
 */
export async function requirePlan(): Promise<Me | null> {
  const me = await apiSession<Me>("/api/auth/me");
  if (me && !canOpen("/production", screenPermissions(me))) redirect(homeFor(screenPermissions(me)));
  return me;
}
