// Права производства (этап 11): у ролей «Мастер смены» и «Работник производства», сотрудников цеха и отказов по цеху есть узбекский
// перевод; словарь подключён до «Плана»; окно «Цеха» отправляет сотрудников цеха. node --test src/lib/production-access.test.mjs.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
const keys = (source) => new Set([...source.matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)].map((m) => m[1]));

test("роли и тексты прав производства переведены", () => {
  const dict = keys(read("../i18n/uz/productionAccess.ts"));
  for (const key of [
    "Работник производства",
    "Начальник производства",
    "Сотрудники цеха",
    "не закреплены",
    "+ сотрудник",
    "Закрепить сотрудника за цехом",
    "В цехе — до {n} закреплённых сотрудников.",
    "Это задание другого цеха: вы закреплены за своими цехами («Настройки → Отделы → Производство → Цехи») и работаете только в них.",
    "Смену утверждает мастер своего цеха или начальник производства.",
  ]) {
    assert.ok(dict.has(key), `нет перевода: ${key}`);
  }
  // «Мастер смены» уже переведён в словаре смен — второй раз не заводится.
  assert.ok(keys(read("../i18n/uz/productionShifts.ts")).has("Мастер смены"));
  assert.ok(!dict.has("Мастер смены"));
});

test("словарь прав — до «Плана»; «Цехи» в настройках сохраняют сотрудников цеха", () => {
  const index = read("../i18n/uz/index.ts");
  const at = (name) => index.indexOf(`  ...${name},`);
  assert.ok(at("productionAccess") > 0 && at("productionAccess") < at("productionPlan"));
  const settings = read("../components/production/workshops/WorkshopSettings.tsx");
  assert.match(settings, /memberIds: d\.members\.map/);
});
