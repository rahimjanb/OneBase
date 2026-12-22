"use client";

import { Check, ChevronRight, History, Info, Network, Plus, Search, TriangleAlert, UsersRound, X } from "lucide-react";
import Link from "next/link";
import { useMemo, useState } from "react";
import { useLocale, useT } from "@/i18n/client";
import { formatDate } from "@/i18n/core";
import { bff } from "@/lib/bff";
import {
  beyondNorm,
  coverPct,
  defaultOpenRegion,
  factSummary,
  filterCounts,
  filterStaffing,
  groupByPm,
  noteParts,
  openedLabel,
  parseNorm,
  parseOpenCount,
  pmLine,
  regionsLabel,
  roleLabel,
  ROLES,
  statOf,
  totalsOf,
  type RoleStat,
  type Staffing as StaffingData,
  type StaffingFilter,
  type StaffingOpened,
  type StaffingRole,
  type StaffingRow,
  type StaffingTotals,
} from "@/lib/hr-staffing";

const FILTERS: { key: StaffingFilter; label: string }[] = [
  { key: "all", label: "Все" },
  { key: "gap", label: "Не хватает ставок" },
  { key: "vacancies", label: "С вакансиями" },
  { key: "over", label: "Сверх норматива" },
];

const control =
  "h-10 w-full rounded-[9px] border border-line bg-surface px-3 text-[14px] text-ink outline-none focus:border-accent focus:ring-2 focus:ring-accent/25 disabled:opacity-60";

type NormCtx = {
  canEdit: boolean;
  draft: (r: StaffingRow, role: StaffingRole) => string | undefined;
  saving: (r: StaffingRow, role: StaffingRole) => boolean;
  edit: (r: StaffingRow, role: StaffingRole, value: string) => void;
  save: (r: StaffingRow, role: StaffingRole) => Promise<void>;
  reset: (r: StaffingRow, role: StaffingRole) => void;
  error: (r: StaffingRow) => string | undefined;
  saved: (r: StaffingRow) => boolean;
};

const key = (r: StaffingRow, role: StaffingRole) => `${r.regionId}:${role}`;

/**
 * «Штат и норматив» (вкладка HR-блока «Полевого контроля»): плитки итога, «+ ставка», таблица участков по PM — норматив СВР, ТП кондитерки и
 * ТП Twizos с подписью «ставок · занято · вак. · нет ставки · снято по нормативу · сверх норматива», вакансии, на замену, не хватает ставок,
 * ТП по факту (Linko); «Агенты по факту — Linko» по участкам и история изменений норматива. Норматив правит HR (Enter или уход из поля —
 * сохранить, Esc — отменить), новую ставку открывают HR и РМ своих участков. Широкий экран — таблица, узкий — карточки.
 */
