// «Все РМ» (lib/sales/rms.ts): node --test src/lib/sales-rms.test.mjs.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";
import { agentProgress, agentStatus, agentsMatching, filterTeam, matchesRm, sortRms, statusLabel, teamCounts, workOf } from "./sales/rms.ts";
import { salesPathAllowed, salesTabAllowed } from "./sales/access.ts";

const unit = (u) => ({ factKg: 0, planKg: 100, execution: null, forecastExecution: null, executionToDate: null, deviationKg: null, ...u });
const team = (t = {}) => ({ agents: 0, onTrack: 0, behind: 0, lagging: 0, noPlan: 0, vacancies: 0, supervisors: 0, critical: 0, risk: 0, ...t });
const agent = (agentId, name, a = {}) => ({
  agentId,
  name,
  regionId: "r1",
  isVacancy: false,
  planKg: 100,
  revenuePlan: null,
  execution: null,
  forecastExecution: null,
  forecastExecutionLevel: null,
  executionLevel: null,
  revenueExecution: null,
  revenueForecastExecution: null,
  revenueLevel: null,
  ...a,
});
const rm = (id, manager, status, u, extra = {}) => ({
  id,
  name: `Направление ${id}`,
  manager,
  status,
  unit: unit(u),
  team: team(),
  regions: [{ row: { id: "r1", name: "Хорезм" }, supervisor: "Каримов", dealer: null }],
  agents: [],
  ...extra,
});

const rows = [
  rm("1", "Бобур", "Good", { executionToDate: 1.05, forecastExecution: 1.02, factKg: 900, deviationKg: 40 }),
  rm("2", "Азиз", "Bad", { executionToDate: 0.5, forecastExecution: 0.55, factKg: 300, deviationKg: -300 }),
  rm("3", "Вали", "Warning", { executionToDate: 0.8, forecastExecution: 0.85, factKg: 700, deviationKg: -100 }),
  rm("4", "Гуля", null, { planKg: null, factKg: 50 }),
  rm("5", "Дилшод", "Bad", { executionToDate: 0.3, forecastExecution: 0.4, factKg: 100, deviationKg: -500 }),
];
const ids = (list) => list.map((r) => r.id);

test("«Сначала отстающие»: сильно отстают → отстают → в графике → без плана, внутри — меньший прогресс выше", () => {
  assert.deepEqual(ids(sortRms(rows, "status")), ["5", "2", "3", "1", "4"]);
});

test("сортировки по цифрам: больше — выше, отклонение — сильнее минус выше, без плана — в конце; по имени — по РМ", () => {
  assert.deepEqual(ids(sortRms(rows, "toDate")), ["1", "3", "2", "5", "4"]);
  assert.deepEqual(ids(sortRms(rows, "forecast")), ["1", "3", "2", "5", "4"]);
  assert.deepEqual(ids(sortRms(rows, "fact")), ["1", "3", "2", "5", "4"]);
  assert.deepEqual(ids(sortRms(rows, "deviation")), ["5", "2", "3", "1", "4"]);
  assert.deepEqual(ids(sortRms(rows, "name")), ["2", "1", "3", "4", "5"]);
  assert.deepEqual(ids(rows), ["1", "2", "3", "4", "5"]); // исходный список не меняется
});

test("прогресс и статус ТП: по весу, без плана в кг — по выручке, без плана — нет", () => {
  assert.equal(agentProgress(agent(1, "А", { forecastExecution: 0.7, execution: 0.3 })), 0.7);
  assert.equal(agentStatus(agent(1, "А", { forecastExecutionLevel: "Warning" })), "Warning");
  const bySum = agent(2, "Б", { planKg: null, revenuePlan: 1000, revenueForecastExecution: 1.1, revenueLevel: "Good" });
  assert.equal(agentProgress(bySum), 1.1);
  assert.equal(agentStatus(bySum), "Good");
  assert.equal(agentStatus(agent(3, "В", { planKg: null })), null);
});

test("фильтр команды: по статусу, без плана, вакансии; в статусах вакансий нет", () => {
  const agents = [
    agent(1, "А", { forecastExecutionLevel: "Bad" }),
    agent(2, "Б", { forecastExecutionLevel: "Good" }),
    agent(3, "В", { planKg: null }),
    agent(4, "Вакансия", { isVacancy: true, forecastExecutionLevel: "Bad" }),
  ];
  assert.deepEqual(filterTeam(agents, "all").map((a) => a.agentId), [1, 2, 3, 4]);
  assert.deepEqual(filterTeam(agents, "Bad").map((a) => a.agentId), [1]);
  assert.deepEqual(filterTeam(agents, "Good").map((a) => a.agentId), [2]);
  assert.deepEqual(filterTeam(agents, "noPlan").map((a) => a.agentId), [3]);
  assert.deepEqual(filterTeam(agents, "vacancy").map((a) => a.agentId), [4]);
  const counts = teamCounts(rm("1", "Б", "Good", {}, { agents, team: team({ lagging: 1, onTrack: 1, noPlan: 1, vacancies: 1 }) }));
  assert.deepEqual(counts, { all: 4, Bad: 1, Warning: 0, Good: 1, noPlan: 1, late: 0, vacancy: 1 });
});

