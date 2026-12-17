"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { AlertTriangle, ChartColumn, ChevronLeft, ChevronRight, Clock, Factory, PackageX, Users, Wheat } from "lucide-react";
import { useT } from "@/i18n/client";
import type { T } from "@/i18n/core";
import { quantity } from "@/lib/procurement";
import { shiftStatusLabel, shiftStatusTone } from "@/lib/production";
import {
  dayRows,
  hasData,
  mainUnit,
  minutesText,
  niceTop,
  shortageStatusLabel,
  signed,
  trend,
  unitOf,
  type DashTotals,
  type ProductionWeekDashboard,
} from "@/lib/production-dashboard";
import { addDays, dayMonth, weekLabel, weekStartOf, weekdayShort } from "@/lib/production-plan";
import { card, field, secondary } from "../ProdKit";

const pct = (n: number | null) => (n === null ? "—" : `${n.toLocaleString("ru-RU", { maximumFractionDigits: 1 })} %`);
const toneOf: Record<string, string> = { "up-good": "text-ok", "down-good": "text-ok", "up-bad": "text-bad", "down-bad": "text-bad", same: "text-ink-3" };
const href = (week: string, workshop: string | null) => `/production/dashboard?week=${week}${workshop ? `&workshop=${workshop}` : ""}`;
const mins = (t: T, minutes: number) => {
  const m = minutesText(minutes);
  return t(m.text, m.vars);
};

function Tile({ label, value, hint, compare, tone = "" }: { label: string; value: string; hint?: string; compare?: { text: string; tone: string } | null; tone?: string }) {
  return (
    <div className="rounded-2xl border border-line bg-surface px-4 py-3">
      <span className={`block text-2xl font-semibold tabular-nums ${tone || "text-ink"}`}>{value}</span>
      <span className="block text-xs text-ink-3">{label}</span>
      {hint && <span className="mt-0.5 block text-[11px] text-ink-3">{hint}</span>}
      {compare && <span className={`mt-0.5 block text-[11px] tabular-nums ${compare.tone}`}>{compare.text}</span>}
    </div>
  );
}

/** Сравнение с прошлой неделей: «к прошлой неделе: +150 кг» с цветом по смыслу (больше выпуска — хорошо, больше брака — плохо). */
function vsPrev(t: T, current: number, previous: number, moreIsBetter: boolean, unit = "") {
  const tr = trend(current, previous, moreIsBetter);
  return { text: t("к прошлой неделе: {d}", { d: `${signed(current - previous)}${unit ? ` ${unit}` : ""}` }), tone: tr ? toneOf[tr] : "text-ink-3" };
}

function WeekBar({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  const router = useRouter();
  const week = data.weekStart;
  const current = weekStartOf(data.today);
  const shop = data.departmentId;
  const arrow = "grid size-9 place-items-center rounded-lg border border-line text-ink-2 hover:bg-muted";
  const scopeNote = data.scope === "workshops" ? t("Показатели ваших цехов") : data.scope === "shifts" ? t("Показатели ваших смен") : null;
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-2xl border border-line bg-surface px-3 py-2">
      <Link href={href(addDays(week, -7), shop)} aria-label={t("Предыдущая неделя")} className={arrow}>
        <ChevronLeft className="size-4" aria-hidden />
      </Link>
      <div className="min-w-44 px-1 text-center">
        <p className="text-base font-semibold tabular-nums text-ink">{weekLabel(week)}</p>
        <p className="text-xs text-ink-3">{week === current ? t("текущая неделя") : week < current ? t("прошедшая неделя") : t("будущая неделя")}</p>
      </div>
      <Link href={href(addDays(week, 7), shop)} aria-label={t("Следующая неделя")} className={arrow}>
        <ChevronRight className="size-4" aria-hidden />
      </Link>
      {week !== current && (
        <Link href={href(current, shop)} className={secondary}>
          {t("Текущая неделя")}
        </Link>
      )}
      {scopeNote && <span className="text-xs text-ink-3">{scopeNote}</span>}
      {data.workshops.length > 1 && (
        <div className="w-full sm:ml-auto sm:w-56">
          <select value={shop ?? ""} onChange={(e) => router.push(href(week, e.target.value || null))} aria-label={t("Цех")} className={field}>
            <option value="">{t("Все цеха")}</option>
            {data.workshops.map((w) => (
              <option key={w.departmentId} value={w.departmentId}>
                {w.name}
              </option>
            ))}
          </select>
        </div>
      )}
    </div>
  );
}

