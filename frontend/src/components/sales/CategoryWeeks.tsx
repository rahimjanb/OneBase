"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { WEEK_METRICS, weekChange, weekRange, type CategoryWeekRow, type CategoryWeeksView, type WeekMetric } from "@/lib/sales/category-weeks";
import { kg, money, num } from "@/lib/sales/format";
import { queryWith, withQuery } from "@/lib/sales/query";
import { DeltaPill, Note } from "./bits";
import { Section } from "./Section";

type T = ReturnType<typeof useT>;

function value(metric: WeekMetric, v: number, t: T): string {
  return metric === "kg" ? kg(v) : metric === "revenue" ? money(v, t) : num(v);
}

/**
 * «Неделя к неделе по категориям»: АКБ, объём, сумма и заказы недели (пн–вс) против прошлой недели за те же дни — по категориям отчёта
 * в охвате страницы. query — период и охват страницы («year=…&month=…&region=…»); без выбранной недели — последняя полная неделя месяца.
 */
export function CategoryWeeks({ query }: { query: string }) {
  const t = useT();
  const [week, setWeek] = useState<string | null>(null);
  const [data, setData] = useState<CategoryWeeksView | null>(null);
  const [error, setError] = useState<string | null>(null);
  // Телефон: один показатель (его три колонки), переключатель над таблицей; с 768 px — все четыре.
  const [metric, setMetric] = useState<WeekMetric>("akb");
  const request = useRef(0);

  useEffect(() => {
    const id = ++request.current;
    bff<CategoryWeeksView>(`sales/category-weeks?${queryWith(query, { week })}`)
      .then((v) => {
        if (id !== request.current) return;
        setData(v);
        setError(null);
      })
      .catch((e: Error) => id === request.current && setError(e.message));
  }, [query, week]);

  const nav = data && (
    <div className="flex items-center gap-1">
      <button
        type="button"
        className="grid size-9 place-items-center rounded-lg border border-line text-ink-2 hover:bg-muted disabled:opacity-40"
        disabled={!data.prevWeek}
        onClick={() => data.prevWeek && setWeek(data.prevWeek)}
        aria-label={t("Предыдущая неделя")}
      >
        <ChevronLeft className="size-4" aria-hidden />
      </button>
      <span className="min-w-[11rem] px-2 text-center text-sm tabular-nums text-ink">
        <b>{weekRange(data.from, data.to)}</b> <span className="text-ink-3">{t("к {range}", { range: weekRange(data.prevFrom, data.prevTo) })}</span>
      </span>
      <button
        type="button"
        className="grid size-9 place-items-center rounded-lg border border-line text-ink-2 hover:bg-muted disabled:opacity-40"
        disabled={!data.nextWeek}
        onClick={() => data.nextWeek && setWeek(data.nextWeek)}
        aria-label={t("Следующая неделя")}
      >
        <ChevronRight className="size-4" aria-hidden />
      </button>
    </div>
  );

  return (
    <Section title={t("Неделя к неделе по категориям")} hint={t("АКБ, объём, сумма и заказы — к прошлой неделе")} actions={nav}>
      {error && <p className="py-4 text-sm text-bad">{t(error)}</p>}
      {!data && !error && <div className="h-48 animate-pulse rounded-lg bg-muted" aria-busy="true" aria-label={t("Загрузка")} />}
      {data && (
        <>
          {data.partial && (
            <p className="mb-3 text-xs text-warn">
              {t("Неделя идёт: данные по {date}. Сравнение — с теми же днями прошлой недели ({range}). Заказы «у курьера» войдут после доставки — последние дни пока ниже.", {
                date: weekRange(data.to, data.to),
                range: weekRange(data.prevFrom, data.prevTo),
              })}
            </p>
          )}
          <div className="mb-3 flex gap-1 rounded-lg bg-muted p-1 md:hidden" role="tablist" aria-label={t("Показатель")}>
            {WEEK_METRICS.map((m) => (
              <button
                key={m.key}
                type="button"
                role="tab"
                aria-selected={metric === m.key}
                onClick={() => setMetric(m.key)}
                className={`min-h-9 flex-1 rounded-md px-1 text-xs font-medium ${metric === m.key ? "bg-surface text-ink shadow-sm" : "text-ink-2"}`}
              >
                {t(m.label)}
              </button>
            ))}
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-sm md:min-w-[60rem]">
              <thead>
                <tr className="text-xs text-ink-3">
                  <th rowSpan={2} className="py-2 pr-3 text-left align-bottom font-medium">
                    {t("Категория")}
                  </th>
                  {WEEK_METRICS.map((m) => (
                    <th key={m.key} colSpan={3} className={`border-l border-line px-3 pt-2 text-center font-semibold text-ink-2 ${shown(m.key, metric)}`}>
                      {t(m.label)}
                    </th>
                  ))}
                </tr>
                <tr className="border-b border-line text-xs text-ink-3">
                  {WEEK_METRICS.map((m) => (
                    <SubHeads key={m.key} t={t} className={shown(m.key, metric)} />
                  ))}
                </tr>
              </thead>
              <tbody>
                {data.rows.map((r) => (
                  <Row key={r.id} row={r} t={t} metric={metric} href={withQuery(`/sales/assortment/category/${encodeURIComponent(r.id)}`, query)} />
                ))}
                {data.rows.length === 0 && (
                  <tr>
                    <td colSpan={13} className="py-6 text-center text-ink-3">
                      {t("Категорий в настройках продаж нет")}
                    </td>
                  </tr>
                )}
              </tbody>
              {data.rows.length > 0 && (
                <tfoot>
                  <Row row={data.total} t={t} metric={metric} total />
                </tfoot>
              )}
            </table>
          </div>
          <Note>
            {t(
              "Неделя — с понедельника по воскресенье, даты продажи — как во «Вторичке» (заказы минус возвраты). АКБ — точки с покупкой категории (чистый вес больше нуля), заказы — разные заказы, возвраты заказами не считаются. В строке «Все категории» точка и заказ с несколькими категориями считаются один раз — это не сумма строк. Регионы-каналы («Урикзор», «Сети») и товары вне категорий не входят — как в карточках категорий.",
            )}
          </Note>
        </>
      )}
    </Section>
  );
}

