// «Мой отдел» и HR → «Заявки на увольнение»: у каждой надписи экрана есть перевод на узбекский. node --test src/lib/my-department.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  }
  return keys;
}

/** Литералы t("…") компонента. */
const tCalls = (source) => [...source.matchAll(/\bt\("((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);

/** Русские строки lib/my-department.ts (метки статусов, причин, событий) — экран показывает их через t(). Комментарии не берём. */
const libTexts = (source) =>
  source
    .split("\n")
    .filter((line) => !/^\s*(\/\/|\*|\/\*\*)/.test(line))
    .flatMap((line) => [...line.matchAll(/"((?:[^"\\]|\\.)*[А-Яа-яЁё](?:[^"\\]|\\.)*)"/g)].map((m) => m[1]));

test("у каждой надписи «Моего отдела» и «Заявок на увольнение» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const texts = [
    ...tCalls(read("../components/my-department/MyDepartment.tsx")),
    ...tCalls(read("../components/hr/dismissals/Dismissals.tsx")),
    ...tCalls(read("../app/(app)/my-department/page.tsx")),
    ...tCalls(read("../app/(app)/hr/dismissals/page.tsx")),
    ...libTexts(read("./my-department.ts")),
  ];
  assert.ok(texts.length > 100, `надписей найдено мало: ${texts.length}`);
  // Латиница (Verifix, OneBase) выводится как есть.
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});

test("кнопка «Мой отдел» в шапке и вкладка HR «Заявки на увольнение» переведены", () => {
  const keys = uzKeys();
  const topbar = read("../components/shell/Topbar.tsx");
  assert.match(topbar, /<Tr>Мой отдел<\/Tr>/);
  assert.ok(keys.has("Мой отдел"));
  const sections = read("../components/shell/sections.ts");
  const start = sections.indexOf('key: "dismissals"');
  const tab = sections.slice(start, sections.indexOf("\n", start));
  for (const text of [...tab.matchAll(/(?:label|short|description): "([^"]+)"/g)].map((m) => m[1])) assert.ok(keys.has(text), text);
});
