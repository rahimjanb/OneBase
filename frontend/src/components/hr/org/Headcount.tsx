"use client";

import { ArrowDownWideNarrow, Check, ClipboardCheck, Info, ListTree, Network, RotateCcw, Search, X } from "lucide-react";
import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { useLocale, useT } from "@/i18n/client";
import { formatDate } from "@/i18n/core";
import { bff } from "@/lib/bff";
import {
  draftOf,
  editable,
  filterFrom,
  filterHeadcount,
  headcountPatch,
  isDirty,
  linkoLabel,
  pmLine,
  regionsCountLabel,
  sortHeadcount,
  staffedPct,
  surplus,
  totalsOf,
  type Headcount as HeadcountData,
  type HeadcountDraft,
  type HeadcountField,
  type HeadcountFilter,
  type HeadcountRow,
  type HeadcountSort,
  type HeadcountTotals,
} from "@/lib/hr-headcount";

const FILTERS: { key: HeadcountFilter; label: string }[] = [
  { key: "all", label: "Все" },
  { key: "tp", label: "С нехваткой ТП" },
  { key: "svr", label: "С нехваткой СВР" },
];

type RowState = { draft?: HeadcountDraft; saving?: boolean; error?: string; saved?: boolean };

/**
 * «Численность по регионам»: плитки итога (ТП и СВР — план, факт, нехватка; регионов с нехваткой), фильтры, поиск по региону и сортировка
 * по нехватке. Широкий экран — таблица, узкий — карточки (по ширине контейнера). Факт вводят РМ своих регионов и HR, план — только HR:
 * поля появляются только там, где их можно править; строка сохраняется целиком кнопкой «Сохранить» или Enter, Esc — отменить.
 */
