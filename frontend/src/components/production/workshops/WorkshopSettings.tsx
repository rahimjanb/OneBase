"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { ChevronDown, ChevronUp, Factory, Loader2, Plus, Save, X } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import {
  defaultShiftHours,
  divisionChoices,
  mainDepartments,
  shiftTimes,
  weekdayShort,
  type PlanDivision,
  type WorkshopCreated,
  type WorkshopDirectory,
  type WorkshopView,
} from "@/lib/production-plan";
import type { WasteDirectory } from "@/lib/production-waste";
import { Label, card, field, primary, secondary } from "../ProdKit";
import { useAction } from "../plan/plan-kit";
import { WasteNorms } from "../waste/WasteNorms";
import { ProductionVerifix } from "./ProductionVerifix";

type Person = { id: string; name: string };
type Draft = {
  name: string;
  isActive: boolean;
  workDays: number[];
  shiftsPerDay: number;
  start: string;
  hours: number;
  masters: Person[];
  members: Person[];
  divisions: number[];
};

const draftOf = (w: WorkshopView): Draft => ({
  name: w.name,
  isActive: w.isWorkshop && w.isActive,
  workDays: w.workDays,
  shiftsPerDay: w.shiftsPerDay,
  start: w.firstShiftStart ?? "08:00",
  hours: w.shiftHours ?? defaultShiftHours(w.shiftsPerDay),
  masters: w.masters,
  members: w.members ?? [],
  divisions: w.divisionIds ?? [],
});
const ids = (people: Person[]) => people.map((m) => m.id).sort().join();
const same = (a: Draft, b: Draft) =>
  a.name.trim() === b.name.trim() &&
  a.isActive === b.isActive &&
  a.shiftsPerDay === b.shiftsPerDay &&
  a.start === b.start &&
  a.hours === b.hours &&
  [...a.workDays].sort().join() === [...b.workDays].sort().join() &&
  ids(a.masters) === ids(b.masters) &&
  ids(a.members) === ids(b.members) &&
  [...a.divisions].sort().join() === [...b.divisions].sort().join();

/** Рабочие дни словами: «Пн, Вт, Ср, Чт, Пт, Сб». */
const daysText = (days: number[], t: (s: string) => string) => [...days].sort().map((d) => t(weekdayShort[d - 1])).join(", ");

/**
 * «Настройки → Отделы → Производство → Цехи»: единственное место, где заводят и настраивают цехи. Цех — отдел OneBase: новый цех создаёт новый
 * отдел, существующий отдел можно сделать цехом. У цеха — название, действует ли, рабочие дни, смены и их время, мастера смены, сотрудники
 * цеха, подразделения Verifix (явка и подбор работников в сменах) и нормативы отходов. Отсюда берут цехи план, смены, отходы и права по цехам.
 * Ведёт начальник производства; нормативы отходов — и право «Производство: нормативы отходов»; остальные видят без правки. Над цехами —
 * «Работники производства в Verifix» (начальнику производства): из кого мастер набирает смену.
 */
