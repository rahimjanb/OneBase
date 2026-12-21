import { Suspense } from "react";
import { OpenResumesView } from "@/components/recruitment/OpenResumes";
import { RecruitmentFrame, loadRecruitment } from "@/components/recruitment/RecruitmentPage";
import { getT } from "@/i18n/server";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Открытые резюме · Подбор · OneBase") };
}

/** Поиск кандидатов по резюме: своя база OneBase и база резюме HeadHunter; «Сохранённые» и комментарий рекрутеров. */
export default async function OpenResumesPage() {
  const ctx = await loadRecruitment("/hr/recruitment/resumes");
  return (
    <RecruitmentFrame title="Открытые резюме" subtitle="Поиск по резюме: опыт, должность, город и район, навыки — в нашей базе и на HeadHunter" ctx={ctx}>
      <Suspense>
        <OpenResumesView ctx={ctx} />
      </Suspense>
    </RecruitmentFrame>
  );
}
