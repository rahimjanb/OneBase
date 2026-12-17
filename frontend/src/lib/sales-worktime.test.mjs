// «Продажи → Рабочее время» (lib/sales/worktime.ts): подписи длительности и опоздания, план дня, неделя графика, сетка формы и тело API,
// даты по Ташкенту; страницы и вкладки подключены; у каждой надписи есть узбекский перевод, тексты сервера переводятся шаблонами.
// node --test src/lib/sales-worktime.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { translate } from "../i18n/core.ts";
import {
  PRESETS,
  SOURCE,
  STATUS,
  STATUS_FILTERS,
  WEEKDAYS,
  apiDays,
  daysOf,
  dmy,
  duration,
  hours,
  lateText,
  monthStart,
  planText,
  query,
  shiftDay,
  tashkentDateTime,
  tashkentTime,
  tashkentToday,
  weekText,
} from "./sales/worktime.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("длительность: минуты, часы, часы с минутами; нет значения — прочерк", () => {
  assert.equal(duration(null), "—");
  assert.equal(duration(0), "0 мин");
  assert.equal(duration(45), "45 мин");
  assert.equal(duration(120), "2 ч");
  assert.equal(duration(125), "2 ч 05 мин");
  assert.equal(duration(-3), "0 мин");
  assert.equal(hours(450), (7.5).toLocaleString("ru-RU"));
  assert.equal(hours(null), "—");
});

test("опоздание: минуты опоздания; ещё не начал после начала смены — «уже …»; без опоздания — прочерк", () => {
  assert.equal(lateText({ status: "finished", lateMinutes: 20, lateNowMinutes: null }), "20 мин");
  assert.equal(lateText({ status: "not_started", lateMinutes: null, lateNowMinutes: 65 }), "уже 1 ч 05 мин");
  assert.equal(lateText({ status: "working", lateMinutes: 0, lateNowMinutes: null }), "—");
});

test("план дня: время смены, праздник — текстом сервера, разовый выходной, выходной по графику, нет графика", () => {
  assert.equal(planText({ planBasis: "schedule", planStart: "09:00", planEnd: "18:00", planTitle: "09:00–18:00, перерыв 13:00–14:00" }), "09:00–18:00");
  assert.equal(planText({ planBasis: "holiday", planStart: null, planEnd: null, planTitle: "Праздник: Новый год" }), "Праздник: Новый год");
  assert.equal(planText({ planBasis: "override", planStart: null, planEnd: null, planTitle: "Выходной (разово)" }), "Выходной (разово)");
  assert.equal(planText({ planBasis: "schedule", planStart: null, planEnd: null, planTitle: "Выходной" }), "Выходной");
  assert.equal(planText({ planBasis: "none", planStart: null, planEnd: null, planTitle: null }), "Нет графика");
});

test("неделя графика коротко: одинаковые соседние дни — диапазоном, выходные пропускаются; без рабочих дней — «Все дни выходные»", () => {
  const d = (start, end, breakStart = "13:00", breakEnd = "14:00") => ({ start, end, breakStart, breakEnd });
  assert.equal(weekText([d("09:00", "18:00"), d("09:00", "18:00"), d("09:00", "18:00"), d("09:00", "18:00"), d("09:00", "18:00"), d("09:00", "14:00", null, null), null]), "Пн–Пт 09:00–18:00, Сб 09:00–14:00");
  assert.equal(weekText([d("09:00", "18:00"), null, d("09:00", "18:00"), null, null, null, null]), "Пн 09:00–18:00, Ср 09:00–18:00");
  assert.equal(weekText([null, null, null, null, null, null, null]), "Все дни выходные");
});

test("сетка формы из версии графика и обратно в API: пустой перерыв — null, выходной — works=false; пресеты только заполняют форму", () => {
  const schedule = { days: [{ start: "08:30", end: "17:30", breakStart: null, breakEnd: null }, null, null, null, null, null, null] };
  const days = daysOf(schedule);
  assert.equal(days.length, 7);
  assert.deepEqual(days[0], { works: true, start: "08:30", end: "17:30", breakStart: "", breakEnd: "" });
  assert.deepEqual(days[1].works, false);
  assert.deepEqual(apiDays(days)[0], { works: true, start: "08:30", end: "17:30", breakStart: null, breakEnd: null });
  assert.deepEqual(daysOf(null).map((x) => x.works), [false, false, false, false, false, false, false]);
  const [five, six, short] = PRESETS.map((p) => p.days());
  assert.deepEqual(five.map((x) => x.works), [true, true, true, true, true, false, false]);
  assert.deepEqual(six.map((x) => x.works), [true, true, true, true, true, true, false]);
  assert.deepEqual([short[5].end, short[5].breakStart, short[4].end], ["14:00", "", "18:00"]);
});

