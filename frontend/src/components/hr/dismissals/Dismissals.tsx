"use client";

import { useState } from "react";
import { Loader2 } from "lucide-react";
import { button, danger, field, primary } from "@/components/ai/form";
import { Badge, ErrorText, useAction } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import { dayText, eventLabel, myDepartmentApi, reasonLabel, requestStatusLabel, requestStatusTone, type DismissalList, type DismissalRow } from "@/lib/my-department";

type Filter = "open" | "closed" | "all";

const verifixStatus: Record<string, string> = { W: "работает", D: "уволен в Verifix", U: "не принят" };
const stamp = (iso: string) => new Date(iso).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" });

/**
 * Заявки на увольнение для HR: открытые (поданы и в работе), решённые, все. HR берёт заявку в работу, согласует (комментарий по желанию) или
 * отклоняет (причина обязательна); руководитель видит заявки своих отделов и может отозвать до решения. В каждой строке — история и где сейчас
 * сотрудник в Verifix: OneBase сотрудника не увольняет.
 */
export function Dismissals({ initial }: { initial: DismissalList }) {
  const t = useT();
  const [filter, setFilter] = useState<Filter>("open");
  const [list, setList] = useState(initial);
  const [decision, setDecision] = useState<{ id: string; approve: boolean; comment: string } | null>(null);
  const { busy, error, run } = useAction();
  const load = (next: Filter) => {
    setFilter(next);
    run("load", async () => setList(await myDepartmentApi.dismissals(next === "all" ? undefined : next)));
  };
  const replace = (row: DismissalRow) => setList((l) => ({ ...l, rows: l.rows.map((r) => (r.id === row.id ? row : r)) }));

  return (
    <div className="space-y-4">
      <div role="tablist" className="flex gap-1 border-b border-line">
        {(
          [
            ["open", "Ждут решения"],
            ["closed", "Решённые"],
            ["all", "Все"],
          ] as const
        ).map(([key, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={filter === key}
            onClick={() => load(key)}
            className={`-mb-px flex h-10 items-center border-b-2 px-3 text-[14px] font-medium ${filter === key ? "border-accent text-ink" : "border-transparent text-ink-2 hover:text-ink"}`}
          >
            {t(label)}
          </button>
        ))}
      </div>
      <ErrorText error={error} />
      {busy === "load" ? (
        <p className="text-sm text-ink-3">{t("Загрузка…")}</p>
      ) : list.rows.length === 0 ? (
        <p className="rounded-xl border border-dashed border-line p-6 text-center text-sm text-ink-3">{t("Заявок нет.")}</p>
      ) : (
        <ul className="space-y-3">
          {list.rows.map((r) => (
            <li key={r.id} className="rounded-xl border border-line bg-surface p-4 text-sm">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <span className="font-semibold text-ink">
                    № {r.number} · {r.employeeName}
                  </span>
                  <span className="text-ink-2">
                    {" "}
                    — {r.position ?? "—"}, {t(r.department)}
                  </span>
                </div>
                <Badge className={requestStatusTone[r.status]}>{t(requestStatusLabel[r.status])}</Badge>
              </div>
              <div className="mt-1 text-xs text-ink-3">
                {r.createdBy ?? "—"} · {stamp(r.createdAt)}
                {r.desiredDate && ` · ${t("желаемая дата")} ${dayText(r.desiredDate)}`}
                {r.employeeStatus && ` · Verifix: ${t(verifixStatus[r.employeeStatus] ?? r.employeeStatus)}`}
                {r.reviewer && ` · ${t("рассматривает")}: ${r.reviewer}`}
                {r.replacementNumber !== null && ` · ${t("заявка на замену № {n}", { n: r.replacementNumber })}`}
              </div>
              <p className="mt-1 font-medium text-ink-2">{t(reasonLabel(r.reasonKind))}</p>
              <p className="mt-0.5 whitespace-pre-line text-ink-2">{r.reason}</p>
              {r.comment && (
                <p className="mt-1 text-ink-2">
                  <span className="text-ink-3">{t("Комментарий руководителя")}:</span> {r.comment}
                </p>
              )}
              {r.decidedAt && (
                <p className="mt-1 text-xs text-ink-2">
                  {t("Решение")}: {r.decidedBy ?? "—"}, {stamp(r.decidedAt)}
                  {r.decisionComment && ` — ${r.decisionComment}`}
                </p>
              )}
              {(r.canReview || r.canDecide || r.canCancel) && (
                <div className="mt-2 flex flex-wrap gap-2">
                  {r.canReview && (
                    <button className={button} disabled={!!busy} onClick={() => run(`r-${r.id}`, async () => replace(await myDepartmentApi.review(r.id)))}>
                      {busy === `r-${r.id}` && <Loader2 className="size-4 animate-spin" />}
                      {t("Взять в работу")}
                    </button>
                  )}
                  {r.canDecide && (
                    <>
                      <button className={primary} disabled={!!busy} onClick={() => setDecision({ id: r.id, approve: true, comment: "" })}>
                        {t("Согласовать")}
                      </button>
                      <button className={button} disabled={!!busy} onClick={() => setDecision({ id: r.id, approve: false, comment: "" })}>
                        {t("Отклонить")}
                      </button>
                    </>
                  )}
                  {r.canCancel && (
                    <button
                      className={danger}
                      disabled={!!busy}
                      onClick={() =>
                        run(`c-${r.id}`, async () => {
                          await myDepartmentApi.cancelDismissal(r.id);
                          setList(await myDepartmentApi.dismissals(filter === "all" ? undefined : filter));
                        })
                      }
                    >
                      {t("Отозвать")}
                    </button>
                  )}
                </div>
              )}
              {decision?.id === r.id && (
                <div className="mt-2 flex flex-wrap gap-2">
                  <input
                    className={`${field} max-w-md`}
                    placeholder={decision.approve ? t("Комментарий (необязательно)") : t("Причина отказа (обязательно)")}
                    value={decision.comment}
                    onChange={(e) => setDecision({ ...decision, comment: e.target.value })}
                    maxLength={1000}
                  />
                  <button
                    className={decision.approve ? primary : danger}
                    disabled={!!busy || (!decision.approve && !decision.comment.trim())}
                    onClick={() =>
                      run(`d-${r.id}`, async () => {
                        replace(decision.approve ? await myDepartmentApi.approve(r.id, decision.comment || null) : await myDepartmentApi.reject(r.id, decision.comment));
                        setDecision(null);
                      })
                    }
                  >
                    {busy === `d-${r.id}` && <Loader2 className="size-4 animate-spin" />}
                    {decision.approve ? t("Согласовать") : t("Отклонить")}
                  </button>
                  <button className={button} onClick={() => setDecision(null)}>
                    {t("Отмена")}
                  </button>
                  {decision.approve && <p className="w-full text-xs text-ink-3">{t("Согласование не увольняет сотрудника: увольнение оформляется в кадровой системе.")}</p>}
                </div>
              )}
              {r.history.length > 0 && (
                <details className="mt-2">
                  <summary className="cursor-pointer text-xs text-ink-3 hover:text-ink-2">{t("История ({n})", { n: r.history.length })}</summary>
                  <ol className="mt-1.5 space-y-1 border-l border-line pl-3 text-xs">
                    {r.history.map((e, i) => (
                      <li key={i} className="text-ink-2">
                        <span className="tabular-nums text-ink-3">{stamp(e.at)}</span> · {t(eventLabel(e))}
                        {e.actor && ` · ${e.actor}`}
                        {e.comment && <span className="text-ink-3"> — {e.comment}</span>}
                      </li>
                    ))}
                  </ol>
                </details>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