export function WorkshopSettings({ focus }: { focus: string | null }) {
  const t = useT();
  const [dir, setDir] = useState<WorkshopDirectory | null>(null);
  const [waste, setWaste] = useState<WasteDirectory | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [open, setOpen] = useState<string | null>(focus);
  const [newName, setNewName] = useState("");
  // Номер обновления справочника: карточки цехов пересоздаются со свежими данными после сохранения.
  const [rev, setRev] = useState(0);
  const create = useAction();
  const enable = useAction();

  const loadWaste = useCallback(() => {
    bff<WasteDirectory>("production/waste")
      .then(setWaste)
      .catch(() => setWaste(null));
  }, []);
  useEffect(() => {
    let live = true;
    bff<WorkshopDirectory>("production/workshops")
      .then((d) => live && setDir(d))
      .catch((e) => live && setLoadError(e instanceof Error ? e.message : String(e)));
    loadWaste();
    return () => {
      live = false;
    };
  }, [loadWaste]);
  useEffect(() => {
    if (focus && dir) document.getElementById(`workshop-${focus}`)?.scrollIntoView({ block: "start" });
  }, [focus, dir]);

  const edit = dir?.canEdit ?? false;
  const shops = (dir?.items ?? []).filter((w) => w.isWorkshop);
  const others = (dir?.items ?? []).filter((w) => !w.isWorkshop && !mainDepartments.includes(w.code));
  const workshopCodes = useMemo(() => new Set((dir?.items ?? []).filter((w) => w.isWorkshop).map((w) => w.code)), [dir]);

  const saved = (next: WorkshopDirectory) => {
    setDir(next);
    setRev((r) => r + 1);
    loadWaste();
  };
  const createShop = () => {
    const name = newName.trim();
    if (name.length < 2) return create.setError(t("Назовите цех."));
    void create.run<WorkshopCreated>("production/workshops", "POST", { name }, (r) => {
      setNewName("");
      setOpen(r.departmentId);
      saved(r.directory);
    });
  };
  const makeShop = (w: WorkshopView) =>
    void enable.run<WorkshopDirectory>(
      `production/workshops/${w.departmentId}`,
      "PUT",
      { isActive: true, workDays: [1, 2, 3, 4, 5, 6], shiftsPerDay: 2, masterIds: [], firstShiftStart: "08:00", shiftHours: 12 },
      (next) => {
        setOpen(w.departmentId);
        saved(next);
      },
    );

  return (
    <>
      {dir?.divisions && edit && <ProductionVerifix key={`verifix-${rev}`} dir={dir} workshopCodes={workshopCodes} onSaved={saved} />}
      <section className={card} aria-labelledby="production-workshops" id="workshops">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 id="production-workshops" className="flex items-center gap-2 text-base font-semibold text-ink">
              <Factory className="size-4 text-ink-3" aria-hidden /> {t("Цехи")}
              {dir && <span className="font-normal tabular-nums text-ink-3">· {shops.length}</span>}
            </h2>
            <p className="mt-1 max-w-3xl text-sm text-ink-3">
              {t("Отсюда план, смены и отходы берут цехи, рабочие дни, время смен, мастеров, сотрудников и нормативы. Цех — отдел OneBase.")}
            </p>
          </div>
        </div>

        {edit && (
          <div className="mt-4 flex flex-wrap items-end gap-2 rounded-xl border border-dashed border-line p-3">
            <label className="block min-w-[240px] flex-1">
              <Label>{t("Новый цех")}</Label>
              <input
                value={newName}
                onChange={(e) => setNewName(e.target.value)}
                onKeyDown={(e) => e.key === "Enter" && createShop()}
                maxLength={100}
                placeholder={t("Например: Цех вафель")}
                className={field}
              />
            </label>
            <button type="button" onClick={createShop} disabled={create.busy} className={primary}>
              {create.busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Plus className="size-4" aria-hidden />} {t("Создать цех")}
            </button>
            <p className="basis-full text-xs text-ink-3">{t("Создаётся новый отдел OneBase и цех в нём: пн–сб, две смены с 08:00 — дальше настройте под цех.")}</p>
            <div className="basis-full">
              <ErrorNote text={create.error} />
            </div>
          </div>
        )}

        {dir === null && !loadError && (
          <p className="mt-4 flex items-center gap-2 text-sm text-ink-3">
            <Loader2 className="size-4 animate-spin" aria-hidden /> {t("Загружаем…")}
          </p>
        )}
        <ErrorNote text={loadError} />
        {dir && shops.length === 0 && <p className="mt-4 text-sm text-ink-2">{edit ? t("Цехов пока нет — создайте цех или сделайте цехом отдел ниже.") : t("Цехов пока нет.")}</p>}

        <ul className="mt-4 space-y-3">
          {dir &&
            shops.map((w) => (
              <WorkshopCard
                key={`${w.departmentId}-${rev}`}
                w={w}
                dir={dir}
                waste={waste}
                edit={edit}
                workshopCodes={workshopCodes}
                expanded={open === w.departmentId}
                onToggle={() => setOpen(open === w.departmentId ? null : w.departmentId)}
                onSaved={saved}
                onWasteSaved={loadWaste}
              />
            ))}
        </ul>

        {edit && others.length > 0 && (
          <details className="mt-4 rounded-xl border border-line p-3">
            <summary className="cursor-pointer text-sm font-medium text-ink-2">
              {t("Другие отделы")} <span className="text-ink-3">· {others.length}</span>
            </summary>
            <p className="mt-2 text-xs text-ink-3">{t("Отдел, который уже есть в OneBase, можно сделать цехом — его люди и подразделения Verifix сохранятся.")}</p>
            <ul className="mt-2 divide-y divide-line">
              {others.map((w) => (
                <li key={w.departmentId} className="flex flex-wrap items-center justify-between gap-2 py-2">
                  <span className="min-w-0">
                    <span className="block text-sm text-ink">{w.name}</span>
                    <span className="block text-xs text-ink-3">
                      {w.code}
                      {w.staff.length > 0 && ` · ${t("пользователей: {n}", { n: w.staff.length })}`}
                    </span>
                  </span>
                  <button type="button" onClick={() => makeShop(w)} disabled={enable.busy} className={secondary}>
                    <Factory className="size-4" aria-hidden /> {t("Сделать цехом")}
                  </button>
                </li>
              ))}
            </ul>
            <ErrorNote text={enable.error} />
          </details>
        )}
      </section>
    </>
  );
}

