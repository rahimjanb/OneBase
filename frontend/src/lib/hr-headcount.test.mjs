// «Численность по регионам» (lib/hr-headcount.ts): node --test src/lib/hr-headcount.test.mjs.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";
import {
  draftOf,
  filterFrom,
  filterHeadcount,
  headcountPatch,
  isDirty,
  linkoLabel,
  parseCount,
  pmLine,
  shortage,
  sortHeadcount,
  staffedPct,
  surplus,
  totalsOf,
} from "./hr-headcount.ts";
import { canOpen, screenPermissions } from "./navigation.ts";
import { salesTabAllowed } from "./sales/access.ts";

const row = (title, tpPlan, tpFact, svrPlan, svrFact, extra = {}) => ({
  nodeId: title,
  title,
  pmId: "pm1",
  pmTitle: "PM 1",
  pmPerson: "Аваз",
  svrName: svrFact > 0 ? "Мухлиса" : null,
  tpPlan,
  tpFact,
  tpShortage: shortage(tpPlan, tpFact),
  tpVacancies: 0,
  svrPlan,
  svrFact,
  svrShortage: shortage(svrPlan, svrFact),
  linkoAgents: null,
  linkoBranches: [],
  factUpdatedAt: null,
  factUpdatedBy: null,
  canEditFact: true,
  canEditPlan: false,
  ...extra,
});

const rows = [row("Ташкент город", 27, 14, 1, 1, { tpVacancies: 4 }), row("Чирчик", 8, 0, 1, 0, { tpVacancies: 6 }), row("Кибрай", 1, 3, 1, 1), row("Сырдарья", 4, 4, 2, 1)];

test("нехватка = max(0, план − факт), сверх плана — отдельно", () => {
  assert.equal(shortage(27, 14), 13);
  assert.equal(shortage(1, 3), 0);
  assert.equal(surplus(1, 3), 2);
  assert.equal(surplus(27, 14), 0);
  assert.equal(staffedPct(27, 14), 52);
  assert.equal(staffedPct(1, 3), 100);
  assert.equal(staffedPct(0, 0), null);
});

test("итоги: нехватка — сумма нехваток регионов, лишние люди не закрывают чужую нехватку", () => {
  const t = totalsOf(rows);
  assert.deepEqual(t, {
    regions: 4,
    tpPlan: 40,
    tpFact: 21,
    tpShortage: 13 + 8,
    tpVacancies: 10,
    svrPlan: 5,
    svrFact: 3,
    svrShortage: 2,
    regionsWithShortage: 3,
    regionsWithTpShortage: 2,
    regionsWithSvrShortage: 2,
  });
  // План 40 − факт 21 = 19, но нехватка 21: у Кибрая двое сверх плана.
  assert.notEqual(t.tpPlan - t.tpFact, t.tpShortage);
});

test("фильтры и поиск по региону, PM и СВР", () => {
  assert.deepEqual(filterHeadcount(rows, "tp", "").map((r) => r.title), ["Ташкент город", "Чирчик"]);
  assert.deepEqual(filterHeadcount(rows, "svr", "").map((r) => r.title), ["Чирчик", "Сырдарья"]);
  assert.deepEqual(filterHeadcount(rows, "all", "  чир ").map((r) => r.title), ["Чирчик"]);
  assert.deepEqual(filterHeadcount(rows, "all", "мухлиса").map((r) => r.title), ["Ташкент город", "Кибрай", "Сырдарья"]);
  assert.equal(filterHeadcount(rows, "all", "pm 1").length, 4);
  assert.deepEqual(filterHeadcount(rows, "tp", "сыр"), []);
  assert.equal(filterFrom("svr"), "svr");
  assert.equal(filterFrom("x"), "all");
  assert.equal(filterFrom(null), "all");
});

test("сортировка: по нехватке (ТП + СВР) сверху, при равенстве — порядок оргструктуры", () => {
  assert.deepEqual(sortHeadcount(rows, "shortage").map((r) => r.title), ["Ташкент город", "Чирчик", "Сырдарья", "Кибрай"]);
  assert.deepEqual(sortHeadcount(rows, "title").map((r) => r.title), ["Кибрай", "Сырдарья", "Ташкент город", "Чирчик"]);
  assert.equal(sortHeadcount(rows, "tree"), rows);
});

