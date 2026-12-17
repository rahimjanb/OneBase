"use client";

import { useEffect, useRef, useState } from "react";
import { CheckSquare, Loader2, Search, Sparkles, Square, UserRound } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { dayLabel, dayTone } from "@/lib/my-department";
import { clock, windowLabel, type Candidate, type Candidates } from "@/lib/production-shifts";
import { dayRu } from "@/lib/production";
import { secondary } from "../ProdKit";

export type PickerQuery = {
  departmentId?: string;
  date?: string;
  shiftNo?: number;
  startsAt?: string;
  endsAt?: string;
  orderId?: string;
  shiftId?: string;
};

const params = (q: PickerQuery, search: string, count?: number) => {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(q)) if (v !== undefined && v !== null && v !== "") p.set(k, String(v));
  if (search.trim()) p.set("q", search.trim());
  if (count !== undefined) p.set("count", String(count));
  return p.toString();
};

/**
 * Кандидаты в состав смены: только работающие сотрудники Verifix из подразделений производства (свой цех — первым, у остальных — подразделение;
 * поиск — по имени среди них), день по табелю, опыт на продукте и в цехе за 90 дней, занятость в пересекающейся смене. Несколько (открытие
 * смены) или один (добавить, заменить). Автоподбор: цех, опыт, график и табель, без отсутствующих и занятых — сколько человек, решает мастер.
 */