/** Цех: свёрнутым — главное одной строкой; развёрнутым — настройки (начальнику производства) и нормативы отходов. */
function WorkshopCard({
  w,
  dir,
  waste,
  edit,
  workshopCodes,
  expanded,
  onToggle,
  onSaved,
  onWasteSaved,
}: {
  w: WorkshopView;
  dir: WorkshopDirectory;
  waste: WasteDirectory | null;
  edit: boolean;
  workshopCodes: ReadonlySet<string>;
  expanded: boolean;
  onToggle: () => void;
  onSaved: (next: WorkshopDirectory) => void;
  onWasteSaved: () => void;
}) {
  const t = useT();
  const [d, setD] = useState<Draft>(() => draftOf(w));
  const { busy, error, setError, run } = useAction();
  const patch = (value: Partial<Draft>) => setD((x) => ({ ...x, ...value }));
  const dirty = !same(d, draftOf(w));
  const shop = waste?.workshops.find((x) => x.departmentId === w.departmentId) ?? null;
  const times = shiftTimes(d.start, d.shiftsPerDay, d.hours);
  const main = mainDepartments.includes(w.code);

  // Сначала сотрудники самого отдела, затем остальные с доступом к «Производству»; человек — либо мастер, либо сотрудник цеха.
  const candidates = [...w.staff, ...dir.people.filter((p) => !w.staff.some((x) => x.id === p.id))];
  const free = candidates.filter((p) => !d.masters.some((m) => m.id === p.id) && !d.members.some((m) => m.id === p.id));
  const divisions = dir.divisions ?? [];
  const byId = new Map(divisions.map((v) => [v.id, v]));
  const choices = divisionChoices(divisions, w.code, workshopCodes).filter((v) => !d.divisions.includes(v.id));

  const save = () => {
    if (d.name.trim().length < 2) return setError(t("Назовите цех."));
    if (d.workDays.length === 0) return setError(t("Отметьте рабочие дни цеха «{name}».", { name: d.name }));
    if (!/^\d{2}:\d{2}$/.test(d.start)) return setError(t("Начало первой смены — время «ЧЧ:ММ»."));
    void run<WorkshopDirectory>(
      `production/workshops/${w.departmentId}`,
      "PUT",
      {
        isActive: d.isActive,
        workDays: [...d.workDays].sort(),
        shiftsPerDay: d.shiftsPerDay,
        masterIds: d.masters.map((m) => m.id),
        firstShiftStart: d.start,
        shiftHours: d.hours,
        memberIds: d.members.map((m) => m.id),
        name: main ? null : d.name.trim(),
        divisionIds: dir.divisions ? d.divisions : null,
      },
      onSaved,
    );
  };

  return (
    <li id={`workshop-${w.departmentId}`} className={`scroll-mt-4 rounded-xl border p-3 ${w.isActive ? "border-line" : "border-dashed border-line"}`}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-2 font-medium text-ink">
            {w.name}
            <span className={`rounded-full px-2 py-0.5 text-[11px] font-semibold ${w.isActive ? "bg-ok/15 text-ok" : "bg-muted text-ink-3"}`}>
              {w.isActive ? t("Действует") : t("Выключен")}
            </span>
          </p>
          <p className="mt-0.5 text-xs text-ink-3">
            {w.code} · {daysText(w.workDays, t)} · {t("смен в день: {n}", { n: w.shiftsPerDay })} ({shiftTimes(w.firstShiftStart ?? "08:00", w.shiftsPerDay, w.shiftHours ?? defaultShiftHours(w.shiftsPerDay)).join(", ")})
          </p>
          <p className="text-xs text-ink-3">
            {t("мастеров: {n}", { n: w.masters.length })} · {t("сотрудников цеха: {n}", { n: (w.members ?? []).length })}
            {w.verifixEmployees != null && ` · ${t("в Verifix: {n}", { n: w.verifixEmployees })}`}
            {shop && ` · ${t("категорий отходов: {n}", { n: shop.categories.filter((c) => c.isActive).length })}`}
          </p>
        </div>
        <button type="button" onClick={onToggle} aria-expanded={expanded} className={secondary}>
          {expanded ? <ChevronUp className="size-4" aria-hidden /> : <ChevronDown className="size-4" aria-hidden />}
          {expanded ? t("Свернуть") : edit ? t("Настроить") : t("Подробнее")}
        </button>
      </div>

      {expanded && (
        <div className="mt-3 space-y-4 border-t border-line pt-3">
          <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
            <label className="block sm:col-span-2">
              <Label>{t("Название цеха")}</Label>
              <input value={d.name} disabled={!edit || main} onChange={(e) => patch({ name: e.target.value })} maxLength={100} className={field} />
              {main && <span className="mt-1 block text-xs text-ink-3">{t("Основные отделы компании здесь не переименовываются.")}</span>}
            </label>
            <label className="inline-flex items-center gap-2 self-end pb-2 text-sm text-ink">
              <input type="checkbox" checked={d.isActive} disabled={!edit} onChange={(e) => patch({ isActive: e.target.checked })} className="size-4 accent-[var(--color-accent)]" />
              {t("Цех действует — планируется и открывает смены")}
            </label>
          </div>

          <div className="grid gap-3 sm:grid-cols-[auto_auto_auto_auto] sm:items-start">
            <fieldset>
              <legend className="mb-1 text-xs text-ink-3">{t("Рабочие дни")}</legend>
              <div className="flex gap-1">
                {weekdayShort.map((label, i) => {
                  const on = d.workDays.includes(i + 1);
                  return (
                    <button
                      key={label}
                      type="button"
                      disabled={!edit}
                      aria-pressed={on}
                      onClick={() => patch({ workDays: on ? d.workDays.filter((x) => x !== i + 1) : [...d.workDays, i + 1] })}
                      className={`h-8 w-9 rounded-md border text-xs ${on ? "border-accent bg-accent-soft font-semibold text-ink" : "border-line text-ink-3"} disabled:cursor-default`}
                    >
                      {t(label)}
                    </button>
                  );
                })}
              </div>
            </fieldset>
            <label>
              <span className="mb-1 block text-xs text-ink-3">{t("Смен в день")}</span>
              <select
                value={d.shiftsPerDay}
                disabled={!edit}
                onChange={(e) => {
                  const n = Number(e.target.value);
                  patch({ shiftsPerDay: n, hours: Math.min(d.hours, Math.floor(24 / n)) });
                }}
                className={`${field} h-8 w-20 py-0`}
              >
                {[1, 2, 3, 4].map((n) => (
                  <option key={n} value={n}>
                    {n}
                  </option>
                ))}
              </select>
            </label>
            <label>
              <span className="mb-1 block text-xs text-ink-3">{t("Начало 1-й смены")}</span>
              <input type="time" value={d.start} disabled={!edit} onChange={(e) => patch({ start: e.target.value })} className={`${field} h-8 w-28 py-0`} />
            </label>
            <label>
              <span className="mb-1 block text-xs text-ink-3">{t("Часов в смене")}</span>
              <select value={d.hours} disabled={!edit} onChange={(e) => patch({ hours: Number(e.target.value) })} className={`${field} h-8 w-20 py-0`}>
                {Array.from({ length: Math.floor(24 / d.shiftsPerDay) }, (_, i) => i + 1).map((n) => (
                  <option key={n} value={n}>
                    {n}
                  </option>
                ))}
              </select>
            </label>
          </div>
          <p className="text-xs text-ink-2">
            {t("Время смен")}: {times.map((x, i) => `${t("{n}-я", { n: i + 1 })} ${x}`).join(" · ")}
          </p>

          <div className="grid gap-4 lg:grid-cols-2">
            <People
              label={t("Мастера смены")}
              hint={t("Открывают и закрывают смены цеха, делят день по сменам, предлагают изменения плана.")}
              empty={t("не назначены")}
              people={d.masters}
              free={free}
              edit={edit}
              add={t("+ мастер")}
              addLabel={t("Добавить мастера")}
              onChange={(masters) => patch({ masters })}
            />
            <People
              label={t("Сотрудники цеха")}
              hint={t("Закреплённые за цехом видят и работают только в своих цехах: план, смены, задания, качество, отходы.")}
              empty={t("не закреплены")}
              people={d.members}
              free={free}
              edit={edit}
              add={t("+ сотрудник")}
              addLabel={t("Закрепить сотрудника за цехом")}
              onChange={(members) => patch({ members })}
            />
          </div>
          {w.heads.length > 0 && <p className="text-xs text-ink-3">{t("Руководитель отдела цеха — мастер без назначения: {names}", { names: w.heads.map((h) => h.name).join(", ") })}</p>}
          {edit && (
            <p className="text-xs text-ink-3">
              {t("В списках — сотрудники отдела цеха и все, у кого есть доступ к «Производству». Нет нужного человека — администратор выдаёт ему роль «Мастер смены» или «Работник производства» в «Настройки → Пользователи».")}
            </p>
          )}

          {dir.divisions && (
            <Divisions
              selected={d.divisions.map((id) => byId.get(id)).filter((v): v is PlanDivision => !!v)}
              choices={choices}
              code={w.code}
              edit={edit}
              total={w.verifixEmployees ?? null}
              onChange={(divisions) => patch({ divisions })}
              all={divisions}
            />
          )}

          {edit && (dirty || error) && (
            <div className="flex flex-wrap items-center justify-end gap-2">
              <div className="mr-auto">
                <ErrorNote text={error} />
              </div>
              {dirty && (
                <button type="button" onClick={() => setD(draftOf(w))} disabled={busy} className={secondary}>
                  <X className="size-4" aria-hidden /> {t("Отменить изменения")}
                </button>
              )}
              <button type="button" onClick={save} disabled={busy || !dirty} className={primary}>
                {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Save className="size-4" aria-hidden />} {t("Сохранить цех")}
              </button>
            </div>
          )}

          <div className="rounded-xl border border-line p-3">
            {shop && waste ? (
              <WasteNorms shop={shop} data={waste} edit={waste.canEdit} onSaved={onWasteSaved} framed={false} />
            ) : (
              <p className="text-sm text-ink-3">{w.isActive ? t("Нормативы отходов загружаются…") : t("Нормативы отходов — у действующего цеха.")}</p>
            )}
          </div>
        </div>
      )}
    </li>
  );
}

