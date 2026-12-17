"use client";

import Link from "next/link";
import { AlertTriangle, Droplets } from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity } from "@/lib/procurement";
import { dayRu } from "@/lib/production";
import { evaporationRange, signedPoints, type EvaporationList } from "@/lib/production-evaporation";

/**
 * «Испарение ждёт подтверждения» на странице смен — начальнику производства и уполномоченному технологу: смена, цех, продукт, этап, факт и
 * норматив, отклонение (вне допуска — красным), причина. Строка открывает смену на блоке испарения.
 */
export function EvaporationQueue({ data }: { data: EvaporationList }) {
  const t = useT();
  if (!data.confirms || data.items.length === 0) return null;
  return (
    <section className="rounded-2xl border border-warn/40 bg-surface p-4" aria-labelledby="ev-queue">
      <h2 id="ev-queue" className="mb-2 flex items-center gap-2 text-base font-semibold text-ink">
        <Droplets className="size-4 text-ink-3" aria-hidden /> {t("Испарение ждёт подтверждения")}
        <span className="text-sm font-normal tabular-nums text-ink-3">· {data.pending}</span>
      </h2>
      <ul className="divide-y divide-line">
        {data.items.map((r) => {
          const range = evaporationRange(r.minPercent, r.maxPercent);
          return (
            <li key={r.id}>
              <Link href={`/production/shifts/${r.shiftId}#evaporation`} className="flex flex-wrap items-center justify-between gap-2 py-2.5 hover:bg-muted/50">
                <span className="min-w-0">
                  <span className="block truncate text-sm font-medium text-ink">
                    {r.product} · {r.stageName}
                  </span>
                  <span className="block text-xs text-ink-3">
                    {r.shiftNumber} · {dayRu(r.shiftDate)} · {t("смена {n}", { n: r.shiftNo })} · {r.departmentName}
                    {r.responsibleName && ` · ${r.responsibleName}`}
                  </span>
                  {r.reason && <span className="block text-xs text-ink-2">{t("Причина: {text}", { text: r.reason })}</span>}
                </span>
                <span className={`text-right text-sm tabular-nums ${r.outOfRange ? "font-semibold text-bad" : "text-ink"}`}>
                  {quantity(r.actualPercent)} % · {t("норма {n} %", { n: quantity(r.normPercent) })}
                  <span className="block text-xs font-normal text-ink-3">
                    {signedPoints(r.deviationPercent)} {t("п.п.")}
                    {range && ` · ${t(range.text, range.vars)}`}
                    {r.outOfRange && (
                      <span className="ml-1 inline-flex items-center gap-1 text-bad">
                        <AlertTriangle className="size-3" aria-hidden /> {t("вне допуска")}
                      </span>
                    )}
                  </span>
                </span>
              </Link>
            </li>
          );
        })}
      </ul>
    </section>
  );
}
