// Испарение (этап 7, lib/production-evaporation.ts): норматив из выхода выпечки, допуск словами, отклонение со знаком; блок подключён
// в смене, очередь — в «Сменах»; переводы надписей и текстов сервера. node --test src/lib/production-evaporation.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { evaporationNorm, evaporationRange, evaporationStatusLabel, evaporationStatusTone, liveEvaporation, signedPoints } from "./production-evaporation.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("норматив испарения = 100 − выход выпечки; минимум — от максимального выхода, максимум — от минимального", () => {
  assert.deepEqual(evaporationNorm(87.5, 86, 89), { percent: 12.5, min: 11, max: 14 });
  assert.deepEqual(evaporationNorm(90, null, null), { percent: 10, min: null, max: null });
  assert.deepEqual(evaporationNorm(88.33, 88, null), { percent: 11.67, min: null, max: 12 });
  assert.deepEqual(evaporationNorm(100, null, 100), { percent: 0, min: 0, max: null });
});

test("допуск словами с переменными: оба края, только нижний, только верхний, без допуска", () => {
  assert.deepEqual(evaporationRange(11, 14), { text: "допуск {a}–{b} %", vars: { a: "11", b: "14" } });
  assert.deepEqual(evaporationRange(11.5, null), { text: "не меньше {a} %", vars: { a: "11,5" } });
  assert.deepEqual(evaporationRange(null, 14.25), { text: "не больше {a} %", vars: { a: "14,25" } });
  assert.equal(evaporationRange(null, null), null);
});

test("отклонение со знаком: плюс, минус «−», ноль; округление до сотых", () => {
  assert.equal(signedPoints(7.1429), "+7,14");
  assert.equal(signedPoints(-0.45), "−0,45");
  assert.equal(signedPoints(0.001), "0");
  assert.equal(signedPoints(0), "0");
});

const row = (patch = {}) => ({
  id: null, stageNo: 2, stageName: "Выпечка", inputKg: null, outputKg: null, actualKg: null, actualPercent: null, normPercent: 12.5, minPercent: 11, maxPercent: 14,
  deviationPercent: null, outOfRange: false, reason: null, comment: null, responsibleName: "Мастер", status: null, recordedByName: null, recordedAt: null,
  decidedByName: null, decidedAt: null, decisionComment: null, version: 0, ...patch,
});

test("черновик: строки испарения по вводу формы — как на сервере; записанные строки и пустой ввод не считаются", () => {
  const [live] = liveEvaporation([row()], { 2: { inputKg: "1 120", outputKg: "900", reason: " Перегрев печи ", comment: "" } });
  assert.deepEqual([live.inputKg, live.outputKg, live.actualKg, live.actualPercent, live.deviationPercent, live.outOfRange, live.reason, live.comment],
    [1120, 900, 220, 19.64, 7.14, true, "Перегрев печи", null]);
  const [ok] = liveEvaporation([row()], { 2: { inputKg: "1120", outputKg: "985", reason: "", comment: "перевесили" } });
  assert.deepEqual([ok.actualKg, ok.actualPercent, ok.deviationPercent, ok.outOfRange, ok.comment], [135, 12.05, -0.45, false, "перевесили"]);
  const [none] = liveEvaporation([row({ actualPercent: 5 })], { 2: { inputKg: "", outputKg: "900", reason: "", comment: "" } });
  assert.deepEqual([none.actualPercent, none.deviationPercent, none.outOfRange], [null, null, false]);
  const recorded = row({ status: "Pending", actualPercent: 19.64 });
  assert.equal(liveEvaporation([recorded], { 2: { inputKg: "1000", outputKg: "1000", reason: "", comment: "" } })[0], recorded);
  assert.equal(liveEvaporation([row()], {})[0].actualPercent, null);
});

