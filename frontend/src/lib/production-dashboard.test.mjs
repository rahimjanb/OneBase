// Показатели производства (этап 9, lib/production-dashboard.ts): сравнения неделя к неделе и день к дню, направление изменения, простои
// словами, масштаб графика; страница и вкладка подключены; у надписей есть переводы. node --test src/lib/production-dashboard.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { dayRows, hasData, mainUnit, minutesText, niceTop, shortageStatusLabel, signed, trend, unitOf } from "./production-dashboard.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

const totals = (units = [], patch = {}) => ({
  units, defectKg: 0, defectPercent: null, wasteKg: 0, wasteExceeded: 0, evaporationKg: 0, evaporationPercent: null, evaporationOut: 0, downtimeMinutes: 0,
  shifts: 0, pending: 0, crew: 0, present: 0, late: 0, absent: 0, ...patch,
});
const u = (unit, plan, fact) => ({ unit, plan, fact, percent: plan > 0 ? Math.round((fact / plan) * 1000) / 10 : null });

test("основная единица — первая в итогах; строка единицы из другого периода — пустая, если её не было", () => {
  const week = totals([u("кг", 2000, 2050), u("шт", 0, 400)]);
  assert.equal(mainUnit(week), "кг");
  assert.equal(mainUnit(totals()), null);
  assert.deepEqual(unitOf(week, "шт"), { unit: "шт", plan: 0, fact: 400, percent: null });
  assert.deepEqual(unitOf(totals(), "кг"), { unit: "кг", plan: 0, fact: 0, percent: null });
});

test("разница со знаком и направление: больше выпуска — хорошо, больше брака и простоев — плохо", () => {
  assert.equal(signed(1350), "+1 350");
  assert.equal(signed(-20.5), "−20,5");
  assert.equal(signed(0.0001), "0");
  assert.equal(trend(2050, 700, true), "up-good");
  assert.equal(trend(30, 60, false), "down-good");
  assert.equal(trend(15, 5, false), "up-bad");
  assert.equal(trend(500, 600, true), "down-bad");
  assert.equal(trend(5, 5, true), "same");
  assert.equal(trend(null, 5, true), null);
});

test("простои словами: часы и минуты, только часы, только минуты", () => {
  assert.deepEqual(minutesText(90), { text: "{h} ч {m} мин", vars: { h: "1", m: "30" } });
  assert.deepEqual(minutesText(120), { text: "{h} ч", vars: { h: "2" } });
  assert.deepEqual(minutesText(0), { text: "{m} мин", vars: { m: "0" } });
});

test("день к дню: факт дня в основной единице и разница с предыдущим днём; пустые дни без разницы", () => {
  const byDay = [
    { date: "2031-03-03", totals: totals([u("кг", 1000, 950)], { shifts: 1, defectKg: 50, downtimeMinutes: 30 }) },
    { date: "2031-03-04", totals: totals([u("кг", 1000, 1100)], { shifts: 1 }) },
    { date: "2031-03-05", totals: totals() },
    { date: "2031-03-06", totals: totals() },
  ];
  const rows = dayRows(byDay, "кг");
  assert.deepEqual(rows.map((r) => [r.plan, r.fact, r.percent, r.delta]), [[1000, 950, 95, null], [1000, 1100, 110, 150], [0, 0, null, -1100], [0, 0, null, null]]);
  assert.deepEqual([rows[0].shifts, rows[0].defectKg, rows[0].downtimeMinutes], [1, 50, 30]);
  assert.deepEqual(dayRows(byDay, null).map((r) => r.delta), [null, null, null, null]);
  // Будущие дни (позже сегодня): только план, без процента и разницы.
  const ahead = dayRows(byDay, "кг", "2031-03-04");
  assert.deepEqual(ahead.map((r) => [r.future, r.percent, r.delta]), [[false, 95, null], [false, 110, 150], [true, null, null], [true, null, null]]);
});

test("шкала графика — круглые деления; пустая неделя — без данных", () => {
  assert.deepEqual(niceTop(1100), { top: 1500, step: 500 });
  assert.deepEqual(niceTop(0), { top: 4, step: 1 });
  assert.deepEqual(niceTop(37), { top: 40, step: 10 });
  const empty = { week: totals(), previous: totals(), raw: [], shortages: [] };
  assert.equal(hasData(empty), false);
  assert.equal(hasData({ ...empty, previous: totals([], { shifts: 1 }) }), true);
  assert.deepEqual(Object.keys(shortageStatusLabel), ["PurchaseRequired", "Ordered", "InTransit", "Arrived", "Ready"]);
});

test("подключено: страница берёт показатели с сервера, открыта как «Смены», вкладка и заголовок загрузки есть", () => {
  const page = read("../app/(app)/production/dashboard/page.tsx");
  assert.match(page, /apiTry<ProductionWeekDashboard>\(`\/api\/production\/dashboard\$\{qs\(/);
  assert.match(page, /await requireShifts\(\)/);
  const sections = read("../components/shell/sections.ts");
  assert.match(sections, /key: "dashboard", label: "Показатели", href: "\/production\/dashboard", icon: ChartColumn, permission: \[\.\.\.productionViewers, "production\.plan", "production\.shiftview"\]/);
  assert.match(read("../components/shell/RouteSkeleton.tsx"), /"\/production\/dashboard": "Показатели"/);
  const view = read("../components/production/dashboard/DashboardView.tsx");
  for (const part of ["<Tiles data={data} />", "<DayChart data={data} />", "<Workshops data={data} />", "<Shifts data={data} />", "<Materials data={data} />", "<Workers data={data} />"]) {
    assert.ok(view.includes(part), part);
  }
  assert.match(view, /data\.scope !== "shifts" && <Workshops/);
});

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

const literals = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи показателей есть перевод, включая ошибки сервера и причины простоев", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("../components/production/dashboard/DashboardView.tsx")),
    ...literals(read("../app/(app)/production/dashboard/page.tsx")),
    ...literals(read("./production-dashboard.ts")),
    "Показатели производства видят начальник производства, руководство, мастера цехов и мастера смен.",
    "Этот цех вам не виден — выберите свой цех.",
    "оборудование",
    "нет сырья",
    "электричество",
    "нехватка людей",
    "организация",
    "качество",
    "другое",
  ];
  assert.ok(texts.length > 60, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionDashboard,/);
});
