"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { BadgeCheck, Check, Loader2, RotateCcw, X } from "lucide-react";
import { DocumentsBlock } from "@/components/procurement/ProcKit";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { quantity, stampRu } from "@/lib/procurement";
import {
  checkBody,
  checkProblem,
  criteria,
  formOf,
  outputCheckStatusLabel,
  outputCheckStatusTone,
  passed,
  type CheckForm,
  type CheckProblem,
  type Criterion,
  type Decision,
  type OrderOutputCheck,
  type OutputCheck,
} from "@/lib/production-quality";
import { Label, card, field, primary, secondary } from "./ProdKit";

const problemText: Record<CheckProblem, string> = {
  weight: "Вес образца — больше нуля, не больше трёх знаков после запятой.",
  volume: "Проверенный объём — не меньше нуля, не больше трёх знаков после запятой.",
  unmarked: "Одобрить можно, когда все пункты отмечены «соответствует».",
  comment: "Напишите комментарий: что доработать или почему продукция отклонена.",
};

const decisionLabel: Record<Decision, string> = { approve: "Одобрить", rework: "На доработку", reject: "Отклонить" };

function StatusPill({ status }: { status: OutputCheck["status"] }) {
  const t = useT();
  return <span className={`rounded-md px-1.5 py-0.5 text-[11px] font-semibold ${outputCheckStatusTone[status]}`}>{t(outputCheckStatusLabel[status])}</span>;
}

function Mark({ ok }: { ok: boolean | null }) {
  const t = useT();
  if (ok === null) return <span className="text-ink-3">{t("не проверено")}</span>;
  return ok ? <span className="text-ok">{t("соответствует")}</span> : <span className="text-bad">{t("не соответствует")}</span>;
}

/** Результаты круга — только чтение: пункты, вес образца, объём, замечания, кто проверил и решил. */
function Results({ c }: { c: OutputCheck }) {
  const t = useT();
  const value = (key: Criterion) =>
    key === "weight" && c.weightValue !== null ? ` · ${quantity(c.weightValue)} ${t("г")}` : key === "volume" && c.volumeQty !== null ? ` · ${quantity(c.volumeQty)} ${c.unit}` : "";
  return (
    <div className="space-y-2">
      <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-2">
        {criteria.map((x) => {
          const note = c[`${x.key}Note`];
          return (
            <div key={x.key} className="flex flex-wrap justify-between gap-x-2 border-b border-line py-1">
              <dt className="text-ink-2">{t(x.label)}</dt>
              <dd className="text-right">
                <Mark ok={c[`${x.key}Ok`]} />
                <span className="tabular-nums text-ink-2">{value(x.key)}</span>
                {note && <span className="block text-xs text-ink-3">{note}</span>}
              </dd>
            </div>
          );
        })}
      </dl>
      {c.remarks && <p className="text-sm text-ink-2">{t("Замечания: {text}", { text: c.remarks })}</p>}
      {c.checkedAt && (
        <p className="text-xs text-ink-3">
          {t("Проверил: {name}", { name: c.checkedByName ?? "—" })} · {stampRu(c.checkedAt)}
        </p>
      )}
      {c.decidedAt && (
        <p className="text-xs text-ink-2">
          {t("Решение: {name}", { name: c.decidedByName ?? "—" })} · {stampRu(c.decidedAt)}
          {c.decisionComment && ` · ${c.decisionComment}`}
        </p>
      )}
    </div>
  );
}

/**
 * «Проверка готовой продукции» в задании на выпуск: круги проверки (последний первым) со статусом, результатами и фото. Контролёр качества
 * отмечает пять пунктов («соответствует» или нет, с пояснением), вес образца, проверенный объём, замечания, прикладывает фото и решает:
 * одобрить (всё соответствует), на доработку или отклонить (с комментарием). После доработки производство отправляет продукцию на
 * повторную проверку. Выход приходуется на склад только после одобрения.
 */
