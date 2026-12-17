"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { ArrowLeftRight, Check, Loader2, Undo2, X } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { parseNumber, quantity, stampRu } from "@/lib/procurement";
import {
  altQty,
  proposalProblem,
  sortSubstitutions,
  substitutionStatusLabel,
  substitutionStatusTone,
  type OrderSubstitutionsView,
  type ProposalProblem,
  type SubstitutionMain,
  type SubstitutionOption,
} from "@/lib/production-alternatives";
import { Label, card, field, newKey, primary, secondary } from "./ProdKit";

type Proposal = { mainItemId: string; alternativeId: string; qty: string; reason: string; key: string };
type Decision = { id: string; kind: "approve" | "reject" | "cancel"; comment: string };

const text = (n: number) => String(n).replace(".", ",");
// Решение без человека пишет сервер (задание закрыли или отменили) — его переводим; комментарий человека показываем как есть.
const serverNotes = new Set(["Задание закрыто до решения по замене", "Задание отменено до решения по замене"]);

const problemText: Record<ProposalProblem, string> = {
  number: "Укажите, сколько основного сырья заменить.",
  positive: "Количество — больше нуля.",
  digits: "Количество — не больше трёх знаков после запятой.",
  allowed: "Больше допустимого по этой альтернативе.",
  free: "Альтернативы на складе задания не хватает.",
};

/**
 * «Замена сырья» в задании на выпуск: при нехватке основного — остатки, альтернативы карты, сколько можно заменить и сколько альтернативы
 * выдать (предложение); мастер предлагает замену, технолог или начальник производства (не автор) подтверждает или отклоняет с причиной,
 * автор отзывает. Без подтверждения задание не меняется; подтверждённая меняет потребность — кладовщик выдаёт альтернативу.
 */
