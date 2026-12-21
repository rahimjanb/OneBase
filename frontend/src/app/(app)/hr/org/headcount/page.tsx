import { HrHeader } from "@/components/hr/HrPage";
import { Headcount } from "@/components/hr/org/Headcount";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { Headcount as HeadcountData } from "@/lib/hr-headcount";
import { apiGet } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Численность по регионам · HR · OneBase") };
}

/**
 * HR → «Оргструктура» → «Численность по регионам»: план и факт ТП и СВР по регионам, нехватка и общий итог. HR видит все регионы и правит
 * план и факт, региональный менеджер — свои регионы и только факт (решает backend; остальным — «Нет доступа»). РМ обычно без раздела HR:
 * у него крошки ведут в «Продажи», откуда он сюда пришёл.
 */
export default async function HrHeadcountPage() {
  const data = await apiGet<HeadcountData>("/api/hr/org/headcount", "/hr/org/headcount");
  const t = await getT();
  const title = "Численность по регионам";
  return (
    <>
      {data.scope === "all" ? (
        <HrHeader
          title={title}
          subtitle="План и факт ТП и СВР по всем регионам · нехватка и общий итог"
          crumb={[{ label: t("Оргструктура"), href: "/hr/org" }, { label: t(title) }]}
        />
      ) : (
        <PageHeader
          title={t(title)}
          subtitle={t("Ваши регионы: сколько ТП и СВР работает сейчас и сколько не хватает до плана")}
          breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Продажи"), href: "/sales" }, { label: t(title) }]}
        />
      )}
      <PageBody>
        <Headcount initial={data} />
      </PageBody>
    </>
  );
}
