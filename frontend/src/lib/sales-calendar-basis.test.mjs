// Календарь месяца: переключатель «Доставлено / Заявки» (components/sales/calendars.tsx): node --test src/lib/sales-calendar-basis.test.mjs.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("у каждой надписи календаря месяца и пояснения «Доставлено / Заявки» есть перевод на узбекский", () => {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const calendars = read("../components/sales/calendars.tsx");
  const method = read("../app/(app)/sales/method/page.tsx");
  const texts = [
    // t("…") и подписи переключателей, которые переводятся через t(b.label), t(b.title), t(m.label).
    ...[...calendars.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]),
    ...[...calendars.matchAll(/\b(?:label|title): "([^"]+)"/g)].map((m) => m[1]),
    ...[...method.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]).filter((x) => x.includes("Заявки")),
    "Прочие заявки",
  ];
  assert.ok(texts.length > 30, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});

test("переключатель основы пишет в адрес только basis=orders и сохраняет показатель, категорию и период", () => {
  const calendars = read("../components/sales/calendars.tsx");
  // «Доставлено» — по умолчанию: параметр снимается, остальные (metric, category, year, month, plan) остаются как были.
  assert.match(calendars, /queryWith\(params\.toString\(\), \{ basis: basis === "orders" \? basis : null \}\)/);
  // Стрелка → на страницу региона переносит «Заявки».
  assert.match(calendars, /ordered \? queryWith\(query, \{ basis: "orders" \}\) : query/);
  // Страницы с календарём передают basis в API.
  for (const page of ["republic/page.tsx", "directions/[id]/page.tsx", "my/page.tsx", "regions/[id]/page.tsx"])
    assert.match(read(`../app/(app)/sales/${page}`), /apiQuery\(sp, \[[^\]]*"basis"[^\]]*\]\)/, page);
});
