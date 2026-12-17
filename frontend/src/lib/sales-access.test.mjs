// Охват «Продаж» в интерфейсе (lib/sales/access.ts) и команда СВР в окне пользователя: node --test src/lib/sales-access.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { isLimited, salesPathAllowed, salesTabAllowed, salesTabHref, visibleBack, visibleCrumbs } from "./sales/access.ts";

const org = { level: "Organization", home: "/sales" };
const rm = { level: "Rm", home: "/sales/directions/d1" };
const sv = { level: "Supervisor", home: "/sales/team", regions: 1 };
const tp = { level: "Agent", home: "/sales/agents/51" };

test("вся организация и без охвата — все вкладки, как раньше", () => {
  for (const scope of [org, null, undefined]) {
    for (const tab of ["analytics", "primary", "stock", "pnl", "system", "skuSales"]) assert.equal(salesTabAllowed(tab, scope), true);
    assert.equal(isLimited(scope), false);
    assert.equal(salesTabHref("analytics", "/sales", scope), "/sales");
  }
});

test("РМ и СВР: своя вторичка, агенты, ассортимент, планы, KPI, проблемные; страны — нет; РМ — ещё остаток, аутсток, акции, ДМП, «Система»", () => {
  for (const scope of [rm, sv]) {
    assert.deepEqual(["analytics", "agents", "assortment", "plans", "kpi", "problems"].map((t) => salesTabAllowed(t, scope)), [true, true, true, true, true, true]);
    for (const tab of ["primary", "skuSales", "pnl", "akt", "dso"]) assert.equal(salesTabAllowed(tab, scope), false, tab);
  }
  // Как сборка РМ «Полевого контроля»: свои регионы (сервер отдаёт только их); СВР — нет.
  for (const tab of ["stock", "outstock", "promo", "dmp", "system"]) {
    assert.equal(salesTabAllowed(tab, rm), true, tab);
    assert.equal(salesTabAllowed(tab, sv), false, tab);
  }
  assert.equal(salesPathAllowed("/sales/stock", rm), true);
  assert.equal(salesPathAllowed("/sales/outstock", sv), false);
  // «Выполнение плана» — РМ по своим регионам и вся организация; СВР и ТП — нет (сервер отвечает им 403).
  assert.equal(salesTabAllowed("planExecution", rm), true);
  assert.equal(salesPathAllowed("/sales/plan-execution", rm), true);
  assert.equal(salesPathAllowed("/sales/plan-execution", org), true);
  for (const scope of [sv, tp]) {
    assert.equal(salesTabAllowed("planExecution", scope), false);
    assert.equal(salesPathAllowed("/sales/plan-execution", scope), false);
  }
  assert.equal(salesTabHref("analytics", "/sales", rm), "/sales/directions/d1");
  assert.equal(salesTabHref("analytics", "/sales", sv), "/sales/team"); // главная СВР — «Моя команда»
  assert.equal(salesTabHref("kpi", "/sales/kpi", rm), "/sales/kpi");
});

test("ТП: без ассортимента региона; «Вторичка» — его карточка", () => {
  assert.equal(salesTabAllowed("assortment", tp), false);
  assert.equal(salesTabAllowed("agents", tp), true);
  assert.equal(salesTabHref("analytics", "/sales", tp), "/sales/agents/51");
});

test("прямые адреса: страницы страны закрыты, свои — открыты", () => {
  assert.equal(salesPathAllowed("/sales", rm), false);
  assert.equal(salesPathAllowed("/sales/republic", rm), false);
  assert.equal(salesPathAllowed("/sales/primary/republic", sv), false);
  assert.equal(salesPathAllowed("/sales/regions/r1", sv), true);
  assert.equal(salesPathAllowed("/sales/assortment/product/100", rm), true);
  assert.equal(salesPathAllowed("/sales/assortment", tp), false);
  assert.equal(salesPathAllowed("/sales/kpi", tp), true);
  assert.equal(salesPathAllowed("/sales/stock", org), true);
});

test("крошки и «Назад»: без страны и чужого уровня", () => {
  const crumbs = [{ label: "Республика", href: "/sales/republic?year=2026" }, { label: "Восток", href: "/sales/directions/d1" }, { label: "Самарканд", href: "/sales/regions/r1" }, { label: "Азиз" }];
  assert.deepEqual(visibleCrumbs(crumbs, rm).map((c) => c.label), ["Восток", "Самарканд", "Азиз"]);
  assert.deepEqual(visibleCrumbs(crumbs, sv).map((c) => c.label), ["Самарканд", "Азиз"]);
  assert.deepEqual(visibleCrumbs(crumbs, tp).map((c) => c.label), ["Азиз"]);
  assert.deepEqual(visibleCrumbs(crumbs, org).map((c) => c.label), ["Республика", "Восток", "Самарканд", "Азиз"]);
  assert.equal(visibleBack("/sales/republic?year=2026", rm), "/sales/directions/d1?year=2026");
  assert.equal(visibleBack("/sales/regions/r1", tp), "/sales/agents/51");
  assert.equal(visibleBack("/sales/regions/r1", sv), "/sales/regions/r1");
  assert.equal(salesPathAllowed("/sales/directions/d1", sv), false);
  assert.equal(salesPathAllowed("/sales/regions/r1", tp), false);
});

