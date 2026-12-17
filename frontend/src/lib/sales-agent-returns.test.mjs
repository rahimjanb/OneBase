// «Возвраты» в карточке ТП (17.12.2026): плитка «Возвраты за месяц», документы возврата и «Что возвращают». Цифры и доли считает сервер
// (SalesAnalyticsTests.Returns), здесь — что карточка их берёт, а не считает сама, и что у каждой надписи есть перевод.
// node --test src/lib/sales-agent-returns.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

function uzKeys() {
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts"))) {
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*(?:"((?:[^"\\]|\\.)+)"|([A-Za-zА-Яа-яЁё_]+)):/gm)) keys.add(m[1] ?? m[2]);
  }
  return keys;
}

const component = () => read("../components/sales/AgentReturns.tsx");
const page = () => read("../app/(app)/sales/agents/[id]/page.tsx");

/** Кусок страницы ТП с плиткой возвратов. */
const tilePart = () => {
  const source = page();
  const start = source.indexOf("{data.returns && (");
  return source.slice(start, source.indexOf("</KpiTile>", start));
};

test("у каждой надписи «Возвратов» есть перевод на узбекский", () => {
  const keys = uzKeys();
  const source = component() + tilePart();
  const texts = [...source.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);
  const plurals = [...source.matchAll(/plural\([^,]+,\s*\[([^\]]+)\]/g)].flatMap((m) => [...m[1].matchAll(/"([^"]+)"/g)].map((x) => x[1]));
  assert.ok(texts.length > 20, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set([...texts, ...plurals, "Без точки", "Без товара"].filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});

test("доли и суммы возвратов — с сервера: браузер их не пересчитывает", () => {
  const source = component() + tilePart();
  assert.match(source, /data\.returns\.shareKg|data\.shareKg/);
  assert.match(source, /r\.share\b/);
  // Ни деления, ни суммирования строк в браузере: отгружено, возвращено и доли приходят готовыми.
  assert.doesNotMatch(source, /\.reduce\(/);
  assert.doesNotMatch(source, /(kg|Kg|revenue)\s*\/\s*/);
  const types = read("./sales/types.ts");
  assert.match(types, /returns\?: AgentReturns \| null;/);
  for (const field of ["documents", "orders", "markets", "shippedKg", "shareKg", "docs", "products"]) assert.match(types, new RegExp(`\\b${field}:`));
});

test("карточка ТП показывает плитку и таблицы возвратов за месяц карточки", () => {
  const source = page();
  assert.match(source, /import \{ AgentReturnsTables \} from "@\/components\/sales\/AgentReturns";/);
  assert.match(source, /label=\{t\("Возвраты за месяц"\)\}/);
  assert.match(source, /<AgentReturnsTables data=\{data\.returns\} agentId=\{data\.agentId\} query=\{q\} \/>/);
  // Таблицы — в свёрнутых секциях вместе с остальными блоками месяца.
  const collapsed = source.slice(source.indexOf("<CollapsedSections"), source.indexOf("</CollapsedSections>"));
  assert.ok(collapsed.includes("<AgentReturnsTables"), "таблицы возвратов — внутри CollapsedSections");
});