export function Headcount({ initial }: { initial: HeadcountData }) {
  const t = useT();
  const [data, setData] = useState(initial);
  const [filter, setFilter] = useState<HeadcountFilter>("all");
  const [query, setQuery] = useState("");
  const [sort, setSort] = useState<HeadcountSort>("tree");
  const [rows, setRows] = useState<Record<string, RowState>>({});

  // Ссылка с фильтром (?filter=tp|svr) — из «Оргструктуры» и «Обзора».
  useEffect(() => {
    const f = filterFrom(new URLSearchParams(window.location.search).get("filter"));
    if (f !== "all") setFilter(f);
  }, []);

  const shown = useMemo(() => sortHeadcount(filterHeadcount(data.rows, filter, query), sort), [data, filter, query, sort]);
  const counts = useMemo(
    () => ({ all: data.rows.length, tp: data.totals.regionsWithTpShortage, svr: data.totals.regionsWithSvrShortage }),
    [data],
  );

  const patchRow = (id: string, next: RowState | null) =>
    setRows((s) => {
      const copy = { ...s };
      if (next) copy[id] = next;
      else delete copy[id];
      return copy;
    });

  const edit = (r: HeadcountRow, field: HeadcountField, value: string) => {
    const current = rows[r.nodeId];
    patchRow(r.nodeId, { draft: { ...(current?.draft ?? draftOf(r)), [field]: value } });
  };

  const reset = (r: HeadcountRow) => patchRow(r.nodeId, null);

  const save = async (r: HeadcountRow) => {
    const state = rows[r.nodeId];
    if (!state?.draft || state.saving) return;
    const { body, error } = headcountPatch(r, state.draft);
    if (error) return patchRow(r.nodeId, { ...state, error: t(error) });
    if (!body) return reset(r);
    patchRow(r.nodeId, { ...state, saving: true, error: undefined });
    try {
      const next = await bff<HeadcountData>(`hr/org/nodes/${r.nodeId}/fact`, { method: "PUT", body: JSON.stringify(body) });
      setData(next);
      patchRow(r.nodeId, { saved: true });
      window.setTimeout(
        () =>
          setRows((s) => {
            if (!s[r.nodeId]?.saved) return s;
            const copy = { ...s };
            delete copy[r.nodeId];
            return copy;
          }),
        2200,
      );
    } catch (e) {
      patchRow(r.nodeId, { ...state, saving: false, error: (e as Error).message });
    }
  };

  const ctx: RowCtx = { state: (r) => rows[r.nodeId] ?? {}, edit, save, reset };
  const shownTotals = totalsOf(shown);

  return (
    <div className="@container pb-24 lg:pb-6">
      <Kpis totals={data.totals} />

      <p className="mb-4 flex items-start gap-2 text-[12.5px] leading-snug text-ink-3">
        <Info aria-hidden className="mt-px size-4 shrink-0" />
        <span>
          {data.scope === "all"
            ? t("План — норматив «Штата и норматива»: ТП (кондитерка и Twizos) и СВР участка. Факт вводят региональные менеджеры своих регионов и HR. Нехватка = план − факт.")
            : t("Введите, сколько ТП и СВР сейчас работает в ваших регионах. План задаёт HR. Нехватка = план − факт.")}
        </span>
      </p>

      {/* Фильтры, поиск, сортировка; HR — ссылка на «Оргструктуру». */}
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
        <span className="hidden flex-1 @min-[700px]:block" />
        <div className="relative flex h-10 min-w-0 flex-1 items-center rounded-[10px] border border-line bg-surface focus-within:border-accent focus-within:ring-2 focus-within:ring-accent/25 @min-[700px]:w-[240px] @min-[700px]:flex-none">
          <Search aria-hidden className="ml-3 size-4 shrink-0 text-ink-3" strokeWidth={1.8} />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => e.key === "Escape" && setQuery("")}
            placeholder={t("Найти регион")}
            aria-label={t("Найти регион")}
            className="h-full min-w-0 flex-1 bg-transparent px-2.5 text-[14px] text-ink outline-none placeholder:text-ink-3 [&::-webkit-search-cancel-button]:hidden"
          />
          {query && (
            <button type="button" onClick={() => setQuery("")} aria-label={t("Очистить")} className="mr-1.5 grid size-6 shrink-0 place-items-center rounded-md text-ink-3 hover:bg-muted">
              <X aria-hidden className="size-3.5" />
            </button>
          )}
        </div>
        <div className="flex h-10 items-center rounded-[10px] border border-line bg-surface p-1" role="group" aria-label={t("Сортировка")}>
          {(
            [
              ["tree", t("По PM"), ListTree],
              ["shortage", t("По нехватке"), ArrowDownWideNarrow],
            ] as const
          ).map(([key, label, Icon]) => (
            <button
              key={key}
              type="button"
              aria-pressed={sort === key}
              onClick={() => setSort(key)}
              className={`flex h-full items-center gap-1.5 rounded-[7px] px-3 text-[13px] ${sort === key ? "bg-muted font-semibold text-ink" : "text-ink-2 hover:text-ink"}`}
            >
              <Icon aria-hidden className="size-4" strokeWidth={1.8} />
              {label}
            </button>
          ))}
        </div>
        <Link
          href="/hr/org/staffing"
          className="flex h-10 items-center gap-1.5 rounded-[10px] border border-line bg-surface px-3.5 text-[13px] font-medium text-ink-2 hover:text-ink"
        >
          <ClipboardCheck aria-hidden className="size-4" strokeWidth={1.8} />
          {t("Штат и норматив")}
        </Link>
        {data.scope === "all" && (
          <Link href="/hr/org" className="flex h-10 items-center gap-1.5 rounded-[10px] border border-line bg-surface px-3.5 text-[13px] font-medium text-ink-2 hover:text-ink">
            <Network aria-hidden className="size-4" strokeWidth={1.8} />
            {t("Оргструктура")}
          </Link>
        )}
      </div>

      {data.rows.length === 0 ? (
        <Empty text={t("В оргструктуре пока нет регионов.")} />
      ) : shown.length === 0 ? (
        <Empty text={t("Регионов не найдено — измените фильтр или поиск.")} />
      ) : (
        <>
          <div className="hidden @min-[1000px]:block">
            <HeadcountTable rows={shown} totals={shownTotals} all={data.rows.length} ctx={ctx} />
          </div>
          <div className="grid gap-3 @min-[640px]:grid-cols-2 @min-[1000px]:hidden">
            {shown.map((r) => (
              <HeadcountCard key={r.nodeId} row={r} ctx={ctx} />
            ))}
          </div>
        </>
      )}
    </div>
  );
}

