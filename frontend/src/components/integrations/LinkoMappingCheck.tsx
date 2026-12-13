"use client";

import { useState } from "react";
import { Loader2, SearchCheck } from "lucide-react";
import { Section } from "@/components/sales/bits";
import { useT } from "@/i18n/client";
import { mappingKinds, type LinkoMappingReport } from "@/lib/integrations";
import { date, dateTime, num } from "@/lib/sales/format";

const button =
  "inline-flex h-9 items-center gap-2 rounded-lg border border-line bg-surface px-3 text-sm font-medium text-ink hover:border-accent/40 disabled:opacity-50";

/**
 * «Интеграции → Linko → Сопоставление»: визиты и заказы, у которых сотрудник или точка не находятся в справочниках копии, точки без координат,
 * пользователи OneBase с несуществующим ТП. Записи не склеиваются по похожему имени — они перечислены здесь для проверки администратором.
 */
export function LinkoMappingCheck() {
  const t = useT();
  const [report, setReport] = useState<LinkoMappingReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async () => {
    setBusy(true);
    setError(null);
    try {
      const response = await fetch("/bff/api/integrations/linko/mapping");
      if (!response.ok) throw new Error(response.status === 403 ? t("Недостаточно прав для изменения интеграций.") : t("Ошибка {status}", { status: response.status }));
      setReport((await response.json()) as LinkoMappingReport);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const kinds = Object.keys(mappingKinds);
  const total = report ? kinds.reduce((sum, k) => sum + (report.counts[k] ?? 0), 0) : 0;
  return (
    <Section
      title={t("Сопоставление Linko ↔ OneBase")}
      hint={t("Сотрудники и точки визитов и заказов, которых нет в справочниках; точки без координат")}
      actions={
        <button className={button} onClick={run} disabled={busy}>
          {busy ? <Loader2 className="size-4 animate-spin" /> : <SearchCheck className="size-4 text-ink-3" />}
          {t("Проверить сопоставление")}
        </button>
      }
    >
      {error && <div className="mb-3 rounded-lg bg-bad-soft px-3 py-2 text-sm text-bad">{error}</div>}
      {!report ? (
        <p className="text-sm text-ink-3">{t("Проверка читает только базу OneBase и в Linko не обращается.")}</p>
      ) : total === 0 ? (
        <p className="rounded-lg bg-ok-soft px-3 py-2 text-sm text-ok">{t("Всё сопоставлено: у каждого визита и заказа есть сотрудник и точка.")}</p>
      ) : (
        <div className="space-y-4">
          <p className="text-xs text-ink-3">{t("Проверено: {date}", { date: dateTime(report.checkedAt) })}</p>
          {kinds
            .filter((k) => (report.counts[k] ?? 0) > 0)
            .map((k) => {
              const rows = report.issues.filter((i) => i.kind === k);
              return (
                <div key={k}>
                  <div className="text-sm font-semibold text-ink">
                    {t(mappingKinds[k].label)} · {num(report.counts[k])}
                  </div>
                  <p className="mb-1.5 text-xs text-ink-3">{t(mappingKinds[k].hint)}</p>
                  <div className="overflow-x-auto">
                    <table className="w-full min-w-[560px] text-sm">
                      <thead>
                        <tr className="border-b border-line text-left text-xs text-ink-3">
                          <th className="py-1 pr-3 font-medium">{t("ID Linko")}</th>
                          <th className="py-1 pr-3 font-medium">{t("Название")}</th>
                          <th className="py-1 pr-3 text-right font-medium">{t("Визитов")}</th>
                          <th className="py-1 pr-3 text-right font-medium">{t("Заказов")}</th>
                          <th className="py-1 font-medium">{t("Период")}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {rows.map((r, i) => (
                          <tr key={`${r.linkoId ?? "none"}-${i}`} className="border-b border-line last:border-b-0">
                            <td className="py-1 pr-3 tabular-nums">{r.linkoId ?? "—"}</td>
                            <td className="py-1 pr-3">{r.name ?? "—"}</td>
                            <td className="py-1 pr-3 text-right tabular-nums">{num(r.visits)}</td>
                            <td className="py-1 pr-3 text-right tabular-nums">{num(r.orders)}</td>
                            <td className="py-1 tabular-nums text-ink-2">{r.from ? `${date(r.from)} – ${date(r.to)}` : "—"}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  {report.counts[k] > rows.length && <p className="mt-1 text-xs text-ink-3">{t("Показаны первые {n}", { n: rows.length })}</p>}
                </div>
              );
            })}
        </div>
      )}
    </Section>
  );
}
