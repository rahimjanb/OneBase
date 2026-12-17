"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { ArrowLeftRight, History, Loader2, Pencil, Plus } from "lucide-react";
import { CatalogPicker } from "@/components/requests/CatalogPicker";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { parseNumber, quantity, stampRu } from "@/lib/procurement";
import {
  alternativeProblem,
  alternativeUnits,
  warehouseFactor,
  type AlternativeProblem,
  type AlternativeUnitOption,
  type RecipeAlternative,
  type RecipeAlternativesView,
} from "@/lib/production-alternatives";
import { Label, card, field, primary, secondary } from "./ProdKit";

type FormState = {
  id: string | null;
  mainItemId: string;
  altItemId: string;
  altName: string;
  altSku: string | null;
  altUnit: string;
  units: AlternativeUnitOption[];
  factor: string;
  unitCode: string;
  maxPercent: string;
  maxQty: string;
  limits: string;
  conditions: string;
  isActive: boolean;
  version: number | null;
};

const text = (n: number | null) => (n === null ? "" : String(n).replace(".", ","));

const empty = (mainItemId: string): FormState => ({
  id: null,
  mainItemId,
  altItemId: "",
  altName: "",
  altSku: null,
  altUnit: "",
  units: [],
  factor: "1",
  unitCode: "",
  maxPercent: "100",
  maxQty: "",
  limits: "",
  conditions: "",
  isActive: true,
  version: null,
});

const fromItem = (a: RecipeAlternative): FormState => ({
  id: a.id,
  mainItemId: a.mainItemId,
  altItemId: a.altItemId,
  altName: a.altName,
  altSku: a.altSku,
  altUnit: a.altUnit,
  units: a.units,
  factor: text(a.factor),
  unitCode: a.unitCode,
  maxPercent: text(a.maxPercent),
  maxQty: text(a.maxQty),
  limits: a.limits ?? "",
  conditions: a.conditions ?? "",
  isActive: a.isActive,
  version: a.version,
});

const problemText: Record<AlternativeProblem, string> = {
  main: "Выберите основное сырьё из состава карты.",
  alt: "Выберите альтернативное сырьё из каталога склада.",
  same: "Альтернатива должна отличаться от основного сырья.",
  factor: "Коэффициент замены — больше нуля, не больше шести знаков после запятой.",
  percent: "Допустимая доля замены — больше нуля и не больше 100 %.",
  maxQty: "Лимит на задание — больше нуля или пусто (без лимита).",
};

/**
 * «Альтернативное сырьё» технологической карты: чем можно заменить основное сырьё — коэффициент, допустимое количество (доля потребности и
 * лимит на задание), единица, ограничения и условия применения. Действует для всех версий карты. Технолог добавляет, меняет и отключает
 * (удаления нет — история остаётся); остальные видят. Замена в задании — только после подтверждения технолога или начальника производства.
 */