test("даты: сегодня по Ташкенту (UTC+5), сдвиг дня через границу месяца, начало месяца, дд.мм.гггг, время ISO по Ташкенту", () => {
  assert.equal(tashkentToday(Date.parse("2026-12-17T19:30:00Z")), "2026-12-18");
  assert.equal(tashkentToday(Date.parse("2026-12-17T18:59:00Z")), "2026-12-17");
  assert.equal(shiftDay("2026-03-01", -1), "2026-02-28");
  assert.equal(shiftDay("2026-12-31", 1), "2027-01-01");
  assert.equal(monthStart("2026-12-17"), "2026-12-01");
  assert.equal(dmy("2026-12-07"), "07.12.2026");
  assert.equal(tashkentTime("2026-12-17T03:58:00Z"), "08:58");
  assert.equal(tashkentDateTime("2026-12-17T19:30:00+00:00"), "18.12.2026 00:30");
  assert.equal(query({ date: "2026-12-17", region: "", agent: 5, status: null }), "?date=2026-12-17&agent=5");
  assert.equal(query({}), "");
});

test("статусы — те же коды, что у сервера (WorkDayStatus), источники отметок — визит Linko и исправление", () => {
  const server = read("../../../backend/src/OneBase.Application/Sales/WorkTime/WorkTimeMath.cs");
  const codes = [...server.matchAll(/public const string \w+ = "([a-z_]+)";/g)].map((m) => m[1]);
  assert.deepEqual([...codes].sort(), Object.keys(STATUS).sort());
  assert.deepEqual(Object.keys(SOURCE), ["linko", "correction"]);
  assert.ok(STATUS_FILTERS.some((s) => s.value === "late") && STATUS_FILTERS.some((s) => s.value === "early"));
});

test("подключено: страница раздела, вкладка «Рабочее время» в продажах и в карточке ТП, доступ охватам, выбор ТП в окне пользователя", () => {
  const page = read("../app/(app)/sales/worktime/page.tsx");
  assert.match(page, /scope\?\.level === "Agent"/);
  assert.match(page, /<MyWorkTime today=\{today\} \/>/);
  assert.match(page, /canSettings=\{canManage && \(!scope \|\| scope\.level === "Organization"\)\}/);
  assert.match(read("../app/(app)/sales/agents/[id]/worktime/page.tsx"), /<AgentTabs agentId=\{a\.id\} active="worktime"/);
  assert.match(read("../components/sales/AgentTabs.tsx"), /key: "worktime", label: "Рабочее время", href: `\$\{base\}\/worktime`/);
  const tabs = read("../components/sales/tabs.ts");
  assert.match(tabs, /key: "worktime", label: "Рабочее время", description: "графики и опоздания ТП", href: "\/sales\/worktime"/);
  const access = read("./sales/access.ts");
  for (const level of ["Rm", "Supervisor", "Agent"]) assert.match(access, new RegExp(`${level}: \\[[^\\]]*"worktime"`));
  assert.match(access, /\["worktime", "\/sales\/worktime"\]/);
  const dialog = read("../components/settings/UserDialog.tsx");
  assert.match(dialog, /salesAgentId:\s*role && isSalesAgentRole\(role\.name\) && !isMe && salesAgent\s*\?\s*Number\(salesAgent\)/);
  assert.match(read("../components/settings/SalesRegionsPicker.tsx"), /export const SALES_AGENT_ROLE = "Торговый представитель";/);
  assert.match(read("../../../backend/src/OneBase.Application/Security/SystemRoles.cs"), /SalesAgentRole = "Торговый представитель"/);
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

test("у каждой надписи рабочего времени есть перевод", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("./sales/worktime.ts")),
    ...literals(read("../components/sales/worktime/WorkTimeParts.tsx")),
    ...literals(read("../components/sales/worktime/MyWorkTime.tsx")),
    ...literals(read("../components/sales/worktime/AgentWorkTime.tsx")),
    ...literals(read("../components/sales/worktime/WorkTimeManager.tsx")),
    ...literals(read("../app/(app)/sales/worktime/page.tsx")),
    ...literals(read("../app/(app)/sales/agents/[id]/worktime/page.tsx")),
    ...literals(read("../components/settings/SalesRegionsPicker.tsx")),
    ...WEEKDAYS,
  ];
  assert.ok(texts.length > 150, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
});

/** Словарь узбекского как в приложении: файлы разделов в порядке index.ts (поздний перекрывает ранний). */
async function uzDict() {
  const index = read("../i18n/uz/index.ts");
  const files = new Map([...index.matchAll(/^import (\w+) from "\.\/(\w+)";/gm)].map((m) => [m[1], m[2]]));
  const order = [...index.matchAll(/^\s*\.\.\.(\w+),/gm)].map((m) => m[1]);
  const dict = {};
  for (const name of order) Object.assign(dict, (await import(`../i18n/uz/${files.get(name)}.ts`)).default);
  return dict;
}

