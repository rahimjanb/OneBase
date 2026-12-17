// «Настройки → Отделы → Производство → Цехи» (17.12): node --test src/lib/production-settings.test.mjs.
import assert from "node:assert/strict";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";
import {
  divisionChoices,
  divisionTotal,
  mainDepartments,
  productionDivisionChoices,
  productionDivisionSuggestion,
  shiftTimes,
  workshopSettingsHref,
} from "./production-plan.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
const tCalls = (src) => [...src.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);
const uzKeys = () => {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  return keys;
};

test("время смен цеха: по началу первой и часам, ночная — до утра", () => {
  assert.deepEqual(shiftTimes("08:00", 2, 12), ["08:00–20:00", "20:00–08:00"]);
  assert.deepEqual(shiftTimes("22:00", 3, 8), ["22:00–06:00", "06:00–14:00", "14:00–22:00"]);
  assert.deepEqual(shiftTimes("07:30", 1, 10), ["07:30–17:30"]);
});

test("подразделения Verifix для цеха: свободные, свои и других цехов — да, чужих отделов — нет", () => {
  const all = [
    { id: 1, name: "Кексы", parentId: null, departmentCode: null, departmentName: null, employees: 12 },
    { id: 2, name: "Кексы — смена 2", parentId: 1, departmentCode: "tseh-keks", departmentName: "Цех Кекс", employees: 5 },
    { id: 3, name: "Печенье", parentId: null, departmentCode: "tseh-pechene", departmentName: "Цех Печенье", employees: 9 },
    { id: 4, name: "Бухгалтерия", parentId: null, departmentCode: "finance", departmentName: "Финансы", employees: 3 },
  ];
  const shops = new Set(["tseh-keks", "tseh-pechene"]);
  assert.deepEqual(divisionChoices(all, "tseh-keks", shops).map((d) => d.id), [1, 2, 3]);
  assert.deepEqual(divisionChoices(all, "tseh-new", new Set(["tseh-new"])).map((d) => d.id), [1]);
});

test("работники производства в Verifix: к отделу — свободные подразделения, подсказка — верхнее «Производство», число — с дочерними", () => {
  // Как в Verifix компании: «Администрация» → «ПРОИЗВОДСТВО» → участки; «Кекс» уже у цеха, «Бухгалтерия» — у финансов.
  const all = [
    { id: 1, name: "Администрация", parentId: null, departmentCode: null, departmentName: null, employees: 2 },
    { id: 2, name: "ПРОИЗВОДСТВО", parentId: 1, departmentCode: null, departmentName: null, employees: 0 },
    { id: 3, name: "Администрация Производства", parentId: 2, departmentCode: null, departmentName: null, employees: 4 },
    { id: 4, name: "Кекс", parentId: 2, departmentCode: "tseh-keks", departmentName: "Цех кексов", employees: 30 },
    { id: 5, name: "Бамбук", parentId: 2, departmentCode: null, departmentName: null, employees: 26 },
    { id: 6, name: "Бухгалтерия", parentId: 1, departmentCode: "finance", departmentName: "Финансы", employees: 3 },
    { id: 7, name: "Склад ГП", parentId: 1, departmentCode: "production", departmentName: "Производство", employees: 8 },
  ];
  assert.deepEqual(productionDivisionChoices(all).map((d) => d.id), [1, 2, 3, 5, 7]);
  assert.equal(productionDivisionSuggestion(all)?.id, 2);
  assert.equal(divisionTotal(all, 2), 60);
  assert.equal(divisionTotal(all, 1), 73);
  // Для производства дочернее подразделение другого отдела не считается (как на сервере).
  const inProduction = (d) => d.departmentCode === null || d.departmentCode === "production" || d.departmentCode === "tseh-keks";
  assert.equal(divisionTotal(all, 1, inProduction), 70);
  assert.equal(productionDivisionSuggestion(all.filter((d) => d.id !== 2 && d.id !== 3)), null);
});

