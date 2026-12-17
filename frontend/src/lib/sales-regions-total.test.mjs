// «Все регионы» (17.12.2026): строка «Итого», «План на дату» с выбором дня, «Вып. на дату». Цифры считает сервер (SalesAnalyticsTests
// .RegionsTotal), здесь — что таблица их берёт, а не считает сама, и что у каждой надписи есть перевод. node --test src/lib/sales-regions-total.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

/** Часть tables.tsx от «Регионы» до «К прошлому месяцу» — PlanDayPicker и RegionsTable. */
const regionsPart = () => {
  const source = read("../components/sales/tables.tsx");
  return source.slice(source.indexOf("// ---------- Регионы ----------"), source.indexOf("// ---------- К прошлому месяцу"));
};

test("у каждой надписи таблицы «Все регионы» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const texts = [...regionsPart().matchAll(/\bt\("((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);
  assert.ok(texts.length > 20, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});

test("«План на дату», отклонение и итог — с сервера: в таблице нет своей доли месяца", () => {
  const part = regionsPart();
  for (const field of ["planToDateKg", "deviationKg", "executionToDate", "executionToDateLevel"]) assert.ok(part.includes(`r.${field}`), field);
  assert.ok(part.includes("total={total}"), "итог передаётся в таблицу");
  // Прежний расчёт в браузере (план × прошедшие дни ÷ дней в месяце) убран.
  assert.ok(!/elapsedDays|workedDays\)\s*\/\s*period/.test(part), "доля месяца считается в браузере");
  const types = read("./sales/types.ts");
  assert.match(types, /regionsTotal\?: UnitRow \| null/);
  assert.match(types, /planDay\?: number \| null/);
});

test("день плана по умолчанию — из этого месяца, а не день dataThrough (в начале месяца — день прошлого)", () => {
  const part = regionsPart();
  assert.ok(!part.includes("period.dataThrough"), "день по умолчанию берётся из dataThrough");
  // Как SalesAnalytics.PlanDayOf: отчётный день месяца (workedDays), без данных за месяц — 1-е.
  const match = /const defaultPlanDay = \(period[^)]*\) => (.+);/.exec(part);
  assert.ok(match, "нет defaultPlanDay");
  const defaultPlanDay = new Function("period", `return ${match[1]};`);
  assert.equal(defaultPlanDay({ workedDays: 17 }), 17);
  assert.equal(defaultPlanDay({ workedDays: 0 }), 1); // 01.02, пока данных за февраль нет (dataThrough — 31.01)
  assert.match(part, /day === defaultPlanDay\(period\)/);
  assert.match(part, /Math\.min\(planDay!, period!\.daysInMonth\)/);
});

test("planDay доходит до API со страниц республики, направления и «Моих регионов»", () => {
  for (const page of ["../app/(app)/sales/republic/page.tsx", "../app/(app)/sales/directions/[id]/page.tsx", "../app/(app)/sales/my/page.tsx"]) {
    assert.match(read(page), /apiQuery\(sp, \[[^\]]*"planDay"\]\)/, page);
  }
});

test("строка итога входит в «Копировать» и Excel, а не в сортировку", () => {
  const table = read("../components/sales/DataTable.tsx");
  assert.match(table, /const exported = total \? \[\.\.\.sorted, total\] : sorted;/);
  assert.match(table, /toTsv\(columns, exported, t\)/);
  assert.match(table, /tableRows\(columns, exported, t\)/);
  assert.match(table, /sortRows\(rows, columns, sort\)/);
});
