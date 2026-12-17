"use client";

import { useCallback, useEffect, useState } from "react";
import { RefreshCw } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { dmy, duration, lateText, monthStart, planText, query, WEEKDAYS, type WorkAgentView, type WorkDayRow } from "@/lib/sales/worktime";
import { DayFlags, MarkCell, Message, StatusPill, Tile, card, secondary } from "./WorkTimeParts";

/** Сегодня ТП: план, факт начала и окончания (первый и последний визит Linko), статус, сколько осталось, опоздание. */
export function TodayCard({ view }: { view: WorkAgentView }) {
  const t = useT();
  const d = view.today;
  return (
    <section className={card} aria-labelledby="wt-today">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="wt-today" className="text-base font-semibold text-ink">
            {t("Сегодня")}, {dmy(d.date)}
          </h2>
          <p className="mt-0.5 text-sm text-ink-2">
            {t("Смена")}: <b className="text-ink">{planText(d, t)}</b>
            {d.planBasis === "override" && <span className="ml-1 text-xs text-ink-3">({t("разовое изменение")})</span>}
          </p>
        </div>
        <StatusPill status={d.status} />
      </div>
      <dl className="mt-4 grid grid-cols-2 gap-3 sm:grid-cols-4">
        <div>
          <dt className="text-xs text-ink-3">{t("Факт. начало")}</dt>
          <dd className="mt-0.5">
            <MarkCell mark={d.start} />
          </dd>
        </div>
        <div>
          <dt className="text-xs text-ink-3">{t("Опоздание")}</dt>
          <dd className={`mt-0.5 font-semibold tabular-nums ${d.lateMinutes || d.status === "not_started" ? "text-bad" : "text-ink"}`}>{lateText(d, t)}</dd>
        </div>
        <div>
          <dt className="text-xs text-ink-3">{t("Факт. окончание")}</dt>
          <dd className="mt-0.5">
            <MarkCell mark={d.end} lastLinko={d.lastLinkoMark} />
            <DayFlags row={d} remaining={false} />
          </dd>
        </div>
        <div>
          <dt className="text-xs text-ink-3">{t("Осталось до конца смены")}</dt>
          <dd className="mt-0.5 font-semibold tabular-nums text-ink">{d.status === "working" || d.status === "upcoming" || d.status === "not_started" ? duration(d.remainingMinutes ?? null, t) : "—"}</dd>
        </div>
      </dl>
      <p className="mt-3 text-xs text-ink-3">
        {t("Начало дня — первый визит в Linko, окончание — последний визит (после конца смены).")}{" "}
        {t("Время — по Ташкенту. Опоздание — позже начала смены больше чем на {n} мин.", { n: view.settings.lateGraceMinutes })}
      </p>
    </section>
  );
}

/** Неделя графика по дням: время смены и перерыв. */
export function WeekCard({ view }: { view: WorkAgentView }) {
  const t = useT();
  const s = view.current;
  return (
    <section className={card} aria-labelledby="wt-week">
      <h2 id="wt-week" className="text-base font-semibold text-ink">
        {t("Мой график")}
      </h2>
      {!s ? (
        <p className="mt-2 text-sm text-ink-2">{t("График не назначен — обратитесь к руководителю.")}</p>
      ) : (
        <>
          <p className="mt-0.5 text-xs text-ink-3">
            {t("Действует с {date}", { date: dmy(s.validFrom) })}
            {s.note ? ` · ${s.note}` : ""}
          </p>
          <ul className="mt-3 grid grid-cols-1 gap-1 sm:grid-cols-2">
            {WEEKDAYS.map((w, i) => {
              const d = s.days[i];
              return (
                <li key={w} className="flex justify-between rounded-lg bg-muted px-3 py-1.5 text-sm">
                  <span className="font-medium text-ink">{t(w)}</span>
                  <span className="tabular-nums text-ink-2">
                    {d ? `${d.start}–${d.end}${d.breakStart && d.breakEnd ? ` · ${t("перерыв")} ${d.breakStart}–${d.breakEnd}` : ""}` : t("выходной")}
                  </span>
                </li>
              );
            })}
          </ul>
        </>
      )}
    </section>
  );
}

