// Альтернативное сырьё (этап 5, lib/production-alternatives.ts): коэффициент и количество альтернативы как на сервере, единицы, проверка
// форм, порядок замен; страницы берут блоки с сервера; переводы экрана и текстов сервера. node --test src/lib/production-alternatives.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import {
  altQty,
  alternativeProblem,
  alternativeUnits,
  proposalProblem,
  sortSubstitutions,
  substitutionStatusLabel,
  warehouseFactor,
} from "./production-alternatives.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("коэффициент в единицах склада и количество альтернативы — как на сервере (штучное — вверх до целого)", () => {
  assert.equal(warehouseFactor(1100, 0.001), 1.1);
  assert.equal(warehouseFactor(0.5, 200), 100);
  assert.equal(altQty(20, 1.1, "кг"), 22);
  assert.equal(altQty(11, 0.666666, "кг"), 7.333);
  assert.equal(altQty(2.1, 1, "шт"), 3);
  assert.equal(altQty(3, 1, "шт"), 3); // целое не округляется вверх лишний раз
});

test("единицы альтернативы: единица склада, единицы закупки, массы — только если склад в массе", () => {
  assert.deepEqual(alternativeUnits("кг", [{ unitCode: "бочка", factor: 200 }]), [
    { code: "кг", factor: 1 },
    { code: "бочка", factor: 200 },
    { code: "г", factor: 0.001 },
    { code: "т", factor: 1000 },
  ]);
  assert.deepEqual(alternativeUnits("шт", [{ unitCode: "коробка", factor: 24 }]).map((u) => u.code), ["шт", "коробка"]);
  assert.deepEqual(alternativeUnits("г").map((u) => [u.code, u.factor]), [["г", 1], ["кг", 1000], ["т", 1000000]]);
});

test("проверка предложения замены: число, больше нуля, до трёх знаков, не больше допустимого, альтернативы хватает", () => {
  const option = { allowedMain: 20, altFree: 25, factor: 1.1, altUnit: "кг" };
  assert.equal(proposalProblem(null, option), "number");
  assert.equal(proposalProblem(0, option), "positive");
  assert.equal(proposalProblem(1.2345, option), "digits");
  assert.equal(proposalProblem(20.5, option), "allowed");
  assert.equal(proposalProblem(20, { ...option, altFree: 21 }), "free");
  assert.equal(proposalProblem(20, option), null);
});

test("проверка формы альтернативы: основное, альтернатива, разные, коэффициент, доля, лимит", () => {
  const form = { mainItemId: "a", altItemId: "b", factor: 1.1, maxPercent: 50, maxQty: null, maxQtyText: "" };
  assert.equal(alternativeProblem(form), null);
  assert.equal(alternativeProblem({ ...form, mainItemId: "" }), "main");
  assert.equal(alternativeProblem({ ...form, altItemId: "" }), "alt");
  assert.equal(alternativeProblem({ ...form, altItemId: "a" }), "same");
  assert.equal(alternativeProblem({ ...form, factor: 0 }), "factor");
  assert.equal(alternativeProblem({ ...form, factor: 1.1234567 }), "factor");
  assert.equal(alternativeProblem({ ...form, maxPercent: 101 }), "percent");
  assert.equal(alternativeProblem({ ...form, maxQtyText: "абв", maxQty: null }), "maxQty");
  assert.equal(alternativeProblem({ ...form, maxQtyText: "30", maxQty: 30 }), null);
});

test("замены: ждущие решения — сверху, затем новые", () => {
  const s = (id, status, createdAt) => ({ id, status, createdAt });
  const sorted = sortSubstitutions([s("a", "Approved", "2026-12-16T10:00:00Z"), s("b", "Pending", "2026-12-15T10:00:00Z"), s("c", "Rejected", "2026-12-16T12:00:00Z")]);
  assert.deepEqual(sorted.map((x) => x.id), ["b", "c", "a"]);
});

test("страницы карты и задания берут блоки с сервера; блоки подключены в карточках", () => {
  assert.match(read("../app/(app)/production/recipes/[id]/page.tsx"), /\/api\/production\/recipes\/\$\{id\}\/alternatives/);
  assert.match(read("../app/(app)/production/orders/[id]/page.tsx"), /\/api\/production\/orders\/\$\{id\}\/substitutions/);
  assert.match(read("../components/production/RecipeDetailView.tsx"), /<RecipeAlternatives /);
  assert.match(read("../components/production/OrderDetailView.tsx"), /<OrderSubstitutions /);
  // Замена без подтверждения не делается: кнопка блока задания — только «Отправить на подтверждение».
  assert.match(read("../components/production/OrderSubstitutions.tsx"), /Отправить на подтверждение/);
});

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

// Все кириллические строки (кроме комментариев): в компонентах они либо в t(), либо в словаре ошибок формы, который идёт через t().
const literals = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи альтернатив и замен есть перевод; тексты сервера — шаблонами", () => {
  const keys = uzKeys();
  const texts = [
    ...literals(read("../components/production/RecipeAlternatives.tsx")),
    ...literals(read("../components/production/OrderSubstitutions.tsx")),
    ...Object.values(substitutionStatusLabel),
  ];
  assert.ok(texts.length > 60, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => !keys.has(x)))], []);
  const dict = read("../i18n/uz/productionAlternatives.ts");
  for (const key of [
    "Добавлена альтернатива: {main} → {alt}",
    "Альтернатива изменена: {main} → {alt}",
    "коэффициент: {from} → {to}",
    "Предложена замена сырья: {what}",
    "Замена сырья подтверждена: {what}; потребность «{name}» — {q}",
    "Нужно подтвердить замену сырья: задание {number}",
    "Есть альтернативы по карте: не хватает сырья под задание {number}",
    "По замене уже решено: {state}.",
  ]) {
    assert.ok(dict.includes(`"${key}":`), key);
  }
  // Уведомление «отклонена: задание …» — раньше шаблона истории «отклонена: {what}», иначе его перевёл бы шаблон истории.
  assert.ok(dict.indexOf('"Замена сырья отклонена: задание {number}"') < dict.indexOf('"Замена сырья отклонена: {what}"'));
  assert.doesNotMatch(dict, /\{status\}/);
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionAlternatives,/);
});

test("слова людей (причина, комментарий решения, комментарий в истории задания) не переводятся шаблонами; мастеру — задание без ссылки на карту", () => {
  const subs = read("../components/production/OrderSubstitutions.tsx");
  assert.doesNotMatch(subs, /\$\{t\(s\.decisionComment\)\}/);
  assert.doesNotMatch(subs, /t\(s\.reason\)/);
  assert.match(subs, /serverNotes\.has\(s\.decisionComment\) \? t\(s\.decisionComment\) : s\.decisionComment/);
  const order = read("../components/production/OrderDetailView.tsx");
  assert.match(order, /e\.action === "released" \? t\(e\.comment\) : e\.comment/);
  assert.match(order, /recipes \? \(/);
  const page = read("../app/(app)/production/orders/[id]/page.tsx");
  assert.match(page, /requireOrder\(path\)/);
  assert.match(page, /recipes=\{nav\.sees\}/);
  const uz = read("../i18n/uz/productionAlternatives.ts");
  for (const key of ["Задание закрыто до решения по замене", "Задание отменено до решения по замене", "Выход задания {number}"]) assert.ok(uz.includes(`"${key}"`), key);
  assert.match(order, /serverDocNote\.test\(d\.comment\) \? t\(d\.comment\) : d\.comment/);
});
