// «Открытые резюме» (lib/open-resumes.ts): node --test src/lib/open-resumes.test.mjs.
import assert from "node:assert/strict";
import { test } from "node:test";
import {
  activeFilters,
  addSkills,
  commentMeta,
  EMPTY_FILTERS,
  experienceRange,
  experienceShort,
  feedSummary,
  filtersFromParams,
  filtersToParams,
  hhFormFrom,
  hhFormReady,
  hhGate,
  hhResultTone,
  hhSearchBody,
  primaryCallNotice,
  primaryCallVacancy,
  removeSkill,
  resumeQuery,
  skillSuggestions,
} from "./open-resumes.ts";

test("чипы стажа → месяцы для поиска по базе", () => {
  assert.deepEqual(experienceRange(""), { min: null, max: null });
  assert.deepEqual(experienceRange("none"), { min: null, max: 11 });
  assert.deepEqual(experienceRange("1"), { min: 12, max: null });
  assert.deepEqual(experienceRange("3"), { min: 36, max: null });
  assert.deepEqual(experienceRange("6"), { min: 72, max: null });
});

test("навыки: через запятую, без пустых и повторов без учёта регистра, не больше 10", () => {
  assert.deepEqual(addSkills([], " 1С , Excel,,excel; продажи "), ["1С", "Excel", "продажи"]);
  assert.deepEqual(addSkills(["Excel"], "EXCEL"), ["Excel"]);
  assert.equal(addSkills([], Array.from({ length: 15 }, (_, i) => `s${i}`).join(",")).length, 10);
  assert.deepEqual(removeSkill(["1С", "Excel"], "excel"), ["1С"]);
  assert.deepEqual(skillSuggestions(["Excel", "1С", "Продажи"], ["excel"], ""), ["1С", "Продажи"]);
  assert.deepEqual(skillSuggestions(["Excel", "1С", "Продажи"], [], "прод"), ["Продажи"]);
});

test("запрос к API: стаж в месяцах, навыки повтором, пустое не уходит", () => {
  const q = resumeQuery({ ...EMPTY_FILTERS, q: " склад ", experience: "3", skills: ["1С", "Excel"], region: "Ташкент", onlySaved: true, page: 2 });
  const p = new URLSearchParams(q.slice(1));
  assert.equal(p.get("q"), "склад");
  assert.equal(p.get("minExperience"), "36");
  assert.equal(p.get("maxExperience"), null);
  assert.deepEqual(p.getAll("skills"), ["1С", "Excel"]);
  assert.equal(p.get("region"), "Ташкент");
  assert.equal(p.get("onlySaved"), "true");
  assert.equal(p.get("page"), "2");
  assert.equal(p.get("pageSize"), "30");
  assert.equal(p.get("position"), null);
  assert.equal(p.get("sort"), null);
  assert.equal(new URLSearchParams(resumeQuery({ ...EMPTY_FILTERS, experience: "none" }).slice(1)).get("maxExperience"), "11");
});

test("фильтры ⇄ адрес страницы: туда и обратно без потерь, мусор отбрасывается", () => {
  const f = { ...EMPTY_FILTERS, q: "водитель", position: "Экспедитор", experience: "1", region: "Ташкент", district: "Чиланзар", skills: ["B", "C"], onlySaved: true, source: "hh", sort: "experience", page: 3 };
  const url = filtersToParams(f);
  assert.deepEqual(filtersFromParams(new URLSearchParams(url.slice(1))), f);
  assert.equal(filtersToParams(EMPTY_FILTERS), "");
  assert.equal(filtersToParams(EMPTY_FILTERS, "hh"), "?tab=hh");
  const bad = filtersFromParams(new URLSearchParams("exp=42&sort=drop&page=-1"));
  assert.equal(bad.experience, "");
  assert.equal(bad.sort, "activity");
  assert.equal(bad.page, 1);
});

test("«Контакты открыты» (28.12): из HeadHunter AI Search по ?contacts=1, в запрос — contacts=true, считается фильтром", () => {
  const f = filtersFromParams(new URLSearchParams("contacts=1"));
  assert.equal(f.contacts, true);
  assert.equal(filtersToParams(f), "?contacts=1");
  assert.match(resumeQuery(f), /[?&]contacts=true(&|$)/);
  assert.doesNotMatch(resumeQuery(EMPTY_FILTERS), /contacts=/);
  assert.equal(activeFilters(f), 1);
  assert.equal(filtersFromParams(new URLSearchParams("contacts=yes")).contacts, false);
});