export function Staffing({ initial }: { initial: StaffingData }) {
  const t = useT();
  const [data, setData] = useState(initial);
  const [filter, setFilter] = useState<StaffingFilter>("all");
  const [query, setQuery] = useState("");
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState<Record<string, boolean>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState<Record<string, boolean>>({});

  const shown = useMemo(() => filterStaffing(data.rows, filter, query), [data, filter, query]);
  const counts = useMemo(() => filterCounts(data.rows), [data]);
  const shownTotals = totalsOf(shown, data.linkoAvailable);

  const drop = <V,>(set: React.Dispatch<React.SetStateAction<Record<string, V>>>, k: string) =>
    set((s) => {
      if (!(k in s)) return s;
      const copy = { ...s };
      delete copy[k];
      return copy;
    });

  const ctx: NormCtx = {
    canEdit: data.canEditNorm,
    draft: (r, role) => drafts[key(r, role)],
    saving: (r, role) => !!saving[key(r, role)],
    error: (r) => errors[r.regionId],
    saved: (r) => !!saved[r.regionId],
    edit: (r, role, value) => setDrafts((s) => ({ ...s, [key(r, role)]: value })),
    reset: (r, role) => {
      drop(setDrafts, key(r, role));
      drop(setErrors, r.regionId);
    },
    save: async (r, role) => {
      const k = key(r, role);
      const text = drafts[k];
      if (text === undefined || saving[k]) return;
      const value = parseNorm(text);
      if (value === null) {
        setErrors((s) => ({ ...s, [r.regionId]: t("Норматив — целое число от 0 до 999.") }));
        return;
      }
      if (value === statOf(r, role).norm) {
        drop(setDrafts, k);
        drop(setErrors, r.regionId);
        return;
      }
      setSaving((s) => ({ ...s, [k]: true }));
      drop(setErrors, r.regionId);
      try {
        const next = await bff<StaffingData>(`hr/org/staffing/${r.regionId}/norm`, { method: "PUT", body: JSON.stringify({ role, value }) });
        setData(next);
        drop(setDrafts, k);
        setSaved((s) => ({ ...s, [r.regionId]: true }));
        window.setTimeout(() => drop(setSaved, r.regionId), 2200);
      } catch (e) {
        setErrors((s) => ({ ...s, [r.regionId]: (e as Error).message }));
      } finally {
        drop(setSaving, k);
      }
    },
  };

  return (
    <div className="@container pb-24 lg:pb-6">
      <Kpis totals={data.totals} linko={data.linkoAvailable} />

      <p className="mb-4 flex items-start gap-2 text-[12.5px] leading-snug text-ink-3">
        <Info aria-hidden className="mt-px size-4 shrink-0" />
        <span>
          {data.canEditNorm
            ? t("Норматив — сколько людей должно быть на участке. Норматив ТП — это и «План ТП» «Численности по регионам», норматив СВР — «План СВР». Если ставок больше норматива, лишние вакансии снимаются: сначала новые, потом с конца штатки; занятые — «сверх норматива».")
            : t("Норматив участков задаёт HR. Вы можете открыть новую ставку на своём участке — она появится в штатке как «Вакансия — новая».")}
        </span>
      </p>

      {data.canOpenSlots && <OpenSlots rows={data.rows} onOpened={setData} />}

      {/* Фильтры, поиск, ссылки на «Численность» и «Оргструктуру». */}
      <div className="mb-4 flex flex-wrap items-center gap-2.5">
        <div className="flex flex-wrap gap-2" role="group" aria-label={t("Фильтр")}>
          {FILTERS.map((f) => (
            <button
              key={f.key}
              type="button"
              aria-pressed={filter === f.key}
              onClick={() => setFilter(f.key)}
              className={`flex h-9 items-center gap-1.5 rounded-full border px-3.5 text-[13px] font-medium transition-colors ${
                filter === f.key ? "border-ink bg-ink text-surface-solid" : "border-line bg-surface text-ink-2 hover:text-ink"
              }`}
            >
              {t(f.label)}
              <span className={`tabular-nums ${filter === f.key ? "opacity-70" : "text-ink-3"}`}>{counts[f.key]}</span>
            </button>
          ))}
        </div>
        <span className="hidden flex-1 @min-[900px]:block" />
        <div className="relative flex h-10 min-w-0 flex-1 basis-full items-center rounded-[10px] border border-line bg-surface focus-within:border-accent focus-within:ring-2 focus-within:ring-accent/25 @min-[560px]:basis-0 @min-[900px]:w-[240px] @min-[900px]:flex-none @min-[900px]:basis-auto">
          <Search aria-hidden className="ml-3 size-4 shrink-0 text-ink-3" strokeWidth={1.8} />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => e.key === "Escape" && setQuery("")}
            placeholder={t("Найти участок или дилера")}
            aria-label={t("Найти участок или дилера")}
            className="h-full min-w-0 flex-1 bg-transparent px-2.5 text-[14px] text-ink outline-none placeholder:text-ink-3 [&::-webkit-search-cancel-button]:hidden"
          />
          {query && (
            <button type="button" onClick={() => setQuery("")} aria-label={t("Очистить")} className="mr-1.5 grid size-6 shrink-0 place-items-center rounded-md text-ink-3 hover:bg-muted">
              <X aria-hidden className="size-3.5" />
            </button>
          )}
        </div>
        <Link
          href="/hr/org/headcount"
          className="flex h-10 items-center gap-1.5 rounded-[10px] border border-line bg-surface px-3.5 text-[13px] font-medium text-ink-2 hover:text-ink"
        >
          <UsersRound aria-hidden className="size-4" strokeWidth={1.8} />
          {t("Численность")}
        </Link>
        {data.scope === "all" && (
          <Link href="/hr/org" className="flex h-10 items-center gap-1.5 rounded-[10px] border border-line bg-surface px-3.5 text-[13px] font-medium text-ink-2 hover:text-ink">
            <Network aria-hidden className="size-4" strokeWidth={1.8} />
            {t("Оргструктура")}
          </Link>
        )}
      </div>

      {data.rows.length === 0 ? (
        <Empty text={t("В оргструктуре пока нет участков (регионов).")} />
      ) : shown.length === 0 ? (
        <Empty text={t("Участков не найдено — измените фильтр или поиск.")} />
      ) : (
        <>
          <div className="hidden @min-[1180px]:block">
            <StaffingTable rows={shown} totals={shownTotals} all={data.rows.length} linko={data.linkoAvailable} ctx={ctx} />
          </div>
          <div className="grid gap-3 @min-[700px]:grid-cols-2 @min-[1180px]:hidden">
            {shown.map((r) => (
              <StaffingCard key={r.regionId} row={r} linko={data.linkoAvailable} ctx={ctx} />
            ))}
          </div>
        </>
      )}

      <FactBlock data={data} rows={shown} />
      <NormHistory data={data} />
    </div>
  );
}

