import { notFound, redirect } from "next/navigation";
import { DepartmentSettings } from "@/components/settings/DepartmentSettings";
import { ProductionSettings } from "@/components/settings/ProductionSettings";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import { departmentAbout, type DepartmentPerson, type DepartmentsView, type SupplySettings } from "@/lib/departments";
import type { WarehousesView } from "@/lib/procurement";
import type { QualitySettings } from "@/lib/quality";
import { apiGet, apiTry } from "@/lib/server-api";
import { has, type Me } from "@/lib/users";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Отделы · Настройки · OneBase") };
}

/**
 * Отдел в «Настройки → Отделы»: руководители; у снабжения — маршрут согласования заявок, лимит без директора, правила, склады и кто решает по качеству;
 * у производства — «Настройки производства» (цехи; ?workshop= — открыть цех). Начальник производства и право «нормативы отходов» без доступа к
 * настройкам отделов видят здесь только «Настройки производства».
 */
export default async function DepartmentSettingsPage({
  params,
  searchParams,
}: {
  params: Promise<{ code: string }>;
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const { code } = await params;
  const sp = await searchParams;
  const focus = typeof sp.workshop === "string" ? sp.workshop : null;
  const path = `/settings/departments/${code}`;
  const me = await apiGet<Me>("/api/auth/me", path);
  const general = has(me, "users.manage") || has(me, "procurement.settings");
  if (!general && !(code === "production" && me.productionSettings)) redirect("/no-access?from=%2Fsettings%2Fdepartments");
  if (!general) {
    const t = await getT();
    return (
      <>
        <PageHeader
          title={t("Настройки производства")}
          subtitle={t("Цехи, смены, люди и нормативы. План, смены и отходы берут эти данные отсюда.")}
          back="/production/plan"
          breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Производство"), href: "/production" }, { label: t("Настройки производства") }]}
        />
        <PageBody>
          <div className="mx-auto max-w-6xl">
            <ProductionSettings focus={focus} titled={false} />
          </div>
        </PageBody>
      </>
    );
  }
  const [view, users] = await Promise.all([apiGet<DepartmentsView>("/api/settings/departments", path), apiGet<DepartmentPerson[]>("/api/settings/departments/users", path)]);
  const department = view.departments.find((d) => d.code === code);
  if (!department) notFound();
  const supply = code === "supply" ? await apiGet<SupplySettings>("/api/procurement/settings", path) : null;
  // Склады видит тот, кто видит склад или настраивает снабжение; с одним правом «Пользователи» блока нет.
  const warehouses = code === "supply" ? await apiTry<WarehousesView>("/api/procurement/warehouses") : null;
  // Кто решает по качеству — видят те, кто настраивает снабжение, и те, кто видит контроль качества.
  const quality = code === "supply" ? await apiTry<QualitySettings>("/api/quality/settings") : null;
  const t = await getT();
  return (
    <>
      <PageHeader
        title={department.name}
        subtitle={t(departmentAbout[code] ?? "Руководители отдела.")}
        back="/settings/departments"
        breadcrumbs={[
          { label: "OneBase", href: "/" },
          { label: t("Настройки"), href: "/settings" },
          { label: t("Отделы"), href: "/settings/departments" },
          { label: department.name },
        ]}
      />
      <PageBody>
        <DepartmentSettings
          department={department}
          users={users}
          canEditHeads={view.canEditHeads}
          canEditSupply={view.canEditSupply}
          supply={supply}
          warehouses={warehouses}
          quality={quality}
          production={code === "production" && (!!me.productionSettings || !!me.productionPlan)}
          focus={focus}
        />
      </PageBody>
    </>
  );
}