test("блок «Работники производства в Verifix»: только начальнику производства, сохраняет подразделения отдела", () => {
  const settings = read("../components/production/workshops/WorkshopSettings.tsx");
  assert.match(settings, /\{dir\?\.divisions && edit && <ProductionVerifix /);
  const block = read("../components/production/workshops/ProductionVerifix.tsx");
  assert.match(block, /"production\/workshops\/verifix", "PUT", \{ divisionIds: ids \}/);
  assert.match(block, /Пользователи OneBase без Verifix в смену не попадают/);
});

test("цехи настраивают в «Настройках производства»: окна «Цеха» в плане больше нет", () => {
  assert.equal(workshopSettingsHref, "/settings/departments/production");
  assert.ok(!existsSync(new URL("../components/production/plan/WorkshopsDialog.tsx", import.meta.url)));
  const plan = read("../components/production/plan/PlanScreen.tsx");
  assert.match(plan, /workshopSettingsHref/);
  assert.doesNotMatch(plan, /WorkshopsDialog/);
  // Основные отделы цехом не делают и не переименовывают — как на сервере (WorkTaskService.Order).
  assert.deepEqual([...mainDepartments].sort(), ["finance", "hr", "marketing", "production", "sales", "supply"]);
});

test("страница отдела «Производство»: начальнику производства — только «Настройки производства»", () => {
  const page = read("../app/(app)/settings/departments/[code]/page.tsx");
  assert.match(page, /code === "production" && me\.productionSettings/);
  // На отдельной странице заголовок «Настройки производства» уже в шапке — блок его не повторяет.
  assert.match(page, /<ProductionSettings focus=\{focus\} titled=\{false\} \/>/);
  const department = read("../components/settings/DepartmentSettings.tsx");
  assert.match(department, /production && <ProductionSettings focus=\{focus\} \/>/);
  const settings = read("../components/settings/ProductionSettings.tsx");
  assert.match(settings, /titled = true/);
  // Подсказка, кого нет в списках мастеров и сотрудников и где выдать роль.
  assert.match(read("../components/production/workshops/WorkshopSettings.tsx"), /администратор выдаёт ему роль «Мастер смены» или «Работник производства»/);
});

test("нормативы отходов правят в настройках; на странице «Отходы» — просмотр и ссылка", () => {
  const view = read("../components/production/waste/WasteView.tsx");
  assert.match(view, /edit=\{false\}/);
  assert.match(view, /\/settings\/departments\/production\?workshop=/);
  assert.doesNotMatch(view, /CategoryForm/);
  const settings = read("../components/production/workshops/WorkshopSettings.tsx");
  assert.match(settings, /<WasteNorms shop=\{shop\} data=\{waste\} edit=\{waste\.canEdit\}/);
  // Сохранение цеха отправляет название и подразделения Verifix (null — не менять, если справочника нет).
  assert.match(settings, /name: main \? null : d\.name\.trim\(\)/);
  assert.match(settings, /divisionIds: dir\.divisions \? d\.divisions : null/);
});

test("у каждой надписи «Настроек производства» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const texts = [
    "../components/production/workshops/WorkshopSettings.tsx",
    "../components/production/workshops/ProductionVerifix.tsx",
    "../components/settings/ProductionSettings.tsx",
    "../components/production/waste/WasteNorms.tsx",
    "../components/production/waste/WasteView.tsx",
    "../app/(app)/settings/departments/[code]/page.tsx",
    "../components/production/plan/PlanScreen.tsx",
  ].flatMap((f) => tCalls(read(f)));
  assert.ok(texts.length > 60, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
  // Словарь настроек — до словаря плана: короткие шаблоны плана не перехватывают его тексты.
  const index = read("../i18n/uz/index.ts");
  assert.ok(index.indexOf("  ...productionSettings,") > 0 && index.indexOf("  ...productionSettings,") < index.indexOf("  ...productionPlan,"));
});
