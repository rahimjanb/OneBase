"use client";

import Link from "next/link";
import { Fragment, useEffect, useMemo, useState } from "react";
import { ArrowDown, ArrowRight, ArrowUp, ChevronRight } from "lucide-react";
import { useT } from "@/i18n/client";
import type { T } from "@/i18n/core";
import { CopyButton, ExcelButton } from "./DataTable";
import { KpiTile, Note, Section, levelClass, levelTone } from "./bits";
import { dayMonth, kg, money, num, pct, tsvValue } from "@/lib/sales/format";
import { withQuery } from "@/lib/sales/query";
import {
  DEFAULT_SORT,
  NO_REGION,
  agentOptions,
  exportRows,
  nextPlanSort,
  selectPlan,
  signed,
  sortPlanRows,
  type PlanExecutionAgent,
  type PlanExecutionRegion,
  type PlanExecutionRow,
  type PlanExecutionView,
  type PlanMetric,
  type PlanSort,
  type PlanSortKey,
} from "@/lib/sales/plan-execution";
import type { TargetLevel } from "@/lib/sales/types";

const control = "h-9 rounded-lg border border-line bg-surface px-3 text-sm text-ink shadow-sm max-lg:h-11 max-lg:w-full";

/** Числа в единицах метрики: кг — целые (до 100 — с одним знаком), сумы — сокращённо («412,1 млн»). */
type Fmt = (value: number | null | undefined) => string;
const formatOf = (metric: PlanMetric, t: T): Fmt => (metric === "sum" ? (v) => money(v, t) : (v) => kg(v));

/** Колонки таблицы — в порядке ТЗ; sort — колонка сортируется по клику (отставание, продажи, % выполнения). */
const COLUMNS: { key: string; label: string; hint: string; sort?: PlanSortKey }[] = [
  { key: "plan", label: "План", hint: "утверждённый план месяца" },
  { key: "daily", label: "План в день", hint: "план ÷ рабочих дней месяца" },
  { key: "toDate", label: "По плану", hint: "накопительный план на отчётный день" },
  { key: "fact", label: "Факт продажи", hint: "продажи с 1-го числа", sort: "fact" },
  { key: "factShare", label: "Факт %", hint: "факт ÷ план месяца", sort: "exec" },
  { key: "lag", label: "Отставание", hint: "факт − план на дату: минус — отстаём, плюс — опережаем", sort: "lag" },
  { key: "lagShare", label: "Отставание %", hint: "отставание ÷ план месяца" },
  { key: "required", label: "В день по плану", hint: "(план − факт) ÷ оставшиеся рабочие дни" },
  { key: "forecast", label: "Прогноз", hint: "факт ÷ план на дату: сколько плана выйдет к концу месяца при нынешнем темпе" },
];

const SORTS: { key: PlanSortKey; label: string }[] = [
  { key: "lag", label: "Отставание" },
  { key: "fact", label: "Факт" },
  { key: "exec", label: "% плана" },
];

/** Телефон: сортировка списком — ключ и направление одной строкой (кнопки ряда не помещаются в ширину). */
const MOBILE_SORTS: { value: string; label: string }[] = [
  { value: "lag:asc", label: "Сильнее отстают" },
  { value: "lag:desc", label: "Сильнее опережают" },
  { value: "fact:desc", label: "Больше продали" },
  { value: "fact:asc", label: "Меньше продали" },
  { value: "exec:asc", label: "Ниже % плана" },
  { value: "exec:desc", label: "Выше % плана" },
  { value: "name:asc", label: "По названию" },
];

const tone = (level: TargetLevel | null | undefined) => (level ? levelClass(level) : "text-ink");

const pill: Record<TargetLevel, string> = { Good: "bg-ok-soft text-ok", Warning: "bg-warn-soft text-warn", Bad: "bg-bad-soft text-bad" };

/** Прогноз плашкой цвета уровня; без прогноза (план на дату ещё 0 или плана нет) — «—». */
function ForecastPill({ row }: { row: PlanExecutionRow }) {
  if (row.forecast == null) return <span className="text-ink-3">—</span>;
  return (
    <span className={`inline-flex rounded-full px-2 py-0.5 text-xs font-semibold tabular-nums ${row.level ? pill[row.level] : "bg-muted text-ink-2"}`}>
      {pct(row.forecast)}
    </span>
  );
}

