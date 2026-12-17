import { requirePlan } from "@/components/production/guard";
import { PlanScreen } from "@/components/production/plan/PlanScreen";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import { defaultPlanId, type PlanView, type PlanWeekOverview } from "@/lib/production-plan";
import { apiGet, apiGetOrNull } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("План производства · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};
const isDate = (v: string | undefined) => (v && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : undefined);
const isId = (v: string | undefined) => (v && /^[0-9a-f-]{36}$/i.test(v) ? v : undefined);

/**
 * «Производство → План»: недельный календарь цеха. Неделя (?week, любая дата недели), цех (?workshop) и версия плана (?plan — например,
 * корректировка или заменённая версия из истории). Без версии — действующий план цеха, иначе черновик.
 */
export default async function ProductionPlanPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const path = "/production/plan";
  await requirePlan();
  const t = await getT();
  const sp = await searchParams;
  const asked = isId(one(sp, "plan"));
  const chosen = asked ? await apiGetOrNull<PlanView>(`/api/production/plans/${asked}`, path) : null;
  const week = chosen?.weekStart ?? isDate(one(sp, "week"));
  const overview = await apiGet<PlanWeekOverview>(`/api/production/plans${week ? `?week=${week}` : ""}`, path);
  const workshopId = chosen?.departmentId ?? isId(one(sp, "workshop"));
  const row =
    overview.workshops.find((w) => w.departmentId === workshopId) ?? overview.workshops.find((w) => w.isMaster) ?? overview.workshops[0];
  const planId = chosen ? null : defaultPlanId(row);
  const plan = chosen ?? (planId ? await apiGetOrNull<PlanView>(`/api/production/plans/${planId}`, path) : null);
  return (
    <>
      <PageHeader
        title={t("План производства")}
        subtitle={t("Недельный план цехов: утверждение, дневные задания, смены и предложения мастеров")}
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Отделы"), href: "/departments" }, { label: t("Производство"), href: "/production" }, { label: t("План") }]}
      />
      <PageBody>
        <PlanScreen overview={overview} workshopId={row?.departmentId ?? null} plan={plan} />
      </PageBody>
    </>
  );
}
