"use client";

import Link from "next/link";
import { useState } from "react";
import { AlertTriangle, Settings2 } from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity } from "@/lib/procurement";
import { dayRu } from "@/lib/production";
import type { WasteDirectory } from "@/lib/production-waste";
import { card, secondary } from "../ProdKit";
import { WasteNorms } from "./WasteNorms";

/**
 * «Отходы»: цеха вкладками; категории цеха с нормативом, единицей и ответственным (только просмотр — меняют в «Настройки → Отделы →
 * Производство → Цехи»); история изменений нормативов; журнал факта смен за период с превышениями и объяснениями.
 */
export function WasteView({ data, exceeded, department }: { data: WasteDirectory; exceeded: boolean; department: string | null }) {
  const t = useT();
  const [dep, setDep] = useState(() => (data.workshops.some((w) => w.departmentId === department) ? department : (data.workshops[0]?.departmentId ?? null)));
  const shop = data.workshops.find((w) => w.departmentId === dep) ?? null;
  if (!shop)
    return (
      <p className={`${card} text-sm text-ink-2`}>
        {t("Цехов пока нет — начальник производства заводит их в «Настройки → Отделы → Производство → Цехи».")}
      </p>
    );
  const journal = data.journal.filter((j) => j.departmentId === shop.departmentId);
  const link = (patch: Record<string, string | null>) => {
    const p = new URLSearchParams();
    const next = { dep: shop.departmentId, exceeded: exceeded ? "1" : null, from: data.from, to: data.to, ...patch };
    for (const [k, v] of Object.entries(next)) if (v) p.set(k, v);
    return `/production/waste?${p.toString()}`;
  };
  return (
    <div className="space-y-4">
      {data.workshops.length > 1 && (
        <div className="flex flex-wrap gap-2" role="tablist" aria-label={t("Цеха")}>
          {data.workshops.map((w) => (
            <button key={w.departmentId} type="button" role="tab" aria-selected={w.departmentId === dep} onClick={() => setDep(w.departmentId)}
              className={`inline-flex h-9 items-center gap-2 rounded-lg border px-3 text-sm font-medium ${w.departmentId === dep ? "border-accent bg-accent/10 text-ink" : "border-line text-ink-2 hover:text-ink"}`}>
              {w.name} <span className="tabular-nums text-ink-3">· {w.categories.filter((c) => c.isActive).length}</span>
            </button>
          ))}
        </div>
      )}

      <WasteNorms
        shop={shop}
        data={data}
        edit={false}
        action={
          data.canEdit ? (
            <Link href={`/settings/departments/production?workshop=${shop.departmentId}`} className={secondary}>
              <Settings2 className="size-4" aria-hidden /> {t("Изменить в настройках")}
            </Link>
          ) : null
        }
      />

      <section className={card} aria-labelledby="waste-journal">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h2 id="waste-journal" className="text-base font-semibold text-ink">
            {t("Факт смен: {from} — {to}", { from: dayRu(data.from), to: dayRu(data.to) })} <span className="font-normal tabular-nums text-ink-3">· {journal.length}</span>
          </h2>
          <Link href={link({ exceeded: exceeded ? null : "1" })} className={secondary} aria-pressed={exceeded}>
            <AlertTriangle className="size-4" aria-hidden /> {exceeded ? t("Все записи") : t("Только превышения")}
          </Link>
        </div>
        {journal.length === 0 ? (
          <p className="text-sm text-ink-2">{exceeded ? t("Превышений за период нет.") : t("За период закрытых смен с отходами нет.")}</p>
        ) : (
          <div className="-mx-4 overflow-x-auto px-4 sm:mx-0 sm:px-0">
            <table className="w-full min-w-[720px] text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  <th className="py-2 pr-3 font-medium">{t("Смена")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Категория")}</th>
                  <th className="py-2 pr-3 text-right font-medium">{t("Факт")}</th>
                  <th className="py-2 pr-3 text-right font-medium">{t("Норма")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Объяснение")}</th>
                  <th className="py-2 font-medium">{t("Ответственный")}</th>
                </tr>
              </thead>
              <tbody>
                {journal.map((j) => (
                  <tr key={`${j.shiftId}-${j.category}`} className={`border-b border-line align-top ${j.exceeded ? "bg-bad-soft" : ""}`}>
                    <td className="py-2 pr-3">
                      <Link href={`/production/shifts/${j.shiftId}#waste`} className="font-medium text-accent hover:underline">
                        {j.shiftNumber}
                      </Link>
                      <span className="block text-xs text-ink-3">
                        {dayRu(j.shiftDate)} · {t("смена {n}", { n: j.shiftNo })} · {j.product}
                      </span>
                    </td>
                    <td className="py-2 pr-3 text-ink">{j.category}</td>
                    <td className={`py-2 pr-3 text-right tabular-nums ${j.exceeded ? "font-semibold text-bad" : "text-ink"}`}>
                      {quantity(j.quantity)} {t(j.unit)}
                    </td>
                    <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{j.allowedQty === null ? "—" : `${quantity(j.allowedQty)} ${t(j.unit)}`}</td>
                    <td className="py-2 pr-3 text-ink-2">{j.reason ?? "—"}</td>
                    <td className="py-2 text-ink-2">{j.responsibleName ?? "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
