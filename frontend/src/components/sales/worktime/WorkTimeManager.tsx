"use client";

import Link from "next/link";
import { useCallback, useEffect, useMemo, useState } from "react";
import { CalendarClock, ChevronLeft, ChevronRight, ClipboardList, FileSpreadsheet, RefreshCw, Settings2, Users } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import {
  PRESETS,
  STATUS_FILTERS,
  apiDays,
  dmy,
  duration,
  hours,
  isDay,
  lateText,
  monthStart,
  planText,
  query,
  shiftDay,
  tashkentDateTime,
  type DayInput,
  type WorkDayRow,
  type WorkDayTable,
  type WorkFilterOptions,
  type WorkReport,
  type WorkReportRow,
  type WorkSettings,
} from "@/lib/sales/worktime";
import { DayFlags, MarkCell, Message, StatusPill, Tile, WeekEditor, card, field, primary, secondary } from "./WorkTimeParts";

export type WorkView = "day" | "report" | "schedules" | "settings";
export type WorkFilters = { region: string; direction: string; supervisor: string; agent: string; status: string };
const NO_FILTERS: WorkFilters = { region: "", direction: "", supervisor: "", agent: "", status: "" };

/** Перерыв из подписи плана сервера («09:00–18:00, перерыв 13:00–14:00») — «13:00–14:00» или null. */
export const breakOf = (title: string | null) => title?.match(/перерыв (\d{2}:\d{2}–\d{2}:\d{2})/)?.[1] ?? null;

/** Адрес страницы с видом, датой, периодом и фильтрами — чтобы ссылкой можно было поделиться и вернуться (уведомления ведут сюда же). */
function pageUrl(view: WorkView, date: string, from: string, to: string, f: WorkFilters, today: string) {
  return `/sales/worktime${query({
    view: view === "day" ? null : view,
    date: view === "day" && date !== today ? date : null,
    from: view === "report" ? from : null,
    to: view === "report" ? to : null,
    region: f.region,
    direction: f.direction,
    supervisor: f.supervisor,
    agent: f.agent,
    status: f.status,
  })}`;
}

const filterQuery = (f: WorkFilters) => ({ region: f.region, direction: f.direction, supervisor: f.supervisor, agent: f.agent, status: f.status });

/** Фильтры: подразделение (регион), РМ (направление), супервайзер, ТП, статус. Списки — из ответа сервера (только охват пользователя). */
function Filters({ options, value, onChange, withStatus = true }: { options: WorkFilterOptions | null; value: WorkFilters; onChange: (f: WorkFilters) => void; withStatus?: boolean }) {
  const t = useT();
  const set = (patch: Partial<WorkFilters>) => onChange({ ...value, ...patch });
  const any = Object.values(value).some(Boolean);
  return (
    <>
      <label className="text-sm">
        <span className="mb-1 block text-xs text-ink-3">{t("Подразделение")}</span>
        <select className={`${field} max-w-[14rem]`} value={value.region} onChange={(e) => set({ region: e.target.value })}>
          <option value="">{t("Все")}</option>
          {options?.regions.map((o) => (
            <option key={o.id} value={o.id}>
              {o.name}
            </option>
          ))}
        </select>
      </label>
      {(options?.directions.length ?? 0) > 1 && (
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("РМ (направление)")}</span>
          <select className={`${field} max-w-[14rem]`} value={value.direction} onChange={(e) => set({ direction: e.target.value })}>
            <option value="">{t("Все")}</option>
            {options?.directions.map((o) => (
              <option key={o.id} value={o.id}>
                {o.name}
              </option>
            ))}
          </select>
        </label>
      )}
      {(options?.supervisors.length ?? 0) > 0 && (
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("Супервайзер")}</span>
          <select className={`${field} max-w-[14rem]`} value={value.supervisor} onChange={(e) => set({ supervisor: e.target.value })}>
            <option value="">{t("Все")}</option>
            {options?.supervisors.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </select>
        </label>
      )}
      <label className="text-sm">
        <span className="mb-1 block text-xs text-ink-3">{t("ТП")}</span>
        <select className={`${field} max-w-[16rem]`} value={value.agent} onChange={(e) => set({ agent: e.target.value })}>
          <option value="">{t("Все")}</option>
          {options?.agents.map((o) => (
            <option key={o.id} value={o.id}>
              {o.name}
            </option>
          ))}
        </select>
      </label>
      {withStatus && (
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("Статус")}</span>
          <select className={field} value={value.status} onChange={(e) => set({ status: e.target.value })}>
            {STATUS_FILTERS.map((s) => (
              <option key={s.value} value={s.value}>
                {t(s.label)}
              </option>
            ))}
          </select>
        </label>
      )}
      {any && (
        <button type="button" className="h-9 self-end text-sm font-medium text-accent-strong hover:underline" onClick={() => onChange(NO_FILTERS)}>
          {t("Сбросить")}
        </button>
      )}
    </>
  );
}

