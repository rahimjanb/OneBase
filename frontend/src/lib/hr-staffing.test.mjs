// «Штат и норматив» (lib/hr-staffing.ts): node --test src/lib/hr-staffing.test.mjs.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { test } from "node:test";
import {
  beyondNorm,
  coverPct,
  defaultOpenRegion,
  factSummary,
  filterCounts,
  filterStaffing,
  groupByPm,
  noteParts,
  openedLabel,
  parseNorm,
  parseOpenCount,
  pmLine,
  regionsLabel,
  roleLabel,
  statOf,
  totalsOf,
} from "./hr-staffing.ts";

const stat = (norm, slots, busy, extra = {}) => ({
  norm,
  slots,
  busy,
  vacancies: slots - busy,
  replacing: 0,
  gap: Math.max(0, norm - slots),
  cut: 0,
  over: Math.max(0, slots - norm),
  ...extra,
});

const row = (title, pm, svr, tpCandy, tpTwizos, extra = {}) => {
  const all = [svr, tpCandy, tpTwizos];
  const sum = (k) => all.reduce((s, x) => s + x[k], 0);
  return {
    regionId: title,
    title,
    dealer: `Дилер ${title}`,
    pmId: pm,
    pmTitle: pm,
    pmPerson: pm === "PM 1" ? "Аваз" : null,
    svr,
    tpCandy,
    tpTwizos,
    norm: sum("norm"),
    slots: sum("slots"),
    busy: sum("busy"),
    vacancies: sum("vacancies"),
    replacing: sum("replacing"),
    gap: sum("gap"),
    tpBusy: tpCandy.busy + tpTwizos.busy,
    linkoTp: null,
    linkoBranches: [],
    agents: [],
    silent: [],
    canOpenSlots: true,
    ...extra,
  };
};

const zero = stat(0, 0, 0);
const rows = [
  // Ташкент: СВР 2 из 2 вакантны (2 снято), ТП 16 из 16 (14 занято, 1 снято), Twizos 0 (6 снято).
  row("Ташкент город", "PM 1", stat(2, 2, 0, { cut: 2 }), stat(16, 16, 14, { cut: 1 }), stat(0, 0, 0, { cut: 6 }), { linkoTp: 15 }),
  // Янгиюль: ставки СВР нет при нормативе 1.
  row("Янгиюль", "PM 1", stat(1, 0, 0), stat(6, 6, 0), zero),
  // Самарканд: людей больше норматива.
  row("Самарканд", "PM 3", stat(2, 2, 2), stat(10, 12, 12), zero, { linkoTp: 11, canOpenSlots: false }),
];

test("подпись под нормативом: ставок · занято, ненулевые вакансии, нет ставки, снято, сверх", () => {
  assert.deepEqual(
    noteParts(stat(16, 16, 14, { cut: 1 })).map((p) => p.text),
    ["ставок 16", "занято 14", "вак. 2", "снято по нормативу 1"],
  );
  assert.deepEqual(
    noteParts(stat(1, 0, 0)).map((p) => [p.text, p.tone]),
    [
      ["ставок 0", "plain"],
      ["занято 0", "plain"],
      ["нет ставки 1", "bad"],
    ],
  );
  assert.deepEqual(
    noteParts(stat(10, 12, 12, { replacing: 1 })).map((p) => p.text),
    ["ставок 12", "занято 12", "на замену 1", "сверх норматива 2"],
  );
  assert.deepEqual(noteParts(zero), []);
  assert.deepEqual(noteParts(stat(0, 0, 0, { cut: 6 })).map((p) => p.text), ["ставок 0", "занято 0", "снято по нормативу 6"]);
});

