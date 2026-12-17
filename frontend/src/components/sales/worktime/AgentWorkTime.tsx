"use client";

import { useCallback, useEffect, useState } from "react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import {
  apiDays,
  daysOf,
  dmy,
  duration,
  isDay,
  lateText,
  monthStart,
  planText,
  query,
  shiftDay,
  tashkentDateTime,
  weekText,
  type DayInput,
  type WorkAgentView,
  type WorkDayRow,
} from "@/lib/sales/worktime";
import { TodayCard, TotalsTiles } from "./MyWorkTime";
import { DayFlags, MarkCell, Message, StatusPill, WeekEditor, card, field, primary, secondary } from "./WorkTimeParts";

type Fix = { date: string; kind: "start" | "end"; time: string; reason: string };

/**
 * Рабочее время ТП в его карточке («Продажи → ТП → Рабочее время»): сегодня, итоги периода, дни (план, факт, опоздание, ранний уход,
 * переработка), график и история версий, разовые изменения, журнал отметок с отменёнными. Руководитель с правом «Графики работы ТП» меняет
 * график, разово меняет день и исправляет начало или окончание дня — всё с причиной и в истории; расчёт — на сервере.
 */
export function AgentWorkTime({ agentId, today, initialFrom, initialTo }: { agentId: string; today: string; initialFrom?: string; initialTo?: string }) {
  const t = useT();
  const [from, setFrom] = useState(initialFrom ?? monthStart(today));
  const [to, setTo] = useState(initialTo ?? today);
  const [view, setView] = useState<WorkAgentView | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState(false);
  const [days, setDays] = useState<DayInput[]>(daysOf(null));
  const [validFrom, setValidFrom] = useState(today);
  const [note, setNote] = useState("");
  const [fix, setFix] = useState<Fix | null>(null);
  const [override, setOverride] = useState<{ date: string; works: boolean; start: string; end: string; reason: string } | null>(null);

  const load = useCallback(async () => {
    try {
      setView(await bff<WorkAgentView>(`sales/worktime/agents/${agentId}${query({ from, to })}`));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    }
  }, [agentId, from, to]);

  useEffect(() => {
    void load();
  }, [load]);

  const run = async (action: () => Promise<unknown>, message: string) => {
    setBusy(true);
    setError(null);
    setDone(null);
    try {
      await action();
      setDone(message);
      await load();
      return true;
    } catch (e) {
      setError((e as Error).message);
      return false;
    } finally {
      setBusy(false);
    }
  };

  const saveSchedule = async (clear: boolean) => {
    const ok = await run(
      () =>
        bff("sales/worktime/schedules", {
          method: "POST",
          body: JSON.stringify({ agentIds: [Number(agentId)], validFrom, days: clear ? null : apiDays(days), clear, note: note || null }),
        }),
      clear ? t("График снят с {date}.", { date: dmy(validFrom) }) : t("График сохранён с {date}.", { date: dmy(validFrom) }),
    );
    if (ok) setEditing(false);
  };

  const saveFix = async () => {
    if (!fix) return;
    const ok = await run(
      () => bff(`sales/worktime/agents/${agentId}/corrections`, { method: "POST", body: JSON.stringify(fix) }),
      t("Исправление сохранено — оно сильнее визита Linko."),
    );
    if (ok) setFix(null);
  };

  const saveOverride = async () => {
    if (!override) return;
    const ok = await run(
      () =>
        bff("sales/worktime/overrides", {
          method: "POST",
          body: JSON.stringify({
            agentIds: [Number(agentId)],
            date: override.date,
            day: { works: override.works, start: override.start, end: override.end },
            reason: override.reason || null,
          }),
        }),
      t("Разовое изменение сохранено."),
    );
    if (ok) setOverride(null);
  };

  const cancelEvent = async (id: string) => {
    const reason = window.prompt(t("Причина отмены исправления"));
    if (!reason?.trim()) return;
    await run(() => bff(`sales/worktime/events/${id}/cancel`, { method: "POST", body: JSON.stringify({ reason }) }), t("Исправление отменено — день снова по визитам Linko."));
  };

  if (!view) {
    return error ? <Message text={error} tone="bad" /> : <div className="h-48 animate-pulse rounded-2xl bg-muted" aria-busy="true" aria-label={t("Загрузка")} />;
  }

  const manage = view.canManage;
  const startEdit = () => {
    setDays(daysOf(view.current));
    setValidFrom(today);
    setNote("");
    setEditing(true);
  };

  return (
    <div className="space-y-4">
      <Message text={error} tone="bad" />
      <Message text={done} tone="ok" />
      <TodayCard view={view} />

      <section className={card} aria-labelledby="wt-schedule">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 id="wt-schedule" className="text-base font-semibold text-ink">
            {t("График работы")}
          </h2>
          {manage && !editing && (
            <div className="flex flex-wrap gap-2">
              <button type="button" className={secondary} onClick={startEdit}>
                {view.current ? t("Изменить график") : t("Назначить график")}
              </button>
              <button
                type="button"
                className={secondary}
                onClick={() => setOverride({ date: today, works: false, start: "09:00", end: "18:00", reason: "" })}
              >
                {t("Разово изменить день")}
              </button>
            </div>
          )}
        </div>
        <p className="mt-1 text-sm text-ink-2">{view.current ? weekText(view.current.days, t) : t("График не назначен.")}</p>

        {editing && (
          <div className="mt-4 space-y-3 rounded-xl border border-line p-3">
            <WeekEditor days={days} onChange={setDays} disabled={busy} />
            <div className="flex flex-wrap items-end gap-3">
              <label className="text-sm">
                <span className="mb-1 block text-xs text-ink-3">{t("Действует с")}</span>
                <input type="date" className={field} value={validFrom} onChange={(e) => isDay(e.target.value) && setValidFrom(e.target.value)} />
              </label>
              <label className="min-w-[14rem] flex-1 text-sm">
                <span className="mb-1 block text-xs text-ink-3">{t("Комментарий")}</span>
                <input className={`${field} w-full`} value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} />
              </label>
            </div>
            <p className="text-xs text-ink-3">{t("Прежний график не удаляется — новая версия действует с выбранной даты, прошлые дни считаются по прежней.")}</p>
            <div className="flex flex-wrap gap-2">
              <button type="button" className={primary} disabled={busy} onClick={() => void saveSchedule(false)}>
                {t("Сохранить график")}
              </button>
              {view.current && (
                <button type="button" className={secondary} disabled={busy} onClick={() => void saveSchedule(true)}>
                  {t("Снять график с этой даты")}
                </button>
              )}
              <button type="button" className={secondary} disabled={busy} onClick={() => setEditing(false)}>
                {t("Отмена")}
              </button>
            </div>
          </div>
        )}

        {override && (
          <div className="mt-4 space-y-3 rounded-xl border border-line p-3">
            <div className="flex flex-wrap items-end gap-3">
              <label className="text-sm">
                <span className="mb-1 block text-xs text-ink-3">{t("Дата")}</span>
                <input type="date" className={field} value={override.date} onChange={(e) => isDay(e.target.value) && setOverride({ ...override, date: e.target.value })} />
              </label>
              <label className="flex h-9 items-center gap-2 text-sm text-ink">
                <input type="checkbox" checked={override.works} onChange={(e) => setOverride({ ...override, works: e.target.checked })} className="size-4" />
                {t("Рабочий день")}
              </label>
              {override.works && (
                <>
                  <label className="text-sm">
                    <span className="mb-1 block text-xs text-ink-3">{t("Начало")}</span>
                    <input type="time" className={field} value={override.start} onChange={(e) => setOverride({ ...override, start: e.target.value })} />
                  </label>
                  <label className="text-sm">
                    <span className="mb-1 block text-xs text-ink-3">{t("Окончание")}</span>
                    <input type="time" className={field} value={override.end} onChange={(e) => setOverride({ ...override, end: e.target.value })} />
                  </label>
                </>
              )}
              <label className="min-w-[14rem] flex-1 text-sm">
                <span className="mb-1 block text-xs text-ink-3">{t("Причина")}</span>
                <input className={`${field} w-full`} value={override.reason} maxLength={500} onChange={(e) => setOverride({ ...override, reason: e.target.value })} />
              </label>
            </div>
            <div className="flex flex-wrap gap-2">
              <button type="button" className={primary} disabled={busy} onClick={() => void saveOverride()}>
                {override.works ? t("Сохранить время на этот день") : t("Сделать выходным")}
              </button>
              <button type="button" className={secondary} disabled={busy} onClick={() => setOverride(null)}>
                {t("Отмена")}
              </button>
            </div>
          </div>
        )}

        {view.history.length > 0 && (
          <details className="mt-4">
            <summary className="cursor-pointer text-sm font-medium text-accent-strong">{t("История графика ({n})", { n: view.history.length })}</summary>
            <ul className="mt-2 divide-y divide-line text-sm">
              {view.history.map((h) => (
                <li key={h.id} className="flex flex-wrap justify-between gap-2 py-1.5">
                  <span className="text-ink">
                    {t("с {date}", { date: dmy(h.validFrom) })}: <b>{h.cleared ? t("без графика") : weekText(h.days, t)}</b>
                    {h.current && <span className="ml-2 rounded bg-accent-soft px-1.5 text-xs text-accent-strong">{t("действует")}</span>}
                    {h.note && <span className="ml-2 text-ink-3">· {h.note}</span>}
                  </span>
                  <span className="text-xs text-ink-3">
                    {h.createdBy ?? "—"} · {tashkentDateTime(h.createdAt)}
                  </span>
                </li>
              ))}
            </ul>
          </details>
        )}
        {view.overrides.length > 0 && (
          <details className="mt-2">
            <summary className="cursor-pointer text-sm font-medium text-accent-strong">{t("Разовые изменения ({n})", { n: view.overrides.length })}</summary>
            <ul className="mt-2 divide-y divide-line text-sm">
              {view.overrides.map((o) => (
                <li key={o.id} className={`flex flex-wrap items-center justify-between gap-2 py-1.5 ${o.removedAt ? "text-ink-3 line-through" : "text-ink"}`}>
                  <span>
                    {dmy(o.date)}: <b>{o.works && o.shift ? `${o.shift.start}–${o.shift.end}` : t("выходной")}</b>
                    {o.reason && ` · ${o.reason}`}
                  </span>
                  <span className="flex items-center gap-2 text-xs text-ink-3 no-underline">
                    {o.createdBy ?? "—"} · {tashkentDateTime(o.createdAt)}
                    {o.removedAt && ` · ${t("снято")}: ${o.removedBy ?? "—"}`}
                    {manage && !o.removedAt && (
                      <button
                        type="button"
                        className="text-bad hover:underline"
                        onClick={() => void run(() => bff(`sales/worktime/overrides/${o.id}`, { method: "DELETE" }), t("Разовое изменение снято."))}
                      >
                        {t("Снять")}
                      </button>
                    )}
                  </span>
                </li>
              ))}
            </ul>
          </details>
        )}
      </section>

      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("С")}</span>
          <input type="date" className={field} value={from} max={to} onChange={(e) => isDay(e.target.value) && setFrom(e.target.value)} />
        </label>
        <label className="text-sm">
          <span className="mb-1 block text-xs text-ink-3">{t("По")}</span>
          <input type="date" className={field} value={to} min={from} onChange={(e) => isDay(e.target.value) && setTo(e.target.value)} />
        </label>
        <button type="button" className={secondary} onClick={() => (setFrom(shiftDay(today, -6)), setTo(today))}>
          {t("7 дней")}
        </button>
        <button type="button" className={secondary} onClick={() => (setFrom(monthStart(today)), setTo(today))}>
          {t("Этот месяц")}
        </button>
      </div>
      <TotalsTiles view={view} />

      <section className={card} aria-labelledby="wt-days">
        <h2 id="wt-days" className="text-base font-semibold text-ink">
          {t("По дням")}
        </h2>
        <div className="mt-2 overflow-x-auto">
          <table className="w-full min-w-[52rem] text-sm">
            <thead>
              <tr className="border-b border-line text-left text-xs text-ink-3">
                <th className="py-2 pr-3 font-medium">{t("Дата")}</th>
                <th className="py-2 pr-3 font-medium">{t("График")}</th>
                <th className="py-2 pr-3 font-medium">{t("Факт. начало")}</th>
                <th className="py-2 pr-3 font-medium">{t("Опоздание")}</th>
                <th className="py-2 pr-3 font-medium">{t("Факт. окончание")}</th>
                <th className="py-2 pr-3 font-medium">{t("Отработано")}</th>
                <th className="py-2 pr-3 font-medium">{t("Статус")}</th>
                {manage && <th className="py-2 font-medium" />}
              </tr>
            </thead>
            <tbody>
              {view.days.map((d: WorkDayRow) => (
                <tr key={d.date} className="border-b border-line align-top last:border-0">
                  <td className="py-2 pr-3 tabular-nums text-ink">{dmy(d.date)}</td>
                  <td className="py-2 pr-3 tabular-nums text-ink-2">{planText(d, t)}</td>
                  <td className="py-2 pr-3">
                    <MarkCell mark={d.start} />
                  </td>
                  <td className={`py-2 pr-3 tabular-nums ${d.lateMinutes || d.status === "not_started" ? "font-semibold text-bad" : "text-ink-2"}`}>{lateText(d, t)}</td>
                  <td className="py-2 pr-3">
                    <MarkCell mark={d.end} lastLinko={d.lastLinkoMark} />
                  </td>
                  <td className="py-2 pr-3 tabular-nums text-ink">{duration(d.workedMinutes, t)}</td>
                  <td className="py-2 pr-3">
                    <StatusPill status={d.status} />
                    <DayFlags row={d} />
                  </td>
                  {manage && (
                    <td className="py-2">
                      {d.status !== "future" && (
                        <button
                          type="button"
                          className="text-xs font-medium text-accent-strong hover:underline"
                          onClick={() => setFix({ date: d.date, kind: d.start ? "end" : "start", time: d.start ? (d.planEnd ?? "18:00") : (d.planStart ?? "09:00"), reason: "" })}
                        >
                          {t("Исправить")}
                        </button>
                      )}
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {fix && (
          <div className="mt-3 flex flex-wrap items-end gap-3 rounded-xl border border-line p-3">
            <span className="self-center text-sm font-medium text-ink">{dmy(fix.date)}</span>
            <label className="text-sm">
              <span className="mb-1 block text-xs text-ink-3">{t("Отметка")}</span>
              <select className={field} value={fix.kind} onChange={(e) => setFix({ ...fix, kind: e.target.value as Fix["kind"] })}>
                <option value="start">{t("Начало дня")}</option>
                <option value="end">{t("Окончание дня")}</option>
              </select>
            </label>
            <label className="text-sm">
              <span className="mb-1 block text-xs text-ink-3">{t("Время")}</span>
              <input type="time" className={field} value={fix.time} onChange={(e) => setFix({ ...fix, time: e.target.value })} />
            </label>
            <label className="min-w-[14rem] flex-1 text-sm">
              <span className="mb-1 block text-xs text-ink-3">{t("Причина (обязательно)")}</span>
              <input className={`${field} w-full`} value={fix.reason} maxLength={500} onChange={(e) => setFix({ ...fix, reason: e.target.value })} />
            </label>
            <button type="button" className={primary} disabled={busy || !fix.reason.trim()} onClick={() => void saveFix()}>
              {t("Сохранить исправление")}
            </button>
            <button type="button" className={secondary} disabled={busy} onClick={() => setFix(null)}>
              {t("Отмена")}
            </button>
          </div>
        )}
      </section>

      <section className={card} aria-labelledby="wt-events">
        <h2 id="wt-events" className="text-base font-semibold text-ink">
          {t("Исправления")}
        </h2>
        {view.events.length === 0 ? (
          <p className="mt-2 text-sm text-ink-2">{t("Исправлений за период нет — начало и окончание дня взяты из визитов Linko.")}</p>
        ) : (
          <ul className="mt-2 divide-y divide-line text-sm">
            {view.events.map((e) => (
              <li key={e.id} className="flex flex-wrap items-center justify-between gap-2 py-1.5">
                <span className={e.cancelledAt ? "text-ink-3 line-through" : "text-ink"}>
                  {dmy(e.date)} · {e.kind === "start" ? t("Начало дня") : t("Окончание дня")} <b className="tabular-nums">{e.time}</b>
                  {e.by && ` · ${e.by}`}
                  {e.reason && ` · ${e.reason}`}
                </span>
                <span className="flex items-center gap-2 text-xs text-ink-3">
                  {t("записано {time}", { time: tashkentDateTime(e.createdAt) })}
                  {e.cancelledAt && ` · ${t("отменено")}: ${e.cancelledBy ?? "—"}${e.cancelReason ? ` (${e.cancelReason})` : ""}`}
                  {manage && !e.cancelledAt && (
                    <button type="button" className="text-bad hover:underline" onClick={() => void cancelEvent(e.id)}>
                      {t("Отменить")}
                    </button>
                  )}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}
