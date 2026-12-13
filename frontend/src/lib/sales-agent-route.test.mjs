import { test } from "node:test";
import assert from "node:assert/strict";
import { DAY_STATE, coords, dayState, distance, edges, hms, isRoutePeriod, markWindow, periodRange, pointColor, pointStroke, pointTime, routePoints, timeline } from "./sales/agent-route.ts";

const stop = (over) => ({
  no: 1, marketId: 1, market: "Магазин", address: null, marketType: null, lat: 41.55, lon: 60.63, status: "done", inPlan: true, at: "09:00:00",
  gapMinutes: null, visitNumber: 1, orders: [], sum: 0, kg: 0, lastOrderDay: null, usual: [], usualNotOrdered: [], marks: ["09:00:00"], ...over,
});
const order = (over) => ({ id: 1, at: "09:01:30.123", status: "delivered", sum: 100, kg: 1, lines: [], lat: null, lon: null, distanceM: null, far: false, ...over });
const view = (stops, day = "2026-12-11") => ({ agentId: 7, agent: "ТП", day, summary: {}, stops, notes: [], visitsSyncedAt: null, ordersSyncedAt: null, gpsCheckMeters: 300 });

// Пятница ТП: две отметки в «М» (повторный визит), визит в «Г» без координат, «Н» пропущена — в ней заказ без визита, оформленный в 8 км.
const day = view([
  stop({ no: 1, marketId: 1, market: "М", at: "09:00:00", marks: ["09:00:00", "15:30:00"], orders: [order({ id: 11, at: "09:01:30.5", lat: 41.5501, lon: 60.6301, distanceM: 14 })] }),
  stop({ no: 2, marketId: 3, market: "Г", lat: null, lon: null, at: "12:00:00", marks: ["12:00:00"], orders: [order({ id: 13, at: "12:05:00" })] }),
  stop({ no: 3, marketId: 2, market: "Н", lat: 41.6, lon: 60.7, status: "missed", at: null, marks: [], orders: [order({ id: 12, at: "14:00:00", lat: 41.55, lon: 60.63, distanceM: 8049, far: true })] }),
]);

test("маршрут: хронология по времени — отметки визитов с повтором и ввод заказов; визит раньше заказа в ту же секунду", () => {
  const entries = timeline(day);
  assert.deepEqual(entries.map((e) => `${hms(e.at)} ${e.kind} ${e.stop.market}${e.repeat ? " повтор" : ""}`), [
    "09:00:00 visit М",
    "09:01:30 order М",
    "12:00:00 visit Г",
    "12:05:00 order Г",
    "14:00:00 order Н",
    "15:30:00 visit М повтор",
  ]);
  const same = timeline(view([stop({ marks: ["10:00:00"], orders: [order({ at: "10:00:00" })] })]));
  assert.deepEqual(same.map((e) => e.kind), ["visit", "order"]);
});

test("маршрут: первая и последняя отметка — по визитам, без визитов — по заказам; одна отметка — только зелёная", () => {
  const { first, last } = edges(day);
  assert.equal(first.at, "09:00:00");
  assert.equal(last.at, "15:30:00"); // повторный визит, а не заказ в 14:00
  const ordersOnly = view([stop({ status: "no_visit", at: null, marks: [], orders: [order({ id: 1, at: "08:10:00" }), order({ id: 2, at: "11:00:00" })] })]);
  assert.deepEqual([edges(ordersOnly).first.at, edges(ordersOnly).last.at], ["08:10:00", "11:00:00"]);
  const single = edges(view([stop({})]));
  assert.equal(single.first.at, "09:00:00");
  assert.equal(single.last, null);
  assert.deepEqual(edges(view([])), { first: null, last: null });
});

