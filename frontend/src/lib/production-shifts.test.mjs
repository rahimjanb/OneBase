// «Производство → Смены» (этап 3, lib/production-shifts.ts): время смены по Ташкенту, ночная смена, явка по табелю, проверки состава, ссылки;
// вкладка и доступ мастера смены; переводы экрана и текстов сервера. node --test src/lib/production-shifts.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { canOpen, screenPermissions } from "./navigation.ts";
import {
  addDay,
  attendanceFromDay,
  away,
  clock,
  crewBody,
  crewProblems,
  localDate,
  minutesText,
  pickOf,
  shiftPlan,
  shiftsHref,
  timeInShift,
  windowFromTimes,
  windowLabel,
} from "./production-shifts.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("время смены — по Ташкенту: подписи, дата, ночная смена заканчивается на следующий день", () => {
  assert.equal(clock("2026-12-16T03:00:00Z"), "08:00");
  assert.equal(clock("2026-12-16T15:00:00+00:00"), "20:00");
  assert.equal(clock(null), "");
  assert.equal(localDate("2026-12-16T20:30:00Z"), "2026-12-17"); // 01:30 по Ташкенту
  assert.equal(windowLabel("2026-12-16T03:00:00Z", "2026-12-16T15:00:00Z"), "08:00–20:00");
  assert.equal(windowLabel(null, "2026-12-16T15:00:00Z"), "");

  const day = windowFromTimes("2026-12-16", "08:00", "20:00");
  assert.deepEqual(day, { startsAt: "2026-12-16T03:00:00.000Z", endsAt: "2026-12-16T15:00:00.000Z" });
  const night = windowFromTimes("2026-12-16", "20:00", "08:00");
  assert.deepEqual(night, { startsAt: "2026-12-16T15:00:00.000Z", endsAt: "2026-12-17T03:00:00.000Z" });
  // Конец, равный началу, — сутки.
  assert.equal(windowFromTimes("2026-12-16", "08:00", "08:00")?.endsAt, "2026-12-17T03:00:00.000Z");
  assert.equal(windowFromTimes("2026-12-16", "8:00", "20:00"), null);
  assert.equal(windowFromTimes("2026-12-16", "", "20:00"), null);
});

test("начало простоя внутри смены: раньше начала смены — уже следующий день", () => {
  const nightStart = "2026-12-16T15:00:00.000Z"; // 20:00
  assert.equal(timeInShift(nightStart, "22:15"), "2026-12-16T17:15:00.000Z");
  assert.equal(timeInShift(nightStart, "02:30"), "2026-12-16T21:30:00.000Z"); // 17.12 02:30 по Ташкенту
  assert.equal(timeInShift("2026-12-16T03:00:00.000Z", "10:00"), "2026-12-16T05:00:00.000Z");
  assert.equal(timeInShift(nightStart, "25:00x"), null);
});

test("явка по табелю Verifix — как на сервере; отпуск, выходной и отсутствие — не в автоподбор", () => {
  assert.equal(attendanceFromDay("present"), "Present");
  assert.equal(attendanceFromDay("late"), "Late");
  assert.equal(attendanceFromDay("absent"), "Absent");
  assert.equal(attendanceFromDay("leave"), "Absent");
  for (const d of ["expected", "dayoff", "noschedule", "unknown", null, undefined]) assert.equal(attendanceFromDay(d), "Unchecked");
  assert.ok(away("leave") && away("dayoff") && away("absent"));
  assert.ok(!away("present") && !away("late") && !away("expected") && !away(null));
});

const candidate = (key, day, extra = {}) => ({
  key,
  employeeId: key,
  userId: null,
  name: `Работник ${key}`,
  position: "Пекарь",
  schedule: null,
  inWorkshop: true,
  day,
  dayReason: null,
  planBegin: null,
  firstIn: null,
  experience: 0,
  workshopShifts: 0,
  busy: null,
  inShift: false,
  suggested: false,
  ...extra,
});

test("состав перед открытием: явка у всех, кто-то на месте, заменить можно только отсутствующего; замена уходит номером в списке", () => {
  assert.deepEqual(crewProblems([]), ["Выберите работников смены."]);
  const a = pickOf(candidate("a", "present"), true);
  const b = pickOf(candidate("b", "expected"));
  const c = pickOf(candidate("c", "absent"));
  assert.equal(a.attendance, "Present");
  assert.equal(a.auto, true);
  assert.equal(b.attendance, "Unchecked");
  assert.deepEqual(crewProblems([a, b]), ["Проверьте явку: не отмечено у 1."]);
  assert.deepEqual(crewProblems([c]), ["В смене нет ни одного работника на месте."]);
  assert.deepEqual(crewProblems([a, { ...b, attendance: "Late" }]), []);

  const d = { ...pickOf(candidate("d", "present")), replaces: "c" };
  assert.deepEqual(crewProblems([a, c, d]), []);
  assert.deepEqual(crewProblems([a, { ...c, attendance: "Present" }, d]), ["Работник d: заменить можно только отсутствующего из состава."]);
  assert.deepEqual(crewBody([a, c, d]), [
    { employeeId: "a", userId: null, attendance: "Present", auto: true, replaces: null },
    { employeeId: "c", userId: null, attendance: "Absent", auto: false, replaces: null },
    { employeeId: "d", userId: null, attendance: "Present", auto: false, replaces: 1 },
  ]);
});

