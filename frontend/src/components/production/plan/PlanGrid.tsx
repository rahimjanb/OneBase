"use client";

import { AlertTriangle, Lock } from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity } from "@/lib/procurement";
import { productionOrderStatusLabel } from "@/lib/production";
import { dayMonth, weekdayIndex, weekdayShort, type PlanDay, type PlanLine, type PlanView } from "@/lib/production-plan";
import { qty } from "./plan-kit";

/** Ячейка, которую открыли: строка недели или дополнительное задание, дата. */
export type CellTarget = { line: PlanLine | null; extra: PlanDay | null; date: string };

/**
 * Недельный календарь цеха: строки — продукты недельного плана, столбцы — дни недели (сегодня выделен, выходные цеха приглушены),
 * в конце — план недели и разложено по дням с расхождением. Ниже — дополнительные задания. В ячейке — объём дня, деление по сменам,
 * задание на выпуск и его факт; замок — задание уже исполняется. Клик по ячейке — день (правка, перенос, смены, задание, предложение).
 */
export function PlanGrid({ plan, onCell }: { plan: PlanView; onCell: ((target: CellTarget) => void) | null }) {
  const t = useT();
  const workDay = (date: string) => plan.workDays.includes(weekdayIndex(date) + 1);
  const head = (date: string) =>
    date === plan.today ? "bg-accent-soft text-accent-strong" : workDay(date) ? "text-ink-2" : "text-ink-3";
  const column = (date: string) => (date === plan.today ? "bg-accent-soft/40" : workDay(date) ? "" : "bg-muted/40");

  if (plan.lines.length === 0 && plan.extras.length === 0) {
    return (
      <p className="rounded-2xl border border-dashed border-line bg-surface px-4 py-8 text-center text-sm text-ink-3">
        {plan.can.edit ? t("В плане пока нет продуктов — добавьте их кнопкой «Продукты плана».") : t("В плане пока нет продуктов.")}
      </p>
    );
  }

  return (
    <div className="overflow-x-auto rounded-2xl border border-line bg-surface">
      <table className="w-full min-w-[980px] border-collapse text-sm">
        <thead>
          <tr className="border-b border-line text-left text-xs">
            <th scope="col" className="sticky left-0 z-10 w-64 bg-surface px-3 py-2 font-medium text-ink-3">
              {t("Продукт")}
            </th>
            {plan.days.map((date) => (
              <th key={date} scope="col" className={`px-2 py-2 text-center font-medium ${head(date)}`}>
                <span className="block">{t(weekdayShort[weekdayIndex(date)])}</span>
                <span className="block tabular-nums">{dayMonth(date)}</span>
                {!workDay(date) && <span className="block font-normal">{t("выходной")}</span>}
              </th>
            ))}
            <th scope="col" className="px-3 py-2 text-right font-medium text-ink-3">
              {t("Неделя")}
            </th>
            <th scope="col" className="px-3 py-2 text-right font-medium text-ink-3">
              {t("По дням")}
            </th>
          </tr>
        </thead>
        <tbody>
          {plan.lines.map((line) => (
            <tr key={line.id} className="border-b border-line align-top last:border-0">
              <th scope="row" className="sticky left-0 z-10 w-64 bg-surface px-3 py-2 text-left font-normal">
                <span className="block font-medium text-ink">{line.productName}</span>
                <span className="block text-xs text-ink-3">
                  {line.recipeCode} · {t("версия {n}", { n: line.recipeVersion })}
                  {line.responsibleName && ` · ${line.responsibleName}`}
                </span>
                {line.change === "added" && <span className="mt-1 inline-flex rounded bg-accent-soft px-1.5 text-xs font-medium text-accent-strong">{t("новый в версии")}</span>}
                {line.change === "changed" && line.previousQuantity !== null && (
                  <span className="mt-1 inline-flex rounded bg-warn-soft px-1.5 text-xs font-medium text-warn">{t("было {q}", { q: qty(line.previousQuantity, line.unit) })}</span>
                )}
                {line.comment && <span className="mt-1 block text-xs text-ink-2">{line.comment}</span>}
              </th>
              {plan.days.map((date) => {
                const day = line.days.find((d) => d.date === date) ?? null;
                return (
                  <td key={date} className={`px-1 py-1 ${column(date)}`}>
                    <Cell day={day} unit={line.unit} onOpen={onCell ? () => onCell({ line, extra: null, date }) : null} />
                  </td>
                );
              })}
              <td className="px-3 py-2 text-right tabular-nums text-ink">{qty(line.quantity, line.unit)}</td>
              <td className="px-3 py-2 text-right tabular-nums">
                <span className="text-ink">{qty(line.daysTotal, line.unit)}</span>
                {Math.abs(line.gap) > 0.0005 && (
                  <span className="mt-0.5 flex items-center justify-end gap-1 text-xs font-medium text-warn">
                    <AlertTriangle className="size-3" aria-hidden />
                    {line.gap > 0 ? t("больше на {q}", { q: quantity(line.gap) }) : t("не хватает {q}", { q: quantity(-line.gap) })}
                  </span>
                )}
                {line.fact > 0 && <span className="mt-0.5 block text-xs text-ink-3">{t("факт {q}", { q: quantity(line.fact) })}</span>}
              </td>
            </tr>
          ))}
          {plan.extras.length > 0 && (
            <tr className="border-b border-line bg-muted/50">
              <th scope="colgroup" colSpan={plan.days.length + 3} className="sticky left-0 px-3 py-1.5 text-left text-xs font-medium text-ink-3">
                {t("Дополнительные задания — сверх недельного плана")}
              </th>
            </tr>
          )}
          {plan.extras.map((extra) => (
            <tr key={extra.id} className="border-b border-line align-top last:border-0">
              <th scope="row" className="sticky left-0 z-10 w-64 bg-surface px-3 py-2 text-left font-normal">
                <span className="block font-medium text-ink">{extra.productName}</span>
                <span className="block text-xs text-ink-3">
                  {extra.recipeCode} · {t("дополнительное")}
                </span>
                {extra.comment && <span className="mt-1 block text-xs text-ink-2">{extra.comment}</span>}
              </th>
              {plan.days.map((date) => (
                <td key={date} className={`px-1 py-1 ${column(date)}`}>
                  {date === extra.date ? <Cell day={extra} unit={extra.unit} onOpen={onCell ? () => onCell({ line: null, extra, date }) : null} /> : null}
                </td>
              ))}
              <td className="px-3 py-2 text-right text-ink-3">—</td>
              <td className="px-3 py-2 text-right tabular-nums text-ink">{qty(extra.quantity, extra.unit)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function Cell({ day, unit, onOpen }: { day: PlanDay | null; unit: string | null; onOpen: (() => void) | null }) {
  const t = useT();
  const body = day ? (
    <>
      <span className="flex items-center justify-center gap-1 font-medium tabular-nums text-ink">
        {day.locked && <Lock className="size-3 text-ink-3" aria-label={t("задание исполняется")} />}
        {quantity(day.quantity)}
      </span>
      {day.shifts.length > 0 && (
        <span className={`block text-xs tabular-nums ${Math.abs(day.shiftsTotal - day.quantity) > 0.0005 ? "text-warn" : "text-ink-3"}`}>
          {day.shifts.map((s) => t("{n} см.: {q}", { n: s.shiftNo, q: quantity(s.quantity) })).join(" · ")}
        </span>
      )}
      {day.order && (
        <span className="mt-0.5 block text-xs leading-tight">
          <span className="block whitespace-nowrap text-accent-strong">{day.order.number}</span>
          <span className="block text-ink-3">
            {t(productionOrderStatusLabel[day.order.status])}
            {day.order.fact !== null && ` · ${t("факт {q}", { q: quantity(day.order.fact) })}`}
          </span>
        </span>
      )}
    </>
  ) : (
    <span className="block text-center text-ink-3">—</span>
  );
  const label = day ? `${quantity(day.quantity)}${unit ? ` ${unit}` : ""}` : t("пусто");
  if (!onOpen) return <div className="rounded-lg px-1.5 py-1.5 text-center">{body}</div>;
  return (
    <button type="button" onClick={onOpen} aria-label={label} className="block w-full rounded-lg px-1.5 py-1.5 text-center hover:bg-muted focus:outline-none focus-visible:ring-2 focus-visible:ring-accent/30">
      {body}
    </button>
  );
}
