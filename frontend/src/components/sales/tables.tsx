"use client";

import { useEffect, useState } from "react";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { Loader2 } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { DeltaPill, FlagCountPills, FlagPills, levelClass } from "./bits";
import { DataTable, NameCell, type Column } from "./DataTable";
import { kg, money, num, pct } from "@/lib/sales/format";
import type { BoughtItem, NewMarket, NotBoughtRow, Period, SameDaysRow, SilentMarket, SilentStoresView, TeamRow, UnitRow } from "@/lib/sales/types";

/** Строка продаж без региона: её имя «Без региона» — подпись сервера (переводится), у остальных строк имя — данные. */
const NO_REGION = "00000000-0000-0000-0000-000000000000";

const withQuery = (path: string, query: string) => (query ? `${path}?${query}` : path);

// ---------- Регионы ----------

const dayControl = "h-8 rounded-lg border border-line bg-surface px-2 text-xs text-ink shadow-sm max-lg:h-10";

/**
 * День «Плана на дату» по умолчанию — как на сервере (SalesAnalytics.PlanDayOf): отчётный день этого месяца, а пока данных за месяц нет — 1-е.
 * Не день dataThrough: в начале месяца это последний день прошлого месяца (31.01 в феврале).
 */
const defaultPlanDay = (period: Pick<Period, "workedDays">) => (period.workedDays > 0 ? period.workedDays : 1);

/**
 * «План на дату»: день месяца, к которому считается план таблицы регионов (planDay в адресе). День по умолчанию — без параметра.
 * Факт не меняется — он всегда на отчётный день; сервер пересчитывает только колонки «на дату» и «Итого».
 */
function PlanDayPicker({ period, planDay }: { period: Period; planDay: number }) {
  const t = useT();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const ym = `${period.year}-${String(period.month).padStart(2, "0")}`;
  const set = (value: string) => {
    const day = Number(value.slice(8, 10));
    if (!value.startsWith(ym) || !day) return;
    const next = new URLSearchParams(params);
    if (day === defaultPlanDay(period)) next.delete("planDay");
    else next.set("planDay", String(day));
    router.replace(`${pathname}?${next}`, { scroll: false });
  };
  return (
    <label className="inline-flex items-center gap-1.5 text-xs text-ink-3">
      {t("План на")}
      <input
        key={`${ym}-${planDay}`}
        type="date"
        aria-label={t("День, на который считается план")}
        className={dayControl}
        min={`${ym}-01`}
        max={`${ym}-${String(period.daysInMonth).padStart(2, "0")}`}
        defaultValue={`${ym}-${String(planDay).padStart(2, "0")}`}
        onChange={(e) => set(e.target.value)}
      />
    </label>
  );
}

/**
 * «Все регионы»: строка — регион, внизу «Итого» (с сервера: суммы строк, проценты — из общих сумм). period — идущий месяц: «План на дату»
 * (план × доля обычного хода месяца к дню плана — та же, что у прогноза), «Отклонение» (факт в плане − план на дату), «Вып. на дату»
 * и «У курьера, кг» (заказы «отдан» — в факт ещё не вошли), как «Все регионы» «Полевого контроля»; у закрытого месяца этих колонок нет.
 * Все цифры и цвета — с сервера, страница только показывает.
 */
