import { requirePlan } from "@/components/production/guard";
import { WasteView } from "@/components/production/waste/WasteView";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { WasteDirectory } from "@/lib/production-waste";
import { apiTry } from "@/lib/server-api";
import { qs } from "@/lib/tasks";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Отходы · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};

/**
 * «Производство → Отходы» (этап 8): у каждого цеха свои категории отходов, единицы, нормативы и ответственные; история изменений
 * нормативов; журнал факта смен за период (?from=, ?to=; ?exceeded=1 — только превышения; ?dep= — цех). Права — на сервере.
 */
export default async function WastePage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  await requirePlan();
  const t = await getT();
  const sp = await searchParams;
  const exceeded = one(sp, "exceeded") === "1";
  const data = await apiTry<WasteDirectory>(`/api/production/waste${qs({ from: one(sp, "from"), to: one(sp, "to"), exceeded: exceeded ? "true" : undefined })}`);
  return (
    <>
      <PageHeader
        title={t("Отходы")}
        subtitle={t("Нормативы отходов цехов и факт смен: у каждого цеха свои категории, единицы и нормы")}
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Отделы"), href: "/departments" }, { label: t("Производство"), href: "/production" }, { label: t("Отходы") }]}
      />
      <PageBody>
        {data ? (
          <WasteView data={data} exceeded={exceeded} department={one(sp, "dep") ?? null} />
        ) : (
          <p className="rounded-2xl border border-line bg-surface p-4 text-sm text-ink-2">{t("Отходы цехов видят производство, начальник производства, мастера и сотрудники цехов.")}</p>
        )}
      </PageBody>
    </>
  );
}
