// Уведомления производства (этап 10): у шаблонов текстов сервера есть узбекский перевод, словарь подключён между «Сменами» и «Планом»
// (иначе короткие шаблоны «Смена {n}» перехватывают заголовки), событие истории плана «не выполнен план дня» подписано.
// node --test src/lib/production-notifications.test.mjs.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { planEventLabel } from "./production-plan.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
const keys = (source) => new Set([...source.matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)].map((m) => m[1]));

test("шаблоны уведомлений производства переведены", () => {
  const dict = keys(read("../i18n/uz/productionNotifications.ts"));
  for (const key of [
    "Изменился дневной план: {workshop}, {dates}",
    "«{product}» {date}: было {from}, стало {to} {unit}",
    "Не выполнен план: {workshop}, {date}",
    "«{product}»: выпущено {fact} из {plan} {unit} ({p} %)",
    "Не выполнен план дня {date} — {list}",
    "Смена {number} открыта: {workshop}",
    "{date}, смена {n} ({from}–{to})",
    "мастер смены: {name}",
    "состав {n}: на месте {present}, отсутствуют {absent}",
    "Смена {number} закрыта — ждёт утверждения",
    "Не выполнен план смены: {number} — {p} %",
    "{product}: годный выход {fact} из {plan} {unit}",
    "{product}: годный выход {fact} {unit}",
    "Смена {number} утверждена",
    "Смена {number} возвращена",
    "Нехватка сырья под план: неделя {week}",
    "Сырьё под план отклонено: {item}",
    "осталось обеспечить под план: {qty} {unit}",
    "{workshop}, {date}, смена {n}",
    "{item}: не покрыто {qty} {unit}, нужно к {date}",
    "Смена {number} ждёт утверждения",
  ]) {
    assert.ok(dict.has(key), `нет перевода: ${key}`);
  }
  // Длинный шаблон «годный выход … из …» — раньше короткого, иначе «из 500» попало бы в единицу; общий «{workshop}, {date}, смена {n}» — последним.
  const source = read("../i18n/uz/productionNotifications.ts");
  assert.ok(source.indexOf('"{product}: годный выход {fact} из {plan} {unit}"') < source.indexOf('"{product}: годный выход {fact} {unit}"'));
  assert.ok(source.lastIndexOf('"{workshop}, {date}, смена {n}"') > source.indexOf('"цеха: {list}"'));
});

test("словарь уведомлений — после «Смен» и до «Плана»; событие истории подписано", () => {
  const index = read("../i18n/uz/index.ts");
  const at = (name) => index.indexOf(`  ...${name},`);
  assert.ok(at("productionShifts") > 0 && at("productionShifts") < at("productionNotifications"));
  assert.ok(at("productionNotifications") < at("productionPlan"));
  assert.equal(planEventLabel.day_missed, "Не выполнен план дня");
  assert.ok(keys(read("../i18n/uz/productionNotifications.ts")).has(planEventLabel.day_missed));
});
