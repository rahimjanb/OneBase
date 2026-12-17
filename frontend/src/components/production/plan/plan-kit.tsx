"use client";

import { useState } from "react";
import { Loader2 } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { quantity } from "@/lib/procurement";
import { planStatusLabel, planStatusTone, proposalStatusLabel, proposalStatusTone, type PlanStatus, type ProposalStatus } from "@/lib/production-plan";
import { field, primary, secondary } from "../ProdKit";

export const textarea =
  "min-h-20 w-full rounded-lg border border-line bg-surface px-3 py-2 text-sm text-ink placeholder:text-ink-3 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20 disabled:opacity-60";

/** «200,1 кг». */
export const qty = (value: number, unit: string | null | undefined) => `${quantity(value)}${unit ? ` ${unit}` : ""}`;

/** Ввод числа: «200,1» → «200,1» как есть; число → строка с запятой. */
export const numberText = (value: number | null | undefined) => (value === null || value === undefined ? "" : String(value).replace(".", ","));

export function PlanStatusPill({ status }: { status: PlanStatus }) {
  const t = useT();
  return <span className={`inline-flex shrink-0 rounded-md px-2 py-0.5 text-xs font-semibold leading-5 ${planStatusTone[status]}`}>{t(planStatusLabel[status])}</span>;
}

export function ProposalStatusPill({ status }: { status: ProposalStatus }) {
  const t = useT();
  return <span className={`inline-flex shrink-0 rounded-md px-2 py-0.5 text-xs font-semibold leading-5 ${proposalStatusTone[status]}`}>{t(proposalStatusLabel[status])}</span>;
}

/**
 * Действие экрана плана: запрос к API через /bff, «занято» на время запроса, текст ошибки сервера. Удачно — after(ответ) (обычно
 * router.refresh: экран перечитывает план с сервера).
 */
export function useAction() {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const run = async <T,>(path: string, method: "POST" | "PUT", body: object, after?: (result: T) => void) => {
    setBusy(true);
    setError(null);
    try {
      const result = await bff<T>(path, { method, body: JSON.stringify(body) });
      after?.(result);
      return true;
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
      return false;
    } finally {
      setBusy(false);
    }
  };
  return { busy, error, setError, run };
}

/** Причина изменения: обязательна — в утверждённом плане для сегодняшнего и прошедших дней и дней с заданием. */
export function ReasonField({ value, onChange, required, hint }: { value: string; onChange: (v: string) => void; required: boolean; hint?: string }) {
  const t = useT();
  return (
    <label className="block">
      <span className="mb-1.5 block text-sm font-medium text-ink">
        {t("Причина")}
        {!required && <span className="font-normal text-ink-3"> {t("необязательно")}</span>}
      </span>
      <input value={value} onChange={(e) => onChange(e.target.value)} maxLength={1000} className={field} placeholder={t("Почему меняем план")} />
      {hint && <span className="mt-1 block text-xs text-ink-3">{hint}</span>}
    </label>
  );
}

/** Низ диалога: «Закрыть» и главная кнопка (submit формы id). */
export function DialogFooter({ form, label, busy, onClose, danger }: { form: string; label: string; busy: boolean; onClose: () => void; danger?: boolean }) {
  const t = useT();
  return (
    <div className="flex justify-end gap-2">
      <button type="button" onClick={onClose} className={secondary}>
        {t("Закрыть")}
      </button>
      <button type="submit" form={form} disabled={busy} className={`${primary} ${danger ? "bg-bad hover:bg-bad" : ""}`}>
        {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {label}
      </button>
    </div>
  );
}