/** Плитки итога: норматив, ставки, работают, ТП по факту (Linko), вакансии, на замену, не хватает ставок. */
function Kpis({ totals, linko }: { totals: StaffingTotals; linko: boolean }) {
  const t = useT();
  const pct = coverPct(totals.norm, totals.busy);
  const cut = totals.svr.cut + totals.tpCandy.cut + totals.tpTwizos.cut;
  const tiles: { label: string; value: number | string; hint?: string | null; bad?: boolean }[] = [
    {
      label: t("Норматив штата"),
      value: totals.norm,
      hint: t("СВР {svr} · ТП {tp}", { svr: totals.svr.norm, tp: totals.tpCandy.norm + totals.tpTwizos.norm }),
    },
    { label: t("Ставок в штатке"), value: totals.slots, hint: cut > 0 ? t("снято по нормативу: {n}", { n: cut }) : regionsLabel(totals.regions, t) },
    { label: t("Работают"), value: totals.busy, hint: pct === null ? null : t("{pct}% норматива", { pct }) },
    {
      label: t("ТП по факту (Linko)"),
      value: linko && totals.linkoTp !== null ? totals.linkoTp : "—",
      hint: linko ? t("по штатке ТП: {n}", { n: totals.tpBusy }) : t("нет данных Linko"),
    },
    { label: t("Открытых вакансий"), value: totals.vacancies },
    { label: t("На замену"), value: totals.replacing },
    { label: t("Не хватает ставок"), value: totals.gap, bad: totals.gap > 0, hint: t("до норматива") },
  ];
  return (
    <div className="mb-4 grid grid-cols-2 gap-2.5 @min-[640px]:grid-cols-4 @min-[1100px]:grid-cols-7">
      {tiles.map((tile, i) => (
        <div
          key={tile.label}
          className={`flex min-w-0 flex-col gap-1.5 rounded-2xl border bg-surface px-4 py-3.5 ${tile.bad ? "border-bad/25" : "border-line"} ${
            i === tiles.length - 1 ? "col-span-2 @min-[640px]:col-span-1" : ""
          }`}
        >
          <span className="line-clamp-2 text-[12.5px] text-ink-2">{tile.label}</span>
          <span className={`text-[26px] font-bold leading-none tabular-nums ${tile.bad ? "text-bad" : "text-ink"}`}>{tile.value}</span>
          {tile.hint && <span className="line-clamp-2 text-[12px] leading-snug text-ink-3">{tile.hint}</span>}
        </div>
      ))}
    </div>
  );
}