/** Подразделения Verifix цеха: по ним смены показывают явку по табелю и предлагают работников цеха. */
function Divisions({
  selected,
  choices,
  code,
  edit,
  total,
  all,
  onChange,
}: {
  selected: PlanDivision[];
  choices: PlanDivision[];
  code: string;
  edit: boolean;
  total: number | null;
  all: PlanDivision[];
  onChange: (ids: number[]) => void;
}) {
  const t = useT();
  const ids = selected.map((v) => v.id);
  return (
    <div>
      <span className="mb-1 block text-xs text-ink-3">
        {t("Подразделения Verifix")}
        {total != null && ` · ${t("работают: {n}", { n: total })}`}
      </span>
      <span className="mb-1 block text-xs text-ink-3">
        {t("По ним смены показывают явку по табелю и первыми предлагают работников цеха — в смену ставят сотрудников Verifix; дочерние подразделения входят сами.")}
      </span>
      {all.length === 0 ? (
        <p className="text-sm text-ink-3">{t("Справочники Verifix ещё не загружены — подразделения появятся после синхронизации Verifix.")}</p>
      ) : (
        <div className="flex flex-wrap items-center gap-1.5">
          {selected.length === 0 && !edit && <span className="text-sm text-ink-3">{t("не привязаны")}</span>}
          {selected.map((v) => (
            <span key={v.id} className="inline-flex items-center gap-1 rounded-md bg-muted px-2 py-1 text-xs text-ink">
              {v.name} <span className="text-ink-3">· {v.employees}</span>
              {edit && (
                <button type="button" onClick={() => onChange(ids.filter((x) => x !== v.id))} aria-label={t("Убрать")} className="text-ink-3 hover:text-bad">
                  <X className="size-3" aria-hidden />
                </button>
              )}
            </span>
          ))}
          {edit && choices.length > 0 && (
            <select
              value=""
              onChange={(e) => e.target.value && onChange([...ids, Number(e.target.value)])}
              className={`${field} h-8 w-auto max-w-[320px] py-0 text-xs`}
              aria-label={t("Привязать подразделение Verifix")}
            >
              <option value="">{t("+ подразделение")}</option>
              {choices.map((v) => (
                <option key={v.id} value={v.id}>
                  {v.departmentCode && v.departmentCode !== code ? t("{name} — сейчас у «{shop}»", { name: v.name, shop: v.departmentName ?? v.departmentCode }) : v.name}
                </option>
              ))}
            </select>
          )}
        </div>
      )}
    </div>
  );
}

