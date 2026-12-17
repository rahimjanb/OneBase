import { PlanExecution } from "@/components/sales/plan-execution";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { getT } from "@/i18n/server";
import { apiGet } from "@/lib/server-api";
import { monthLabel } from "@/lib/sales/format";
import type { PlanExecutionView } from "@/lib/sales/plan-execution";
import { apiQuery, periodQuery, type SalesSearchParams } from "@/lib/sales/query";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Выполнение плана · Продажи") };
}

const first = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v) ?? null;

/**
 * «Выполнение плана» (ТЗ «Аналитика отставания от плана в профиле РМ»): отставание от плана по регионам и их ТП. Вся организация — все
 * регионы, РМ — свои (сервер; СВР и ТП — «Нет доступа»). Период и план (РОП / «Завод») — в полосе раздела, единицы — metric=kg|sum,
 * регион и ТП — фильтры страницы (region, agent).
 */
export default async function PlanExecutionPage({ searchParams }: { searchParams: Promise<SalesSearchParams> }) {
  const t = await getT();
  const sp = await searchParams;
  const data = await apiGet<PlanExecutionView>(`/api/sales/plan-execution${apiQuery(sp, ["metric"])}`, "/sales/plan-execution");
  const { period } = data;
  const plan =
    data.metric === "sum" ? t("планы ТП в сумах") : data.planSource === "factory" ? t("план «Завод»") : data.planSource === "rop" ? t("план РОП") : t("планы ТП из Linko");

  return (
    <SalesFrame
      title={t("Выполнение плана")}
      subtitle={t("{month} · {plan} · отставание по регионам и ТП", {
        month: monthLabel(period.year, period.month, t),
        plan,
      })}
      sp={sp}
      period={period}
    >
      {/* Ключ по месяцу: смена месяца сбрасывает сортировку и раскрытые строки (DOC-filters §12); смена единиц — нет. */}
      <PlanExecution key={`${period.year}-${period.month}`} data={data} query={periodQuery(sp)} region={first(sp.region)} agent={first(sp.agent)} />
    </SalesFrame>
  );
}
