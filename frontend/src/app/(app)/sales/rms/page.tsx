import { Rms } from "@/components/sales/rms";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { getT } from "@/i18n/server";
import { apiGet } from "@/lib/server-api";
import { monthLabel, num, plural } from "@/lib/sales/format";
import type { RmsView } from "@/lib/sales/rms";
import { apiQuery, periodQuery, type SalesSearchParams } from "@/lib/sales/query";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Все РМ · Продажи") };
}

/**
 * «Все РМ»: каждый региональный менеджер — его план и факт, статус, прогресс команды (регионы с супервайзерами, ТП). Вся организация — все РМ,
 * РМ — только он сам (сервер; СВР и ТП — «Нет доступа»). Период и план регионов (РОП / «Завод») — в полосе раздела.
 */
export default async function RmsPage({ searchParams }: { searchParams: Promise<SalesSearchParams> }) {
  const t = await getT();
  const sp = await searchParams;
  const data = await apiGet<RmsView>(`/api/sales/rms${apiQuery(sp)}`, "/sales/rms");
  const { period } = data;
  const count = data.managers.length;
  const plan = period.plan === "factory" ? t("план «Завод»") : t("план РОП");

  return (
    <SalesFrame
      title={t("Все РМ")}
      subtitle={t(count === 1 ? "{month} · {plan} · {n} {rm}, его команда и прогресс" : "{month} · {plan} · {n} {rm}, их команды и прогресс", {
        month: monthLabel(period.year, period.month, t),
        plan,
        n: num(count),
        rm: t(plural(count, ["региональный менеджер", "региональных менеджера", "региональных менеджеров"])),
      })}
      sp={sp}
      period={period}
    >
      {/* Ключ по месяцу: смена месяца сбрасывает раскрытые карточки, поиск и фильтры. */}
      <Rms key={`${period.year}-${period.month}`} data={data} query={periodQuery(sp)} />
    </SalesFrame>
  );
}
