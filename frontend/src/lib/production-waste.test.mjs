// Отходы по цехам (этап 8, lib/production-waste.ts): выпуск в единице категории, допустимое по нормативу, превышение — как на сервере
// (ProductionWasteRulesTests); ввод формы смены и тело сохранения; блок подключён в смене, страница «Отходы» — в разделе; переводы.
// node --test src/lib/production-waste.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { liveWaste, outputIn, wasteAllowed, wasteBasisLabel, wasteBody, wasteEntryOf, wasteKg, wasteNormText } from "./production-waste.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("выпуск переводится в единицу категории: та же единица, масса через кг, штуки через массу штуки; иначе — не сравнить", () => {
  assert.equal(outputIn("кг", 950, "кг", null), 950);
  assert.equal(outputIn("кг", 800, "шт", 0.5), 400);
  assert.equal(outputIn("кг", 800, "шт", null), null);
  assert.equal(outputIn("г", 950, "кг", null), 950_000);
  assert.equal(outputIn("л", 950, "кг", null), null);
  assert.equal(outputIn("шт", 800, "шт", null), 800);
  assert.equal(outputIn("кг", null, "кг", null), null);
  assert.equal(outputIn(" КГ ", 2, "т", null), 2000);
});

test("допустимое: процент — от выпуска с округлением до тысячных, на смену — сам норматив; масса в кг только для г/кг/т", () => {
  assert.equal(wasteAllowed("Percent", 1.5, "кг", 950, "кг", null), 14.25);
  assert.equal(wasteAllowed("PerShift", 10, "шт", null, "кг", null), 10);
  assert.equal(wasteAllowed("Percent", 2, "л", 950, "кг", null), null);
  assert.equal(wasteAllowed("Percent", 1.5, "кг", 333.333, "кг", null), 5);
  assert.deepEqual([wasteKg(1500, "г"), wasteKg(3, "шт"), wasteKg(2, "т"), wasteKg(4, "кг")], [1.5, null, 2000, 4]);
});

test("норматив словами с переменными — как на сервере: «1,5 % от годного выпуска», «10 шт на смену»", () => {
  assert.deepEqual(wasteNormText("Percent", 1.5, "кг"), { text: "{n} % от годного выпуска", vars: { n: "1,5" } });
  assert.deepEqual(wasteNormText("PerShift", 10, "шт"), { text: "{n} {unit} на смену", vars: { n: "10", unit: "шт" } });
  assert.deepEqual(Object.keys(wasteBasisLabel), ["Percent", "PerShift"]);
});

const view = {
  outputUnit: "кг",
  pieceKg: null,
  rows: [
    { categoryId: "a", name: "Обрезь", unit: "кг", basis: "Percent", norm: 1.5, responsibleName: "Мастер", isActive: true, quantity: null, allowedQty: null, exceeded: false, reason: null },
    { categoryId: "b", name: "Упаковка", unit: "шт", basis: "PerShift", norm: 10, responsibleName: null, isActive: true, quantity: 4, allowedQty: 10, exceeded: false, reason: "плёнка" },
  ],
};

test("ввод из смены: количество с запятой и причина; пустое количество — пустая строка", () => {
  assert.deepEqual(wasteEntryOf({ ...view, rows: [{ ...view.rows[0], quantity: 14.25 }, view.rows[1]] }), {
    a: { qty: "14,25", reason: "" },
    b: { qty: "4", reason: "плёнка" },
  });
  assert.deepEqual(wasteEntryOf(null), {});
});

test("черновик: допустимое по текущему выпуску, превышение строго больше нормы; закрытая смена — сохранённое допустимое", () => {
  const entry = { a: { qty: "20", reason: " Новая форма " }, b: { qty: "10", reason: "" } };
  const [a, b] = liveWaste(view, entry, 950, true);
  assert.deepEqual([a.quantity, a.allowedQty, a.exceeded, a.reason], [20, 14.25, true, "Новая форма"]);
  assert.deepEqual([b.quantity, b.allowedQty, b.exceeded, b.reason], [10, 10, false, null]);
  const [noOutput] = liveWaste(view, entry, null, true);
  assert.deepEqual([noOutput.allowedQty, noOutput.exceeded], [null, false]);
  const closed = { ...view, rows: [{ ...view.rows[0], allowedQty: 30 }] };
  const [kept] = liveWaste(closed, entry, 950, false);
  assert.deepEqual([kept.allowedQty, kept.exceeded], [30, false]);
  const [empty] = liveWaste(view, { a: { qty: "  ", reason: "" } }, 950, true);
  assert.deepEqual([empty.quantity, empty.exceeded], [null, false]);
});

