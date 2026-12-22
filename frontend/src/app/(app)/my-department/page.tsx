import { redirect } from "next/navigation";
import { MyDepartment, type MyDepartmentTab } from "@/components/my-department/MyDepartment";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { MyDepartmentView } from "@/lib/my-department";
import { canOpen, homeFor, screenPermissions } from "@/lib/navigation";
import { apiGet, apiSession } from "@/lib/server-api";
import type { Me } from "@/lib/users";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Мой отдел · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};
const tabs: MyDepartmentTab[] = ["people", "shifts", "work", "stats", "requests"];

/**
 * «Мой отдел» (кнопка справа в шапке) — руководитель подразделения и администратор (все отделы): сотрудники, должности, руководители, смены, задания, статистика и кадровые
 * заявки. ?department= — отдел (у руководителя нескольких отделов), ?tab= — вкладка (people, shifts, work, stats, requests).
 */
export default async function MyDepartmentPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const me = await apiSession<Me>("/api/auth/me");
  const permissions = me ? screenPermissions(me) : [];
  if (me && !canOpen("/my-department", permissions)) redirect(homeFor(permissions));
  const t = await getT();
  const sp = await searchParams;
  const department = one(sp, "department");
  const tab = tabs.find((x) => x === one(sp, "tab")) ?? "people";
  const data = await apiGet<MyDepartmentView>(`/api/my-department${department ? `?department=${encodeURIComponent(department)}` : ""}`, "/my-department");
  const links = {
    production: canOpen("/production", permissions),
    tasks: canOpen("/tasks", permissions),
    vacancies: permissions.includes("hr.recruitment.read") || permissions.includes("hr.recruitment.manage"),
    hr: canOpen("/hr", permissions),
  };
  return (
    <>
      <PageHeader
        title={t("Мой отдел")}
        subtitle={`${t(data.department.name)} · ${t("люди, смены, задания и кадровые заявки")}`}
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Мой отдел") }]}
      />
      <PageBody>
        <MyDepartment key={data.department.id} initial={data} tab={tab} links={links} />
      </PageBody>
    </>
  );
}
