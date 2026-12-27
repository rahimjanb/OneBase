"use client";

import Link from "next/link";
import { Fragment, useMemo, useState } from "react";
import { ArrowUpRight, ChevronDown, Clock, Search, Users } from "lucide-react";
import { useT } from "@/i18n/client";
import type { T } from "@/i18n/core";
import { FlagCountPills, FlagPills, KpiTile, Note, Section, levelTone, toneClass, type Tone } from "./bits";
import type { AgentCardRow } from "@/lib/sales/agents";
import { kg, money, num, pct, plural } from "@/lib/sales/format";
import { signed } from "@/lib/sales/plan-execution";
import { withQuery } from "@/lib/sales/query";
import { duration, tashkentDateTime } from "@/lib/sales/worktime";
import {
  RM_SORTS,
  TEAM_FILTERS,
  agentStatus,
  agentsMatching,
  filterTeam,
  matchesRm,
  sortRms,
  statusLabel,
  teamCounts,
  workOf,
  type RmAgentWork,
  type RmLates,
  type RmRow,
  type RmSortKey,
  type RmStaff,
  type RmTeam,
  type RmsView,
  type TeamFilter,
} from "@/lib/sales/rms";
import type { TargetLevel, UnitRow } from "@/lib/sales/types";

const control = "h-9 rounded-lg border border-line bg-surface px-3 text-sm text-ink shadow-sm max-lg:h-11 max-lg:w-full";
const th = "whitespace-nowrap px-3 py-2 text-left text-[11px] font-medium uppercase tracking-[0.06em] text-ink-3";
const thNum = `${th} text-right`;
const td = "border-t border-line px-3 py-2 align-top";
const tdNum = `${td} whitespace-nowrap text-right tabular-nums`;

const chipTone: Record<TargetLevel | "none", string> = {
  Good: "bg-ok-soft text-ok",
  Warning: "bg-warn-soft text-warn",
  Bad: "bg-bad-soft text-bad",
  none: "bg-muted text-ink-3",
};

function StatusChip({ level, t }: { level: TargetLevel | null; t: T }) {
  return (
    <span className={`inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-2 py-0.5 text-xs font-semibold ${chipTone[level ?? "none"]}`}>
      <span className="size-1.5 rounded-full bg-current" aria-hidden />
      {t(statusLabel(level))}
    </span>
  );
}

/** Шкала РМ: факт к плану месяца, тонкая метка — где должен быть по плану на дату. */
function PlanBar({ unit, tone, t }: { unit: UnitRow; tone: Tone; t: T }) {
  const plan = unit.planKg;
  if (plan == null || plan <= 0) return <div className="hatched h-2 w-full rounded-full" />;
  const fact = Math.min(1, Math.max(0, (unit.planFactKg ?? unit.factKg) / plan));
  const toDate = unit.planToDateKg != null ? Math.min(1, unit.planToDateKg / plan) : null;
  const color = tone === "bad" ? "bg-bad" : tone === "warn" ? "bg-warn" : tone === "ok" ? "bg-ok" : "bg-accent";
  return (
    <div
      className="relative h-2 w-full rounded-full bg-muted"
      role="progressbar"
      aria-label={t("Выполнение плана")}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(fact * 100)}
    >
      <div className={`h-full rounded-full ${color}`} style={{ width: `${fact * 100}%` }} />
      {toDate != null && (
        <div
          className="absolute -top-1 h-4 w-0.5 rounded bg-ink"
          style={{ left: `calc(${toDate * 100}% - 1px)` }}
          title={t("План на дату: {kg} кг", { kg: kg(unit.planToDateKg) })}
        />
      )}
    </div>
  );
}

