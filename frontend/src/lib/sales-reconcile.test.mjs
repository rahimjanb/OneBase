// «Сверка с Linko» (lib/sales-reconcile.ts): node --test src/lib/sales-reconcile.test.mjs.
import assert from "node:assert/strict";
import { test } from "node:test";
import { daysText, quiet, reconcileTable } from "./sales-reconcile.ts";

const labels = {
  region: "Регион", linkoKg: "Linko, кг", sheetKg: "Первичка, кг", matched: "Совпало", diffKg: "Разница, кг", inTransit: "В пути (Linko), кг",
  linkoSum: "Linko, сум", sheetSum: "Первичка, сум", diffSum: "Разница, сум", returns: "Возвраты L / П, кг", yes: "да", no: "нет", total: "Итого",
  product: "Товар", linkoDays: "Дни Linko", sheetDays: "Дни первички", returnMark: "в", detail: (r) => `${r}: товары с расхождением`,
};

const item = { code: "464", name: "YAGODA 4-кг", sheetName: "ЯГОДА 1кг х 4", linkoKg: 60, sheetKg: 9, diffKg: 51, linkoSum: 2085000, sheetSum: 312750,
  diffSum: 1772250, linkoDays: [{ day: 7, return: false }], sheetDays: [{ day: 7, return: false }, { day: 10, return: true }] };
const row = (over) => ({ region: "Шахрисабз", linkoKg: 12872, sheetKg: 12650.58, matched: false, diffKg: 221.42, inTransitKg: 0, linkoSum: 416144210,
  sheetSum: 408138288, diffSum: 8005922, linkoReturnKg: 0, sheetReturnKg: 221.42, transfers: 2, items: [item], ...over });
const view = {
  year: 2026, month: 12, status: "ready", linkoSyncedAt: null, sheetThrough: "2026-12-11", notRegions: [], months: ["2026-12"], kgTolerance: 0.5, sumTolerance: 1000,
  rows: [row(), row({ region: "Денов", linkoKg: 16674.4, sheetKg: 16674.4, matched: true, diffKg: 0, diffSum: 400, sheetReturnKg: 0, items: [] })],
  total: { linkoKg: 29546.4, sheetKg: 29324.98, diffKg: 221.42, inTransitKg: 0, linkoSum: 1, sheetSum: 1, diffSum: 0, linkoReturnKg: 0, sheetReturnKg: 221.42, matched: 1, regions: 2 },
};

test("разница в допуске — «·»: 0,5 кг и 1 000 сум", () => {
  assert.equal(quiet(0.49, 0.5), true);
  assert.equal(quiet(-0.5, 0.5), false);
  assert.equal(quiet(999, 1000), true);
});

test("дни — две цифры, возврат с пометкой, пусто — тире", () => {
  assert.equal(daysText(item.sheetDays, "в"), "07, 10в");
  assert.equal(daysText([], "в"), "—");
});

test("таблица для «Копировать»: точные числа, разница в допуске — пусто, итог «1 / 2», возвраты «L / П»", () => {
  const rows = reconcileTable(view, new Set(), labels);
  assert.equal(rows.length, 4);
  assert.deepEqual(rows[1], ["Шахрисабз", "12872", "12650,58", "нет", "221,42", "", "416144210", "408138288", "8005922", "0 / 221,42"]);
  assert.deepEqual(rows[2].slice(3, 6), ["да", "", ""]);
  assert.equal(rows[2][8], "", "400 сум — в допуске");
  assert.equal(rows[2][9], "", "возвратов нет");
  assert.deepEqual(rows[3].slice(0, 4), ["Итого", "29546,4", "29324,98", "1 / 2"]);
});

test("раскрытый регион добавляет разбор по товарам под сводкой", () => {
  const rows = reconcileTable(view, new Set(["Шахрисабз", "Денов"]), labels);
  assert.deepEqual(rows.slice(4, 7), [[], ["Шахрисабз: товары с расхождением"], ["Товар", "Linko, кг", "Первичка, кг", "Разница, кг", "Linko, сум", "Первичка, сум", "Разница, сум", "Дни Linko", "Дни первички"]]);
  assert.deepEqual(rows[7], ["464 YAGODA 4-кг", "60", "9", "51", "2085000", "312750", "1772250", "07", "07, 10в"]);
  assert.equal(rows.length, 8, "у Денова товаров с расхождением нет — разбора нет");
});
