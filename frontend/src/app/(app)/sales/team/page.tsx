import Link from "next/link";
import { notFound } from "next/navigation";
import { AgentPeriodPanel } from "@/components/sales/AgentPeriodPanel";
import { CollapsedSections } from "@/components/sales/bits";
import { IndicatorBars, KpiRow } from "@/components/sales/blocks";
import { CategoryCards } from "@/components/sales/categories";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { NewMarketsTable, SilentMarketsTable, TeamTable } from "@/components/sales/tables";
import { getT } from "@/i18n/server";
import { apiGetOrNull, apiTry } from "@/lib/server-api";
import { hasMyRegions, MY_REGIONS } from "@/lib/sales/access";
import { mySalesScope } from "@/lib/sales/scope-server";
import { num } from "@/lib/sales/format";
import { apiQuery, periodQuery, withQuery, type SalesSearchParams } from "@/lib/sales/query";
import { readPeriod, type AgentPeriodView } from "@/lib/sales/agent-period";
import type { TeamView } from "@/lib/sales/team";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Моя команда · Продажи") };
}

/** Сегодня по Ташкенту (UTC+5), yyyy-mm-dd. */
const tashkentToday = () => new Date(Date.now() + 5 * 3600_000).toISOString().slice(0, 10);

/**
 * «Моя команда» — главная супервайзера: его ТП (отмеченные в окне пользователя или все ТП его регионов), плитки месяца по ним, «Аналитика за
 * период», категории, таблица ТП, свой KPI из Linko и точки — кто ещё не купил и кто купил впервые. Чужие ТП и точки сервер не отдаёт;
 * не СВР — 404.
 */
export default async function TeamPage({ searchParams }: { searchParams: Promise<SalesSearchParams> }) {
  const t = await getT();
  const [sp, scope] = await Promise.all([searchParams, mySalesScope()]);
  const path = "/sales/team";
  const today = tashkentToday();
  const choice = readPeriod(sp, today);
  const [data, periodData] = await Promise.all([
    apiGetOrNull<TeamView>(`/api/sales/team${apiQuery(sp)}`, path),
    apiTry<AgentPeriodView>(`/api/sales/team/period?from=${choice.from}&to=${choice.to}`),
  ]);
  if (!data) notFound();

  const q = periodQuery(sp);
  const { period } = data;
  const pageQuery = new URLSearchParams(
    Object.entries(sp).flatMap(([k, v]) => (Array.isArray(v) ? v.map((x) => [k, x]) : v != null ? [[k, v]] : [])),
  ).toString();
  const who = data.chosen ? t("ТП, отмеченные в настройках пользователя") : t("все ТП ваших регионов");
  const subtitle = [data.supervisor, t("{n} ТП", { n: num(data.agents.length) }), who].filter(Boolean).join(" · ");

  return (
    <SalesFrame title={t("Моя команда")} subtitle={subtitle} crumbs={[{ label: t("Моя команда") }]} sp={sp} period={period}>
      {/* Территория: регионы, где работает команда; у СВР по регионам — ссылки на их страницы и «Мои регионы». */}
      {data.regions.length > 0 && (
        <nav aria-label={t("Территория")} className="mb-4 flex flex-wrap items-center gap-2 text-sm">
          <span className="text-ink-3">{t("Территория")}:</span>
          {data.regions.map((r) => {
            const label = (
              <>
                {r.name}
                <span className="ml-1.5 tabular-nums text-ink-3">{t("{n} ТП", { n: num(r.agents) })}</span>
              </>
            );
            return r.open ? (
              <Link
                key={r.id}
                href={withQuery(`/sales/regions/${r.id}`, q)}
                className="rounded-full border border-line bg-surface px-3 py-1 text-ink transition-colors hover:border-accent/50 hover:text-accent-strong"
              >
                {label}
              </Link>
            ) : (
              <span key={r.id} className="rounded-full border border-line bg-surface px-3 py-1 text-ink">
                {label}
              </span>
            );
          })}
          {hasMyRegions(scope) && (
            <Link href={withQuery(MY_REGIONS, q)} className="px-1 text-accent hover:underline">
              {t("Все мои регионы")}
            </Link>
          )}
        </nav>
      )}

      <KpiRow kpi={data.kpi} period={period} team />
      {/* Свои ТП — сразу под плитками и раскрыты: главное на странице СВР. */}
      <TeamTable rows={data.agents} query={q} />
      <AgentPeriodPanel data={periodData} choice={choice} path={path} query={pageQuery} today={today} team />
      <CategoryCards cards={data.categories} scope={t("продажах команды")} query={null} />

      {/* Ключ по месяцу: смена месяца сбрасывает раскрытые секции, сортировки и раскрытые строки (DOC-filters §12). */}
      <CollapsedSections key={`${period.year}-${period.month}`}>
        <IndicatorBars rows={data.indicators} hint={t("Ваш KPI супервайзера — план и факт по расчёту Linko")} />
        <SilentMarketsTable
          rows={data.silent}
          base={data.prevMarkets}
          revenue={data.silentRevenue}
          workedDays={period.workedDays}
          daysInMonth={period.daysInMonth}
        />
        <NewMarketsTable rows={data.newMarkets} />
      </CollapsedSections>
    </SalesFrame>
  );
}
