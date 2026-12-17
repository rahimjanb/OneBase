"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ArrowRightLeft, Factory, Loader2, Lock, MessageSquarePlus, Save, Users } from "lucide-react";
import { Sheet } from "@/components/field/Sheet";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { parseNumber, quantity } from "@/lib/procurement";
import { productionOrderStatusLabel } from "@/lib/production";
import { dayMonth, reasonNeeded, sum, unitDigits, validQuantity, weekdayIndex, weekdayLong, weekdayShort, type PlanView } from "@/lib/production-plan";
import { field, primary, secondary } from "../ProdKit";
import type { CellTarget } from "./PlanGrid";
import { numberText, qty, ReasonField, textarea, useAction } from "./plan-kit";

/**
 * День плана по продукту: начальник производства меняет объём дня (0 — убрать день) и переносит часть на другой день; начальник и мастер
 * делят день по сменам и создают задание на выпуск; мастер предлагает другое количество или перенос (решает начальник). День с заданием
 * в работе не меняют. В утверждённом плане сегодняшний и прошедшие дни и дни с заданием меняют только с причиной.
 */
export function DayDialog({ plan, target, onClose }: { plan: PlanView; target: CellTarget; onClose: () => void }) {
  const t = useT();
  const router = useRouter();
  const { busy, error, setError, run } = useAction();
  const day = target.extra ?? target.line?.days.find((d) => d.date === target.date) ?? null;
  const unit = target.line?.unit ?? target.extra?.unit ?? null;
  const product = target.line?.productName ?? target.extra?.productName ?? "";
  const key = target.line ? { lineKey: target.line.key, dayKey: null } : { lineKey: null, dayKey: target.extra?.key ?? null };
  const others = plan.days.filter((d) => d !== target.date);
  const digits = unitDigits(unit);
  const hint = digits === 0 ? t("целое число") : t("до трёх знаков после запятой");

  const [amount, setAmount] = useState(numberText(day?.quantity ?? null));
  const [reason, setReason] = useState("");
  const [moveQty, setMoveQty] = useState("");
  const [moveTo, setMoveTo] = useState(others.find((d) => d > target.date) ?? others[0] ?? "");
  const [shifts, setShifts] = useState(() =>
    Array.from({ length: plan.shiftsPerDay }, (_, i) => numberText(day?.shifts.find((s) => s.shiftNo === i + 1)?.quantity ?? null)),
  );
  const [mode, setMode] = useState<"quantity" | "move">("quantity");
  const [proposeQty, setProposeQty] = useState("");
  const [proposeTo, setProposeTo] = useState(moveTo);
  const [text, setText] = useState("");

  const done = () => {
    onClose();
    router.refresh();
  };
  const dayLabel = (date: string) => `${t(weekdayShort[weekdayIndex(date)])} ${dayMonth(date)}`;
  const editDays = plan.can.days && !day?.locked;
  const needReason = (date: string) => reasonNeeded(plan.status, date, plan.today, !!day?.order);

  const save = (e: React.FormEvent) => {
    e.preventDefault();
    const n = parseNumber(amount);
    if (!validQuantity(n, unit, true)) return setError(t("Количество — не меньше нуля, {hint}.", { hint }));
    if (needReason(target.date) && !reason.trim()) return setError(t("Напишите причину: день уже наступил или по нему есть задание на выпуск."));
    void run(`production/plans/${plan.id}/days`, "PUT", { cells: [{ ...key, date: target.date, quantity: n }], reason: reason.trim() || null, version: plan.version }, done);
  };

  const move = () => {
    const n = parseNumber(moveQty);
    if (!day || !validQuantity(n, unit) || (n ?? 0) > day.quantity) return setError(t("Перенести можно от {min} до {max}.", { min: digits === 0 ? "1" : "0,001", max: qty(day?.quantity ?? 0, unit) }));
    if (!moveTo) return setError(t("Выберите день, куда перенести."));
    if ((needReason(target.date) || needReason(moveTo)) && !reason.trim()) return setError(t("Напишите причину: затронут сегодняшний или прошедший день или день с заданием."));
    void run(`production/plans/${plan.id}/days/move`, "POST", { ...key, from: target.date, to: moveTo, quantity: n, reason: reason.trim() || null, version: plan.version }, done);
  };

  const saveShifts = (e: React.FormEvent) => {
    e.preventDefault();
    if (!day) return;
    const values = shifts.map((s) => (s.trim() === "" ? 0 : parseNumber(s)));
    if (values.some((v) => !validQuantity(v, unit, true))) return setError(t("Количество смены — не меньше нуля, {hint}.", { hint }));
    void run(`production/plans/days/${day.id}/shifts`, "PUT", { shifts: values.map((v, i) => ({ shiftNo: i + 1, quantity: v })), version: plan.version }, done);
  };

  const createOrder = () => {
    if (!day) return;
    void run<{ id: string }>(`production/plans/days/${day.id}/order`, "POST", {}, (r) => router.push(`/production/orders/${r.id}`));
  };

  const propose = (e: React.FormEvent) => {
    e.preventDefault();
    const n = parseNumber(proposeQty);
    if (!text.trim()) return setError(t("Напишите, почему предлагаете изменение."));
    if (mode === "quantity") {
      if (!validQuantity(n, unit, true)) return setError(t("Количество — не меньше нуля, {hint}.", { hint }));
      void run(`production/plans/${plan.id}/proposals`, "POST", { kind: "DayQuantity", ...key, date: target.date, quantity: n, text: text.trim() }, done);
    } else {
      if (!day || !validQuantity(n, unit) || (n ?? 0) > day.quantity) return setError(t("Перенести можно от {min} до {max}.", { min: digits === 0 ? "1" : "0,001", max: qty(day?.quantity ?? 0, unit) }));
      void run(`production/plans/${plan.id}/proposals`, "POST", { kind: "Move", ...key, date: target.date, toDate: proposeTo, quantity: n, text: text.trim() }, done);
    }
  };

  const shiftValues = shifts.map((s) => (s.trim() === "" ? 0 : (parseNumber(s) ?? 0)));
  const shiftSum = sum(shiftValues);

  return (
    <Sheet open onClose={onClose} title={`${product} · ${t(weekdayLong[weekdayIndex(target.date)])} ${dayMonth(target.date)}`} subtitle={`${plan.number} · ${plan.departmentName}`}>
      <div className="space-y-5">
        <dl className="grid grid-cols-2 gap-3 rounded-xl bg-muted/50 px-3 py-2.5 text-sm">
          <div>
            <dt className="text-xs text-ink-3">{t("План дня")}</dt>
            <dd className="font-semibold tabular-nums text-ink">{day ? qty(day.quantity, unit) : t("нет")}</dd>
          </div>
          <div>
            <dt className="text-xs text-ink-3">{t("Задание на выпуск")}</dt>
            <dd className="text-ink">
              {day?.order ? (
                <Link href={`/production/orders/${day.order.id}`} className="font-medium text-accent-strong hover:underline">
                  {day.order.number} · {t(productionOrderStatusLabel[day.order.status])}
                </Link>
              ) : (
                t("нет")
              )}
              {day?.order?.fact !== null && day?.order?.fact !== undefined && <span className="block text-xs text-ink-3">{t("факт {q}", { q: qty(day.order.fact, unit) })}</span>}
            </dd>
          </div>
        </dl>

        {day?.locked && (
          <p className="flex items-start gap-2 rounded-lg bg-warn-soft px-3 py-2 text-sm text-ink">
            <Lock className="mt-0.5 size-4 shrink-0 text-warn" aria-hidden />
            {t("По дню есть задание на выпуск в работе — объём дня не меняют.")}
          </p>
        )}

        {editDays && (
          <section className="space-y-3">
            <h3 className="text-sm font-semibold text-ink">{t("Объём дня")}</h3>
            <form id="pd-save" onSubmit={save} className="flex items-end gap-2">
              <label className="min-w-0 flex-1">
                <span className="mb-1.5 block text-xs text-ink-3">
                  {t("Количество, {unit}", { unit: unit ?? "" })} · {hint}
                </span>
                <input value={amount} onChange={(e) => setAmount(e.target.value)} inputMode="decimal" className={field} autoFocus />
              </label>
              <button type="submit" disabled={busy} className={primary}>
                {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Save className="size-4" aria-hidden />} {t("Сохранить")}
              </button>
            </form>
            {day && day.quantity > 0 && others.length > 0 && (
              <div className="flex flex-wrap items-end gap-2">
                <label className="w-32">
                  <span className="mb-1.5 block text-xs text-ink-3">{t("Перенести")}</span>
                  <input value={moveQty} onChange={(e) => setMoveQty(e.target.value)} inputMode="decimal" className={field} placeholder={quantity(day.quantity)} />
                </label>
                <label className="min-w-32 flex-1">
                  <span className="mb-1.5 block text-xs text-ink-3">{t("на день")}</span>
                  <select value={moveTo} onChange={(e) => setMoveTo(e.target.value)} className={field}>
                    {others.map((d) => (
                      <option key={d} value={d}>
                        {dayLabel(d)}
                      </option>
                    ))}
                  </select>
                </label>
                <button type="button" onClick={move} disabled={busy} className={secondary}>
                  <ArrowRightLeft className="size-4" aria-hidden /> {t("Перенести")}
                </button>
              </div>
            )}
            <ReasonField
              value={reason}
              onChange={setReason}
              required={needReason(target.date)}
              hint={plan.status === "Approved" ? t("Обязательна для сегодняшнего и прошедших дней и дней с заданием на выпуск.") : undefined}
            />
          </section>
        )}

        {plan.can.shifts && day && (
          <section className="space-y-3 border-t border-line pt-4">
            <h3 className="flex items-center gap-2 text-sm font-semibold text-ink">
              <Users className="size-4 text-ink-3" aria-hidden /> {t("По сменам")}
            </h3>
            <form id="pd-shifts" onSubmit={saveShifts} className="space-y-2">
              <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                {shifts.map((value, i) => (
                  <label key={i}>
                    <span className="mb-1 block text-xs text-ink-3">{t("Смена {n}", { n: i + 1 })}</span>
                    <input
                      value={value}
                      onChange={(e) => setShifts((list) => list.map((x, j) => (j === i ? e.target.value : x)))}
                      inputMode="decimal"
                      className={field}
                    />
                  </label>
                ))}
              </div>
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className={`text-xs tabular-nums ${Math.abs(shiftSum - day.quantity) > 0.0005 ? "text-warn" : "text-ink-3"}`}>
                  {t("По сменам {a} из {b}", { a: quantity(shiftSum), b: qty(day.quantity, unit) })}
                </span>
                <button type="submit" disabled={busy} className={secondary}>
                  <Save className="size-4" aria-hidden /> {t("Сохранить смены")}
                </button>
              </div>
            </form>
          </section>
        )}

        {plan.can.createOrders && plan.status === "Approved" && day && day.quantity > 0 && !day.order && (
          <section className="space-y-2 border-t border-line pt-4">
            <p className="text-sm text-ink-2">{t("Задание на выпуск по дню — черновик на {q}: мастер выпускает его, и склад выдаёт сырьё.", { q: qty(day.quantity, unit) })}</p>
            <button type="button" onClick={createOrder} disabled={busy} className={primary}>
              <Factory className="size-4" aria-hidden /> {t("Создать задание на выпуск")}
            </button>
          </section>
        )}

        {plan.can.propose && (
          <section className="space-y-3 border-t border-line pt-4">
            <h3 className="flex items-center gap-2 text-sm font-semibold text-ink">
              <MessageSquarePlus className="size-4 text-ink-3" aria-hidden /> {t("Предложить изменение")}
            </h3>
            <div className="flex gap-1 rounded-lg bg-muted p-1 text-sm" role="tablist">
              {(["quantity", "move"] as const).map((m) => (
                <button
                  key={m}
                  type="button"
                  role="tab"
                  aria-selected={mode === m}
                  disabled={m === "move" && (!day || day.quantity <= 0)}
                  onClick={() => setMode(m)}
                  className={`flex-1 rounded-md px-2 py-1.5 disabled:opacity-50 ${mode === m ? "bg-surface font-medium text-ink shadow-sm" : "text-ink-2"}`}
                >
                  {m === "quantity" ? t("Другое количество") : t("Перенос на другой день")}
                </button>
              ))}
            </div>
            <form id="pd-propose" onSubmit={propose} className="space-y-2">
              <div className="flex flex-wrap gap-2">
                <label className="w-36">
                  <span className="mb-1 block text-xs text-ink-3">{mode === "quantity" ? t("Количество, {unit}", { unit: unit ?? "" }) : t("Перенести")}</span>
                  <input value={proposeQty} onChange={(e) => setProposeQty(e.target.value)} inputMode="decimal" className={field} />
                </label>
                {mode === "move" && (
                  <label className="min-w-32 flex-1">
                    <span className="mb-1 block text-xs text-ink-3">{t("на день")}</span>
                    <select value={proposeTo} onChange={(e) => setProposeTo(e.target.value)} className={field}>
                      {others.map((d) => (
                        <option key={d} value={d}>
                          {dayLabel(d)}
                        </option>
                      ))}
                    </select>
                  </label>
                )}
              </div>
              <textarea value={text} onChange={(e) => setText(e.target.value)} maxLength={2000} className={textarea} placeholder={t("Почему так лучше")} />
              <div className="flex justify-end">
                <button type="submit" disabled={busy} className={secondary}>
                  {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Отправить начальнику производства")}
                </button>
              </div>
            </form>
          </section>
        )}

        <ErrorNote text={error} />
      </div>
    </Sheet>
  );
}
