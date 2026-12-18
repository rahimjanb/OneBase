// «Рассылки» с нескольких аккаунтов Telegram: галочки аккаунтов (основной и дополнительные), подписи, переводы на узбекский.
// node --test src/lib/campaign-accounts.test.mjs.
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";
import { accountNames, makePrimary, toggleAccount } from "./campaign-accounts.ts";
import { translate } from "../i18n/core.ts";

const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");

test("галочки: отмеченный — дополнительный, снятый основной уступает первому дополнительному, единственный не снимается", () => {
  const one = { primary: "a", extras: [] };
  assert.deepEqual(toggleAccount(one, "a"), one); // минимум один аккаунт
  const two = toggleAccount(one, "b");
  assert.deepEqual(two, { primary: "a", extras: ["b"] });
  assert.deepEqual(toggleAccount(two, "b"), one);
  assert.deepEqual(toggleAccount(two, "a"), { primary: "b", extras: [] });
  assert.deepEqual(toggleAccount({ primary: "a", extras: ["b", "c"] }, "a"), { primary: "b", extras: ["c"] });
  assert.deepEqual(toggleAccount({ primary: "", extras: [] }, "c"), { primary: "c", extras: [] });
});

test("«сделать основным»: прежний основной — первым дополнительным, без повторов", () => {
  assert.deepEqual(makePrimary({ primary: "a", extras: ["b", "c"] }, "c"), { primary: "c", extras: ["a", "b"] });
  assert.deepEqual(makePrimary({ primary: "a", extras: ["b"] }, "a"), { primary: "a", extras: ["b"] });
});

test("подпись аккаунтов: основной первым; прежний ответ без accounts — только основной", () => {
  assert.deepEqual(accountNames({ accountName: "Продажи", accounts: [{ name: "Продажи" }, { name: "Продажи 2" }] }), ["Продажи", "Продажи 2"]);
  assert.deepEqual(accountNames({ accountName: "Продажи", accounts: null }), ["Продажи"]);
  assert.deepEqual(accountNames({ accountName: "Продажи" }), ["Продажи"]);
});

/** Словарь uz в порядке index.ts (порядок важен для шаблонов). */
async function uzDict() {
  const index = read("../i18n/uz/index.ts");
  const files = Object.fromEntries([...index.matchAll(/^import (\w+) from "\.\/(\w+)";$/gm)].map((m) => [m[1], m[2]]));
  const dict = {};
  for (const [, name] of index.matchAll(/^\s*\.\.\.(\w+),$/gm)) {
    Object.assign(dict, (await import(`../i18n/uz/${files[name]}.ts`)).default);
  }
  return dict;
}

/** Литералы t("…") компонента. */
const tCalls = (source) => [...source.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]);

test("у каждой надписи «Рассылок» есть перевод на узбекский", async () => {
  const dict = await uzDict();
  const dir = new URL("../components/campaigns/", import.meta.url);
  const texts = [
    ...readdirSync(dir).filter((f) => f.endsWith(".tsx")).flatMap((f) => tCalls(readFileSync(new URL(f, dir), "utf8"))),
    ...tCalls(read("../app/(app)/campaigns/page.tsx")),
    ...tCalls(read("../app/(app)/campaigns/[id]/page.tsx")),
  ];
  assert.ok(texts.length > 80, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !(x in dict)))], []);
});

test("тексты сервера о нескольких аккаунтах переводятся по шаблону, а не общим «Рассылка приостановлена: {reason}»", async () => {
  const dict = await uzDict();
  const t = (text) => translate(dict, text);
  assert.equal(
    t("Рассылка приостановлена: аккаунт Telegram «Продажи 2» не подключён. Подключите его и нажмите «Продолжить»."),
    "Tarqatma to'xtatildi: «Продажи 2» Telegram akkaunti ulanmagan. Uni ulang va «Davom ettirish» tugmasini bosing.",
  );
  assert.equal(t("Рассылка приостановлена (аккаунт «Продажи 2»): PEER_FLOOD"), "Tarqatma to'xtatildi («Продажи 2» akkaunti): PEER_FLOOD");
  assert.match(
    t("Аккаунт «Продажи 2» не видит этот чат — добавьте аккаунт в группу или напишите человеку с этого аккаунта и обновите чаты."),
    /^«Продажи 2» akkaunti bu chatni ko'rmaydi/,
  );
  assert.equal(
    t("Аккаунт «Продажи 2» не может писать в этот чат: в группе аккаунту запрещено писать."),
    "«Продажи 2» akkaunti bu chatga yoza olmaydi: guruhda akkauntga yozish taqiqlangan.",
  );
  assert.match(
    t("Аккаунт «Продажи 2» не видит 1 из 3 получателей — с него им не отправится. Добавьте аккаунт в группы или напишите людям с этого аккаунта и обновите чаты."),
    /^«Продажи 2» akkaunti 3 ta qabul qiluvchidan 1 tasini ko'rmaydi/,
  );
  assert.match(t("Аккаунт «Продажи 2» не подключён — подключите его или снимите галочку."), /ulanmagan — uni ulang/);
  assert.match(t("Аккаунт «Продажи 2» больше не работает для продаж — снимите галочку."), /savdo uchun ishlamaydi/);
  // Прежние тексты рассылки с одного аккаунта — как раньше.
  assert.equal(
    t("Рассылка приостановлена: аккаунт Telegram не подключён. Подключите его и нажмите «Продолжить»."),
    "Tarqatma to'xtatildi: Telegram akkaunti ulanmagan. Uni ulang va «Davom ettirish» tugmasini bosing.",
  );
});