/** «+ ставка»: участок, должность, сколько (1–10), территория / районы. Сверх норматива — предупреждение до отправки. */
function OpenSlots({ rows, onOpened }: { rows: StaffingRow[]; onOpened: (data: StaffingData) => void }) {
  const t = useT();
  const own = rows.filter((r) => r.canOpenSlots);
  const first = defaultOpenRegion(rows);
  const [regionId, setRegionId] = useState(first?.regionId ?? "");
  const [role, setRole] = useState<StaffingRole>(first?.role ?? "tp_candy");
  const [count, setCount] = useState("1");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);

  const row = own.find((r) => r.regionId === regionId) ?? own[0];
  if (!row) return null;
  const stat = statOf(row, role);
  const n = parseOpenCount(count);
  const over = n === null ? 0 : beyondNorm(stat, n);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy) return;
    if (n === null) return setError(t("Сколько ставок открыть — от 1 до 10."));
    setBusy(true);
    setError(null);
    setDone(null);
    try {
      const res = await bff<StaffingOpened>(`hr/org/staffing/${row.regionId}/slots`, {
        method: "POST",
        body: JSON.stringify({ role, count: n, note: note.trim() || null }),
      });
      onOpened(res.staffing);
      setDone(`${row.title} · ${roleLabel(role, t)} — ${openedLabel(res.codes, t)}`);
      setCount("1");
      setNote("");
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const label = "mb-1 block text-[12px] font-medium text-ink-2";
  return (
    <section className="mb-4 rounded-2xl border border-line bg-surface p-4" aria-labelledby="staffing-open">
      <h2 id="staffing-open" className="mb-3 flex items-center gap-2 text-[14px] font-bold text-ink">
        <Plus aria-hidden className="size-4 text-accent-strong" strokeWidth={2.2} />
        {t("Открыть новую ставку")}
      </h2>
      <form onSubmit={submit} className="grid gap-3 @min-[640px]:grid-cols-2 @min-[1000px]:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)_96px_minmax(0,1.6fr)_auto] @min-[1000px]:items-end">
        <label className="min-w-0">
          <span className={label}>{t("Участок")}</span>
          <select value={row.regionId} onChange={(e) => setRegionId(e.target.value)} disabled={busy} className={control}>
            {own.map((r) => (
              <option key={r.regionId} value={r.regionId}>
                {r.title}
              </option>
            ))}
          </select>
        </label>
        <label className="min-w-0">
          <span className={label}>{t("Должность")}</span>
          <select value={role} onChange={(e) => setRole(e.target.value as StaffingRole)} disabled={busy} className={control}>
            {ROLES.map((r) => (
              <option key={r} value={r}>
                {roleLabel(r, t)}
              </option>
            ))}
          </select>
        </label>
        <label className="min-w-0">
          <span className={label}>{t("Сколько")}</span>
          <input
            type="text"
            inputMode="numeric"
            pattern="[0-9]*"
            maxLength={2}
            value={count}
            disabled={busy}
            onChange={(e) => setCount(e.target.value.replace(/[^\d]/g, ""))}
            className={`${control} text-center tabular-nums`}
          />
        </label>
        <label className="min-w-0">
          <span className={label}>{t("Территория / районы")}</span>
          <input
            type="text"
            value={note}
            maxLength={300}
            disabled={busy}
            onChange={(e) => setNote(e.target.value)}
            placeholder={t("Необязательно")}
            className={control}
          />
        </label>
        <button
          type="submit"
          disabled={busy}
          className="flex h-10 items-center justify-center gap-1.5 rounded-[10px] bg-accent px-4 text-[13.5px] font-semibold text-white hover:bg-accent-strong disabled:opacity-60 @min-[640px]:col-span-2 @min-[1000px]:col-span-1"
        >
          <Plus aria-hidden className="size-4" strokeWidth={2.2} />
          {busy ? t("Открываем…") : t("Открыть ставку")}
        </button>
      </form>
      <p className="mt-2.5 text-[12.5px] text-ink-3">
        {t("{region}, {role}: норматив {norm} · ставок {slots} · нет ставки {gap}", {
          region: row.title,
          role: roleLabel(role, t),
          norm: stat.norm,
          slots: stat.slots,
          gap: stat.gap,
        })}
      </p>
      {over > 0 && (
        <p className="mt-2 flex items-start gap-2 rounded-lg bg-warn-soft px-3 py-2 text-[12.5px] text-ink">
          <TriangleAlert aria-hidden className="mt-px size-4 shrink-0 text-warn" />
          <span>
            {t("Сверх норматива: {over} из {n}. Такие ставки сразу будут «сняты по нормативу», пока HR не поднимет норматив участка.", { over, n: n ?? 0 })}
          </span>
        </p>
      )}
      {error && (
        <p role="alert" className="mt-2 rounded-lg bg-bad-soft px-3 py-2 text-[13px] text-bad">
          {error}
        </p>
      )}
      {done && (
        <p role="status" className="mt-2 flex items-start gap-1.5 text-[13px] font-semibold text-ok">
          <Check aria-hidden className="mt-px size-4 shrink-0" />
          <span>{done}</span>
        </p>
      )}
    </section>
  );
}

/** Норматив должности: поле (HR) или число; под ним — «ставок · занято · вак. · нет ставки · снято по нормативу · сверх норматива». */
function NormCell({ row, role, ctx, wide = false }: { row: StaffingRow; role: StaffingRole; ctx: NormCtx; wide?: boolean }) {
  const t = useT();
  const stat = statOf(row, role);
  const draft = ctx.draft(row, role);
  const value = draft ?? String(stat.norm);
  const changed = draft !== undefined && draft.trim() !== String(stat.norm);
  return (
    <span className="block min-w-0">
      {ctx.canEdit ? (
        <input
          type="text"
          inputMode="numeric"
          pattern="[0-9]*"
          maxLength={3}
          value={value}
          disabled={ctx.saving(row, role)}
          aria-label={t("Норматив {role} — {region}", { role: roleLabel(role, t), region: row.title })}
          onChange={(e) => ctx.edit(row, role, e.target.value.replace(/[^\d]/g, ""))}
          onBlur={() => changed && void ctx.save(row, role)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              void ctx.save(row, role);
            }
            if (e.key === "Escape") ctx.reset(row, role);
          }}
          className={`h-9 rounded-[8px] border px-2 text-center text-[15px] font-semibold tabular-nums text-ink outline-none focus:border-accent focus:ring-2 focus:ring-accent/25 disabled:opacity-60 ${
            wide ? "w-full" : "w-[64px]"
          } ${changed ? "border-accent bg-accent-soft" : "border-line bg-surface"}`}
        />
      ) : (
        <span className="block text-[15px] font-semibold tabular-nums text-ink">{stat.norm}</span>
      )}
      <Note stat={stat} />
    </span>
  );
}

function Note({ stat }: { stat: RoleStat }) {
  const t = useT();
  const parts = noteParts(stat, t);
  if (parts.length === 0) return <span className="mt-1 block text-[11.5px] text-ink-3">{t("ставок нет")}</span>;
  const tone = { plain: "text-ink-3", bad: "font-semibold text-bad", warn: "font-semibold text-warn", muted: "italic text-ink-3" };
  return (
    <span className="mt-1 block text-[11.5px] leading-snug">
      {parts.map((p, i) => (
        <span key={p.text} className={tone[p.tone]}>
          {i > 0 && <span className="not-italic text-ink-3"> · </span>}
          {p.text}
        </span>
      ))}
    </span>
  );
}

