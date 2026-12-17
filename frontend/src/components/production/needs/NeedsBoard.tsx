"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { Fragment, useMemo, useState } from "react";
import { AlertTriangle, ChevronDown, ChevronLeft, ChevronRight, History, Loader2, RefreshCw, Search, ShoppingCart, Truck } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { dateRu, quantity, stampRu } from "@/lib/procurement";
import { addDays, dayMonth, weekLabel, weekStartOf } from "@/lib/production-plan";
import {
  daysUntil,
  deliveryHref,
  filterCounts,
  filterNeeds,
  needPriorityLabel,
  needStatusLabel,
  needStatusOrder,
  needStatusTone,
  needsHref,
  requestSelection,
  requestable,
  type NeedEvent,
  type NeedFilter,
  type NeedRow,
  type NeedsView,
  type NeedStatus,
} from "@/lib/production-needs";
import { card, newKey, primary, secondary } from "../ProdKit";

const qty = (value: number, unit: string) => `${quantity(value)} ${unit}`;

export function NeedStatusPill({ status }: { status: NeedStatus }) {
  const t = useT();
  return <span className={`inline-flex shrink-0 rounded-md px-2 py-0.5 text-xs font-semibold leading-5 ${needStatusTone[status]}`}>{t(needStatusLabel[status])}</span>;
}

/**
 * Реестр «Потребности»: сырьё под утверждённые планы производства недели. Итоги по статусам, фильтр, таблица (нужно, осталось, на складе,
 * поступает, в заявках, не покрыто, к какому дню, статус), раскрытие строки — по дням, поставки (отметка «в пути»), заявки, журнал. Снабжение
 * отмечает строки и создаёт заявку на закупку — на непокрытое сверх уже заявленного.
 */
