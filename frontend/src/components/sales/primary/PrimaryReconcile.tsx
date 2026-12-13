"use client";

import Link from "next/link";
import { Fragment, useState } from "react";
import { useT } from "@/i18n/client";
import { Alert, Note, Section } from "../bits";
import { CopyButton } from "../DataTable";
import { date, dateTime, money, monthGenitive, monthName, num } from "@/lib/sales/format";
import { daysText, quiet, reconcileTable, type ReconcileLabels, type ReconcileView } from "@/lib/sales-reconcile";

const thBase = "px-2.5 py-2 text-[11px] font-semibold uppercase tracking-wide text-ink-3 whitespace-nowrap";
const th = `${thBase} text-right`;
const td = "px-2.5 py-2 text-right tabular-nums whitespace-nowrap";
const dot = <span className="text-ink-3">·</span>;

/** Разница: в допуске — «·», иначе красным, «+» — в Linko больше. */
function Diff({ value, tolerance, format }: { value: number; tolerance: number; format: (v: number) => string }) {
  if (quiet(value, tolerance)) return dot;
  return <span className="font-semibold text-bad">{`${value > 0 ? "+" : ""}${format(value)}`}</span>;
}

/**
 * «Сверка с Linko» за месяц — как в «Полевом контроле»: перемещения Linko «Завод → склад региона» против таблицы ГП по регионам. Регион не
 * сошёлся по весу — строка красная; «в пути» — оранжевым; клик по региону — разбор по товарам. Копировать и Excel — сводка и раскрытые разборы.
 * withMonth — месяц в заголовке (страница «Первичка» бывает за квартал и год, сверка — всегда за месяц).
 */