test("маршрут: метки карты — визит, пропущенная, заказ рядом и далеко; без координат точки на карте нет; линии нет", () => {
  const { points, withoutCoords } = routePoints(day);
  assert.equal(withoutCoords, 1); // «Г» без координат — только в списке
  assert.deepEqual(points.map((p) => `${p.key}:${p.kind}:${p.edge ?? "-"}:${p.no ?? "-"}`), [
    "s-1:visit:both:1", // первая (09:00) и последняя (15:30, повторный визит) отметка — в одной точке
    "o-11:order:-:-",
    "s-2:missed:-:-",
    "o-12:check:-:-", // заказ в 8 км от точки — «требует проверки», метка там, где был телефон
  ]);
  assert.equal(pointColor({ kind: "visit", edge: "start" }), "#1f9d6b");
  assert.equal(pointColor({ kind: "visit", edge: "end" }), "#dc4c4c");
  assert.equal(pointColor({ kind: "check", edge: null }), "#e0922f");
  assert.equal(pointColor({ kind: "missed", edge: null }), "#8a94a6");
  assert.equal(pointColor({ kind: "visit", edge: "both" }), "#1f9d6b");
  assert.equal(pointStroke({ edge: "both" }), "#dc4c4c");
  assert.equal(pointStroke({ edge: "start" }), "#ffffff");

  // Последняя отметка в другой точке — красная там.
  const two = routePoints(view([stop({ marketId: 1 }), stop({ no: 2, marketId: 2, lat: 41.6, lon: 60.7, at: "11:00:00", marks: ["11:00:00"] })]));
  assert.deepEqual(two.points.map((p) => p.edge), ["start", "end"]);

  // Заказ без визита — оранжевая метка точки; координаты «0, 0» — не точка.
  const phone = routePoints(view([stop({ status: "no_visit", at: null, marks: [], orders: [order({ lat: 0, lon: 0 })] })]));
  assert.deepEqual(phone.points.map((p) => p.kind), ["check"]);
});

test("маршрут: время у меток карты — отметки визита, заказ далеко от точки, заказ без визита; у пропущенной и заказа рядом — нет", () => {
  const { points } = routePoints(day);
  assert.deepEqual(points.map((p) => `${p.key}=${pointTime(p) ?? "-"}`), [
    "s-1=09:00 · 15:30", // повторный визит — обе отметки
    "o-11=-", // заказ рядом с точкой — время уже у точки
    "s-2=-", // пропущенная точка — отметок нет
    "o-12=заказ 14:00", // заказ в 8 км — время там, где был телефон
  ]);
  // Заказ без визита: у точки — время первого заказа; место оформления, первое и последнее событие дня, — тоже с временем.
  const phone = routePoints(view([stop({ status: "no_visit", at: null, marks: [], orders: [order({ id: 1, at: "08:10:00" }), order({ id: 2, at: "11:00:00", lat: 41.56, lon: 60.64 })] })]));
  assert.deepEqual(phone.points.map((p) => `${p.key}:${p.edge ?? "-"}=${pointTime(p) ?? "-"}`), ["s-1:start=заказ 08:10", "o-2:end=заказ 11:00"]);
  assert.equal(pointTime(phone.points[0], (s, v) => s.replace("заказ", "buyurtma").replace("{time}", v.time)), "buyurtma 08:10");
});

test("маршрут: состояние дня, расстояние, координаты, окно отметок", () => {
  assert.equal(dayState(day, "2026-12-12"), "finished");
  assert.equal(dayState(view([]), "2026-12-12"), "no_data");
  assert.equal(dayState(view([], "2026-12-12"), "2026-12-12"), "not_started");
  assert.equal(dayState(view([stop({})], "2026-12-12"), "2026-12-12"), "in_progress");
  assert.deepEqual(Object.keys(DAY_STATE), ["no_data", "in_progress", "not_started", "finished"]);
  assert.equal(distance(14), "14 м");
  assert.equal(distance(8049), "8 км");
  assert.equal(distance(1250), "1,3 км");
  assert.equal(distance(null), "—");
  assert.equal(coords(41.311081, 69.240562), "41.311081, 69.240562");
  assert.equal(coords(0, 0), null);
  assert.equal(markWindow("09:00:00", "17:05:12"), "09:00–17:05");
  assert.equal(markWindow(null, null), "—");
  assert.equal(hms("09:32:15.528942"), "09:32:15");
});

test("маршрут: неделя и месяц — месяц не позже сегодняшнего дня", () => {
  assert.deepEqual(periodRange("week", "2026-12-11", "2026-12-12"), { from: "2026-12-05", to: "2026-12-11" });
  assert.deepEqual(periodRange("month", "2026-12-11", "2026-12-12"), { from: "2026-12-01", to: "2026-12-12" });
  assert.deepEqual(periodRange("month", "2026-02-10", "2026-12-12"), { from: "2026-02-01", to: "2026-02-28" });
  assert.deepEqual(periodRange("week", "2026-03-02", "2026-12-12"), { from: "2026-02-24", to: "2026-03-02" });
  assert.ok(isRoutePeriod("week"));
  assert.ok(!isRoutePeriod("year"));
});