/** Когда загружены визиты Linko: без свежих данных «не начал» не ставится — «Ждём данные Linko». */
function LinkoNote({ syncedAt }: { syncedAt: string | null }) {
  const t = useT();
  return (
    <p className="text-xs text-ink-3">
      {syncedAt ? t("Визиты Linko загружены {time}.", { time: tashkentDateTime(syncedAt) }) : t("Визиты Linko ещё не загружались.")}{" "}
      {t("Начало дня — первый визит в Linko, окончание — последний визит (после конца смены). Исправление руководителя сильнее визита.")}
    </p>
  );
}

const agentHref = (id: number) => `/sales/agents/${id}/worktime`;

/** Таблица дня: Агент | График | Начало | Факт. начало | Опоздание | Факт. окончание | Статус. */
function DayView({ today, filters, setFilters, date, setDate }: { today: string; filters: WorkFilters; setFilters: (f: WorkFilters) => void; date: string; setDate: (d: string) => void }) {
  const t = useT();
  const [data, setData] = useState<WorkDayTable | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setData(await bff<WorkDayTable>(`sales/worktime/day${query({ date, ...filterQuery(filters) })}`));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setLoading(false);
    }
  }, [date, filters]);

  useEffect(() => {
    void load();
  }, [load]);

  // Сегодняшняя таблица обновляется сама раз в 2 минуты (как и уведомления на сервере).
  useEffect(() => {
    if (date !== today) return;
    const id = window.setInterval(() => void load(), 120_000);
    return () => window.clearInterval(id);
  }, [date, today, load]);

  const c = data?.counts;
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("Дата")}</span>
          <div className="flex items-center gap-1">
            <button type="button" className={`${secondary} w-9 px-0`} aria-label={t("Предыдущий день")} onClick={() => setDate(shiftDay(date, -1))}>
              <ChevronLeft aria-hidden className="size-4" />
            </button>
            <input type="date" className={field} value={date} onChange={(e) => isDay(e.target.value) && setDate(e.target.value)} aria-label={t("Дата")} />
            <button type="button" className={`${secondary} w-9 px-0`} aria-label={t("Следующий день")} disabled={date >= today} onClick={() => setDate(shiftDay(date, 1))}>
              <ChevronRight aria-hidden className="size-4" />
            </button>
            {date !== today && (
              <button type="button" className="ml-1 text-sm font-medium text-accent-strong hover:underline" onClick={() => setDate(today)}>
                {t("Сегодня")}
              </button>
            )}
          </div>
        </div>
        <Filters options={data?.options ?? null} value={filters} onChange={setFilters} />
        <button type="button" className={`${secondary} ml-auto`} disabled={loading} onClick={() => void load()}>
          <RefreshCw aria-hidden className={`size-4 ${loading ? "animate-spin" : ""}`} />
          {t("Обновить")}
        </button>
      </div>
      <Message text={error} tone="bad" />
      {c && (
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-4 xl:grid-cols-8">
          <Tile label="ТП" value={c.agents} />
          <Tile label="По графику" value={c.planned} />
          <Tile label="Работают" value={c.working} tone="accent" />
          <Tile label="Завершили" value={c.finished} tone="ok" />
          <Tile label="Не начали" value={c.notStarted} tone={c.notStarted ? "bad" : "ink"} />
          <Tile label="Опоздали" value={c.late} tone={c.late ? "bad" : "ink"} hint="Начали позже допуска или ещё не начали после начала смены" />
          <Tile label="Ранний уход" value={c.earlyLeave} tone={c.earlyLeave ? "warn" : "ink"} />
          <Tile label="Отсутствуют" value={c.absent} tone={c.absent ? "bad" : "ink"} />
        </div>
      )}
      {data && <LinkoNote syncedAt={data.linkoSyncedAt} />}
      {data && c && c.noSchedule > 0 && (
        <p className="text-sm text-ink-2">
          {t("Без графика: {n} ТП — опоздание и отсутствие у них не считаются.", { n: c.noSchedule })}
        </p>
      )}
      <section className={`${card} p-0 sm:p-0`} aria-label={t("Рабочее время ТП за день")}>
        {/* Телефон: карточки — статус, факт и опоздание видны без прокрутки вбок. */}
        <ul className="divide-y divide-line md:hidden">
          {data?.rows.map((r: WorkDayRow) => (
            <li key={r.agentId} className="px-4 py-3">
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <Link href={agentHref(r.agentId)} className="font-medium text-ink hover:text-accent-strong hover:underline">
                    {r.name}
                  </Link>
                  <div className="text-xs text-ink-3">{[r.regionName, r.supervisor].filter(Boolean).join(" · ")}</div>
                </div>
                <StatusPill status={r.status} />
              </div>
              <dl className="mt-2 grid grid-cols-3 gap-2 text-xs">
                <div>
                  <dt className="text-ink-3">{t("График")}</dt>
                  <dd className="mt-0.5 tabular-nums text-ink-2">{planText(r, t)}</dd>
                </div>
                <div>
                  <dt className="text-ink-3">{t("Факт. начало")}</dt>
                  <dd className="mt-0.5">
                    <MarkCell mark={r.start} />
                  </dd>
                </div>
                <div>
                  <dt className="text-ink-3">{t("Факт. окончание")}</dt>
                  <dd className="mt-0.5">
                    <MarkCell mark={r.end} lastLinko={r.lastLinkoMark} />
                  </dd>
                </div>
              </dl>
              {(r.lateMinutes || r.status === "not_started") && (
                <p className="mt-1.5 text-xs font-semibold tabular-nums text-bad">
                  {t("Опоздание")}: {lateText(r, t)}
                </p>
              )}
              <DayFlags row={r} />
            </li>
          ))}
        </ul>
        <div className="hidden overflow-x-auto md:block">
          <table className="w-full min-w-[58rem] text-sm">
            <thead>
              <tr className="border-b border-line text-left text-xs text-ink-3">
                <th className="px-4 py-2.5 font-medium">{t("Агент")}</th>
                <th className="py-2.5 pr-3 font-medium">{t("График")}</th>
                <th className="py-2.5 pr-3 font-medium">{t("Начало")}</th>
                <th className="py-2.5 pr-3 font-medium">{t("Факт. начало")}</th>
                <th className="py-2.5 pr-3 font-medium">{t("Опоздание")}</th>
                <th className="py-2.5 pr-3 font-medium">{t("Факт. окончание")}</th>
                <th className="py-2.5 pr-4 font-medium">{t("Статус")}</th>
              </tr>
            </thead>
            <tbody>
              {data?.rows.map((r: WorkDayRow) => {
                const pause = breakOf(r.planTitle);
                return (
                  <tr key={r.agentId} className="border-b border-line align-top last:border-0 hover:bg-muted/40">
                    <td className="px-4 py-2">
                      <Link href={agentHref(r.agentId)} className="font-medium text-ink hover:text-accent-strong hover:underline">
                        {r.name}
                      </Link>
                      <div className="text-xs text-ink-3">{[r.regionName, r.supervisor].filter(Boolean).join(" · ")}</div>
                    </td>
                    <td className="py-2 pr-3 tabular-nums text-ink-2">
                      {planText(r, t)}
                      {pause && <div className="text-xs text-ink-3">{t("перерыв {time}", { time: pause })}</div>}
                    </td>
                    <td className="py-2 pr-3 tabular-nums text-ink">{r.planStart ?? "—"}</td>
                    <td className="py-2 pr-3">
                      <MarkCell mark={r.start} />
                    </td>
                    <td className={`py-2 pr-3 tabular-nums ${r.lateMinutes || r.status === "not_started" ? "font-semibold text-bad" : "text-ink-2"}`}>{lateText(r, t)}</td>
                    <td className="py-2 pr-3">
                      <MarkCell mark={r.end} lastLinko={r.lastLinkoMark} />
                    </td>
                    <td className="py-2 pr-4">
                      <StatusPill status={r.status} />
                      <DayFlags row={r} />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {data && data.rows.length === 0 && (
          <p className="px-4 py-6 text-center text-sm text-ink-2">
            {Object.values(filters).some(Boolean) ? t("По этим фильтрам ТП нет.") : t("В охвате нет ТП с данными за этот месяц.")}
          </p>
        )}
        {!data && !error && <div className="h-40 animate-pulse bg-muted" aria-busy="true" aria-label={t("Загрузка")} />}
      </section>
    </div>
  );
}

type SortKey = "name" | "lateCount" | "lateMinutes" | "earlyLeaveCount" | "workedMinutes" | "fullDays" | "absences" | "overtimeMinutes";

/** Отчёт за период: итоги по ТП (опоздания, ранний уход, отработано, полные дни, отсутствия, переработка) и выгрузка в Excel. */
function ReportView({
  today,
  filters,
  setFilters,
  from,
  to,
  setPeriod,
  canExport,
}: {
  today: string;
  filters: WorkFilters;
  setFilters: (f: WorkFilters) => void;
  from: string;
  to: string;
  setPeriod: (from: string, to: string) => void;
  canExport: boolean;
}) {
  const t = useT();
  const [data, setData] = useState<WorkReport | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [sort, setSort] = useState<{ key: SortKey; desc: boolean }>({ key: "lateMinutes", desc: true });
  const reportFilters = { ...filters, status: "" };
  const q = query({ from, to, ...filterQuery(reportFilters) });

  useEffect(() => {
    let live = true;
    setLoading(true);
    bff<WorkReport>(`sales/worktime/report${q}`)
      .then((r) => live && (setData(r), setError(null)))
      .catch((e: Error) => live && setError(e.message))
      .finally(() => live && setLoading(false));
    return () => {
      live = false;
    };
  }, [q]);

  const rows = useMemo(() => {
    const list = [...(data?.rows ?? [])];
    list.sort((a, b) => {
      const v = sort.key === "name" ? a.name.localeCompare(b.name, "ru") : (a[sort.key] as number) - (b[sort.key] as number);
      return sort.desc ? -v : v;
    });
    return list;
  }, [data, sort]);

  const prevMonthEnd = shiftDay(monthStart(today), -1);
  const head = (key: SortKey, label: string, right = true) => (
    <th className={`py-2.5 pr-3 font-medium ${right ? "text-right" : ""}`} aria-sort={sort.key === key ? (sort.desc ? "descending" : "ascending") : undefined}>
      <button type="button" className="hover:text-ink" onClick={() => setSort({ key, desc: sort.key === key ? !sort.desc : key !== "name" })}>
        {t(label)}
        {sort.key === key ? (sort.desc ? " ↓" : " ↑") : ""}
      </button>
    </th>
  );
  const issues = (data?.days ?? []).filter((d) => d.lateMinutes || d.earlyLeaveMinutes || d.status === "absent" || d.status === "no_end");
  const total = data?.total;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("С")}</span>
          <input type="date" className={field} value={from} max={to} onChange={(e) => isDay(e.target.value) && setPeriod(e.target.value, to)} />
        </label>
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("По")}</span>
          <input type="date" className={field} value={to} min={from} max={today} onChange={(e) => isDay(e.target.value) && setPeriod(from, e.target.value)} />
        </label>
        <div className="flex gap-1 self-end">
          <button type="button" className={secondary} onClick={() => setPeriod(monthStart(today), today)}>
            {t("Этот месяц")}
          </button>
          <button type="button" className={secondary} onClick={() => setPeriod(monthStart(prevMonthEnd), prevMonthEnd)}>
            {t("Прошлый месяц")}
          </button>
          <button type="button" className={secondary} onClick={() => setPeriod(shiftDay(today, -6), today)}>
            {t("7 дней")}
          </button>
        </div>
        <Filters options={data?.options ?? null} value={reportFilters} onChange={(f) => setFilters({ ...f, status: filters.status })} withStatus={false} />
        {canExport && (
          <a href={`/bff/api/sales/worktime/report/xlsx${q}`} className={`${primary} ml-auto`} download>
            <FileSpreadsheet aria-hidden className="size-4" />
            {t("Скачать Excel")}
          </a>
        )}
      </div>
      <Message text={error} tone="bad" />
      {total && (
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-7">
          <Tile label="ТП в отчёте" value={data!.rows.length} />
          <Tile label="Полных дней" value={total.fullDays} tone="ok" hint="С началом и окончанием, без опоздания и раннего ухода" />
          <Tile label="Опозданий" value={`${total.lateCount} · ${duration(total.lateMinutes, t)}`} tone={total.lateCount ? "bad" : "ink"} />
          <Tile label="Ранних уходов" value={`${total.earlyLeaveCount} · ${duration(total.earlyLeaveMinutes, t)}`} tone={total.earlyLeaveCount ? "warn" : "ink"} />
          <Tile label="Отработано, ч" value={hours(total.workedMinutes)} />
          <Tile label="Отсутствий" value={total.absences} tone={total.absences ? "bad" : "ink"} />
          <Tile label="рабочее время::Переработка" value={duration(total.overtimeMinutes, t)} tone={total.overtimeMinutes ? "accent" : "ink"} />
        </div>
      )}
      {data && <LinkoNote syncedAt={data.linkoSyncedAt} />}
      <section className={`${card} p-0 sm:p-0`} aria-label={t("Итоги по ТП")}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[64rem] text-sm">
            <thead>
              <tr className="border-b border-line text-left text-xs text-ink-3">
                <th className="px-4 py-2.5 font-medium" aria-sort={sort.key === "name" ? (sort.desc ? "descending" : "ascending") : undefined}>
                  <button type="button" className="hover:text-ink" onClick={() => setSort({ key: "name", desc: sort.key === "name" ? !sort.desc : false })}>
                    {t("ТП")}
                    {sort.key === "name" ? (sort.desc ? " ↓" : " ↑") : ""}
                  </button>
                </th>
                <th className="py-2.5 pr-3 text-right font-medium">{t("Дней по графику")}</th>
                <th className="py-2.5 pr-3 text-right font-medium">{t("Начал")}</th>
                {head("fullDays", "Полных дней")}
                {head("lateCount", "Опозданий")}
                {head("lateMinutes", "Опоздание, всего")}
                {head("earlyLeaveCount", "Ранних уходов")}
                {head("workedMinutes", "Отработано, ч")}
                <th className="py-2.5 pr-3 text-right font-medium">{t("По графику, ч")}</th>
                {head("absences", "Отсутствий")}
                {head("overtimeMinutes", "рабочее время::Переработка")}
                <th className="py-2.5 pr-4 text-right font-medium" title={t("Дни без окончания / работа в выходной")}>
                  {t("Без окончания / в выходной")}
                </th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r: WorkReportRow) => (
                <tr key={r.agentId} className="border-b border-line last:border-0 hover:bg-muted/40">
                  <td className="px-4 py-2">
                    <Link href={agentHref(r.agentId)} className="font-medium text-ink hover:text-accent-strong hover:underline">
                      {r.name}
                    </Link>
                    <div className="text-xs text-ink-3">{[r.regionName, r.supervisor].filter(Boolean).join(" · ")}</div>
                  </td>
                  <td className="py-2 pr-3 text-right tabular-nums">{r.plannedDays}</td>
                  <td className="py-2 pr-3 text-right tabular-nums">{r.startedDays}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ok">{r.fullDays}</td>
                  <td className={`py-2 pr-3 text-right tabular-nums ${r.lateCount ? "font-semibold text-bad" : ""}`}>{r.lateCount}</td>
                  <td className="py-2 pr-3 text-right tabular-nums">{r.lateMinutes ? duration(r.lateMinutes, t) : "—"}</td>
                  <td className={`py-2 pr-3 text-right tabular-nums ${r.earlyLeaveCount ? "font-semibold text-warn" : ""}`}>
                    {r.earlyLeaveCount ? `${r.earlyLeaveCount} · ${duration(r.earlyLeaveMinutes, t)}` : "0"}
                  </td>
                  <td className="py-2 pr-3 text-right tabular-nums">{hours(r.workedMinutes)}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{hours(r.plannedMinutes)}</td>
                  <td className={`py-2 pr-3 text-right tabular-nums ${r.absences ? "font-semibold text-bad" : ""}`}>{r.absences}</td>
                  <td className="py-2 pr-3 text-right tabular-nums">{r.overtimeMinutes ? duration(r.overtimeMinutes, t) : "—"}</td>
                  <td className="py-2 pr-4 text-right tabular-nums text-ink-2">
                    {r.noEndDays} / {r.dayOffWorkDays}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {data && data.rows.length === 0 && <p className="px-4 py-6 text-center text-sm text-ink-2">{t("За период нет ТП с графиком или визитами.")}</p>}
        {(loading || (!data && !error)) && !data && <div className="h-40 animate-pulse bg-muted" aria-busy="true" aria-label={t("Загрузка")} />}
      </section>
      {issues.length > 0 && (
        <details className={card}>
          <summary className="cursor-pointer text-base font-semibold text-ink">{t("Нарушения по дням ({n})", { n: issues.length })}</summary>
          <div className="mt-3 overflow-x-auto">
            <table className="w-full min-w-[48rem] text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  <th className="py-2 pr-3 font-medium">{t("Дата")}</th>
                  <th className="py-2 pr-3 font-medium">{t("ТП")}</th>
                  <th className="py-2 pr-3 font-medium">{t("График")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Факт. начало")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Факт. окончание")}</th>
                  <th className="py-2 font-medium">{t("Статус")}</th>
                </tr>
              </thead>
              <tbody>
                {issues.map((d) => (
                  <tr key={`${d.agentId}-${d.date}`} className="border-b border-line align-top last:border-0">
                    <td className="py-1.5 pr-3 tabular-nums">{dmy(d.date)}</td>
                    <td className="py-1.5 pr-3">
                      <Link href={`${agentHref(d.agentId)}?from=${d.date}&to=${d.date}`} className="text-ink hover:text-accent-strong hover:underline">
                        {d.name}
                      </Link>
                    </td>
                    <td className="py-1.5 pr-3 tabular-nums text-ink-2">{planText(d, t)}</td>
                    <td className="py-1.5 pr-3">
                      <MarkCell mark={d.start} />
                      {d.lateMinutes ? <span className="ml-1 text-xs font-semibold text-bad">+{duration(d.lateMinutes, t)}</span> : null}
                    </td>
                    <td className="py-1.5 pr-3">
                      <MarkCell mark={d.end} />
                    </td>
                    <td className="py-1.5">
                      <StatusPill status={d.status} />
                      <DayFlags row={d} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </details>
      )}
    </div>
  );
}

/** Назначение графика и разовые изменения сразу нескольким ТП: выбор ТП из охвата (фильтры), одна сетка недели всем. */
function SchedulesView({ today, filters, setFilters }: { today: string; filters: WorkFilters; setFilters: (f: WorkFilters) => void }) {
  const t = useT();
  const [data, setData] = useState<WorkDayTable | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [picked, setPicked] = useState<Set<number>>(new Set());
  const [mode, setMode] = useState<"schedule" | "override">("schedule");
  const [days, setDays] = useState<DayInput[]>(PRESETS[0].days());
  const [validFrom, setValidFrom] = useState(today);
  const [note, setNote] = useState("");
  const [date, setDate] = useState(today);
  const [works, setWorks] = useState(false);
  const [start, setStart] = useState("09:00");
  const [end, setEnd] = useState("18:00");
  const [reason, setReason] = useState("");
  const listFilters = { ...filters, agent: "", status: "" };
  const q = query({ date: today, ...filterQuery(listFilters) });

  const load = useCallback(async () => {
    try {
      setData(await bff<WorkDayTable>(`sales/worktime/day${q}`));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    }
  }, [q]);

  useEffect(() => {
    void load();
  }, [load]);

  const rows = data?.rows ?? [];
  const allPicked = rows.length > 0 && rows.every((r) => picked.has(r.agentId));
  // Новый Set, прежний не меняется: React в dev вызывает функцию обновления дважды.
  const toggle = (id: number) =>
    setPicked((p) => {
      const next = new Set(p);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const submit = async (clear = false) => {
    if (picked.size === 0) return;
    setBusy(true);
    setError(null);
    setDone(null);
    const agentIds = [...picked];
    try {
      if (mode === "schedule") {
        await bff("sales/worktime/schedules", {
          method: "POST",
          body: JSON.stringify({ agentIds, validFrom, days: clear ? null : apiDays(days), clear, note: note || null }),
        });
        setDone(
          clear
            ? t("График снят у {n} ТП с {date}.", { n: agentIds.length, date: dmy(validFrom) })
            : t("График назначен {n} ТП с {date}.", { n: agentIds.length, date: dmy(validFrom) }),
        );
      } else {
        await bff("sales/worktime/overrides", {
          method: "POST",
          body: JSON.stringify({ agentIds, date, day: { works, start, end }, reason: reason || null }),
        });
        setDone(t("Разовое изменение на {date} сохранено у {n} ТП.", { n: agentIds.length, date: dmy(date) }));
      }
      setPicked(new Set());
      await load();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="grid gap-4 xl:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)]">
      <section className={card} aria-labelledby="wt-pick">
        <h2 id="wt-pick" className="text-base font-semibold text-ink">
          {t("ТП")}
        </h2>
        <div className="mt-3 flex flex-wrap items-end gap-3">
          <Filters options={data?.options ?? null} value={listFilters} onChange={(f) => setFilters({ ...f, agent: filters.agent, status: filters.status })} withStatus={false} />
        </div>
        <label className="mt-3 flex items-center gap-2 border-b border-line pb-2 text-sm font-medium text-ink">
          <input
            type="checkbox"
            className="size-4"
            checked={allPicked}
            disabled={rows.length === 0}
            onChange={() => setPicked(allPicked ? new Set() : new Set(rows.map((r) => r.agentId)))}
          />
          {t("Выбрать всех в списке ({n})", { n: rows.length })}
          {picked.size > 0 && <span className="ml-auto text-xs text-accent-strong">{t("выбрано: {n}", { n: picked.size })}</span>}
        </label>
        <ul className="max-h-[28rem] divide-y divide-line overflow-y-auto">
          {rows.map((r) => (
            <li key={r.agentId}>
              <label className="flex cursor-pointer items-center gap-2 py-1.5 text-sm">
                <input type="checkbox" className="size-4" checked={picked.has(r.agentId)} onChange={() => toggle(r.agentId)} />
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-ink">{r.name}</span>
                  <span className="block truncate text-xs text-ink-3">{[r.regionName, r.supervisor].filter(Boolean).join(" · ")}</span>
                </span>
                <span className="text-right text-xs tabular-nums text-ink-2">
                  {t("сегодня")}: {planText(r, t)}
                </span>
              </label>
            </li>
          ))}
        </ul>
        {data && rows.length === 0 && <p className="py-4 text-sm text-ink-2">{t("По этим фильтрам ТП нет.")}</p>}
      </section>

      <section className={card} aria-labelledby="wt-assign">
        <div className="flex flex-wrap items-center gap-1" role="tablist" aria-label={t("Что назначить")}>
          {(
            [
              ["schedule", "График с даты"],
              ["override", "Разово на дату"],
            ] as const
          ).map(([key, label]) => (
            <button
              key={key}
              type="button"
              role="tab"
              aria-selected={mode === key}
              onClick={() => setMode(key)}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${mode === key ? "bg-accent-soft text-accent-strong" : "text-ink-2 hover:bg-muted"}`}
            >
              {t(label)}
            </button>
          ))}
        </div>
        <h2 id="wt-assign" className="sr-only">
          {t("Назначение")}
        </h2>
        <div className="mt-3 space-y-3">
          <Message text={error} tone="bad" />
          <Message text={done} tone="ok" />
          {mode === "schedule" ? (
            <>
              <WeekEditor days={days} onChange={setDays} disabled={busy} />
              <div className="flex flex-wrap items-end gap-3">
                <label className="text-sm">
                  <span className="mb-1 block text-xs text-ink-3">{t("Действует с")}</span>
                  <input type="date" className={field} value={validFrom} onChange={(e) => isDay(e.target.value) && setValidFrom(e.target.value)} />
                </label>
                <label className="min-w-[14rem] flex-1 text-sm">
                  <span className="mb-1 block text-xs text-ink-3">{t("Комментарий")}</span>
                  <input className={`${field} w-full`} value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} />
                </label>
              </div>
              <p className="text-xs text-ink-3">{t("Прежний график не удаляется — новая версия действует с выбранной даты, прошлые дни считаются по прежней.")}</p>
              <div className="flex flex-wrap gap-2">
                <button type="button" className={primary} disabled={busy || picked.size === 0} onClick={() => void submit(false)}>
                  <CalendarClock aria-hidden className="size-4" />
                  {t("Назначить выбранным ({n})", { n: picked.size })}
                </button>
                <button type="button" className={secondary} disabled={busy || picked.size === 0} onClick={() => void submit(true)}>
                  {t("Снять график с этой даты")}
                </button>
              </div>
            </>
          ) : (
            <>
              <div className="flex flex-wrap items-end gap-3">
                <label className="text-sm">
                  <span className="mb-1 block text-xs text-ink-3">{t("Дата")}</span>
                  <input type="date" className={field} value={date} onChange={(e) => isDay(e.target.value) && setDate(e.target.value)} />
                </label>
                <label className="flex h-9 items-center gap-2 text-sm text-ink">
                  <input type="checkbox" checked={works} onChange={(e) => setWorks(e.target.checked)} className="size-4" />
                  {t("Рабочий день")}
                </label>
                {works && (
                  <>
                    <label className="text-sm">
                      <span className="mb-1 block text-xs text-ink-3">{t("Начало")}</span>
                      <input type="time" className={field} value={start} onChange={(e) => setStart(e.target.value)} />
                    </label>
                    <label className="text-sm">
                      <span className="mb-1 block text-xs text-ink-3">{t("Окончание")}</span>
                      <input type="time" className={field} value={end} onChange={(e) => setEnd(e.target.value)} />
                    </label>
                  </>
                )}
              </div>
              <label className="block text-sm">
                <span className="mb-1 block text-xs text-ink-3">{t("Причина")}</span>
                <input className={`${field} w-full`} value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} />
              </label>
              <p className="text-xs text-ink-3">{t("Разовое изменение заменяет график только на эту дату. Прежнее разовое изменение на ту же дату снимается и остаётся в истории.")}</p>
              <button type="button" className={primary} disabled={busy || picked.size === 0} onClick={() => void submit(false)}>
                <CalendarClock aria-hidden className="size-4" />
                {works ? t("Сохранить время выбранным ({n})", { n: picked.size }) : t("Сделать выходным выбранным ({n})", { n: picked.size })}
              </button>
            </>
          )}
        </div>
      </section>
    </div>
  );
}

/** Настройки для всей организации: допуски, источник факта, праздники, уведомления. Менять — «Графики работы ТП» + охват «вся организация». */
function SettingsView({ canEdit }: { canEdit: boolean }) {
  const t = useT();
  const [s, setS] = useState<WorkSettings | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    bff<WorkSettings>("sales/worktime/settings").then(setS, (e: Error) => setError(e.message));
  }, []);

  if (!s) return error ? <Message text={error} tone="bad" /> : <div className="h-40 animate-pulse rounded-2xl bg-muted" aria-busy="true" aria-label={t("Загрузка")} />;

  const set = (patch: Partial<WorkSettings>) => setS({ ...s, ...patch });
  const save = async () => {
    setBusy(true);
    setError(null);
    setDone(null);
    try {
      setS(await bff<WorkSettings>("sales/worktime/settings", { method: "PUT", body: JSON.stringify(s) }));
      setDone(t("Настройки сохранены."));
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  const num = (key: keyof WorkSettings, label: string, hint: string, max: number) => (
    <label className="block text-sm">
      <span className="mb-1 block font-medium text-ink">{t(label)}</span>
      <span className="flex items-center gap-2">
        <input
          type="number"
          min={0}
          max={max}
          className={`${field} w-24`}
          value={s[key] as number}
          disabled={!canEdit || busy}
          onChange={(e) => set({ [key]: Math.max(0, Math.min(max, Number(e.target.value) || 0)) })}
        />
        <span className="text-ink-3">{t("мин")}</span>
      </span>
      <span className="mt-1 block text-xs text-ink-3">{t(hint)}</span>
    </label>
  );
  const flag = (key: keyof WorkSettings, label: string, hint?: string) => (
    <label className="flex items-start gap-2 text-sm">
      <input type="checkbox" className="mt-0.5 size-4" checked={s[key] as boolean} disabled={!canEdit || busy} onChange={(e) => set({ [key]: e.target.checked })} />
      <span>
        <span className="font-medium text-ink">{t(label)}</span>
        {hint && <span className="block text-xs text-ink-3">{t(hint)}</span>}
      </span>
    </label>
  );

  return (
    <div className="space-y-4">
      <Message text={error} tone="bad" />
      <Message text={done} tone="ok" />
      {!canEdit && <Message text={t("Настройки меняет пользователь с правом «Графики работы ТП» и охватом «вся организация».")} tone="ok" />}
      <section className={card} aria-labelledby="wt-rules">
        <h2 id="wt-rules" className="text-base font-semibold text-ink">
          {t("Расчёт")}
        </h2>
        <div className="mt-3 grid gap-4 sm:grid-cols-3">
          {num("lateGraceMinutes", "Допуск опоздания", "Первый визит позже начала смены больше чем на столько — опоздание.", 120)}
          {num("earlyLeaveGraceMinutes", "Допуск раннего ухода", "Последний визит раньше конца смены больше чем на столько — ранний уход.", 120)}
          {num("overtimeMinMinutes", "Переработка от", "Последний визит позже конца смены не меньше чем на столько — переработка.", 240)}
        </div>
        <p className="mt-4 text-xs text-ink-3">
          {t("Начало дня — первый визит в Linko, окончание — последний визит (после конца смены). Исправление руководителя сильнее визита.")}
        </p>
        <div className="mt-5">{flag("holidaysOff", "Праздники — выходные", "Дни из справочника праздников OneBase («Настройки → Telegram → Отчёты → Дневной план») считаются выходными у всех ТП, если на дату нет разового изменения.")}</div>
      </section>
      <section className={card} aria-labelledby="wt-notify">
        <h2 id="wt-notify" className="text-base font-semibold text-ink">
          {t("Уведомления")}
        </h2>
        <div className="mt-3 space-y-3">
          {flag("notifyManagersLate", "Руководителю: ТП не начал рабочий день вовремя", "РМ и супервайзеру, в чей охват входит ТП, — один раз за день: после допуска опоздания визитов в Linko нет.")}
          {flag("notifyManagersEarlyLeave", "Руководителю: ТП завершил день раньше", "Последний визит раньше конца смены с учётом допуска — приходит после конца смены, когда визиты загружены.")}
          <div className="grid gap-4 sm:grid-cols-2">
            {num("remindBeforeStartMinutes", "ТП: напомнить до начала смены", "0 — не напоминать. Напоминание приходит ТП с учётной записью в OneBase.", 180)}
            {num("remindBeforeEndMinutes", "ТП: напомнить до окончания смены", "0 — не напоминать. Только если у ТП уже есть визиты за день.", 180)}
          </div>
        </div>
      </section>
      <div className="flex flex-wrap items-center gap-3">
        {canEdit && (
          <button type="button" className={primary} disabled={busy} onClick={() => void save()}>
            {t("Сохранить настройки")}
          </button>
        )}
        {s.updatedAt && (
          <span className="text-xs text-ink-3">
            {t("Изменено {date}", { date: tashkentDateTime(s.updatedAt) })}
            {s.updatedBy ? ` · ${s.updatedBy}` : ""}
          </span>
        )}
      </div>
    </div>
  );
}

/**
 * «Продажи → Рабочее время» для руководителя: день (кто начал, опоздал, ушёл раньше), отчёт за период с Excel, массовое назначение графиков
 * и разовых изменений, настройки. Что видно — решает охват на сервере (РМ — свои регионы, СВР — свои ТП, вся организация — все).
 */
export function WorkTimeManager({
  today,
  initial,
  canManage,
  canSettings,
  canExport,
}: {
  today: string;
  initial: { view: WorkView; date: string; from: string; to: string; filters: WorkFilters };
  canManage: boolean;
  canSettings: boolean;
  canExport: boolean;
}) {
  const t = useT();
  const [view, setView] = useState<WorkView>(initial.view);
  const [date, setDate] = useState(initial.date);
  const [from, setFrom] = useState(initial.from);
  const [to, setTo] = useState(initial.to);
  const [filters, setFilters] = useState<WorkFilters>(initial.filters);

  useEffect(() => {
    const url = pageUrl(view, date, from, to, filters, today);
    if (url !== `${window.location.pathname}${window.location.search}`) window.history.replaceState(null, "", url);
  }, [view, date, from, to, filters, today]);

  const views: { key: WorkView; label: string; icon: typeof Users }[] = [
    { key: "day", label: "День", icon: Users },
    { key: "report", label: "Отчёт", icon: ClipboardList },
    ...(canManage ? [{ key: "schedules" as const, label: "Графики", icon: CalendarClock }] : []),
    { key: "settings", label: "Настройки", icon: Settings2 },
  ];

  return (
    <div className="space-y-4">
      <nav className="flex flex-wrap gap-1 border-b border-line" aria-label={t("Рабочее время")}>
        {views.map((v) => {
          const on = v.key === view;
          const Icon = v.icon;
          return (
            <button
              key={v.key}
              type="button"
              aria-current={on ? "page" : undefined}
              onClick={() => setView(v.key)}
              className={`-mb-px inline-flex h-10 items-center gap-1.5 border-b-2 px-3 text-sm font-medium ${on ? "border-accent text-ink" : "border-transparent text-ink-3 hover:text-ink"}`}
            >
              <Icon aria-hidden className={`size-4 ${on ? "text-accent-strong" : "text-ink-4"}`} />
              {t(v.label)}
            </button>
          );
        })}
      </nav>
      {view === "day" && <DayView today={today} filters={filters} setFilters={setFilters} date={date} setDate={setDate} />}
      {view === "report" && (
        <ReportView
          today={today}
          filters={filters}
          setFilters={setFilters}
          from={from}
          to={to}
          setPeriod={(f, e) => (setFrom(f), setTo(e))}
          canExport={canExport}
        />
      )}
      {view === "schedules" && canManage && <SchedulesView today={today} filters={filters} setFilters={setFilters} />}
      {view === "settings" && <SettingsView canEdit={canSettings} />}
      <p className="text-xs text-ink-3">{t("Время — по Ташкенту. Опоздание, ранний уход, переработка и отработанное время считает сервер по графику и визитам Linko.")}</p>
    </div>
  );
}

