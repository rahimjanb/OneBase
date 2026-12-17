"use client";

import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { ArrowLeft, ArrowRight, Check, Loader2, PlayCircle, Replace, Trash2, Users } from "lucide-react";
import { Sheet } from "@/components/field/Sheet";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { dayLabel, dayTone } from "@/lib/my-department";
import { quantity } from "@/lib/procurement";
import { dayRu } from "@/lib/production";
import {
  attendanceLabel,
  attendanceOrder,
  clock,
  crewBody,
  crewProblems,
  pickOf,
  shiftPlan,
  windowFromTimes,
  windowLabel,
  type BoardWorkshop,
  type CrewPick,
  type OpenForm,
} from "@/lib/production-shifts";
import { Label, field, newKey, primary, secondary } from "../ProdKit";
import { CrewPicker } from "./CrewPicker";

export type WizardStart = { departmentId?: string; shiftNo?: number; orderId?: string };

const steps = ["Цех и смена", "Задание", "Мастер и работники", "Явка и замены", "Подтверждение"] as const;

/**
 * Открытие смены — по шагам: 1) цех, дата, номер и время смены; 2) задание дня; 3) мастер (мастер цеха — сам) и работники — вручную или
 * автоподбором; 4) явка (подсказка — табель Verifix) и замена отсутствующих; 5) проверка, причина пересечения смен (только начальник
 * производства) и подтверждение начала. Уже открытая смена цеха с тем же номером (другое задание) подставляет мастера, время и состав.
 */
