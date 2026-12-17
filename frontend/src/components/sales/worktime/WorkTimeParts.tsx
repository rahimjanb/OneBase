"use client";

import { useT } from "@/i18n/client";
import { SOURCE, STATUS, WEEKDAYS, PRESETS, duration, toneClass, type DayInput, type Tone, type WorkDayRow, type WorkMark, type WorkStatus } from "@/lib/sales/worktime";

export const field =
  "h-9 rounded-lg border border-line bg-surface px-2.5 text-sm text-ink placeholder:text-ink-3 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20 disabled:opacity-60";
export const card = "rounded-2xl border border-line bg-surface p-4 sm:p-5";
export const primary =
  "inline-flex h-9 items-center justify-center gap-2 rounded-lg bg-accent px-3.5 text-sm font-semibold text-white hover:bg-accent-strong disabled:opacity-50";
export const secondary =
  "inline-flex h-9 items-center justify-center gap-2 rounded-lg border border-line bg-surface px-3.5 text-sm font-medium text-ink hover:bg-muted disabled:opacity-50";

/** Статус дня — цветная плашка с подписью (цвет не единственный признак: подпись всегда есть). */
export function StatusPill({ status }: { status: WorkStatus }) {
  const t = useT();
  const s = STATUS[status] ?? { label: status, tone: "muted" as Tone };
  return <span className={`inline-flex whitespace-nowrap rounded-md px-2 py-0.5 text-xs font-semibold leading-5 ${toneClass[s.tone]}`}>{t(s.label)}</span>;
}

/** Небольшие признаки дня: ранний уход, переработка, осталось до конца смены; remaining = false — без последнего (в карточке дня у него своя ячейка). */
export function DayFlags({ row, remaining = true }: { row: WorkDayRow; remaining?: boolean }) {
  const t = useT();
  const flags: { text: string; tone: Tone }[] = [];
  if (row.earlyLeaveMinutes) flags.push({ text: t("ранний уход {d}", { d: duration(row.earlyLeaveMinutes, t) }), tone: "warn" });
  if (row.overtimeMinutes) flags.push({ text: t("переработка {d}", { d: duration(row.overtimeMinutes, t) }), tone: "accent" });
  if (remaining && row.status === "working" && row.remainingMinutes) flags.push({ text: t("до конца смены {d}", { d: duration(row.remainingMinutes, t) }), tone: "muted" });
  if (!flags.length) return null;
  return (
    <div className="mt-1 flex flex-wrap gap-1">
      {flags.map((f) => (
        <span key={f.text} className={`whitespace-nowrap rounded px-1.5 py-px text-[11px] font-medium ${toneClass[f.tone]}`}>
          {f.text}
        </span>
      ))}
    </div>
  );
}

/** Отметка факта: время и источник (визит Linko или исправление); без окончания сегодня — последний визит для сведения. */
export function MarkCell({ mark, lastLinko }: { mark: WorkMark | null; lastLinko?: string | null }) {
  const t = useT();
  if (!mark) {
    return lastLinko ? (
      <span className="text-xs text-ink-3" title={t("Последняя отметка визита Linko за сегодня — не окончание дня")}>
        {t("последний визит {time}", { time: lastLinko })}
      </span>
    ) : (
      <span className="text-ink-3">—</span>
    );
  }
  return (
    <span className="inline-flex flex-col leading-tight">
      <span className="font-semibold tabular-nums text-ink">{mark.time}</span>
      <span className="text-[11px] text-ink-3">{t(SOURCE[mark.source])}</span>
    </span>
  );
}

export function Tile({ label, value, tone = "ink", hint }: { label: string; value: React.ReactNode; tone?: "ink" | Tone; hint?: string }) {
  const t = useT();
  const color = { ink: "text-ink", muted: "text-ink-2", accent: "text-accent-strong", ok: "text-ok", warn: "text-warn", bad: "text-bad" }[tone];
  return (
    <div className="rounded-xl border border-line bg-surface px-3.5 py-2.5" title={hint ? t(hint) : undefined}>
      <div className="text-xs text-ink-3">{t(label)}</div>
      <div className={`mt-0.5 text-lg font-semibold tabular-nums ${color}`}>{value}</div>
    </div>
  );
}

export function Message({ text, tone }: { text: string | null; tone: "ok" | "bad" }) {
  if (!text) return null;
  return (
    <p role={tone === "bad" ? "alert" : "status"} className={`rounded-lg px-3 py-2 text-sm ${tone === "bad" ? "bg-bad-soft text-bad" : "bg-ok-soft text-ok"}`}>
      {text}
    </p>
  );
}

/** Недельная сетка графика: рабочий день, начало, окончание, перерыв. Пресеты только заполняют форму. */
export function WeekEditor({ days, onChange, disabled }: { days: DayInput[]; onChange: (days: DayInput[]) => void; disabled?: boolean }) {
  const t = useT();
  const set = (i: number, patch: Partial<DayInput>) => onChange(days.map((d, j) => (j === i ? { ...d, ...patch } : d)));
  return (
    <div>
      <div className="mb-2 flex flex-wrap gap-1.5">
        <span className="self-center text-xs text-ink-3">{t("Заполнить:")}</span>
        {PRESETS.map((p) => (
          <button key={p.key} type="button" disabled={disabled} onClick={() => onChange(p.days())} className="rounded-md border border-line px-2 py-1 text-xs text-ink-2 hover:bg-muted">
            {t(p.label)}
          </button>
        ))}
      </div>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[34rem] text-sm">
          <thead>
            <tr className="text-left text-xs text-ink-3">
              <th className="py-1 pr-2 font-medium">{t("День")}</th>
              <th className="py-1 pr-2 font-medium">{t("Рабочий")}</th>
              <th className="py-1 pr-2 font-medium">{t("Начало")}</th>
              <th className="py-1 pr-2 font-medium">{t("Окончание")}</th>
              <th className="py-1 pr-2 font-medium">{t("Перерыв с")}</th>
              <th className="py-1 font-medium">{t("до")}</th>
            </tr>
          </thead>
          <tbody>
            {days.map((d, i) => (
              <tr key={WEEKDAYS[i]} className="border-t border-line">
                <td className="py-1.5 pr-2 font-medium text-ink">{t(WEEKDAYS[i])}</td>
                <td className="py-1.5 pr-2">
                  <input
                    type="checkbox"
                    aria-label={t("{day} — рабочий день", { day: t(WEEKDAYS[i]) })}
                    checked={d.works}
                    disabled={disabled}
                    onChange={(e) => set(i, { works: e.target.checked })}
                    className="size-4 accent-[var(--color-accent)]"
                  />
                </td>
                {(["start", "end", "breakStart", "breakEnd"] as const).map((k) => (
                  <td key={k} className="py-1.5 pr-2">
                    <input
                      type="time"
                      aria-label={`${t(WEEKDAYS[i])}: ${t(k === "start" ? "Начало" : k === "end" ? "Окончание" : k === "breakStart" ? "Перерыв с" : "до")}`}
                      value={d[k]}
                      disabled={disabled || !d.works}
                      onChange={(e) => set(i, { [k]: e.target.value })}
                      className={`${field} w-[7.5rem]`}
                    />
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