test("план смены по делению дня, ссылки доски и журнала, минуты простоя, соседний день", () => {
  const split = [{ shiftNo: 1, quantity: 600 }, { shiftNo: 2, quantity: 400 }];
  assert.equal(shiftPlan(split, 2), 400);
  assert.equal(shiftPlan(split, 3), null);
  assert.equal(shiftPlan([], 1), null);
  assert.equal(shiftsHref(), "/production/shifts");
  assert.equal(shiftsHref("2026-12-16"), "/production/shifts?date=2026-12-16");
  assert.equal(shiftsHref("2026-12-16", true), "/production/shifts?view=journal&date=2026-12-16");
  assert.equal(shiftsHref(null, true), "/production/shifts?view=journal");
  assert.deepEqual(minutesText(45), { h: 0, m: 45 });
  assert.deepEqual(minutesText(150), { h: 2, m: 30 });
  assert.equal(addDay("2026-12-31", 1), "2027-01-01");
  assert.equal(addDay("2026-03-01", -1), "2026-02-28");
});

test("вкладка «Смены» видна производству, начальнику производства и назначенному мастеру смены без прав производства", () => {
  const sections = read("../components/shell/sections.ts");
  const line = sections.split("\n").find((l) => l.includes('key: "shifts"') && l.includes("/production/shifts"));
  assert.ok(line, "вкладки «Смены» нет");
  assert.match(line, /\.\.\.productionViewers/);
  assert.match(line, /"production\.plan"/);
  assert.match(line, /"production\.shiftview"/);
  const master = { permissions: ["procurement.request"], productionShifts: true };
  assert.ok(screenPermissions(master).includes("production.shiftview"));
  assert.ok(canOpen("/production", screenPermissions(master)));
  assert.ok(!screenPermissions({ permissions: ["procurement.request"], productionShifts: false }).includes("production.shiftview"));
  // Страницы смен пускают по признаку из /api/auth/me, а не только по правам «Производства».
  for (const page of ["../app/(app)/production/shifts/page.tsx", "../app/(app)/production/shifts/[id]/page.tsx"]) {
    assert.match(read(page), /requireShifts\(\)/, page);
  }
});

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

const tCalls = (source) => [...source.matchAll(/\bt\("((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);

/** Русские строки lib/production-shifts.ts (метки явки и причин простоя, проверки состава). Комментарии — не надписи. */
const libTexts = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи «Смен» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const shifts = "../components/production/shifts/";
  const texts = [
    ...["ShiftBoardView.tsx", "OpenShiftWizard.tsx", "CrewPicker.tsx", "ShiftOpsPanels.tsx"].flatMap((f) => tCalls(read(shifts + f))),
    ...tCalls(read("../components/production/ShiftView.tsx")),
    ...tCalls(read("../components/production/ShiftsView.tsx")),
    ...tCalls(read("../components/production/workshops/WorkshopSettings.tsx")),
    ...tCalls(read("../app/(app)/production/shifts/page.tsx")),
    ...libTexts(read("./production-shifts.ts")),
  ];
  assert.ok(texts.length > 300, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
  const sections = read("../components/shell/sections.ts");
  const tab = sections.split("\n").find((l) => l.includes('key: "shifts"') && l.includes("/production/shifts"));
  for (const text of [...tab.matchAll(/(?:label|short|description): "([^"]+)"/g)].map((m) => m[1])) assert.ok(keys.has(text), text);
});

test("тексты сервера смен переводятся шаблонами; словарь смен стоит раньше «Плана» (шаблон «Смена {n}» не перехватывает)", () => {
  const dict = read("../i18n/uz/productionShifts.ts");
  for (const key of [
    // Шаблоны проверок состава в браузере совпадают с серверными.
    "Проверьте явку: не отмечено у {n}.",
    "{name}: заменить можно только отсутствующего из состава.",
    "Состав смены: не проверена явка — {n}.",
    "Простои: внесите простои или отметьте, что их не было.",
    "Внесите отходы смены, кг (0 — если не было).",
    "Уже в другой смене в это время: {list}. Поставить в пересекающиеся смены может только начальник производства.",
    "Смена {n} по заданию {order} на {date} уже открыта — обновите доску смен.",
    "Смена открыта: {shop}, {date}, смена {n} ({from}–{to}), задание {order}; мастер {master}",
    "Отметка явки: {name} — {label}",
    "Простой {minutes} мин с {time}: {reason}",
    "Мастер смены: {old} → {name}",
    "Вы назначены мастером смены {number}",
    "Закрыть смену может только её мастер или начальник производства.",
    "Закрытую смену не правят — исправления вносит корректировка.",
    // В смену — только работающие сотрудники Verifix из производства (17.12).
    "{name}: нет среди сотрудников Verifix — в смену ставят работающих сотрудников Verifix из производства.",
    "{name}: по Verifix работает не в производстве — в смену ставят сотрудников подразделений производства.",
    "Производство не связано с Verifix — начальник производства привязывает подразделения в «Настройки → Отделы → Производство».",
  ]) {
    assert.ok(dict.includes(`"${key}":`), key);
  }
  // Длинный шаблон «Мастер смены: {old} → {name}» — раньше короткого «Мастер смены: {name}».
  assert.ok(dict.indexOf('"Мастер смены: {old} → {name}"') < dict.indexOf('"Мастер смены: {name}"'));
  const index = read("../i18n/uz/index.ts");
  assert.ok(index.indexOf("...productionShifts,") > 0 && index.indexOf("...productionShifts,") < index.indexOf("...productionPlan,"));
});

test("подбор в смену — только работники производства в Verifix: поиск среди них, у чужих цехов — подразделение", () => {
  const picker = read("../components/production/shifts/CrewPicker.tsx");
  assert.match(picker, /Поиск по имени среди работников производства/);
  assert.doesNotMatch(picker, /из других отделов/);
  assert.match(picker, /c\.division \?\? t\("другой цех"\)/);
  assert.match(picker, /!data\.productionLinked/);
  assert.match(picker, /data\.productionLinked && !data\.workshopLinked/);
});
