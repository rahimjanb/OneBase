// «Выполнение плана» (lib/sales/plan-execution.ts): node --test src/lib/sales-plan-execution.test.mjs.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";
import { DEFAULT_SORT, agentOptions, exportRows, nextPlanSort, selectPlan, signed, sortPlanRows } from "./sales/plan-execution.ts";

const row = (plan, fact, lag, share) => ({
  plan,
  dailyPlan: plan == null ? null : plan / 26,
  planToDate: plan == null ? null : fact - lag,
  fact,
  factShare: plan == null ? null : fact / plan,
  lag: plan == null ? null : lag,
  lagShare: plan == null ? null : lag / plan,
  requiredDaily: null,
  forecast: share,
  forecastAmount: null,
  level: null,
});

const agent = (agentId, name, r, home = true) => ({ agentId, name, job: "Агент", isVacancy: false, home, row: r });

const view = {
  total: row(1000, 640, -60, 0.91),
  regions: [
    { id: "r1", name: "Самарканд", supervisor: null, direction: null, planFrom: "region", row: row(600, 380, -40, 0.9), agentsPlan: 560, other: 30,
      agents: [agent(1, "Азиз", row(300, 150, -60, 0.7)), agent(2, "Бобур", row(260, 200, 30, 1.2)), agent(3, "Вали", row(null, 0, 0, null))] },
    { id: "r2", name: "Бухоро", supervisor: null, direction: null, planFrom: "region", row: row(400, 260, -20, 0.93), agentsPlan: 400, other: 0,
      agents: [agent(4, "Гулом", row(400, 240, -20, 0.92)), agent(1, "Азиз", row(null, 20, 0, null), false)] },
  ],
};

test("сортировка: по умолчанию сильнее отстающие сверху, без плана — в конце", () => {
  const agents = view.regions[0].agents;
  assert.deepEqual(sortPlanRows(agents, (a) => a.row, (a) => a.name, DEFAULT_SORT).map((a) => a.name), ["Азиз", "Бобур", "Вали"]);
  assert.deepEqual(sortPlanRows(agents, (a) => a.row, (a) => a.name, { key: "lag", dir: "desc" }).map((a) => a.name), ["Бобур", "Азиз", "Вали"]);
  assert.deepEqual(sortPlanRows(agents, (a) => a.row, (a) => a.name, { key: "fact", dir: "desc" }).map((a) => a.name), ["Бобур", "Азиз", "Вали"]);
  assert.deepEqual(sortPlanRows(agents, (a) => a.row, (a) => a.name, { key: "exec", dir: "asc" }).map((a) => a.name), ["Азиз", "Бобур", "Вали"]);
  assert.deepEqual(sortPlanRows(view.regions, (r) => r.row, (r) => r.name, { key: "name", dir: "asc" }).map((r) => r.name), ["Бухоро", "Самарканд"]);
});

test("смена сортировки: тот же ключ — обратное направление, другой — своё по умолчанию", () => {
  assert.deepEqual(nextPlanSort(DEFAULT_SORT, "lag"), { key: "lag", dir: "desc" });
  assert.deepEqual(nextPlanSort(DEFAULT_SORT, "fact"), { key: "fact", dir: "desc" });
  assert.deepEqual(nextPlanSort({ key: "fact", dir: "desc" }, "exec"), { key: "exec", dir: "asc" });
});

test("фильтр: регион — только он и его ТП, плитки по нему; ТП — его строка в своём регионе", () => {
  const all = selectPlan(view, null, null);
  assert.equal(all.level, "all");
  assert.equal(all.kpi, view.total);
  assert.equal(all.regions.length, 2);

  const region = selectPlan(view, "r2", null);
  assert.deepEqual(region.regions.map((r) => r.id), ["r2"]);
  assert.equal(region.kpi, view.regions[1].row);

  // Азиз продавал и в Бухоро, но его регион — Самарканд: там его план.
  const aziz = selectPlan(view, null, 1);
  assert.equal(aziz.level, "agent");
  assert.deepEqual(aziz.regions.map((r) => r.id), ["r1"]);
  assert.deepEqual(aziz.regions[0].agents.map((a) => a.agentId), [1]);
  assert.equal(aziz.kpi.plan, 300);

  // Выбран регион, где ТП только продавал: его строка в этом регионе.
  const guest = selectPlan(view, "r2", 1);
  assert.equal(guest.regions[0].id, "r2");
  assert.equal(guest.kpi.plan, null);

  // Неизвестные регион и ТП — как без фильтра.
  assert.equal(selectPlan(view, "zz", 99).level, "all");
});

test("список ТП: выбранного региона или всех, ТП в двух регионах — один раз, по своему региону", () => {
  assert.deepEqual(agentOptions(view, "r2").map((a) => a.name), ["Азиз", "Гулом"]);
  const all = agentOptions(view, null);
  assert.deepEqual(all.map((a) => a.name), ["Азиз", "Бобур", "Вали", "Гулом"]);
  assert.equal(all.find((a) => a.id === 1).region, "Самарканд");
});

test("знак: минус — отставание, плюс — опережение", () => {
  const f = (v) => String(v);
  assert.equal(signed(-350, f), "−350");
  assert.equal(signed(1200, f), "+1200");
  assert.equal(signed(0, f), "0");
  assert.equal(signed(null, f), "—");
});

test("выгрузка: регион, его ТП с отступом, «Прочие продажи», итог; доли — в процентах", () => {
  const rows = exportRows(view.regions.slice(0, 1), view.total, { header: ["h"], total: "Итого", other: "Прочие продажи" });
  assert.deepEqual(rows.map((r) => r[0]), ["h", "Самарканд", "  Азиз", "  Бобур", "  Вали", "  Прочие продажи", "Итого"]);
  assert.equal(rows[1][2], 600);
  assert.equal(rows[2][6], 50); // 150 ÷ 300
  assert.equal(rows[5][5], 30);
});

test("у каждой надписи «Выполнения плана» есть перевод на узбекский", () => {
  const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const page = read("../components/sales/plan-execution.tsx");
  const texts = [
    // t("…") и подписи колонок / сортировок, которые переводятся через t(c.label), t(c.hint).
    ...[page, read("../app/(app)/sales/plan-execution/page.tsx")].flatMap((src) => [...src.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1])),
    ...[...page.matchAll(/\b(?:label|hint): "([^"]+)"/g)].map((m) => m[1]),
    ...["отставание по регионам и ТП", "«Выполнение плана»: зелёный от", "«Выполнение плана»: красный ниже"],
  ];
  assert.ok(texts.length > 70, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});