export function CrewPicker({
  query,
  selected,
  onToggle,
  onAuto,
  multi,
}: {
  query: PickerQuery;
  selected: ReadonlySet<string>;
  onToggle: (c: Candidate) => void;
  onAuto?: (items: Candidate[]) => void;
  multi: boolean;
}) {
  const t = useT();
  const [search, setSearch] = useState("");
  const [data, setData] = useState<Candidates | null>(null);
  const [count, setCount] = useState<string>("");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const request = useRef(0);
  const key = JSON.stringify(query);

  useEffect(() => {
    const id = ++request.current;
    const timer = window.setTimeout(async () => {
      setLoading(true);
      try {
        const result = await bff<Candidates>(`production/shifts/candidates?${params(query, search)}`);
        if (id !== request.current) return;
        setData(result);
        setError(null);
        setCount((c) => c || (result.defaultCount > 0 ? String(result.defaultCount) : ""));
      } catch (e) {
        if (id === request.current) setError(e instanceof Error ? e.message : String(e));
      } finally {
        if (id === request.current) setLoading(false);
      }
    }, search ? 300 : 0);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, search]);

  const auto = async () => {
    const n = Number(count);
    if (!onAuto || !Number.isInteger(n) || n < 1) return;
    setLoading(true);
    try {
      const result = await bff<Candidates>(`production/shifts/candidates?${params(query, "", n)}`);
      setData(result);
      onAuto(result.items.filter((c) => c.suggested));
      setError(null);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  };

  const items = data?.items ?? [];
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-end gap-2">
        <label className="relative min-w-0 flex-1">
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-ink-3" aria-hidden />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t("Поиск по имени среди работников производства")}
            aria-label={t("Поиск работника")}
            className="h-10 w-full rounded-lg border border-line bg-surface pl-9 pr-3 text-sm text-ink placeholder:text-ink-3 focus:border-accent focus:outline-none"
          />
        </label>
        {multi && onAuto && (
          <div className="flex items-end gap-2">
            <label className="block w-20">
              <span className="mb-1 block text-xs font-medium text-ink-2">{t("Человек")}</span>
              <input value={count} onChange={(e) => setCount(e.target.value.replace(/\D/g, ""))} inputMode="numeric" className="h-10 w-full rounded-lg border border-line bg-surface px-3 text-right text-sm tabular-nums" />
            </label>
            <button type="button" onClick={() => void auto()} disabled={loading || !count} className={`${secondary} h-10`}>
              <Sparkles className="size-4" aria-hidden /> {t("Подобрать автоматически")}
            </button>
          </div>
        )}
      </div>
      {multi && onAuto && (
        <p className="text-xs text-ink-3">{t("Автоподбор: сначала люди цеха с опытом на этом продукте, по графику и табелю; без отпусков, отсутствующих и занятых в другой смене.")}</p>
      )}
      {data && data.productionLinked && !data.workshopLinked && (
        <p className="text-xs text-ink-3">{t("У цеха не привязаны подразделения Verifix — в списке все работники производства; автоподбор берёт тех, кто работал в цехе за 90 дней.")}</p>
      )}
      {error && <p className="text-sm text-bad">{error}</p>}
      {loading && items.length === 0 ? (
        <p className="flex items-center gap-2 text-sm text-ink-3">
          <Loader2 className="size-4 animate-spin" aria-hidden /> {t("Загружаем сотрудников…")}
        </p>
      ) : items.length === 0 ? (
        <p className="rounded-xl border border-dashed border-line px-4 py-6 text-center text-sm text-ink-3">
          {data && !data.productionLinked
            ? t("Производство не связано с Verifix — ставить в смену некого. Начальник производства привязывает подразделения в «Настройки → Отделы → Производство».")
            : search
              ? t("Среди работников производства никого не нашли")
              : t("В подразделениях производства нет работающих сотрудников Verifix.")}
        </p>
      ) : (
        <ul className="max-h-[52vh] divide-y divide-line overflow-y-auto rounded-xl border border-line">
          {items.map((c) => {
            const on = selected.has(c.key);
            const blocked = c.inShift || (!!c.busy && !data?.canOverlap);
            return (
              <li key={c.key}>
                <button
                  type="button"
                  onClick={() => onToggle(c)}
                  disabled={blocked && !on}
                  aria-pressed={on}
                  className={`flex w-full items-start gap-3 px-3 py-2.5 text-left ${on ? "bg-accent-soft" : "hover:bg-muted/60"} disabled:cursor-not-allowed disabled:opacity-60`}
                >
                  {multi ? (
                    on ? <CheckSquare className="mt-0.5 size-5 shrink-0 text-accent-strong" aria-hidden /> : <Square className="mt-0.5 size-5 shrink-0 text-ink-3" aria-hidden />
                  ) : (
                    <UserRound className={`mt-0.5 size-5 shrink-0 ${on ? "text-accent-strong" : "text-ink-3"}`} aria-hidden />
                  )}
                  <span className="min-w-0 flex-1">
                    <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                      <span className="font-medium text-ink">{c.name}</span>
                      {c.suggested && <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[11px] font-semibold text-accent-strong">{t("автоподбор")}</span>}
                      {c.day && <span className={`rounded px-1.5 py-0.5 text-[11px] font-semibold ${dayTone[c.day]}`}>{t(dayLabel[c.day])}</span>}
                      {!c.inWorkshop && <span className="rounded bg-muted px-1.5 py-0.5 text-[11px] text-ink-2">{c.division ?? t("другой цех")}</span>}
                    </span>
                    <span className="mt-0.5 block text-xs text-ink-3">
                      {[c.position, c.schedule].filter(Boolean).join(" · ")}
                      {c.firstIn && ` · ${t("пришёл в {time}", { time: c.firstIn.slice(11, 16) })}`}
                      {c.experience > 0 && ` · ${t("на продукте: {n} смен", { n: c.experience })}`}
                      {c.experience === 0 && c.workshopShifts > 0 && ` · ${t("в цехе: {n} смен", { n: c.workshopShifts })}`}
                    </span>
                    {c.inShift && <span className="mt-0.5 block text-xs text-ink-2">{t("Уже в этой смене")}</span>}
                    {c.busy && (
                      <span className="mt-0.5 block text-xs font-medium text-warn">
                        {t("Занят в смене {number}: {workshop}, {date}, смена {n} ({time})", {
                          number: c.busy.number,
                          workshop: c.busy.departmentName,
                          date: dayRu(c.busy.date),
                          n: c.busy.shiftNo,
                          time: windowLabel(c.busy.startsAt, c.busy.endsAt),
                        })}
                        {!data?.canOverlap && ` — ${t("пересечение смен разрешает начальник производства")}`}
                      </span>
                    )}
                    {c.dayReason && c.day !== "present" && <span className="mt-0.5 block text-xs text-ink-3">{c.dayReason}</span>}
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
      {data && (
        <p className="text-xs text-ink-3">
          {t("Время смены: {time}", { time: `${clock(data.startsAt)}–${clock(data.endsAt)}` })}
          {loading && <Loader2 className="ml-2 inline size-3.5 animate-spin" aria-hidden />}
        </p>
      )}
    </div>
  );
}