export function OpenShiftWizard({ open, onClose, workshops, date, start }: { open: boolean; onClose: () => void; workshops: BoardWorkshop[]; date: string; start: WizardStart | null }) {
  const t = useT();
  const router = useRouter();
  const choices = workshops.filter((w) => w.canOpen);
  const [step, setStep] = useState(0);
  const [departmentId, setDepartmentId] = useState("");
  const [day, setDay] = useState(date);
  const [shiftNo, setShiftNo] = useState(1);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [form, setForm] = useState<OpenForm | null>(null);
  const [orderId, setOrderId] = useState("");
  const [masterId, setMasterId] = useState("");
  const [crew, setCrew] = useState<CrewPick[]>([]);
  const [replacing, setReplacing] = useState<string | null>(null);
  const [overlap, setOverlap] = useState("");
  const [line, setLine] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [key, setKey] = useState(newKey);

  // Открыли заново — с начала, с цехом, сменой и заданием, если нажали на них на доске.
  useEffect(() => {
    if (!open) return;
    setStep(0);
    setDepartmentId(start?.departmentId ?? choices[0]?.departmentId ?? "");
    setDay(date);
    setShiftNo(start?.shiftNo ?? 1);
    setOrderId(start?.orderId ?? "");
    setCrew([]);
    setOverlap("");
    setLine("");
    setConfirmed(false);
    setError(null);
    setKey(newKey());
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  useEffect(() => {
    if (!open || !departmentId) return;
    let live = true;
    setForm(null);
    bff<OpenForm>(`production/shifts/open-form?departmentId=${departmentId}&date=${day}`)
      .then((f) => {
        if (!live) return;
        setForm(f);
        setMasterId((m) => (f.masters.some((p) => p.id === m) ? m : (f.defaultMasterId ?? "")));
        setError(null);
      })
      .catch((e) => live && setError(e instanceof Error ? e.message : String(e)));
    return () => {
      live = false;
    };
  }, [open, departmentId, day]);

  const slot = form?.slots.find((s) => s.shiftNo === shiftNo) ?? null;
  // Время смены: из уже открытой смены с этим номером, иначе — по настройкам цеха.
  useEffect(() => {
    if (!form) return;
    const w = slot ?? form.windows.find((x) => x.shiftNo === shiftNo);
    if (w) {
      setFrom(clock(w.startsAt));
      setTo(clock(w.endsAt));
    }
    if (slot?.masterId && form.masters.some((p) => p.id === slot.masterId)) setMasterId(slot.masterId);
  }, [form, shiftNo, slot]);

  const times = windowFromTimes(day, from, to);
  const order = form?.orders.find((o) => o.id === orderId) ?? null;
  const selected = useMemo(() => new Set(crew.map((c) => c.key)), [crew]);
  const problems = crewProblems(crew);
  const busyPeople = crew.filter((c) => c.busy);
  const master = form?.masters.find((p) => p.id === masterId) ?? null;

  const stepProblem = (): string | null => {
    if (step === 0) return !form ? t("Загружаем цех…") : !times ? t("Укажите время начала и конца смены.") : null;
    if (step === 1) return !order ? t("Выберите задание на выпуск.") : order.openedShiftNos.includes(shiftNo) ? t("Смена {n} по этому заданию уже открыта.", { n: shiftNo }) : null;
    if (step === 2) return !masterId ? t("Назначьте мастера смены.") : crew.length === 0 ? t("Выберите работников смены.") : null;
    if (step === 3) return problems.length > 0 ? t(problems[0]) : null;
    return null;
  };

  const toggle = (c: Parameters<typeof pickOf>[0]) =>
    setCrew((list) => (list.some((x) => x.key === c.key) ? list.filter((x) => x.key !== c.key && x.replaces !== c.key) : [...list, pickOf(c)]));

  const replaceWith = (c: Parameters<typeof pickOf>[0]) => {
    if (!replacing || selected.has(c.key)) return;
    setCrew((list) => [...list, { ...pickOf(c), attendance: "Present", replaces: replacing }]);
    setReplacing(null);
  };

  const submit = async () => {
    if (!form || !times || !order) return;
    setBusy(true);
    setError(null);
    try {
      const { id } = await bff<{ id: string }>("production/shifts/open", {
        method: "POST",
        body: JSON.stringify({
          departmentId: form.departmentId,
          orderId: order.id,
          date: day,
          shiftNo,
          startsAt: times.startsAt,
          endsAt: times.endsAt,
          masterId: masterId || null,
          crew: crewBody(crew),
          confirmed,
          overlapReason: overlap.trim() || null,
          line: line.trim() || null,
          clientKey: key,
        }),
      });
      router.push(`/production/shifts/${id}`);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
      setBusy(false);
    }
  };

  const problem = stepProblem();
  const footer = (
    <div className="flex flex-wrap items-center justify-between gap-2">
      <button type="button" onClick={() => (step === 0 ? onClose() : setStep(step - 1))} className={secondary}>
        {step === 0 ? t("Закрыть") : (
          <>
            <ArrowLeft className="size-4" aria-hidden /> {t("Назад")}
          </>
        )}
      </button>
      {step < steps.length - 1 ? (
        <button type="button" onClick={() => setStep(step + 1)} disabled={!!problem} title={problem ?? undefined} className={primary}>
          {t("Далее")} <ArrowRight className="size-4" aria-hidden />
        </button>
      ) : (
        <button type="button" onClick={() => void submit()} disabled={busy || !confirmed || (busyPeople.length > 0 && !overlap.trim())} className={primary}>
          {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <PlayCircle className="size-4" aria-hidden />} {t("Открыть смену")}
        </button>
      )}
    </div>
  );

  return (
    <Sheet open={open} onClose={onClose} title={t("Открыть смену")} subtitle={form ? `${form.departmentName} · ${dayRu(day)} · ${t("смена {n}", { n: shiftNo })}` : undefined} size="xl" footer={footer}>
      <ol className="mb-4 flex flex-wrap gap-1.5" aria-label={t("Шаги")}>
        {steps.map((s, i) => (
          <li key={s}>
            <button
              type="button"
              onClick={() => i < step && setStep(i)}
              disabled={i > step}
              aria-current={i === step ? "step" : undefined}
              className={`inline-flex h-8 items-center gap-1.5 rounded-full border px-3 text-xs font-medium ${
                i === step ? "border-accent bg-accent text-white" : i < step ? "border-ok/40 bg-ok-soft text-ok" : "border-line text-ink-3"
              }`}
            >
              {i < step ? <Check className="size-3.5" aria-hidden /> : <span className="tabular-nums">{i + 1}</span>} {t(s)}
            </button>
          </li>
        ))}
      </ol>

      {step === 0 && (
        <div className="space-y-4">
          <div className="grid gap-3 sm:grid-cols-2">
            <label className="block">
              <Label>{t("Цех")}</Label>
              <select value={departmentId} onChange={(e) => setDepartmentId(e.target.value)} className={field}>
                {choices.map((w) => (
                  <option key={w.departmentId} value={w.departmentId}>
                    {w.name}
                  </option>
                ))}
              </select>
            </label>
            <label className="block">
              <Label>{t("Дата смены")}</Label>
              <input type="date" value={day} onChange={(e) => e.target.value && setDay(e.target.value)} className={field} />
            </label>
          </div>
          {form && (
            <>
              <div>
                <Label>{t("Смена")}</Label>
                <div className="flex flex-wrap gap-2">
                  {form.windows.map((w) => (
                    <button
                      key={w.shiftNo}
                      type="button"
                      onClick={() => setShiftNo(w.shiftNo)}
                      aria-pressed={shiftNo === w.shiftNo}
                      className={`rounded-xl border px-3 py-2 text-left text-sm ${shiftNo === w.shiftNo ? "border-accent bg-accent-soft" : "border-line hover:bg-muted"}`}
                    >
                      <span className="block font-semibold text-ink">{t("смена {n}", { n: w.shiftNo })}</span>
                      <span className="block text-xs tabular-nums text-ink-3">{windowLabel(w.startsAt, w.endsAt)}</span>
                    </button>
                  ))}
                </div>
              </div>
              <div className="grid max-w-sm grid-cols-2 gap-3">
                <label className="block">
                  <Label>{t("Начало")}</Label>
                  <input type="time" value={from} onChange={(e) => setFrom(e.target.value)} className={field} />
                </label>
                <label className="block">
                  <Label>{t("Конец")}</Label>
                  <input type="time" value={to} onChange={(e) => setTo(e.target.value)} className={field} />
                </label>
              </div>
              <p className="text-xs text-ink-3">{t("Время смены — по настройкам цеха; конец раньше начала — смена заканчивается на следующий день. По нему проверяются пересечения смен.")}</p>
              {slot && (
                <p className="rounded-xl border border-accent/30 bg-accent-soft px-3 py-2 text-sm text-ink">
                  {t("Смена {n} цеха уже открыта ({number}) — это та же смена: мастер, время и состав подставятся.", { n: shiftNo, number: slot.number })}
                </p>
              )}
            </>
          )}
        </div>
      )}

      {step === 1 && form && (
        <div className="space-y-2">
          {form.orders.length === 0 ? (
            <p className="rounded-xl border border-dashed border-line px-4 py-6 text-center text-sm text-ink-3">
              {t("У цеха нет выпущенных заданий — выпустите задание из дневного плана или в «Заданиях».")}
            </p>
          ) : (
            form.orders.map((o) => {
              const taken = o.openedShiftNos.includes(shiftNo);
              const plan = shiftPlan(o.shifts, shiftNo);
              return (
                <label key={o.id} className={`flex cursor-pointer items-start gap-3 rounded-xl border px-3 py-2.5 ${orderId === o.id ? "border-accent bg-accent-soft" : "border-line hover:bg-muted/60"} ${taken ? "opacity-60" : ""}`}>
                  <input type="radio" name="order" checked={orderId === o.id} onChange={() => setOrderId(o.id)} disabled={taken} className="mt-1 size-4 accent-[var(--color-accent)]" />
                  <span className="min-w-0 flex-1">
                    <span className="flex flex-wrap items-center gap-x-2">
                      <span className="font-medium text-ink">{o.productName}</span>
                      <span className="text-xs tabular-nums text-ink-3">{o.number}</span>
                      {o.plannedDate !== day && <span className="rounded bg-warn-soft px-1.5 py-0.5 text-[11px] text-warn">{t("на {date}", { date: dayRu(o.plannedDate) })}</span>}
                    </span>
                    <span className="block text-xs tabular-nums text-ink-2">
                      {t("План задания: {q}", { q: `${quantity(o.plannedQty)} ${t(o.unit)}` })}
                      {plan !== null && ` · ${t("план смены {n}: {q}", { n: shiftNo, q: `${quantity(plan)} ${t(o.unit)}` })}`}
                    </span>
                    {taken && <span className="block text-xs text-ink-3">{t("Смена {n} по этому заданию уже открыта.", { n: shiftNo })}</span>}
                  </span>
                </label>
              );
            })
          )}
        </div>
      )}

      {step === 2 && form && (
        <div className="space-y-4">
          <label className="block max-w-md">
            <Label>{t("Мастер смены")}</Label>
            <select value={masterId} onChange={(e) => setMasterId(e.target.value)} disabled={!form.canPickMaster} className={field}>
              {!masterId && <option value="">{t("Не выбран")}</option>}
              {form.masters.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
            {!form.canPickMaster && <span className="mt-1 block text-xs text-ink-3">{t("Мастер цеха открывает смену на себя; другого мастера назначает начальник производства.")}</span>}
          </label>
          {slot && slot.crew.length > 0 && (
            <button
              type="button"
              onClick={() =>
                setCrew(slot.crew.map((c) => ({
                  key: c.employeeId ? `e:${c.employeeId}` : `u:${c.userId}`,
                  employeeId: c.employeeId,
                  userId: c.userId,
                  name: c.name,
                  position: c.position,
                  day: null,
                  attendance: c.attendance,
                  auto: false,
                  replaces: null,
                  busy: null,
                })))
              }
              className={secondary}
            >
              <Users className="size-4" aria-hidden /> {t("Подставить состав смены {number} ({n} чел.)", { number: slot.number, n: slot.crew.length })}
            </button>
          )}
          <div className="flex items-center justify-between gap-2">
            <h3 className="text-sm font-semibold text-ink">{t("Работники смены")}</h3>
            <span className="text-xs tabular-nums text-ink-3">{t("Выбрано: {n}", { n: crew.length })}</span>
          </div>
          {times && (
            <CrewPicker
              multi
              query={{ departmentId: form.departmentId, date: day, shiftNo, startsAt: times.startsAt, endsAt: times.endsAt, orderId }}
              selected={selected}
              onToggle={toggle}
              onAuto={(items) => setCrew(items.map((c) => pickOf(c, true)))}
            />
          )}
        </div>
      )}

      {step === 3 && (
        <div className="space-y-3">
          <p className="text-sm text-ink-2">{t("Отметьте, кто на месте. Подсказка — табель Verifix; отсутствующего можно заменить другим работником.")}</p>
          <ul className="divide-y divide-line rounded-xl border border-line">
            {crew.map((c) => {
              const replacedBy = crew.find((x) => x.replaces === c.key);
              const replaces = c.replaces ? crew.find((x) => x.key === c.replaces) : null;
              return (
                <li key={c.key} className="flex flex-wrap items-center gap-2 px-3 py-2.5">
                  <span className="min-w-0 flex-1">
                    <span className="flex flex-wrap items-center gap-2">
                      <span className="font-medium text-ink">{c.name}</span>
                      {c.day && <span className={`rounded px-1.5 py-0.5 text-[11px] font-semibold ${dayTone[c.day]}`}>{t(dayLabel[c.day])}</span>}
                      {c.auto && <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[11px] font-semibold text-accent-strong">{t("автоподбор")}</span>}
                    </span>
                    <span className="block text-xs text-ink-3">
                      {c.position}
                      {replaces && ` · ${t("заменяет: {name}", { name: replaces.name })}`}
                      {replacedBy && ` · ${t("заменён: {name}", { name: replacedBy.name })}`}
                    </span>
                  </span>
                  <span className="inline-flex rounded-lg border border-line p-0.5" role="group" aria-label={t("Явка: {name}", { name: c.name })}>
                    {attendanceOrder.map((a) => (
                      <button
                        key={a}
                        type="button"
                        onClick={() => setCrew((list) => list.map((x) => (x.key === c.key ? { ...x, attendance: a } : x)).filter((x) => a === "Absent" || x.replaces !== c.key))}
                        aria-pressed={c.attendance === a}
                        disabled={!!c.replaces && a === "Absent"}
                        className={`h-8 rounded-md px-2.5 text-xs font-medium ${c.attendance === a ? (a === "Absent" ? "bg-bad text-white" : a === "Late" ? "bg-warn text-white" : "bg-ok text-white") : "text-ink-2 hover:bg-muted"} disabled:opacity-40`}
                      >
                        {t(attendanceLabel[a])}
                      </button>
                    ))}
                  </span>
                  {c.attendance === "Absent" && !replacedBy && (
                    <button type="button" onClick={() => setReplacing(c.key)} className={`${secondary} h-8 text-xs`}>
                      <Replace className="size-3.5" aria-hidden /> {t("Заменить")}
                    </button>
                  )}
                  <button type="button" onClick={() => setCrew((list) => list.filter((x) => x.key !== c.key && x.replaces !== c.key))} aria-label={t("Убрать из смены: {name}", { name: c.name })}
                    className="grid size-8 place-items-center rounded-lg text-ink-3 hover:text-bad">
                    <Trash2 className="size-4" aria-hidden />
                  </button>
                </li>
              );
            })}
          </ul>
          {problems.length > 0 && (
            <ul className="list-disc space-y-0.5 pl-5 text-sm text-warn">
              {problems.map((p) => (
                <li key={p}>{t(p)}</li>
              ))}
            </ul>
          )}
          {replacing && form && times && (
            <div className="rounded-xl border border-accent/30 p-3">
              <div className="mb-2 flex items-center justify-between gap-2">
                <h3 className="text-sm font-semibold text-ink">{t("Кем заменить: {name}", { name: crew.find((x) => x.key === replacing)?.name ?? "" })}</h3>
                <button type="button" onClick={() => setReplacing(null)} className={`${secondary} h-8 text-xs`}>
                  {t("Отмена")}
                </button>
              </div>
              <CrewPicker multi={false} query={{ departmentId: form.departmentId, date: day, shiftNo, startsAt: times.startsAt, endsAt: times.endsAt, orderId }} selected={selected} onToggle={replaceWith} />
            </div>
          )}
        </div>
      )}

      {step === 4 && form && order && times && (
        <div className="space-y-4">
          <dl className="grid gap-x-6 gap-y-2 rounded-xl border border-line p-4 text-sm sm:grid-cols-2">
            <div><dt className="text-xs text-ink-3">{t("Цех")}</dt><dd className="text-ink">{form.departmentName}</dd></div>
            <div><dt className="text-xs text-ink-3">{t("Смена")}</dt><dd className="tabular-nums text-ink">{dayRu(day)} · {t("смена {n}", { n: shiftNo })} · {windowLabel(times.startsAt, times.endsAt)}</dd></div>
            <div><dt className="text-xs text-ink-3">{t("Задание")}</dt><dd className="text-ink">{order.number} · {order.productName}</dd></div>
            <div><dt className="text-xs text-ink-3">{t("Мастер смены")}</dt><dd className="text-ink">{master?.name ?? "—"}</dd></div>
            <div className="sm:col-span-2">
              <dt className="text-xs text-ink-3">{t("Состав")}</dt>
              <dd className="tabular-nums text-ink">
                {t("{n} чел.: на месте {p}, опоздали {l}, отсутствуют {a}", {
                  n: crew.length,
                  p: crew.filter((c) => c.attendance === "Present").length,
                  l: crew.filter((c) => c.attendance === "Late").length,
                  a: crew.filter((c) => c.attendance === "Absent").length,
                })}
              </dd>
            </div>
          </dl>
          {busyPeople.length > 0 && (
            <div className="rounded-xl border border-warn/40 bg-warn-soft p-3">
              <p className="text-sm font-medium text-ink">{t("В это время уже в другой смене:")}</p>
              <ul className="mt-1 list-disc pl-5 text-sm text-ink">
                {busyPeople.map((c) => (
                  <li key={c.key}>
                    {c.name} — {c.busy!.number} ({c.busy!.departmentName}, {windowLabel(c.busy!.startsAt, c.busy!.endsAt)})
                  </li>
                ))}
              </ul>
              <label className="mt-2 block">
                <Label>{t("Причина пересечения смен")}</Label>
                <textarea value={overlap} onChange={(e) => setOverlap(e.target.value)} maxLength={500} rows={2} placeholder={t("Например: помогает на упаковке два часа")}
                  className="w-full rounded-lg border border-line bg-surface px-3 py-2 text-sm" />
              </label>
            </div>
          )}
          <label className="block max-w-md">
            <Label optional>{t("Линия")}</Label>
            <input value={line} onChange={(e) => setLine(e.target.value)} maxLength={100} placeholder={t("Например: линия 1")} className={field} />
          </label>
          <label className="flex items-start gap-3 rounded-xl border border-line p-3 text-sm text-ink">
            <input type="checkbox" checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} className="mt-0.5 size-5 accent-[var(--color-accent)]" />
            <span>{t("Подтверждаю начало смены: состав и явка проверены")}</span>
          </label>
        </div>
      )}

      <div className="mt-3">
        <ErrorNote text={error} />
        {problem && step < steps.length - 1 && <p className="mt-2 text-xs text-ink-3">{problem}</p>}
      </div>
    </Sheet>
  );
}