export function RegionsTable({
  rows,
  total,
  query,
  title,
  hint,
  period,
  planDay,
  planSource,
}: {
  rows: UnitRow[];
  total?: UnitRow | null;
  query: string;
  title: string;
  hint?: string;
  period?: Period;
  planDay?: number | null;
  planSource?: string;
}) {
  const t = useT();
  const open = !!period && !period.closed && period.daysInMonth > 0 && planDay != null;
  // День плана — в пределах месяца: поле даты с «31» в 30-дневном месяце было бы пустым (сервер присылает день этого месяца).
  const shownDay = open ? Math.min(planDay!, period!.daysInMonth) : 0;
  const dayLabel = open ? `${String(shownDay).padStart(2, "0")}.${String(period!.month).padStart(2, "0")}` : "";
  const isTotal = (r: UnitRow) => r.kind === "total";
  const devCell = (r: UnitRow) => {
    const d = r.deviationKg ?? null;
    if (d === null) return kg(null);
    return <span className={r.executionToDateLevel ? levelClass(r.executionToDateLevel) : "text-ink-2"}>{`${d > 0 ? "+" : ""}${kg(d)}`}</span>;
  };
  const columns: Column<UnitRow>[] = [
    {
      key: "name",
      label: t("Регион"),
      value: (r) => (isTotal(r) ? t("Итого") : r.name),
      render: (r) =>
        isTotal(r) ? (
          <NameCell name={t("Итого")} />
        ) : (
          <NameCell name={r.id === NO_REGION ? t(r.name) : r.name} sub={r.subtitle} />
        ),
    },
    { key: "plan", label: t("План, кг"), align: "right", value: (r) => r.planKg, render: (r) => kg(r.planKg) },
    { key: "planFact", label: t("Факт в плане, кг"), align: "right", value: (r) => r.planFactKg, render: (r) => kg(r.planFactKg) },
    ...(open
      ? ([
          { key: "planToDate", label: t("План на {date}, кг", { date: dayLabel }), align: "right", value: (r) => r.planToDateKg ?? null, render: (r) => kg(r.planToDateKg ?? null) },
          { key: "deviation", label: t("Отклонение, кг"), align: "right", value: (r) => r.deviationKg ?? null, render: devCell },
          {
            key: "execToDate",
            label: t("Вып. на дату"),
            align: "right",
            value: (r) => r.executionToDate ?? null,
            render: (r) => <span className={r.executionToDateLevel ? levelClass(r.executionToDateLevel) : ""}>{pct(r.executionToDate ?? null)}</span>,
          },
        ] satisfies Column<UnitRow>[])
      : []),
    { key: "exec", label: t("Вып."), align: "right", value: (r) => r.execution, render: (r) => <span className={levelClass(r.executionLevel)}>{pct(r.execution)}</span> },
    { key: "fact", label: t("Факт всего, кг"), align: "right", value: (r) => r.factKg, render: (r) => kg(r.factKg) },
    { key: "forecast", label: t("Прогноз, кг"), align: "right", value: (r) => r.forecastKg, render: (r) => kg(r.forecastKg) },
    {
      key: "forecastExec",
      label: t("Прогноз вып."),
      align: "right",
      value: (r) => r.forecastExecution,
      render: (r) => <span className={levelClass(r.forecastExecutionLevel)}>{pct(r.forecastExecution)}</span>,
    },
    { key: "revenue", label: t("Выручка"), align: "right", value: (r) => r.revenue, render: (r) => money(r.revenue, t) },
    {
      key: "akb",
      label: t("АКБ / план"),
      align: "right",
      value: (r) => r.akb,
      // План АКБ из Linko — сумма планов АКБ ТП региона: процент — по АКБ этих ТП (подсказка), цвет — уровень сервера.
      render: (r) =>
        r.akbPlan ? (
          <span className="whitespace-nowrap" title={t("План АКБ ТП из Linko: {fact} из {plan} ({pct})", { fact: num(r.akbPlan.fact), plan: num(r.akbPlan.plan), pct: pct(r.akbPlan.execution) })}>
            {num(r.akb)} <span className="text-ink-3">/ {num(r.akbPlan.plan)}</span>{" "}
            <span className={r.akbPlan.level ? levelClass(r.akbPlan.level) : "text-ink-3"}>{pct(r.akbPlan.execution)}</span>
          </span>
        ) : (
          num(r.akb)
        ),
    },
    { key: "strike", label: t("Страйк"), align: "right", value: (r) => r.strike, render: (r) => pct(r.strike) },
    { key: "noOrder", label: t("Без заказа"), align: "right", value: (r) => r.visitsWithoutOrder, render: (r) => num(r.visitsWithoutOrder) },
    ...(open
      ? ([{ key: "inTransit", label: t("У курьера, кг"), align: "right", value: (r) => r.inTransitKg ?? null, render: (r) => kg(r.inTransitKg ?? null) }] satisfies Column<UnitRow>[])
      : []),
    {
      key: "flags",
      label: t("Флаги"),
      value: (r) => r.flags.critical * 1000 + r.flags.risk,
      render: (r) => <FlagCountPills flags={r.flags} />,
    },
  ];

  // Регионы с фактом без своего плана (план РОП / «Завод»): их факт входит в «Факт в плане» итога, а план — нет (как подпись под «Итого»
  // в «Полевом контроле»). У планов ТП из Linko такие регионы в выполнение не входят — подписи нет.
  const noPlan = planSource && planSource !== "linko" ? rows.filter((r) => r.planKg == null && r.factKg !== 0 && r.id !== NO_REGION) : [];
  const note = (
    <>
      {t("План — РОП или «Завод» (переключатель «План» вверху), «факт в плане» — все продажи региона; если планов регионов на месяц нет — план и факт ТП с планом в Linko. «Вып.» — факт в плане ÷ план месяца. «План на дату» — часть плана, которая к этому дню должна быть набрана по обычному ходу месяца (та же доля, что у прогноза: начало месяца медленнее конца, воскресенье — полдня); «Отклонение» — факт в плане − план на дату, «Вып. на дату» — факт в плане ÷ план на дату (на отчётный день совпадает с прогнозом выполнения). «Факт всего» — все продажи региона. Прогноз — факт, растянутый на месяц по обычному ходу месяца; у закрытого месяца прогноза нет. Страйк — заказы ТП региона, принятые в месяце ÷ их выполненные визиты (бывает больше 100%); «без заказа» — визиты минус заказы. АКБ / план — точки с чистой покупкой и сумма планов АКБ ТП из Linko (процент — по АКБ ТП с планом). «Итого» — те же правила по всем регионам: кг, выручка, «без заказа», «у курьера» и флаги — суммы строк, проценты — из общих сумм (не среднее регионов), АКБ — точки без повторов. Строки из одних нулей (канал в идущем месяце, филиал без продаж и ТП) не показываются.")}
      {noPlan.length > 0 && (
        <span className="mt-1 block">
          {t("Без плана: {list} — их факт входит в «Факт в плане» итога, план — нет.", {
            list: noPlan.map((r) => `${r.name} ${kg(r.factKg)} ${t("кг")}`).join(", "),
          })}
        </span>
      )}
    </>
  );

  return (
    <DataTable
      title={title}
      hint={hint}
      columns={columns}
      rows={rows}
      total={total}
      stickyHead
      actions={open ? <PlanDayPicker period={period!} planDay={shownDay} /> : undefined}
      rowKey={(r) => r.id}
      rowHref={(r) => (r.id === NO_REGION ? null : withQuery(`/sales/regions/${r.id}`, query))}
      note={note}
    />
  );
}