function RegionName({ row }: { row: StaffingRow }) {
  const t = useT();
  return (
    <span className="block min-w-0">
      <span className="block text-[14px] font-semibold leading-snug text-ink">{row.title}</span>
      <span className="block truncate text-[12px] text-ink-3" title={row.dealer ?? undefined}>
        {row.dealer ? t("Дилер: {name}", { name: row.dealer }) : t("Дилер не указан")}
      </span>
    </span>
  );
}

function RowStatus({ row, ctx }: { row: StaffingRow; ctx: NormCtx }) {
  const t = useT();
  const error = ctx.error(row);
  if (error)
    return (
      <span role="alert" className="mt-1 block text-[12.5px] text-bad">
        {error}
      </span>
    );
  if (ctx.saved(row))
    return (
      <span role="status" className="mt-1 inline-flex items-center gap-1 text-[12px] font-semibold text-ok">
        <Check aria-hidden className="size-3.5" />
        {t("Норматив сохранён")}
      </span>
    );
  return null;
}

function Gap({ value }: { value: number }) {
  if (value > 0)
    return <span className="inline-flex min-w-[36px] justify-center rounded-full bg-bad-soft px-2 py-0.5 text-[13px] font-bold tabular-nums text-bad">−{value}</span>;
  return <span className="inline-flex min-w-[36px] justify-center text-[13px] tabular-nums text-ok">0</span>;
}

function LinkoTp({ row, linko }: { row: StaffingRow; linko: boolean }) {
  const t = useT();
  if (!linko) return <span className="text-ink-3">—</span>;
  if (row.linkoTp === null)
    return (
      <span className="text-[12px] text-ink-3" title={t("Филиал Linko для участка не найден")}>
        {t("нет филиала")}
      </span>
    );
  return (
    <span className="block" title={row.linkoBranches.length ? t("Филиалы Linko: {list}", { list: row.linkoBranches.join(", ") }) : undefined}>
      <span className="text-[14px] font-semibold tabular-nums text-ink">{row.linkoTp}</span>
      <span className="block whitespace-nowrap text-[11.5px] text-ink-3">{t("штат {n}", { n: row.tpBusy })}</span>
    </span>
  );
}

/** Таблица (широкий экран): участки по PM, нормативы трёх должностей, итоги участка и ТП по факту; строка «Итого» показанных участков. */
function StaffingTable({ rows, totals, all, linko, ctx }: { rows: StaffingRow[]; totals: StaffingTotals; all: number; linko: boolean; ctx: NormCtx }) {
  const t = useT();
  const th = "px-3 py-2 text-[12px] font-semibold text-ink-2";
  const td = "px-3 py-2.5 align-top";
  const num = `${td} text-center text-[14px] tabular-nums`;
  const groups = groupByPm(rows);
  return (
    <div className="overflow-x-auto rounded-2xl border border-line bg-surface">
      <table className="w-full min-w-[1120px] border-collapse text-left">
        <thead>
          <tr className="border-b border-line bg-muted/60">
            <th rowSpan={2} className={`${th} w-[20%] align-bottom`}>
              {t("Участок")}
            </th>
            <th colSpan={3} className={`${th} border-l border-line text-center`}>
              {t("Норматив по должностям")}
            </th>
            <th colSpan={7} className={`${th} border-l border-line text-center`}>
              {t("Участок всего")}
            </th>
          </tr>
          <tr className="border-b border-line bg-muted/60">
            {ROLES.map((role, i) => (
              <th key={role} className={`${th} w-[15%] ${i === 0 ? "border-l border-line" : ""}`}>
                {roleLabel(role, t)}
              </th>
            ))}
            <th className={`${th} border-l border-line text-center`}>{t("Норматив")}</th>
            <th className={`${th} text-center`}>{t("Ставок")}</th>
            <th className={`${th} text-center`}>{t("Работают")}</th>
            <th className={`${th} text-center`}>{t("Вакансий")}</th>
            <th className={`${th} text-center`}>{t("На замену")}</th>
            <th className={`${th} text-center`}>{t("Не хватает")}</th>
            <th className={`${th} text-center`}>{t("ТП по факту")}</th>
          </tr>
        </thead>
        {groups.map((g) => (
          <tbody key={g.key || g.rows[0].regionId}>
            <tr className="border-b border-line bg-muted/30">
              <td colSpan={11} className="px-3 py-1.5 text-[12px] font-bold uppercase tracking-[0.04em] text-ink-2">
                {pmLine(g) ?? t("Без PM")}
                <span className="ml-2 font-normal normal-case tracking-normal text-ink-3">{regionsLabel(g.rows.length, t)}</span>
              </td>
            </tr>
            {g.rows.map((r) => (
              <tr key={r.regionId} className={`border-b border-line ${r.gap > 0 ? "bg-bad-soft/30" : ""}`}>
                <td className={td}>
                  <RegionName row={r} />
                  <RowStatus row={r} ctx={ctx} />
                </td>
                {ROLES.map((role, i) => (
                  <td key={role} className={`${td} ${i === 0 ? "border-l border-line" : ""}`}>
                    <NormCell row={r} role={role} ctx={ctx} />
                  </td>
                ))}
                <td className={`${num} border-l border-line font-semibold`}>{r.norm}</td>
                <td className={num}>{r.slots}</td>
                <td className={num}>{r.busy}</td>
                <td className={`${num} ${r.vacancies > 0 ? "text-ink" : "text-ink-3"}`}>{r.vacancies}</td>
                <td className={`${num} ${r.replacing > 0 ? "text-warn" : "text-ink-3"}`}>{r.replacing}</td>
                <td className={`${td} text-center`}>
                  <Gap value={r.gap} />
                </td>
                <td className={`${td} text-center`}>
                  <LinkoTp row={r} linko={linko} />
                </td>
              </tr>
            ))}
          </tbody>
        ))}
        <tfoot>
          <tr className="border-t border-line-strong bg-muted/60 text-[14px] font-bold tabular-nums text-ink">
            <td className={td}>
              {t("Итого")}
              {rows.length < all && <span className="ml-2 text-[12px] font-normal text-ink-3">{t("показано {n} из {all}", { n: rows.length, all })}</span>}
            </td>
            {([totals.svr, totals.tpCandy, totals.tpTwizos] as RoleStat[]).map((s, i) => (
              <td key={ROLES[i]} className={`${td} ${i === 0 ? "border-l border-line" : ""}`}>
                {s.norm}
                <span className="block text-[11.5px] font-normal">
                  <Note stat={s} />
                </span>
              </td>
            ))}
            <td className={`${num} border-l border-line`}>{totals.norm}</td>
            <td className={num}>{totals.slots}</td>
            <td className={num}>{totals.busy}</td>
            <td className={num}>{totals.vacancies}</td>
            <td className={num}>{totals.replacing}</td>
            <td className={`${num} ${totals.gap > 0 ? "text-bad" : ""}`}>{totals.gap > 0 ? `−${totals.gap}` : 0}</td>
            <td className={num}>{linko && totals.linkoTp !== null ? totals.linkoTp : "—"}</td>
          </tr>
        </tfoot>
      </table>
    </div>
  );
}