test("счётчик фильтров: сортировка и страница не считаются", () => {
  assert.equal(activeFilters(EMPTY_FILTERS), 0);
  assert.equal(activeFilters({ ...EMPTY_FILTERS, sort: "name", page: 4 }), 0);
  assert.equal(activeFilters({ ...EMPTY_FILTERS, q: "x", skills: ["a", "b"], onlySaved: true }), 3);
});

test("поиск HH: пустые поля — null, нужен хотя бы один текст", () => {
  const form = hhFormFrom({ ...EMPTY_FILTERS, q: " ", position: "Кладовщик", experience: "6", district: "Юнусабад" });
  assert.equal(hhFormReady(form), true);
  assert.deepEqual(hhSearchBody(form, 2), {
    keywords: null,
    position: "Кладовщик",
    skills: null,
    experience: "6",
    region: null,
    district: "Юнусабад",
    vacancyId: null,
    page: 2,
  });
  assert.equal(hhFormReady(hhFormFrom(EMPTY_FILTERS)), false);
  assert.equal(hhFormReady({ ...hhFormFrom(EMPTY_FILTERS), skills: ["1С"] }), true);
});

test("состояние HH: не подключён, нет доступа, лимит, только просмотр", () => {
  const ok = { connected: true, enabled: true, canSearch: true, searchesLeftToday: 5, canManage: true, message: null };
  assert.deepEqual(hhGate(ok), { ok: true });
  assert.equal(hhGate({ ...ok, connected: false }).reason, "not_connected");
  assert.equal(hhGate({ ...ok, enabled: false, message: "HH.uz выключен" }).message, "HH.uz выключен");
  assert.equal(hhGate({ ...ok, canSearch: false }).reason, "no_access");
  assert.deepEqual(hhGate({ ...ok, canSearch: null }), { ok: true });
  assert.equal(hhGate({ ...ok, searchesLeftToday: 0 }).reason, "quota");
  assert.equal(hhGate({ ...ok, canManage: false }).reason, "read_only");
  assert.equal(hhResultTone("ok"), "ok");
  assert.equal(hhResultTone("failed"), "bad");
  assert.equal(hhResultTone("blocked"), "warn");
});

test("стаж и «кто изменил» комментарий", () => {
  assert.equal(experienceShort(null), null);
  assert.deepEqual(experienceShort(0), { key: "без опыта" });
  assert.deepEqual(experienceShort(50), { key: "{y} г. {m} мес.", vars: { y: 4, m: 2 } });
  assert.deepEqual(experienceShort(24), { key: "{y} г.", vars: { y: 2 } });
  assert.deepEqual(experienceShort(7), { key: "{m} мес.", vars: { m: 7 } });
  assert.equal(commentMeta(null, "Алия"), null);
  assert.equal(commentMeta("2026-12-21T10:00:00Z", "Алия").key, "изменил {who}, {date}");
  assert.equal(commentMeta("2026-12-21T10:00:00Z", "Алия").vars.who, "Алия");
  assert.equal(commentMeta("2026-12-21T10:00:00Z", null).key, "изменён {date}");
});

test("первичный звонок: вакансия по умолчанию и итог", () => {
  const open = [{ id: "a" }, { id: "b" }];
  assert.equal(primaryCallVacancy("b", open), "b");
  assert.equal(primaryCallVacancy("closed", open), "");
  assert.equal(primaryCallVacancy(null, [{ id: "only" }]), "only");
  assert.equal(primaryCallVacancy(null, []), "");
  const created = primaryCallNotice({ addedToBase: true, applicationCreated: true, reopened: false, alreadyRecorded: false });
  assert.equal(created.length, 2);
  assert.match(created[1], /Kanban «Кандидаты → HeadHunter»/);
  assert.match(primaryCallNotice({ addedToBase: false, applicationCreated: false, reopened: true, alreadyRecorded: false })[0], /возвращён в работу/);
  assert.match(primaryCallNotice({ addedToBase: false, applicationCreated: false, reopened: false, alreadyRecorded: true })[0], /уже отмечен/);
});

test("лента комментариев: в строке — сколько живых и последний живой", () => {
  assert.deepEqual(feedSummary([]), { count: 0, last: null });
  const rows = [
    { author: "Анна", text: "Перезвонить в январе", createdAt: "2026-12-27T09:00:00Z", deleted: false },
    { author: "Олег", text: "Сильная в переговорах", createdAt: "2026-12-27T10:00:00Z", deleted: false, vacancy: "Торговый представитель" },
    { author: "Анна", text: "", createdAt: "2026-12-27T11:00:00Z", deleted: true },
  ];
  assert.deepEqual(feedSummary(rows), {
    count: 2,
    last: { author: "Олег", text: "Сильная в переговорах", at: "2026-12-27T10:00:00Z", vacancy: "Торговый представитель" },
  });
});
