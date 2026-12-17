// «Производство → План» (lib/production-plan.ts): недели, точность количества, причина изменения, ссылки; переводы экрана; вкладка и доступ.
// node --test src/lib/production-plan.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { canOpen, screenPermissions } from "./navigation.ts";
import {
  addDays,
  defaultPlanId,
  mismatched,
  planHref,
  reasonNeeded,
  sum,
  unitDigits,
  validQuantity,
  weekdayIndex,
  weekLabel,
  weekStartOf,
} from "./production-plan.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("неделя — с понедельника; подпись недели — год по воскресенью", () => {
  assert.equal(weekStartOf("2026-12-16"), "2026-12-14"); // среда → понедельник
  assert.equal(weekStartOf("2026-12-14"), "2026-12-14");
  assert.equal(weekStartOf("2026-12-20"), "2026-12-14"); // воскресенье — та же неделя
  assert.equal(weekStartOf("2027-01-01"), "2026-12-28");
  assert.equal(weekdayIndex("2026-12-14"), 0);
  assert.equal(weekdayIndex("2026-12-20"), 6);
  assert.equal(addDays("2026-12-28", 7), "2027-01-04");
  assert.equal(weekLabel("2026-12-14"), "14.12 — 20.12.2026");
  assert.equal(weekLabel("2026-12-28"), "28.12 — 03.01.2027");
});

test("количество: штучное — целым, остальное — до 0,001; ноль — только где разрешён", () => {
  assert.equal(unitDigits("шт"), 0);
  assert.equal(unitDigits("кг"), 3);
  assert.ok(validQuantity(7, "шт"));
  assert.ok(!validQuantity(1.5, "шт"));
  assert.ok(validQuantity(1000.5, "кг"));
  assert.ok(validQuantity(33.334, "кг"));
  assert.ok(!validQuantity(0.0001, "кг"));
  assert.ok(!validQuantity(0, "кг"));
  assert.ok(validQuantity(0, "кг", true));
  assert.ok(!validQuantity(-1, "кг", true));
  assert.ok(!validQuantity(null, "кг", true));
  assert.ok(!validQuantity(2_000_000_000, "кг"));
  assert.equal(sum([0.1, 0.2]), 0.3);
  assert.equal(sum([200.1, 200.1, 200.1, 200.1, 200.1]), 1000.5);
});

test("причина: в утверждённом плане — сегодня, прошлое и дни с заданием; в черновике — никогда", () => {
  const today = "2026-12-16";
  assert.ok(reasonNeeded("Approved", "2026-12-16", today, false));
  assert.ok(reasonNeeded("Approved", "2026-12-14", today, false));
  assert.ok(!reasonNeeded("Approved", "2026-12-17", today, false));
  assert.ok(reasonNeeded("Approved", "2026-12-18", today, true));
  assert.ok(!reasonNeeded("Draft", "2026-12-14", today, true));
});

test("ссылки и версия по умолчанию: действующая, иначе черновик; расхождения — строки с gap ≠ 0", () => {
  assert.equal(planHref("2026-12-14"), "/production/plan?week=2026-12-14");
  assert.equal(planHref("2026-12-14", "d1", "p1"), "/production/plan?week=2026-12-14&workshop=d1&plan=p1");
  assert.equal(defaultPlanId({ approvedId: "a", draftId: "d" }), "a");
  assert.equal(defaultPlanId({ approvedId: null, draftId: "d" }), "d");
  assert.equal(defaultPlanId(undefined), null);
  const lines = [{ gap: 0 }, { gap: 99.9 }, { gap: -0.0001 }, { gap: -3 }];
  assert.deepEqual(mismatched(lines).map((l) => l.gap), [99.9, -3]);
});

test("вкладка «План» видна начальнику производства, мастеру цеха без прав производства и всем, кто видит производство", () => {
  const sections = read("../components/shell/sections.ts");
  const line = sections.split("\n").find((l) => l.includes('key: "plan"') && l.includes("/production/plan"));
  assert.ok(line, "вкладки «План» нет");
  assert.match(line, /"production\.plan"/);
  assert.match(line, /"production\.planview"/);
  assert.match(line, /\.\.\.productionViewers/);
  // Мастер без прав производства: признак productionPlan из /api/auth/me → раздел «Производство» открывается.
  const master = { permissions: ["procurement.request"], productionPlan: true };
  assert.ok(screenPermissions(master).includes("production.planview"));
  assert.ok(canOpen("/production", screenPermissions(master)));
  assert.ok(!canOpen("/production", screenPermissions({ permissions: ["procurement.request"] })));
  assert.ok(canOpen("/production", ["production.plan"]));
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

/** Русские строки lib/production-plan.ts (метки статусов, видов предложений, событий, дней недели). Комментарии и названия единиц — не надписи. */
const libTexts = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line) && !line.includes("countedUnits ="))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи «Плана производства» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const plan = "../components/production/plan/";
  const texts = [
    ...["PlanScreen.tsx", "PlanGrid.tsx", "DayDialog.tsx", "PlanDialogs.tsx", "PlanSections.tsx", "plan-kit.tsx"].flatMap((f) => tCalls(read(plan + f))),
    ...tCalls(read("../app/(app)/production/plan/page.tsx")),
    ...tCalls(read("../components/production/OrderDetailView.tsx")),
    ...libTexts(read("./production-plan.ts")),
  ];
  assert.ok(texts.length > 300, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
  const sections = read("../components/shell/sections.ts");
  const tab = sections.split("\n").find((l) => l.includes('key: "plan"') && l.includes("/production/plan"));
  for (const text of [...tab.matchAll(/(?:label|short|description): "([^"]+)"/g)].map((m) => m[1])) assert.ok(keys.has(text), text);
});

test("тексты сервера плана переводятся шаблонами (ошибки, уведомления, история)", () => {
  const dict = read("../i18n/uz/productionPlan.ts");
  for (const key of [
    "На эту неделю у цеха уже есть план {number} — откройте его.",
    "Утверждён план производства на неделю {week}",
    "Утверждён план на неделю {week}, версия {n}: продуктов — {count}",
    "Заменена версией {n}",
    "По сменам «{name}» {date}: {list}",
    "Сегодняшний и прошедшие дни, а также дни с заданием на выпуск меняют только с причиной.",
    "Корректировка этого плана уже начата — продолжите её или отмените черновик.",
  ]) {
    assert.ok(dict.includes(`"${key}":`), key);
  }
});
