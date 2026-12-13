// «Продажи → ТП → Маршрут и GPS»: что ставить на карту и в хронологию из дня ТП (/api/sales/agents/{id}/day) и сводка по дням
// (/api/sales/agents/{id}/days). Только то, что передаёт Linko: отметки визитов (на карте — координаты точки), места оформления заказов
// (GPS телефона ТП), пропущенные точки маршрута. Линия маршрута не строится: GPS-трека, начала и конца рабочего дня, прихода и ухода в
// Linko нет — «нет данных», а не придуманное время. Без интерфейса — проверяется тестами (sales-agent-route.test.mjs).

import { hms, shiftDay, type AgentDayOrder, type AgentDayStop, type AgentDayView } from "./agent-day.ts";

/**
 * Метка карты. visit — выполненный визит (синяя, с номером по порядку отметок); missed — точка маршрута без визита (серая); planned — точка
 * маршрута сегодняшнего дня, визит впереди (серая, светлее); check — «требует проверки» (оранжевая): заказ без визита или заказ, оформленный
 * дальше порога от точки (метка — там, где был телефон); order — место оформления заказа рядом с точкой (маленькая).
 */
export type RoutePointKind = "visit" | "missed" | "planned" | "check" | "order";

export type RoutePoint = {
  key: string;
  kind: RoutePointKind;
  lat: number;
  lon: number;
  /** Номер выполненного визита по порядку отметок; у остальных — null. */
  no: number | null;
  stop: AgentDayStop;
  /** Заказ — у меток места оформления (order, check по GPS). */
  order: AgentDayOrder | null;
  /** start — первая отметка дня (зелёная), end — последняя (красная), both — обе в этой точке (зелёная с красной обводкой). */
  edge: "start" | "end" | "both" | null;
};

/** Событие хронологии: отметка визита в Linko или ввод заказа; repeat — повторный визит в ту же точку. */
export type TimelineEntry = {
  key: string;
  at: string;
  kind: "visit" | "order";
  stop: AgentDayStop;
  order: AgentDayOrder | null;
  repeat: boolean;
};

const hasPoint = (lat: number | null | undefined, lon: number | null | undefined): boolean =>
  lat != null && lon != null && !(lat === 0 && lon === 0) && Math.abs(lat) <= 90 && Math.abs(lon) <= 180;

/** Заказы дня по времени ввода (у каждой точки они свои). */
function allOrders(view: AgentDayView): { stop: AgentDayStop; order: AgentDayOrder }[] {
  return view.stops.flatMap((stop) => stop.orders.map((order) => ({ stop, order })));
}

/** Отметки визитов: все отметки точки (с повторами); старый ответ без marks — первая отметка. */
const marksOf = (stop: AgentDayStop): string[] => (stop.status !== "done" ? [] : stop.marks?.length ? stop.marks : stop.at ? [stop.at] : []);

/** Хронология дня по времени: отметки визитов и ввод заказов. Время без даты: «HH:mm:ss…» сравнивается как строка. */
export function timeline(view: AgentDayView): TimelineEntry[] {
  const entries: TimelineEntry[] = [];
  for (const stop of view.stops) {
    marksOf(stop).forEach((at, i) => entries.push({ key: `v-${stop.marketId}-${i}`, at, kind: "visit", stop, order: null, repeat: i > 0 }));
  }
  for (const { stop, order } of allOrders(view)) entries.push({ key: `o-${order.id}`, at: order.at, kind: "order", stop, order, repeat: false });
  // При равном времени визит раньше заказа: заказ оформляется на визите.
  return entries.sort((a, b) => (a.at === b.at ? (a.kind === b.kind ? 0 : a.kind === "visit" ? -1 : 1) : a.at < b.at ? -1 : 1));
}

/**
 * Первое и последнее событие дня для зелёной и красной метки: по отметкам визитов, а без визитов — по заказам. Это не начало и не конец
 * рабочего дня (их Linko не передаёт) — подписывается как «первая / последняя отметка».
 */
export function edges(view: AgentDayView): { first: TimelineEntry | null; last: TimelineEntry | null } {
  const all = timeline(view);
  const visits = all.filter((e) => e.kind === "visit");
  const source = visits.length > 0 ? visits : all;
  return { first: source[0] ?? null, last: source.length > 1 ? source[source.length - 1] : null };
}