test("тело сохранения: строка на каждую категорию; пустой ввод — null, число с запятой и пробелом", () => {
  assert.deepEqual(wasteBody(view, { a: { qty: "1 020,5", reason: "  " } }), [
    { categoryId: "a", quantity: 1020.5, reason: null },
    { categoryId: "b", quantity: null, reason: null },
  ]);
});

test("подключено: блок «Отходы» в смене вместо общего поля, страница «Отходы» с журналом, вкладка в разделе, история частями", () => {
  const shift = read("../components/production/ShiftView.tsx");
  assert.match(shift, /<ShiftWasteBlock view=\{shift\.waste\} entry=\{entry\.wastes \?\? \{\}\} goodOutput=\{num\(entry\.goodOutput\)\}/);
  assert.match(shift, /wastes: wasteBody\(d\.waste, e\.wastes \?\? \{\}\)/);
  assert.match(read("../components/production/ShiftWasteBlock.tsx"), /id="waste"/);
  assert.match(read("../app/(app)/production/waste/page.tsx"), /apiTry<WasteDirectory>\(`\/api\/production\/waste/);
  const page = read("../components/production/waste/WasteView.tsx");
  // История нормативов — в общем блоке WasteNorms (страница «Отходы» и «Настройки производства»).
  assert.match(read("../components/production/waste/WasteNorms.tsx"), /tParts\(t, e\.text, "; "\)/);
  assert.match(page, /\/production\/shifts\/\$\{[^}]+\}#waste/);
  const sections = read("../components/shell/sections.ts");
  assert.match(sections, /key: "waste", label: "Отходы", href: "\/production\/waste"/);
  assert.match(sections, /key: "waste"[^\n]*"production\.planview", "production\.waste\.norms"/);
  assert.match(read("./navigation.ts"), /"\/production": \[[^\]]*"production\.waste\.norms"\]/);
  assert.match(read("../components/shell/RouteSkeleton.tsx"), /"\/production\/waste": "Отходы"/);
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

test("у каждой надписи отходов есть перевод; длинные тексты сервера стоят раньше коротких шаблонов норматива", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("../components/production/ShiftWasteBlock.tsx")),
    ...literals(read("../components/production/waste/WasteView.tsx")),
    ...literals(read("../components/production/waste/WasteNorms.tsx")),
    ...literals(read("../app/(app)/production/waste/page.tsx")),
    ...Object.values(wasteBasisLabel),
    "{n} % от годного выпуска",
    "{n} {unit} на смену",
  ].filter((x) => !/^(кг|г|т|л|шт|м)$/.test(x));
  assert.ok(texts.length > 30, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
  const dict = read("../i18n/uz/productionWaste.ts");
  const at = (key) => {
    const i = dict.indexOf(`"${key}":`);
    assert.ok(i >= 0, key);
    return i;
  };
  for (const long of [
    "Категория отходов «{name}»: норматив {norm}, ответственный {person}",
    "Категория отходов «{name}»: норматив {norm}",
    "Категория отходов «{name}» изменена: {change}",
    "Отходы выше нормы: «{name}» {q} {u1} при норме {a} {u2} ({norm})",
    "Отходы выше нормы: смена {number}",
  ]) {
    assert.ok(at(long) < at("{n} {unit} на смену"), long);
    assert.ok(at(long) < at("{unit} на смену"), long);
  }
  assert.ok(at("{n} шт на смену") < at("{n} {unit} на смену"));
  assert.ok(at("{n} {unit} на смену") < at("{unit} на смену"));
  for (const key of [
    "Отходы: внесите «{name}», {unit} (0 — если не было).",
    "Отходы: «{name}» выше нормы — объясните превышение.",
    "Отходы «{name}»: количество не меньше нуля, с точностью до трёх знаков после запятой.",
    "Нормативы отходов",
  ]) {
    at(key);
  }
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionWaste,/);
});