/** Неделя к неделе: план, факт и выполнение в основной единице; брак, отходы, испарение, простои, недостаток сырья. */
function Tiles({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  const unit = mainUnit(data.week) ?? mainUnit(data.previous);
  const cur = unit ? unitOf(data.week, unit) : null;
  const prev = unit ? unitOf(data.previous, unit) : null;
  const u = unit ? t(unit) : "";
  const uncovered = data.shortages.filter((s) => s.uncovered > 0).length;
  return (
    <div className="grid grid-cols-2 gap-2 md:grid-cols-4">
      <Tile label={t("План недели")} value={cur && cur.plan > 0 ? `${quantity(cur.plan)} ${u}` : "—"}
        hint={cur && cur.plan > 0 ? (prev ? t("прошлая неделя: {q}", { q: `${quantity(prev.plan)} ${u}` }) : undefined) : t("утверждённого плана нет")} />
      <Tile label={t("Факт")} value={cur ? `${quantity(cur.fact)} ${u}` : "—"} compare={cur && prev ? vsPrev(t, cur.fact, prev.fact, true, u) : null}
        hint={data.week.pending > 0 ? t("ждут утверждения смен: {n}", { n: data.week.pending }) : undefined} />
      <Tile label={t("Выполнение плана")} value={pct(cur?.percent ?? null)} tone={cur?.percent == null ? "" : cur.percent >= 100 ? "text-ok" : cur.percent >= 90 ? "text-warn" : "text-bad"}
        hint={t("прошлая неделя: {q}", { q: pct(prev?.percent ?? null) })} />
      <Tile label={t("Брак, кг")} value={quantity(data.week.defectKg)} hint={data.week.defectPercent !== null ? t("{p} от выпуска с браком", { p: pct(data.week.defectPercent) }) : undefined}
        compare={vsPrev(t, data.week.defectKg, data.previous.defectKg, false, t("кг"))} />
      <Tile label={t("Отходы, кг")} value={quantity(data.week.wasteKg)} tone={data.week.wasteExceeded > 0 ? "text-warn" : ""}
        hint={data.week.wasteExceeded > 0 ? t("выше нормы — смен: {n}", { n: data.week.wasteExceeded }) : undefined}
        compare={vsPrev(t, data.week.wasteKg, data.previous.wasteKg, false, t("кг"))} />
      <Tile label={t("Испарение на выпечке")} value={pct(data.week.evaporationPercent)} tone={data.week.evaporationOut > 0 ? "text-warn" : ""}
        hint={data.week.evaporationKg > 0 ? t("{q} кг · вне допуска: {n}", { q: quantity(data.week.evaporationKg), n: data.week.evaporationOut }) : undefined} />
      <Tile label={t("Простои")} value={mins(t, data.week.downtimeMinutes)} compare={vsPrev(t, data.week.downtimeMinutes, data.previous.downtimeMinutes, false, t("мин"))} />
      <Tile label={t("Недостаток сырья")} value={String(data.shortages.length)} tone={uncovered > 0 ? "text-bad" : data.shortages.length > 0 ? "text-warn" : ""}
        hint={data.shortages.length > 0 ? t("не покрыто заказами: {n}", { n: uncovered }) : t("позиций с нехваткой нет")} />
    </div>
  );
}

/** День к дню и план к факту: столбики плана (приглушённые) и факта (акцент) по дням недели, подсказка при наведении, таблица под графиком. */
function DayChart({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  const unit = mainUnit(data.week);
  const rows = dayRows(data.byDay, unit, data.today);
  const [hover, setHover] = useState<number | null>(null);
  // Ширина графика — по карточке (ResizeObserver), чтобы столбики и подписи не сжимались и не растягивались.
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(700);
  useEffect(() => {
    const el = box.current;
    if (!el) return;
    const ro = new ResizeObserver(([e]) => setWidth(Math.max(300, Math.round(e.contentRect.width))));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  if (!unit) return null;
  const { top, step } = niceTop(Math.max(...rows.map((r) => Math.max(r.plan, r.fact))));
  const W = width, H = 220, left = 52, topPad = 8;
  // На узком экране «Пн 14.12» в одну строку не помещается под столбиком — день недели и дата в две строки.
  const narrow = (W - left) / 7 < 72;
  const bottom = narrow ? 36 : 28;
  const band = (W - left) / 7;
  const bar = Math.min(28, band / 3);
  const y = (v: number) => topPad + (H - bottom - topPad) * (1 - v / top);
  const ticks = Array.from({ length: Math.round(top / step) + 1 }, (_, i) => i * step);
  const u = t(unit);
  const h = hover !== null ? rows[hover] : null;
  return (
    <section className={card} aria-labelledby="db-days">
      <div className="mb-2 flex flex-wrap items-center gap-3">
        <h2 id="db-days" className="flex items-center gap-2 text-base font-semibold text-ink">
          <ChartColumn className="size-4 text-ink-3" aria-hidden /> {t("План и факт по дням, {unit}", { unit: u })}
        </h2>
        <span className="ml-auto flex items-center gap-3 text-xs text-ink-2">
          <span className="inline-flex items-center gap-1.5"><span className="inline-block size-2.5 rounded-sm bg-ink-3/40" aria-hidden /> {t("План")}</span>
          <span className="inline-flex items-center gap-1.5"><span className="inline-block size-2.5 rounded-sm bg-accent" aria-hidden /> {t("Факт")}</span>
        </span>
      </div>
      <div className="relative" ref={box}>
        <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} className="block" role="img" aria-label={t("План и факт по дням, {unit}", { unit: u })} onMouseLeave={() => setHover(null)}>
          {ticks.map((v) => (
            <g key={v}>
              <line x1={left} x2={W} y1={y(v)} y2={y(v)} className="stroke-line" strokeWidth={1} />
              <text x={left - 6} y={y(v) + 4} textAnchor="end" className="fill-ink-3 font-mono text-[10px]">
                {quantity(v)}
              </text>
            </g>
          ))}
          {rows.map((r, i) => {
            const x = left + band * i + band / 2;
            return (
              <g key={r.date} onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} tabIndex={0} aria-label={`${dayMonth(r.date)}: ${t("план")} ${quantity(r.plan)}, ${t("факт")} ${quantity(r.fact)}`}>
                <rect x={left + band * i} y={topPad} width={band} height={H - bottom - topPad} className={hover === i ? "fill-muted" : "fill-transparent"} />
                {r.plan > 0 && <rect x={x - bar - 1} y={y(r.plan)} width={bar} height={Math.max(1, y(0) - y(r.plan))} rx={3} className="fill-ink-3/40" />}
                {r.fact > 0 && <rect x={x + 1} y={y(r.fact)} width={bar} height={Math.max(1, y(0) - y(r.fact))} rx={3} className="fill-accent" />}
                <text x={x} y={narrow ? H - 20 : H - 10} textAnchor="middle" className={`text-[11px] ${r.date === data.today ? "fill-ink font-semibold" : "fill-ink-3"}`}>
                  {narrow ? (
                    <>
                      <tspan x={x}>{t(weekdayShort[i])}</tspan>
                      <tspan x={x} dy={13} className="text-[10px]">{dayMonth(r.date)}</tspan>
                    </>
                  ) : (
                    `${t(weekdayShort[i])} ${dayMonth(r.date)}`
                  )}
                </text>
              </g>
            );
          })}
        </svg>
        {h && (
          <div className="pointer-events-none absolute top-2 rounded-lg border border-line bg-surface px-3 py-2 text-xs shadow-sm"
            style={{ left: `${Math.min(70, ((left + band * (hover ?? 0)) / W) * 100)}%` }}>
            <p className="font-semibold text-ink">{t(weekdayShort[hover ?? 0])} {dayMonth(h.date)}</p>
            <p className="tabular-nums text-ink-2">{t("план")}: {quantity(h.plan)} {u} · {t("факт")}: {quantity(h.fact)} {u}</p>
            <p className="tabular-nums text-ink-2">{t("выполнение")}: {pct(h.percent)}{h.delta !== null ? ` · ${t("к предыдущему дню: {d}", { d: `${signed(h.delta)} ${u}` })}` : ""}</p>
          </div>
        )}
      </div>
      <div className="mt-2 overflow-x-auto">
        <table className="w-full min-w-[560px] text-sm">
          <thead className="text-left text-xs text-ink-3">
            <tr className="border-b border-line">
              <th className="py-2 pr-3 font-medium">{t("День")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("План")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Факт")}</th>
              <th className="py-2 pr-3 text-right font-medium">%</th>
              <th className="py-2 pr-3 text-right font-medium">{t("К предыдущему дню")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Смен")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Брак, кг")}</th>
              <th className="py-2 text-right font-medium">{t("Простои")}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line tabular-nums">
            {rows.map((r, i) => (
              <tr key={r.date} className={r.date === data.today ? "bg-muted/40" : ""}>
                <td className="py-1.5 pr-3 text-ink">{t(weekdayShort[i])} {dayMonth(r.date)}</td>
                <td className="py-1.5 pr-3 text-right text-ink-2">{r.plan > 0 ? quantity(r.plan) : "—"}</td>
                <td className="py-1.5 pr-3 text-right text-ink">{r.fact > 0 ? quantity(r.fact) : r.future ? <span className="text-xs text-ink-3">{t("впереди")}</span> : "—"}</td>
                <td className="py-1.5 pr-3 text-right text-ink-2">{pct(r.percent)}</td>
                <td className={`py-1.5 pr-3 text-right ${r.delta === null ? "text-ink-3" : r.delta > 0 ? "text-ok" : r.delta < 0 ? "text-bad" : "text-ink-3"}`}>{r.delta === null ? "—" : signed(r.delta)}</td>
                <td className="py-1.5 pr-3 text-right text-ink-2">{r.shifts || "—"}</td>
                <td className="py-1.5 pr-3 text-right text-ink-2">{r.defectKg > 0 ? quantity(r.defectKg) : "—"}</td>
                <td className="py-1.5 text-right text-ink-2">{r.downtimeMinutes > 0 ? mins(t, r.downtimeMinutes) : "—"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

/** Ячейка плана и факта цеха в его основной единице с полосой выполнения. */
function PlanFact({ totals }: { totals: DashTotals }) {
  const t = useT();
  const u = totals.units[0];
  if (!u) return <span className="text-ink-3">—</span>;
  const width = Math.min(100, u.percent ?? 0);
  return (
    <div className="min-w-40">
      <p className="tabular-nums text-ink">
        {quantity(u.fact)} / {quantity(u.plan)} {t(u.unit)} <span className="text-ink-3">· {pct(u.percent)}</span>
      </p>
      <div className="mt-1 h-1.5 rounded-full bg-muted" aria-hidden>
        <div className={`h-1.5 rounded-full ${(u.percent ?? 0) >= 100 ? "bg-ok" : (u.percent ?? 0) >= 90 ? "bg-warn" : "bg-accent"}`} style={{ width: `${width}%` }} />
      </div>
      {totals.units.length > 1 && <p className="mt-0.5 text-[11px] text-ink-3">{totals.units.slice(1).map((x) => `${quantity(x.fact)} / ${quantity(x.plan)} ${t(x.unit)}`).join(" · ")}</p>}
    </div>
  );
}

/** Цех к цеху: план и факт, к прошлой неделе, брак, отходы, испарение, простои, смены. */
function Workshops({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  if (data.byWorkshop.length === 0) return null;
  return (
    <section className={card} aria-labelledby="db-shops">
      <h2 id="db-shops" className="mb-3 flex items-center gap-2 text-base font-semibold text-ink">
        <Factory className="size-4 text-ink-3" aria-hidden /> {t("Цех к цеху")}
      </h2>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[820px] text-sm">
          <thead className="text-left text-xs text-ink-3">
            <tr className="border-b border-line">
              <th className="py-2 pr-3 font-medium">{t("Цех")}</th>
              <th className="py-2 pr-3 font-medium">{t("Факт / план")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("К прошлой неделе")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Брак")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Отходы, кг")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Испарение")}</th>
              <th className="py-2 pr-3 text-right font-medium">{t("Простои")}</th>
              <th className="py-2 text-right font-medium">{t("Смен")}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line tabular-nums">
            {data.byWorkshop.map((w) => {
              const unit = mainUnit(w.week) ?? mainUnit(w.previous);
              const cur = unit ? unitOf(w.week, unit) : null;
              const prev = unit ? unitOf(w.previous, unit) : null;
              const tr = cur && prev ? trend(cur.fact, prev.fact, true) : null;
              return (
                <tr key={w.departmentId}>
                  <td className="py-2 pr-3 font-medium text-ink">{w.name}</td>
                  <td className="py-2 pr-3"><PlanFact totals={w.week} /></td>
                  <td className={`py-2 pr-3 text-right ${tr ? toneOf[tr] : "text-ink-3"}`}>{cur && prev ? `${signed(cur.fact - prev.fact)} ${t(unit!)}` : "—"}</td>
                  <td className="py-2 pr-3 text-right text-ink-2">{quantity(w.week.defectKg)} {t("кг")}{w.week.defectPercent !== null && <span className="block text-[11px] text-ink-3">{pct(w.week.defectPercent)}</span>}</td>
                  <td className={`py-2 pr-3 text-right ${w.week.wasteExceeded > 0 ? "text-warn" : "text-ink-2"}`}>{quantity(w.week.wasteKg)}{w.week.wasteExceeded > 0 && <span className="block text-[11px]">{t("выше нормы: {n}", { n: w.week.wasteExceeded })}</span>}</td>
                  <td className={`py-2 pr-3 text-right ${w.week.evaporationOut > 0 ? "text-warn" : "text-ink-2"}`}>{pct(w.week.evaporationPercent)}</td>
                  <td className="py-2 pr-3 text-right text-ink-2">{w.week.downtimeMinutes > 0 ? mins(t, w.week.downtimeMinutes) : "—"}</td>
                  <td className="py-2 text-right text-ink-2">{w.week.shifts}{w.week.pending > 0 && <span className="block text-[11px] text-ink-3">{t("ждут: {n}", { n: w.week.pending })}</span>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </section>
  );
}

/** Смены недели: план к факту по смене, брак, отходы и испарение с отметкой превышения, простои, явка, статус. */
function Shifts({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  return (
    <section className={card} aria-labelledby="db-shifts">
      <h2 id="db-shifts" className="mb-3 flex items-center gap-2 text-base font-semibold text-ink">
        <Clock className="size-4 text-ink-3" aria-hidden /> {t("Результаты смен")} <span className="font-normal text-ink-3">· {data.shifts.length}</span>
      </h2>
      {data.shifts.length === 0 ? (
        <p className="text-sm text-ink-3">{t("Закрытых смен за неделю нет.")}</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[900px] text-sm">
            <thead className="text-left text-xs text-ink-3">
              <tr className="border-b border-line">
                <th className="py-2 pr-3 font-medium">{t("Смена")}</th>
                <th className="py-2 pr-3 font-medium">{t("Цех и продукт")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("План")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Факт")}</th>
                <th className="py-2 pr-3 text-right font-medium">%</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Брак, кг")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Отходы, кг")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Испарение")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Простои")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Состав")}</th>
                <th className="py-2 font-medium">{t("Статус")}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line tabular-nums">
              {data.shifts.map((s) => (
                <tr key={s.id}>
                  <td className="py-2 pr-3">
                    <Link href={`/production/shifts/${s.id}`} className="font-medium text-accent hover:underline">{s.number}</Link>
                    <span className="block text-xs text-ink-3">{dayMonth(s.date)} · {t("смена {n}", { n: s.shiftNo })}{s.masterName ? ` · ${s.masterName}` : ""}</span>
                  </td>
                  <td className="py-2 pr-3 text-ink-2">{s.workshop}<span className="block text-xs text-ink-3">{s.product}</span></td>
                  <td className="py-2 pr-3 text-right text-ink-2">{s.plan !== null ? quantity(s.plan) : "—"}</td>
                  <td className="py-2 pr-3 text-right text-ink">{s.fact !== null ? `${quantity(s.fact)} ${t(s.unit)}` : "—"}</td>
                  <td className={`py-2 pr-3 text-right ${s.percent === null ? "text-ink-3" : s.percent >= 100 ? "text-ok" : s.percent >= 90 ? "text-warn" : "text-bad"}`}>{pct(s.percent)}</td>
                  <td className="py-2 pr-3 text-right text-ink-2">{s.defectKg > 0 ? quantity(s.defectKg) : "—"}</td>
                  <td className={`py-2 pr-3 text-right ${s.wasteExceeded ? "font-medium text-bad" : "text-ink-2"}`}>
                    {s.wasteKg !== null ? quantity(s.wasteKg) : "—"}
                    {s.wasteExceeded && <span className="block text-[11px]">{t("выше нормы")}</span>}
                  </td>
                  <td className={`py-2 pr-3 text-right ${s.evaporationOut ? "font-medium text-bad" : "text-ink-2"}`}>
                    {pct(s.evaporationPercent)}
                    {s.evaporationOut && <span className="block text-[11px]">{t("вне допуска")}</span>}
                  </td>
                  <td className="py-2 pr-3 text-right text-ink-2">{s.downtimeMinutes > 0 ? mins(t, s.downtimeMinutes) : "—"}</td>
                  <td className="py-2 pr-3 text-right text-ink-2">{s.crew > 0 ? `${s.present} / ${s.crew}` : "—"}</td>
                  <td className="py-2"><span className={`rounded-full px-2 py-0.5 text-xs ${shiftStatusTone[s.status]}`}>{t(shiftStatusLabel[s.status])}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/** Расход сырья (взвешено в сменах) к прошлой неделе, недостаток сырья недели, простои по причинам. */
function Materials({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  const maxDown = Math.max(1, ...data.downtime.map((d) => d.minutes));
  return (
    <div className="grid gap-4 lg:grid-cols-3">
      <section className={card} aria-labelledby="db-raw">
        <h2 id="db-raw" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
          <Wheat className="size-4 text-ink-3" aria-hidden /> {t("Расход сырья")}
        </h2>
        <p className="mb-2 text-xs text-ink-3">
          {t("Взвешено в сменах недели и разница с прошлой неделей.")}
          {data.scope === "all" && (
            <>
              {" "}
              <Link href="/production/technologist" className="text-accent hover:underline">{t("Норма и факт расхода — в «Технологе»")}</Link>
            </>
          )}
        </p>
        {data.raw.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Взвешенного сырья за неделю нет.")}</p>
        ) : (
          <ul className="divide-y divide-line text-sm">
            {data.raw.map((r) => {
              const tr = trend(r.used, r.previous, false);
              return (
                <li key={r.itemId} className="flex items-baseline justify-between gap-3 py-1.5">
                  <span className="min-w-0 truncate text-ink">{r.name}</span>
                  <span className="shrink-0 text-right tabular-nums">
                    <span className="text-ink">{quantity(r.used)} {t(r.unit)}</span>
                    <span className={`block text-[11px] ${tr ? toneOf[tr] : "text-ink-3"}`}>{t("к прошлой неделе: {d}", { d: signed(r.used - r.previous) })}</span>
                  </span>
                </li>
              );
            })}
          </ul>
        )}
      </section>
      <section className={card} aria-labelledby="db-short">
        <h2 id="db-short" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
          <PackageX className="size-4 text-ink-3" aria-hidden /> {t("Недостаток сырья")}
        </h2>
        <p className="mb-2 text-xs text-ink-3">
          {t("Потребности недели, которых не хватает на складе.")}
          {data.scope === "all" && (
            <>
              {" "}
              <Link href={`/procurement/needs?week=${data.weekStart}`} className="text-accent hover:underline">{t("Все потребности")}</Link>
            </>
          )}
        </p>
        {data.shortages.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Нехватки сырья на неделю нет.")}</p>
        ) : (
          <ul className="divide-y divide-line text-sm">
            {data.shortages.map((n) => (
              <li key={n.itemId} className="py-1.5">
                <div className="flex items-baseline justify-between gap-3">
                  <span className="min-w-0 truncate text-ink">{n.name}</span>
                  <span className={`shrink-0 tabular-nums ${n.uncovered > 0 ? "font-medium text-bad" : "text-warn"}`}>{quantity(n.shortage)} {t(n.unit)}</span>
                </div>
                <p className="text-[11px] text-ink-3">
                  {t(shortageStatusLabel[n.status])}
                  {n.uncovered > 0 && ` · ${t("не покрыто: {q}", { q: `${quantity(n.uncovered)} ${t(n.unit)}` })}`}
                  {n.neededBy && ` · ${t("нужно к {date}", { date: dayMonth(n.neededBy) })}`}
                  {n.late && ` · ${t("поставка не успевает")}`}
                </p>
              </li>
            ))}
          </ul>
        )}
      </section>
      <section className={card} aria-labelledby="db-down">
        <h2 id="db-down" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
          <AlertTriangle className="size-4 text-ink-3" aria-hidden /> {t("Простои по причинам")}
        </h2>
        <p className="mb-2 text-xs text-ink-3">{t("Всего: {t}", { t: mins(t, data.week.downtimeMinutes) })}</p>
        {data.downtime.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Простоев за неделю не было.")}</p>
        ) : (
          <ul className="space-y-2 text-sm">
            {data.downtime.map((d) => (
              <li key={d.reason}>
                <div className="flex items-baseline justify-between gap-3">
                  <span className="text-ink">{t(d.label)}</span>
                  <span className="tabular-nums text-ink-2">{mins(t, d.minutes)} <span className="text-[11px] text-ink-3">· {t("случаев: {n}", { n: d.count })}</span></span>
                </div>
                <div className="mt-1 h-1.5 rounded-full bg-muted" aria-hidden>
                  <div className="h-1.5 rounded-full bg-ink-3/50" style={{ width: `${(d.minutes / maxDown) * 100}%` }} />
                </div>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}

/** Эффективность работников: смены, опоздания, пропуски, средний % плана смен, выработка на человека за смену. */
function Workers({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  return (
    <section className={card} aria-labelledby="db-workers">
      <h2 id="db-workers" className="mb-1 flex items-center gap-2 text-base font-semibold text-ink">
        <Users className="size-4 text-ink-3" aria-hidden /> {t("Эффективность работников")} <span className="font-normal text-ink-3">· {data.workers.length}</span>
      </h2>
      <p className="mb-3 text-xs text-ink-3">{t("По составу закрытых смен: выработка за смену — годный выход смены, делённый на число работавших.")}</p>
      {data.workers.length === 0 ? (
        <p className="text-sm text-ink-3">{t("Смен с составом за неделю нет.")}</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[680px] text-sm">
            <thead className="text-left text-xs text-ink-3">
              <tr className="border-b border-line">
                <th className="py-2 pr-3 font-medium">{t("Работник")}</th>
                <th className="py-2 pr-3 font-medium">{t("Цех")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Смен")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Опоздания")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("Пропуски")}</th>
                <th className="py-2 pr-3 text-right font-medium">{t("% плана смен")}</th>
                <th className="py-2 text-right font-medium">{t("Выработка за смену")}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line tabular-nums">
              {data.workers.map((w, i) => (
                <tr key={`${w.name}-${i}`}>
                  <td className="py-1.5 pr-3 text-ink">{w.name}{w.position && <span className="block text-xs text-ink-3">{w.position}</span>}</td>
                  <td className="py-1.5 pr-3 text-ink-2">{w.workshop}</td>
                  <td className="py-1.5 pr-3 text-right text-ink">{w.shifts}</td>
                  <td className={`py-1.5 pr-3 text-right ${w.late > 0 ? "text-warn" : "text-ink-3"}`}>{w.late || "—"}</td>
                  <td className={`py-1.5 pr-3 text-right ${w.absent > 0 ? "text-bad" : "text-ink-3"}`}>{w.absent || "—"}</td>
                  <td className="py-1.5 pr-3 text-right text-ink-2">{pct(w.planPercent)}</td>
                  <td className="py-1.5 text-right text-ink">{w.outputPerShift !== null && w.unit ? `${quantity(w.outputPerShift)} ${t(w.unit)}` : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/**
 * «Производство → Показатели» (этап 9): неделя к неделе (плитки), день к дню и план к факту (график и таблица), цех к цеху, результаты смен,
 * расход и недостаток сырья, простои, эффективность работников. Что видно — решает сервер: начальник и руководство — все цеха, мастер — свои.
 */
export function DashboardView({ data }: { data: ProductionWeekDashboard }) {
  const t = useT();
  return (
    <div className="space-y-4">
      <WeekBar data={data} />
      {!hasData(data) ? (
        <div className={`${card} text-sm text-ink-2`}>{t("За эту неделю нет утверждённого плана и закрытых смен.")}</div>
      ) : (
        <>
          <Tiles data={data} />
          <DayChart data={data} />
          {data.scope !== "shifts" && <Workshops data={data} />}
          <Shifts data={data} />
          <Materials data={data} />
          <Workers data={data} />
          <p className="text-xs text-ink-3">
            {t("Факт — закрытые и утверждённые смены; план — утверждённые недельные планы цехов (у цеха без плана — план смен). Брак по этапам и видам — в «Технологе».")}
          </p>
        </>
      )}
    </div>
  );
}
