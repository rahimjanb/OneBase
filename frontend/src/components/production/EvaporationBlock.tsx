"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { AlertTriangle, Check, Droplets, Loader2, Undo2 } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { quantity, stampRu } from "@/lib/procurement";
import {
  evaporationRange,
  evaporationStatusLabel,
  evaporationStatusTone,
  liveEvaporation,
  signedPoints,
  type BakeEntry,
  type EvaporationRow,
  type ShiftEvaporation,
} from "@/lib/production-evaporation";
import { Label, card, field, primary, secondary } from "./ProdKit";

/** Решение по испарению одного этапа: подтвердить (комментарий по желанию) или вернуть на уточнение (что уточнить — обязательно). */
function Decision({ row, onDone }: { row: EvaporationRow; onDone: () => void }) {
  const t = useT();
  const [mode, setMode] = useState<"confirm" | "return" | null>(null);
  const [comment, setComment] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  if (!row.id) return null;
  const send = async () => {
    if (mode === "return" && !comment.trim()) return setError(t("Напишите, что уточнить по испарению."));
    setBusy(true);
    setError(null);
    try {
      await bff(`production/evaporations/${row.id}/${mode}`, { method: "POST", body: JSON.stringify({ comment: comment.trim() || null, version: row.version }) });
      setMode(null);
      setComment("");
      onDone();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  if (!mode)
    return (
      <div className="flex flex-wrap gap-2">
        <button type="button" onClick={() => setMode("confirm")} className={primary}>
          <Check className="size-4" aria-hidden /> {t("Подтвердить испарение")}
        </button>
        {row.status === "Pending" && (
          <button type="button" onClick={() => setMode("return")} className={secondary}>
            <Undo2 className="size-4" aria-hidden /> {t("Вернуть на уточнение")}
          </button>
        )}
      </div>
    );
  return (
    <div className="rounded-xl border border-line bg-muted/40 p-3">
      <label className="block">
        <Label optional={mode === "confirm"}>{mode === "confirm" ? t("Комментарий") : t("Что уточнить")}</Label>
        <textarea value={comment} onChange={(e) => setComment(e.target.value)} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
      </label>
      <ErrorNote text={error} />
      <div className="mt-2 flex flex-wrap gap-2">
        <button type="button" onClick={() => void send()} disabled={busy} className={primary}>
          {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {mode === "confirm" ? t("Подтвердить") : t("Вернуть")}
        </button>
        <button type="button" onClick={() => (setMode(null), setError(null))} disabled={busy} className={secondary}>
          {t("Отмена")}
        </button>
      </div>
    </div>
  );
}

/**
 * «Испарение» в смене (этап 7): по этапу выпечки — масса до и после, факт (% и кг), норматив по техкарте и допуск, отклонение в п.п., причина,
 * комментарий, ответственный, статус подтверждения и решение. Во вводе — расчёт по текущим массам; после закрытия — записанный снимок,
 * его подтверждает начальник производства или уполномоченный технолог (или возвращает на уточнение). История решений — ниже.
 */
export function EvaporationBlock({ data, draft, stages }: { data: ShiftEvaporation; draft: boolean; stages?: Record<number, BakeEntry | undefined> }) {
  const t = useT();
  const router = useRouter();
  if (data.rows.length === 0) return null;
  const rows = draft && stages ? liveEvaporation(data.rows, stages) : data.rows;
  const pending = rows.some((r) => r.status === "Pending");
  return (
    <section className={card} aria-labelledby="sh-evaporation" id="evaporation">
      <h2 id="sh-evaporation" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
        <Droplets className="size-4 text-ink-3" aria-hidden /> {t("Испарение")}
      </h2>
      <p className="mb-3 text-xs text-ink-3">
        {draft
          ? t("Считается по массе до и после выпечки. При закрытии смены записывается и ждёт подтверждения начальника производства или технолога.")
          : t("Норматив — по техкарте: 100 % минус выход этапа выпечки. Подтверждает начальник производства или уполномоченный технолог.")}
      </p>
      <ul className="space-y-3">
        {rows.map((r) => {
          const range = evaporationRange(r.minPercent, r.maxPercent);
          return (
            <li key={r.stageNo} className="rounded-xl border border-line p-3">
              <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
                <span className="text-sm font-medium text-ink">{r.stageName}</span>
                {r.status ? (
                  <span className={`rounded-md px-1.5 py-0.5 text-[11px] font-semibold ${evaporationStatusTone[r.status]}`}>{t(evaporationStatusLabel[r.status])}</span>
                ) : (
                  <span className="text-xs text-ink-3">{draft ? t("ещё не записано") : t("не записано")}</span>
                )}
              </div>
              <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-2">
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("До и после выпечки")}</dt>
                  <dd className="tabular-nums text-ink">{r.inputKg !== null && r.outputKg !== null ? `${quantity(r.inputKg)} → ${quantity(r.outputKg)} ${t("кг")}` : "—"}</dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Фактическое испарение")}</dt>
                  <dd className={`tabular-nums ${r.outOfRange ? "font-semibold text-bad" : "text-ink"}`}>
                    {r.actualPercent !== null ? `${quantity(r.actualPercent)} % · ${quantity(r.actualKg ?? 0)} ${t("кг")}` : "—"}
                  </dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Норматив")}</dt>
                  <dd className="text-right tabular-nums text-ink">
                    {quantity(r.normPercent)} %{range && <span className="block text-xs text-ink-3">{t(range.text, range.vars)}</span>}
                  </dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Отклонение")}</dt>
                  <dd className={`tabular-nums ${r.outOfRange ? "font-semibold text-bad" : "text-ink"}`}>
                    {r.deviationPercent !== null ? `${signedPoints(r.deviationPercent)} ${t("п.п.")}` : "—"}
                    {r.outOfRange && (
                      <span className="ml-1 inline-flex items-center gap-1 text-xs">
                        <AlertTriangle className="size-3.5" aria-hidden /> {t("вне допуска")}
                      </span>
                    )}
                  </dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Причина отклонения")}</dt>
                  <dd className="text-right text-ink">{r.reason ?? "—"}</dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Комментарий")}</dt>
                  <dd className="text-right text-ink">{r.comment ?? "—"}</dd>
                </div>
                <div className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-ink-2">{t("Ответственный")}</dt>
                  <dd className="text-right text-ink">{r.responsibleName ?? "—"}</dd>
                </div>
              </dl>
              {r.recordedAt && (
                <p className="mt-2 text-xs text-ink-3">
                  {t("Записал: {name}", { name: r.recordedByName ?? "—" })} · {stampRu(r.recordedAt)}
                </p>
              )}
              {r.decidedAt && r.status !== "Pending" && (
                <p className="mt-1 text-xs text-ink-2">
                  {r.status === "Confirmed" ? t("Подтвердил: {name}", { name: r.decidedByName ?? "—" }) : t("Вернул на уточнение: {name}", { name: r.decidedByName ?? "—" })} ·{" "}
                  {stampRu(r.decidedAt)}
                  {r.decisionComment && ` · ${r.decisionComment}`}
                </p>
              )}
              {data.can.confirm && r.id && r.status !== "Confirmed" && (
                <div className="mt-3">
                  <Decision row={r} onDone={() => router.refresh()} />
                </div>
              )}
            </li>
          );
        })}
      </ul>
      {pending && data.confirmers.length > 0 && !data.can.confirm && (
        <p className="mt-3 text-xs text-ink-3">{t("Подтверждают: {names}", { names: data.confirmers.join(", ") })}</p>
      )}
      {data.history.length > 0 && (
        <details className="mt-4 border-t border-line pt-3">
          <summary className="cursor-pointer text-sm font-medium text-ink-2">
            {t("История подтверждений")} <span className="text-ink-3">· {data.history.length}</span>
          </summary>
          <ol className="mt-2 space-y-2 border-l border-line pl-4">
            {data.history.map((e) => (
              <li key={e.id} className="text-sm">
                <p className="text-ink">{t(e.text)}</p>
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
