import { test } from "node:test";
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { MAX_PERIOD_DAYS, barWidth, daysBetween, isDay, periodHref, periodTitle, presetRange, readPeriod, sharePct, tons } from "./sales/agent-period.ts";

const NB = " "; // разделитель тысяч ru-RU

test("период ТП: готовые периоды — сегодня, вчера, неделя с понедельника, месяц с 1-го", () => {
  // 17.12.2026 — четверг
  assert.deepEqual(presetRange("today", "2026-12-17"), { from: "2026-12-17", to: "2026-12-17" });
  assert.deepEqual(presetRange("yesterday", "2026-12-17"), { from: "2026-12-16", to: "2026-12-16" });
  assert.deepEqual(presetRange("week", "2026-12-17"), { from: "2026-12-14", to: "2026-12-17" });
  assert.deepEqual(presetRange("month", "2026-12-17"), { from: "2026-12-01", to: "2026-12-17" });
  // понедельник — неделя из одного дня, воскресенье — с прошлого понедельника
  assert.deepEqual(presetRange("week", "2026-12-14"), { from: "2026-12-14", to: "2026-12-14" });
  assert.deepEqual(presetRange("week", "2026-12-20"), { from: "2026-12-14", to: "2026-12-20" });
  // неделя и «вчера» через границу месяца и года
  assert.deepEqual(presetRange("week", "2027-01-02"), { from: "2026-12-28", to: "2027-01-02" });
  assert.deepEqual(presetRange("yesterday", "2027-01-01"), { from: "2026-12-31", to: "2026-12-31" });
  assert.deepEqual(presetRange("month", "2026-12-01"), { from: "2026-12-01", to: "2026-12-01" });
});

test("период ТП: чтение из адреса — готовые периоды, свой период и по умолчанию", () => {
  const today = "2026-12-17";
  assert.deepEqual(readPeriod({}, today), { preset: "month", from: "2026-12-01", to: today, error: null });
  assert.deepEqual(readPeriod({ period: "today" }, today), { preset: "today", from: today, to: today, error: null });
  assert.deepEqual(readPeriod({ period: "week" }, today), { preset: "week", from: "2026-12-14", to: today, error: null });
  assert.deepEqual(readPeriod({ period: ["yesterday", "today"] }, today), { preset: "yesterday", from: "2026-12-16", to: "2026-12-16", error: null });
  assert.deepEqual(readPeriod({ period: "custom", from: "2026-10-25", to: "2026-11-20" }, today), {
    preset: "custom",
    from: "2026-10-25",
    to: "2026-11-20",
    error: null,
  });
  // неизвестный период — этот месяц без ошибки
  assert.deepEqual(readPeriod({ period: "year" }, today), { preset: "month", from: "2026-12-01", to: today, error: null });
});

test("период ТП: неверный свой период — этот месяц и понятная ошибка", () => {
  const today = "2026-12-17";
  const month = { preset: "month", from: "2026-12-01", to: today };
  assert.deepEqual(readPeriod({ period: "custom" }, today), { ...month, error: "Укажите начало и конец периода." });
  assert.deepEqual(readPeriod({ period: "custom", from: "2026-02-31", to: "2026-03-01" }, today), { ...month, error: "Укажите начало и конец периода." });
  assert.deepEqual(readPeriod({ period: "custom", from: "2026-12-01", to: "2026-12-18" }, today), {
    ...month,
    error: "Период не может заканчиваться позже сегодняшнего дня.",
  });
  assert.deepEqual(readPeriod({ period: "custom", from: "2026-12-10", to: "2026-12-01" }, today), { ...month, error: "Начало периода позже конца." });
  // 92 дня можно, 93 — нет
  assert.equal(daysBetween("2026-09-17", "2026-12-17"), 92);
  assert.equal(readPeriod({ period: "custom", from: "2026-09-17", to: today }, today).error, null);
  assert.deepEqual(readPeriod({ period: "custom", from: "2026-09-16", to: today }, today), { ...month, error: "Период — не больше 92 дней." });
  assert.equal(MAX_PERIOD_DAYS, 92);
});

test("период ТП: карточка на прошлом месяце — этот месяц целиком, текущий и будущий — по сегодня", () => {
  const today = "2026-12-17";
  assert.deepEqual(readPeriod({ year: "2026", month: "11" }, today), { preset: "custom", from: "2026-11-01", to: "2026-11-30", error: null });
  assert.deepEqual(readPeriod({ year: "2024", month: "2" }, today), { preset: "custom", from: "2024-02-01", to: "2024-02-29", error: null });
  assert.deepEqual(readPeriod({ year: "2026", month: "12" }, today), { preset: "month", from: "2026-12-01", to: today, error: null });
  assert.deepEqual(readPeriod({ year: "2027", month: "1" }, today), { preset: "month", from: "2026-12-01", to: today, error: null });
  assert.deepEqual(readPeriod({ year: "2026", month: "13" }, today), { preset: "month", from: "2026-12-01", to: today, error: null });
  // явный период важнее месяца карточки
  assert.equal(readPeriod({ year: "2026", month: "11", period: "today" }, today).from, today);
});

