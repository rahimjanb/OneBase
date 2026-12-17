// «Снабжение → Потребности» (этап 4, lib/production-needs.ts): фильтры и счётчики, выбор строк для заявки (только то, что можно заявить),
// ссылки, вкладка и доступ, статус снабжения в плане, переводы экрана и текстов сервера. node --test src/lib/production-needs.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { canOpen } from "./navigation.ts";
import { daysUntil, deliveryHref, filterCounts, filterNeeds, needsHref, parseFilter, requestSelection, requestable } from "./production-needs.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

const row = (over) => ({
  id: "r1",
  itemId: "i1",
  sku: "PL-MUKA",
  name: "Мука высший сорт",
  unit: "кг",
  isActive: true,
  planned: 420,
  issued: 0,
  remaining: 420,
  available: 100,
  reserved: 0,
  onSite: 0,
  inTransit: 0,
  ordered: 0,
  inRequests: 0,
  shortage: 320,
  uncovered: 320,
  toRequest: 320,
  days: [],
  workshops: "Цех кексов",
  neededBy: "2026-12-22",
  expectedDate: null,
  late: false,
  status: "PurchaseRequired",
  priority: "High",
  statusChangedAt: "2026-12-16T10:00:00Z",
  requests: [],
  deliveries: [],
  ...over,
});

const rows = [
  row({ id: "a" }),
  row({ id: "b", name: "Сахар", sku: "PL-SAHAR", status: "Ordered", priority: "Normal", uncovered: 0, toRequest: 0, workshops: "Цех тортов" }),
  row({ id: "c", name: "Масло", sku: "PL-MASLO", status: "Ready", priority: "None", uncovered: 0, toRequest: 0 }),
  row({ id: "d", name: "Какао", sku: "PL-KAKAO", status: "PurchaseRequired", priority: "Critical", uncovered: 50, inRequests: 50, toRequest: 0 }),
  row({ id: "e", name: "Ваниль", sku: "PL-VAN", isActive: false, status: "Ready", priority: "None", toRequest: 5 }),
];

test("фильтр по статусу, срочным и поиску (по названию, артикулу, цеху); снятые потребности не считаются", () => {
  assert.deepEqual(filterNeeds(rows, "PurchaseRequired", "").map((r) => r.id), ["a", "d"]);
  assert.deepEqual(filterNeeds(rows, "urgent", "").map((r) => r.id), ["a", "d"]);
  assert.deepEqual(filterNeeds(rows, "all", "тортов").map((r) => r.id), ["b"]);
  assert.deepEqual(filterNeeds(rows, "all", "pl-masl").map((r) => r.id), ["c"]);
  const counts = filterCounts(rows);
  assert.deepEqual([counts.all, counts.urgent, counts.PurchaseRequired, counts.Ordered, counts.Ready], [4, 2, 2, 1, 1]);
});

test("заявка — только по строкам, где непокрытое больше заявленного; снятые и лишние не попадают", () => {
  assert.deepEqual(requestable(rows).map((r) => r.id), ["a"]);
  assert.deepEqual(requestSelection(rows, new Set(["a", "b", "d", "e"])), ["a"]);
  assert.deepEqual(requestSelection(rows, new Set()), []);
});

test("ссылки: неделя и фильтр, поставка — тендер или покупка; дни до потребности; фильтр из адреса", () => {
  assert.equal(needsHref("2026-12-14"), "/procurement/needs?week=2026-12-14");
  assert.equal(needsHref("2026-12-14", "urgent"), "/procurement/needs?week=2026-12-14&filter=urgent");
  assert.equal(needsHref("2026-12-14", "all"), "/procurement/needs?week=2026-12-14");
  assert.equal(deliveryHref({ kind: "tender", id: "t1" }), "/procurement/tenders/t1");
  assert.equal(deliveryHref({ kind: "order", id: "o1" }), "/procurement/orders/o1");
  assert.equal(daysUntil("2026-12-18", "2026-12-16"), 2);
  assert.equal(daysUntil("2026-12-15", "2026-12-16"), -1);
  assert.equal(parseFilter("Ordered"), "Ordered");
  assert.equal(parseFilter("hack"), "all");
  assert.equal(parseFilter(undefined), "all");
});

test("вкладка «Потребности» — в «Снабжении» у снабжения и кладовщика; страница проверяет вход и берёт данные с сервера", () => {
  const sections = read("../components/shell/sections.ts");
  const start = sections.indexOf('key: "needs"');
  const block = sections.slice(start, sections.indexOf("}", start));
  assert.match(block, /href: "\/procurement\/needs"/);
  assert.match(block, /"procurement\.read", "procurement\.manage", "procurement\.warehouse"/);
  assert.ok(sections.indexOf('key: "needs"') > sections.indexOf("export const procurementTabs"));
  assert.ok(canOpen("/procurement", ["procurement.warehouse"]));
  const page = read("../app/(app)/procurement/needs/page.tsx");
  assert.match(page, /requireRequests\(\)/);
  assert.match(page, /\/api\/production\/needs/);
  // В карточке плана — статус снабжения у утверждённого плана.
  const plan = read("../components/production/plan/PlanSections.tsx");
  assert.match(plan, /plan\.status === "Approved" && <th[^>]*>\{t\("Снабжение"\)\}/);
});

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

const tCalls = (source) => [...source.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);
const libTexts = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи «Потребностей» есть перевод; тексты сервера — шаблонами", () => {
  const keys = uzKeys();
  const texts = [
    ...tCalls(read("../components/production/needs/NeedsBoard.tsx")),
    ...tCalls(read("../app/(app)/procurement/needs/page.tsx")),
    ...tCalls(read("../components/production/plan/PlanSections.tsx")),
    ...libTexts(read("./production-needs.ts")),
  ];
  assert.ok(texts.length > 60, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
  const dict = read("../i18n/uz/productionNeeds.ts");
  for (const key of [
    "Потребность по плану: {qty} {unit}, осталось обеспечить {left} — {label}",
    "Статус сырья: {from} → {to}",
    "Создана заявка на закупку {number}: {qty} {unit}",
    "Нужна закупка сырья под план: неделя {week}",
    "Сырьё поступило и готово к производству: неделя {week}",
    "Новая заявка не нужна: всё недостающее уже заказано, в пути или есть в заявках на закупку.",
  ]) {
    assert.ok(dict.includes(`"${key}":`), key);
  }
  // Подстановка {status} — «числовая» в словаре (только с цифрами): в шаблонах потребностей её нет.
  assert.doesNotMatch(dict, /\{status\}/);
  assert.match(read("../i18n/uz/index.ts"), /\.\.\.productionNeeds,/);
});