test("«Опаздывают»: ТП с опозданиями за месяц по «Рабочему времени», без вакансий; число — из итога команды", () => {
  const agents = [agent(1, "А"), agent(2, "Б"), agent(3, "В"), agent(4, "Вакансия", { isVacancy: true })];
  const work = [
    { agentId: 1, schedule: true, lateCount: 2, lateMinutes: 35, absences: 0, earlyLeaves: 0 },
    { agentId: 2, schedule: true, lateCount: 0, lateMinutes: 0, absences: 1, earlyLeaves: 0 },
    { agentId: 4, schedule: true, lateCount: 5, lateMinutes: 90, absences: 0, earlyLeaves: 0 },
  ];
  const r = rm("1", "Б", "Good", {}, { agents, work, lates: { agents: 2, lateAgents: 1, lateCount: 2, lateMinutes: 35, absences: 1, earlyLeaves: 0 } });
  assert.deepEqual(filterTeam(agents, "late", workOf(r)).map((a) => a.agentId), [1]);
  assert.deepEqual(filterTeam(agents, "late").map((a) => a.agentId), []); // нет данных — никого
  assert.equal(teamCounts(r).late, 1);
});

test("сортировки «нехватка людей» и «опоздания»: больше — выше, без данных (нет участков HR, нет графиков) — в конце", () => {
  const staff = (tp, svr) => ({ tpPlan: 0, tpFact: 0, tpShortage: tp, tpVacancies: 0, svrPlan: 0, svrFact: 0, svrShortage: svr, regions: [] });
  const lates = (agents, count) => ({ agents, lateAgents: 0, lateCount: count, lateMinutes: 0, absences: 0, earlyLeaves: 0 });
  const list = [
    rm("a", "А", "Good", {}, { staff: staff(1, 0), lates: lates(5, 3) }),
    rm("b", "Б", "Good", {}, { staff: null, lates: lates(0, 0) }),
    rm("c", "В", "Good", {}, { staff: staff(2, 2), lates: lates(4, 9) }),
    rm("d", "Г", "Good", {}, { staff: staff(0, 0), lates: null }),
  ];
  assert.deepEqual(ids(sortRms(list, "staff")), ["c", "a", "d", "b"]);
  assert.deepEqual(ids(sortRms(list, "lates")), ["c", "a", "b", "d"]);
});

test("поиск: РМ, регион, супервайзер или ТП; найден ТП — в команде только он, найден РМ или регион — вся команда", () => {
  const r = rm("1", "Бобур Каримов", "Good", {}, {
    agents: [agent(1, "Азиз"), agent(2, "Шерзод"), agent(3, "Пётр", { regionId: "r2" })],
    regions: [
      { row: { id: "r1", name: "Хорезм" }, supervisor: "Нодира", dealer: null },
      { row: { id: "r2", name: "Бухара" }, supervisor: null, dealer: null },
    ],
  });
  assert.ok(matchesRm(r, ""));
  assert.ok(matchesRm(r, "бобур"));
  assert.ok(matchesRm(r, "БУХАРА"));
  assert.ok(matchesRm(r, "нодира"));
  assert.ok(matchesRm(r, "шерзод"));
  assert.ok(!matchesRm(r, "самарканд"));
  assert.deepEqual(agentsMatching(r, "шерзод").map((a) => a.agentId), [2]);
  assert.deepEqual(agentsMatching(r, "бобур").map((a) => a.agentId), [1, 2, 3]);
  assert.deepEqual(agentsMatching(r, "нодира").map((a) => a.agentId), [1, 2]);
  assert.deepEqual(agentsMatching(r, "бухара").map((a) => a.agentId), [3]);
});

test("подписи статусов", () => {
  assert.deepEqual(["Good", "Warning", "Bad", null].map(statusLabel), ["В графике", "Отстаёт", "Сильно отстаёт", "Нет плана"]);
});

test("доступ: вкладка и страница — всей организации и РМ, СВР и ТП — нет", () => {
  const rmScope = { level: "Rm", home: "/sales/my" };
  assert.ok(salesTabAllowed("rms", null));
  assert.ok(salesTabAllowed("rms", { level: "Organization", home: "/sales" }));
  assert.ok(salesTabAllowed("rms", rmScope));
  assert.ok(salesPathAllowed("/sales/rms", rmScope));
  for (const level of ["Supervisor", "Agent"]) {
    assert.ok(!salesTabAllowed("rms", { level, home: "/sales/team" }));
    assert.ok(!salesPathAllowed("/sales/rms", { level, home: "/sales/team" }));
  }
});

test("у каждой надписи «Всех РМ» есть перевод на узбекский", () => {
  const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const page = read("../components/sales/rms.tsx");
  const lib = read("./sales/rms.ts");
  const texts = [
    ...[page, read("../app/(app)/sales/rms/page.tsx")].flatMap((src) => [...src.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1])),
    ...[...page.matchAll(/\blabel(?:=|: )"([^"]+)"/g)].map((m) => m[1]),
    ...[...lib.matchAll(/label: "([^"]+)"/g)].map((m) => m[1]),
    ...["В графике", "Отстаёт", "Сильно отстаёт", "Нет плана", "Все РМ", "статусы и прогресс РМ и их команд"],
  ];
  assert.ok(texts.length > 50, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});
