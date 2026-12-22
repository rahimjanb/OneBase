import { HrHeader } from "@/components/hr/HrPage";
import { Staffing } from "@/components/hr/org/Staffing";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { Staffing as StaffingData } from "@/lib/hr-staffing";
import { apiGet } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Штат и норматив · HR · OneBase") };
}

/**
 * HR → «Оргструктура» → «Штат и норматив» (вкладка HR-блока «Полевого контроля»): норматив СВР, ТП кондитерки и ТП Twizos по участкам, ставки
 * штатки, вакансии, «не хватает ставок» и ТП по факту из Linko. HR видит все участки и правит норматив, региональный менеджер — свои участки
 * и открывает на них новые ставки (решает backend; остальным — «Нет доступа»). У РМ крошки ведут в «Продажи».
 */
export default async function HrStaffingPage() {
  const data = await apiGet<StaffingData>("/api/hr/org/staffing", "/hr/org/staffing");
  const t = await getT();
  const title = "Штат и норматив";
  return (
    <>
      {data.scope === "all" ? (
        <HrHeader
          title={title}
          subtitle="Норматив и ставки штатки по участкам · вакансии · ТП по факту из Linko"
          crumb={[{ label: t("Оргструктура"), href: "/hr/org" }, { label: t(title) }]}
        />
      ) : (
        <PageHeader
          title={t(title)}
          subtitle={t("Ваши участки: норматив, ставки штатки и ТП по факту; новую ставку можно открыть здесь")}
          breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Продажи"), href: "/sales" }, { label: t(title) }]}
        />
      )}
      <PageBody>
        <Staffing initial={data} />
      </PageBody>
    </>
  );
}