/** Команда по статусам одной полосой: в графике, отстают, сильно отстают, без плана. */
function TeamBar({ team, t }: { team: RmTeam; t: T }) {
  const parts = [
    { n: team.onTrack, cls: "bg-ok", label: "В графике" },
    { n: team.behind, cls: "bg-warn", label: "Отстают" },
    { n: team.lagging, cls: "bg-bad", label: "Сильно отстают" },
    { n: team.noPlan, cls: "bg-line", label: "Без плана" },
  ];
  const total = parts.reduce((s, p) => s + p.n, 0);
  return (
    <div className="min-w-0">
      <div className="flex h-2 w-full gap-0.5 overflow-hidden rounded-full bg-muted">
        {total > 0 && parts.filter((p) => p.n > 0).map((p) => <div key={p.label} className={p.cls} style={{ width: `${(p.n / total) * 100}%` }} />)}
      </div>
      <div className="mt-1.5 flex flex-wrap gap-x-3 gap-y-1 text-xs text-ink-2">
        {parts.map((p) => (
          <span key={p.label} className="inline-flex items-center gap-1.5 whitespace-nowrap">
            <span className={`size-2 rounded-full ${p.cls}`} aria-hidden />
            {t(p.label)} <b className="font-semibold tabular-nums text-ink">{num(p.n)}</b>
          </span>
        ))}
      </div>
    </div>
  );
}

const pill = "inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-2 py-0.5 text-xs font-semibold";

/** Кадры РМ по HR одной плашкой: не хватает ТП / СВР, штат полный или участков HR нет. Подробности — во всплывающей подсказке. */
function StaffPill({ staff, t }: { staff: RmStaff | null; t: T }) {
  if (!staff) {
    return (
      <span className={`${pill} bg-muted text-ink-3`} title={t("Регионы РМ не совпали по названию ни с одним участком «Численности по регионам» HR.")}>
        <Users className="size-3.5" aria-hidden />
        {t("Кадры: участков HR нет")}
      </span>
    );
  }
  const title = t("По HR: ТП — план {tp}, факт {tpFact}, вакансий {v}; СВР — план {svr}, факт {svrFact}", {
    tp: num(staff.tpPlan),
    tpFact: num(staff.tpFact),
    v: num(staff.tpVacancies),
    svr: num(staff.svrPlan),
    svrFact: num(staff.svrFact),
  });
  const parts = [
    staff.tpShortage > 0 ? t("ТП {n}", { n: num(staff.tpShortage) }) : null,
    staff.svrShortage > 0 ? t("СВР {n}", { n: num(staff.svrShortage) }) : null,
  ].filter(Boolean);
  return (
    <span className={`${pill} ${parts.length ? "bg-bad-soft text-bad" : "bg-ok-soft text-ok"}`} title={title}>
      <Users className="size-3.5" aria-hidden />
      {parts.length ? `${t("Не хватает:")} ${parts.join(" · ")}` : t("Штат укомплектован")}
    </span>
  );
}

/** Опоздания команды за месяц одной плашкой; без графиков — серым (опоздание без графика не считается). */
function LatesPill({ lates, t }: { lates: RmLates | null; t: T }) {
  if (!lates || lates.agents === 0) {
    return (
      <span className={`${pill} bg-muted text-ink-3`}>
        <Clock className="size-3.5" aria-hidden />
        {lates ? t("Опоздания: графиков нет") : t("Опоздания: нет данных")}
      </span>
    );
  }
  const title = t("ТП с графиком: {n}; опаздывали: {late}; ранних уходов: {early}", {
    n: num(lates.agents),
    late: num(lates.lateAgents),
    early: num(lates.earlyLeaves),
  });
  if (lates.lateCount === 0) {
    return (
      <span className={`${pill} bg-ok-soft text-ok`} title={title}>
        <Clock className="size-3.5" aria-hidden />
        {lates.absences > 0 ? t("Опозданий нет · прогулов {n}", { n: num(lates.absences) }) : t("Опозданий нет")}
      </span>
    );
  }
  return (
    <span className={`${pill} bg-warn-soft text-warn`} title={title}>
      <Clock className="size-3.5" aria-hidden />
      {t("Опоздания: {n} раз · {agents} ТП · {time}", { n: num(lates.lateCount), agents: num(lates.lateAgents), time: duration(lates.lateMinutes, t) })}
      {lates.absences > 0 && ` · ${t("прогулов {n}", { n: num(lates.absences) })}`}
    </span>
  );
}

