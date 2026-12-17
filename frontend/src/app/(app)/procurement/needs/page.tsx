import { NeedsBoard } from "@/components/production/needs/NeedsBoard";
import { requireRequests } from "@/components/requests/RequestListPage";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import { parseFilter, type NeedsView } from "@/lib/production-needs";
import { apiGet } from "@/lib/server-api";
import { qs } from "@/lib/tasks";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Потребности в сырье · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};

/**
 * «Снабжение → Потребности»: сырьё под утверждённые планы производства недели — сколько нужно, по дням, остаток, поступает, в заявках, не
 * покрыто, к какому дню и статус. Сервер пересчитывает реестр при каждом открытии; доступ (снабжение, кладовщик, директор, начальник
 * производства) решает backend.
 */
export default async function NeedsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  await requireRequests();
  const t = await getT();
  const sp = await searchParams;
  const week = one(sp, "week");
  const path = `/procurement/needs${week ? `?week=${week}` : ""}`;
  const data = await apiGet<NeedsView>(`/api/production/needs${qs({ week })}`, path);
  return (
    <>
      <PageHeader
        title={t("Потребности в сырье")}
        subtitle={t("Сырьё под утверждённые планы производства: сколько нужно, к какому дню, чем покрыто и что закупить")}
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Отделы"), href: "/departments" }, { label: t("Снабжение"), href: "/procurement" }, { label: t("Потребности") }]}
      />
      <PageBody>
        <NeedsBoard data={data} filter={parseFilter(one(sp, "filter"))} />
      </PageBody>
    </>
  );
}