/** «В день по плану»: план уже выполнен — «выполнен», иначе сумма в день. */
function Required({ row, fmt }: { row: PlanExecutionRow; fmt: Fmt }) {
  const t = useT();
  if (row.requiredDaily === 0) return <span className="text-ok">{t("выполнен")}</span>;
  return <>{fmt(row.requiredDaily)}</>;
}

/** Ячейки строки — в порядке COLUMNS. */
function Cells({ row, fmt, strong = false }: { row: PlanExecutionRow; fmt: Fmt; strong?: boolean }) {
  // px-2: девять числовых колонок и колонка с ФИО помещаются в 1440 px и в сумах («−244,8 млн»).
  const cell = `px-2 py-2.5 text-right tabular-nums whitespace-nowrap ${strong ? "font-semibold" : ""}`;
  return (
    <>
      <td className={cell}>{fmt(row.plan)}</td>
      <td className={`${cell} text-ink-2`}>{fmt(row.dailyPlan)}</td>
      <td className={`${cell} text-ink-2`}>{fmt(row.planToDate)}</td>
      <td className={cell}>{fmt(row.fact)}</td>
      <td className={cell}>{pct(row.factShare, 1)}</td>
      <td className={`${cell} ${tone(row.level)}`}>{signed(row.lag, (v) => fmt(v))}</td>
      <td className={`${cell} ${tone(row.level)}`}>{signed(row.lagShare, (v) => pct(v, 1))}</td>
      <td className={cell}>
        <Required row={row} fmt={fmt} />
      </td>
      <td className={`${cell} pr-4 sm:pr-5`}>
        <ForecastPill row={row} />
      </td>
    </>
  );
}

/** Точка цвета уровня у названия: видно отстающих, не читая цифры. */
function Dot({ level }: { level: TargetLevel | null }) {
  const color = level === "Good" ? "bg-ok" : level === "Warning" ? "bg-warn" : level === "Bad" ? "bg-bad" : "bg-line";
  return <span aria-hidden className={`mt-1.5 size-2 shrink-0 rounded-full ${color}`} />;
}

function regionName(r: PlanExecutionRegion, t: T) {
  return r.id === NO_REGION ? t(r.name) : r.name;
}

/** Подпись региона: супервайзер, число ТП, откуда план. */
function regionSub(r: PlanExecutionRegion, t: T): string {
  const agents = r.agents.filter((a) => a.home).length;
  return [
    r.supervisor,
    agents > 0 ? t("{n} ТП", { n: agents }) : null,
    r.planFrom === "agents" ? t("план — сумма планов ТП") : r.planFrom == null ? t("плана нет") : null,
  ]
    .filter(Boolean)
    .join(" · ");
}

function agentSub(a: PlanExecutionAgent, t: T): string {
  return [`ID ${a.agentId}`, a.isVacancy ? t("вакансия") : null, a.home ? null : t("продажи в чужом регионе, план — в своём")].filter(Boolean).join(" · ");
}

/** Сравнение плана региона с суммой планов его ТП (план региона — РОП / «Завод»): заметная разница — строкой под ТП. */
function planGap(r: PlanExecutionRegion): boolean {
  return r.planFrom === "region" && r.agentsPlan != null && r.row.plan != null && Math.abs(r.agentsPlan - r.row.plan) >= 1;
}

/**
 * «Выполнение плана» (ТЗ «Аналитика отставания от плана в профиле РМ»): фильтры «Регион» и «ТП» (период и план — в полосе раздела),
 * пять плиток, таблица регионов с раскрытием до ТП (на телефоне — карточки), сортировка, выгрузка. Фильтр и сортировка — в браузере
 * (данные охвата уже пришли), регион и ТП пишутся в адрес — ссылкой можно поделиться.
 */