/** Опоздания ТП в таблице команды: «3 · 1 ч 05 мин»; без графика — «нет графика»; ТП нет в «Рабочем времени» — «—». */
function LateCell({ work, t }: { work: RmAgentWork | undefined; t: T }) {
  if (!work) return <span className="text-ink-3">—</span>;
  if (!work.schedule) return <span className="text-ink-3">{t("нет графика")}</span>;
  const title = t("Опозданий {n} ({time}), прогулов {a}, ранних уходов {e}", {
    n: num(work.lateCount),
    time: duration(work.lateMinutes, t),
    a: num(work.absences),
    e: num(work.earlyLeaves),
  });
  return (
    <span title={title} className={work.lateCount > 0 ? "font-semibold text-warn" : "text-ink-2"}>
      {work.lateCount > 0 ? `${num(work.lateCount)} · ${duration(work.lateMinutes, t)}` : "0"}
      {work.absences > 0 && <span className="ml-1.5 rounded bg-bad-soft px-1 py-0.5 text-[11px] font-semibold text-bad">{t("прогулов {n}", { n: num(work.absences) })}</span>}
    </span>
  );
}

/** Цвет выполнения за месяц: в идущем месяце его не красим (к середине месяца 50 % — норма, судят «на дату» и прогноз), в закрытом — по уровню. */
const execTone = (level: TargetLevel | null | undefined, closed: boolean): Tone => (closed ? levelTone(level) : "ink");

function Metric({ label, value, tone = "ink", t }: { label: string; value: string; tone?: Tone; t: T }) {
  return (
    <div className="min-w-0">
      <dt className="text-[10px] font-medium uppercase leading-tight tracking-[0.06em] text-ink-3">{t(label)}</dt>
      <dd className={`mt-1 whitespace-nowrap text-sm font-semibold tabular-nums ${toneClass[tone]}`}>{value}</dd>
    </div>
  );
}

const kgText = (v: number | null | undefined, t: T) => (v == null ? "—" : `${kg(v)} ${t("кг")}`);
const akbText = (unit: UnitRow) => (unit.akbPlan ? `${num(unit.akb)} / ${num(unit.akbPlan.plan)}` : num(unit.akb));

