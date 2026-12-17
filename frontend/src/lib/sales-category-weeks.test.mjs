// «Продажи → Ассортимент → Неделя к неделе по категориям» (lib/sales/category-weeks.ts, components/sales/CategoryWeeks.tsx): изменение к
// прошлой неделе, подписи дат, показатели совпадают с ответом сервера, блок подключён к «Ассортименту», у надписей есть узбекский перевод.
// node --test src/lib/sales-category-weeks.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { translate } from "../i18n/core.ts";
import { WEEK_METRICS, weekChange, weekRange } from "./sales/category-weeks.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("изменение к прошлой неделе и даты недели", () => {
  assert.equal(weekChange(120, 100), 0.2);
  assert.equal(weekChange(75, 100), -0.25);
  assert.equal(weekChange(5, 0), null); // на прошлой неделе не было — не с чем сравнить
  assert.equal(weekChange(5, -3), null); // возвраты больше продаж
  assert.equal(weekRange("2026-12-08", "2026-12-14"), "08.12–14.12");
  assert.equal(weekRange("2026-12-15", "2026-12-15"), "15.12");
});

test("показатели таблицы — поля ответа сервера (WeekTotals), точка API и блок на «Ассортименте»", () => {
  const server = read("../../../backend/src/OneBase.Application/Sales/Metrics/SalesAnalytics.CategoryWeeks.cs");
  const fields = server.match(/public sealed record WeekTotals\(([^)]*)\)/)[1].split(",").map((f) => f.trim().split(" ")[1]);
  assert.deepEqual(WEEK_METRICS.map((m) => m.key).sort(), fields.map((f) => f[0].toLowerCase() + f.slice(1)).sort());
  assert.match(read("../../../backend/src/OneBase.Api/Controllers/SalesController.cs"), /\[HttpGet\("category-weeks"\)\]/);
  assert.match(read("../components/sales/CategoryWeeks.tsx"), /bff<CategoryWeeksView>\(`sales\/category-weeks\?\$\{queryWith\(query, \{ week \}\)\}`\)/);
  assert.match(read("../app/(app)/sales/assortment/page.tsx"), /<CategoryWeeks key=\{q\} query=\{queryWith\(q, \{ direction: param\(sp, "direction"\), region: param\(sp, "region"\) \}\)\} \/>/);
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

test("у каждой надписи таблицы недель есть узбекский перевод (и у итоговой строки сервера)", () => {
  const keys = uzKeys();
  const texts = [...literals(read("../components/sales/CategoryWeeks.tsx")), ...literals(read("./sales/category-weeks.ts")), "Все категории"];
  assert.ok(texts.length >= 15, `надписей найдено мало: ${texts.length}`);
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

test("подписи переводятся собранным словарём, другие разделы их не перекрывают", async () => {
  const dict = await uzDict();
  assert.equal(translate(dict, "Неделя к неделе по категориям"), "Toifalar bo'yicha hafta va hafta");
  assert.equal(translate(dict, "Прошлая"), "O'tgan");
  assert.equal(translate(dict, "Все категории"), "Barcha toifalar");
  assert.equal(translate(dict, "АКБ"), "AKB");
  assert.equal(translate(dict, "Объём, кг"), "Hajm, kg");
});