// ---------- К прошлому месяцу за те же дни ----------

export function SameDaysTable({
  rows,
  nameLabel,
  hint,
  link,
  query,
}: {
  rows: SameDaysRow[];
  nameLabel: string;
  hint: string;
  link?: "region" | "agent";
  query: string;
}) {
  const t = useT();
  const columns: Column<SameDaysRow>[] = [
    { key: "name", label: nameLabel, value: (r) => r.name, render: (r) => <NameCell name={r.id === NO_REGION ? t(r.name) : r.name} sub={r.subtitle} /> },
    { key: "kgBefore", label: t("Было, кг"), align: "right", value: (r) => r.kgBefore, render: (r) => kg(r.kgBefore) },
    { key: "kgNow", label: t("Стало, кг"), align: "right", value: (r) => r.kgNow, render: (r) => kg(r.kgNow) },
    { key: "kgDelta", label: "Δ", align: "right", value: (r) => r.kgDelta, render: (r) => <DeltaPill value={r.kgDelta} /> },
    { key: "sumBefore", label: t("Было, сум"), align: "right", value: (r) => r.sumBefore, render: (r) => money(r.sumBefore, t) },
    { key: "sumNow", label: t("Стало, сум"), align: "right", value: (r) => r.sumNow, render: (r) => money(r.sumNow, t) },
    { key: "sumDelta", label: "Δ ", align: "right", value: (r) => r.sumDelta, render: (r) => <DeltaPill value={r.sumDelta} /> },
    { key: "akb", label: t("ТТ"), align: "right", value: (r) => r.akbNow, render: (r) => num(r.akbNow) },
    { key: "akbDelta", label: "Δ  ", align: "right", value: (r) => r.akbDelta, render: (r) => <DeltaPill value={r.akbDelta} /> },
  ];

  return (
    <DataTable
      title={t("К прошлому месяцу за те же дни")}
      hint={hint}
      columns={columns}
      rows={rows}
      rowKey={(r) => r.id}
      rowHref={
        link === "region"
          ? (r) => (r.id === NO_REGION ? null : withQuery(`/sales/regions/${r.id}`, query))
          : link === "agent"
            ? (r) => withQuery(`/sales/agents/${r.id}`, query)
            : undefined
      }
      note={t("Прошлый месяц урезан до тех же чисел — иначе неполный текущий месяц выглядел бы как обвал. Сравниваются одни и те же числа месяца, поэтому выходные совпадают. ТТ — активная клиентская база (АКБ).")}
    />
  );
}