export function Rms({ data, query }: { data: RmsView; query: string }) {
  const t = useT();
  const closed = data.period.closed;
  const [sort, setSort] = useState<RmSortKey>("status");
  const [search, setSearch] = useState("");
  // Один РМ (так видит себя РМ) — карточка сразу раскрыта.
  const [open, setOpen] = useState<Set<string>>(() => new Set(data.managers.length === 1 ? [data.managers[0].id] : []));
  const rows = useMemo(() => sortRms(data.managers.filter((m) => matchesRm(m, search)), sort), [data.managers, search, sort]);
  const { total, totalTeam: team, totalStaff: staff, totalLates: lates } = data;
  const byStatus = (level: TargetLevel) => data.managers.filter((m) => m.status === level).length;
  const toggle = (id: string) =>
    setOpen((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const allOpen = rows.length > 0 && rows.every((r) => open.has(r.id));

  if (data.managers.length === 0) {
    return (
      <Section title="Все РМ">
        <p className="text-sm text-ink-2">
          {t("Региональных менеджеров нет: заведите направления РМ и их регионы в «Настройках продаж» (блоки «Направления» и «Регионы»).")}
        </p>
      </Section>
    );
  }

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <KpiTile label="Выполнение" value={pct(total.execution)} tone={execTone(total.executionLevel, closed)}>
          {t("{fact} из {plan} кг", { fact: kg(total.planFactKg ?? total.factKg), plan: kg(total.planKg) })}
        </KpiTile>
        <KpiTile label="На дату" value={pct(total.executionToDate)} tone={levelTone(total.executionToDateLevel)}>
          {t("Отклонение {kg} кг", { kg: signed(total.deviationKg, kg) })}
        </KpiTile>
        <KpiTile label="Прогноз" value={pct(total.forecastExecution)} tone={levelTone(total.forecastExecutionLevel)}>
          {t("{kg} кг к концу месяца", { kg: kg(total.forecastKg) })}
        </KpiTile>
        <KpiTile label="РМ в графике" value={num(byStatus("Good"))} unit={t("из {n}", { n: num(data.managers.length) })} tone="ok">
          {t("Отстают {w} · сильно {b}", { w: num(byStatus("Warning")), b: num(byStatus("Bad")) })}
        </KpiTile>
        <KpiTile label="ТП в графике" value={num(team.onTrack)} unit={t("из {n}", { n: num(team.agents) })} tone="ok">
          {t("Отстают {w} · сильно {b} · без плана {p}", { w: num(team.behind), b: num(team.lagging), p: num(team.noPlan) })}
        </KpiTile>
        <KpiTile label="Вакансии ТП" value={num(team.vacancies)} tone={team.vacancies > 0 ? "warn" : "ink"}>
          {t("в Linko · супервайзеров {n}", { n: num(team.supervisors) })}
        </KpiTile>
        <KpiTile
          label="Не хватает людей"
          value={staff ? num(staff.tpShortage) : "—"}
          unit={staff ? t("ТП") : undefined}
          tone={!staff ? "muted" : staff.tpShortage + staff.svrShortage > 0 ? "bad" : "ok"}
        >
          {staff
            ? t("СВР {svr} · по HR: план ТП {plan}, факт {fact}, вакансий {v}", {
                svr: num(staff.svrShortage),
                plan: num(staff.tpPlan),
                fact: num(staff.tpFact),
                v: num(staff.tpVacancies),
              })
            : t("Регионы РМ не совпали с участками HR")}
        </KpiTile>
        <KpiTile
          label="Опоздания ТП"
          value={lates && lates.agents > 0 ? num(lates.lateCount) : "—"}
          unit={lates && lates.agents > 0 ? t("раз") : undefined}
          tone={!lates || lates.agents === 0 ? "muted" : lates.lateCount > 0 ? "warn" : "ok"}
        >
          {lates && lates.agents > 0
            ? t("у {n} ТП из {m} с графиком · {time} · прогулов {a}", {
                n: num(lates.lateAgents),
                m: num(lates.agents),
                time: duration(lates.lateMinutes, t),
                a: num(lates.absences),
              })
            : lates
              ? t("Графиков работы ТП нет — опоздания не считаются")
              : t("Нет данных «Рабочего времени»")}
        </KpiTile>
      </div>

      <div className="flex flex-wrap items-center gap-2 max-lg:flex-col max-lg:items-stretch">
        <label className="relative max-lg:w-full">
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-ink-3" aria-hidden />
          <input
            id="rms-search"
            type="search"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t("РМ, регион, супервайзер или ТП")}
            aria-label={t("Поиск: РМ, регион, супервайзер или ТП")}
            className={`${control} w-72 pl-9 max-lg:w-full`}
          />
        </label>
        <select id="rms-sort" value={sort} onChange={(e) => setSort(e.target.value as RmSortKey)} aria-label={t("Сортировка")} className={control}>
          {RM_SORTS.map((s) => (
            <option key={s.key} value={s.key}>
              {t(s.label)}
            </option>
          ))}
        </select>
        <button
          type="button"
          className={`${control} font-medium hover:bg-muted`}
          onClick={() => setOpen(allOpen ? new Set() : new Set(rows.map((r) => r.id)))}
        >
          {allOpen ? t("Свернуть все") : t("Раскрыть все")}
        </button>
        <span className="text-xs text-ink-3 lg:ml-auto">{t("Найдено РМ: {n}", { n: num(rows.length) })}</span>
      </div>

      {rows.length === 0 ? (
        <p className="rounded-xl border border-line bg-surface px-4 py-6 text-center text-sm text-ink-2">{t("Ничего не найдено.")}</p>
      ) : (
        <ol className="space-y-3">
          {rows.map((rm, i) => (
            <li key={rm.id}>
              <RmCard rm={rm} rank={i + 1} open={open.has(rm.id)} onToggle={() => toggle(rm.id)} search={search} query={query} closed={closed} t={t} />
            </li>
          ))}
        </ol>
      )}

      <Note>
        {t(
          "Статус РМ — по выполнению плана на дату (в начале месяца — по прогнозу): зелёный от 90 %, оранжевый от 60 %, ниже — красный; выполнение за месяц до конца месяца не красим. Чёрная метка на шкале — где РМ должен быть по плану на дату. Команда РМ — регионы его направления из «Настроек продаж», супервайзеры — из настроек регионов. Статус ТП — по прогнозу выполнения его плана из Linko (у ТП с планом только в сумах — по выручке). Кадры — «Численность по регионам» HR: регионы продаж РМ совпадают с участками HR по названию; план — норматив «Штата и норматива», факт вводят РМ и HR, нехватка участка = план − факт. Опоздания — «Рабочее время» за месяц по сегодня, только у ТП с графиком.",
        )}
      </Note>
    </div>
  );
}

