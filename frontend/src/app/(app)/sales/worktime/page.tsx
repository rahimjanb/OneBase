import { MyWorkTime } from "@/components/sales/worktime/MyWorkTime";
import { WorkTimeManager, type WorkFilters, type WorkView } from "@/components/sales/worktime/WorkTimeManager";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { getT } from "@/i18n/server";
import { apiSession } from "@/lib/server-api";
import { isDay, monthStart, tashkentToday } from "@/lib/sales/worktime";
import type { SalesSearchParams } from "@/lib/sales/query";
import type { Me } from "@/lib/users";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Рабочее время · Продажи") };
}

const one = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v) ?? "";
const VIEWS: WorkView[] = ["day", "report", "schedules", "settings"];

type Params = SalesSearchParams & Record<"view" | "date" | "from" | "to" | "region" | "direction" | "supervisor" | "agent" | "status", string | string[] | undefined>;

/**
 * «Продажи → Рабочее время» (ТЗ «График работы агентов и контроль рабочего времени»). ТП (охват «ТП») видит «Мой рабочий график» — начало и
 * окончание дня по первому и последнему визиту Linko, без кнопок; руководитель — день по своим ТП, отчёт с Excel, графики (право «Графики работы ТП») и настройки (меняет
 * только охват «вся организация»). Кто кого видит — решает сервер по охвату «Продаж». ?view, ?date, ?from/?to и фильтры — в адресе.
 */
export default async function WorkTimePage({ searchParams }: { searchParams: Promise<Params> }) {
  const t = await getT();
  const [me, sp] = await Promise.all([apiSession<Me>("/api/auth/me"), searchParams]);
  const today = tashkentToday();
  const scope = me?.salesScope ?? null;
  const has = (p: string) => !!me?.permissions.includes(p);

  if (scope?.level === "Agent") {
    return (
      <SalesFrame title={t("Мой рабочий график")} subtitle={t("Смена, начало и окончание рабочего дня, опоздания")} sp={sp}>
        <MyWorkTime today={today} />
      </SalesFrame>
    );
  }

  const canManage = has("sales.worktime");
  const view = (VIEWS as string[]).includes(one(sp.view)) ? (one(sp.view) as WorkView) : "day";
  const date = isDay(one(sp.date)) && one(sp.date) <= today ? one(sp.date) : today;
  const from = isDay(one(sp.from)) ? one(sp.from) : monthStart(today);
  const to = isDay(one(sp.to)) && one(sp.to) >= from ? one(sp.to) : today;
  const filters: WorkFilters = {
    region: one(sp.region),
    direction: one(sp.direction),
    supervisor: one(sp.supervisor),
    agent: /^\d+$/.test(one(sp.agent)) ? one(sp.agent) : "",
    status: one(sp.status),
  };

  return (
    <SalesFrame title={t("Рабочее время")} subtitle={t("Графики ТП, начало и окончание рабочего дня, опоздания, ранний уход, переработка")} sp={sp}>
      <WorkTimeManager
        today={today}
        initial={{ view: view === "schedules" && !canManage ? "day" : view, date, from, to, filters }}
        canManage={canManage}
        canSettings={canManage && (!scope || scope.level === "Organization")}
        canExport={canManage || has("sales.export")}
      />
    </SalesFrame>
  );
}