export function OrderSubstitutions({ orderId, data }: { orderId: string; data: OrderSubstitutionsView }) {
  const t = useT();
  const router = useRouter();
  const [proposal, setProposal] = useState<Proposal | null>(null);
  const [decision, setDecision] = useState<Decision | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const items = sortSubstitutions(data.items);
  const pending = items.filter((s) => s.status === "Pending").length;

  const send = async (path: string, body: object) => {
    setBusy(true);
    setError(null);
    try {
      await bff(`production/orders/${orderId}/substitutions${path}`, { method: "POST", body: JSON.stringify(body) });
      setProposal(null);
      setDecision(null);
      router.refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  const open = (main: SubstitutionMain, option: SubstitutionOption) => {
    setError(null);
    setDecision(null);
    const qty = option.suggestedMain > 0 ? option.suggestedMain : option.allowedMain;
    setProposal({ mainItemId: main.itemId, alternativeId: option.alternativeId, qty: qty > 0 ? text(qty) : "", reason: "", key: newKey() });
  };

  const propose = (main: SubstitutionMain, option: SubstitutionOption) => {
    if (!proposal) return;
    const qty = parseNumber(proposal.qty);
    const problem = proposalProblem(qty, option);
    if (problem) return setError(t(problemText[problem]));
    if (main.shortage <= 0 && !proposal.reason.trim()) return setError(t("Основного сырья на складе хватает — напишите, почему нужна замена."));
    void send("", { alternativeId: option.alternativeId, mainQty: qty, reason: proposal.reason, clientKey: proposal.key });
  };

  return (
    <section className={card} aria-labelledby="po-subs" id="substitutions">
      <h2 id="po-subs" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
        <ArrowLeftRight className="size-4 text-ink-3" aria-hidden /> {t("Замена сырья")}
        {pending > 0 && <span className="rounded-full bg-warn-soft px-2 py-0.5 text-xs font-medium text-warn">{t("ждут подтверждения: {count}", { count: pending })}</span>}
      </h2>
      <p className="mb-3 text-xs text-ink-3">
        {t("Альтернативы из технологической карты. Замена меняет задание только после подтверждения технолога или начальника производства — тогда кладовщик выдаёт альтернативу.")}
      </p>
      {pending > 0 && data.approvers.length > 0 && (
        <p className="mb-3 text-xs text-ink-2">{t("Подтверждают: {names}", { names: data.approvers.join(", ") })}</p>
      )}

      {data.mains.length > 0 && (
        <ul className="space-y-3">
          {data.mains.map((m) => (
            <li key={m.itemId} className="rounded-xl border border-line p-3">
              <p className="text-sm font-medium text-ink">{m.name}</p>
              <p className="mt-0.5 text-xs tabular-nums text-ink-2">
                {t("осталось выдать {left} · годного на складе {available}", { left: `${quantity(m.leftToIssue)} ${m.unitCode}`, available: `${quantity(m.available)} ${m.unitCode}` })}
                {m.pending > 0 && ` · ${t("на подтверждении {q}", { q: `${quantity(m.pending)} ${m.unitCode}` })}`}
                {" · "}
                {m.shortage > 0 ? (
                  <span className="font-semibold text-bad">{t("не хватает {q}", { q: `${quantity(m.shortage)} ${m.unitCode}` })}</span>
                ) : (
                  <span className="text-ok">{t("хватает")}</span>
                )}
              </p>
              <ul className="mt-2 space-y-2">
                {m.alternatives.map((o) => {
                  const editing = proposal?.alternativeId === o.alternativeId && proposal.mainItemId === m.itemId;
                  const qty = editing ? parseNumber(proposal.qty) : null;
                  return (
                    <li key={o.alternativeId} className="rounded-lg bg-muted/50 px-3 py-2 text-sm">
                      <div className="flex flex-wrap items-start justify-between gap-2">
                        <div className="min-w-0">
                          <span className="text-ink">{t("→ {name}", { name: o.altName })}</span>
                          <span className="block text-xs text-ink-2">
                            {t("1 {mainUnit} = {q} {unit}", { mainUnit: m.unitCode, q: quantity(o.factorInUnit), unit: o.unitCode })}
                            {o.unitCode !== o.altUnit && ` (${quantity(o.factor)} ${o.altUnit})`}
                            {" · "}
                            {t("свободно {q}", { q: `${quantity(o.altFree)} ${o.altUnit}` })}
                            {" · "}
                            {t("можно заменить до {q}", { q: `${quantity(o.allowedMain)} ${m.unitCode}` })}
                          </span>
                          {o.limits && <span className="block text-xs text-ink-3">{t("Ограничения: {text}", { text: o.limits })}</span>}
                          {o.conditions && <span className="block text-xs text-ink-3">{t("Условия: {text}", { text: o.conditions })}</span>}
                          {o.suggestedMain > 0 && (
                            <span className="mt-1 block text-xs font-medium text-accent-strong">
                              {t("Предложение: {main} → {alt}", {
                                main: `${quantity(o.suggestedMain)} ${m.unitCode}`,
                                alt: `${quantity(o.suggestedAlt)} ${o.altUnit}`,
                              })}
                            </span>
                          )}
                        </div>
                        {data.can.propose && !editing && o.allowedMain > 0 && o.altActive && (
                          <button type="button" onClick={() => open(m, o)} className={secondary}>
                            {t("Предложить замену")}
                          </button>
                        )}
                      </div>
                      {editing && proposal && (
                        <div className="mt-2 space-y-2 border-t border-line pt-2">
                          <div className="flex flex-wrap items-end gap-2">
                            <label className="block">
                              <Label>{t("Заменить, {unit}", { unit: m.unitCode })}</Label>
                              <input
                                value={proposal.qty}
                                onChange={(e) => setProposal({ ...proposal, qty: e.target.value })}
                                inputMode="decimal"
                                className={`${field} w-32 text-right tabular-nums`}
                              />
                            </label>
                            <p className="pb-2 text-sm tabular-nums text-ink-2">
                              {qty !== null && qty > 0 ? t("выдать {q}", { q: `${quantity(altQty(qty, o.factor, o.altUnit))} ${o.altUnit}` }) : ""}
                            </p>
                          </div>
                          <label className="block">
                            <Label optional={m.shortage > 0}>{t("Причина")}</Label>
                            <textarea value={proposal.reason} onChange={(e) => setProposal({ ...proposal, reason: e.target.value })} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
                          </label>
                          <div className="flex flex-wrap gap-2">
                            <button type="button" onClick={() => propose(m, o)} disabled={busy} className={primary}>
                              {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Отправить на подтверждение")}
                            </button>
                            <button type="button" onClick={() => (setProposal(null), setError(null))} disabled={busy} className={secondary}>
                              {t("Отмена")}
                            </button>
                          </div>
                        </div>
                      )}
                    </li>
                  );
                })}
              </ul>
            </li>
          ))}
        </ul>
      )}

      {!decision && error && (
        <div className="mt-2">
          <ErrorNote text={error} />
        </div>
      )}

      {items.length > 0 && (
        <ul className={`divide-y divide-line ${data.mains.length > 0 ? "mt-4 border-t border-line pt-1" : ""}`}>
          {items.map((s) => {
            const active = decision?.id === s.id;
            return (
              <li key={s.id} className="py-2.5 text-sm">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="min-w-0">
                    <span className="text-ink">
                      {s.mainName} {quantity(s.mainQty)} {s.mainUnit} → {s.altName} {quantity(s.altQty)} {s.altUnit}
                    </span>
                    <span className="block text-xs text-ink-3">
                      {t("предложил {name}", { name: s.requestedByName })} · {stampRu(s.createdAt)}
                      {" · "}
                      {t("на складе тогда: {main}, {alt}", { main: `${quantity(s.mainAvailable)} ${s.mainUnit}`, alt: `${quantity(s.altAvailable)} ${s.altUnit}` })}
                    </span>
                    {s.reason && <span className="block text-xs text-ink-2">{t("Причина: {text}", { text: s.reason })}</span>}
                    {s.decidedAt && (
                      <span className="block text-xs text-ink-3">
                        {s.decidedByName ?? t("Система")} · {stampRu(s.decidedAt)}
                        {s.decisionComment && ` · ${serverNotes.has(s.decisionComment) ? t(s.decisionComment) : s.decisionComment}`}
                      </span>
                    )}
                  </div>
                  <div className="flex shrink-0 flex-wrap items-center gap-1.5">
                    <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${substitutionStatusTone[s.status]}`}>{t(substitutionStatusLabel[s.status])}</span>
                    {!active && s.canDecide && (
                      <>
                        <button type="button" onClick={() => (setError(null), setProposal(null), setDecision({ id: s.id, kind: "approve", comment: "" }))} className={secondary}>
                          <Check className="size-4" aria-hidden /> {t("Подтвердить")}
                        </button>
                        <button type="button" onClick={() => (setError(null), setProposal(null), setDecision({ id: s.id, kind: "reject", comment: "" }))} className={`${secondary} text-bad`}>
                          <X className="size-4" aria-hidden /> {t("Отклонить")}
                        </button>
                      </>
                    )}
                    {!active && s.canCancel && (
                      <button type="button" onClick={() => (setError(null), setProposal(null), setDecision({ id: s.id, kind: "cancel", comment: "" }))} className={secondary}>
                        <Undo2 className="size-4" aria-hidden /> {t("Отозвать")}
                      </button>
                    )}
                  </div>
                </div>
                {active && decision && (
                  <div className="mt-2 space-y-2 rounded-lg border border-line bg-muted/40 p-3">
                    <p className="text-xs text-ink-2">
                      {decision.kind === "approve"
                        ? t("После подтверждения потребность «{main}» уменьшится на {q}, а «{alt}» — добавится {a}. Кладовщик выдаст альтернативу по заданию.", {
                            main: s.mainName,
                            q: `${quantity(s.mainQty)} ${s.mainUnit}`,
                            alt: s.altName,
                            a: `${quantity(s.altQty)} ${s.altUnit}`,
                          })
                        : decision.kind === "reject"
                          ? t("Задание не изменится; автору придёт уведомление с причиной.")
                          : t("Предложение будет отозвано; задание не изменится.")}
                    </p>
                    <label className="block">
                      <Label optional={decision.kind !== "reject"}>{decision.kind === "reject" ? t("Причина") : t("Комментарий")}</Label>
                      <textarea value={decision.comment} onChange={(e) => setDecision({ ...decision, comment: e.target.value })} rows={2} maxLength={1000} className={`${field} h-auto py-2`} />
                    </label>
                    <ErrorNote text={error} />
                    <div className="flex flex-wrap gap-2">
                      <button
                        type="button"
                        disabled={busy}
                        onClick={() => {
                          if (decision.kind === "reject" && !decision.comment.trim()) return setError(t("Напишите, почему замена не подходит."));
                          void send(`/${s.id}/${decision.kind}`, { comment: decision.comment, version: s.version });
                        }}
                        className={decision.kind === "reject" ? `${primary} bg-bad hover:bg-bad` : primary}
                      >
                        {busy && <Loader2 className="size-4 animate-spin" aria-hidden />}
                        {decision.kind === "approve" ? t("Подтвердить замену") : decision.kind === "reject" ? t("Отклонить замену") : t("Отозвать замену")}
                      </button>
                      <button type="button" onClick={() => (setDecision(null), setError(null))} disabled={busy} className={secondary}>
                        {t("Отмена")}
                      </button>
                    </div>
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
