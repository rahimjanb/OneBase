import Link from "next/link";
import { AlarmClock, CalendarDays, LayoutDashboard, MapPinned } from "lucide-react";
import { getT } from "@/i18n/server";

export type AgentTab = "card" | "day" | "route" | "worktime";

/**
 * Вкладки карточки ТП: показатели месяца, «День ТП» (визиты и продажи), «Маршрут и GPS» (карта, хронология, неделя и месяц) и «Рабочее
 * время» (график, начало и окончание дня, опоздания).
 * Ссылки несут контекст: месяц — показателям, день — дню и маршруту.
 */
export async function AgentTabs({ agentId, active, month, day }: { agentId: number | string; active: AgentTab; month?: string; day?: string }) {
  const t = await getT();
  const base = `/sales/agents/${agentId}`;
  const tabs: { key: AgentTab; label: string; href: string; icon: typeof MapPinned }[] = [
    { key: "card", label: "Показатели", href: month ? `${base}?${month}` : base, icon: LayoutDashboard },
    { key: "day", label: "День ТП: визиты и продажи", href: day ? `${base}/day?date=${day}` : `${base}/day`, icon: CalendarDays },
    { key: "route", label: "Маршрут и GPS", href: day ? `${base}/route?date=${day}` : `${base}/route`, icon: MapPinned },
    { key: "worktime", label: "Рабочее время", href: `${base}/worktime`, icon: AlarmClock },
  ];
  return (
    <nav aria-label={t("Разделы ТП")} className="mb-4 flex flex-wrap gap-1 border-b border-line">
      {tabs.map((tab) => {
        const on = tab.key === active;
        const Icon = tab.icon;
        return (
          <Link
            key={tab.key}
            href={tab.href}
            aria-current={on ? "page" : undefined}
            className={`-mb-px inline-flex h-10 items-center gap-1.5 border-b-2 px-3 text-sm font-medium ${
              on ? "border-accent text-ink" : "border-transparent text-ink-3 hover:text-ink"
            }`}
          >
            <Icon aria-hidden className={`size-4 ${on ? "text-accent-strong" : "text-ink-4"}`} />
            {t(tab.label)}
          </Link>
        );
      })}
    </nav>
  );
}
