"use client";

import { useEffect, useState } from "react";
import { Clock3, Loader2, Plus, Replace, Snowflake, Trash2, UserPlus, Users } from "lucide-react";
import { Sheet } from "@/components/field/Sheet";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { dayLabel, dayTone } from "@/lib/my-department";
import { parseNumber, quantity, stampRu } from "@/lib/procurement";
import type { Named } from "@/lib/production";
import {
  attendanceFromDay,
  attendanceLabel,
  attendanceOrder,
  attendanceTone,
  clock,
  downtimeReasonLabel,
  downtimeReasons,
  minutesText,
  timeInShift,
  windowLabel,
  type Attendance,
  type Candidate,
  type CrewView,
  type DowntimeReason,
  type OpenForm,
  type ShiftOps,
} from "@/lib/production-shifts";
import { Label, field, primary, secondary } from "../ProdKit";
import { CrewPicker } from "./CrewPicker";

const area = "w-full rounded-lg border border-line bg-surface px-3 py-2.5 text-sm text-ink focus:border-accent focus:outline-none";
const message = (e: unknown) => (e instanceof Error ? e.message : String(e));

/**
 * Состав открытой смены: явка (подсказка — табель Verifix), замена отсутствующего, добавить и убрать работника. Ведут мастер смены и начальник
 * производства; закрытая смена — только просмотр (исправления — корректировкой). Каждое изменение — в истории смены.
 */