// ---------- Ещё не купили ----------

export function SilentList({ markets }: { markets: SilentMarket[] }) {
  const t = useT();
  if (markets.length === 0) return <p className="text-xs text-ink-3">{t("Все точки уже купили.")}</p>;
  return (
    <div className="max-h-72 overflow-y-auto">
      <table className="w-full text-xs">
        <thead>
          <tr className="text-left text-[11px] uppercase tracking-wide text-ink-3">
            <th className="py-1 pr-3 font-semibold">{t("Магазин")}</th>
            <th className="py-1 pr-3 text-right font-semibold">{t("кг в прошлом месяце")}</th>
            <th className="py-1 text-right font-semibold">{t("Выручка в прошлом месяце")}</th>
          </tr>
        </thead>
        <tbody>
          {markets.map((m) => (
            <tr key={m.marketId} className="border-t border-line">
              <td className="py-1.5 pr-3">
                {m.name} <span className="text-ink-3">№ {m.marketId}</span>
              </td>
              <td className="py-1.5 pr-3 text-right tabular-nums">{kg(m.prevKg)}</td>
              <td className="py-1.5 text-right tabular-nums">{money(m.prevRevenue, t)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** «Что брал»: товары прошлого месяца плашками (по кг, название обрезано — полное в подсказке) и «+N ещё». */
function BoughtPills({ items, total, names }: { items: BoughtItem[]; total: number; names: Record<string, string> }) {
  const t = useT();
  if (items.length === 0) return <span className="text-ink-3">{t("товаров нет")}</span>;
  const rest = total - items.length;
  return (
    <span className="flex flex-wrap gap-1">
      {items.map((i) => (
        <span
          key={i.productId}
          title={`${names[i.productId] ?? i.productId} · ${kg(i.kg)} ${t("кг")} · ${money(i.revenue, t)}`}
          className="inline-flex max-w-[15rem] items-center gap-1 rounded-full bg-muted px-2 py-0.5 text-[11px] text-ink-2"
        >
          <span className="truncate">{names[i.productId] ?? t("Товар {id}", { id: i.productId })}</span>
          <span className="shrink-0 tabular-nums text-ink-3">· {kg(i.kg)}</span>
        </span>
      ))}
      {rest > 0 && <span className="self-center text-[11px] text-ink-3">{t("+{n} ещё", { n: num(rest) })}</span>}
    </span>
  );
}

/**
 * «Ещё не купили» до магазинов: молчащие точки региона (agentId — одного ТП) с ТП и «что брал». Грузятся при раскрытии строки — по всей
 * республике молчащих тысячи, а открывают одну-две строки.
 */
export function SilentStores({ regionId, agentId, query }: { regionId: string; agentId?: string; query: string }) {
  const t = useT();
  const [view, setView] = useState<SilentStoresView | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [all, setAll] = useState(false);
  useEffect(() => {
    let alive = true;
    const q = new URLSearchParams(query);
    if (agentId) q.set("agent", agentId);
    if (all) q.set("all", "true");
    bff<SilentStoresView>(`sales/regions/${encodeURIComponent(regionId)}/silent?${q}`)
      .then((v) => alive && setView(v))
      .catch((e: Error) => alive && setError(e.message));
    return () => {
      alive = false;
    };
  }, [regionId, agentId, query, all]);

  if (error) return <p className="text-xs text-bad">{error}</p>;
  if (!view) {
    return (
      <span className="flex items-center gap-2 text-xs text-ink-3">
        <Loader2 className="size-3.5 animate-spin" />
        {t("Загрузка…")}
      </span>
    );
  }
  if (view.markets.length === 0) return <p className="text-xs text-ink-3">{t("Все точки уже купили.")}</p>;
  const withAgent = !agentId;
  // w-0 + min-w-full: широкий список не раздвигает таблицу «Ещё не купили» (её цифры остаются на месте) — прокручивается сам.
  return (
    <div className="w-0 min-w-full max-h-[420px] overflow-auto">
      <table className="w-full min-w-[640px] text-xs">
        <thead className="sticky top-0 bg-surface">
          <tr className="text-left text-[11px] uppercase tracking-wide text-ink-3">
            <th className="py-1 pr-3 font-semibold">{t("Магазин")}</th>
            {withAgent && <th className="py-1 pr-3 font-semibold">{t("ТП")}</th>}
            <th className="py-1 pr-3 text-right font-semibold">{t("кг в прошлом месяце")}</th>
            <th className="py-1 pr-3 text-right font-semibold">{t("Выручка в прошлом месяце")}</th>
            <th className="py-1 font-semibold">{t("Что брал")}</th>
          </tr>
        </thead>
        <tbody>
          {view.markets.map((m) => (
            <tr key={m.marketId} className="border-t border-line align-top">
              <td className="py-1.5 pr-3">
                {m.name} <span className="whitespace-nowrap text-ink-3">№ {m.marketId}</span>
              </td>
              {withAgent && <td className="py-1.5 pr-3">{m.agent ?? "—"}</td>}
              <td className="py-1.5 pr-3 text-right tabular-nums">{kg(m.prevKg)}</td>
              <td className="py-1.5 pr-3 text-right tabular-nums">{money(m.prevRevenue, t)}</td>
              <td className="min-w-[18rem] py-1.5">
                <BoughtPills items={m.items ?? []} total={m.sku} names={view.products} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {view.truncated && (
        <p className="mt-2 flex flex-wrap items-center gap-2 text-xs text-ink-3">
          {t("Показаны {shown} крупнейших из {total} по выручке прошлого месяца.", { shown: num(view.markets.length), total: num(view.silent) })}
          <button type="button" onClick={() => setAll(true)} className="font-semibold text-accent-strong underline decoration-dotted underline-offset-4">
            {t("Показать все")}
          </button>
        </p>
      )}
    </div>
  );
}

export function NotBoughtTable({
  rows,
  total,
  nameLabel,
  hint,
  workedDays,
  daysInMonth,
  expandable = false,
  drill,
}: {
  rows: NotBoughtRow[];
  /** Итог таблицы — считает сервер; noData у итога — нет данных хотя бы у одной строки. */
  total: NotBoughtRow;
  nameLabel: string;
  hint: string;
  workedDays: number;
  daysInMonth: number;
  expandable?: boolean;
  /**
   * Раскрытие до магазинов с «что брал» (запрос при раскрытии): строки — регионы (regionId не задан, id строки — регион) или ТП региона
   * regionId (id строки — ТП). query — период (year, month, plan).
   */
  drill?: { query: string; regionId?: string };
}) {
  const t = useT();
  const noData = total.noData;
  const columns: Column<NotBoughtRow>[] = [
    {
      key: "name",
      label: nameLabel,
      value: (r) => r.name,
      render: (r) => (
        <span className="flex items-center gap-2">
          <NameCell name={r.id === NO_REGION ? t(r.name) : r.name} sub={r.subtitle} />
          {r.noData && <span className="whitespace-nowrap rounded-full bg-muted px-1.5 py-0.5 text-[10px] font-medium text-ink-2">{t("нет данных")}</span>}
        </span>
      ),
    },
    { key: "base", label: t("База ТТ"), align: "right", value: (r) => r.base, render: (r) => num(r.base) },
    {
      key: "silent",
      label: t("Молчат"),
      align: "right",
      value: (r) => r.silent,
      render: (r) => (
        <span className={(expandable || drill) && r.silent > 0 ? "font-semibold text-accent-strong underline decoration-dotted underline-offset-4" : ""}>
          {num(r.silent)}
        </span>
      ),
    },
    { key: "share", label: t("Доля"), align: "right", value: (r) => r.share, render: (r) => pct(r.share) },
    { key: "prev", label: t("Их прошлый месяц"), align: "right", value: (r) => r.silentPrevRevenue, render: (r) => money(r.silentPrevRevenue, t) },
    { key: "new", label: t("Новых"), align: "right", value: (r) => r.new, render: (r) => num(r.new) },
  ];

  return (
    <DataTable
      title={t("Ещё не купили в этом месяце")}
      hint={hint}
      actions={
        <span className="rounded-full bg-muted px-2.5 py-1 text-xs tabular-nums text-ink-2">
          {t("{silent} из {base} ТТ", { silent: num(total.silent), base: num(total.base) })}
        </span>
      }
      columns={columns}
      rows={rows}
      rowKey={(r) => r.id}
      expand={
        drill
          ? (r) =>
              r.silent > 0 && r.id !== NO_REGION ? (
                <SilentStores regionId={drill.regionId ?? r.id} agentId={drill.regionId ? r.id : undefined} query={drill.query} />
              ) : null
          : expandable
            ? (r) => (r.silent > 0 ? <SilentList markets={r.silentMarkets} /> : null)
            : undefined
      }
      note={
        t(
          "Это рабочий список, а не отток: точки из прошлого месяца, которые ещё не покупали в этом. По ходу месяца список тает сам. Пройдено {worked} из {days} дней.",
          { worked: workedDays, days: daysInMonth },
        ) +
        (noData
          ? t(" «Нет данных» — в регионе за месяц нет ни одной покупки: это почти всегда дыра в данных, а не замолчавшая база, поэтому доли нет; в итог такие точки входят.")
          : "") +
        (drill ? t(" Нажмите на строку, чтобы увидеть магазины и что они брали.") : expandable ? t(" Нажмите на строку, чтобы увидеть магазины.") : "")
      }
    />
  );
}

// ---------- Команда ТП ----------

export function TeamTable({ rows, query }: { rows: TeamRow[]; query: string }) {
  const t = useT();
  const columns: Column<TeamRow>[] = [
    {
      key: "name",
      label: t("ТП"),
      value: (r) => r.name,
      render: (r) => (
        <span className="block min-w-[170px]">
          <span className="flex items-center gap-2 font-medium text-ink">
            {r.name}
            {r.isVacancy && <span className="rounded-full bg-muted px-1.5 py-0.5 text-[10px] font-medium text-ink-2">{t("вакансия")}</span>}
          </span>
          <span className="block text-xs text-ink-3">
            ID {r.agentId}
            {!r.isSalesRep && <span title={t("не ТП: в численность ТП, медианы и рейтинг не входит")}> · {t("не ТП")}{r.job ? ` (${r.job})` : ""}</span>}
          </span>
        </span>
      ),
    },
    {
      key: "plan",
      label: t("План ТП, кг"),
      align: "right",
      value: (r) => r.planKg,
      // В кг плана нет, а в Linko план по выручке есть (Ташкент) — не «—», а «в сумах»: план — в колонке «Выручка / план».
      render: (r) =>
        r.planKg == null && r.revenuePlan != null ? (
          <span className="whitespace-nowrap text-ink-3" title={t("в кг плана в Linko нет — план по выручке {sum} сум", { sum: money(r.revenuePlan, t) })}>
            {t("в сумах")}
          </span>
        ) : (
          kg(r.planKg)
        ),
    },
    { key: "fact", label: t("Факт, кг"), align: "right", value: (r) => r.factKg, render: (r) => kg(r.factKg) },
    { key: "exec", label: t("Вып."), align: "right", value: (r) => r.execution, render: (r) => <span className={levelClass(r.executionLevel)}>{pct(r.execution)}</span> },
    { key: "forecast", label: t("Прогноз, кг"), align: "right", value: (r) => r.forecastKg, render: (r) => kg(r.forecastKg) },
    {
      key: "forecastExec",
      label: t("Прогноз вып."),
      align: "right",
      value: (r) => r.forecastExecution,
      render: (r) => <span className={levelClass(r.forecastExecutionLevel)}>{pct(r.forecastExecution)}</span>,
    },
    {
      key: "revenue",
      label: t("Выручка / план"),
      align: "right",
      value: (r) => r.revenue,
      // План ТП по выручке из Linko: «факт / план» и процент, цвет — сервера (идущий месяц — по прогнозу); без плана — только факт.
      render: (r) =>
        r.revenuePlan != null ? (
          <span
            className="whitespace-nowrap"
            title={t("План по выручке из Linko: {fact} из {plan} сум · цвет — по прогнозу на конец месяца, у закрытого месяца — по факту", {
              fact: money(r.revenue, t),
              plan: money(r.revenuePlan, t),
            })}
          >
            {money(r.revenue, t)} <span className="text-ink-3">/ {money(r.revenuePlan, t)}</span>{" "}
            <span className={r.revenueLevel ? levelClass(r.revenueLevel) : "text-ink-3"}>{pct(r.revenueExecution)}</span>
          </span>
        ) : (
          money(r.revenue, t)
        ),
    },
    {
      key: "akb",
      label: t("АКБ / план"),
      align: "right",
      value: (r) => r.akb ?? 0,
      // План АКБ ТП из Linko: «факт / план» и процент; без плана — только факт.
      render: (r) =>
        r.akbPlan != null ? (
          <span className="whitespace-nowrap" title={t("{pct} плана АКБ", { pct: pct(r.akbExecution) })}>
            {num(r.akb ?? 0)} <span className="text-ink-3">/ {num(r.akbPlan)}</span>
          </span>
        ) : (
          num(r.akb ?? 0)
        ),
    },
    { key: "visits", label: t("Визиты"), align: "right", value: (r) => r.visits, render: (r) => num(r.visits) },
    { key: "orders", label: t("Заказы"), align: "right", value: (r) => r.orders, render: (r) => num(r.orders) },
    { key: "strike", label: t("Страйк"), align: "right", value: (r) => r.strike, render: (r) => pct(r.strike) },
    { key: "spv", label: t("Сум/визит"), align: "right", value: (r) => r.sumPerVisit, render: (r) => money(r.sumPerVisit, t) },
    { key: "cats", label: t("Категорий"), align: "right", value: (r) => r.categories, render: (r) => num(r.categories) },
    {
      key: "flags",
      label: t("Риск"),
      value: (r) => r.flags.filter((f) => f.severity === "Critical").length * 100 + r.flags.filter((f) => f.severity === "Risk").length,
      render: (r) => <FlagPills flags={r.flags} empty={r.isVacancy ? null : t("Замечаний нет")} />,
    },
  ];

  return (
    <DataTable
      title={t("Команда ТП")}
      hint={t("клик по строке — карточка агента")}
      columns={columns}
      rows={rows}
      rowKey={(r) => String(r.agentId)}
      rowHref={(r) => withQuery(`/sales/agents/${r.agentId}`, query)}
      note={t("Факт ТП — продажи агента в этом регионе. Заказы — принятые в месяце, страйк — заказы ÷ выполненные визиты, как в «Полевом контроле». Флаги считаются, только если у агента за месяц не меньше 20 визитов; сравнение — с медианой региона по ТП без вакансий, с 20+ визитами. Прогноз — только у идущего месяца. Выручка / план — план ТП по выручке из Linko; «в сумах» — в кг плана в Linko нет, только по выручке.")}
    />
  );
}

// ---------- Карточка агента ----------

export function SilentMarketsTable({ rows, base, revenue, workedDays, daysInMonth }: { rows: SilentMarket[]; base: number; revenue: number; workedDays: number; daysInMonth: number }) {
  const t = useT();
  const columns: Column<SilentMarket>[] = [
    { key: "name", label: t("Магазин"), value: (r) => r.name, render: (r) => <NameCell name={r.name} sub={t("Магазин № {id}", { id: r.marketId })} /> },
    { key: "kg", label: t("кг в прошлом месяце"), align: "right", value: (r) => r.prevKg, render: (r) => kg(r.prevKg) },
    { key: "revenue", label: t("Выручка в прошлом месяце"), align: "right", value: (r) => r.prevRevenue, render: (r) => money(r.prevRevenue, t) },
    { key: "sku", label: t("SKU всего"), align: "right", value: (r) => r.sku, render: (r) => num(r.sku) },
  ];

  return (
    <DataTable
      title={t("Ещё не купили в этом месяце")}
      hint={t("база — прошлый месяц, кто пока молчит")}
      actions={
        <span className="rounded-full bg-muted px-2.5 py-1 text-xs tabular-nums text-ink-2">
          {t("{silent} из {base} ТТ", { silent: num(rows.length), base: num(base) })} · {money(revenue, t)}
        </span>
      }
      columns={columns}
      rows={rows}
      rowKey={(r) => String(r.marketId)}
      empty={t("Все точки прошлого месяца уже купили")}
      note={t("Это рабочий список, а не отток: по ходу месяца список тает сам. Пройдено {worked} из {days} дней.", { worked: workedDays, days: daysInMonth })}
    />
  );
}

export function NewMarketsTable({ rows }: { rows: NewMarket[] }) {
  const t = useT();
  const columns: Column<NewMarket>[] = [
    { key: "name", label: t("Магазин"), value: (r) => r.name, render: (r) => <NameCell name={r.name} sub={t("Магазин № {id}", { id: r.marketId })} /> },
    { key: "kg", label: t("Факт, кг"), align: "right", value: (r) => r.kg, render: (r) => kg(r.kg) },
    { key: "revenue", label: t("Выручка"), align: "right", value: (r) => r.revenue, render: (r) => money(r.revenue, t) },
  ];

  return (
    <DataTable
      title={t("Новые точки")}
      hint={t("в прошлом месяце не покупали")}
      actions={<span className="rounded-full bg-muted px-2.5 py-1 text-xs tabular-nums text-ink-2">{num(rows.length)}</span>}
      columns={columns}
      rows={rows}
      rowKey={(r) => String(r.marketId)}
      empty={t("Новых точек пока нет")}
    />
  );
}

export function NotInDirectoryTable({ rows, query }: { rows: { agentId: number; name: string; kg: number; revenue: number }[]; query: string }) {
  const t = useT();
  const columns: Column<(typeof rows)[number]>[] = [
    { key: "name", label: t("Агент"), value: (r) => r.name, render: (r) => <NameCell name={r.name} sub={`ID ${r.agentId}`} /> },
    { key: "kg", label: t("Факт, кг"), align: "right", value: (r) => r.kg, render: (r) => kg(r.kg) },
    { key: "revenue", label: t("Выручка"), align: "right", value: (r) => r.revenue, render: (r) => money(r.revenue, t) },
  ];

  return (
    <DataTable
      title={t("Продают, но не заведены в справочнике")}
      hint={t("есть заказы, но в Linko у пользователя не должность «Агент»")}
      columns={columns}
      rows={rows}
      rowKey={(r) => String(r.agentId)}
      rowHref={(r) => withQuery(`/sales/agents/${r.agentId}`, query)}
      note={t("Справочник ТП ведётся в Linko: чтобы человек вошёл в команду, ему нужна должность «Агент» в Linko. Их продажи в итогах региона уже есть.")}
    />
  );
}