test("статусы: ждёт подтверждения, подтверждено, возвращено на уточнение — у каждого свой цвет", () => {
  assert.deepEqual(Object.keys(evaporationStatusLabel), ["Pending", "Confirmed", "Returned"]);
  assert.deepEqual(Object.keys(evaporationStatusTone), Object.keys(evaporationStatusLabel));
  assert.equal(evaporationStatusLabel.Returned, "Возвращено на уточнение");
});

test("блоки подключены: смена берёт испарение с сервера, ввод выпечки закрыт без права, «Смены» — очередь, техкарта — норматив", () => {
  const page = read("../app/(app)/production/shifts/[id]/page.tsx");
  assert.match(page, /\/api\/production\/shifts\/\$\{id\}\/evaporation/);
  const view = read("../components/production/ShiftView.tsx");
  assert.match(view, /<EvaporationBlock data=\{evaporation\} draft=\{shift\.status === "Draft"\} stages=\{entry\.stages\} \/>/);
  assert.match(view, /bakeLocked = !!evaporation && !evaporation\.can\.enter/);
  assert.match(view, /disabled=\{bakeLocked\}/);
  assert.match(read("../components/production/EvaporationBlock.tsx"), /id="evaporation"/);
  assert.match(read("../components/production/EvaporationBlock.tsx"), /bff\(`production\/evaporations\/\$\{row\.id\}\/\$\{mode\}`/);
  const shifts = read("../app/(app)/production/shifts/page.tsx");
  assert.match(shifts, /"\/api\/production\/evaporations"/);
  assert.match(shifts, /<EvaporationQueue data=\{evaporation\}/);
  assert.match(read("../components/production/RecipeChain.tsx"), /evaporationNorm\(/);
  assert.match(read("../components/production/RecipeStageEditor.tsx"), /Испарение по норме: \{p\} %/);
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

test("у каждой надписи испарения есть перевод; тексты сервера — шаблонами: «после подтверждения» и с допуском раньше общих", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("../components/production/EvaporationBlock.tsx")),
    ...literals(read("../components/production/shifts/EvaporationQueue.tsx")),
    ...Object.values(evaporationStatusLabel),
    "допуск {a}–{b} %",
    "не меньше {a} %",
    "не больше {a} %",
    "Испарение {p} % ({kg} кг) — норма {n} %{range}, отклонение {d} п.п. · выход {y} %",
    "Комментарий к выпечке",
    "Массу до и после выпечки вносят оператор, начальник производства или мастер смены с правом «Производство: ввод испарения».",
    "Испарение по норме: {p} %",
    "считается как 100 % минус выход выпечки",
  ];
  assert.ok(texts.length > 30, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
  const dict = read("../i18n/uz/productionEvaporation.ts");
  const at = (key) => {
    const i = dict.indexOf(`"${key}":`);
    assert.ok(i >= 0, key);
    return i;
  };
  assert.ok(at("Испарение на этапе «{stage}» изменилось после подтверждения — нужно подтвердить снова: {what}") < at("Испарение на этапе «{stage}»: {what}"));
  assert.ok(at("Испарение на этапе «{stage}» подтверждено: {what}") < at("Испарение на этапе «{stage}»: {what}"));
  assert.ok(at("{p} % ({kg} кг) при норме {n} % ({range}), отклонение {d} п.п. — вне допуска") < at("{p} % ({kg} кг) при норме {n} % ({range}), отклонение {d} п.п."));
  assert.ok(at("{p} % ({kg} кг) при норме {n} % ({range}), отклонение {d} п.п.") < at("{p} % ({kg} кг) при норме {n} %, отклонение {d} п.п."));
  for (const key of [
    "Испарение вне нормы: смена {number}",
    "Испарение ждёт подтверждения: смена {number}",
    "Испарение возвращено на уточнение: смена {number}",
    "«{stage}»: {p} % при норме {n} %",
    "Ввод испарения мастером",
    "Подтверждение испарения",
  ]) {
    at(key);
  }
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionEvaporation,/);
});