test("ввод: целое от 0 до 999", () => {
  assert.equal(parseCount(" 12 "), 12);
  assert.equal(parseCount("0"), 0);
  assert.equal(parseCount("999"), 999);
  for (const bad of ["", "1000", "-1", "1.5", "abc", "1e2"]) assert.equal(parseCount(bad), null, bad);
});

test("что сохранить: РМ — только изменённый факт, план не уходит; HR — и план", () => {
  const rm = rows[1];
  assert.deepEqual(headcountPatch(rm, { ...draftOf(rm), tpFact: "3" }), { body: { tpFact: 3 }, error: null });
  // РМ не может править план: поле не отправляется, даже если пришло в черновике.
  assert.deepEqual(headcountPatch(rm, { ...draftOf(rm), tpPlan: "50", svrFact: "1" }), { body: { svrFact: 1 }, error: null });
  assert.deepEqual(headcountPatch(rm, draftOf(rm)), { body: null, error: null });
  assert.equal(headcountPatch(rm, { ...draftOf(rm), tpFact: "1000" }).error, "Введите целое число от 0 до 999.");
  assert.equal(headcountPatch(rm, { ...draftOf(rm), tpFact: "" }).body, null);

  const hr = { ...rm, canEditPlan: true };
  assert.deepEqual(headcountPatch(hr, { ...draftOf(hr), tpPlan: "10", svrPlan: "2" }), { body: { tpPlan: 10, svrPlan: 2 }, error: null });

  assert.equal(isDirty(rm, undefined), false);
  assert.equal(isDirty(rm, draftOf(rm)), false);
  assert.equal(isDirty(rm, { ...draftOf(rm), tpFact: "2" }), true);
  assert.equal(isDirty(rm, { ...draftOf(rm), tpPlan: "2" }), false);
  assert.equal(isDirty({ ...rm, canEditFact: false }, { ...draftOf(rm), tpFact: "2" }), false);
});

test("подписи: PM и Linko", () => {
  assert.equal(pmLine(rows[0]), "PM 1 · Аваз");
  assert.equal(pmLine({ pmTitle: "PM 3", pmPerson: null }), "PM 3");
  assert.equal(pmLine({ pmTitle: null, pmPerson: null }), null);
  assert.equal(linkoLabel(1), "Linko: 1 активный ТП");
  assert.equal(linkoLabel(7), "Linko: 7 активных ТП");
  assert.equal(linkoLabel(21), "Linko: 21 активный ТП");
});

test("меню: признак hrHeadcount — кнопка «Численность» у РМ в «Продажах», раздел HR целиком не открывается", () => {
  const rm = { permissions: ["sales.read", "work.tasks"], hrHeadcount: true, departments: ["sales"] };
  const perms = screenPermissions(rm);
  assert.ok(perms.includes("hr.headcount"));
  assert.equal(canOpen("/hr", perms), false);
  assert.equal(screenPermissions({ permissions: ["sales.read"] }).includes("hr.headcount"), false);
  assert.equal(salesTabAllowed("headcount", { level: "Rm", home: "/sales/my" }), true);
  assert.equal(salesTabAllowed("headcount", { level: "Supervisor", home: "/sales/team" }), false);
  assert.equal(salesTabAllowed("headcount", { level: "Agent", home: "/sales/agents/1" }), false);
  assert.equal(salesTabAllowed("headcount", null), true);
});

test("у каждой надписи «Численности по регионам» есть перевод на узбекский", () => {
  const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const page = read("../components/hr/org/Headcount.tsx");
  const lib = read("./hr-headcount.ts");
  const texts = [
    ...[page, read("../app/(app)/hr/org/headcount/page.tsx")].flatMap((src) => [...src.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1])),
    ...[...page.matchAll(/\blabel: "([^"]+)"/g)].map((m) => m[1]),
    ...[...lib.matchAll(/"((?:Linko|Введите)[^"]*)"/g)].map((m) => m[1]),
    // Подзаголовок HR передаётся в HrHeader строкой (переводит HrHeader).
    "План и факт ТП и СВР по всем регионам · нехватка и общий итог",
    "Численность по регионам",
    "план и факт ТП и СВР, нехватка по регионам",
    "план и факт ТП и СВР, нехватка",
    "Численность",
  ];
  assert.ok(texts.length > 50, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});