function RmCard({
  rm,
  rank,
  open,
  onToggle,
  search,
  query,
  closed,
  t,
}: {
  rm: RmRow;
  rank: number;
  open: boolean;
  onToggle: () => void;
  search: string;
  query: string;
  closed: boolean;
  t: T;
}) {
  const u = rm.unit;
  const tone = levelTone(rm.status);
  const subtitle = [
    rm.manager ? rm.name : null,
    `${num(u.regionCount)} ${t(plural(u.regionCount, ["регион", "региона", "регионов"]))}`,
    t("{n} ТП", { n: num(rm.team.agents) }),
    rm.team.supervisors > 0 ? t("{n} СВ", { n: num(rm.team.supervisors) }) : null,
  ].filter(Boolean);

  return (
    <article className="rounded-xl border border-line bg-surface shadow-sm">
      <button
        type="button"
        onClick={onToggle}
        aria-expanded={open}
        className="flex w-full items-start gap-3 rounded-t-xl px-4 pb-2 pt-3.5 text-left hover:bg-muted/50 focus-visible:outline focus-visible:outline-2 focus-visible:outline-accent"
      >
        <span className="mt-0.5 w-6 shrink-0 text-right text-sm font-semibold tabular-nums text-ink-3">{rank}</span>
        <span className="min-w-0 flex-1">
          <span className="block truncate text-base font-semibold text-ink">{rm.manager ?? rm.name}</span>
          <span className="block truncate text-xs text-ink-3 max-sm:whitespace-normal">
            {/* На телефоне строка переносится по частям: «32 ТП» не разрывается. */}
            {subtitle.map((part, i) => (
              <Fragment key={i}>
                {i > 0 && " · "}
                <span className="whitespace-nowrap">{part}</span>
              </Fragment>
            ))}
          </span>
        </span>
        <StatusChip level={rm.status} t={t} />
        <ChevronDown className={`mt-0.5 size-5 shrink-0 text-ink-3 transition-transform motion-reduce:transition-none ${open ? "rotate-180" : ""}`} aria-hidden />
      </button>

      <div className="px-4 pb-4 pl-13 max-sm:pl-4">
        <PlanBar unit={u} tone={tone} t={t} />
        <dl className="mt-3 grid grid-cols-3 gap-x-4 gap-y-3 sm:grid-cols-5 xl:grid-cols-9">
          <Metric label="План" value={kgText(u.planKg, t)} t={t} />
          <Metric label="Факт" value={kgText(u.planKg != null ? (u.planFactKg ?? u.factKg) : u.factKg, t)} t={t} />
          <Metric label="Выполнение" value={pct(u.execution)} tone={execTone(u.executionLevel, closed)} t={t} />
          <Metric label="План на дату" value={kgText(u.planToDateKg, t)} t={t} />
          <Metric label="Отклонение" value={u.deviationKg == null ? "—" : `${signed(u.deviationKg, kg)} ${t("кг")}`} tone={levelTone(u.executionToDateLevel)} t={t} />
          <Metric label="Прогноз" value={pct(u.forecastExecution)} tone={levelTone(u.forecastExecutionLevel)} t={t} />
          <Metric label="АКБ" value={akbText(u)} t={t} />
          <Metric label="Страйк" value={pct(u.strike)} t={t} />
          <Metric label="Выручка" value={money(u.revenue, t)} t={t} />
        </dl>
        <div className="mt-3 grid gap-3 lg:grid-cols-[minmax(0,1fr)_auto] lg:items-end">
          <TeamBar team={rm.team} t={t} />
          <div className="flex flex-wrap items-center gap-2 lg:justify-end">
            {rm.team.vacancies > 0 && (
              <span className="whitespace-nowrap rounded-full bg-warn-soft px-2 py-0.5 text-xs font-semibold text-warn">
                {t("Вакансий {n}", { n: num(rm.team.vacancies) })}
              </span>
            )}
            <FlagCountPills flags={u.flags} />
            {rm.directionPage && (
              <Link
                href={withQuery(`/sales/directions/${rm.id}`, query)}
                className="inline-flex items-center gap-1 whitespace-nowrap text-xs font-medium text-accent-strong hover:underline"
              >
                {t("Страница РМ")}
                <ArrowUpRight className="size-3.5" aria-hidden />
              </Link>
            )}
          </div>
        </div>
        <div className="mt-2.5 flex flex-wrap items-center gap-2">
          <StaffPill staff={rm.staff} t={t} />
          <LatesPill lates={rm.lates} t={t} />
        </div>
      </div>

      {open && <RmDetail rm={rm} search={search} query={query} closed={closed} t={t} />}
    </article>
  );
}

