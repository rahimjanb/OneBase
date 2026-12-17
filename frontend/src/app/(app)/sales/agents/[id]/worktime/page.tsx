import { notFound } from "next/navigation";
import { AgentTabs } from "@/components/sales/AgentTabs";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { AgentWorkTime } from "@/components/sales/worktime/AgentWorkTime";
import { getT } from "@/i18n/server";
import { apiGetOrNull } from "@/lib/server-api";
import { visibleBack, visibleCrumbs } from "@/lib/sales/access";
import { mySalesScope } from "@/lib/sales/scope-server";
import { isDay, monthStart, query, tashkentToday, type WorkAgentView } from "@/lib/sales/worktime";
import type { SalesSearchParams } from "@/lib/sales/query";

/**
 * «Продажи → ТП → Рабочее время»: график ТП и история его версий, разовые изменения, дни периода (план, факт, опоздание, ранний уход,
 * переработка; факт — визиты Linko), исправления. Руководитель с правом «Графики работы ТП» меняет график и исправляет начало или окончание дня
 * (с причиной). Охват — сервер:
 * чужой ТП — 404. ?from/?to — период (по умолчанию месяц по сегодня).
 */
export default async function AgentWorkTimePage({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<SalesSearchParams & { from?: string; to?: string }> }) {
  const t = await getT();
  const scope = await mySalesScope();
  const [{ id }, sp] = await Promise.all([params, searchParams]);
  if (!/^\d+$/.test(id)) notFound();
  const today = tashkentToday();
  const from = isDay(sp.from) ? sp.from : monthStart(today);
  const to = isDay(sp.to) && sp.to >= from ? sp.to : today;
  const path = `/sales/agents/${id}/worktime`;
  // Проверка охвата и шапка: тот же запрос, что делает экран (сервер вернёт 404 для чужого ТП).
  const data = await apiGetOrNull<WorkAgentView>(`/api/sales/worktime/agents/${id}${query({ from: today, to: today })}`, path);
  if (!data) notFound();

  const a = data.agent;
  const [year, month] = today.split("-").map(Number);
  const monthQuery = `year=${year}&month=${month}`;
  const agentHref = `/sales/agents/${id}?${monthQuery}`;
  const crumbs: { label: string; href?: string }[] = [{ label: t("Республика"), href: `/sales/republic?${monthQuery}` }];
  if (a.directionId) crumbs.push({ label: a.directionName ?? t("Направление"), href: `/sales/directions/${a.directionId}?${monthQuery}` });
  if (a.regionId) crumbs.push({ label: a.regionName, href: `/sales/regions/${a.regionId}?${monthQuery}` });
  crumbs.push({ label: a.name, href: agentHref }, { label: t("Рабочее время") });

  return (
    <SalesFrame
      title={a.name}
      subtitle={[t("Рабочее время"), a.regionName, a.supervisor, `ID ${a.id}`].filter(Boolean).join(" · ")}
      crumbs={visibleCrumbs(crumbs, scope, t("Мои регионы"))}
      back={visibleBack(agentHref, scope)}
      sp={sp}
    >
      <AgentTabs agentId={a.id} active="worktime" month={monthQuery} />
      <AgentWorkTime agentId={id} today={today} initialFrom={from} initialTo={to} />
    </SalesFrame>
  );
}