type RowCtx = {
  state: (r: HeadcountRow) => RowState;
  edit: (r: HeadcountRow, field: HeadcountField, value: string) => void;
  save: (r: HeadcountRow) => Promise<void>;
  reset: (r: HeadcountRow) => void;
};

/** Плитки итога: ТП и СВР (план, факт, нехватка) и регионы с нехваткой. */
function Kpis({ totals }: { totals: HeadcountTotals }) {
  const t = useT();
  const tp = staffedPct(totals.tpPlan, totals.tpFact);
  const svr = staffedPct(totals.svrPlan, totals.svrFact);
  const tiles: { label: string; value: number; hint?: string | null; bad?: boolean }[] = [
    { label: t("ТП по плану"), value: totals.tpPlan, hint: regionsCountLabel(totals.regions, t) },
    { label: t("ТП по факту"), value: totals.tpFact, hint: tp === null ? null : t("{pct}% укомплектовано", { pct: tp }) },
    { label: t("Не хватает ТП"), value: totals.tpShortage, bad: totals.tpShortage > 0, hint: t("открытых вакансий: {n}", { n: totals.tpVacancies }) },
    { label: t("СВР по плану"), value: totals.svrPlan },
    { label: t("СВР по факту"), value: totals.svrFact, hint: svr === null ? null : t("{pct}% укомплектовано", { pct: svr }) },
    { label: t("Не хватает СВР"), value: totals.svrShortage, bad: totals.svrShortage > 0 },
    {
      label: t("Регионов с нехваткой"),
      value: totals.regionsWithShortage,
      bad: totals.regionsWithShortage > 0,
      hint: t("из {n}", { n: totals.regions }),
    },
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
          {tile.hint && <span className="truncate text-[12px] text-ink-3">{tile.hint}</span>}
        </div>
      ))}
    </div>
  );
}

/** Нехватка: «−3» красным; больше плана — «+2» серым («сверх плана»); ровно — «0». */
function Shortage({ plan, fact, value }: { plan: number; fact: number; value: number }) {
  const t = useT();
  const over = surplus(plan, fact);
  if (value > 0)
    return (
      <span className="inline-flex min-w-[36px] justify-center rounded-full bg-bad-soft px-2 py-0.5 text-[13px] font-bold tabular-nums text-bad" title={t("Не хватает до плана")}>
        −{value}
      </span>
    );
  if (over > 0)
    return (
      <span className="inline-flex min-w-[36px] justify-center rounded-full bg-muted px-2 py-0.5 text-[13px] font-semibold tabular-nums text-ink-2" title={t("Сверх плана")}>
        +{over}
      </span>
    );
  return <span className="inline-flex min-w-[36px] justify-center text-[13px] tabular-nums text-ok">0</span>;
}