/** Люди цеха чипами: убрать — крестик, добавить — список свободных (не мастер и не сотрудник этого цеха). */
function People({
  label,
  hint,
  empty,
  people,
  free,
  edit,
  add,
  addLabel,
  onChange,
}: {
  label: string;
  hint?: string;
  empty: string;
  people: Person[];
  free: Person[];
  edit: boolean;
  add: string;
  addLabel: string;
  onChange: (people: Person[]) => void;
}) {
  const t = useT();
  return (
    <div>
      <span className="mb-1 block text-xs text-ink-3">{label}</span>
      {hint && <span className="mb-1 block text-xs text-ink-3">{hint}</span>}
      <div className="flex flex-wrap items-center gap-1.5">
        {people.length === 0 && !edit && <span className="text-sm text-ink-3">{empty}</span>}
        {people.map((m) => (
          <span key={m.id} className="inline-flex items-center gap-1 rounded-md bg-muted px-2 py-1 text-xs text-ink">
            {m.name}
            {edit && (
              <button type="button" onClick={() => onChange(people.filter((x) => x.id !== m.id))} aria-label={t("Убрать")} className="text-ink-3 hover:text-bad">
                <X className="size-3" aria-hidden />
              </button>
            )}
          </span>
        ))}
        {edit && free.length > 0 && (
          <select
            value=""
            onChange={(e) => {
              const p = free.find((x) => x.id === e.target.value);
              if (p) onChange([...people, p]);
            }}
            className={`${field} h-8 w-auto py-0 text-xs`}
            aria-label={addLabel}
          >
            <option value="">{add}</option>
            {free.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        )}
      </div>
    </div>
  );
}