test("«Мои регионы»: РМ и СВР с несколькими регионами — своя страница, крошка страны заменяется ею", () => {
  const rmMany = { level: "Rm", home: "/sales/my" };
  const svMany = { level: "Supervisor", home: "/sales/team", regions: 2 };
  assert.equal(salesTabHref("analytics", "/sales", rmMany), "/sales/my");
  assert.equal(salesTabHref("analytics", "/sales", svMany), "/sales/team");
  for (const scope of [rmMany, svMany]) {
    assert.equal(salesPathAllowed("/sales/my", scope), true);
    assert.equal(salesPathAllowed("/sales/regions/r2", scope), true);
    assert.equal(salesPathAllowed("/sales/republic", scope), false);
    assert.equal(visibleBack("/sales/republic?year=2026&month=11", scope), "/sales/my?year=2026&month=11");
  }
  assert.equal(salesPathAllowed("/sales/my", tp), false);
  assert.equal(salesPathAllowed("/sales/my", org), true);

  const crumbs = [{ label: "Республика", href: "/sales/republic?year=2026" }, { label: "Восток", href: "/sales/directions/d1" }, { label: "Самарканд", href: "/sales/regions/r1" }, { label: "Азиз" }];
  assert.deepEqual(visibleCrumbs(crumbs, svMany, "Мои регионы"), [{ label: "Мои регионы", href: "/sales/my?year=2026" }, { label: "Самарканд", href: "/sales/regions/r1" }, { label: "Азиз" }]);
  assert.deepEqual(visibleCrumbs(crumbs, rmMany, "Мои регионы").map((c) => c.label), ["Мои регионы", "Восток", "Самарканд", "Азиз"]);
  // Один регион и вся организация — как раньше: подпись не нужна.
  assert.deepEqual(visibleCrumbs(crumbs, sv, "Мои регионы").map((c) => c.label), ["Самарканд", "Азиз"]);
  assert.deepEqual(visibleCrumbs(crumbs, org, "Мои регионы").map((c) => c.label), ["Республика", "Восток", "Самарканд", "Азиз"]);
});

test("СВР со своей командой: «Моя команда» вместо регионов; без «Моих регионов», регионов целиком и ассортимента по регионам", () => {
  const svTeam = { level: "Supervisor", home: "/sales/team", team: true, regions: 0 };
  assert.equal(salesTabHref("analytics", "/sales", svTeam), "/sales/team");
  assert.deepEqual(["analytics", "agents", "plans", "kpi", "problems", "worktime"].map((t) => salesTabAllowed(t, svTeam)), [true, true, true, true, true, true]);
  assert.equal(salesTabAllowed("assortment", svTeam), false);
  assert.equal(salesTabAllowed("assortment", sv), true);
  assert.equal(salesPathAllowed("/sales/team", svTeam), true);
  assert.equal(salesPathAllowed("/sales/team", sv), true);
  for (const scope of [rm, tp]) assert.equal(salesPathAllowed("/sales/team", scope), false);
  assert.equal(salesPathAllowed("/sales/my", svTeam), false);
  assert.equal(salesPathAllowed("/sales/regions/r1", svTeam), false);
  assert.equal(salesPathAllowed("/sales/assortment", svTeam), false);
  assert.equal(salesPathAllowed("/sales/agents/52", svTeam), true);
  assert.equal(salesPathAllowed("/sales/stores/1002", svTeam), true);

  const crumbs = [{ label: "Республика", href: "/sales/republic?year=2026" }, { label: "Восток", href: "/sales/directions/d1" }, { label: "Самарканд", href: "/sales/regions/r1" }, { label: "Азиз" }];
  assert.deepEqual(visibleCrumbs(crumbs, svTeam, "Мои регионы").map((c) => c.label), ["Азиз"]);
  assert.equal(visibleBack("/sales/regions/r1?year=2026&month=11", svTeam), "/sales/team?year=2026&month=11");
  assert.equal(visibleBack("/sales/regions/r1", sv), "/sales/regions/r1");
  assert.equal(visibleBack("/sales/republic?year=2026", sv), "/sales/team?year=2026"); // один регион — «Моих регионов» нет
});

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("окно пользователя: команда СВР не загрузилась — окно её не присылает (сервер оставляет прежнюю), а не «пустую команду»", () => {
  const picker = read("../components/settings/SalesTeamPicker.tsx");
  assert.doesNotMatch(picker, /\.catch\(\(\) => live && onChange\(/);
  assert.match(picker, /\.catch\(\(e: Error\) => live && setLoadError\(e\.message\)\)/);
  assert.match(picker, /t\("При сохранении окна команда и сотрудник Linko останутся прежними\."\)/);
  const dialog = read("../components/settings/UserDialog.tsx");
  assert.match(dialog, /salesTeamIds: role\?\.name === SALES_REGION_ROLES\.supervisor && !isMe && salesTeam \? salesTeam\.team\.map\(Number\) : null/);
  assert.match(dialog, /: role\?\.name === SALES_REGION_ROLES\.supervisor && !isMe && salesTeam\?\.self/);

  // У каждой надписи выбора команды — перевод на узбекский.
  const keys = new Set();
  const dir = new URL("../i18n/uz/", import.meta.url);
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  const texts = [...picker.matchAll(/t\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]).filter((x) => /[А-Яа-яЁё]/.test(x));
  assert.ok(texts.length > 10);
  assert.deepEqual(texts.filter((x) => !keys.has(x)), []);
});
