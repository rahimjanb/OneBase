"use client";

import { useState } from "react";
import { Link2, Loader2, Save, UsersRound, X } from "lucide-react";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import {
  divisionTotal,
  productionDivisionChoices,
  productionDepartment,
  productionDivisionSuggestion,
  type PlanDivision,
  type WorkshopDirectory,
} from "@/lib/production-plan";
import { card, field, primary, secondary } from "../ProdKit";
import { useAction } from "../plan/plan-kit";

/**
 * «Настройки производства → Работники производства в Verifix»: из кого мастер набирает смену. Это работающие сотрудники Verifix из подразделений,
 * привязанных ко всему отделу «Производство» (например, корневое «Производство» со всеми участками), и из подразделений цехов — с дочерними.
 * Пользователи OneBase без сотрудника Verifix в смену не попадают. Ведёт начальник производства; подразделения цехов — в карточке цеха.
 */
export function ProductionVerifix({
  dir,
  workshopCodes,
  onSaved,
}: {
  dir: WorkshopDirectory;
  workshopCodes: ReadonlySet<string>;
  onSaved: (next: WorkshopDirectory) => void;
}) {
  const t = useT();
  const all = dir.divisions ?? [];
  const initial = dir.productionDivisionIds ?? [];
  const [ids, setIds] = useState<number[]>(initial);
  const { busy, error, run } = useAction();
  const byId = new Map(all.map((v) => [v.id, v]));
  const dirty = [...ids].sort().join() !== [...initial].sort().join();
  const choices = productionDivisionChoices(all).filter((v) => !ids.includes(v.id));
  const suggestion = initial.length === 0 && ids.length === 0 ? productionDivisionSuggestion(all) : null;
  const viaShops = all.filter((v) => v.departmentCode !== null && workshopCodes.has(v.departmentCode));
  const total = dir.productionEmployees ?? 0;
  const selected = ids.map((id) => byId.get(id)).filter((v): v is PlanDivision => !!v);
  // Дочернее подразделение другого отдела (не производства и не цеха) в производство не входит — и в число тоже.
  const inProduction = (d: PlanDivision) => d.departmentCode === null || d.departmentCode === productionDepartment || workshopCodes.has(d.departmentCode);
  const count = (id: number) => divisionTotal(all, id, inProduction);
  const save = () => void run<WorkshopDirectory>("production/workshops/verifix", "PUT", { divisionIds: ids }, onSaved);

  return (
    <section className={card} aria-labelledby="production-verifix" id="production-verifix">
      <h2 id="production-verifix" className="flex items-center gap-2 text-base font-semibold text-ink">
        <UsersRound className="size-4 text-ink-3" aria-hidden /> {t("Работники производства в Verifix")}
        <span className="font-normal tabular-nums text-ink-3">· {total}</span>
      </h2>
      <p className="mt-1 max-w-3xl text-sm text-ink-3">
        {t("В смену мастер ставит только работающих сотрудников Verifix из этих подразделений и из подразделений цехов — с дочерними. Пользователи OneBase без Verifix в смену не попадают.")}
      </p>

      {all.length === 0 ? (
        <p className="mt-3 text-sm text-ink-3">{t("Справочники Verifix ещё не загружены — подразделения появятся после синхронизации Verifix.")}</p>
      ) : (
        <div className="mt-3 space-y-3">
          <div>
            <span className="mb-1 block text-xs text-ink-3">{t("Подразделения отдела «Производство»")}</span>
            <div className="flex flex-wrap items-center gap-1.5">
              {selected.length === 0 && <span className="text-sm text-ink-3">{t("не привязаны")}</span>}
              {selected.map((v) => (
                <span key={v.id} className="inline-flex items-center gap-1 rounded-md bg-muted px-2 py-1 text-xs text-ink">
                  {v.name} <span className="tabular-nums text-ink-3">· {count(v.id)}</span>
                  <button type="button" onClick={() => setIds(ids.filter((x) => x !== v.id))} aria-label={t("Убрать")} className="text-ink-3 hover:text-bad">
                    <X className="size-3" aria-hidden />
                  </button>
                </span>
              ))}
              {choices.length > 0 && (
                <select
                  value=""
                  onChange={(e) => e.target.value && setIds([...ids, Number(e.target.value)])}
                  className={`${field} h-8 w-auto max-w-[320px] py-0 text-xs`}
                  aria-label={t("Привязать подразделение Verifix к производству")}
                >
                  <option value="">{t("+ подразделение")}</option>
                  {choices.map((v) => (
                    <option key={v.id} value={v.id}>
                      {v.name} · {count(v.id)}
                    </option>
                  ))}
                </select>
              )}
              {suggestion && (
                <button type="button" onClick={() => setIds([suggestion.id])} className={`${secondary} h-8 px-2.5 text-xs`}>
                  <Link2 className="size-3.5" aria-hidden /> {t("Привязать «{name}» · {n}", { name: suggestion.name, n: count(suggestion.id) })}
                </button>
              )}
            </div>
            <span className="mt-1 block text-xs text-ink-3">{t("Дочерние подразделения входят сами. Число — работающих вместе с дочерними.")}</span>
          </div>

          <div>
            <span className="mb-1 block text-xs text-ink-3">{t("Через цехи")}</span>
            {viaShops.length === 0 ? (
              <span className="text-sm text-ink-3">{t("У цехов подразделения не привязаны — это делается в карточке цеха ниже.")}</span>
            ) : (
              <div className="flex flex-wrap gap-1.5">
                {viaShops.map((v) => (
                  <span key={v.id} className="inline-flex items-center gap-1 rounded-md border border-line px-2 py-1 text-xs text-ink">
                    {v.name} <span className="tabular-nums text-ink-3">· {count(v.id)}</span>
                    <span className="text-ink-3">→ {v.departmentName ?? v.departmentCode}</span>
                  </span>
                ))}
              </div>
            )}
          </div>

          {total === 0 && !dirty && (
            <p className="text-sm font-medium text-warn">{t("В производстве пока никого — мастерам некого ставить в смену. Привяжите подразделения.")}</p>
          )}

          {(dirty || error) && (
            <div className="flex flex-wrap items-center justify-end gap-2">
              <div className="mr-auto">
                <ErrorNote text={error} />
              </div>
              {dirty && (
                <button type="button" onClick={() => setIds(initial)} disabled={busy} className={secondary}>
                  <X className="size-4" aria-hidden /> {t("Отменить изменения")}
                </button>
              )}
              <button type="button" onClick={save} disabled={busy || !dirty} className={primary}>
                {busy ? <Loader2 className="size-4 animate-spin" aria-hidden /> : <Save className="size-4" aria-hidden />} {t("Сохранить")}
              </button>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
