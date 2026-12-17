"use client";

import { useEffect, useMemo, useState } from "react";
import { Users } from "lucide-react";
import { button } from "@/components/ai/form";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";

type Person = { id: string; name: string };
/** Регион текущего месяца (как команды автоотчётов): его супервайзеры и ТП Linko. */
type TeamOption = { id: string; name: string; supervisors: Person[]; agents: Person[] };

/** Команда СВР из окна пользователя: self — он сам в Linko ("" — не выбран), team — отмеченные ТП. null — ещё не загружено. */
export type SalesTeamValue = { self: string; team: string[] };

/**
 * Команда «Супервайзера продаж» в окне пользователя (необязательно): кто он в Linko (его KPI) и его ТП галочками — по регионам, выбранным
 * выше. Ни одного ТП не отмечено — он видит всех ТП своих регионов, как раньше; отмечены — только их (и себя): их продажи, точки и KPI, а
 * регионы целиком ему закрыты. В регионе с двумя супервайзерами (Ташкент) так у каждого свои ТП. Сотрудник Linko — только за одним
 * пользователем, это проверяет сервер.
 */
export function SalesTeamPicker({
  userId,
  regionIds,
  value,
  onChange,
}: {
  userId: string | null;
  regionIds: string[];
  value: SalesTeamValue | null;
  onChange: (v: SalesTeamValue) => void;
}) {
  const t = useT();
  const [teams, setTeams] = useState<TeamOption[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  /** Текущая команда не загрузилась: value остаётся null — окно не присылает команду, сервер оставляет прежнюю (не «пустую»). */
  const [loadError, setLoadError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let live = true;
    bff<TeamOption[]>("users/sales-scope/teams")
      .then((o) => live && setTeams(o))
      .catch((e: Error) => live && setError(e.message));
    return () => {
      live = false;
    };
  }, []);

  // Текущая команда пользователя — один раз при открытии. Ошибка — не «пустая команда»: иначе сохранение окна сняло бы команду и сотрудника
  // Linko, и СВР увидел бы регионы целиком.
  useEffect(() => {
    if (value !== null) return;
    if (!userId) {
      onChange({ self: "", team: [] });
      return;
    }
    let live = true;
    bff<{ level: string | null; agentId: number | null; teamIds?: number[] | null }>(`users/${userId}/sales-scope`)
      .then(
        (v) =>
          live &&
          onChange(
            v.level === "Supervisor"
              ? { self: v.agentId != null ? String(v.agentId) : "", team: (v.teamIds ?? []).map(String) }
              : { self: "", team: [] },
          ),
      )
      .catch((e: Error) => live && setLoadError(e.message));
    return () => {
      live = false;
    };
  }, [userId, value, onChange, attempt]);

  // Регионы, выбранные выше, — в порядке списка; супервайзеры — сначала этих регионов, потом остальные (СВР мог работать в другом).
  const shown = useMemo(() => (teams ?? []).filter((x) => regionIds.includes(x.id)), [teams, regionIds]);
  const supervisors = useMemo(() => {
    const seen = new Set<string>();
    const list: (Person & { region: string })[] = [];
    for (const x of [...shown, ...(teams ?? []).filter((y) => !regionIds.includes(y.id))]) {
      for (const s of x.supervisors) {
        if (seen.has(s.id)) continue;
        seen.add(s.id);
        list.push({ ...s, region: x.name });
      }
    }
    return list;
  }, [shown, teams, regionIds]);
  const names = useMemo(() => new Map((teams ?? []).flatMap((x) => x.agents.map((a) => [a.id, a.name] as const))), [teams]);

  if (loadError) {
    return (
      <fieldset className="space-y-2 rounded-xl border border-line p-3">
        <legend className="flex items-center gap-1.5 px-1 text-sm font-medium text-ink">
          <Users className="size-4 text-ink-3" aria-hidden />
          {t("Команда супервайзера")}
        </legend>
        <p className="text-sm text-bad" role="alert">
          {t("Не удалось загрузить команду супервайзера: {error}", { error: t(loadError) })}
        </p>
        <p className="text-xs text-ink-3">{t("При сохранении окна команда и сотрудник Linko останутся прежними.")}</p>
        <button
          type="button"
          onClick={() => {
            setLoadError(null);
            setAttempt((n) => n + 1);
          }}
          className={button}
        >
          {t("Повторить")}
        </button>
      </fieldset>
    );
  }
  if (error) return <p className="text-sm text-bad">{t(error)}</p>;
  if (teams === null || value === null) {
    return (
      <fieldset className="rounded-xl border border-line p-3">
        <p className="text-sm text-ink-3">{t("Загрузка…")}</p>
      </fieldset>
    );
  }

  const chosen = new Set(value.team);
  const listed = new Set(shown.flatMap((x) => x.agents.map((a) => a.id)));
  // Отмеченные ТП вне выбранных регионов (перевели в другой регион или регион сняли) — отдельно, чтобы их было видно и можно было снять.
  const outside = value.team.filter((id) => !listed.has(id));
  const toggle = (id: string, on: boolean) => onChange({ ...value, team: on ? [...value.team.filter((x) => x !== id), id] : value.team.filter((x) => x !== id) });
  const toggleAll = (ids: string[], on: boolean) =>
    onChange({ ...value, team: on ? [...new Set([...value.team, ...ids])] : value.team.filter((x) => !ids.includes(x)) });

  return (
    <fieldset className="space-y-3 rounded-xl border border-line p-3">
      <legend className="flex items-center gap-1.5 px-1 text-sm font-medium text-ink">
        <Users className="size-4 text-ink-3" aria-hidden />
        {t("Команда супервайзера")}
      </legend>
      <p className="text-xs text-ink-3">
        {t(
          "Не отмечено ни одного ТП — супервайзер видит всех ТП своих регионов. Отмеченные — видит только их: их продажи, точки и KPI; регионы целиком ему закрыты. Главная страница супервайзера — «Моя команда».",
        )}
      </p>

      <label className="block space-y-1 text-sm">
        <span className="text-ink-2">{t("Супервайзер в Linko")}</span>
        <select
          value={value.self}
          onChange={(e) => onChange({ ...value, self: e.target.value, team: value.team.filter((x) => x !== e.target.value) })}
          className="h-9 w-full rounded-lg border border-line bg-surface px-2 text-sm text-ink outline-none focus:border-accent"
        >
          <option value="">{t("— не выбран (без своего KPI) —")}</option>
          {value.self && !supervisors.some((s) => s.id === value.self) && <option value={value.self}>{t("ID {id}", { id: value.self })}</option>}
          {supervisors.map((s) => (
            <option key={s.id} value={s.id}>
              {s.name} · {s.region}
            </option>
          ))}
        </select>
        <span className="block text-xs text-ink-3">{t("По нему — свой KPI супервайзера из Linko на странице «Моя команда».")}</span>
      </label>

      {regionIds.length === 0 ? (
        <p className="text-sm text-ink-3">{t("Сначала выберите регионы супервайзера — ТП показываются по ним.")}</p>
      ) : (
        <div className="max-h-72 space-y-3 overflow-y-auto">
          {shown.map((x) => {
            const ids = x.agents.map((a) => a.id).filter((id) => id !== value.self);
            const all = ids.length > 0 && ids.every((id) => chosen.has(id));
            return (
              <div key={x.id} className="space-y-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-2">
                  <span className="text-sm font-medium text-ink">
                    {x.name}
                    {x.supervisors.length > 0 && <span className="ml-1.5 text-xs font-normal text-ink-3">{t("СВР: {names}", { names: x.supervisors.map((s) => s.name).join(", ") })}</span>}
                  </span>
                  {ids.length > 0 && (
                    <label className="flex items-center gap-1.5 text-xs text-ink-2">
                      <input type="checkbox" checked={all} onChange={(e) => toggleAll(ids, e.target.checked)} />
                      {t("все ТП региона")}
                    </label>
                  )}
                </div>
                {ids.length === 0 ? (
                  <p className="text-xs text-ink-3">{t("ТП в этом месяце нет")}</p>
                ) : (
                  <div className="grid gap-1 sm:grid-cols-2">
                    {x.agents
                      .filter((a) => a.id !== value.self)
                      .map((a) => (
                        <label key={a.id} className="flex items-center gap-2 text-sm text-ink">
                          <input type="checkbox" checked={chosen.has(a.id)} onChange={(e) => toggle(a.id, e.target.checked)} />
                          <span className="truncate">{a.name}</span>
                          <span className="shrink-0 text-xs text-ink-3">ID {a.id}</span>
                        </label>
                      ))}
                  </div>
                )}
              </div>
            );
          })}
          {outside.length > 0 && (
            <div className="space-y-1.5">
              <span className="text-sm font-medium text-ink">{t("Отмечены вне выбранных регионов")}</span>
              <div className="grid gap-1 sm:grid-cols-2">
                {outside.map((id) => (
                  <label key={id} className="flex items-center gap-2 text-sm text-ink">
                    <input type="checkbox" checked onChange={() => toggle(id, false)} />
                    <span className="truncate">{names.get(id) ?? t("ID {id}", { id })}</span>
                    {names.has(id) && <span className="shrink-0 text-xs text-ink-3">ID {id}</span>}
                  </label>
                ))}
              </div>
            </div>
          )}
        </div>
      )}
      <p className="text-xs text-ink-3">
        {value.team.length === 0 ? t("ТП не отмечены — все ТП регионов супервайзера") : t("Отмечено ТП: {n}", { n: value.team.length })}
      </p>
    </fieldset>
  );
}