/** Метки карты дня и сколько точек без координат (их на карте нет — только в списке). */
export function routePoints(view: AgentDayView): { points: RoutePoint[]; withoutCoords: number } {
  const points: RoutePoint[] = [];
  let withoutCoords = 0;
  for (const stop of view.stops) {
    const kind: RoutePointKind = stop.status === "done" ? "visit" : stop.status === "missed" ? "missed" : stop.status === "planned" ? "planned" : "check";
    if (hasPoint(stop.lat, stop.lon)) {
      points.push({ key: `s-${stop.marketId}`, kind, lat: stop.lat!, lon: stop.lon!, no: stop.status === "done" ? stop.no : null, stop, order: null, edge: null });
    } else {
      withoutCoords++;
    }
    for (const order of stop.orders) {
      if (!hasPoint(order.lat, order.lon)) continue;
      points.push({ key: `o-${order.id}`, kind: order.far ? "check" : "order", lat: order.lat!, lon: order.lon!, no: null, stop, order, edge: null });
    }
  }

  // Зелёная и красная — у метки события: отметка визита — точка; заказ — место оформления, а без GPS — точка.
  const { first, last } = edges(view);
  const mark = (entry: TimelineEntry | null, edge: "start" | "end") => {
    if (!entry) return;
    const target =
      (entry.order && points.find((p) => p.order?.id === entry.order!.id)) || points.find((p) => p.order === null && p.stop.marketId === entry.stop.marketId);
    if (!target) return;
    target.edge = target.edge === null ? edge : target.edge === edge ? edge : "both";
  };
  mark(first, "start");
  mark(last, "end");
  return { points, withoutCoords };
}

/**
 * Подпись времени у метки на карте (часы:минуты по Linko): у посещённой точки — все отметки визитов («10:08 · 12:30»), у места оформления
 * заказа далеко от точки и у заказа — первого или последнего события дня — «заказ 13:14», у заказа без визита — время заказа; у точек маршрута
 * без визита и обычных мест оформления рядом с точкой — null (время уже у точки).
 */
export function pointTime(p: RoutePoint, t: (s: string, v?: Record<string, string | number>) => string = fill): string | null {
  const hm = (at: string | null | undefined) => (at ? at.slice(0, 5) : "—");
  if (p.order) return p.kind === "check" || p.edge ? t("заказ {time}", { time: hm(p.order.at) }) : null;
  if (p.kind === "visit") {
    const marks = p.stop.marks?.length ? p.stop.marks : p.stop.at ? [p.stop.at] : [];
    return marks.length ? marks.map(hm).join(" · ") : null;
  }
  if (p.stop.status === "no_visit" && p.stop.orders.length) return t("заказ {time}", { time: hm(p.stop.orders[0].at) });
  return null;
}

/** Метры по-человечески: «14 м», «8,1 км»; нет — «—». */
export function distance(meters: number | null | undefined, t: (s: string, v?: Record<string, string | number>) => string = fill): string {
  if (meters == null) return "—";
  if (meters < 1000) return t("{n} м", { n: Math.round(meters) });
  return t("{n} км", { n: (meters / 1000).toLocaleString("ru-RU", { maximumFractionDigits: 1 }) });
}

const fill = (s: string, v?: Record<string, string | number>) => (v ? s.replace(/\{(\w+)\}/g, (_, k) => String(v[k] ?? "")) : s);

/** Координаты для подписи: «41.311081, 69.240562». */
export const coords = (lat: number | null | undefined, lon: number | null | undefined): string | null =>
  hasPoint(lat, lon) ? `${lat!.toFixed(6)}, ${lon!.toFixed(6)}` : null;

/** Состояние дня: нет отметок вовсе, день идёт, отметок ещё нет (сегодня), день завершён. */
export type DayState = "no_data" | "in_progress" | "not_started" | "finished";

export function dayState(view: AgentDayView, today: string): DayState {
  const hasEvents = timeline(view).length > 0;
  if (view.day >= today) return hasEvents ? "in_progress" : "not_started";
  return hasEvents ? "finished" : "no_data";
}

