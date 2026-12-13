import Link from "next/link";
import { notFound } from "next/navigation";
import { AlertTriangle, ChevronLeft, ChevronRight, CircleDot, Footprints, ShoppingCart } from "lucide-react";
import { AgentRouteMap } from "@/components/sales/AgentRouteMap";
import { AgentTabs } from "@/components/sales/AgentTabs";
import { KpiTile, Section } from "@/components/sales/bits";
import { SalesFrame } from "@/components/sales/SalesFrame";
import { getT } from "@/i18n/server";
import type { T } from "@/i18n/core";
import { apiGetOrNull } from "@/lib/server-api";
import { visibleBack, visibleCrumbs } from "@/lib/sales/access";
import { canGoForward, dayTitle, minutes, shiftDay, type AgentDayStop, type AgentDayView } from "@/lib/sales/agent-day";
import {
  DAY_STATE,
  POINT_LEGEND,
  ROUTE_PERIODS,
  coords,
  dayState,
  distance,
  edges,
  hms,
  isRoutePeriod,
  markWindow,
  periodRange,
  routePoints,
  timeline,
  type AgentDaysView,
  type RoutePeriod,
} from "@/lib/sales/agent-route";
import { dateTime, money, num } from "@/lib/sales/format";
import { mySalesScope } from "@/lib/sales/scope-server";
import type { SalesSearchParams } from "@/lib/sales/query";
import type { AgentView } from "@/lib/sales/types";

/** Сегодня по Ташкенту (UTC+5), yyyy-mm-dd. */
const tashkentToday = () => new Date(Date.now() + 5 * 3600_000).toISOString().slice(0, 10);
const isDay = (v: unknown): v is string => typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v);
const NO_DATA = "Нет данных";

type Params = SalesSearchParams & { date?: string; period?: string; compare?: string };

/**
 * «Продажи → ТП → Маршрут и GPS»: где ТП был в течение дня по данным Linko — точки визитов по порядку отметок (координаты точки), места
 * оформления заказов (GPS телефона), пропущенные точки маршрута; хронология до секунды; неделя и месяц по дням; сравнение двух дней.
 * Чего Linko не передаёт (GPS-трек, начало и конец рабочего дня, приход и уход, время в точке) — «нет данных», без придуманных значений.
 * ?date=yyyy-mm-dd (по умолчанию сегодня, а если сегодня отметок ещё нет — последний день с отметками за две недели), ?period=day|week|month,
 * ?compare=yyyy-mm-dd — второй день для сравнения. Охват проверяет сервер.
 */