test("период ТП: даты yyyy-mm-dd и длина периода", () => {
  assert.equal(isDay("2026-12-17"), true);
  assert.equal(isDay("2024-02-29"), true);
  assert.equal(isDay("2026-02-29"), false);
  assert.equal(isDay("2026-12-1"), false);
  assert.equal(isDay(undefined), false);
  assert.equal(daysBetween("2026-12-17", "2026-12-17"), 1);
  assert.equal(daysBetween("2026-10-25", "2026-11-20"), 27);
  assert.equal(daysBetween("2026-12-31", "2027-01-01"), 2);
});

test("период ТП: адрес сохраняет параметры карточки и меняет только период", () => {
  const path = "/sales/agents/42";
  assert.equal(periodHref(path, "year=2026&month=11&plan=kg", "week"), `${path}?year=2026&month=11&plan=kg&period=week`);
  assert.equal(
    periodHref(path, "period=custom&from=2026-10-01&to=2026-10-31&plan=kg", "today"),
    `${path}?period=today&plan=kg`,
  );
  assert.equal(
    periodHref(path, "plan=kg", "custom", { from: "2026-10-25", to: "2026-11-20" }),
    `${path}?plan=kg&period=custom&from=2026-10-25&to=2026-11-20`,
  );
  assert.equal(periodHref(path, "", "month"), `${path}?period=month`);
});

test("период ТП: подпись периода", () => {
  const g = (m) => ["", "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря"][m];
  assert.equal(periodTitle("2026-12-17", "2026-12-17", g), "17 декабря 2026");
  assert.equal(periodTitle("2026-12-01", "2026-12-17", g), "1–17 декабря 2026");
  assert.equal(periodTitle("2026-10-25", "2026-11-20", g), "25 октября – 20 ноября 2026");
  assert.equal(periodTitle("2026-12-28", "2027-01-02", g), "28 декабря 2026 – 2 января 2027");
});

test("период ТП: тонны, проценты и полосы категорий", () => {
  assert.equal(tons(null), "—");
  assert.equal(tons(0), "0");
  assert.equal(tons(150), "0,15");
  assert.equal(tons(8_300), "8,3");
  assert.equal(tons(12_440), "12,4");
  assert.equal(tons(130_400), "130");
  assert.equal(tons(1_300_000), `1${NB}300`);
  assert.equal(tons(-250), "-0,25");

  // пример ТЗ: 8,3 / 1,2 / 0,5 т из 10 т — 83%, 12%, 5%
  assert.equal(tons(10_000), "10");
  assert.equal(sharePct(8_300 / 10_000), "83%");
  assert.equal(sharePct(1_200 / 10_000), "12%");
  assert.equal(sharePct(500 / 10_000), "5%");
  assert.equal(sharePct(0.125), "13%");
  assert.equal(sharePct(0.004), "0,4%");
  assert.equal(sharePct(1), "100%");
  assert.equal(sharePct(null), "—");

  assert.equal(barWidth(null), 0);
  assert.equal(barWidth(0), 0);
  assert.equal(barWidth(0.001), 1);
  assert.equal(barWidth(0.5), 50);
  assert.equal(barWidth(1.2), 100);
});

const panel = () => readFileSync(new URL("../components/sales/AgentPeriodPanel.tsx", import.meta.url), "utf8");

test("период ТП: у каждой надписи блока есть перевод на узбекский", () => {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const texts = [...panel().matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);
  assert.ok(texts.length > 40, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});

test("период ТП: плитка «АКБ» — число и подпись не противоречат друг другу, строки «с продажами» различимы", () => {
  const source = panel();
  const tile = source.slice(source.indexOf('label={t("АКБ")}'), source.indexOf('label={t("Конверсия в продажи")}'));
  // Число — вся АКБ (k.akb, и вне базы), в подписи «из базы» — активные точки базы (activeInBase), а не та же АКБ: 190 → «183 из 367 в базе».
  assert.match(tile, /value=\{num\(k\.akb\)\}/);
  assert.match(tile, /"\{active\} из \{base\} в базе · \{pct\}", \{ active: num\(a\.activeInBase\)/);
  assert.match(tile, /a\.activeOutsideBase > 0/);
  assert.ok(!tile.includes("unit="), "«из … в базе» рядом с числом АКБ");
  // Плитка «Точек с продажами» (визит с заказом) и строка блока АКБ (все точки с заказом) называются по-разному.
  assert.ok(source.includes('t("Точек с заказами за период (с визитом и без)")'));
  assert.ok(!source.includes('t("Точек с продажами за период")'));
});