test("тексты сервера (ошибки и уведомления) переводятся шаблонами словаря — их не перехватывают короткие шаблоны других разделов", async () => {
  const dict = await uzDict();
  const uz = (text) => translate(dict, text);
  assert.equal(uz("Смена начинается в 09:00"), "Smena 09:00 da boshlanadi");
  assert.equal(uz("Смена заканчивается в 18:00"), "Smena 18:00 da tugaydi");
  assert.equal(uz("Не начал рабочий день: Алиев Бахтиёр"), "Ish kunini boshlamadi: Алиев Бахтиёр");
  assert.equal(uz("Ташкент-1. Смена с 09:00, опаздывает 30 мин."), "Ташкент-1. Smena 09:00 dan, 30 daqiqa kechikmoqda.");
  assert.equal(uz("Ранний уход: Алиев Бахтиёр"), "Erta ketish: Алиев Бахтиёр");
  assert.equal(uz("Ташкент-1. Последний визит в 16:30, смена до 18:00 — раньше на 90 мин."), "Ташкент-1. Oxirgi tashrif 16:30 da, smena 18:00 gacha — 90 daqiqa oldin.");
  assert.equal(uz("Начало дня засчитается по первому визиту в Linko."), "Kun boshlanishi Linko'dagi birinchi tashrif bo'yicha hisoblanadi.");
  assert.equal(
    uz("Окончание должно быть позже начала рабочего дня — первого визита в Linko в 09:30."),
    "Tugash ish kuni boshlanishidan — Linko'dagi birinchi tashrifdan (09:30) keyin bo'lishi kerak.",
  );
  assert.equal(uz("Начало должно быть раньше последнего визита в Linko в 15:25."), "Boshlanish Linko'dagi oxirgi tashrifdan (15:25) oldin bo'lishi kerak.");
  assert.equal(uz("Свой график и свои отметки меняет вышестоящий руководитель."), "O'z jadvalingiz va belgilaringizni yuqori turuvchi rahbar o'zgartiradi.");
  assert.equal(uz("Праздник: Новый год"), "Bayram: Новый год");
  assert.equal(uz("Допуск опоздания — от 0 до 120 минут."), "Kechikishga ruxsat — 0 dan 120 daqiqagacha.");
  assert.equal(uz("Период — не длиннее 93 дней."), "Davr — 93 kundan uzun emas.");
  // «Переработка» у технолога — другое слово (qayta ishlash): у рабочего времени — свой ключ с контекстом.
  assert.equal(translate(dict, "рабочее время::Переработка"), "Qo'shimcha ish");
  assert.equal(translate(null, "рабочее время::Переработка"), "Переработка");
});

test("каждый текст ошибки и уведомления сервера рабочего времени есть в словаре (постоянный или шаблоном)", () => {
  const keys = uzKeys();
  const sources = [
    "../../../backend/src/OneBase.Application/Sales/WorkTime/SalesWorkTimeService.cs",
    "../../../backend/src/OneBase.Application/Sales/WorkTime/SalesWorkTimeService.Commands.cs",
    "../../../backend/src/OneBase.Application/Sales/WorkTime/SalesWorkTimeNotifier.cs",
    "../../../backend/src/OneBase.Api/Controllers/SalesWorkTimeController.cs",
  ].map(read);
  // Строки сервера с подстановками → шаблоны: {выражение} → {x}; сравниваются по постоянным частям.
  const shape = (s) => s.replace(/\{[^}]+\}/g, "{}");
  const keyShapes = new Set([...keys].map(shape));
  const texts = sources
    .flatMap((s) => s.split("\n").filter((l) => !/^\s*\/\//.test(l)))
    .flatMap((l) => [...l.matchAll(/(?:new Field\w+Exception|error =|Notify\w*|SendAsync[^"]*)\(?\s*\$?"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));
  assert.ok(texts.length >= 15, `текстов сервера найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keyShapes.has(shape(x))))], []);
});

test("кнопок «Начать / Завершить рабочий день» нет: начало и окончание — визиты Linko, на сервере нет приёма нажатий", () => {
  const controller = read("../../../backend/src/OneBase.Api/Controllers/SalesWorkTimeController.cs");
  assert.doesNotMatch(controller, /me\/start|me\/end/);
  const service = read("../../../backend/src/OneBase.Application/Sales/WorkTime/SalesWorkTimeService.Commands.cs");
  assert.doesNotMatch(service, /MarkAsync|ClientKey/);
  for (const file of ["MyWorkTime.tsx", "WorkTimeParts.tsx", "AgentWorkTime.tsx", "WorkTimeManager.tsx"]) {
    const ui = read(`../components/sales/worktime/${file}`);
    assert.doesNotMatch(ui, /Начать рабочий день|Завершить рабочий день|me\/start|me\/end|factSource|receivedAt/, file);
  }
  assert.match(read("../components/sales/worktime/MyWorkTime.tsx"), /Начало дня — первый визит в Linko, окончание — последний визит/);
  const math = read("../../../backend/src/OneBase.Application/Sales/WorkTime/WorkTimeMath.cs");
  assert.match(math, /var start = correctedStart \?\? linkoFirst;/);
});