/** Кадры РМ по участкам HR: план, факт и нехватка ТП и СВР («Численность по регионам»); участков нет — пояснение. */
function StaffTable({ staff, t }: { staff: RmStaff | null; t: T }) {
  if (!staff) {
    return (
      <p className="text-xs text-ink-3">
        {t("Кадры HR не показаны: регионы РМ не совпали по названию ни с одним участком «Численности по регионам».")}
      </p>
    );
  }
  const gap = (n: number) => (n > 0 ? <b className="font-semibold text-bad">−{num(n)}</b> : <span className="text-ink-3">0</span>);
  return (
    <div>
      <h3 className="text-sm font-semibold text-ink">{t("Кадры по участкам HR")}</h3>
      <div className="mt-2 overflow-x-auto rounded-lg border border-line bg-surface">
        <table className="w-full text-sm">
          <thead>
            <tr>
              <th className={th}>{t("Участок HR")}</th>
              <th className={th}>{t("Регионы продаж")}</th>
              <th className={thNum}>{t("ТП план")}</th>
              <th className={thNum}>{t("ТП факт")}</th>
              <th className={thNum}>{t("Не хватает ТП")}</th>
              <th className={thNum}>{t("Вакансий ТП")}</th>
              <th className={thNum}>{t("СВР план")}</th>
              <th className={thNum}>{t("СВР факт")}</th>
              <th className={thNum}>{t("Не хватает СВР")}</th>
              <th className={th}>{t("Факт обновлён")}</th>
            </tr>
          </thead>
          <tbody>
            {staff.regions.map((r) => (
              <tr key={r.nodeId}>
                <td className={`${td} font-medium text-ink`}>{r.title}</td>
                <td className={`${td} text-ink-2`}>{r.salesRegions.join(", ")}</td>
                <td className={tdNum}>{num(r.tpPlan)}</td>
                <td className={tdNum}>{num(r.tpFact)}</td>
                <td className={tdNum}>{gap(r.tpShortage)}</td>
                <td className={tdNum}>{num(r.tpVacancies)}</td>
                <td className={tdNum}>{num(r.svrPlan)}</td>
                <td className={tdNum}>{num(r.svrFact)}</td>
                <td className={tdNum}>{gap(r.svrShortage)}</td>
                <td className={`${td} whitespace-nowrap text-ink-3`}>{r.factUpdatedAt ? tashkentDateTime(r.factUpdatedAt) : t("не вводили")}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function RmDetail({ rm, search, query, closed, t }: { rm: RmRow; search: string; query: string; closed: boolean; t: T }) {
  const [filter, setFilter] = useState<TeamFilter>("all");
  const counts = teamCounts(rm);
  const work = useMemo(() => workOf(rm), [rm]);
  const agents = filterTeam(agentsMatching(rm, search), filter, work);

  return (
    <div className="space-y-4 border-t border-line bg-muted/30 px-4 py-4">
      <div>
        <h3 className="text-sm font-semibold text-ink">{t("Регионы и супервайзеры")}</h3>
        <div className="mt-2 overflow-x-auto rounded-lg border border-line bg-surface">
          <table className="w-full text-sm">
            <thead>
              <tr>
                <th className={th}>{t("Регион")}</th>
                <th className={th}>{t("Супервайзер")}</th>
                <th className={thNum}>{t("План, кг")}</th>
                <th className={thNum}>{t("Факт, кг")}</th>
                <th className={thNum}>{t("Вып.")}</th>
                <th className={thNum}>{t("На дату")}</th>
                <th className={thNum}>{t("Отклонение, кг")}</th>
                <th className={thNum}>{t("Прогноз")}</th>
                <th className={thNum}>{t("ТП")}</th>
                <th className={th}>{t("Замечания")}</th>
              </tr>
            </thead>
            <tbody>
              {rm.regions.map(({ row: r, supervisor }) => (
                <tr key={r.id}>
                  <td className={td}>
                    <Link href={withQuery(`/sales/regions/${r.id}`, query)} className="font-medium text-ink hover:text-accent-strong hover:underline">
                      {r.name}
                    </Link>
                  </td>
                  <td className={`${td} text-ink-2`}>{supervisor ?? <span className="text-ink-3">{t("не указан")}</span>}</td>
                  <td className={tdNum}>{kg(r.planKg)}</td>
                  <td className={tdNum}>{kg(r.planKg != null ? (r.planFactKg ?? r.factKg) : r.factKg)}</td>
                  <td className={`${tdNum} font-semibold ${toneClass[execTone(r.executionLevel, closed)]}`}>{pct(r.execution)}</td>
                  <td className={`${tdNum} ${toneClass[levelTone(r.executionToDateLevel)]}`}>{pct(r.executionToDate)}</td>
                  <td className={`${tdNum} ${toneClass[levelTone(r.executionToDateLevel)]}`}>{signed(r.deviationKg, kg)}</td>
                  <td className={`${tdNum} ${toneClass[levelTone(r.forecastExecutionLevel)]}`}>{pct(r.forecastExecution)}</td>
                  <td className={tdNum}>{num(r.agents)}</td>
                  <td className={td}>
                    <FlagCountPills flags={r.flags} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      <StaffTable staff={rm.staff} t={t} />

      <div>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-sm font-semibold text-ink">{t("ТП команды")}</h3>
          <div className="flex flex-wrap gap-1.5" role="group" aria-label={t("Фильтр ТП")}>
            {TEAM_FILTERS.map((f) => (
              <button
                key={f.key}
                type="button"
                aria-pressed={filter === f.key}
                disabled={f.key !== "all" && counts[f.key] === 0}
                onClick={() => setFilter(f.key)}
                className={`whitespace-nowrap rounded-full border px-2.5 py-1 text-xs font-medium disabled:opacity-40 max-lg:py-2 ${
                  filter === f.key ? "border-accent bg-accent text-white" : "border-line bg-surface text-ink-2 hover:bg-muted"
                }`}
              >
                {t(f.label)} <span className="tabular-nums">{num(counts[f.key])}</span>
              </button>
            ))}
          </div>
        </div>
        {agents.length === 0 ? (
          <p className="mt-2 rounded-lg border border-line bg-surface px-3 py-4 text-center text-sm text-ink-3">{t("Нет ТП под этот фильтр.")}</p>
        ) : (
          <div className="mt-2 overflow-x-auto rounded-lg border border-line bg-surface">
            <table className="w-full text-sm">
              <thead>
                <tr>
                  <th className={th}>{t("ТП")}</th>
                  <th className={th}>{t("Регион")}</th>
                  <th className={th}>{t("Статус")}</th>
                  <th className={thNum}>{t("План")}</th>
                  <th className={thNum}>{t("Факт")}</th>
                  <th className={thNum}>{t("Вып.")}</th>
                  <th className={thNum}>{t("Прогноз")}</th>
                  <th className={thNum}>{t("АКБ")}</th>
                  <th className={thNum}>{t("Визиты")}</th>
                  <th className={thNum}>{t("Страйк")}</th>
                  <th className={thNum}>{t("Опоздания")}</th>
                  <th className={th}>{t("Замечания")}</th>
                </tr>
              </thead>
              <tbody>
                {agents.map((a) => (
                  <AgentRow key={a.agentId} a={a} work={work.get(a.agentId)} query={query} closed={closed} t={t} />
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}

function AgentRow({ a, work, query, closed, t }: { a: AgentCardRow; work: RmAgentWork | undefined; query: string; closed: boolean; t: T }) {
  // У ТП с планом только в сумах (Ташкент) — план, факт и выполнение по выручке.
  const bySum = !(a.planKg != null && a.planKg > 0) && a.revenuePlan != null && a.revenuePlan > 0;
  const status = agentStatus(a);
  const exec = bySum ? a.revenueExecution : a.execution;
  const forecast = bySum ? a.revenueForecastExecution : a.forecastExecution;

  return (
    <tr>
      <td className={`${td} min-w-48`}>
        <Link href={withQuery(`/sales/agents/${a.agentId}`, query)} className="font-medium text-ink hover:text-accent-strong hover:underline">
          {a.name}
        </Link>
        {a.isVacancy && <span className="ml-1.5 rounded bg-warn-soft px-1.5 py-0.5 text-[11px] font-semibold text-warn">{t("вакансия")}</span>}
      </td>
      <td className={`${td} whitespace-nowrap text-ink-2`}>{a.regionName}</td>
      <td className={td}>{a.isVacancy ? <span className="text-ink-3">—</span> : <StatusChip level={status} t={t} />}</td>
      <td className={tdNum}>{bySum ? money(a.revenuePlan, t) : kgText(a.planKg, t)}</td>
      <td className={tdNum}>{bySum ? money(a.revenue, t) : kgText(a.factKg, t)}</td>
      <td className={`${tdNum} font-semibold ${toneClass[execTone(bySum ? a.revenueLevel : a.executionLevel, closed)]}`}>{pct(exec)}</td>
      <td className={`${tdNum} ${toneClass[levelTone(status)]}`}>{pct(forecast)}</td>
      <td className={tdNum}>{a.akbPlan ? `${num(a.akb)} / ${num(a.akbPlan.plan)}` : num(a.akb)}</td>
      <td className={tdNum}>{num(a.visits)}</td>
      <td className={tdNum}>{pct(a.conversion)}</td>
      <td className={tdNum}>{a.isVacancy ? <span className="text-ink-3">—</span> : <LateCell work={work} t={t} />}</td>
      <td className={`${td} min-w-36`}>
        <FlagPills flags={a.flags} empty={null} />
      </td>
    </tr>
  );
}
