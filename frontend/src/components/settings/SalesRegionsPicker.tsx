"use client";

import { useEffect, useMemo, useState } from "react";
import { MapPinned } from "lucide-react";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";

/** Роли раздела «Продажи» по своим регионам (как SystemRoles.SalesRm / SalesSupervisor на сервере). */
export const SALES_REGION_ROLES = { rm: "РМ", supervisor: "Супервайзер продаж" } as const;
export const isSalesRegionRole = (roleName: string | null | undefined) => roleName === SALES_REGION_ROLES.rm || roleName === SALES_REGION_ROLES.supervisor;

type Option = { id: string; name: string; hint: string | null };

/**
 * Регионы РМ / супервайзера продаж в окне пользователя (обязательно): в разделе «Продажи» он видит только их данные — регионы, ТП,
 * магазины, продажи, планы, KPI. Регионы — филиалы Linko из «Настройки → Продажи: оргструктура» (подсказка — направление). Сохраняются вместе
 * с пользователем; у существующего подставляются текущие.
 */
export function SalesRegionsPicker({ roleName, userId, value, onChange }: { roleName: string; userId: string | null; value: string[] | null; onChange: (ids: string[]) => void }) {
  const t = useT();
  const [regions, setRegions] = useState<Option[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [query, setQuery] = useState("");

  useEffect(() => {
    let live = true;
    bff<{ regions: Option[] }>("users/sales-scope/options")
      .then((o) => live && setRegions(o.regions))
      .catch((e: Error) => live && setError(e.message));
    return () => {
      live = false;
    };
  }, []);

  // Текущие регионы пользователя — один раз при открытии (value = null — ещё не загружены).
  useEffect(() => {
    if (value !== null) return;
    if (!userId) {
      onChange([]);
      return;
    }
    let live = true;
    bff<{ level: string | null; regionIds: string[] }>(`users/${userId}/sales-scope`)
      .then((v) => live && onChange(v.level === "Rm" || v.level === "Supervisor" ? v.regionIds : []))
      .catch(() => live && onChange([]));
    return () => {
      live = false;
    };
  }, [userId, value, onChange]);

  const shown = useMemo(() => {
    const q = query.trim().toLowerCase();
    return (regions ?? []).filter((r) => !q || r.name.toLowerCase().includes(q) || (r.hint ?? "").toLowerCase().includes(q));
  }, [regions, query]);

  if (error) return <p className="text-sm text-bad">{t(error)}</p>;
  const chosen = value ?? [];
  const rm = roleName === SALES_REGION_ROLES.rm;

  return (
    <fieldset className="space-y-2 rounded-xl border border-line p-3">
      <legend className="flex items-center gap-1.5 px-1 text-sm font-medium text-ink">
        <MapPinned className="size-4 text-ink-3" aria-hidden />
        {t(rm ? "Регионы РМ" : "Регионы супервайзера")} <span className="text-bad">*</span>
      </legend>
      <p className="text-xs text-ink-3">
        {t(rm
          ? "В разделе «Продажи» РМ видит только эти регионы: их СВР, ТП, магазины, продажи, планы и KPI. Страница направления открыта, если у РМ все его регионы."
          : "В разделе «Продажи» супервайзер видит только эти регионы: их ТП, магазины, продажи, планы и KPI.")}
      </p>
      {regions === null || value === null ? (
        <p className="text-sm text-ink-3">{t("Загрузка…")}</p>
      ) : regions.length === 0 ? (
        <p className="text-sm text-warn">{t("Регионов нет — они появляются после синхронизации с Linko («Настройки → Продажи: оргструктура»).")}</p>
      ) : (
        <>
          {regions.length > 8 && (
            <input
              type="search"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder={t("Найти регион")}
              aria-label={t("Найти регион")}
              className="h-9 w-full rounded-lg border border-line bg-surface px-3 text-sm text-ink outline-none focus:border-accent"
            />
          )}
          <div className="grid max-h-60 gap-1.5 overflow-y-auto sm:grid-cols-2">
            {shown.map((r) => (
              <label key={r.id} className="flex items-center gap-2 text-sm text-ink">
                <input type="checkbox" checked={chosen.includes(r.id)} onChange={(e) => onChange(e.target.checked ? [...chosen, r.id] : chosen.filter((x) => x !== r.id))} />
                <span className="truncate">{r.name}</span>
                {r.hint && <span className="truncate text-xs text-ink-3">· {r.hint}</span>}
              </label>
            ))}
          </div>
          <p className="text-xs text-ink-3">{t("Выбрано: {n}", { n: chosen.length })}</p>
        </>
      )}
    </fieldset>
  );
}

/** Роль торгового представителя (SystemRoles.SalesAgentRole): в «Продажах» — только свой ТП Linko и «Мой рабочий график». */
export const SALES_AGENT_ROLE = "Торговый представитель";
export const isSalesAgentRole = (roleName: string | null | undefined) => roleName === SALES_AGENT_ROLE;

/**
 * ТП Linko для учётной записи с ролью «Торговый представитель» (обязательно): пользователь видит в «Продажах» только этого ТП и отмечает
 * начало и окончание своего рабочего дня. ТП закрепляется только за одним пользователем — это проверяет сервер. value: null — ещё не
 * загружен, "" — не выбран.
 */
export function SalesAgentPicker({ userId, value, onChange }: { userId: string | null; value: string | null; onChange: (id: string) => void }) {
  const t = useT();
  const [agents, setAgents] = useState<Option[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [query, setQuery] = useState("");

  useEffect(() => {
    let live = true;
    bff<{ agents: Option[] }>("users/sales-scope/options")
      .then((o) => live && setAgents(o.agents))
      .catch((e: Error) => live && setError(e.message));
    return () => {
      live = false;
    };
  }, []);

  // Текущий ТП пользователя — один раз при открытии.
  useEffect(() => {
    if (value !== null) return;
    if (!userId) {
      onChange("");
      return;
    }
    let live = true;
    bff<{ level: string | null; agentId: number | null }>(`users/${userId}/sales-scope`)
      .then((v) => live && onChange(v.level === "Agent" && v.agentId != null ? String(v.agentId) : ""))
      .catch(() => live && onChange(""));
    return () => {
      live = false;
    };
  }, [userId, value, onChange]);

  const shown = useMemo(() => {
    const q = query.trim().toLowerCase();
    const list = (agents ?? []).filter((a) => !q || a.name.toLowerCase().includes(q) || a.id.includes(q) || (a.hint ?? "").toLowerCase().includes(q));
    return list.slice(0, 200);
  }, [agents, query]);

  if (error) return <p className="text-sm text-bad">{t(error)}</p>;
  const chosen = agents?.find((a) => a.id === value) ?? null;

  return (
    <fieldset className="space-y-2 rounded-xl border border-line p-3">
      <legend className="flex items-center gap-1.5 px-1 text-sm font-medium text-ink">
        <MapPinned className="size-4 text-ink-3" aria-hidden />
        {t("ТП в Linko")} <span className="text-bad">*</span>
      </legend>
      <p className="text-xs text-ink-3">
        {t("В разделе «Продажи» пользователь видит только этого ТП и отмечает начало и окончание своего рабочего дня («Продажи → Рабочее время»).")}
      </p>
      {agents === null || value === null ? (
        <p className="text-sm text-ink-3">{t("Загрузка…")}</p>
      ) : agents.length === 0 ? (
        <p className="text-sm text-warn">{t("ТП нет — они появляются после синхронизации с Linko.")}</p>
      ) : (
        <>
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder={t("Найти ТП по имени или ID")}
            aria-label={t("Найти ТП по имени или ID")}
            className="h-9 w-full rounded-lg border border-line bg-surface px-3 text-sm text-ink outline-none focus:border-accent"
          />
          <div className="max-h-52 space-y-0.5 overflow-y-auto" role="radiogroup" aria-label={t("ТП в Linko")}>
            {shown.map((a) => (
              <label key={a.id} className={`flex items-center gap-2 rounded-md px-1.5 py-1 text-sm ${a.id === value ? "bg-accent-soft" : ""}`}>
                <input type="radio" name="sales-agent" checked={a.id === value} onChange={() => onChange(a.id)} />
                <span className="truncate text-ink">{a.name}</span>
                <span className="shrink-0 text-xs text-ink-3">ID {a.id}</span>
                {a.hint && <span className="truncate text-xs text-ink-3">· {a.hint}</span>}
              </label>
            ))}
          </div>
          <p className="text-xs text-ink-3">{chosen ? t("Выбран: {name}", { name: chosen.name }) : t("ТП не выбран")}</p>
        </>
      )}
    </fieldset>
  );
}