/** Карточка участка (узкий экран): нормативы трёх должностей блоками, ниже — итоги участка. */
function StaffingCard({ row: r, linko, ctx }: { row: StaffingRow; linko: boolean; ctx: NormCtx }) {
  const t = useT();
  const pm = pmLine({ title: r.pmTitle, person: r.pmPerson });
  const cell = "grid min-w-0 gap-0.5 rounded-lg bg-muted px-2.5 py-2";
  const label = "text-[11px] font-medium text-ink-3";
  const value = "text-[15px] font-semibold tabular-nums text-ink";
  return (
    <article className={`rounded-2xl border bg-surface p-4 ${r.gap > 0 ? "border-bad/25" : "border-line"}`}>
      <div className="mb-3">
        <RegionName row={r} />
        {pm && <span className="block truncate text-[12px] text-ink-3">{pm}</span>}
        <RowStatus row={r} ctx={ctx} />
      </div>
      <div className="grid gap-2">
        {ROLES.map((role) => (
          <section key={role} className="grid grid-cols-[minmax(0,1fr)_72px] items-start gap-3 rounded-xl border border-line px-3 py-2.5">
            <span className="min-w-0">
              <span className="block text-[12px] font-bold text-ink-2">{roleLabel(role, t)}</span>
              <Note stat={statOf(r, role)} />
            </span>
            <span className="grid gap-0.5 text-right">
              <span className={label}>{t("Норматив")}</span>
              {ctx.canEdit ? <NormInputOnly row={r} role={role} ctx={ctx} /> : <span className={value}>{statOf(r, role).norm}</span>}
            </span>
          </section>
        ))}
      </div>
      <div className="mt-2 grid grid-cols-3 gap-2">
        <span className={cell}>
          <span className={label}>{t("Ставок")}</span>
          <span className={value}>{r.slots}</span>
        </span>
        <span className={cell}>
          <span className={label}>{t("Работают")}</span>
          <span className={value}>{r.busy}</span>
        </span>
        <span className={cell}>
          <span className={label}>{t("Вакансий")}</span>
          <span className={value}>{r.vacancies}</span>
        </span>
        <span className={cell}>
          <span className={label}>{t("На замену")}</span>
          <span className={value}>{r.replacing}</span>
        </span>
        <span className={cell}>
          <span className={label}>{t("Не хватает")}</span>
          <span className={`${value} ${r.gap > 0 ? "text-bad" : ""}`}>{r.gap > 0 ? `−${r.gap}` : 0}</span>
        </span>
        <span className={cell}>
          <span className={label}>{t("ТП по факту")}</span>
          <span className="text-[13px]">
            <LinkoTp row={r} linko={linko} />
          </span>
        </span>
      </div>
    </article>
  );
}

