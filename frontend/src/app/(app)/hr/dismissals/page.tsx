import { Suspense } from "react";
import { Dismissals } from "@/components/hr/dismissals/Dismissals";
import { HrHeader } from "@/components/hr/HrPage";
import { PageBody } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { DismissalList } from "@/lib/my-department";
import { apiGet } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Заявки на увольнение · HR · OneBase") };
}

/**
 * HR → «Заявки на увольнение»: заявки руководителей из «Моего отдела». HR берёт в работу, согласует или отклоняет с причиной; руководители видят
 * заявки своих отделов. Согласование не увольняет сотрудника — увольнение оформляет HR в кадровой системе.
 */
export default async function HrDismissalsPage() {
  const data = await apiGet<DismissalList>("/api/hr/dismissals?status=open", "/hr/dismissals");
  return (
    <>
      <HrHeader title="Заявки на увольнение" subtitle="Заявки руководителей отделов: взять в работу, согласовать или отклонить с причиной" />
      <PageBody>
        <Suspense>
          <Dismissals initial={data} />
        </Suspense>
      </PageBody>
    </>
  );
}