export function PrimaryReconcile({ data, withMonth = false }: { data: ReconcileView; withMonth?: boolean }) {
  const t = useT();
  const [open, setOpen] = useState<Set<string>>(() => new Set());
  const month = monthName(data.month, t).toLowerCase();
  const title = withMonth ? `${t("Сверка с Linko")} · ${month} ${data.year}` : t("Сверка с Linko");
  const settings = (
    <Link href="/settings/data-sources" className="font-semibold text-accent-strong hover:underline">
      {t("Источники данных")}
    </Link>
  );

  if (data.status !== "ready") {
    return (
      <Section title={title} hint={t("перемещения Завод → склад региона против таблицы ГП")}>
        <Alert tone="info" className="mt-0">
          {data.status === "no-sheet"
            ? t("Таблица отгрузок ГП не подключена. Привяжите лист «Сотув маълумотлар Базаси» к полю «Отгрузки дилерам (ГП)» в разделе")
            : t("В привязке «Отгрузки дилерам (ГП)» нет веса. Выберите столбцы «Вес всего» и «Артикул/Товар» и синхронизируйте в разделе")}{" "}
          {settings}.
        </Alert>
      </Section>
    );
  }

  const kgText = (v: number) => num(v, 0);
  const kgFine = (v: number) => num(v, 1);
  const sum = (v: number) => money(v, t);
  const toggle = (region: string) =>
    setOpen((prev) => {
      const next = new Set(prev);
      if (next.has(region)) next.delete(region);
      else next.add(region);
      return next;
    });
  const labels: ReconcileLabels = {
    region: t("Регион"),
    linkoKg: t("Linko, кг"),
    sheetKg: t("Первичка, кг"),
    matched: t("Совпало"),
    diffKg: t("Разница, кг"),
    inTransit: t("В пути (Linko), кг"),
    linkoSum: t("Linko, сум"),
    sheetSum: t("Первичка, сум"),
    diffSum: t("Разница, сум"),
    returns: t("Возвраты L / П, кг"),
    yes: t("да"),
    no: t("нет"),
    total: t("Итого"),
    product: t("Товар"),
    linkoDays: t("Дни Linko"),
    sheetDays: t("Дни первички"),
    returnMark: t("в"),
    detail: (region) => t("{region}: товары с расхождением («в» — возврат)", { region }),
  };
  const copy = () => reconcileTable(data, open, labels).map((r) => r.join("\t")).join("\n");
  const tot = data.total;
  const pill = (ok: boolean) => (
    <span
      className={`inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-[11px] font-semibold ${ok ? "border-ok/40 bg-ok-soft text-ok" : "border-bad/30 bg-bad-soft text-bad"}`}
    >
      <span className={`size-1.5 rounded-full ${ok ? "bg-ok" : "bg-bad"}`} aria-hidden />
      {ok ? labels.yes : labels.no}
    </span>
  );
  const returns = (l: number, g: number, always = false) => (l || g || always ? `${kgText(l)} / ${kgText(g)}` : dot);

  return (
    <Section
      title={title}
      hint={t("перемещения Завод → склад региона против первички · совпало по весу {ok} из {n} · клик по региону — разбор по товарам", {
        ok: tot.matched,
        n: tot.regions,
      })}
      actions={data.rows.length > 0 ? <CopyButton onCopy={copy} excel={`${t("Сверка с Linko")} · ${month} ${data.year}`} /> : undefined}
    >
      {data.rows.length === 0 ? (
        <p className="text-sm text-ink-3">{t("За {month} нет ни перемещений Linko, ни строк таблицы ГП.", { month })}</p>
      ) : (
        <div className="-mx-4 overflow-x-auto px-4 sm:-mx-5 sm:px-5">
          <table className="w-full min-w-max border-collapse text-xs">
            <thead>
              <tr className="border-b border-line">
                <th className={`${thBase} sticky left-0 z-10 bg-surface-solid text-left`}>{labels.region}</th>
                <th className={th}>{labels.linkoKg}</th>
                <th className={th}>{labels.sheetKg}</th>
                <th className={`${thBase} text-center`}>{labels.matched}</th>
                <th className={th}>{labels.diffKg}</th>
                <th className={th}>{labels.inTransit}</th>
                <th className={th}>{labels.linkoSum}</th>
                <th className={th}>{labels.sheetSum}</th>
                <th className={th}>{labels.diffSum}</th>
                <th className={th}>{labels.returns}</th>
              </tr>
            </thead>
            <tbody>
              {data.rows.map((r) => {
                const isOpen = open.has(r.region);
                return (
                  <Fragment key={r.region}>
                    <tr
                      onClick={() => toggle(r.region)}
                      className={`group cursor-pointer border-b border-line ${r.matched ? "hover:bg-muted" : "bg-bad-soft"}`}
                    >
                      <td className={`sticky left-0 z-10 px-2.5 py-2 text-left ${r.matched ? "bg-surface-solid group-hover:bg-muted" : "bg-bad-soft"}`}>
                        <button type="button" aria-expanded={isOpen} className="inline-flex items-center gap-1 font-medium text-ink">
                          <span className="inline-block w-3 text-ink-3" aria-hidden>
                            {r.items.length > 0 ? (isOpen ? "▾" : "▸") : ""}
                          </span>
                          {r.region}
                        </button>
                      </td>
                      <td className={td}>{kgText(r.linkoKg)}</td>
                      <td className={td}>{kgText(r.sheetKg)}</td>
                      <td className="px-2.5 py-2 text-center">{pill(r.matched)}</td>
                      <td className={td}>
                        <Diff value={r.diffKg} tolerance={data.kgTolerance} format={kgText} />
                      </td>
                      <td className={td}>{r.inTransitKg ? <span className="font-semibold text-warn">{kgText(r.inTransitKg)}</span> : dot}</td>
                      <td className={td}>{sum(r.linkoSum)}</td>
                      <td className={td}>{sum(r.sheetSum)}</td>
                      <td className={td}>
                        <Diff value={r.diffSum} tolerance={data.sumTolerance} format={sum} />
                      </td>
                      <td className={td}>{returns(r.linkoReturnKg, r.sheetReturnKg)}</td>
                    </tr>
                    {isOpen && (
                      <tr className="border-b border-line">
                        <td colSpan={10} className="px-2.5 pb-3 pt-1">
                          <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-ink-3">{labels.detail(r.region)}</div>
                          {r.items.length === 0 ? (
                            <p className="text-xs text-ink-3">{t("Расхождений по товарам нет.")}</p>
                          ) : (
                            <table className="w-full min-w-max border-collapse text-xs">
                              <thead>
                                <tr className="border-b border-line">
                                  <th className={`${thBase} text-left`}>{labels.product}</th>
                                  <th className={th}>{labels.linkoKg}</th>
                                  <th className={th}>{labels.sheetKg}</th>
                                  <th className={th}>{labels.diffKg}</th>
                                  <th className={th}>{labels.linkoSum}</th>
                                  <th className={th}>{labels.sheetSum}</th>
                                  <th className={th}>{labels.diffSum}</th>
                                  <th className={th}>{labels.linkoDays}</th>
                                  <th className={th}>{labels.sheetDays}</th>
                                </tr>
                              </thead>
                              <tbody>
                                {r.items.map((x) => (
                                  <tr key={`${x.code ?? ""}|${x.name}`} className="border-b border-line last:border-0">
                                    <td className="max-w-[28rem] px-2.5 py-1.5 text-left">
                                      <span className="font-medium text-ink">{x.code ? `${x.code} ` : ""}</span>
                                      <span className="text-ink-2">{x.name}</span>
                                      {x.sheetName && x.sheetName !== x.name && <span className="block text-[11px] text-ink-3">{t("в таблице: {name}", { name: x.sheetName })}</span>}
                                    </td>
                                    <td className={td}>{kgFine(x.linkoKg)}</td>
                                    <td className={td}>{kgFine(x.sheetKg)}</td>
                                    <td className={td}>
                                      <Diff value={x.diffKg} tolerance={data.kgTolerance} format={kgFine} />
                                    </td>
                                    <td className={td}>{sum(x.linkoSum)}</td>
                                    <td className={td}>{sum(x.sheetSum)}</td>
                                    <td className={td}>
                                      <Diff value={x.diffSum} tolerance={data.sumTolerance} format={sum} />
                                    </td>
                                    <td className={td}>{daysText(x.linkoDays, labels.returnMark)}</td>
                                    <td className={td}>{daysText(x.sheetDays, labels.returnMark)}</td>
                                  </tr>
                                ))}
                              </tbody>
                            </table>
                          )}
                        </td>
                      </tr>
                    )}
                  </Fragment>
                );
              })}
            </tbody>
            <tfoot>
              <tr className="bg-muted font-semibold text-ink">
                <td className="sticky left-0 z-10 bg-muted px-2.5 py-2.5 text-left">{labels.total}</td>
                <td className={td}>{kgText(tot.linkoKg)}</td>
                <td className={td}>{kgText(tot.sheetKg)}</td>
                <td className="px-2.5 py-2.5 text-center tabular-nums">
                  {tot.matched} / {tot.regions}
                </td>
                <td className={td}>
                  <Diff value={tot.diffKg} tolerance={data.kgTolerance} format={kgText} />
                </td>
                <td className={td}>{tot.inTransitKg ? <span className="text-warn">{kgText(tot.inTransitKg)}</span> : dot}</td>
                <td className={td}>{sum(tot.linkoSum)}</td>
                <td className={td}>{sum(tot.sheetSum)}</td>
                <td className={td}>
                  <Diff value={tot.diffSum} tolerance={data.sumTolerance} format={sum} />
                </td>
                <td className={td}>{returns(tot.linkoReturnKg, tot.sheetReturnKg, true)}</td>
              </tr>
            </tfoot>
          </table>
        </div>
      )}
      <Note>
        {t(
          "Linko — перемещения со склада «Завод» на склад региона, статус «принят», месяц по дате доставки; возврат — перемещение склада региона на «Завод». Первичка — таблица ГП («Сотув маълумотлар Базаси»), сумма по цене дилера; дилер сводится к региону по «Дилеру региона» и его другим именам в «Настройках продаж». Совпало — по весу, разница меньше 0,5 кг; суммы на «да / нет» не влияют.",
        )}{" "}
        {t("Linko получен {linko}; таблица ГП — по {sheet}.", {
          linko: data.linkoSyncedAt ? dateTime(data.linkoSyncedAt) : "—",
          sheet: data.sheetThrough ? date(data.sheetThrough) : t("строк за {month} нет", { month: monthGenitive(data.month, t) }),
        })}
      </Note>
      {data.notRegions.length > 0 && (
        <Note>
          {t("В первичке, но не регионы (в сверку не входят):")} {data.notRegions.map((o) => `${o.name} ${kgText(o.kg)}`).join(", ")}.{" "}
          {t("Если это дилер региона — добавьте имя в «Настройках продаж → Регионы».")}
        </Note>
      )}
      {tot.inTransitKg !== 0 && (
        <Note>
          {t(
            "«В пути» — перемещения с завода, ещё не принятые в Linko (статус «отдан» или «подтверждён»), всего {kg} кг: в первичке они уже есть, поэтому регион расходится до приёмки.",
            { kg: kgText(tot.inTransitKg) },
          )}
        </Note>
      )}
    </Section>
  );
}