export function OutputCheckBlock({ data }: { data: OrderOutputCheck }) {
  const t = useT();
  const router = useRouter();
  const current = data.rounds[0];
  const [form, setForm] = useState<CheckForm | null>(current ? formOf(current) : null);
  const [decision, setDecision] = useState<Decision | null>(null);
  const [comment, setComment] = useState("");
  const [recheck, setRecheck] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  if (!current || !form) return null;
  const set = (patch: Partial<CheckForm>) => setForm({ ...form, ...patch });

  const run = async (call: () => Promise<unknown>) => {
    setBusy(true);
    setError(null);
    try {
      await call();
      setDecision(null);
      setComment("");
      setRecheck(null);
      router.refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  const save = (d: Decision | null) => {
    const problem = checkProblem(form, d, comment);
    if (problem) return setError(t(problemText[problem]));
    void run(() => bff(`production/output-checks/${current.id}`, { method: "PUT", body: JSON.stringify(checkBody(form, d, comment, current.version)) }));
  };

  const earlier = data.rounds.slice(1);
  return (
    <section className={card} aria-labelledby="po-output-check" id="output-check">
      <div className="mb-1 flex flex-wrap items-center justify-between gap-2">
        <h2 id="po-output-check" className="flex items-center gap-2 text-base font-semibold text-ink">
          <BadgeCheck className="size-4 text-ink-3" aria-hidden /> {t("Проверка готовой продукции")}
        </h2>
        <span className="flex items-center gap-2 text-xs text-ink-3">
          {current.number}
          {current.round > 1 && ` · ${t("круг {n}", { n: current.round })}`}
          <StatusPill status={current.status} />
        </span>
      </div>
      <p className="mb-3 text-xs text-ink-3">
        {data.receivable
          ? t("Продукция одобрена — выход можно оприходовать на склад как готовую продукцию.")
          : current.status === "Rejected"
            ? t("Продукция отклонена — как готовая на склад не приходуется.")
            : current.status === "Rework"
              ? t("Продукция на доработке — после доработки отправьте её на повторную проверку.")
              : t("Выход {q} приходуется на склад только после одобрения контролёром качества.", { q: `${quantity(current.quantity)} ${current.unit}` })}
      </p>

      {current.requestComment && (
        <p className="mb-3 rounded-lg bg-muted px-3 py-2 text-sm text-ink-2">
          {t("Доработано: {text}", { text: current.requestComment })}
          {current.requestedByName && <span className="block text-xs text-ink-3">{current.requestedByName} · {stampRu(current.createdAt)}</span>}
        </p>
      )}

      {data.can.record ? (
        <div className="space-y-3">
          <ul className="space-y-2">
            {criteria.map((x) => {
              const ok = form[`${x.key}Ok`];
              return (
                <li key={x.key} className="rounded-xl border border-line p-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span className="text-sm font-medium text-ink">{t(x.label)}</span>
                    <div className="flex gap-1" role="group" aria-label={t(x.label)}>
                      <button
                        type="button"
                        aria-pressed={ok === true}
                        onClick={() => set({ [`${x.key}Ok`]: ok === true ? null : true } as Partial<CheckForm>)}
                        className={`inline-flex h-8 items-center gap-1 rounded-lg border px-2.5 text-xs font-medium ${ok === true ? "border-ok bg-ok-soft text-ok" : "border-line text-ink-2 hover:bg-muted"}`}
                      >
                        <Check className="size-3.5" aria-hidden /> {t("Соответствует")}
                      </button>
                      <button
                        type="button"
                        aria-pressed={ok === false}
                        onClick={() => set({ [`${x.key}Ok`]: ok === false ? null : false } as Partial<CheckForm>)}
                        className={`inline-flex h-8 items-center gap-1 rounded-lg border px-2.5 text-xs font-medium ${ok === false ? "border-bad bg-bad-soft text-bad" : "border-line text-ink-2 hover:bg-muted"}`}
                      >
                        <X className="size-3.5" aria-hidden /> {t("Не соответствует")}
                      </button>
                    </div>
                  </div>
                  <div className={`mt-2 grid gap-2 ${x.key === "weight" || x.key === "volume" ? "sm:grid-cols-[160px_minmax(0,1fr)]" : ""}`}>
                    {x.key === "weight" && (
                      <label className="block">
                        <Label optional>{t("Вес образца, г")}</Label>
                        <input value={form.weightValue} onChange={(e) => set({ weightValue: e.target.value })} inputMode="decimal" className={`${field} text-right tabular-nums`} />
                      </label>
                    )}
                    {x.key === "volume" && (
                      <label className="block">
                        <Label optional>{t("Проверено, {unit}", { unit: current.unit })}</Label>
                        <input value={form.volumeQty} onChange={(e) => set({ volumeQty: e.target.value })} inputMode="decimal" className={`${field} text-right tabular-nums`} />
                      </label>
                    )}
                    <label className="block">
                      <Label optional>{t("Пояснение")}</Label>
                      <input
                        value={form[`${x.key}Note`]}
                        onChange={(e) => set({ [`${x.key}Note`]: e.target.value } as Partial<CheckForm>)}
                        maxLength={1000}
                        className={field}
                      />
                    </label>
                  </div>
                </li>
              );
            })}
          </ul>
          <label className="block">
            <Label optional>{t("Замечания")}</Label>
            <textarea value={form.remarks} onChange={(e) => set({ remarks: e.target.value })} rows={2} maxLength={2000} className={`${field} h-auto py-2`} />
          </label>
          <div>
            <p className="mb-1 text-sm font-medium text-ink-2">{t("Фото и протоколы")}</p>
            <DocumentsBlock owner="output-check" id={current.id} documents={current.documents} can kinds={["photo", "lab_report", "other"]} />
          </div>
          {decision && (
            <div className="rounded-xl border border-line bg-muted/40 p-3">
              <label className="block">
                <Label optional={decision === "approve"}>{decision === "approve" ? t("Комментарий") : decision === "rework" ? t("Что доработать") : t("Почему отклонено")}</Label>
                <textarea value={comment} onChange={(e) => setComment(e.target.value)} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
              </label>
              <div className="mt-2 flex flex-wrap gap-2">
                <button type="button" onClick={() => save(decision)} disabled={busy} className={primary}>
                  {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Подтвердить: {what}", { what: t(decisionLabel[decision]).toLowerCase() })}
                </button>
                <button type="button" onClick={() => (setDecision(null), setError(null))} disabled={busy} className={secondary}>
                  {t("Отмена")}
                </button>
              </div>
            </div>
          )}
          <ErrorNote text={error} />
          {!decision && (
            <div className="flex flex-wrap gap-2">
              <button type="button" onClick={() => save(null)} disabled={busy} className={secondary}>
                {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Сохранить результаты")}
              </button>
              {(["approve", "rework", "reject"] as Decision[]).map((d) => (
                <button key={d} type="button" onClick={() => (setError(null), setDecision(d))} disabled={busy} className={d === "approve" ? primary : secondary}>
                  {t(decisionLabel[d])}
                </button>
              ))}
            </div>
          )}
          <p className="text-xs text-ink-3">{t("Отмечено «соответствует»: {n} из {total}", { n: passed(form), total: criteria.length })}</p>
        </div>
      ) : (
        <div className="space-y-3">
          {current.checkedAt || current.decidedAt ? <Results c={current} /> : <p className="text-sm text-ink-3">{t("Контролёр качества ещё не проверял продукцию.")}</p>}
          {current.documents.length > 0 && (
            <div>
              <p className="mb-1 text-sm font-medium text-ink-2">{t("Фото и протоколы")}</p>
              <DocumentsBlock owner="output-check" id={current.id} documents={current.documents} can={false} kinds={["photo"]} />
            </div>
          )}
          {data.can.recheck &&
            (recheck === null ? (
              <button type="button" onClick={() => (setError(null), setRecheck(""))} className={secondary}>
                <RotateCcw className="size-4" aria-hidden /> {t("На повторную проверку")}
              </button>
            ) : (
              <div className="rounded-xl border border-line bg-muted/40 p-3">
                <label className="block">
                  <Label>{t("Что доработали")}</Label>
                  <textarea value={recheck} onChange={(e) => setRecheck(e.target.value)} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
                </label>
                <ErrorNote text={error} />
                <div className="mt-2 flex flex-wrap gap-2">
                  <button
                    type="button"
                    disabled={busy}
                    className={primary}
                    onClick={() => {
                      if (!recheck.trim()) return setError(t("Напишите, что доработали."));
                      void run(() => bff(`production/output-checks/${current.id}/recheck`, { method: "POST", body: JSON.stringify({ comment: recheck, version: current.version }) }));
                    }}
                  >
                    {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Отправить на проверку")}
                  </button>
                  <button type="button" onClick={() => (setRecheck(null), setError(null))} disabled={busy} className={secondary}>
                    {t("Отмена")}
                  </button>
                </div>
              </div>
            ))}
        </div>
      )}

      {earlier.length > 0 && (
        <details className="mt-4 border-t border-line pt-3">
          <summary className="cursor-pointer text-sm font-medium text-ink-2">
            {t("Прежние круги проверки")} <span className="text-ink-3">· {earlier.length}</span>
          </summary>
          <ul className="mt-2 space-y-3">
            {earlier.map((c) => (
              <li key={c.id} className="rounded-xl border border-line p-3">
                <p className="mb-2 flex flex-wrap items-center gap-2 text-sm text-ink">
                  {c.number} · {t("круг {n}", { n: c.round })} <StatusPill status={c.status} />
                </p>
                <Results c={c} />
              </li>
            ))}
          </ul>
        </details>
      )}
    </section>
  );
}
