"use client";

import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { BadgeCheck } from "lucide-react";
import { useT } from "@/i18n/client";
import type { Page } from "@/lib/procurement";
import { quantity, stampRu } from "@/lib/procurement";
import { outputCheckStatusLabel, outputCheckStatusTone, type OutputCheckRow } from "@/lib/production-quality";

/**
 * «Качество → Готовая продукция»: проверки готовой продукции по заданиям на выпуск — ждут проверки и проверяются (сначала давние), на
 * доработке, решённые. Строка ведёт в задание, к блоку проверки. Вкладка — параметр out, чтобы не мешать фильтрам партий сырья.
 */
export function OutputQueue({ data, counts }: { data: Page<OutputCheckRow>; counts: { open: number; rework: number } }) {
  const t = useT();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const tab = params.get("out") ?? "open";
  const tabs = [
    { value: "open", label: "Ждут проверки", count: counts.open },
    { value: "rework", label: "На доработке", count: counts.rework },
    { value: "decided", label: "Решения", count: null },
  ];
  const go = (value: string) => {
    const next = new URLSearchParams(params.toString());
    if (value === "open") next.delete("out");
    else next.set("out", value);
    router.push(`${pathname}${next.size ? `?${next}` : ""}`, { scroll: false });
  };

  return (
    <section className="mb-6 rounded-2xl border border-line bg-surface p-4 sm:p-5" aria-labelledby="q-output">
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <h2 id="q-output" className="flex items-center gap-2 text-base font-semibold text-ink">
          <BadgeCheck className="size-4 text-ink-3" aria-hidden /> {t("Готовая продукция")}
        </h2>
        <div className="flex flex-wrap gap-1" role="tablist" aria-label={t("Готовая продукция")}>
          {tabs.map((x) => (
            <button
              key={x.value}
              type="button"
              role="tab"
              aria-selected={tab === x.value}
              onClick={() => go(x.value)}
              className={`inline-flex h-8 items-center gap-1.5 rounded-lg px-2.5 text-sm ${tab === x.value ? "bg-accent-soft font-medium text-accent-strong" : "text-ink-2 hover:bg-muted"}`}
            >
              {t(x.label)}
              {x.count !== null && x.count > 0 && <span className="rounded-md bg-muted px-1.5 text-xs tabular-nums text-ink-2">{x.count}</span>}
            </button>
          ))}
        </div>
      </div>
      <p className="mb-3 text-xs text-ink-3">
        {t("Выход задания приходуется на склад как готовая продукция только после одобрения: внешний вид, вес, качество, соответствие карте, объём, фото.")}
      </p>
      {data.items.length === 0 ? (
        <p className="text-sm text-ink-3">{tab === "open" ? t("Готовой продукции на проверке нет.") : t("Ничего не найдено.")}</p>
      ) : (
        <ul className="divide-y divide-line">
          {data.items.map((r) => (
            <li key={r.id}>
              <Link href={`/production/orders/${r.orderId}#output-check`} className="flex flex-wrap items-center justify-between gap-2 py-2.5 hover:bg-muted/50">
                <span className="min-w-0">
                  <span className="block truncate text-sm font-medium text-ink">
                    {r.product} · {quantity(r.quantity)} {r.unit}
                  </span>
                  <span className="block truncate text-xs text-ink-3">
                    {r.number}
                    {r.round > 1 && ` · ${t("круг {n}", { n: r.round })}`} · {r.orderNumber} · {r.departmentName} · {stampRu(r.createdAt)}
                    {r.decidedAt && ` · ${t("решение: {name}", { name: r.decidedByName ?? "—" })} ${stampRu(r.decidedAt)}`}
                  </span>
                </span>
                <span className={`rounded-md px-1.5 py-0.5 text-[11px] font-semibold ${outputCheckStatusTone[r.status]}`}>{t(outputCheckStatusLabel[r.status])}</span>
              </Link>
            </li>
          ))}
        </ul>
      )}
      {data.total > data.items.length && <p className="mt-2 text-xs text-ink-3">{t("Показаны первые {n} из {total}", { n: data.items.length, total: data.total })}</p>}
    </section>
  );
}