export default async function AgentRoutePage({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<Params> }) {
  const t = await getT();
  const scope = await mySalesScope();
  const [{ id }, sp] = await Promise.all([params, searchParams]);
  const today = tashkentToday();
  const explicit = isDay(sp.date) && sp.date <= today;
  let day = explicit ? sp.date! : today;
  const period: RoutePeriod = isRoutePeriod(sp.period) ? sp.period : "day";
  const compare = period === "day" && isDay(sp.compare) && sp.compare !== day && sp.compare <= today ? sp.compare : null;
  const path = `/sales/agents/${id}/route`;
  const self = (over: Record<string, string | null>) => {
    const q = new URLSearchParams({ date: day, period, ...(compare ? { compare } : {}) });
    for (const [k, v] of Object.entries(over)) if (v == null) q.delete(k); else q.set(k, v);
    if (q.get("period") === "day") q.delete("period");
    return `${path}?${q}`;
  };

  let data = await apiGetOrNull<AgentDayView>(`/api/sales/agents/${id}/day?date=${day}`, self({}));
  if (!data) notFound();
  // День не выбран, а сегодня отметок и заказов ещё нет (утро, выходной) — последний день с ними за две недели; сегодня — по ссылке.
  let shownInsteadOfToday = false;
  if (!explicit && period === "day" && !compare && timeline(data).length === 0) {
    const recent = await apiGetOrNull<AgentDaysView>(`/api/sales/agents/${id}/days?from=${shiftDay(today, -13)}&to=${shiftDay(today, -1)}`, self({}));
    const lastActive = recent?.days.filter((d) => d.visitMarks > 0 || d.orders > 0).reduce<string | null>((m, d) => (m && m > d.day ? m : d.day), null);
    const before = lastActive ? await apiGetOrNull<AgentDayView>(`/api/sales/agents/${id}/day?date=${lastActive}`, self({})) : null;
    if (lastActive && before) {
      day = lastActive;
      data = before;
      shownInsteadOfToday = true;
    }
  }
  const range = period === "day" ? null : periodRange(period, day, today);
  const [other, days] = await Promise.all([
    compare ? apiGetOrNull<AgentDayView>(`/api/sales/agents/${id}/day?date=${compare}`, self({})) : Promise.resolve(null),
    range ? apiGetOrNull<AgentDaysView>(`/api/sales/agents/${id}/days?from=${range.from}&to=${range.to}`, self({})) : Promise.resolve(null),
  ]);

  // Крошки — по месяцу дня, как у «Дня ТП».
  const [year, month] = day.split("-").map(Number);
  const monthQuery = `year=${year}&month=${month}`;
  const agent = await apiGetOrNull<AgentView>(`/api/sales/agents/${id}?${monthQuery}`, path);
  const agentHref = `/sales/agents/${id}?${monthQuery}`;
  const crumbs = [{ label: t("Республика"), href: `/sales/republic?${monthQuery}` }];
  if (agent?.directionId) crumbs.push({ label: agent.directionName ?? t("Направление"), href: `/sales/directions/${agent.directionId}?${monthQuery}` });
  if (agent?.regionId) crumbs.push({ label: agent.regionName ?? t("Регион"), href: `/sales/regions/${agent.regionId}?${monthQuery}` });
  crumbs.push({ label: data.agent, href: agentHref });

  const state = dayState(data, today);
  const { first, last } = edges(data);
  const subtitle = [t("Маршрут и GPS"), dayTitle(data.day, t), agent?.regionName, `ID ${data.agentId}`].filter(Boolean).join(" · ");
  const step = period === "month" ? null : period === "week" ? 7 : 1;
  const nav = (
    <div className="flex items-center gap-1.5">
      {step && (
        <Link href={self({ date: shiftDay(day, -step) })} aria-label={t("Назад")} className="grid size-9 place-items-center rounded-lg border border-line bg-surface text-ink-2 hover:border-accent/40">
          <ChevronLeft aria-hidden className="size-4" />
        </Link>
      )}
      <form action={path} method="get" className="flex items-center gap-1.5">
        <input type="date" name="date" defaultValue={day} max={today} aria-label={t("День")} className="h-9 rounded-lg border border-line bg-surface px-2 text-sm text-ink" />
        {period !== "day" && <input type="hidden" name="period" value={period} />}
        <button type="submit" className="h-9 rounded-lg border border-line bg-surface px-3 text-sm font-medium text-ink hover:border-accent/40">
          {t("Показать")}
        </button>
      </form>
      {step && canGoForward(day, today) ? (
        <Link
          href={self({ date: shiftDay(day, step) <= today ? shiftDay(day, step) : today })}
          aria-label={t("Вперёд")}
          className="grid size-9 place-items-center rounded-lg border border-line bg-surface text-ink-2 hover:border-accent/40"
        >
          <ChevronRight aria-hidden className="size-4" />
        </Link>
      ) : step ? (
        <span aria-hidden className="grid size-9 place-items-center rounded-lg border border-line text-ink-4">
          <ChevronRight className="size-4" />
        </span>
      ) : null}
    </div>
  );

  return (
    <SalesFrame
      title={data.agent}
      subtitle={subtitle}
      crumbs={visibleCrumbs([...crumbs, { label: t("Маршрут и GPS") }], scope, t("Мои регионы"))}
      back={visibleBack(agentHref, scope)}
      sp={sp}
      aside={nav}
    >
      <AgentTabs agentId={data.agentId} active="route" month={monthQuery} day={day} />

      {shownInsteadOfToday && (
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2 rounded-xl border border-line bg-surface px-4 py-2.5 text-sm text-ink-2">
          <span>{t("Сегодня ({today}) отметок и заказов в Linko ещё нет — показан последний день с отметками: {day}", { today: dayTitle(today, t), day: dayTitle(day, t) })}</span>
          <Link href={`${path}?date=${today}`} className="font-medium text-accent-strong hover:underline">
            {t("Открыть сегодня")}
          </Link>
        </div>
      )}

      {/* Верхняя панель: день, состояние, начало и конец (их Linko не передаёт — первая и последняя отметка), период. */}
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface px-4 py-3">
        <div className="flex min-w-0 flex-wrap items-center gap-x-4 gap-y-1.5 text-sm">
          <span className="font-semibold text-ink">{data.agent}</span>
          <span className="text-ink-2">{dayTitle(data.day, t)}</span>
          <span className={`rounded-full px-2 py-0.5 text-xs font-semibold ${DAY_STATE[state].className}`}>{t(DAY_STATE[state].label)}</span>
          <span className="text-ink-2">
            {t("Начало работы:")} <span className="font-medium text-ink-3">{t(NO_DATA)}</span>
            {first && <span className="text-ink-3"> · {t("первая отметка {time}", { time: hms(first.at) ?? "—" })}</span>}
          </span>
          <span className="text-ink-2">
            {t("Окончание:")} <span className="font-medium text-ink-3">{t(NO_DATA)}</span>
            {last && <span className="text-ink-3"> · {t("последняя отметка {time}", { time: hms(last.at) ?? "—" })}</span>}
          </span>
        </div>
        <div className="flex rounded-lg border border-line bg-muted p-0.5" role="group" aria-label={t("Период")}>
          {ROUTE_PERIODS.map((p) => (
            <Link
              key={p.key}
              href={self({ period: p.key, compare: null })}
              aria-current={p.key === period ? "page" : undefined}
              className={`rounded-md px-3 py-1 text-sm font-medium ${p.key === period ? "bg-surface text-ink shadow-sm" : "text-ink-3 hover:text-ink"}`}
            >
              {t(p.label)}
            </Link>
          ))}
        </div>
      </div>

      {period === "day" ? <DayView data={data} other={other} compare={compare} day={day} today={today} path={path} t={t} /> : days && <PeriodView data={days} path={path} t={t} />}

      <div className="mt-4 rounded-lg bg-muted px-4 py-3 text-sm text-ink-2">
        <ul className="list-disc space-y-1 pl-5">
          <li>{t("Линия маршрута не строится: Linko не передаёт GPS-трек. На карте — отметки визитов (координаты точки) и места оформления заказов (GPS телефона ТП).")}</li>
          <li>{t("Начало и конец рабочего дня, приход и уход, время в точке и пройденное расстояние Linko не передаёт — показано «Нет данных». У визита в Linko одна отметка — момент закрытия визита или оформления заказа.")}</li>
          <li>{t("Плановое время визита Linko не передаёт: в маршруте есть только день.")}</li>
          <li>{t("Данные Linko загружены: {date}", { date: data.visitsSyncedAt ? dateTime(data.visitsSyncedAt) : "—" })}</li>
        </ul>
      </div>
    </SalesFrame>
  );
}