export const DAY_STATE: Record<DayState, { label: string; className: string }> = {
  no_data: { label: "Нет отметок в Linko", className: "bg-muted text-ink-2" },
  in_progress: { label: "День идёт", className: "bg-accent-soft text-accent-strong" },
  not_started: { label: "Отметок ещё нет", className: "bg-muted text-ink-2" },
  finished: { label: "День завершён", className: "bg-ok-soft text-ok" },
};

/** Подпись метки карты в легенде. */
export const POINT_LEGEND: { kind: RoutePointKind | "start" | "end"; label: string; color: string }[] = [
  { kind: "start", label: "первая отметка дня", color: "#1f9d6b" },
  { kind: "visit", label: "посещённая точка", color: "#3b76f6" },
  { kind: "missed", label: "точка маршрута без визита", color: "#8a94a6" },
  { kind: "check", label: "требует проверки: заказ без визита или далеко от точки", color: "#e0922f" },
  { kind: "order", label: "где оформлен заказ (GPS телефона)", color: "#3b76f6" },
  { kind: "end", label: "последняя отметка дня", color: "#dc4c4c" },
];

/** Цвет метки: зелёная и красная — первая и последняя отметка, остальное — по виду. */
export function pointColor(p: Pick<RoutePoint, "kind" | "edge">): string {
  if (p.edge === "start" || p.edge === "both") return "#1f9d6b";
  if (p.edge === "end") return "#dc4c4c";
  return { visit: "#3b76f6", missed: "#8a94a6", planned: "#b8c0cc", check: "#e0922f", order: "#3b76f6" }[p.kind];
}

/** Обводка метки: у точки с первой и последней отметкой — красная, иначе белая. */
export const pointStroke = (p: Pick<RoutePoint, "edge">): string => (p.edge === "both" ? "#dc4c4c" : "#ffffff");

// ---------- Неделя и месяц ----------

export type AgentDaysRow = {
  day: string;
  planned: number;
  done: number;
  doneInPlan: number;
  offPlan: number;
  missed: number;
  ahead: number;
  visitMarks: number;
  firstMark: string | null;
  lastMark: string | null;
  spanMinutes: number | null;
  orders: number;
  ordersWithoutVisit: number;
  ordersWithGps: number;
  ordersFar: number;
  sum: number;
};

export type AgentDaysTotal = {
  days: number;
  activeDays: number;
  planned: number;
  done: number;
  missed: number;
  visitMarks: number;
  orders: number;
  ordersWithoutVisit: number;
  ordersWithGps: number;
  ordersFar: number;
  sum: number;
  medianFirstMark: string | null;
  medianLastMark: string | null;
  medianSpanMinutes: number | null;
};

export type AgentDaysView = {
  agentId: number;
  agent: string;
  from: string;
  to: string;
  days: AgentDaysRow[];
  total: AgentDaysTotal;
  visitsSyncedAt: string | null;
  gpsCheckMeters: number;
};

export type RoutePeriod = "day" | "week" | "month";

export const ROUTE_PERIODS: { key: RoutePeriod; label: string }[] = [
  { key: "day", label: "День" },
  { key: "week", label: "Неделя" },
  { key: "month", label: "Месяц" },
];

export const isRoutePeriod = (v: unknown): v is RoutePeriod => v === "day" || v === "week" || v === "month";

/** Период сводки: неделя — 7 дней по выбранный; месяц — с 1-го числа по конец месяца, но не позже сегодняшнего дня. */
export function periodRange(period: "week" | "month", day: string, today: string): { from: string; to: string } {
  if (period === "week") return { from: shiftDay(day, -6), to: day };
  const [y, m] = day.split("-").map(Number);
  const last = new Date(Date.UTC(y, m, 0)).toISOString().slice(0, 10);
  return { from: `${day.slice(0, 7)}-01`, to: last < today ? last : today };
}

/** Отметки дня для подписи «09:00–17:05»; нет — «—». */
export const markWindow = (first: string | null | undefined, last: string | null | undefined): string =>
  first && last ? `${first.slice(0, 5)}–${last.slice(0, 5)}` : first ? first.slice(0, 5) : "—";

export { hms };