test("итоги показанных строк — как на сервере; без Linko «по факту» — null", () => {
  const t = totalsOf(rows, true);
  assert.equal(t.regions, 3);
  assert.deepEqual(t.svr, { norm: 5, slots: 4, busy: 2, vacancies: 2, replacing: 0, gap: 1, cut: 2, over: 0 });
  assert.equal(t.tpCandy.over, 2);
  assert.equal(t.tpTwizos.cut, 6);
  assert.deepEqual([t.norm, t.slots, t.busy, t.vacancies, t.gap, t.tpBusy, t.linkoTp], [37, 38, 28, 10, 1, 26, 26]);
  assert.equal(totalsOf(rows, false).linkoTp, null);
  assert.deepEqual(totalsOf([], true).svr, { norm: 0, slots: 0, busy: 0, vacancies: 0, replacing: 0, gap: 0, cut: 0, over: 0 });
});

test("фильтры и поиск по участку, дилеру и PM; счётчики фильтров", () => {
  assert.deepEqual(filterStaffing(rows, "gap", "").map((r) => r.title), ["Янгиюль"]);
  assert.deepEqual(filterStaffing(rows, "vacancies", "").map((r) => r.title), ["Ташкент город", "Янгиюль"]);
  assert.deepEqual(filterStaffing(rows, "over", "").map((r) => r.title), ["Самарканд"]);
  assert.deepEqual(filterStaffing(rows, "all", "  дилер самарКАНД ").map((r) => r.title), ["Самарканд"]);
  assert.deepEqual(filterStaffing(rows, "all", "аваз").map((r) => r.title), ["Ташкент город", "Янгиюль"]);
  assert.deepEqual(filterCounts(rows), { all: 3, gap: 1, vacancies: 2, over: 1 });
});

test("группы по PM в порядке строк", () => {
  const groups = groupByPm(rows);
  assert.deepEqual(groups.map((g) => [pmLine(g), g.rows.length]), [
    ["PM 1 · Аваз", 2],
    ["PM 3", 1],
  ]);
  assert.equal(pmLine({ title: null, person: null }), null);
  assert.equal(groupByPm([]).length, 0);
});

test("ввод: норматив 0–999, сколько ставок 1–10", () => {
  assert.equal(parseNorm(" 16 "), 16);
  assert.equal(parseNorm("0"), 0);
  assert.equal(parseNorm("1000"), null);
  assert.equal(parseNorm("-1"), null);
  assert.equal(parseNorm("1.5"), null);
  assert.equal(parseNorm(""), null);
  assert.equal(parseOpenCount("1"), 1);
  assert.equal(parseOpenCount("10"), 10);
  assert.equal(parseOpenCount("0"), null);
  assert.equal(parseOpenCount("11"), null);
  assert.equal(parseOpenCount(""), null);
});

test("«+ ставка»: сколько окажутся сверх норматива; участок по умолчанию — свой, где не хватает ставок", () => {
  assert.equal(beyondNorm({ norm: 16, slots: 16 }, 2), 2);
  assert.equal(beyondNorm({ norm: 18, slots: 16 }, 3), 1);
  assert.equal(beyondNorm({ norm: 1, slots: 0 }, 1), 0);
  assert.equal(beyondNorm({ norm: 0, slots: 3 }, 2), 2);
  assert.deepEqual(defaultOpenRegion(rows), { regionId: "Янгиюль", role: "svr" });
  assert.deepEqual(defaultOpenRegion([rows[0]]), { regionId: "Ташкент город", role: "tp_candy" });
  assert.equal(defaultOpenRegion([rows[2]]), null);
});

test("сводка «по факту»: ТП в штатке и не в штатке, без заказов", () => {
  const agent = (id, type, inStaff) => ({ linkoUserId: id, name: `А${id}`, type, orders: 1, kg: 1, kgMonth: 1, lastOrder: null, active: true, inStaff, job: null });
  const r = { linkoTp: 2, agents: [agent(1, "tp", true), agent(2, "tp", false), agent(3, "svr", true)], silent: [{ code: "U20-K02", role: "tp_candy", personName: null, linkoUserId: 249 }] };
  assert.deepEqual(factSummary(r), { fact: 2, inStaff: 1, notInStaff: 1, silent: 1, svr: 1 });
});