/** Число строки: поле ввода, если пользователю можно его править, иначе значение. */
function Cell({ row, field, label, ctx, wide = false }: { row: HeadcountRow; field: HeadcountField; label: string; ctx: RowCtx; wide?: boolean }) {
  const s = ctx.state(row);
  const value = (s.draft ?? draftOf(row))[field];
  if (!editable(row, field)) return <span className="text-[14px] tabular-nums text-ink">{value}</span>;
  const changed = value.trim() !== draftOf(row)[field];
  return (
    <input
      type="text"
      inputMode="numeric"
      pattern="[0-9]*"
      maxLength={3}
      value={value}
      disabled={s.saving}
      aria-label={`${label} — ${row.title}`}
      onChange={(e) => ctx.edit(row, field, e.target.value.replace(/[^\d]/g, ""))}
      onKeyDown={(e) => {
        if (e.key === "Enter") {
          e.preventDefault();
          void ctx.save(row);
        }
        if (e.key === "Escape") ctx.reset(row);
      }}
      className={`h-9 rounded-[8px] border px-2 text-center text-[14px] tabular-nums text-ink outline-none focus:border-accent focus:ring-2 focus:ring-accent/25 disabled:opacity-60 ${
        wide ? "w-full" : "w-[64px]"
      } ${changed ? "border-accent bg-accent-soft" : "border-line bg-surface"}`}
    />
  );
}

/** Сохранить / отменить строку, «Сохранено», ошибка. */
function RowActions({ row, ctx }: { row: HeadcountRow; ctx: RowCtx }) {
  const t = useT();
  const s = ctx.state(row);
  if (s.saved)
    return (
      <span role="status" className="inline-flex items-center gap-1 text-[12.5px] font-semibold text-ok">
        <Check aria-hidden className="size-4" />
        {t("Сохранено")}
      </span>
    );
  if (!isDirty(row, s.draft)) return null;
  return (
    <span className="inline-flex items-center gap-1.5">
      <button
        type="button"
        disabled={s.saving}
        onClick={() => void ctx.save(row)}
        className="h-8 rounded-[8px] bg-accent px-3 text-[12.5px] font-semibold text-white hover:bg-accent-strong disabled:opacity-60"
      >
        {s.saving ? t("Сохранение…") : t("Сохранить")}
      </button>
      <button
        type="button"
        disabled={s.saving}
        onClick={() => ctx.reset(row)}
        aria-label={t("Отменить")}
        title={t("Отменить")}
        className="grid size-8 place-items-center rounded-[8px] text-ink-3 hover:bg-muted hover:text-ink disabled:opacity-60"
      >
        <RotateCcw aria-hidden className="size-4" />
      </button>
    </span>
  );
}

