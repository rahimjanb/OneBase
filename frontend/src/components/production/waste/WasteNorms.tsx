"use client";

import { useState } from "react";
import { History, Loader2, Pencil, Plus, Save, Trash2, X } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { tParts } from "@/lib/field/labels";
import { parseNumber, stampRu } from "@/lib/procurement";
import { wasteBasisLabel, wasteNormText, type WasteBasis, type WasteCategory, type WasteDirectory, type WasteWorkshop } from "@/lib/production-waste";
import { Label, card, field, primary, secondary } from "../ProdKit";

type Draft = { name: string; unit: string; basis: WasteBasis; norm: string; responsibleId: string; isActive: boolean; comment: string };

const draftOf = (c: WasteCategory | null): Draft => ({
  name: c?.name ?? "",
  unit: c?.unit ?? "кг",
  basis: c?.basis ?? "Percent",
  norm: c ? String(c.norm).replace(".", ",") : "",
  responsibleId: c?.responsibleId ?? "",
  isActive: c?.isActive ?? true,
  comment: "",
});

/** Форма категории: добавить в цех или изменить (название, единица, как задана норма, норматив, ответственный, действует, почему меняется). */
function CategoryForm({
  shop,
  category,
  data,
  onClose,
  onSaved,
}: {
  shop: WasteWorkshop;
  category: WasteCategory | null;
  data: WasteDirectory;
  onClose: () => void;
  onSaved: () => void;
}) {
  const t = useT();
  const [d, setD] = useState<Draft>(() => draftOf(category));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (patch: Partial<Draft>) => setD((x) => ({ ...x, ...patch }));
  const save = async () => {
    const norm = d.norm.trim() ? parseNumber(d.norm) : null;
    if (!d.name.trim()) return setError(t("Назовите категорию отходов."));
    if (norm === null || norm < 0) return setError(t("Укажите норматив — число не меньше нуля."));
    setBusy(true);
    setError(null);
    try {
      const body = JSON.stringify({
        departmentId: shop.departmentId,
        name: d.name.trim(),
        unit: d.unit,
        basis: d.basis,
        norm,
        responsibleId: d.responsibleId || null,
        isActive: d.isActive,
        comment: d.comment.trim() || null,
        version: category?.version ?? null,
      });
      await bff(category ? `production/waste/categories/${category.id}` : "production/waste/categories", { method: category ? "PUT" : "POST", body });
      onClose();
      onSaved();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="rounded-xl border border-accent/40 bg-muted/40 p-3" role="group" aria-label={category ? t("Изменить категорию") : t("Новая категория")}>
      <p className="mb-2 text-sm font-semibold text-ink">{category ? t("Изменить категорию") : t("Новая категория")}</p>
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <label className="block">
          <Label>{t("Категория")}</Label>
          <input value={d.name} onChange={(e) => set({ name: e.target.value })} maxLength={120} placeholder={t("Например: обрезь теста")} className={field} />
        </label>
        <label className="block">
          <Label>{t("Единица")}</Label>
          <select value={d.unit} onChange={(e) => set({ unit: e.target.value })} className={field}>
            {data.units.map((u) => (
              <option key={u} value={u}>
                {t(u)}
              </option>
            ))}
          </select>
        </label>
        <label className="block">
          <Label>{t("Норматив")}</Label>
          <div className="flex gap-2">
            <input value={d.norm} onChange={(e) => set({ norm: e.target.value })} inputMode="decimal" placeholder="0" className={`${field} w-28 text-right tabular-nums`} />
            <select value={d.basis} onChange={(e) => set({ basis: e.target.value as WasteBasis })} className={field}>
              <option value="Percent">{t(wasteBasisLabel.Percent)}</option>
              <option value="PerShift">{t("{unit} на смену", { unit: t(d.unit) })}</option>
            </select>
          </div>
        </label>
        <label className="block">
          <Label optional>{t("Ответственный")}</Label>
          <select value={d.responsibleId} onChange={(e) => set({ responsibleId: e.target.value })} className={field}>
            <option value="">{t("Не назначен")}</option>
            {category?.responsibleId && !data.people.some((p) => p.id === category.responsibleId) && (
              <option value={category.responsibleId}>{category.responsibleName}</option>
            )}
            {data.people.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </label>
        <label className="block sm:col-span-2">
          <Label optional>{category ? t("Почему меняется") : t("Комментарий")}</Label>
          <input value={d.comment} onChange={(e) => set({ comment: e.target.value })} maxLength={1000} className={field} />
        </label>
        {category && (
          <label className="inline-flex items-center gap-2 self-end pb-2 text-sm text-ink">
            <input type="checkbox" checked={d.isActive} onChange={(e) => set({ isActive: e.target.checked })} className="size-4" /> {t("Действует")}
          </label>
        )}
      </div>
      <ErrorNote text={error} />
      <div className="mt-3 flex flex-wrap gap-2">
        <button type="button" onClick={() => void save()} disabled={busy} className={primary}>
          {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Save className="size-4" aria-hidden />} {t("Сохранить")}
        </button>
        <button type="button" onClick={onClose} disabled={busy} className={secondary}>
          <X className="size-4" aria-hidden /> {t("Отмена")}
        </button>
      </div>
    </div>
  );
}

/**
 * Нормативы отходов цеха: категории с нормативом, единицей и ответственным, история изменений. Править — в «Настройках производства»
 * (начальник производства и право «Производство: нормативы отходов»); на странице «Отходы» — только просмотр со ссылкой (action).
 */
export function WasteNorms({
  shop,
  data,
  edit,
  onSaved = () => {},
  action,
  framed = true,
}: {
  shop: WasteWorkshop;
  data: WasteDirectory;
  edit: boolean;
  onSaved?: () => void;
  action?: React.ReactNode;
  framed?: boolean;
}) {
  const t = useT();
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const titleId = `waste-norms-${shop.departmentId}`;
  return (
    <section className={framed ? card : ""} aria-labelledby={titleId}>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 id={titleId} className="flex items-center gap-2 text-base font-semibold text-ink">
            <Trash2 className="size-4 text-ink-3" aria-hidden /> {t("Нормативы отходов: {shop}", { shop: shop.name })}
          </h2>
          <p className="text-xs text-ink-3">
            {edit
              ? t("Мастер вносит факт по каждой категории при закрытии смены; выше нормы — объясняет причину, начальнику производства приходит уведомление.")
              : data.canEdit
                ? t("Нормативы меняют в «Настройки → Отделы → Производство → Цехи».")
                : t("Нормативы меняет начальник производства или пользователь с правом «Производство: нормативы отходов».")}
          </p>
        </div>
        {edit && editing === null ? (
          <button type="button" onClick={() => setEditing("new")} className={primary}>
            <Plus className="size-4" aria-hidden /> {t("Добавить категорию")}
          </button>
        ) : (
          action
        )}
      </div>
      {editing === "new" && <CategoryForm shop={shop} category={null} data={data} onClose={() => setEditing(null)} onSaved={onSaved} />}
      {shop.categories.length === 0 ? (
        <p className="text-sm text-ink-2">{t("У цеха ещё нет категорий — в сменах вносится общий вес отходов.")}</p>
      ) : (
        <ul className="divide-y divide-line">
          {shop.categories.map((c) => {
            const norm = wasteNormText(c.basis, c.norm, t(c.unit));
            return (
              <li key={c.id} className="py-3">
                {editing === c.id ? (
                  <CategoryForm shop={shop} category={c} data={data} onClose={() => setEditing(null)} onSaved={onSaved} />
                ) : (
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="min-w-0">
                      <p className={`text-sm font-medium ${c.isActive ? "text-ink" : "text-ink-3 line-through"}`}>
                        {c.name} <span className="font-normal text-ink-3">· {t(c.unit)}</span>
                      </p>
                      <p className="text-xs text-ink-2">
                        {t("норматив {norm}", { norm: t(norm.text, norm.vars) })}
                        {c.responsibleName && ` · ${t("ответственный: {name}", { name: c.responsibleName })}`}
                        {!c.isActive && ` · ${t("выключена")}`}
                      </p>
                      {c.comment && <p className="mt-0.5 text-xs text-ink-3">{c.comment}</p>}
                    </div>
                    {edit && editing === null && (
                      <button type="button" onClick={() => setEditing(c.id)} className={secondary}>
                        <Pencil className="size-4" aria-hidden /> {t("Изменить")}
                      </button>
                    )}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
      {shop.history.length > 0 && (
        <details className="mt-3 border-t border-line pt-3">
          <summary className="cursor-pointer text-sm font-medium text-ink-2">
            <History className="mr-1 inline size-4 align-[-3px]" aria-hidden /> {t("История изменений")} <span className="text-ink-3">· {shop.history.length}</span>
          </summary>
          <ol className="mt-2 space-y-2 border-l border-line pl-4">
            {shop.history.map((e) => (
              <li key={e.id} className="text-sm">
                <p className="text-ink">{tParts(t, e.text, "; ")}</p>
                {e.comment && <p className="mt-1 rounded-lg bg-muted px-2.5 py-1.5 text-xs text-ink-2">{e.comment}</p>}
                <p className="text-xs text-ink-3">
                  {e.actorName} · {stampRu(e.createdAt)}
                </p>
              </li>
            ))}
          </ol>
        </details>
      )}
    </section>
  );
}
