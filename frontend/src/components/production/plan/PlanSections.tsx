"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { AlertTriangle, Check, History, Loader2, MessageSquare, Package, Undo2, X } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { quantity, stampRu } from "@/lib/procurement";
import { needStatusLabel, needStatusTone } from "@/lib/production-needs";
import { dayMonth, planEventLabel, planHref, proposalKindLabel, weekdayIndex, weekdayShort, type PlanProposal, type PlanView } from "@/lib/production-plan";
import { card, secondary } from "../ProdKit";
import { PlanStatusPill, ProposalStatusPill, qty, useAction } from "./plan-kit";

/** Итоги недели по единицам: план недели, разложено по дням, дополнительные задания, факт выпуска. */
export function PlanTotals({ plan }: { plan: PlanView }) {
  const t = useT();
  if (plan.totals.length === 0) return null;
  return (
    <section className={card}>
      <h2 className="mb-2 text-sm font-semibold text-ink">{t("Итоги недели")}</h2>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[480px] text-sm">
          <thead>
            <tr className="text-left text-xs text-ink-3">
              <th className="py-1.5 font-medium">{t("Единица")}</th>
              <th className="py-1.5 text-right font-medium">{t("План недели")}</th>
              <th className="py-1.5 text-right font-medium">{t("По дням")}</th>
              <th className="py-1.5 text-right font-medium">{t("Дополнительно")}</th>
              <th className="py-1.5 text-right font-medium">{t("Факт")}</th>
            </tr>
          </thead>
          <tbody>
            {plan.totals.map((u) => (
              <tr key={u.unit} className="border-t border-line tabular-nums">
                <td className="py-1.5 text-ink">{u.unit}</td>
                <td className="py-1.5 text-right text-ink">{quantity(u.planned)}</td>
                <td className={`py-1.5 text-right ${Math.abs(u.days - u.planned) > 0.0005 ? "font-medium text-warn" : "text-ink"}`}>{quantity(u.days)}</td>
                <td className="py-1.5 text-right text-ink-2">{u.extra > 0 ? quantity(u.extra) : "—"}</td>
                <td className="py-1.5 text-right text-ink-2">{u.fact > 0 ? quantity(u.fact) : "—"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

/** Сырьё на план по действующим техкартам: нужно на неделю и дополнительные задания, годного на складах, не хватает. */
export function PlanMaterials({ plan }: { plan: PlanView }) {
  const t = useT();
  return (
    <section className={card}>
      <h2 className="mb-2 flex items-center gap-2 text-sm font-semibold text-ink">
        <Package className="size-4 text-ink-3" aria-hidden /> {t("Необходимое сырьё")}
      </h2>
      {plan.materialProblems.length > 0 && (
        <ul className="mb-2 space-y-1">
          {plan.materialProblems.map((p) => (
            <li key={p} className="flex items-start gap-2 rounded-lg bg-warn-soft px-3 py-1.5 text-sm text-ink">
              <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warn" aria-hidden /> {t(p)}
            </li>
          ))}
        </ul>
      )}
      {plan.materials.length === 0 ? (
        <p className="text-sm text-ink-3">{t("Сырьё появится, когда в плане будут продукты.")}</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[560px] text-sm">
            <thead>
              <tr className="text-left text-xs text-ink-3">
                <th className="py-1.5 font-medium">{t("Сырьё")}</th>
                <th className="py-1.5 text-right font-medium">{t("Нужно")}</th>
                <th className="py-1.5 text-right font-medium">{t("На складах")}</th>
                <th className="py-1.5 text-right font-medium">{t("Не хватает")}</th>
                {plan.status === "Approved" && <th className="py-1.5 pl-3 font-medium">{t("Снабжение")}</th>}
              </tr>
            </thead>
            <tbody>
              {plan.materials.map((m) => (
                <tr key={m.itemId} className="border-t border-line tabular-nums">
                  <td className="py-1.5">
                    <span className="block text-ink">{m.name}</span>
                    <span className="block text-xs text-ink-3">{m.sku}</span>
                  </td>
                  <td className="py-1.5 text-right text-ink">{qty(m.required, m.unit)}</td>
                  <td className="py-1.5 text-right text-ink-2">{qty(m.available, m.unit)}</td>
                  <td className={`py-1.5 text-right ${m.shortage > 0 ? "font-semibold text-bad" : "text-ink-3"}`}>{m.shortage > 0 ? qty(m.shortage, m.unit) : "—"}</td>
                  {plan.status === "Approved" && (
                    <td className="py-1.5 pl-3">
                      {m.need ? (
                        <>
                          <span className={`inline-flex rounded-md px-2 py-0.5 text-xs font-semibold leading-5 ${needStatusTone[m.need.status]}`}>{t(needStatusLabel[m.need.status])}</span>
                          {m.need.neededBy && m.need.status !== "Ready" && (
                            <span className="block text-xs text-ink-3">{t("нужно к {date}", { date: dayMonth(m.need.neededBy) })}</span>
                          )}
                        </>
                      ) : (
                        <span className="text-xs text-ink-3">—</span>
                      )}
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p className="mt-2 text-xs text-ink-3">
        {t("Годное сырьё на всех складах сейчас; бронь под задания на выпуск не вычитается.")}
        {plan.status === "Approved" && ` ${t("Статус снабжения — из реестра «Снабжение → Потребности» по всем цехам недели.")}`}
      </p>
    </section>
  );
}

/** Что предлагает мастер — одной строкой; у изменения недельного плана суть — в тексте мастера. */
function proposalWhat(p: PlanProposal, t: ReturnType<typeof useT>): string {
  const day = (iso: string | null) => (iso ? `${t(weekdayShort[weekdayIndex(iso)])} ${dayMonth(iso)}` : "");
  switch (p.kind) {
    case "DayQuantity":
      return t("{product}, {day}: {from} → {to}", { product: p.productName ?? "", day: day(p.date), from: qty(p.current ?? 0, p.unit), to: qty(p.quantity ?? 0, p.unit) });
    case "Move":
      return t("{product}: перенести {q} с {from} на {to}", { product: p.productName ?? "", q: qty(p.quantity ?? 0, p.unit), from: day(p.date), to: day(p.toDate) });
    case "Extra":
      return t("{product}, {day}: дополнительно {q}", { product: p.productName ?? "", day: day(p.date), q: qty(p.quantity ?? 0, p.unit) });
    default:
      return "";
  }
}

/** Предложения мастеров: ждут решения — сверху; начальник принимает или отклоняет, автор может отозвать. */
export function PlanProposals({ plan, onDecide }: { plan: PlanView; onDecide: (proposal: PlanProposal, accept: boolean) => void }) {
  const t = useT();
  const router = useRouter();
  const { busy, error, run } = useAction();
  const [withdrawing, setWithdrawing] = useState<string | null>(null);
  if (plan.proposals.length === 0) return null;
  const withdraw = (id: string) => {
    setWithdrawing(id);
    void run(`production/plans/proposals/${id}/withdraw`, "POST", {}, () => router.refresh());
  };
  return (
    <section id="proposals" className={card}>
      <h2 className="mb-2 flex items-center gap-2 text-sm font-semibold text-ink">
        <MessageSquare className="size-4 text-ink-3" aria-hidden /> {t("Предложения мастеров")}
      </h2>
      <ul className="divide-y divide-line">
        {plan.proposals.map((p) => (
          <li key={p.id} className="py-2.5">
            <div className="flex flex-wrap items-center gap-2">
              <ProposalStatusPill status={p.status} />
              <span className="text-xs font-medium text-ink-3">{t(proposalKindLabel[p.kind])}</span>
              <span className="text-xs text-ink-3">
                {p.authorName} · {stampRu(p.createdAt)}
              </span>
            </div>
            {proposalWhat(p, t) && <p className="mt-1 text-sm font-medium text-ink">{proposalWhat(p, t)}</p>}
            <p className={proposalWhat(p, t) ? "text-sm text-ink-2" : "mt-1 text-sm font-medium text-ink"}>{p.text}</p>
            {p.deciderName && (
              <p className="mt-1 text-xs text-ink-3">
                {t("Решил {name} {at}", { name: p.deciderName, at: stampRu(p.decidedAt) })}
                {p.decisionComment && ` — ${p.decisionComment}`}
              </p>
            )}
            {p.status === "Pending" && (plan.can.decide || p.canWithdraw) && (
              <div className="mt-2 flex flex-wrap gap-2">
                {plan.can.decide && (
                  <>
                    <button type="button" onClick={() => onDecide(p, true)} className={secondary}>
                      <Check className="size-4 text-ok" aria-hidden /> {t("Принять")}
                    </button>
                    <button type="button" onClick={() => onDecide(p, false)} className={secondary}>
                      <X className="size-4 text-bad" aria-hidden /> {t("Отклонить")}
                    </button>
                  </>
                )}
                {p.canWithdraw && (
                  <button type="button" onClick={() => withdraw(p.id)} disabled={busy} className={secondary}>
                    {busy && withdrawing === p.id ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Undo2 className="size-4" aria-hidden />} {t("Отозвать")}
                  </button>
                )}
              </div>
            )}
          </li>
        ))}
      </ul>
      <ErrorNote text={error} />
    </section>
  );
}

/** Версии плана недели и история изменений всех версий: кто, когда, что и почему. */
export function PlanHistory({ plan }: { plan: PlanView }) {
  const t = useT();
  const [all, setAll] = useState(false);
  const events = all ? plan.history : plan.history.slice(0, 15);
  return (
    <section className={card}>
      <h2 className="mb-2 flex items-center gap-2 text-sm font-semibold text-ink">
        <History className="size-4 text-ink-3" aria-hidden /> {t("Версии и история")}
      </h2>
      <ul className="mb-3 flex flex-wrap gap-2">
        {plan.versions.map((v) => (
          <li key={v.id}>
            <Link
              href={planHref(plan.weekStart, plan.departmentId, v.id)}
              aria-current={v.id === plan.id ? "page" : undefined}
              className={`inline-flex items-center gap-2 rounded-lg border px-2.5 py-1.5 text-sm ${v.id === plan.id ? "border-accent bg-accent-soft text-ink" : "border-line text-ink-2 hover:bg-muted"}`}
            >
              {t("Версия {n}", { n: v.versionNo })}
              <PlanStatusPill status={v.status} />
            </Link>
          </li>
        ))}
      </ul>
      <ol className="space-y-2">
        {events.map((e) => (
          <li key={e.id} className="rounded-lg bg-muted/40 px-3 py-2 text-sm">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3">
              <span className="font-medium text-ink">
                {t(planEventLabel[e.action] ?? e.action)} · {t("версия {n}", { n: e.versionNo })}
              </span>
              <span className="text-xs text-ink-3">
                {e.actorName} · {stampRu(e.createdAt)}
              </span>
            </div>
            {/* Составной текст сервера («…; заменяет версию 1; изменения: …») переводится по частям. */}
            <p className="text-ink-2">{e.text.split("; ").map((part) => t(part)).join("; ")}</p>
            {e.comment && <p className="mt-0.5 text-xs text-ink-3">{t("Причина: {text}", { text: e.comment })}</p>}
          </li>
        ))}
      </ol>
      {plan.history.length > events.length && (
        <button type="button" onClick={() => setAll(true)} className="mt-2 text-sm font-medium text-accent-strong hover:underline">
          {t("Показать всю историю ({n})", { n: plan.history.length })}
        </button>
      )}
    </section>
  );
}