/** История за период: опоздания и отработанные дни (дни с началом). */
export function HistoryCard({ days }: { days: WorkDayRow[] }) {
  const t = useT();
  const late = days.filter((d) => d.lateMinutes);
  const worked = days.filter((d) => d.start);
  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <section className={card} aria-labelledby="wt-late">
        <h2 id="wt-late" className="text-base font-semibold text-ink">
          {t("История опозданий")}
        </h2>
        {late.length === 0 ? (
          <p className="mt-2 text-sm text-ink-2">{t("Опозданий за период нет.")}</p>
        ) : (
          <ul className="mt-2 divide-y divide-line text-sm">
            {late.map((d) => (
              <li key={d.date} className="flex justify-between py-1.5">
                <span className="text-ink">
                  {dmy(d.date)} · {t("смена с {time}", { time: d.planStart ?? "—" })}
                </span>
                <span className="font-semibold tabular-nums text-bad">
                  {d.start?.time} (+{duration(d.lateMinutes, t)})
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>
      <section className={card} aria-labelledby="wt-worked">
        <h2 id="wt-worked" className="text-base font-semibold text-ink">
          {t("Отработанные дни")}
        </h2>
        {worked.length === 0 ? (
          <p className="mt-2 text-sm text-ink-2">{t("Отработанных дней за период нет.")}</p>
        ) : (
          <ul className="mt-2 divide-y divide-line text-sm">
            {worked.map((d) => (
              <li key={d.date} className="flex items-center justify-between gap-2 py-1.5">
                <span className="text-ink">{dmy(d.date)}</span>
                <span className="tabular-nums text-ink-2">
                  {d.start?.time}–{d.end?.time ?? "…"}
                </span>
                <span className="w-24 text-right font-semibold tabular-nums text-ink">{duration(d.workedMinutes, t)}</span>
                <StatusPill status={d.status} />
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}

export function TotalsTiles({ view }: { view: WorkAgentView }) {
  const t = useT();
  const s = view.totals;
  return (
    <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-6">
      <Tile label="Рабочих дней по графику" value={s.plannedDays} />
      <Tile label="Полных дней" value={s.fullDays} tone="ok" hint="С началом и окончанием, без опоздания и раннего ухода" />
      <Tile label="Опозданий" value={`${s.lateCount} · ${duration(s.lateMinutes, t)}`} tone={s.lateCount ? "bad" : "ink"} />
      <Tile label="Ранних уходов" value={`${s.earlyLeaveCount} · ${duration(s.earlyLeaveMinutes, t)}`} tone={s.earlyLeaveCount ? "warn" : "ink"} />
      <Tile label="Отработано" value={duration(s.workedMinutes, t)} />
      <Tile label="Отсутствий" value={s.absences} tone={s.absences ? "bad" : "ink"} />
    </div>
  );
}

/**
 * «Мой рабочий график» — для торгового представителя: сегодняшняя смена с началом и окончанием дня по визитам Linko (кнопок нет), график
 * недели, история опозданий и отработанных дней за месяц.
 */
export function MyWorkTime({ today }: { today: string }) {
  const t = useT();
  const [view, setView] = useState<WorkAgentView | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setView(await bff<WorkAgentView>(`sales/worktime/me${query({ from: monthStart(today), to: today })}`));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    }
  }, [today]);

  useEffect(() => {
    void load();
  }, [load]);

  if (!view) {
    return error ? <Message text={error} tone="bad" /> : <div className="h-48 animate-pulse rounded-2xl bg-muted" aria-busy="true" aria-label={t("Загрузка")} />;
  }

  return (
    <div className="space-y-4">
      <Message text={error} tone="bad" />
      <TodayCard view={view} />
      <div className="flex items-center justify-between">
        <h2 className="text-base font-semibold text-ink">{t("Этот месяц")}</h2>
        <button type="button" className={secondary} onClick={() => void load()}>
          <RefreshCw aria-hidden className="size-4" />
          {t("Обновить")}
        </button>
      </div>
      <TotalsTiles view={view} />
      <WeekCard view={view} />
      <HistoryCard days={view.days} />
    </div>
  );
}