export function CrewPanel({ shiftId, ops, onChanged }: { shiftId: string; ops: ShiftOps; onChanged: () => Promise<void> }) {
  const t = useT();
  const editable = ops.canCrew && !ops.frozen;
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [adding, setAdding] = useState<{ replaces: CrewView | null } | null>(null);
  const [chosen, setChosen] = useState<Candidate | null>(null);
  const [attendance, setAttendance] = useState<Attendance>("Present");
  const [overlap, setOverlap] = useState("");
  const s = ops.summary;

  const run = async (key: string, work: () => Promise<unknown>) => {
    setBusy(key);
    setError(null);
    try {
      await work();
      await onChanged();
      return true;
    } catch (e) {
      setError(message(e));
      return false;
    } finally {
      setBusy(null);
    }
  };

  const mark = (c: CrewView, a: Attendance) =>
    void run(c.id, () => bff(`production/shifts/${shiftId}/crew/${c.id}`, { method: "PUT", body: JSON.stringify({ attendance: a, comment: c.comment }) }));
  const remove = (c: CrewView) => void run(c.id, () => bff(`production/shifts/${shiftId}/crew/${c.id}`, { method: "DELETE" }));

  const startAdd = (replaces: CrewView | null) => {
    setAdding({ replaces });
    setChosen(null);
    setOverlap("");
    setError(null);
  };

  const choose = (c: Candidate) => {
    setChosen((x) => (x?.key === c.key ? null : c));
    const a = attendanceFromDay(c.day);
    setAttendance(adding?.replaces || a === "Unchecked" || a === "Absent" ? "Present" : a);
  };

  const add = async () => {
    if (!chosen || !adding) return;
    const ok = await run("add", () =>
      bff(`production/shifts/${shiftId}/crew`, {
        method: "POST",
        body: JSON.stringify({
          employeeId: chosen.employeeId,
          userId: chosen.userId,
          attendance,
          replacesId: adding.replaces?.id ?? null,
          overlapReason: chosen.busy ? overlap.trim() || null : null,
        }),
      }),
    );
    if (ok) setAdding(null);
  };

  return (
    <section className="rounded-2xl border border-line bg-surface p-4" aria-label={t("Состав смены")}>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <h2 className="flex items-center gap-2 text-base font-semibold text-ink">
          <Users className="size-4 text-ink-3" aria-hidden /> {t("Состав смены")}
        </h2>
        <span className="text-xs tabular-nums text-ink-3">
          {t("{n} чел. · на месте {p} · опоздали {l} · отсутствуют {a}", { n: s.crew, p: s.present, l: s.late, a: s.absent })}
          {s.unchecked > 0 && ` · ${t("не проверено {n}", { n: s.unchecked })}`}
        </span>
        {editable && (
          <button type="button" onClick={() => startAdd(null)} className={`${secondary} ml-auto h-9`}>
            <UserPlus className="size-4" aria-hidden /> {t("Добавить работника")}
          </button>
        )}
      </div>
      <ErrorNote text={adding ? null : error} />
      {ops.crew.length === 0 ? (
        <p className="text-sm text-ink-3">{t("В составе никого нет.")}</p>
      ) : (
        <ul className="divide-y divide-line rounded-xl border border-line">
          {ops.crew.map((c) => (
            <li key={c.id} className="flex flex-wrap items-center gap-2 px-3 py-2.5">
              <span className="min-w-0 flex-1">
                <span className="flex flex-wrap items-center gap-2">
                  <span className="font-medium text-ink">{c.name}</span>
                  {c.verifixDay && <span className={`rounded px-1.5 py-0.5 text-[11px] font-semibold ${dayTone[c.verifixDay]}`}>{t(dayLabel[c.verifixDay])}</span>}
                  {c.auto && <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[11px] font-semibold text-accent-strong">{t("автоподбор")}</span>}
                </span>
                <span className="block text-xs text-ink-3">
                  {c.position}
                  {c.replacesName && ` · ${t("заменяет: {name}", { name: c.replacesName })}`}
                  {c.replacedByName && ` · ${t("заменён: {name}", { name: c.replacedByName })}`}
                </span>
                {c.overlapReason && <span className="block text-xs text-warn">{t("Пересечение смен разрешено: {reason}", { reason: c.overlapReason })}</span>}
                {c.comment && <span className="block text-xs text-ink-2">{c.comment}</span>}
              </span>
              {editable ? (
                <span className="inline-flex rounded-lg border border-line p-0.5" role="group" aria-label={t("Явка: {name}", { name: c.name })}>
                  {attendanceOrder.map((a) => (
                    <button
                      key={a}
                      type="button"
                      onClick={() => c.attendance !== a && mark(c, a)}
                      aria-pressed={c.attendance === a}
                      disabled={busy !== null || (!!c.replacesName && a === "Absent") || (!!c.replacedByName && a !== "Absent")}
                      className={`h-8 rounded-md px-2.5 text-xs font-medium ${c.attendance === a ? (a === "Absent" ? "bg-bad text-white" : a === "Late" ? "bg-warn text-white" : "bg-ok text-white") : "text-ink-2 hover:bg-muted"} disabled:opacity-40`}
                    >
                      {t(attendanceLabel[a])}
                    </button>
                  ))}
                </span>
              ) : (
                <span className={`rounded-md px-2 py-0.5 text-xs font-semibold ${attendanceTone[c.attendance]}`}>{t(attendanceLabel[c.attendance])}</span>
              )}
              {editable && c.attendance === "Absent" && !c.replacedByName && (
                <button type="button" onClick={() => startAdd(c)} disabled={busy !== null} className={`${secondary} h-8 text-xs`}>
                  <Replace className="size-3.5" aria-hidden /> {t("Заменить")}
                </button>
              )}
              {editable && (
                <button type="button" onClick={() => remove(c)} disabled={busy !== null || !!c.replacedByName} aria-label={t("Убрать из смены: {name}", { name: c.name })}
                  className="grid size-8 place-items-center rounded-lg text-ink-3 hover:text-bad disabled:opacity-40">
                  {busy === c.id ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Trash2 className="size-4" aria-hidden />}
                </button>
              )}
            </li>
          ))}
        </ul>
      )}

      <Sheet
        open={adding !== null}
        onClose={() => setAdding(null)}
        size="xl"
        title={adding?.replaces ? t("Кем заменить: {name}", { name: adding.replaces.name }) : t("Добавить в состав")}
        subtitle={windowLabel(ops.startsAt, ops.endsAt)}
        footer={
          <div className="flex flex-wrap items-center justify-end gap-2">
            {chosen && (
              <span className="mr-auto inline-flex rounded-lg border border-line p-0.5" role="group" aria-label={t("Явка: {name}", { name: chosen.name })}>
                {(adding?.replaces ? (["Present", "Late"] as const) : attendanceOrder).map((a) => (
                  <button key={a} type="button" onClick={() => setAttendance(a)} aria-pressed={attendance === a}
                    className={`h-8 rounded-md px-2.5 text-xs font-medium ${attendance === a ? "bg-accent text-white" : "text-ink-2 hover:bg-muted"}`}>
                    {t(attendanceLabel[a])}
                  </button>
                ))}
              </span>
            )}
            <button type="button" onClick={() => setAdding(null)} className={secondary}>
              {t("Отмена")}
            </button>
            <button type="button" onClick={() => void add()} disabled={!chosen || busy !== null || (!!chosen.busy && !overlap.trim())} className={primary}>
              {busy === "add" && <Loader2 className="size-4 animate-spin" aria-hidden />} {adding?.replaces ? t("Заменить") : t("Добавить")}
            </button>
          </div>
        }
      >
        <div className="space-y-3">
          {adding && <CrewPicker multi={false} query={{ shiftId }} selected={new Set(chosen ? [chosen.key] : [])} onToggle={choose} />}
          {chosen?.busy && (
            <label className="block">
              <Label>{t("Причина пересечения смен")}</Label>
              <textarea value={overlap} onChange={(e) => setOverlap(e.target.value)} maxLength={1000} rows={2} className={area}
                placeholder={t("Например: нужен наладчик на обе линии")} />
              <span className="mt-1 block text-xs text-ink-3">{t("Человек уже в другой смене в это время — пересечение разрешает начальник производства.")}</span>
            </label>
          )}
          <ErrorNote text={error} />
        </div>
      </Sheet>
    </section>
  );
}

/**
 * Простои смены: начало (по времени смены), минуты, причина, комментарий; удалить — до закрытия. «Простоев не было» — отметка мастера:
 * закрыть смену без простоев и без отметки нельзя.
 */
export function DowntimePanel({
  shiftId,
  ops,
  noDowntime,
  onNoDowntime,
  onChanged,
  editable,
}: {
  shiftId: string;
  ops: ShiftOps;
  noDowntime: boolean;
  onNoDowntime: (value: boolean) => void;
  onChanged: () => Promise<void>;
  editable: boolean;
}) {
  const t = useT();
  const can = editable && ops.canDowntime && !ops.frozen;
  const [open, setOpen] = useState(false);
  const [time, setTime] = useState("");
  const [minutes, setMinutes] = useState("");
  const [reason, setReason] = useState<DowntimeReason>("Equipment");
  const [comment, setComment] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const total = minutesText(ops.downtimes.reduce((sum, d) => sum + d.minutes, 0));

  const startAdd = () => {
    const now = new Date();
    const inside = ops.startsAt && ops.endsAt && now >= new Date(ops.startsAt) && now < new Date(ops.endsAt);
    setTime(inside ? clock(now.toISOString()) : clock(ops.startsAt));
    setMinutes("");
    setReason("Equipment");
    setComment("");
    setError(null);
    setOpen(true);
  };

  const run = async (key: string, work: () => Promise<unknown>) => {
    setBusy(key);
    setError(null);
    try {
      await work();
      await onChanged();
      return true;
    } catch (e) {
      setError(message(e));
      return false;
    } finally {
      setBusy(null);
    }
  };

  const add = async () => {
    const m = parseNumber(minutes);
    if (!m || m < 1 || m > 1440 || !Number.isInteger(m)) return setError(t("Простой — от 1 до 1440 минут."));
    if (reason === "Other" && !comment.trim()) return setError(t("Причина «Другое» — напишите, что случилось."));
    const startedAt = ops.startsAt ? timeInShift(ops.startsAt, time) : null;
    if (!startedAt) return setError(t("Укажите время начала простоя."));
    const ok = await run("add", () =>
      bff(`production/shifts/${shiftId}/downtimes`, { method: "POST", body: JSON.stringify({ startedAt, minutes: m, reason, comment: comment.trim() || null }) }),
    );
    if (ok) setOpen(false);
  };

  return (
    <section className="rounded-2xl border border-line bg-surface p-4" aria-label={t("Простои")}>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <h2 className="flex items-center gap-2 text-base font-semibold text-ink">
          <Clock3 className="size-4 text-ink-3" aria-hidden /> {t("Простои")}
        </h2>
        {ops.downtimes.length > 0 && (
          <span className="text-xs tabular-nums text-ink-3">{total.h > 0 ? t("всего {h} ч {m} мин", { h: total.h, m: total.m }) : t("всего {m} мин", { m: total.m })}</span>
        )}
        {can && (
          <button type="button" onClick={startAdd} className={`${secondary} ml-auto h-9`}>
            <Plus className="size-4" aria-hidden /> {t("Простой")}
          </button>
        )}
      </div>
      <ErrorNote text={open ? null : error} />
      {ops.downtimes.length > 0 ? (
        <ul className="divide-y divide-line rounded-xl border border-line">
          {ops.downtimes.map((d) => (
            <li key={d.id} className="flex flex-wrap items-center gap-2 px-3 py-2.5 text-sm">
              <span className="w-28 shrink-0 whitespace-nowrap tabular-nums text-ink">
                {clock(d.startedAt)} · {t("{m} мин", { m: d.minutes })}
              </span>
              <span className="min-w-0 flex-1">
                <span className="text-ink">{t(downtimeReasonLabel[d.reason])}</span>
                {d.comment && <span className="block text-xs text-ink-2">{d.comment}</span>}
                <span className="block text-xs text-ink-3">{d.createdByName}</span>
              </span>
              {can && (
                <button type="button" onClick={() => void run(d.id, () => bff(`production/shifts/${shiftId}/downtimes/${d.id}`, { method: "DELETE" }))} disabled={busy !== null}
                  aria-label={t("Удалить простой")} className="grid size-8 place-items-center rounded-lg text-ink-3 hover:text-bad disabled:opacity-40">
                  {busy === d.id ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Trash2 className="size-4" aria-hidden />}
                </button>
              )}
            </li>
          ))}
        </ul>
      ) : (
        <label className={`inline-flex h-10 items-center gap-2 rounded-lg border px-3 text-sm font-medium ${noDowntime ? "border-ok/40 bg-ok-soft text-ok" : "border-line text-ink"} ${editable ? "cursor-pointer" : ""}`}>
          <input type="checkbox" checked={noDowntime} disabled={!editable || ops.frozen} onChange={(e) => onNoDowntime(e.target.checked)} className="size-5 accent-[var(--color-ok)]" />
          {t("Простоев не было")}
        </label>
      )}
      {ops.downtimes.length > 0 && noDowntime && editable && (
        <button type="button" onClick={() => onNoDowntime(false)} className="mt-2 text-xs text-warn underline">
          {t("Снять отметку «простоев не было»")}
        </button>
      )}

      <Sheet
        open={open}
        onClose={() => setOpen(false)}
        title={t("Простой")}
        subtitle={windowLabel(ops.startsAt, ops.endsAt)}
        footer={
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => setOpen(false)} className={secondary}>
              {t("Отмена")}
            </button>
            <button type="button" onClick={() => void add()} disabled={busy !== null} className={primary}>
              {busy === "add" && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Добавить")}
            </button>
          </div>
        }
      >
        <div className="space-y-3">
          <div className="grid grid-cols-2 gap-3">
            <label className="block">
              <Label>{t("Начало")}</Label>
              <input type="time" value={time} onChange={(e) => setTime(e.target.value)} className={field} />
            </label>
            <label className="block">
              <Label>{t("Минут")}</Label>
              <input value={minutes} onChange={(e) => setMinutes(e.target.value)} inputMode="numeric" placeholder="30" className={`${field} text-right tabular-nums`} />
            </label>
          </div>
          <label className="block">
            <Label>{t("Причина")}</Label>
            <select value={reason} onChange={(e) => setReason(e.target.value as DowntimeReason)} className={field}>
              {downtimeReasons.map((r) => (
                <option key={r} value={r}>
                  {t(downtimeReasonLabel[r])}
                </option>
              ))}
            </select>
          </label>
          <label className="block">
            <Label optional={reason !== "Other"}>{t("Комментарий")}</Label>
            <textarea value={comment} onChange={(e) => setComment(e.target.value)} maxLength={1000} rows={2} className={area} placeholder={t("Например: встал миксер, ждали наладчика")} />
          </label>
          <ErrorNote text={error} />
        </div>
      </Sheet>
    </section>
  );
}

/**
 * Сводка смены: план и факт, брак, отходы, испарение, простои, явка; остатки сырья по заданию (выдано, возвращено, израсходовано, в этой
 * смене, осталось в цехе). После закрытия — снимок на момент закрытия, не меняется.
 */
export function SummaryPanel({ ops }: { ops: ShiftOps }) {
  const t = useT();
  const s = ops.summary;
  const unit = t(s.unit);
  const down = minutesText(s.downtimeMinutes);
  const facts: { label: string; value: string; note?: string; tone?: string }[] = [
    { label: t("План смены"), value: s.planQty !== null ? `${quantity(s.planQty)} ${unit}` : "—", note: t("задание {q}", { q: `${quantity(s.orderQty)} ${unit}` }) },
    {
      label: t("Факт"),
      value: s.goodOutput !== null ? `${quantity(s.goodOutput)} ${unit}` : "—",
      note: s.planPercent !== null ? t("{p} % плана", { p: quantity(s.planPercent) }) : undefined,
      tone: s.planPercent !== null && s.planPercent < 90 ? "text-warn" : undefined,
    },
    { label: t("Брак"), value: `${quantity(s.defectKg)} ${t("кг")}`, tone: s.defectKg > 0 ? "text-bad" : undefined },
    { label: t("Отходы"), value: s.wasteKg !== null ? `${quantity(s.wasteKg)} ${t("кг")}` : "—" },
    {
      label: t("Испарение"),
      value: s.evaporationKg !== null ? `${quantity(s.evaporationKg)} ${t("кг")}` : "—",
      note: s.evaporationPercent !== null ? `${quantity(s.evaporationPercent)} %` : undefined,
    },
    { label: t("Простои"), value: s.downtimeMinutes === 0 ? "—" : down.h > 0 ? t("{h} ч {m} мин", { h: down.h, m: down.m }) : t("{m} мин", { m: down.m }) },
    {
      label: t("Явка"),
      value: t("{p} из {n}", { p: s.present + s.late, n: s.crew }),
      note: [s.absent > 0 ? t("отсутствуют {n}", { n: s.absent }) : "", s.unchecked > 0 ? t("не проверено {n}", { n: s.unchecked }) : ""].filter(Boolean).join(" · ") || undefined,
      tone: s.unchecked > 0 ? "text-warn" : undefined,
    },
  ];
  return (
    <section className="rounded-2xl border border-line bg-surface p-4" aria-label={t("Сводка смены")}>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <h2 className="text-base font-semibold text-ink">{t("Сводка смены")}</h2>
        <span className="text-xs tabular-nums text-ink-3">{windowLabel(ops.startsAt, ops.endsAt)}</span>
        {ops.frozen && (
          <span className="ml-auto inline-flex items-center gap-1 text-xs text-ink-3">
            <Snowflake className="size-3.5" aria-hidden /> {s.at ? t("зафиксирована при закрытии {at}", { at: stampRu(s.at) }) : t("зафиксирована при закрытии")}
          </span>
        )}
      </div>
      <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {facts.map((f) => (
          <div key={f.label} className="rounded-xl bg-muted/50 px-3 py-2">
            <dt className="text-xs text-ink-3">{f.label}</dt>
            <dd className={`text-base font-semibold tabular-nums ${f.tone ?? "text-ink"}`}>{f.value}</dd>
            {f.note && <dd className="text-xs tabular-nums text-ink-3">{f.note}</dd>}
          </div>
        ))}
      </dl>
      {s.raw.length > 0 && (
        <div className="mt-4 overflow-x-auto">
          <h3 className="mb-2 text-sm font-semibold text-ink">{t("Сырьё по заданию")}</h3>
          <table className="w-full min-w-[640px] text-sm">
            <thead>
              <tr className="border-b border-line text-left text-[11px] text-ink-3">
                <th className="py-2 pr-3 font-semibold">{t("Позиция")}</th>
                <th className="py-2 pr-3 text-right font-semibold">{t("Нужно")}</th>
                <th className="py-2 pr-3 text-right font-semibold">{t("Выдано")}</th>
                <th className="py-2 pr-3 text-right font-semibold">{t("Возвращено")}</th>
                <th className="py-2 pr-3 text-right font-semibold">{t("Израсходовано")}</th>
                <th className="py-2 pr-3 text-right font-semibold">{t("В этой смене")}</th>
                <th className="py-2 text-right font-semibold">{t("Осталось в цехе")}</th>
              </tr>
            </thead>
            <tbody>
              {s.raw.map((r) => (
                <tr key={r.itemId} className="border-b border-line last:border-0">
                  <td className="py-2 pr-3 text-ink">
                    {r.name} <span className="text-xs text-ink-3">{t(r.unit)}</span>
                  </td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{quantity(r.required)}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{quantity(r.issued)}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{quantity(r.returned)}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink-2">{quantity(r.used)}</td>
                  <td className="py-2 pr-3 text-right tabular-nums text-ink">{quantity(r.thisShift)}</td>
                  <td className={`py-2 text-right tabular-nums font-medium ${r.remains < 0 ? "text-bad" : "text-ink"}`}>{quantity(r.remains)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/** Сменить мастера открытой смены (начальник производства): кто — из мастеров цеха и сотрудников, причина обязательна, оба получают уведомление. */
export function MasterSheet({
  open,
  onClose,
  shiftId,
  ops,
  date,
  currentId,
  onChanged,
}: {
  open: boolean;
  onClose: () => void;
  shiftId: string;
  ops: ShiftOps;
  date: string;
  currentId: string | null;
  onChanged: () => Promise<void>;
}) {
  const t = useT();
  const [masters, setMasters] = useState<Named[] | null>(null);
  const [masterId, setMasterId] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setReason("");
    setError(null);
    setMasterId("");
    let live = true;
    bff<OpenForm>(`production/shifts/open-form?departmentId=${ops.departmentId}&date=${date}`)
      .then((f) => live && setMasters(f.masters.filter((m) => m.id !== currentId)))
      .catch((e) => live && setError(message(e)));
    return () => {
      live = false;
    };
  }, [open, ops.departmentId, date, currentId]);

  const save = async () => {
    if (!masterId) return setError(t("Выберите нового мастера смены."));
    if (!reason.trim()) return setError(t("Укажите причину замены мастера."));
    setBusy(true);
    setError(null);
    try {
      await bff(`production/shifts/${shiftId}/master`, { method: "PUT", body: JSON.stringify({ masterId, reason: reason.trim() }) });
      await onChanged();
      onClose();
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Sheet
      open={open}
      onClose={onClose}
      title={t("Сменить мастера смены")}
      subtitle={ops.departmentName}
      footer={
        <div className="flex justify-end gap-2">
          <button type="button" onClick={onClose} className={secondary}>
            {t("Отмена")}
          </button>
          <button type="button" onClick={() => void save()} disabled={busy || !masters} className={primary}>
            {busy && <Loader2 className="size-4 animate-spin" aria-hidden />} {t("Назначить")}
          </button>
        </div>
      }
    >
      <div className="space-y-3">
        <label className="block">
          <Label>{t("Новый мастер")}</Label>
          <select value={masterId} onChange={(e) => setMasterId(e.target.value)} disabled={!masters} className={field}>
            <option value="">{masters ? t("Выберите") : t("Загрузка…")}</option>
            {masters?.map((m) => (
              <option key={m.id} value={m.id}>
                {m.name}
              </option>
            ))}
          </select>
        </label>
        <label className="block">
          <Label>{t("Причина")}</Label>
          <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} className={area} placeholder={t("Например: основной мастер заболел")} />
        </label>
        <p className="text-xs text-ink-3">{t("Новый и прежний мастер получат уведомление. Смену дальше ведёт и закрывает новый мастер.")}</p>
        <ErrorNote text={error} />
      </div>
    </Sheet>
  );
}
