"use client";

import { AlertTriangle, Trash2 } from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity } from "@/lib/procurement";
import { liveWaste, wasteNormText, type ShiftWaste, type WasteEntry } from "@/lib/production-waste";

const big = "h-11 w-full rounded-lg border border-line bg-surface px-3 text-base text-ink placeholder:text-ink-3 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20 disabled:opacity-70";
const mini = "mb-1 block text-xs font-medium text-ink-2";

/**
 * «Отходы» в смене (этап 8): категории цеха с нормативом, факт смены, допустимое по текущему выпуску, превышение с объяснением. Поля
 * выключает fieldset формы, когда смену не правят. У цеха без категорий блока нет — вводится общий вес отходов.
 */
export function ShiftWasteBlock({ view, entry, goodOutput, draft, onChange }: {
  view: ShiftWaste;
  entry: WasteEntry;
  goodOutput: number | null;
  draft: boolean;
  onChange: (categoryId: string, patch: Partial<{ qty: string; reason: string }>) => void;
}) {
  const t = useT();
  const rows = liveWaste(view, entry, goodOutput, draft);
  return (
    <section className="rounded-2xl border border-line bg-surface p-4" aria-labelledby="sh-waste" id="waste">
      <h2 id="sh-waste" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
        <Trash2 className="size-4 text-ink-3" aria-hidden /> {t("Отходы")}
      </h2>
      <p className="mb-3 text-xs text-ink-3">{t("Нормативы — свои у цеха. Ноль — если отходов не было; выше нормы — объясните причину.")}</p>
      <ul className="space-y-3">
        {rows.map((r) => {
          const norm = wasteNormText(r.basis, r.norm, t(r.unit));
          const over = r.exceeded && r.quantity !== null && r.allowedQty !== null ? r.quantity - r.allowedQty : null;
          return (
            <li key={r.categoryId} className={`rounded-xl border p-3 ${r.exceeded ? "border-bad/40 bg-bad-soft" : "border-line"}`}>
              <div className="grid gap-3 sm:grid-cols-[minmax(0,1fr)_12rem] sm:items-end">
                <div className="min-w-0">
                  <p className="text-sm font-medium text-ink">{r.name}</p>
                  <p className="text-xs text-ink-3">
                    {t("норматив {norm}", { norm: t(norm.text, norm.vars) })}
                    {r.allowedQty !== null
                      ? ` · ${t("допустимо {q} {unit}", { q: quantity(r.allowedQty), unit: t(r.unit) })}`
                      : r.basis === "Percent"
                        ? ` · ${goodOutput === null && draft ? t("внесите годный выход") : t("в процентах не сравнить: выпуск в {unit}", { unit: t(view.outputUnit) })}`
                        : ""}
                    {r.responsibleName && ` · ${t("ответственный: {name}", { name: r.responsibleName })}`}
                  </p>
                </div>
                <label className="block">
                  <span className={mini}>{t("Факт, {unit}", { unit: t(r.unit) })}</span>
                  <input value={entry[r.categoryId]?.qty ?? ""} onChange={(e) => onChange(r.categoryId, { qty: e.target.value })} inputMode="decimal" placeholder="0"
                    className={`${big} text-right tabular-nums`} />
                </label>
              </div>
              {over !== null && (
                <p className="mt-2 inline-flex items-center gap-1 text-sm font-medium text-bad">
                  <AlertTriangle className="size-4" aria-hidden /> {t("Выше нормы на {q} {unit}", { q: quantity(over), unit: t(r.unit) })}
                </p>
              )}
              {(r.exceeded || entry[r.categoryId]?.reason) && (
                <label className="mt-2 block">
                  <span className={mini}>{r.exceeded ? t("Объяснение превышения") : t("Причина")}</span>
                  <input value={entry[r.categoryId]?.reason ?? ""} onChange={(e) => onChange(r.categoryId, { reason: e.target.value })} maxLength={1000}
                    placeholder={t("Например: новая форма, перекос листа")} className={big} />
                </label>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