export function RecipeAlternatives({ recipeId, data }: { recipeId: string; data: RecipeAlternativesView }) {
  const t = useT();
  const router = useRouter();
  const [form, setForm] = useState<FormState | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (patch: Partial<FormState>) => setForm((f) => (f ? { ...f, ...patch } : f));
  const mainOption = form ? data.mains.find((m) => m.itemId === form.mainItemId) : undefined;
  const mainItem = form ? data.items.find((a) => a.mainItemId === form.mainItemId) : undefined;
  const mainUnit = mainOption?.unitCode ?? mainItem?.mainUnit ?? "";
  const mainName = mainOption?.name ?? mainItem?.mainName ?? "";
  const unitFactor = form?.units.find((u) => u.code === (form.unitCode || form.altUnit))?.factor ?? 1;
  const factor = form ? parseNumber(form.factor) : null;
  const groups = data.items.reduce<{ mainItemId: string; mainName: string; mainSku: string; items: RecipeAlternative[] }[]>((acc, a) => {
    const g = acc.find((x) => x.mainItemId === a.mainItemId);
    if (g) g.items.push(a);
    else acc.push({ mainItemId: a.mainItemId, mainName: a.mainName, mainSku: a.mainSku, items: [a] });
    return acc;
  }, []);

  const save = async () => {
    if (!form) return;
    const maxPercent = parseNumber(form.maxPercent);
    const maxQty = form.maxQty.trim() ? parseNumber(form.maxQty) : null;
    const problem = alternativeProblem({ mainItemId: form.mainItemId, altItemId: form.altItemId, factor, maxPercent, maxQty, maxQtyText: form.maxQty });
    if (problem) return setError(t(problemText[problem]));
    setBusy(true);
    setError(null);
    try {
      const body = JSON.stringify({
        mainItemId: form.mainItemId,
        altItemId: form.altItemId,
        factor,
        unitCode: form.unitCode || form.altUnit,
        maxPercent,
        maxQty,
        limits: form.limits,
        conditions: form.conditions,
        isActive: form.isActive,
        version: form.version,
      });
      await bff(form.id ? `production/recipes/${recipeId}/alternatives/${form.id}` : `production/recipes/${recipeId}/alternatives`, {
        method: form.id ? "PUT" : "POST",
        body,
      });
      setForm(null);
      router.refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className={card} aria-labelledby="rc-alt" id="alternatives">
      <div className="mb-1 flex flex-wrap items-center justify-between gap-2">
        <h2 id="rc-alt" className="flex items-center gap-2 text-base font-semibold text-ink">
          <ArrowLeftRight className="size-4 text-ink-3" aria-hidden /> {t("Альтернативное сырьё")}
          {data.items.length > 0 && <span className="font-normal text-ink-3">· {data.items.length}</span>}
        </h2>
        {data.canEdit && !form && data.mains.length > 0 && (
          <button type="button" onClick={() => (setError(null), setForm(empty(data.mains[0].itemId)))} className={secondary}>
            <Plus className="size-4" aria-hidden /> {t("Добавить альтернативу")}
          </button>
        )}
      </div>
      <p className="mb-3 text-xs text-ink-3">
        {t("Чем можно заменить основное сырьё при нехватке — для всех версий карты. В задании замена делается только после подтверждения технолога или начальника производства.")}
      </p>

      {form && (
        <div className="mb-4 space-y-3 rounded-xl border border-line bg-muted/40 p-3">
          <div className="grid gap-3 sm:grid-cols-2">
            <label className="block">
              <Label>{t("Основное сырьё")}</Label>
              <select value={form.mainItemId} disabled={!!form.id} onChange={(e) => set({ mainItemId: e.target.value })} className={field}>
                {form.id && !mainOption && <option value={form.mainItemId}>{mainName}</option>}
                {data.mains.map((m) => (
                  <option key={m.itemId} value={m.itemId}>
                    {m.name} · {m.unitCode}
                  </option>
                ))}
              </select>
            </label>
            <div>
              {form.id ? (
                <>
                  <Label>{t("Альтернативное сырьё")}</Label>
                  <p className="flex h-10 items-center rounded-lg border border-line bg-surface px-3 text-sm text-ink-2">
                    {form.altName} <span className="ml-1 tabular-nums text-ink-3">{form.altSku}</span>
                  </p>
                </>
              ) : (
                <CatalogPicker
                  name={form.altName}
                  sku={form.altSku}
                  linked={!!form.altItemId}
                  label={t("Альтернативное сырьё")}
                  accept={(o) => o.id !== form.mainItemId}
                  onPick={(o) => {
                    const units = alternativeUnits(o.unitCode, o.units ?? []);
                    set({ altItemId: o.id, altName: o.name, altSku: o.sku, altUnit: o.unitCode, units, unitCode: o.unitCode });
                  }}
                  onUnlink={() => set({ altItemId: "", altName: "", altSku: null, altUnit: "", units: [], unitCode: "" })}
                />
              )}
            </div>
          </div>
          <div className="grid gap-3 sm:grid-cols-4">
            <label className="block">
              <Label>{t("Коэффициент замены")}</Label>
              <input value={form.factor} onChange={(e) => set({ factor: e.target.value })} inputMode="decimal" className={`${field} text-right tabular-nums`} />
            </label>
            <label className="block">
              <Label>{t("Единица")}</Label>
              <select value={form.unitCode || form.altUnit} onChange={(e) => set({ unitCode: e.target.value })} disabled={form.units.length === 0} className={field}>
                {form.units.length === 0 && <option value="">—</option>}
                {form.units.map((u) => (
                  <option key={u.code} value={u.code}>
                    {u.code}
                  </option>
                ))}
              </select>
            </label>
            <label className="block">
              <Label>{t("Допустимо, % потребности")}</Label>
              <input value={form.maxPercent} onChange={(e) => set({ maxPercent: e.target.value })} inputMode="decimal" className={`${field} text-right tabular-nums`} />
            </label>
            <label className="block">
              <Label optional>{t("Не больше на задание")}</Label>
              <input value={form.maxQty} onChange={(e) => set({ maxQty: e.target.value })} inputMode="decimal" placeholder={form.unitCode || form.altUnit} className={`${field} text-right tabular-nums`} />
            </label>
          </div>
          {form.altItemId && factor !== null && factor > 0 && mainUnit && (
            <p className="text-xs text-ink-2">
              {t("1 {mainUnit} основного = {q} {unit} альтернативы", { mainUnit, q: quantity(factor), unit: form.unitCode || form.altUnit })}
              {(form.unitCode || form.altUnit) !== form.altUnit && ` = ${quantity(warehouseFactor(factor, unitFactor))} ${form.altUnit}`}
            </p>
          )}
          <div className="grid gap-3 sm:grid-cols-2">
            <label className="block">
              <Label optional>{t("Ограничения")}</Label>
              <textarea value={form.limits} onChange={(e) => set({ limits: e.target.value })} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
            </label>
            <label className="block">
              <Label optional>{t("Условия применения")}</Label>
              <textarea value={form.conditions} onChange={(e) => set({ conditions: e.target.value })} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
            </label>
          </div>
          {form.id && (
            <label className="flex items-center gap-2 text-sm text-ink">
              <input type="checkbox" checked={form.isActive} onChange={(e) => set({ isActive: e.target.checked })} className="size-4 accent-[var(--color-accent)]" />
              {t("Действует")}
            </label>
          )}
          <ErrorNote text={error} />
          <div className="flex flex-wrap gap-2">
            <button type="button" onClick={() => void save()} disabled={busy} className={primary}>
              {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Сохранить")}
            </button>
            <button type="button" onClick={() => (setForm(null), setError(null))} disabled={busy} className={secondary}>
              {t("Отмена")}
            </button>
          </div>
        </div>
      )}

      {data.items.length === 0 ? (
        <p className="text-sm text-ink-3">{data.canEdit ? t("Альтернатив пока нет — добавьте, чем можно заменить сырьё при нехватке.") : t("Альтернатив пока нет.")}</p>
      ) : (
        <ul className="divide-y divide-line">
          {groups.map((g) => (
            <li key={g.mainItemId} className="py-2.5">
              <p className="text-sm font-medium text-ink">
                {g.mainName} <span className="text-xs font-normal tabular-nums text-ink-3">{g.mainSku}</span>
              </p>
              <ul className="mt-1.5 space-y-1.5">
                {g.items.map((a) => (
                  <li key={a.id} className={`rounded-lg border border-line px-3 py-2 text-sm ${a.isActive ? "" : "opacity-60"}`}>
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="min-w-0">
                        <span className="text-ink">
                          {t("→ {name}", { name: a.altName })} <span className="text-xs tabular-nums text-ink-3">{a.altSku}</span>
                        </span>
                        <span className="block text-xs text-ink-2">
                          {t("1 {mainUnit} = {q} {unit}", { mainUnit: a.mainUnit, q: quantity(a.factor), unit: a.unitCode })}
                          {a.unitCode !== a.altUnit && ` (${quantity(a.warehouseFactor)} ${a.altUnit})`}
                          {" · "}
                          {t("до {p} % потребности", { p: quantity(a.maxPercent) })}
                          {a.maxQty !== null && ` · ${t("не больше {q} на задание", { q: `${quantity(a.maxQty)} ${a.unitCode}` })}`}
                        </span>
                        {a.limits && <span className="block text-xs text-ink-3">{t("Ограничения: {text}", { text: a.limits })}</span>}
                        {a.conditions && <span className="block text-xs text-ink-3">{t("Условия: {text}", { text: a.conditions })}</span>}
                      </div>
                      <div className="flex shrink-0 flex-wrap items-center gap-1.5 text-xs">
                        <span className={`rounded-full px-2 py-0.5 font-medium ${a.isActive ? "bg-ok-soft text-ok" : "bg-muted text-ink-3"}`}>
                          {a.isActive ? t("Действует") : t("Отключена")}
                        </span>
                        {!a.inVersion && <span className="rounded-full bg-warn-soft px-2 py-0.5 font-medium text-warn">{t("нет в этой версии")}</span>}
                        {!a.altActive && <span className="rounded-full bg-bad-soft px-2 py-0.5 font-medium text-bad">{t("отключена в каталоге")}</span>}
                        <span className="whitespace-nowrap tabular-nums text-ink-3">{t("на складах {q}", { q: `${quantity(a.altStock)} ${a.altUnit}` })}</span>
                        {a.used > 0 && <span className="whitespace-nowrap text-ink-3">{t("замен: {count}", { count: a.used })}</span>}
                        {data.canEdit && !form && (
                          <button type="button" onClick={() => (setError(null), setForm(fromItem(a)))} className="inline-flex h-7 items-center gap-1 rounded-md px-2 text-accent-strong hover:bg-muted" aria-label={t("Изменить альтернативу {name}", { name: a.altName })}>
                            <Pencil className="size-3.5" aria-hidden /> {t("Изменить")}
                          </button>
                        )}
                      </div>
                    </div>
                  </li>
                ))}
              </ul>
            </li>
          ))}
        </ul>
      )}

      {data.history.length > 0 && (
        <details className="mt-3 border-t border-line pt-3">
          <summary className="flex cursor-pointer items-center gap-2 text-sm font-medium text-ink-2">
            <History className="size-4 text-ink-3" aria-hidden /> {t("История изменений")} <span className="text-ink-3">· {data.history.length}</span>
          </summary>
          <ul className="mt-2 space-y-2">
            {data.history.map((h) => (
              <li key={h.id} className="text-xs">
                <span className="text-ink">{t(h.text)}</span>
                {h.comment && <span className="block text-ink-2">{h.comment.split("; ").map((part) => t(part)).join("; ")}</span>}
                <span className="block text-ink-3">
                  {h.actorName} · {stampRu(h.createdAt)}
                </span>
              </li>
            ))}
          </ul>
        </details>
      )}
    </section>
  );
}