test("подписи: должности, участки, открытые ставки, процент норматива", () => {
  assert.equal(roleLabel("tp_candy"), "ТП кондитерка");
  assert.equal(roleLabel("svr"), "СВР");
  assert.equal(roleLabel("other"), "other");
  assert.equal(statOf(rows[0], "tp_twizos").cut, 6);
  assert.equal(regionsLabel(1), "1 участок");
  assert.equal(regionsLabel(3), "3 участка");
  assert.equal(regionsLabel(22), "22 участка");
  assert.equal(regionsLabel(8), "8 участков");
  assert.equal(openedLabel(["U01-K17"]), "Открыта 1 ставка: U01-K17");
  assert.equal(openedLabel(["U01-K17", "U01-K18"]), "Открыто 2 ставки: U01-K17, U01-K18");
  assert.equal(coverPct(158, 133), 84);
  assert.equal(coverPct(0, 3), null);
  assert.equal(coverPct(2, 3), 100);
});

test("у каждой надписи «Штата и норматива» есть перевод на узбекский", () => {
  const read = (path) => readFileSync(new URL(path, import.meta.url), "utf8");
  const dir = new URL("../i18n/uz/", import.meta.url);
  const keys = new Set();
  for (const file of readdirSync(dir).filter((f) => f.endsWith(".ts")))
    for (const m of readFileSync(new URL(file, dir), "utf8").matchAll(/^\s*"((?:[^"\\]|\\.)+)":/gm)) keys.add(m[1]);
  const page = read("../components/hr/org/Staffing.tsx");
  const lib = read("./hr-staffing.ts");
  const server = read("../../../backend/src/OneBase.Application/Hr/HrStaffingService.cs");
  const texts = [
    ...[page, read("../app/(app)/hr/org/staffing/page.tsx")].flatMap((src) => [...src.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1])),
    ...[...page.matchAll(/\blabel: "([^"]+)"/g)].map((m) => m[1]),
    // Строки помощников, которые проходят через t.
    ...[...lib.matchAll(/\bt\(\s*"((?:[^"\\]|\\.)+)"/g)].map((m) => m[1]),
    ...[...lib.matchAll(/pick\([^,]+, "([^"]+)", "([^"]+)", "([^"]+)"\)/g)].flatMap((m) => [m[1], m[2], m[3]]),
    ...[...lib.matchAll(/(?:svr|tp_candy|tp_twizos): "([^"]+)"/g)].map((m) => m[1]),
    // Ошибки сервера, которые видит пользователь.
    ...[...server.matchAll(/Field\w*Exception\(\$?"((?:[^"\\]|\\.)+)"\)/g)].map((m) => m[1].replace("{MaxNorm}", "{max}").replace("{MaxOpen}", "{max}")),
    // Подзаголовок HR передаётся в HrHeader строкой (переводит HrHeader), подписи меню — в sections.ts.
    "Норматив и ставки штатки по участкам · вакансии · ТП по факту из Linko",
    "Штат и норматив",
    "Штат",
    "норматив и ставки штатки по участкам, ТП по факту",
    // История узла «Оргструктуры».
    "Норматив ТП кондитерки {from} → {to}",
    "Норматив ТП Twizos {from} → {to}",
    "Открыты ставки · {role}: {codes}",
    "У региона есть ставки штатки («Штат и норматив») — регион со ставками удалить нельзя.",
    "У региона есть ставки штатки («Штат и норматив») — сделать его другим узлом нельзя.",
  ];
  assert.ok(texts.length > 70, `надписей найдено мало: ${texts.length}`);
  assert.deepEqual([...new Set(texts.filter((x) => /[А-Яа-яЁё]/.test(x) && !keys.has(x)))], []);
});