/** Колонки показателя: на телефоне — только выбранного, с 768 px — всех. */
const shown = (key: WeekMetric, metric: WeekMetric) => (key === metric ? "" : "hidden md:table-cell");

function SubHeads({ t, className }: { t: T; className: string }) {
  return (
    <>
      <th className={`border-l border-line px-2 pb-2 text-right font-medium md:px-3 ${className}`}>{t("Неделя")}</th>
      <th className={`px-2 pb-2 text-right font-medium md:px-3 ${className}`}>{t("Прошлая")}</th>
      <th className={`px-2 pb-2 text-right font-medium md:px-3 ${className}`}>±</th>
    </>
  );
}

function Row({ row, t, metric, href, total = false }: { row: CategoryWeekRow; t: T; metric: WeekMetric; href?: string; total?: boolean }) {
  return (
    <tr className={total ? "border-t-2 border-line font-semibold" : "border-b border-line last:border-0 hover:bg-muted/40"}>
      <td className="py-2 pr-3">
        {href ? (
          <Link href={href} className="font-medium text-ink hover:text-accent-strong hover:underline">
            {row.name}
          </Link>
        ) : (
          <span className="text-ink">{t(row.name)}</span>
        )}
      </td>
      {WEEK_METRICS.map((m) => {
        const now = row.week[m.key];
        const before = row.previous[m.key];
        return (
          <Cells
            key={m.key}
            now={value(m.key, now, t)}
            before={value(m.key, before, t)}
            change={weekChange(now, before)}
            grew={before <= 0 && now > 0}
            t={t}
            className={shown(m.key, metric)}
          />
        );
      })}
    </tr>
  );
}

function Cells({ now, before, change, grew, t, className }: { now: string; before: string; change: number | null; grew: boolean; t: T; className: string }) {
  return (
    <>
      <td className={`border-l border-line px-2 py-2 text-right tabular-nums text-ink md:px-3 ${className}`}>{now}</td>
      <td className={`px-2 py-2 text-right tabular-nums text-ink-3 md:px-3 ${className}`}>{before}</td>
      <td className={`px-2 py-2 text-right md:px-3 ${className}`}>
        {grew ? <span className="whitespace-nowrap rounded-full bg-ok-soft px-2 py-0.5 text-xs font-semibold text-ok">{t("было 0")}</span> : <DeltaPill value={change} />}
      </td>
    </>
  );
}
