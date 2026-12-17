// Качество (этап 6, lib/production-quality.ts и rawQualityStatus в lib/quality.ts): проверка формы как на сервере, тело запроса, статусы
// словами ТЗ; блоки подключены в задании и «Качестве»; переводы. node --test src/lib/production-quality.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { checkBody, checkProblem, criteria, formOf, outputCheckStatusLabel, passed } from "./production-quality.ts";
import { rawQualityStatus } from "./quality.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

const check = (patch = {}) => ({
  id: "c1",
  number: "OQC-2026-00001",
  round: 1,
  status: "Pending",
  quantity: 100,
  unit: "кг",
  appearanceOk: null,
  appearanceNote: null,
  weightOk: null,
  weightValue: null,
  weightNote: null,
  qualityOk: null,
  qualityNote: null,
  recipeOk: null,
  recipeNote: null,
  volumeOk: null,
  volumeQty: null,
  volumeNote: null,
  remarks: null,
  checkedByName: null,
  checkedAt: null,
  decidedByName: null,
  decidedAt: null,
  decisionComment: null,
  requestedByName: null,
  requestComment: null,
  createdAt: "2026-12-16T10:00:00Z",
  version: 7,
  documents: [],
  ...patch,
});

test("форма проверки: объём по умолчанию — выход задания; сохранённые значения — с запятой", () => {
  assert.equal(formOf(check()).volumeQty, "100");
  const f = formOf(check({ weightValue: 512.5, volumeQty: 98, remarks: "ок", appearanceOk: true }));
  assert.deepEqual([f.weightValue, f.volumeQty, f.remarks, f.appearanceOk, f.weightOk], ["512,5", "98", "ок", true, null]);
});

test("проверка формы как на сервере: вес > 0, объём ≥ 0, до трёх знаков; одобрить — всё соответствует; доработка и отказ — с комментарием", () => {
  const ok = { ...formOf(check()), appearanceOk: true, weightOk: true, qualityOk: true, recipeOk: true, volumeOk: true, weightValue: "512" };
  assert.equal(checkProblem(ok, "approve", ""), null);
  assert.equal(checkProblem({ ...ok, weightValue: "0" }, null, ""), "weight");
  assert.equal(checkProblem({ ...ok, weightValue: "1,2345" }, null, ""), "weight");
  assert.equal(checkProblem({ ...ok, volumeQty: "-1" }, null, ""), "volume");
  assert.equal(checkProblem({ ...ok, qualityOk: false }, "approve", ""), "unmarked");
  assert.equal(checkProblem({ ...ok, recipeOk: null }, "approve", ""), "unmarked");
  assert.equal(checkProblem(ok, "rework", " "), "comment");
  assert.equal(checkProblem(ok, "reject", ""), "comment");
  assert.equal(checkProblem(ok, "reject", "Пригар"), null);
  assert.equal(checkProblem({ ...ok, weightValue: "" }, null, ""), null);
  assert.equal(passed(ok), 5);
  assert.equal(passed({ ...ok, volumeOk: false }), 4);
  assert.equal(criteria.length, 5);
});

test("тело запроса: числа с запятой и пробелами, пустое — null, решение и версия", () => {
  const body = checkBody({ ...formOf(check()), weightValue: "1 012,5", volumeQty: "", appearanceNote: "  ", remarks: " Трещины " }, "rework", " Подсушить ", 7);
  assert.deepEqual(
    [body.weightValue, body.volumeQty, body.appearanceNote, body.remarks, body.decision, body.comment, body.version],
    [1012.5, null, null, "Трещины", "rework", "Подсушить", 7],
  );
});

test("статусы проверки сырья словами ТЗ: ожидает проверки, проверяется, одобрено, отклонено, отменена", () => {
  assert.equal(rawQualityStatus({ status: "Documents", decision: null }), "Ожидает проверки");
  assert.equal(rawQualityStatus({ status: "Lab", decision: null }), "Проверяется");
  assert.equal(rawQualityStatus({ status: "Decision", decision: null }), "Проверяется");
  assert.equal(rawQualityStatus({ status: "Decided", decision: "Approved" }), "Одобрено");
  assert.equal(rawQualityStatus({ status: "Decided", decision: "Rejected" }), "Отклонено");
  assert.equal(rawQualityStatus({ status: "Cancelled", decision: null }), "Отменена");
});

test("блоки подключены: задание берёт проверку с сервера, «Качество» — очередь готовой продукции; фото — документы output-check", () => {
  const page = read("../app/(app)/production/orders/[id]/page.tsx");
  assert.match(page, /\/api\/production\/orders\/\$\{id\}\/output-check/);
  assert.match(page, /outputCheck=\{outputCheck\}/);
  const view = read("../components/production/OrderDetailView.tsx");
  assert.match(view, /<OutputCheckBlock key=/);
  const quality = read("../app/(app)/production/quality/page.tsx");
  assert.match(quality, /\/api\/production\/output-checks/);
  assert.match(quality, /<OutputQueue /);
  assert.match(read("../components/production/OutputCheckBlock.tsx"), /owner="output-check"/);
  assert.match(read("../components/procurement/ProcKit.tsx"), /"output-check"/);
  assert.match(read("./procurement.ts"), /photo: "Фото"/);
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

test("у каждой надписи проверки готовой продукции есть перевод; тексты сервера — шаблонами, уведомления раньше истории", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("../components/production/OutputCheckBlock.tsx")),
    ...literals(read("../components/quality/OutputQueue.tsx")),
    ...Object.values(outputCheckStatusLabel),
    ...criteria.map((c) => c.label),
    "Карантин",
  ];
  assert.ok(texts.length > 50, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
  const dict = read("../i18n/uz/productionQuality.ts");
  for (const key of [
    "Продукция ждёт проверки качества ({number}): {q} {unit}",
    "Результаты проверки записаны ({number}): соответствует {done} из {total}",
    "Готовая продукция одобрена ({number})",
    "Продукция после доработки отправлена на повторную проверку ({number}, круг {n})",
    "Готовая продукция ждёт проверки: задание {number}",
    "Продукция отклонена: задание {number}",
    "По проверке уже решено: {label}.",
    "Выход ждёт проверки готовой продукции — приходуется после одобрения контролёром качества.",
  ]) {
    assert.ok(dict.includes(`"${key}":`), key);
  }
  assert.ok(dict.indexOf('"Готовая продукция ждёт проверки: задание {number}"') < dict.indexOf('"Продукция ждёт проверки качества ({number}): {q} {unit}"'));
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionQuality,/);
});