function Updated({ row }: { row: HeadcountRow }) {
  const t = useT();
  const locale = useLocale();
  if (!row.factUpdatedAt) return <span className="text-[12px] text-ink-3">{t("факт не вводили")}</span>;
  const at = formatDate(new Date(row.factUpdatedAt), locale, { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
  return (
    <span className="block text-[12px] leading-snug text-ink-3">
      <span className="tabular-nums">{at}</span>
      {row.factUpdatedBy && <span className="block truncate">{row.factUpdatedBy}</span>}
    </span>
  );
}

function Linko({ row }: { row: HeadcountRow }) {
  const t = useT();
  if (row.linkoAgents === null) return null;
  return (
    <span className="block truncate text-[12px] text-ink-3" title={t("Филиалы Linko: {list}", { list: row.linkoBranches.join(", ") })}>
      {linkoLabel(row.linkoAgents, t)}
    </span>
  );
}

function RegionName({ row }: { row: HeadcountRow }) {
  const t = useT();
  const pm = pmLine(row);
  return (
    <span className="block min-w-0">
      <span className="block truncate text-[14px] font-semibold text-ink">{row.title}</span>
      <span className="block truncate text-[12px] text-ink-3">
        {pm && <>{pm} · </>}
        {row.svrName ? (
          t("СВР: {name}", { name: row.svrName })
        ) : (
          <span className="text-warn">{t("СВР не назначен")}</span>
        )}
      </span>
    </span>
  );
}

/** Таблица (широкий экран): регион, ТП — план, факт, нехватка, вакансии; СВР — план, факт, нехватка; обновлено; действия. Итог показанных строк. */
function HeadcountTable({ rows, totals, all, ctx }: { rows: HeadcountRow[]; totals: HeadcountTotals; all: number; ctx: RowCtx }) {
  const t = useT();
  const th = "px-3 py-2 text-[12px] font-semibold text-ink-2";
  const td = "px-3 py-2.5 align-middle";
  const num = `${td} text-center`;
  return (
    <div className="overflow-x-auto rounded-2xl border border-line bg-surface">
      <table className="w-full min-w-[980px] border-collapse text-left">
        <thead>
          <tr className="border-b border-line bg-muted/60">
            <th rowSpan={2} className={`${th} w-[30%] align-bottom`}>
              {t("Регион")}
            </th>
            <th colSpan={4} className={`${th} border-l border-line text-center`}>
              {t("Торговые представители (ТП)")}
            </th>
            <th colSpan={3} className={`${th} border-l border-line text-center`}>
              {t("Супервайзеры (СВР)")}
            </th>
            <th rowSpan={2} className={`${th} border-l border-line align-bottom`}>
              {t("Факт обновлён")}
            </th>
            <th rowSpan={2} className={`${th} align-bottom`}>
              <span className="sr-only">{t("Действия")}</span>
            </th>
          </tr>
          <tr className="border-b border-line bg-muted/60">
            <th className={`${th} border-l border-line text-center`}>{t("План")}</th>
            <th className={`${th} text-center`}>{t("Факт")}</th>
            <th className={`${th} text-center`}>{t("Нехватка")}</th>
            <th className={`${th} text-center`}>{t("Вакансии")}</th>
            <th className={`${th} border-l border-line text-center`}>{t("План")}</th>
            <th className={`${th} text-center`}>{t("Факт")}</th>
            <th className={`${th} text-center`}>{t("Нехватка")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => {
            const s = ctx.state(r);
            const short = r.tpShortage > 0 || r.svrShortage > 0;
            return (
              <tr key={r.nodeId} className={`border-b border-line last:border-b-0 ${short ? "bg-bad-soft/30" : ""}`}>
                <td className={td}>
                  <RegionName row={r} />
                  <Linko row={r} />
                  {s.error && (
                    <span role="alert" className="mt-1 block text-[12.5px] text-bad">
                      {s.error}
                    </span>
                  )}
                </td>
                <td className={`${num} border-l border-line`}>
                  <Cell row={r} field="tpPlan" label={t("План ТП")} ctx={ctx} />
                </td>
                <td className={num}>
                  <Cell row={r} field="tpFact" label={t("Факт ТП")} ctx={ctx} />
                </td>
                <td className={num}>
                  <Shortage plan={r.tpPlan} fact={r.tpFact} value={r.tpShortage} />
                </td>
                <td className={`${num} text-[14px] tabular-nums ${r.tpVacancies > 0 ? "text-ink" : "text-ink-3"}`}>{r.tpVacancies}</td>
                <td className={`${num} border-l border-line`}>
                  <Cell row={r} field="svrPlan" label={t("План СВР")} ctx={ctx} />
                </td>
                <td className={num}>
                  <Cell row={r} field="svrFact" label={t("Факт СВР")} ctx={ctx} />
                </td>
                <td className={num}>
                  <Shortage plan={r.svrPlan} fact={r.svrFact} value={r.svrShortage} />
                </td>
                <td className={`${td} border-l border-line`}>
                  <Updated row={r} />
                </td>
                <td className={`${td} whitespace-nowrap text-right`}>
                  <RowActions row={r} ctx={ctx} />
                </td>
              </tr>
            );
          })}
        </tbody>
        <tfoot>
          <tr className="border-t border-line-strong bg-muted/60 text-[14px] font-bold tabular-nums text-ink">
            <td className={td}>
              {t("Итого")}
              {rows.length < all && <span className="ml-2 text-[12px] font-normal text-ink-3">{t("показано {n} из {all}", { n: rows.length, all })}</span>}
            </td>
            <td className={`${num} border-l border-line`}>{totals.tpPlan}</td>
            <td className={num}>{totals.tpFact}</td>
            <td className={`${num} ${totals.tpShortage > 0 ? "text-bad" : ""}`}>{totals.tpShortage > 0 ? `−${totals.tpShortage}` : 0}</td>
            <td className={num}>{totals.tpVacancies}</td>
            <td className={`${num} border-l border-line`}>{totals.svrPlan}</td>
            <td className={num}>{totals.svrFact}</td>
            <td className={`${num} ${totals.svrShortage > 0 ? "text-bad" : ""}`}>{totals.svrShortage > 0 ? `−${totals.svrShortage}` : 0}</td>
            <td className={`${td} border-l border-line`} colSpan={2} />
          </tr>
        </tfoot>
      </table>
    </div>
  );
}

/** Карточка региона (узкий экран): ТП и СВР блоками, поля ввода во всю ширину, действия внизу. */
function HeadcountCard({ row: r, ctx }: { row: HeadcountRow; ctx: RowCtx }) {
  const t = useT();
  const s = ctx.state(r);
  const label = "block text-[11.5px] font-medium text-ink-3";
  const box = "grid min-w-0 gap-1";
  return (
    <article className={`rounded-2xl border bg-surface p-4 ${r.tpShortage > 0 || r.svrShortage > 0 ? "border-bad/25" : "border-line"}`}>
      <div className="mb-3 flex items-start justify-between gap-3">
        <RegionName row={r} />
        <Updated row={r} />
      </div>
      <section className="rounded-xl bg-muted px-3 py-2.5">
        <h3 className="mb-2 text-[11.5px] font-bold uppercase tracking-[0.05em] text-ink-2">{t("ТП")}</h3>
        <div className="grid grid-cols-4 items-end gap-2">
          <span className={box}>
            <span className={label}>{t("План")}</span>
            <Cell row={r} field="tpPlan" label={t("План ТП")} ctx={ctx} wide />
          </span>
          <span className={box}>
            <span className={label}>{t("Факт")}</span>
            <Cell row={r} field="tpFact" label={t("Факт ТП")} ctx={ctx} wide />
          </span>
          <span className={box}>
            <span className={label}>{t("Нехватка")}</span>
            <span className="flex h-9 items-center">
              <Shortage plan={r.tpPlan} fact={r.tpFact} value={r.tpShortage} />
            </span>
          </span>
          <span className={box}>
            <span className={label}>{t("Вакансии")}</span>
            <span className="flex h-9 items-center text-[14px] tabular-nums text-ink">{r.tpVacancies}</span>
          </span>
        </div>
        <span className="mt-1.5 block">
          <Linko row={r} />
        </span>
      </section>
      <section className="mt-2 rounded-xl bg-muted px-3 py-2.5">
        <h3 className="mb-2 text-[11.5px] font-bold uppercase tracking-[0.05em] text-ink-2">{t("СВР")}</h3>
        <div className="grid grid-cols-4 items-end gap-2">
          <span className={box}>
            <span className={label}>{t("План")}</span>
            <Cell row={r} field="svrPlan" label={t("План СВР")} ctx={ctx} wide />
          </span>
          <span className={box}>
            <span className={label}>{t("Факт")}</span>
            <Cell row={r} field="svrFact" label={t("Факт СВР")} ctx={ctx} wide />
          </span>
          <span className={box}>
            <span className={label}>{t("Нехватка")}</span>
            <span className="flex h-9 items-center">
              <Shortage plan={r.svrPlan} fact={r.svrFact} value={r.svrShortage} />
            </span>
          </span>
        </div>
      </section>
      {s.error && (
        <p role="alert" className="mt-2 rounded-lg bg-bad-soft px-3 py-2 text-[13px] text-bad">
          {s.error}
        </p>
      )}
      {(s.saved || isDirty(r, s.draft)) && (
        <div className="mt-3 flex justify-end">
          <RowActions row={r} ctx={ctx} />
        </div>
      )}
    </article>
  );
}

function Empty({ text }: { text: string }) {
  return <p className="rounded-xl border border-dashed border-line bg-surface/60 px-6 py-10 text-center text-sm text-ink-3">{text}</p>;
}