const STATUS: Record<AgentDayStop["status"], { label: string; className: string }> = {
  done: { label: "Посещён", className: "bg-ok-soft text-ok" },
  missed: { label: "Не посещён", className: "bg-bad-soft text-bad" },
  planned: { label: "Впереди", className: "bg-muted text-ink-2" },
  no_visit: { label: "Заказ без визита", className: "bg-warn-soft text-warn" },
};

function DayStats({ data, t }: { data: AgentDayView; t: T }) {
  const s = data.summary;
  const { first, last } = edges(data);
  const gpsOrders = s.ordersWithGps ?? 0;
  return (
    <div className="grid grid-cols-2 gap-3 lg:grid-cols-4 min-[87.5rem]:grid-cols-6">
      <KpiTile label={t("Время начала работы")} value={t(NO_DATA)} tone="muted" title={t("Linko не передаёт начало рабочего дня")}>
        {first ? t("первая отметка {time}", { time: hms(first.at) ?? "—" }) : t("отметок нет")}
      </KpiTile>
      <KpiTile label={t("Время окончания работы")} value={t(NO_DATA)} tone="muted" title={t("Linko не передаёт конец рабочего дня")}>
        {last ? t("последняя отметка {time}", { time: hms(last.at) ?? "—" }) : first ? t("отметка одна") : t("отметок нет")}
      </KpiTile>
      <KpiTile label={t("Общее рабочее время")} value={t(NO_DATA)} tone="muted">
        {s.spanMinutes != null ? t("от первой до последней отметки — {span}", { span: minutes(s.spanMinutes, t) }) : t("отметок меньше двух")}
      </KpiTile>
      <KpiTile label={t("Время в движении")} value={t(NO_DATA)} tone="muted">
        {t("GPS-трека в Linko нет")}
      </KpiTile>
      <KpiTile label={t("Посещено точек")} value={num(s.done)} tone={s.done === 0 && s.planned > 0 ? "bad" : "ink"}>
        {t("по маршруту {done} из {planned} · вне маршрута {off}", { done: num(s.doneInPlan), planned: num(s.planned), off: num(s.offPlan) })}
      </KpiTile>
      <KpiTile label={t("Пропущено точек")} value={num(s.missed)} tone={s.missed > 0 ? "bad" : s.planned > 0 ? "ok" : "ink"}>
        {s.ahead > 0 ? t("ещё впереди: {n}", { n: num(s.ahead) }) : t("точки маршрута без визита")}
      </KpiTile>
      <KpiTile label={t("Всего визитов")} value={num(s.visitMarks ?? s.done)} title={t("Отметки выполненных визитов в Linko, с повторными визитами в ту же точку")}>
        {t("отметок в Linko")}
      </KpiTile>
      <KpiTile label={t("Среднее время в точке")} value={t(NO_DATA)} tone="muted" title={t("Медиана минут между соседними отметками: время на точке вместе с дорогой")}>
        {s.medianGapMinutes != null ? t("между отметками — {n}, с дорогой", { n: minutes(s.medianGapMinutes, t) }) : t("приход и уход Linko не передаёт")}
      </KpiTile>
      <KpiTile label={t("Общее время в точках")} value={t(NO_DATA)} tone="muted">
        {t("приход и уход Linko не передаёт")}
      </KpiTile>
      <KpiTile label={t("Пройденное расстояние")} value={t(NO_DATA)} tone="muted">
        {t("нужен GPS-трек")}
      </KpiTile>
      <KpiTile label={t("Заказы с GPS")} value={num(gpsOrders)} unit={t("из {n}", { n: num(s.orders) })} tone={(s.ordersFar ?? 0) > 0 ? "warn" : "ink"}>
        {t("дальше {m} м от точки: {n}", { m: data.gpsCheckMeters ?? 300, n: num(s.ordersFar ?? 0) })}
      </KpiTile>
      <KpiTile label={t("Продал")} value={money(s.sum, t)} unit={t("сум")}>
        {t("заказов {n} · без визита {w}", { n: num(s.orders), w: num(s.ordersWithoutVisit) })}
      </KpiTile>
    </div>
  );
}