/** Поле норматива без подписи (карточка: подпись слева). */
function NormInputOnly({ row, role, ctx }: { row: StaffingRow; role: StaffingRole; ctx: NormCtx }) {
  const t = useT();
  const stat = statOf(row, role);
  const draft = ctx.draft(row, role);
  const changed = draft !== undefined && draft.trim() !== String(stat.norm);
  return (
    <input
      type="text"
      inputMode="numeric"
      pattern="[0-9]*"
      maxLength={3}
      value={draft ?? String(stat.norm)}
      disabled={ctx.saving(row, role)}
      aria-label={t("Норматив {role} — {region}", { role: roleLabel(role, t), region: row.title })}
      onChange={(e) => ctx.edit(row, role, e.target.value.replace(/[^\d]/g, ""))}
      onBlur={() => changed && void ctx.save(row, role)}
      onKeyDown={(e) => {
        if (e.key === "Enter") {
          e.preventDefault();
          void ctx.save(row, role);
        }
        if (e.key === "Escape") ctx.reset(row, role);
      }}
      className={`h-10 w-full rounded-[8px] border px-2 text-center text-[16px] font-semibold tabular-nums text-ink outline-none focus:border-accent focus:ring-2 focus:ring-accent/25 disabled:opacity-60 ${
        changed ? "border-accent bg-accent-soft" : "border-line bg-surface"
      }`}
    />
  );
}

