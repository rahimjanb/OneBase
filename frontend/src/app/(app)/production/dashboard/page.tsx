import { requireShifts } from "@/components/production/guard";
import { DashboardView } from "@/components/production/dashboard/DashboardView";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { ProductionWeekDashboard } from "@/lib/production-dashboard";
import { apiTry } from "@/lib/server-api";
import { qs } from "@/lib/tasks";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Показатели производства · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};
const isDate = (v: string | undefined) => (v && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : undefined);
const isId = (v: string | undefined) => (v && /^[0-9a-f-]{36}$/i.test(v) ? v : undefined);

/**
 * «Производство → Показатели» (этап 9): неделя (?week — любая дата недели) и цех (?workshop). Открыт тем же, кому «Смены»: начальнику
 * производства, руководству и всем с доступом к «Производству» — все цеха; мастеру цеха — свои; мастеру смены — его смены (решает сервер).
 */
export default async function ProductionDashboardPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  await requireShifts();
  const t = await getT();
  const sp = await searchParams;
  const data = await apiTry<ProductionWeekDashboard>(`/api/production/dashboard${qs({ week: isDate(one(sp, "week")), workshop: isId(one(sp, "workshop")) })}`);
  return (
    <>
      <PageHeader
        title={t("Показатели")}
        subtitle={t("План и факт недели, цеха и смены, брак, отходы, испарение, сырьё, простои и работники — с прошлой неделей и по дням")}
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Отделы"), href: "/departments" }, { label: t("Производство"), href: "/production" }, { label: t("Показатели") }]}
      />
      <PageBody>
        {data ? (
          <DashboardView data={data} />
        ) : (
          <p className="rounded-2xl border border-line bg-surface p-4 text-sm text-ink-2">{t("Показатели производства видят начальник производства, руководство, мастера цехов и мастера смен.")}</p>
        )}
      </PageBody>
    </>
  );
}