function Legend({ data, t }: { data: AgentDayView; t: T }) {
  const { withoutCoords } = routePoints(data);
  return (
    <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-ink-2">
      {POINT_LEGEND.map((l) => (
        <span key={l.kind} className="inline-flex items-center gap-1.5">
          <span
            aria-hidden
            className={`inline-block rounded-full ${l.kind === "order" ? "size-2.5 border-2 bg-surface" : "size-3"}`}
            style={l.kind === "order" ? { borderColor: l.color } : { background: l.color }}
          />
          {l.kind === "check" ? t("требует проверки: заказ без визита или дальше {m} м от точки", { m: data.gpsCheckMeters ?? 300 }) : t(l.label)}
        </span>
      ))}
      {withoutCoords > 0 && <span className="text-warn">{t("без координат (нет на карте): {n}", { n: withoutCoords })}</span>}
    </div>
  );
}

function Timeline({ data, t }: { data: AgentDayView; t: T }) {
  const entries = timeline(data);
  const { first, last } = edges(data);
  const notVisited = data.stops.filter((s) => s.status === "missed" || s.status === "planned");
  return (
    <ol className="relative space-y-0.5">
      <li className="flex gap-3 py-1.5 text-sm text-ink-3">
        <span className="w-16 shrink-0 tabular-nums">—</span>
        <span>
          {t("Начало рабочего дня")} · {t(NO_DATA)}
        </span>
      </li>
      {entries.map((e) => {
        const isFirst = first?.key === e.key;
        const isLast = last?.key === e.key;
        const Icon = e.kind === "visit" ? Footprints : ShoppingCart;
        return (
          <li key={e.key} className="flex gap-3 rounded-lg py-1.5 text-sm">
            <span className="w-16 shrink-0 font-semibold tabular-nums text-ink">{hms(e.at)}</span>
            <span className="min-w-0 flex-1">
              <span className="inline-flex items-center gap-1.5">
                <Icon aria-hidden className={`size-4 shrink-0 ${e.kind === "visit" ? "text-accent-strong" : "text-ink-3"}`} />
                {e.kind === "visit" ? (
                  <span className="text-ink">
                    {e.repeat ? t("Повторный визит отмечен в Linko") : t("Визит отмечен в Linko")} — <b>{e.stop.market}</b>
                    {!e.stop.inPlan && <span className="text-ink-3"> · {t("вне маршрута")}</span>}
                  </span>
                ) : (
                  <span className="text-ink">
                    {t("Заказ оформлен")} — <b>{e.stop.market}</b> · {money(e.order!.sum, t)} {t("сум")}
                    {e.order!.distanceM != null && (
                      <span className={e.order!.far ? "text-warn" : "text-ink-3"}> · {t("{d} от точки", { d: distance(e.order!.distanceM, t) })}</span>
                    )}
                    {e.order!.lat == null && <span className="text-ink-3"> · {t("без GPS")}</span>}
                    {e.stop.status === "no_visit" || e.stop.status === "missed" ? <span className="text-warn"> · {t("без визита")}</span> : null}
                  </span>
                )}
              </span>
              {(isFirst || isLast) && (
                <span className={`ml-2 rounded-full px-2 py-0.5 text-[11px] font-semibold ${isFirst ? "bg-ok-soft text-ok" : "bg-bad-soft text-bad"}`}>
                  {isFirst ? t("первая отметка") : t("последняя отметка")}
                </span>
              )}
            </span>
          </li>
        );
      })}
      <li className="flex gap-3 py-1.5 text-sm text-ink-3">
        <span className="w-16 shrink-0 tabular-nums">—</span>
        <span>
          {t("Завершение рабочего дня")} · {t(NO_DATA)}
        </span>
      </li>
      {notVisited.length > 0 && (
        <li className="mt-2 rounded-lg bg-muted px-3 py-2 text-sm text-ink-2">
          <span className="font-medium text-ink">{t("Без визита (время по плану Linko не передаёт):")}</span> {notVisited.map((s) => s.market).join(", ")}
        </li>
      )}
    </ol>
  );
}