/** «Агенты по факту — Linko»: по участку — ТП с заказами за 30 дней, кто из них в штатке, и ставки «работает», у которых нет заказов. */
function FactBlock({ data, rows }: { data: StaffingData; rows: StaffingRow[] }) {
  const t = useT();
  const locale = useLocale();
  const day = (iso: string) => formatDate(new Date(`${iso}T00:00:00`), locale, { day: "numeric", month: "short" });
  const kg = (v: number) => Math.round(v).toLocaleString("ru-RU");
  const list = rows.filter((r) => r.linkoTp !== null || r.agents.length > 0 || r.silent.length > 0);
  return (
    <section className="mt-6" aria-labelledby="staffing-fact">
      <h2 id="staffing-fact" className="mb-1 text-[15px] font-bold text-ink">
        {t("Агенты по факту — Linko")}
      </h2>
      <p className="mb-3 text-[12.5px] text-ink-3">
        {data.linkoAvailable
          ? t("Агенты с заказами за 30 дней ({from} – {to}), участок — по филиалу Linko, где у агента больше заказов. «В штатке» — код CRM ставки совпадает с агентом Linko.", {
              from: day(data.linkoFrom),
              to: day(data.linkoTo),
            })
          : t("Данных Linko нет — сравнить штатку с фактом сейчас нельзя.")}
      </p>
      {data.linkoAvailable && list.length === 0 && <Empty text={t("Филиалы Linko не сопоставлены ни с одним показанным участком.")} />}
      <div className="grid gap-2">
        {list.map((r) => {
          const s = factSummary(r);
          return (
            <details key={r.regionId} className="group rounded-xl border border-line bg-surface">
              <summary className="flex cursor-pointer list-none flex-wrap items-center gap-x-3 gap-y-1.5 px-4 py-3 [&::-webkit-details-marker]:hidden">
                <ChevronRight aria-hidden className="size-4 shrink-0 text-ink-3 transition-transform group-open:rotate-90" />
                <span className="min-w-0 flex-1 basis-[180px] text-[14px] font-semibold text-ink">{r.title}</span>
                <span className="flex w-full flex-wrap gap-1.5 pl-7 text-[12px] @min-[640px]:w-auto @min-[640px]:pl-0">
                  <Chip text={t("по факту ТП {n}", { n: s.fact ?? 0 })} />
                  <Chip text={t("в штатке работают {n}", { n: r.tpBusy })} />
                  {s.notInStaff > 0 && <Chip text={t("не в штатке {n}", { n: s.notInStaff })} tone="warn" />}
                  {s.silent > 0 && <Chip text={t("в штатке, но нет заказов {n}", { n: s.silent })} tone="bad" />}
                </span>
              </summary>
              <div className="border-t border-line px-4 py-3">
                {r.linkoBranches.length > 0 && (
                  <p className="mb-2 text-[12px] text-ink-3">{t("Филиалы Linko: {list}", { list: r.linkoBranches.join(", ") })}</p>
                )}
                {r.agents.length === 0 ? (
                  <p className="text-[13px] text-ink-3">{t("За 30 дней заказов агентов нет.")}</p>
                ) : (
                  <div className="overflow-x-auto">
                    <table className="w-full min-w-[720px] border-collapse text-left text-[13px]">
                      <thead>
                        <tr className="border-b border-line text-[12px] text-ink-2">
                          <th className="py-1.5 pr-3 font-semibold">{t("Код")}</th>
                          <th className="py-1.5 pr-3 font-semibold">{t("Агент")}</th>
                          <th className="py-1.5 pr-3 font-semibold">{t("Тип")}</th>
                          <th className="py-1.5 pr-3 text-right font-semibold">{t("Заказов 30 дн.")}</th>
                          <th className="py-1.5 pr-3 text-right font-semibold">{t("Кг 30 дн.")}</th>
                          <th className="py-1.5 pr-3 text-right font-semibold">{t("Кг в месяце")}</th>
                          <th className="py-1.5 pr-3 font-semibold">{t("Последний заказ")}</th>
                          <th className="py-1.5 font-semibold">{t("В штатке")}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {r.agents.map((a) => (
                          <tr key={a.linkoUserId} className="border-b border-line last:border-b-0">
                            <td className="py-1.5 pr-3 tabular-nums text-ink-3">{a.linkoUserId}</td>
                            <td className="py-1.5 pr-3 text-ink">
                              {a.name}
                              {!a.active && <span className="ml-1.5 text-[11.5px] text-ink-3">{t("не активен в Linko")}</span>}
                              {a.job && <span className="block text-[11.5px] text-ink-3">{t("Должность Linko: {job}", { job: a.job })}</span>}
                            </td>
                            <td className="py-1.5 pr-3 text-ink-2">{a.type === "svr" ? t("СВР") : t("ТП")}</td>
                            <td className="py-1.5 pr-3 text-right tabular-nums">{a.orders}</td>
                            <td className="py-1.5 pr-3 text-right tabular-nums">{kg(a.kg)}</td>
                            <td className="py-1.5 pr-3 text-right tabular-nums">{kg(a.kgMonth)}</td>
                            <td className="py-1.5 pr-3 tabular-nums text-ink-2">{a.lastOrder ? day(a.lastOrder) : "—"}</td>
                            <td className="py-1.5">
                              {a.inStaff ? (
                                <span className="font-semibold text-ok">{t("да")}</span>
                              ) : (
                                <span className="font-semibold text-warn">{t("нет")}</span>
                              )}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                {r.silent.length > 0 && (
                  <div className="mt-3 rounded-lg bg-bad-soft/50 px-3 py-2">
                    <p className="mb-1 text-[12.5px] font-semibold text-bad">{t("В штатке «работает», но заказов в Linko за 30 дней нет:")}</p>
                    <ul className="grid gap-0.5 text-[12.5px] text-ink-2">
                      {r.silent.map((s) => (
                        <li key={s.code}>
                          <span className="font-semibold tabular-nums text-ink">{s.code}</span> · {s.personName ?? t("без ФИО")} ·{" "}
                          <span className="tabular-nums">{t("код CRM {n}", { n: s.linkoUserId })}</span>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>
            </details>
          );
        })}
      </div>
    </section>
  );
}

function Chip({ text, tone = "plain" }: { text: string; tone?: "plain" | "warn" | "bad" }) {
  const cls = tone === "bad" ? "bg-bad-soft text-bad" : tone === "warn" ? "bg-warn-soft text-ink" : "bg-muted text-ink-2";
  return <span className={`rounded-full px-2.5 py-0.5 font-medium tabular-nums ${cls}`}>{text}</span>;
}

/** История изменений норматива: последние 12 изменений показанных участков. */
function NormHistory({ data }: { data: StaffingData }) {
  const t = useT();
  const locale = useLocale();
  if (data.history.length === 0) return null;
  const at = (iso: string) => formatDate(new Date(iso), locale, { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
  return (
    <section className="mt-6" aria-labelledby="staffing-history">
      <h2 id="staffing-history" className="mb-3 flex items-center gap-2 text-[15px] font-bold text-ink">
        <History aria-hidden className="size-4 text-ink-3" />
        {t("История изменений норматива")}
      </h2>
      <ul className="divide-y divide-line overflow-hidden rounded-2xl border border-line bg-surface">
        {data.history.map((h, i) => (
          <li
            key={`${h.at}-${h.regionId}-${h.role}-${i}`}
            className="grid gap-x-4 gap-y-0.5 px-4 py-2.5 text-[13px] @min-[800px]:grid-cols-[140px_minmax(0,1fr)_minmax(0,1.2fr)_140px_110px] @min-[800px]:items-center"
          >
            <span className="tabular-nums text-ink-3">{at(h.at)}</span>
            <span className="truncate text-ink-2">{h.by ?? "—"}</span>
            <span className="truncate font-semibold text-ink">{h.region}</span>
            <span className="text-ink-2">{roleLabel(h.role, t)}</span>
            <span className="font-semibold tabular-nums text-ink @min-[800px]:text-right">
              {h.from} → {h.to}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}

function Empty({ text }: { text: string }) {
  return <p className="rounded-xl border border-dashed border-line bg-surface/60 px-6 py-10 text-center text-sm text-ink-3">{text}</p>;
}