export function NeedsBoard({ data, filter }: { data: NeedsView; filter: NeedFilter }) {
  const t = useT();
  const router = useRouter();
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<string | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [key] = useState(newKey);
  const counts = useMemo(() => filterCounts(data.items), [data.items]);
  const rows = useMemo(() => filterNeeds(data.items, filter, q), [data.items, filter, q]);
  const canPick = requestable(data.items);
  const picked = requestSelection(data.items, selected);
  const thisWeek = weekStartOf(data.today);

  const toggle = (id: string) =>
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const createRequest = async () => {
    setBusy(true);
    setError(null);
    try {
      const ids = picked.length > 0 ? picked : canPick.map((r) => r.id);
      const result = await bff<{ requestId: string; number: string }>("production/needs/request", {
        method: "POST",
        body: JSON.stringify({ weekStart: data.weekStart, needIds: ids, clientKey: key }),
      });
      router.push(`/requests/${result.requestId}`);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
      setBusy(false);
    }
  };

  const filters: { key: NeedFilter; label: string }[] = [
    { key: "all", label: "Все" },
    { key: "urgent", label: "Срочные" },
    ...needStatusOrder.map((s) => ({ key: s as NeedFilter, label: needStatusLabel[s] })),
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-2">
        <div className="inline-flex items-center rounded-lg border border-line bg-surface">
          <Link href={needsHref(addDays(data.weekStart, -7), filter)} aria-label={t("Предыдущая неделя")} className="grid size-9 place-items-center text-ink-2 hover:text-ink">
            <ChevronLeft className="size-4" aria-hidden />
          </Link>
          <span className="px-2 text-sm font-semibold tabular-nums text-ink">{weekLabel(data.weekStart)}</span>
          <Link href={needsHref(addDays(data.weekStart, 7), filter)} aria-label={t("Следующая неделя")} className="grid size-9 place-items-center text-ink-2 hover:text-ink">
            <ChevronRight className="size-4" aria-hidden />
          </Link>
        </div>
        {data.weekStart !== thisWeek && (
          <Link href={needsHref(thisWeek, filter)} className={secondary}>
            {t("Эта неделя")}
          </Link>
        )}
        <button type="button" onClick={() => router.refresh()} className={secondary}>
          <RefreshCw className="size-4" aria-hidden /> {t("Пересчитать")}
        </button>
        {data.calculatedAt && <span className="text-xs text-ink-3">{t("Пересчитано: {at}", { at: stampRu(data.calculatedAt) })}</span>}
        {data.can.request && canPick.length > 0 && (
          <button type="button" onClick={createRequest} disabled={busy} className={`${primary} ml-auto`}>
            {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <ShoppingCart className="size-4" aria-hidden />}
            {picked.length > 0 ? t("Заявка на закупку: {n} поз.", { n: picked.length }) : t("Заявка на закупку: всё непокрытое ({n})", { n: canPick.length })}
          </button>
        )}
      </div>
      <ErrorNote text={error} />

      <section className={card}>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
          {(
            [
              ["PurchaseRequired", data.totals.purchaseRequired],
              ["Ordered", data.totals.ordered],
              ["InTransit", data.totals.inTransit],
              ["Arrived", data.totals.arrived],
              ["Ready", data.totals.ready],
            ] as [NeedStatus, number][]
          ).map(([status, n]) => (
            <Link key={status} href={needsHref(data.weekStart, status)} className="rounded-xl border border-line px-3 py-2 hover:bg-muted">
              <span className="block text-xs text-ink-3">{t(needStatusLabel[status])}</span>
              <span className={`block text-xl font-semibold tabular-nums ${status === "PurchaseRequired" && n > 0 ? "text-bad" : "text-ink"}`}>{n}</span>
            </Link>
          ))}
          <Link href={needsHref(data.weekStart, "urgent")} className="rounded-xl border border-line px-3 py-2 hover:bg-muted">
            <span className="block text-xs text-ink-3">{t("Срочные")}</span>
            <span className={`block text-xl font-semibold tabular-nums ${data.totals.urgent > 0 ? "text-bad" : "text-ink"}`}>{data.totals.urgent}</span>
          </Link>
        </div>
        <p className="mt-3 text-xs text-ink-3">
          {data.plans.length === 0
            ? t("На эту неделю нет утверждённых планов производства — потребности нет.")
            : t("По утверждённым планам: {plans}", { plans: data.plans.map((p) => `${p.workshop} (${p.number}, v${p.versionNo})`).join(", ") })}
        </p>
      </section>

      {data.problems.length > 0 && (
        <ul className="space-y-1">
          {data.problems.map((p) => (
            <li key={p} className="flex items-start gap-2 rounded-lg bg-warn-soft px-3 py-1.5 text-sm text-ink">
              <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warn" aria-hidden /> {t(p)}
            </li>
          ))}
        </ul>
      )}

      <div className="flex flex-wrap items-center gap-2">
        {filters.map((f) => (
          <Link
            key={f.key}
            href={needsHref(data.weekStart, f.key)}
            className={`inline-flex h-8 items-center gap-1.5 rounded-lg border px-3 text-sm ${filter === f.key ? "border-accent bg-accent-soft text-accent-strong" : "border-line bg-surface text-ink-2 hover:bg-muted"}`}
          >
            {t(f.label)} <span className="tabular-nums text-ink-3">{counts[f.key]}</span>
          </Link>
        ))}
        <label className="relative ml-auto w-full sm:w-64">
          <Search className="pointer-events-none absolute left-2.5 top-2.5 size-4 text-ink-3" aria-hidden />
          <input
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder={t("Сырьё, артикул, цех")}
            className="h-9 w-full rounded-lg border border-line bg-surface pl-8 pr-3 text-sm text-ink placeholder:text-ink-3 focus:border-accent focus:outline-none"
          />
        </label>
      </div>

      <section className={`${card} p-0 sm:p-0`}>
        {rows.length === 0 ? (
          <p className="p-4 text-sm text-ink-3">{data.items.length === 0 ? t("Потребности в сырье на эту неделю нет.") : t("Ничего не найдено.")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[980px] text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  {data.can.request && <th className="w-8 px-3 py-2" />}
                  <th className="px-3 py-2 font-medium">{t("Сырьё")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("По плану")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("Осталось обеспечить")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("На складе")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("Поступает")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("В заявках")}</th>
                  <th className="px-3 py-2 text-right font-medium">{t("Не покрыто")}</th>
                  <th className="px-3 py-2 font-medium">{t("Нужно к")}</th>
                  <th className="px-3 py-2 font-medium">{t("Статус")}</th>
                  <th className="w-8 px-3 py-2" />
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <Fragment key={r.id}>
                    <tr className={`border-b border-line tabular-nums ${r.isActive ? "" : "opacity-60"}`}>
                      {data.can.request && (
                        <td className="px-3 py-2">
                          {r.isActive && r.toRequest > 0 && (
                            <input type="checkbox" checked={selected.has(r.id)} onChange={() => toggle(r.id)} aria-label={t("Выбрать для заявки")} className="size-4 accent-current" />
                          )}
                        </td>
                      )}
                      <td className="min-w-52 px-3 py-2">
                        <span className="block text-ink">{r.name}</span>
                        <span className="block text-xs text-ink-3">
                          {r.sku}
                          {r.workshops && ` · ${r.workshops}`}
                        </span>
                      </td>
                      <td className="whitespace-nowrap px-3 py-2 text-right text-ink-2">{qty(r.planned, r.unit)}</td>
                      <td className="whitespace-nowrap px-3 py-2 text-right text-ink">{qty(r.remaining, r.unit)}</td>
                      <td className="whitespace-nowrap px-3 py-2 text-right text-ink-2">
                        {qty(r.available, r.unit)}
                        {r.reserved > 0 && <span className="block text-xs text-ink-3">{t("резерв {q}", { q: quantity(r.reserved) })}</span>}
                      </td>
                      <td className="whitespace-nowrap px-3 py-2 text-right text-ink-2">
                        {r.onSite + r.inTransit + r.ordered > 0 ? qty(r.onSite + r.inTransit + r.ordered, r.unit) : "—"}
                        {r.expectedDate && <span className={`block text-xs ${r.late ? "text-bad" : "text-ink-3"}`}>{t("к {date}", { date: dayMonth(r.expectedDate) })}</span>}
                      </td>
                      <td className="whitespace-nowrap px-3 py-2 text-right text-ink-2">{r.inRequests > 0 ? qty(r.inRequests, r.unit) : "—"}</td>
                      <td className={`whitespace-nowrap px-3 py-2 text-right ${r.uncovered > 0 ? "font-semibold text-bad" : "text-ink-3"}`}>{r.uncovered > 0 ? qty(r.uncovered, r.unit) : "—"}</td>
                      <td className="whitespace-nowrap px-3 py-2">
                        {r.neededBy ? (
                          <>
                            <span className="block text-ink">{dayMonth(r.neededBy)}</span>
                            <span className="block text-xs text-ink-3">{dayHint(t, daysUntil(r.neededBy, data.today))}</span>
                          </>
                        ) : (
                          <span className="text-ink-3">—</span>
                        )}
                      </td>
                      <td className="px-3 py-2">
                        {r.isActive ? <NeedStatusPill status={r.status} /> : <span className="text-xs text-ink-3">{t("не нужна")}</span>}
                        {r.priority !== "None" && (
                          <span className={`mt-0.5 block text-xs ${r.priority === "Critical" ? "font-semibold text-bad" : r.priority === "High" ? "text-warn" : "text-ink-3"}`}>
                            {t(needPriorityLabel[r.priority])}
                            {r.late && ` · ${t("поставка не успевает")}`}
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-2">
                        <button
                          type="button"
                          onClick={() => setOpen(open === r.id ? null : r.id)}
                          aria-expanded={open === r.id}
                          aria-label={t("Подробно")}
                          className="grid size-8 place-items-center rounded-lg text-ink-2 hover:bg-muted"
                        >
                          <ChevronDown className={`size-4 transition-transform ${open === r.id ? "rotate-180" : ""}`} aria-hidden />
                        </button>
                      </td>
                    </tr>
                    {open === r.id && (
                      <tr className="border-b border-line bg-muted/40">
                        <td colSpan={data.can.request ? 11 : 10} className="px-3 py-3">
                          <NeedDetails row={r} data={data} onChanged={() => router.refresh()} />
                        </td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
      <p className="text-xs text-ink-3">
        {t(
          "Покрытие по порядку: годный остаток на действующих складах (партии — одобренные и в сроке, за вычетом резерва) → привезено и ждёт проверки или приёмки → в пути (поставщик отгрузил) → заказано (договор тендера или «Куплено»). Не покрыто — нужна закупка; заявка создаётся только на непокрытое сверх уже заявленного.",
        )}
      </p>
    </div>
  );
}

function dayHint(t: ReturnType<typeof useT>, days: number): string {
  if (days < 0) return t("прошло {n} дн.", { n: -days });
  if (days === 0) return t("сегодня");
  if (days === 1) return t("завтра");
  return t("через {n} дн.", { n: days });
}

/** Подробно о строке: по дням, поставки (отметить «в пути»), заявки, журнал. */
function NeedDetails({ row, data, onChanged }: { row: NeedRow; data: NeedsView; onChanged: () => void }) {
  const t = useT();
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [history, setHistory] = useState<NeedEvent[] | null>(null);

  const ship = async (kind: string, id: string, shipped: boolean) => {
    setBusy(id);
    setError(null);
    try {
      await bff(`production/needs/deliveries/${kind}/${id}/shipped?week=${data.weekStart}`, { method: "POST", body: JSON.stringify({ shipped }) });
      onChanged();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(null);
    }
  };

  const loadHistory = async () => {
    setError(null);
    try {
      setHistory(await bff<NeedEvent[]>(`production/needs/${row.id}/history`));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    }
  };

  return (
    <div className="grid gap-4 lg:grid-cols-3">
      <div>
        <h3 className="mb-1.5 text-xs font-semibold text-ink-2">{t("Осталось по дням")}</h3>
        {row.days.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Всё уже выдано или дни прошли.")}</p>
        ) : (
          <ul className="space-y-0.5 text-sm tabular-nums">
            {row.days.map((d) => (
              <li key={d.date} className="flex justify-between gap-3">
                <span className={d.date === row.neededBy ? "font-semibold text-bad" : "text-ink-2"}>{dayMonth(d.date)}</span>
                <span className="text-ink">{qty(d.quantity, row.unit)}</span>
              </li>
            ))}
          </ul>
        )}
        <p className="mt-2 text-xs text-ink-3">
          {t("Выдано по заданиям: {q}", { q: qty(row.issued, row.unit) })}
          {row.onSite > 0 && ` · ${t("на приёмке: {q}", { q: qty(row.onSite, row.unit) })}`}
        </p>
      </div>
      <div>
        <h3 className="mb-1.5 text-xs font-semibold text-ink-2">{t("Поставки")}</h3>
        {row.deliveries.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Ожидаемых поставок нет.")}</p>
        ) : (
          <ul className="space-y-2 text-sm">
            {row.deliveries.map((d) => (
              <li key={`${d.kind}-${d.id}`} className="rounded-lg border border-line bg-surface px-3 py-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Link href={deliveryHref(d)} className="font-medium text-accent-strong hover:underline">
                    {d.number}
                  </Link>
                  <span className={`text-xs ${d.overdue ? "font-semibold text-bad" : "text-ink-3"}`}>
                    {d.date ? t("срок {date}", { date: dateRu(d.date) }) : t("без срока")}
                    {d.overdue && ` · ${t("просрочено")}`}
                  </span>
                </div>
                <p className="text-xs text-ink-3">{d.supplier}</p>
                <p className="mt-1 tabular-nums text-ink-2">
                  {d.quantity > 0 && t("осталось привезти {q}", { q: qty(d.quantity, row.unit) })}
                  {d.onSite > 0 && ` · ${t("на приёмке {q}", { q: qty(d.onSite, row.unit) })}`}
                </p>
                <div className="mt-1.5 flex items-center gap-2">
                  {d.shipped ? (
                    <span className="inline-flex items-center gap-1 text-xs font-semibold text-accent-strong">
                      <Truck className="size-3.5" aria-hidden /> {t("В пути")}
                    </span>
                  ) : (
                    <span className="text-xs text-ink-3">{t("Ещё не отгружено")}</span>
                  )}
                  {data.can.ship && d.quantity > 0 && (
                    <button type="button" disabled={busy === d.id} onClick={() => ship(d.kind, d.id, !d.shipped)} className={`${secondary} ml-auto h-7 px-2.5 text-xs`}>
                      {busy === d.id && <Loader2 className="size-3.5 animate-spin" aria-hidden />}
                      {d.shipped ? t("Снять «в пути»") : t("Поставщик отгрузил")}
                    </button>
                  )}
                </div>
              </li>
            ))}
          </ul>
        )}
      </div>
      <div>
        <h3 className="mb-1.5 text-xs font-semibold text-ink-2">{t("Заявки на закупку")}</h3>
        {row.requests.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Открытых заявок с этим сырьём нет.")}</p>
        ) : (
          <ul className="space-y-1 text-sm">
            {row.requests.map((r) => (
              <li key={r.id} className="flex justify-between gap-2 tabular-nums">
                <Link href={`/requests/${r.id}`} className="text-accent-strong hover:underline">
                  {r.number}
                </Link>
                <span className="text-ink-2">{qty(r.quantity, row.unit)}</span>
              </li>
            ))}
          </ul>
        )}
        <div className="mt-3">
          {history === null ? (
            <button type="button" onClick={loadHistory} className={`${secondary} h-8 px-3 text-xs`}>
              <History className="size-3.5" aria-hidden /> {t("История изменений")}
            </button>
          ) : (
            <ul className="space-y-1.5 text-xs">
              {history.map((e) => (
                <li key={e.id}>
                  <span className="text-ink">{t(e.text)}</span>
                  <span className="block text-ink-3">
                    {stampRu(e.createdAt)} · {e.actorName === "Система" ? t("Система") : e.actorName}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
      {error && (
        <div className="lg:col-span-3">
          <ErrorNote text={error} />
        </div>
      )}
    </div>
  );
}