export function PlanExecution({ data, query, region, agent }: { data: PlanExecutionView; query: string; region?: string | null; agent?: string | null }) {
  const t = useT();
  const fmt = formatOf(data.metric, t);
  const [regionId, setRegionId] = useState<string | null>(region ?? null);
  const [agentId, setAgentId] = useState<number | null>(agent && /^\d+$/.test(agent) ? Number(agent) : null);
  const [sort, setSort] = useState<PlanSort>(DEFAULT_SORT);
  const [open, setOpen] = useState<Set<string>>(() => new Set(data.regions.length === 1 ? [data.regions[0].id] : []));

  const selection = useMemo(() => selectPlan(data, regionId, agentId), [data, regionId, agentId]);
  const regions = useMemo(
    () =>
      sortPlanRows(selection.regions, (r) => r.row, (r) => r.name, sort).map((r) => ({
        ...r,
        agents: sortPlanRows(r.agents, (a) => a.row, (a) => a.name, sort),
      })),
    [selection, sort],
  );
  const agents = useMemo(() => agentOptions(data, selection.regionId), [data, selection.regionId]);
  const isOpen = (id: string) => selection.level !== "all" || open.has(id);
  const toggle = (id: string) =>
    setOpen((s) => {
      const next = new Set(s);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  // Регион и ТП — в адрес без перехода (данные те же): ссылкой можно поделиться, после обновления страницы выбор остаётся.
  useEffect(() => {
    const url = new URL(window.location.href);
    if (selection.regionId) url.searchParams.set("region", selection.regionId);
    else url.searchParams.delete("region");
    if (selection.agentId != null) url.searchParams.set("agent", String(selection.agentId));
    else url.searchParams.delete("agent");
    if (url.href !== window.location.href) window.history.replaceState(window.history.state, "", url);
  }, [selection.regionId, selection.agentId]);

  const metricHref = (metric: PlanMetric) => {
    const q = new URLSearchParams(query);
    if (metric === "sum") q.set("metric", "sum");
    if (selection.regionId) q.set("region", selection.regionId);
    if (selection.agentId != null) q.set("agent", String(selection.agentId));
    return withQuery("/sales/plan-execution", q.toString());
  };

  const header = [t("Регион / ТП"), t("Регион"), ...COLUMNS.map((c) => t(c.label))];
  const exported = () =>
    exportRows(regions, selection.level === "all" ? data.total : null, { header, total: t("Итого"), other: t("Прочие продажи") });
  const title = t("Выполнение плана · {unit}", { unit: data.metric === "sum" ? t("сум") : t("кг") });

  return (
    <>
      <div className="flex flex-wrap items-end gap-2.5 max-lg:grid max-lg:grid-cols-2">
        <select
          aria-label={t("Регион")}
          value={selection.regionId ?? ""}
          onChange={(e) => {
            setRegionId(e.target.value || null);
            setAgentId(null);
          }}
          className={`${control} lg:min-w-52`}
        >
          <option value="">{t("Все регионы")}</option>
          {data.regions.map((r) => (
            <option key={r.id} value={r.id}>
              {regionName(r, t)}
            </option>
          ))}
        </select>
        <select
          aria-label={t("ТП")}
          value={selection.agentId ?? ""}
          onChange={(e) => setAgentId(e.target.value ? Number(e.target.value) : null)}
          className={`${control} lg:min-w-60`}
        >
          <option value="">{t("Все ТП")}</option>
          {agents.map((a) => (
            <option key={a.id} value={a.id}>
              {selection.regionId ? a.name : `${a.name} · ${a.region}`}
            </option>
          ))}
        </select>
        <div className="flex overflow-hidden rounded-lg border border-line text-sm shadow-sm" role="group" aria-label={t("Единицы")}>
          {(["kg", "sum"] as const).map((m) => (
            <Link
              key={m}
              href={metricHref(m)}
              aria-current={data.metric === m ? "true" : undefined}
              className={`flex h-9 items-center px-3.5 max-lg:h-11 max-lg:flex-1 max-lg:justify-center ${data.metric === m ? "bg-accent text-white" : "bg-surface text-ink hover:bg-muted"}`}
            >
              {t(m === "kg" ? "кг" : "сум")}
            </Link>
          ))}
        </div>
        <select
          aria-label={t("Сортировка")}
          value={`${sort.key}:${sort.dir}`}
          onChange={(e) => {
            const [key, dir] = e.target.value.split(":") as [PlanSortKey, "asc" | "desc"];
            setSort({ key, dir });
          }}
          className={`${control} lg:hidden`}
        >
          {MOBILE_SORTS.map((o) => (
            <option key={o.value} value={o.value}>
              {t(o.label)}
            </option>
          ))}
        </select>
        <div className="flex items-center gap-2 max-lg:hidden">
          <span className="text-xs text-ink-3">{t("Сортировка")}</span>
          <div className="flex overflow-hidden rounded-lg border border-line text-sm shadow-sm" role="group" aria-label={t("Сортировка")}>
            {SORTS.map((s) => {
              const active = sort.key === s.key;
              return (
                <button
                  key={s.key}
                  type="button"
                  aria-pressed={active}
                  onClick={() => setSort((cur) => nextPlanSort(cur, s.key))}
                  className={`inline-flex h-9 items-center gap-1 px-3 ${active ? "bg-accent text-white" : "bg-surface text-ink hover:bg-muted"}`}
                >
                  {t(s.label)}
                  {active && (sort.dir === "asc" ? <ArrowUp className="size-3.5" /> : <ArrowDown className="size-3.5" />)}
                </button>
              );
            })}
          </div>
        </div>
      </div>

      <DaysLine data={data} />

      <Kpis row={selection.kpi} fmt={fmt} metric={data.metric} />

      <Section
        title={title}
        hint={selection.level === "all" ? t("нажмите на регион — его ТП") : undefined}
        actions={
          regions.length > 0 && (
            <>
              <CopyButton onCopy={() => exported().map((r) => r.map(tsvValue).join("\t")).join("\n")} />
              <ExcelButton name={t("Выполнение плана")} rows={exported} />
            </>
          )
        }
      >
        {regions.length === 0 ? (
          <p className="py-6 text-center text-sm text-ink-3">{t("Регионов с планом или продажами за этот месяц нет")}</p>
        ) : (
          <>
            <RegionTable regions={regions} total={selection.level === "all" && regions.length > 1 ? data.total : null} fmt={fmt} query={query} sort={sort} onSort={(k) => setSort((cur) => nextPlanSort(cur, k))} isOpen={isOpen} toggle={toggle} canToggle={selection.level === "all"} />
            <RegionCards regions={regions} total={selection.level === "all" && regions.length > 1 ? data.total : null} fmt={fmt} query={query} isOpen={isOpen} toggle={toggle} canToggle={selection.level === "all"} />
          </>
        )}
        <Method data={data} />
      </Section>
    </>
  );
}

/** Рабочие дни месяца, праздники и пороги цвета. */
function DaysLine({ data }: { data: PlanExecutionView }) {
  const t = useT();
  const { days, thresholds, period } = data;
  const holidays = days.holidays.map((h) => `${dayMonth(h.date)} — ${h.name}`).join(", ");
  const good = pct(thresholds.good);
  const bad = pct(thresholds.bad);
  return (
    // Дни и легенда — двумя строками всегда (не «как влезет»): высота блока не зависит от длины текста, скелет совпадает со страницей.
    <div className="mt-4 space-y-2 text-xs text-ink-2">
      <p className="tabular-nums">
        {period.closed
          ? t("Месяц закрыт · рабочих дней {total}", { total: num(days.total) })
          : t("Рабочих дней в месяце {total} · прошло {passed} · осталось {left}", { total: num(days.total), passed: num(days.elapsed, 1), left: num(days.remaining) })}
        {!period.closed && days.todayInProgress && <span className="text-ink-3"> {t("(сегодняшний день идёт — засчитан долей продаж)")}</span>}
        {holidays && <span className="text-ink-3"> · {t("праздники: {list}", { list: holidays })}</span>}
      </p>
      <p className="flex flex-wrap items-center gap-x-3 gap-y-1" aria-label={t("Цвета")}>
        <span className="inline-flex items-center gap-1.5">
          <span aria-hidden className="size-2 rounded-full bg-ok" />
          {t("от {good} плана на дату", { good })}
        </span>
        {thresholds.bad < thresholds.good && (
          <span className="inline-flex items-center gap-1.5">
            <span aria-hidden className="size-2 rounded-full bg-warn" />
            {`${bad}–${good}`}
          </span>
        )}
        <span className="inline-flex items-center gap-1.5">
          <span aria-hidden className="size-2 rounded-full bg-bad" />
          {t("ниже {bad}", { bad })}
        </span>
      </p>
    </div>
  );
}

/** Пять плиток ТЗ: общий план, факт, выполнение, отставание, прогноз — по охвату, выбранному региону или ТП. */
/** Подпись плитки — место под две строки всегда: высота ряда плиток не зависит от длины подписей (и совпадает со скелетом). */
function Sub({ children }: { children: React.ReactNode }) {
  // flow-root: верхний отступ полосы «Выполнения плана» не выпадает наружу (иначе эта плитка выше остальных на 4 px).
  return <span className="flow-root min-h-[3.25em]">{children}</span>;
}

function Kpis({ row, fmt, metric }: { row: PlanExecutionRow; fmt: Fmt; metric: PlanMetric }) {
  const t = useT();
  const unit = metric === "kg" ? t("кг") : undefined;
  const levelColor = row.level === "Bad" ? "bg-bad" : row.level === "Warning" ? "bg-warn" : "bg-accent";
  const mark = row.plan && row.planToDate != null ? Math.min(100, (row.planToDate / row.plan) * 100) : null;
  return (
    <div className="mt-3 grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5 max-sm:[&>*:last-child]:col-span-2">
      <KpiTile label={t("Общий план")} value={fmt(row.plan)} unit={row.plan != null ? unit : undefined}>
        <Sub>{row.plan != null ? t("в день {v}", { v: fmt(row.dailyPlan) }) : t("плана нет")}</Sub>
      </KpiTile>
      <KpiTile label={t("Факт продажи")} value={fmt(row.fact)} unit={unit}>
        <Sub>{row.planToDate != null ? t("по плану на дату {v}", { v: fmt(row.planToDate) }) : t("с 1-го числа")}</Sub>
      </KpiTile>
      <KpiTile label={t("Выполнение плана")} value={pct(row.factShare, 1)} tone={row.factShare == null ? "muted" : "ink"}>
        <Sub>
        <span className="relative mt-1 block h-1.5 w-full rounded-full bg-muted" title={t("метка — план на дату")}>
          <span className={`block h-full rounded-full ${levelColor}`} style={{ width: `${Math.min(100, Math.max(0, (row.factShare ?? 0) * 100))}%` }} />
          {mark != null && <span aria-hidden className="absolute -top-1 h-3.5 w-0.5 rounded bg-ink-2" style={{ left: `${mark}%` }} />}
        </span>
        <span className="mt-1 block">{mark != null ? t("на дату должно быть {pct}", { pct: pct(mark / 100, 1) }) : t("факт ÷ план месяца")}</span>
        </Sub>
      </KpiTile>
      <KpiTile label={t("Общее отставание")} value={signed(row.lag, (v) => fmt(v))} unit={row.lag != null ? unit : undefined} tone={row.level ? levelTone(row.level) : "ink"}>
        <Sub>{row.lagShare != null ? t("{pct} от плана · минус — отстаём", { pct: signed(row.lagShare, (v) => pct(v, 1)) }) : t("плана нет")}</Sub>
      </KpiTile>
      <KpiTile label={t("Прогноз")} value={pct(row.forecast)} tone={row.level ? levelTone(row.level) : "muted"}>
        <Sub>
          {row.forecastAmount != null
            ? row.requiredDaily != null && row.requiredDaily > 0
              ? t("≈ {v} к концу месяца · нужно {d} в день", { v: fmt(row.forecastAmount), d: fmt(row.requiredDaily) })
              : t("≈ {v} к концу месяца", { v: fmt(row.forecastAmount) })
            : t("прогноза ещё нет")}
        </Sub>
      </KpiTile>
    </div>
  );
}

type TableProps = {
  regions: PlanExecutionRegion[];
  total: PlanExecutionRow | null;
  fmt: Fmt;
  query: string;
  isOpen: (id: string) => boolean;
  toggle: (id: string) => void;
  canToggle: boolean;
};

/** Компьютер: таблица регионов, строка раскрывается до ТП и «Прочих продаж»; итог — внизу. */
function RegionTable({ regions, total, fmt, query, sort, onSort, isOpen, toggle, canToggle }: TableProps & { sort: PlanSort; onSort: (key: PlanSortKey) => void }) {
  const t = useT();
  const first = "sticky left-0 z-[1] pl-4 pr-3 sm:pl-5";
  return (
    <div className="-mx-4 overflow-x-auto max-lg:hidden sm:-mx-5">
      <table className="w-full min-w-max border-collapse text-sm">
        <thead>
          <tr className="border-b border-line">
            <th className={`${first} bg-surface-solid py-2 text-left`}>
              <button type="button" onClick={() => onSort("name")} className={`inline-flex items-center gap-1 text-[11px] font-semibold uppercase tracking-wide hover:text-ink ${sort.key === "name" ? "text-ink" : "text-ink-3"}`}>
                {t("Регион / ТП")}
                {sort.key === "name" && (sort.dir === "asc" ? <ArrowUp className="size-3" /> : <ArrowDown className="size-3" />)}
              </button>
            </th>
            {COLUMNS.map((c) => {
              const active = c.sort != null && sort.key === c.sort;
              const label = (
                <>
                  {t(c.label)}
                  {active && (sort.dir === "asc" ? <ArrowUp className="size-3" /> : <ArrowDown className="size-3" />)}
                </>
              );
              return (
                <th key={c.key} title={t(c.hint)} className="whitespace-nowrap px-2 py-2 text-right text-[11px] font-semibold uppercase tracking-wide text-ink-3 last:pr-4 sm:last:pr-5">
                  {c.sort ? (
                    <button type="button" onClick={() => onSort(c.sort!)} className={`inline-flex items-center gap-1 uppercase hover:text-ink ${active ? "text-ink" : ""}`}>
                      {label}
                    </button>
                  ) : (
                    label
                  )}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody>
          {regions.map((r) => {
            const opened = isOpen(r.id);
            const expandable = canToggle && (r.agents.length > 0 || r.other !== 0);
            return (
              <Fragment key={r.id}>
                <tr onClick={expandable ? () => toggle(r.id) : undefined} className={`group border-b border-line ${expandable ? "cursor-pointer hover:bg-muted" : ""} ${opened ? "bg-muted/60" : ""}`}>
                  <td className={`${first} py-2.5 ${opened ? "bg-muted-solid" : "bg-surface-solid"} ${expandable ? "group-hover:bg-muted-solid" : ""}`}>
                    <span className="flex items-start gap-1.5">
                      <ChevronRight className={`mt-0.5 size-4 shrink-0 text-ink-3 transition-transform ${opened ? "rotate-90" : ""} ${expandable || opened ? "" : "invisible"}`} />
                      <Dot level={r.row.level} />
                      <span className="min-w-0">
                        <span className="flex items-center gap-1.5">
                          <span className="whitespace-nowrap font-medium text-ink">{regionName(r, t)}</span>
                          {r.id !== NO_REGION && (
                            <Link
                              href={withQuery(`/sales/regions/${r.id}`, query)}
                              onClick={(e) => e.stopPropagation()}
                              aria-label={t("Открыть страницу региона")}
                              title={t("Открыть страницу региона")}
                              className="grid size-5 shrink-0 place-items-center rounded-md border border-line text-ink-3 hover:border-accent hover:text-accent"
                            >
                              <ArrowRight className="size-3" />
                            </Link>
                          )}
                        </span>
                        <span className="block whitespace-nowrap text-[11px] text-ink-3">{regionSub(r, t)}</span>
                      </span>
                    </span>
                  </td>
                  <Cells row={r.row} fmt={fmt} strong />
                </tr>
                {opened && (
                  <>
                    {r.agents.map((a) => (
                      <tr key={`${r.id}-${a.agentId}`} className="border-b border-line">
                        <td className={`${first} bg-surface-solid py-2 pl-9 sm:pl-10`}>
                          <span className="flex items-start gap-1.5 border-l-2 border-line pl-2.5">
                            <Dot level={a.row.level} />
                            <span className="min-w-0">
                              {/* Длинные ФИО Linko («370 SHahnoza opa (Jondor Kalxozbozor)») не раздвигают колонку: на 1440 px видны все столбцы. */}
                              <Link
                                href={withQuery(`/sales/agents/${a.agentId}`, query)}
                                title={a.name}
                                className="block max-w-[12rem] truncate text-ink hover:text-accent hover:underline"
                              >
                                {a.name}
                              </Link>
                              <span className="block max-w-[12rem] truncate text-[11px] text-ink-3">{agentSub(a, t)}</span>
                            </span>
                          </span>
                        </td>
                        <Cells row={a.row} fmt={fmt} />
                      </tr>
                    ))}
                    {r.other !== 0 && (
                      <tr className="border-b border-line text-ink-2">
                        <td className={`${first} bg-surface-solid py-2 pl-9 sm:pl-10`}>
                          <span className="block border-l-2 border-line pl-6">
                            <span className="block whitespace-nowrap">{t("Прочие продажи")}</span>
                            <span className="block max-w-[12rem] truncate text-[11px] text-ink-3" title={t("офис, каналы и продавцы вне команды — без плана")}>
                              {t("офис, каналы и продавцы вне команды — без плана")}
                            </span>
                          </span>
                        </td>
                        <td colSpan={3} />
                        <td className="px-2 py-2 text-right tabular-nums">{fmt(r.other)}</td>
                        <td colSpan={5} />
                      </tr>
                    )}
                    {planGap(r) && (
                      <tr className="border-b border-line">
                        <td colSpan={COLUMNS.length + 1} className="py-2 pl-[3.75rem] pr-4 text-xs text-ink-3 sm:pl-16">
                          {t("Утверждённый план региона — {region}, сумма планов его ТП в Linko — {agents}", { region: fmt(r.row.plan), agents: fmt(r.agentsPlan) })}
                        </td>
                      </tr>
                    )}
                  </>
                )}
              </Fragment>
            );
          })}
        </tbody>
        {total && (
          <tfoot>
            <tr className="border-t-2 border-line bg-muted/60">
              <td className={`${first} bg-muted-solid py-2.5 font-semibold`}>
                <span className="flex items-start gap-1.5 pl-[1.375rem]">
                  <Dot level={total.level} />
                  {t("Итого")}
                </span>
              </td>
              <Cells row={total} fmt={fmt} strong />
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );
}

/** Показатель карточки телефона: подпись капителью и значение. */
function CardStat({ label, children, className = "" }: { label: string; children: React.ReactNode; className?: string }) {
  const t = useT();
  return (
    <div className="min-w-0">
      {/* На телефоне подпись — место под две строки («В день по плану» переносится): высота карточки не зависит от подписей и языка. */}
      <dt className="text-[10px] font-medium uppercase tracking-[0.06em] text-ink-3 max-sm:min-h-[2lh]">{t(label)}</dt>
      <dd className={`mt-0.5 truncate text-sm font-semibold tabular-nums ${className}`}>{children}</dd>
    </div>
  );
}

function RowStats({ row, fmt }: { row: PlanExecutionRow; fmt: Fmt }) {
  return (
    <dl className="grid grid-cols-3 gap-x-3 gap-y-2.5">
      <CardStat label="План">{fmt(row.plan)}</CardStat>
      <CardStat label="По плану">{fmt(row.planToDate)}</CardStat>
      <CardStat label="Факт продажи">{fmt(row.fact)}</CardStat>
      <CardStat label="Отставание" className={tone(row.level)}>
        {signed(row.lag, (v) => fmt(v))}
      </CardStat>
      <CardStat label="В день по плану">
        <Required row={row} fmt={fmt} />
      </CardStat>
      <CardStat label="Факт %">{pct(row.factShare, 1)}</CardStat>
    </dl>
  );
}

/** Телефон и планшет: карточка региона с шестью показателями; нажатие — его ТП списком. */
function RegionCards({ regions, total, fmt, query, isOpen, toggle, canToggle }: TableProps) {
  const t = useT();
  return (
    <div className="space-y-3 lg:hidden">
      {regions.map((r) => {
        const opened = isOpen(r.id);
        const expandable = canToggle && (r.agents.length > 0 || r.other !== 0);
        return (
          <div key={r.id} className="overflow-hidden rounded-xl border border-line">
            <button
              type="button"
              onClick={expandable ? () => toggle(r.id) : undefined}
              aria-expanded={expandable ? opened : undefined}
              className={`flex w-full items-start gap-2 px-3.5 pb-2 pt-3 text-left ${expandable ? "active:bg-muted" : "cursor-default"}`}
            >
              <ChevronRight className={`mt-0.5 size-4 shrink-0 text-ink-3 transition-transform ${opened ? "rotate-90" : ""} ${expandable || opened ? "" : "invisible"}`} />
              <span className="min-w-0 flex-1">
                <span className="block truncate font-medium text-ink">{regionName(r, t)}</span>
                <span className="block truncate text-[11px] text-ink-3">{regionSub(r, t)}</span>
              </span>
              <ForecastPill row={r.row} />
            </button>
            <div className="px-3.5 pb-3 pl-[2.375rem]">
              <RowStats row={r.row} fmt={fmt} />
            </div>
            {opened && (
              <div className="border-t border-line bg-muted/40">
                {r.agents.map((a) => (
                  <div key={a.agentId} className="border-b border-line px-3.5 py-2.5 pl-[2.375rem] last:border-b-0">
                    <div className="flex items-start justify-between gap-2">
                      <span className="min-w-0">
                        <Link href={withQuery(`/sales/agents/${a.agentId}`, query)} className="block truncate text-sm font-medium text-ink">
                          {a.name}
                        </Link>
                        <span className="block truncate text-[11px] text-ink-3">{agentSub(a, t)}</span>
                      </span>
                      <ForecastPill row={a.row} />
                    </div>
                    <p className="mt-1 text-xs tabular-nums text-ink-2">
                      {a.row.plan != null
                        ? t("факт {fact} из {plan} · {lag} · нужно в день {req}", {
                            fact: fmt(a.row.fact),
                            plan: fmt(a.row.plan),
                            lag: signed(a.row.lag, (v) => fmt(v)),
                            req: a.row.requiredDaily === 0 ? t("выполнен") : fmt(a.row.requiredDaily),
                          })
                        : t("факт {fact} · плана нет", { fact: fmt(a.row.fact) })}
                    </p>
                  </div>
                ))}
                {r.other !== 0 && (
                  <p className="border-t border-line px-3.5 py-2.5 pl-[2.375rem] text-xs text-ink-2">
                    {t("Прочие продажи: {v} — офис, каналы и продавцы вне команды", { v: fmt(r.other) })}
                  </p>
                )}
              </div>
            )}
          </div>
        );
      })}
      {total && (
        <div className="rounded-xl border-2 border-line bg-muted/50 px-3.5 py-3">
          <div className="mb-2 flex items-center justify-between gap-2">
            <span className="font-semibold text-ink">{t("Итого")}</span>
            <ForecastPill row={total} />
          </div>
          <RowStats row={total} fmt={fmt} />
        </div>
      )}
    </div>
  );
}

/** Как считается: формулы ТЗ, рабочие дни, источники плана, цвета. */
function Method({ data }: { data: PlanExecutionView }) {
  const t = useT();
  const source =
    data.metric === "sum"
      ? t("В сумах планов регионов нет: план региона — сумма планов его ТП в сумах из Linko, факт — их выручка. «Итого» — как плитка «Выручка / план» во «Вторичке»: ТП с планом в сумах и их выручка; регионы без плана в сумах в итог не входят.")
      : data.planSource === "linko"
        ? t("Планов регионов на этот месяц нет: план региона — сумма планов его ТП из Linko, факт — их продажи. «Итого» — как во «Вторичке»: регионы без плана в итог не входят (их продажи не выполняют чужой план).")
        : t("План региона — {plan}, как во «Вторичке»; план ТП — его план из Linko (в своём регионе). Регион без плана входит в итог только фактом.", {
            plan: data.planSource === "factory" ? t("план «Завод»") : t("план РОП"),
          });
  return (
    <Note>
      {t(
        "План в день = план ÷ рабочих дней месяца; по плану = план в день × прошедшие рабочие дни; отставание = факт − по плану; отставание % = отставание ÷ план; в день по плану = (план − факт) ÷ оставшиеся рабочие дни; прогноз = факт ÷ по плану. Рабочие дни — понедельник–суббота без праздников из справочника OneBase; идущий сегодняшний день засчитывается долей уже пришедших продаж.",
      )}{" "}
      {source}{" "}
      {t("Цвет — по прогнозу: пороги меняются в «Настройки продаж → Цели». Данные обновляются после каждой синхронизации Linko.")}
    </Note>
  );
}