function StopsTable({ data, t }: { data: AgentDayView; t: T }) {
  const day = dayTitle(data.day, t).split(", ")[1];
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[960px] text-sm">
        <thead>
          <tr className="border-b border-line text-left text-xs text-ink-3">
            <th className="py-2 pr-2 font-medium">№</th>
            <th className="py-2 pr-3 font-medium">{t("Магазин")}</th>
            <th className="py-2 pr-3 font-medium">{t("Дата")}</th>
            <th className="py-2 pr-3 font-medium">{t("Время прибытия")}</th>
            <th className="py-2 pr-3 font-medium" title={t("Время зарегистрированного события в Linko — до секунды")}>
              {t("Время визита (Linko)")}
            </th>
            <th className="py-2 pr-3 font-medium">{t("Время ухода")}</th>
            <th className="py-2 pr-3 font-medium">{t("Продолжительность")}</th>
            <th className="py-2 pr-3 font-medium">{t("Координаты")}</th>
            <th className="py-2 font-medium">{t("Статус")}</th>
          </tr>
        </thead>
        <tbody>
          {data.stops.map((s) => {
            const marks = s.marks?.length ? s.marks : s.at ? [s.at] : [];
            return (
              <tr key={`${s.status}-${s.marketId}`} className="border-b border-line align-top last:border-b-0">
                <td className="py-2 pr-2 tabular-nums text-ink-3">{s.no}</td>
                <td className="py-2 pr-3">
                  <div className="font-medium text-ink">{s.market}</div>
                  {s.address && <div className="text-xs text-ink-3">{s.address}</div>}
                  {s.orders.map((o) => (
                    <div key={o.id} className="text-xs text-ink-2">
                      {t("заказ {time} · {sum} сум", { time: hms(o.at) ?? "—", sum: money(o.sum, t) })}
                    </div>
                  ))}
                </td>
                <td className="whitespace-nowrap py-2 pr-3 tabular-nums text-ink-2">{day}</td>
                <td className="whitespace-nowrap py-2 pr-3 text-ink-3">{t(NO_DATA)}</td>
                <td className="whitespace-nowrap py-2 pr-3 font-semibold tabular-nums text-ink">{marks.length ? marks.map((m) => hms(m)).join(", ") : "—"}</td>
                <td className="whitespace-nowrap py-2 pr-3 text-ink-3">{t(NO_DATA)}</td>
                <td className="whitespace-nowrap py-2 pr-3 text-ink-3">
                  {t(NO_DATA)}
                  {s.gapMinutes != null && <div className="text-xs">{t("с прошлой отметки {n}", { n: minutes(s.gapMinutes, t) })}</div>}
                </td>
                <td className="whitespace-nowrap py-2 pr-3 text-xs tabular-nums text-ink-2">
                  <div>{coords(s.lat, s.lon) ?? t("нет координат точки")}</div>
                  {s.orders
                    .filter((o) => o.lat != null)
                    .map((o) => (
                      <div key={o.id} className={o.far ? "text-warn" : "text-ink-3"}>
                        {t("GPS заказа: {d} от точки", { d: distance(o.distanceM, t) })}
                        {o.far && (
                          <>
                            {" "}
                            <AlertTriangle aria-hidden className="inline size-3" />
                          </>
                        )}
                      </div>
                    ))}
                </td>
                <td className="whitespace-nowrap py-2">
                  <span className={`rounded-full px-2 py-0.5 text-[11px] font-semibold ${STATUS[s.status].className}`}>{t(STATUS[s.status].label)}</span>
                  {s.status !== "no_visit" && <div className="mt-1 text-xs text-ink-3">{s.inPlan ? t("по маршруту") : t("вне маршрута")}</div>}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

function DayView({ data, other, compare, day, today, path, t }: { data: AgentDayView; other: AgentDayView | null; compare: string | null; day: string; today: string; path: string; t: T }) {
  return (
    <>
      <DayStats data={data} t={t} />

      <Section
        title={t("Карта дня")}
        hint={t("Нажмите на метку — точка, время отметки Linko, заказы и расстояние до точки")}
        actions={
          <form action={path} method="get" className="flex items-center gap-1.5">
            <input type="hidden" name="date" value={day} />
            <label className="text-xs text-ink-3" htmlFor="compare-day">
              {t("Сравнить с днём")}
            </label>
            <input id="compare-day" type="date" name="compare" defaultValue={compare ?? ""} max={today} className="h-8 rounded-lg border border-line bg-surface px-2 text-sm text-ink" />
            <button type="submit" className="h-8 rounded-lg border border-line bg-surface px-3 text-sm font-medium text-ink hover:border-accent/40">
              {t("Сравнить")}
            </button>
          </form>
        }
      >
        {other ? (
          <div className="grid gap-4 lg:grid-cols-2">
            {[data, other].map((v) => (
              <div key={v.day}>
                <div className="mb-1.5 text-sm font-semibold text-ink">{dayTitle(v.day, t)}</div>
                <AgentRouteMap view={v} height={380} />
              </div>
            ))}
          </div>
        ) : (
          <AgentRouteMap view={data} />
        )}
        <Legend data={data} t={t} />
        {other && <CompareTable a={data} b={other} t={t} />}
      </Section>

      <Section title={t("Точки дня")} hint={t("Время визита — отметка Linko; приход, уход и время в точке Linko не передаёт")}>
        <StopsTable data={data} t={t} />
      </Section>
      <Section title={t("Хронология дня")} hint={t("По времени Linko (Ташкент), до секунды")}>
        <Timeline data={data} t={t} />
      </Section>
    </>
  );
}

function CompareTable({ a, b, t }: { a: AgentDayView; b: AgentDayView; t: T }) {
  const row = (label: string, f: (v: AgentDayView) => string) => (
    <tr key={label} className="border-b border-line last:border-b-0">
      <td className="py-1.5 pr-3 text-ink-2">{t(label)}</td>
      <td className="py-1.5 pr-3 text-right tabular-nums text-ink">{f(a)}</td>
      <td className="py-1.5 text-right tabular-nums text-ink">{f(b)}</td>
    </tr>
  );
  const firstLast = (v: AgentDayView) => {
    const e = edges(v);
    return markWindow(e.first?.at, e.last?.at);
  };
  return (
    <table className="mt-4 w-full max-w-2xl text-sm">
      <thead>
        <tr className="border-b border-line text-xs text-ink-3">
          <th className="py-1.5 pr-3 text-left font-medium">{t("Показатель")}</th>
          <th className="py-1.5 pr-3 text-right font-medium">{dayTitle(a.day, t)}</th>
          <th className="py-1.5 text-right font-medium">{dayTitle(b.day, t)}</th>
        </tr>
      </thead>
      <tbody>
        {row("Первая – последняя отметка", firstLast)}
        {row("От первой до последней отметки", (v) => minutes(v.summary.spanMinutes, t))}
        {row("Посещено точек", (v) => num(v.summary.done))}
        {row("Точек маршрута", (v) => num(v.summary.planned))}
        {row("Пропущено точек", (v) => num(v.summary.missed))}
        {row("Всего визитов", (v) => num(v.summary.visitMarks ?? v.summary.done))}
        {row("Заказы", (v) => num(v.summary.orders))}
        {row("Заказы далеко от точки", (v) => num(v.summary.ordersFar ?? 0))}
        {row("Продал, сум", (v) => money(v.summary.sum, t))}
      </tbody>
    </table>
  );
}

function PeriodView({ data, path, t }: { data: AgentDaysView; path: string; t: T }) {
  const tt = data.total;
  return (
    <>
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <KpiTile label={t("Дней с отметками")} value={num(tt.activeDays)} unit={t("из {n}", { n: num(tt.days) })}>
          {t("{from} – {to}", { from: dayTitle(data.from, t), to: dayTitle(data.to, t) })}
        </KpiTile>
        <KpiTile label={t("Первая отметка")} value={tt.medianFirstMark ? tt.medianFirstMark.slice(0, 5) : "—"} title={t("Медиана по дням с отметками")}>
          {t("медиана; начало дня Linko не передаёт")}
        </KpiTile>
        <KpiTile label={t("Последняя отметка")} value={tt.medianLastMark ? tt.medianLastMark.slice(0, 5) : "—"} title={t("Медиана по дням с отметками")}>
          {t("медиана; от первой до последней — {span}", { span: minutes(tt.medianSpanMinutes, t) })}
        </KpiTile>
        <KpiTile label={t("Посещено / пропущено")} value={`${num(tt.done)} / ${num(tt.missed)}`} tone={tt.missed > 0 ? "warn" : "ink"}>
          {t("точек маршрута {n} · отметок {m}", { n: num(tt.planned), m: num(tt.visitMarks) })}
        </KpiTile>
        <KpiTile label={t("Заказы")} value={num(tt.orders)}>
          {t("без визита {n} · с GPS {g}", { n: num(tt.ordersWithoutVisit), g: num(tt.ordersWithGps) })}
        </KpiTile>
        <KpiTile label={t("Заказы далеко от точки")} value={num(tt.ordersFar)} tone={tt.ordersFar > 0 ? "warn" : "ink"}>
          {t("дальше {m} м — требует проверки", { m: data.gpsCheckMeters })}
        </KpiTile>
        <KpiTile label={t("Продал")} value={money(tt.sum, t)} unit={t("сум")} />
      </div>

      <Section title={t("По дням")} hint={t("Нажмите на день — карта и хронология этого дня")}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[860px] text-sm">
            <thead>
              <tr className="border-b border-line text-right text-xs text-ink-3">
                <th className="py-2 pr-3 text-left font-medium">{t("День")}</th>
                <th className="py-2 pr-3 font-medium">{t("Первая отметка")}</th>
                <th className="py-2 pr-3 font-medium">{t("Последняя отметка")}</th>
                <th className="py-2 pr-3 font-medium">{t("Между ними")}</th>
                <th className="py-2 pr-3 font-medium">{t("Посещено")}</th>
                <th className="py-2 pr-3 font-medium">{t("Пропущено")}</th>
                <th className="py-2 pr-3 font-medium">{t("Отметок")}</th>
                <th className="py-2 pr-3 font-medium">{t("Заказы")}</th>
                <th className="py-2 pr-3 font-medium">{t("Далеко от точки")}</th>
                <th className="py-2 font-medium">{t("Сумма")}</th>
              </tr>
            </thead>
            <tbody>
              {data.days.map((r) => {
                const empty = r.visitMarks === 0 && r.orders === 0 && r.planned === 0;
                return (
                  <tr key={r.day} className={`border-b border-line text-right tabular-nums last:border-b-0 ${empty ? "text-ink-4" : "text-ink"}`}>
                    <td className="py-1.5 pr-3 text-left">
                      <Link href={`${path}?date=${r.day}`} className="font-medium text-accent-strong hover:underline">
                        {dayTitle(r.day, t)}
                      </Link>
                    </td>
                    <td className="py-1.5 pr-3">{r.firstMark ? r.firstMark.slice(0, 5) : "—"}</td>
                    <td className="py-1.5 pr-3">{r.lastMark ? r.lastMark.slice(0, 5) : "—"}</td>
                    <td className="py-1.5 pr-3">{minutes(r.spanMinutes, t)}</td>
                    <td className="py-1.5 pr-3">
                      {num(r.done)}
                      {r.planned > 0 && <span className="text-ink-3"> / {num(r.planned)}</span>}
                    </td>
                    <td className={`py-1.5 pr-3 ${r.missed > 0 ? "text-bad" : ""}`}>{r.ahead > 0 ? <span className="text-ink-3">{t("впереди {n}", { n: num(r.ahead) })}</span> : num(r.missed)}</td>
                    <td className="py-1.5 pr-3">{num(r.visitMarks)}</td>
                    <td className="py-1.5 pr-3">
                      {num(r.orders)}
                      {r.ordersWithoutVisit > 0 && <span className="text-warn"> ({t("без визита {n}", { n: r.ordersWithoutVisit })})</span>}
                    </td>
                    <td className={`py-1.5 pr-3 ${r.ordersFar > 0 ? "text-warn" : ""}`}>
                      {r.ordersFar > 0 && <CircleDot aria-hidden className="mr-1 inline size-3" />}
                      {num(r.ordersFar)}
                    </td>
                    <td className="py-1.5">{money(r.sum, t)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <p className="mt-2 text-xs text-ink-3">
          {t("«Посещено / из» — точки с визитом и точки маршрута дня; первая и последняя отметка — визиты в Linko (начало и конец рабочего дня Linko не передаёт).")}
        </p>
      </Section>
    </>
  );
}
