"use client";

import Link from "next/link";
import { useT } from "@/i18n/client";
import { DataTable, type Column } from "./DataTable";
import { dayMonth, kg, money, num, pct, plural } from "@/lib/sales/format";
import type { AgentReturnDoc, AgentReturnProduct, AgentReturns } from "@/lib/sales/types";

/** Название с переносом и подписью (код товара, номер точки) — как в таблицах ассортимента. */
function Name({ name, sub }: { name: string; sub?: string | null }) {
  return (
    <span className="flex max-w-[320px] flex-col whitespace-normal">
      <span>{name}</span>
      {sub && <span className="text-xs text-ink-3">{sub}</span>}
    </span>
  );
}

/**
 * «Возвраты» карточки ТП: документы возврата по его продажам за месяц (клик по строке — товары документа) и «Что возвращают» по товарам.
 * Цифры считает сервер (SalesAnalytics.AgentReturnsOf): те же строки, что вычтены из факта ТП.
 */
export function AgentReturnsTables({ data, agentId, query }: { data: AgentReturns; agentId: number; query: string }) {
  const t = useT();
  const storeQuery = new URLSearchParams(query);
  storeQuery.set("agent", String(agentId));
  const storeHref = (marketId: number) => `/sales/stores/${marketId}?${storeQuery}`;
  const orderText = (o: AgentReturnDoc["orders"][number]) =>
    o.date ? t("№ {id} от {date}", { id: o.orderId, date: dayMonth(o.date) }) : t("№ {id}", { id: o.orderId });

  const docColumns: Column<AgentReturnDoc>[] = [
    { key: "date", label: t("Дата"), value: (r) => r.date, render: (r) => dayMonth(r.date), exportValue: (r) => r.date },
    {
      key: "market",
      label: t("Точка"),
      value: (r) => r.marketName,
      render: (r) =>
        r.marketId != null ? (
          <Link href={storeHref(r.marketId)} onClick={(e) => e.stopPropagation()} className="hover:text-accent hover:underline">
            <Name name={r.marketName} sub={`№ ${r.marketId}`} />
          </Link>
        ) : (
          <Name name={t(r.marketName)} />
        ),
    },
    {
      key: "orders",
      label: t("Из заказа"),
      value: (r) => r.orders.map((o) => o.orderId).join(", "),
      exportValue: (r) => r.orders.map(orderText).join("; "),
      render: (r) =>
        r.orders.length === 0 ? (
          <span className="text-ink-3">{t("не указан")}</span>
        ) : (
          <span className="flex flex-col whitespace-nowrap">
            {r.orders.map((o) => (
              <span key={o.orderId}>{orderText(o)}</span>
            ))}
          </span>
        ),
    },
    {
      key: "products",
      label: t("Товары"),
      value: (r) => r.products.length,
      exportValue: (r) => r.products.map((p) => `${p.name} — ${kg(p.kg)} ${t("кг")}`).join("; "),
      render: (r) => (
        <span className="flex max-w-[280px] flex-col whitespace-normal">
          <span>{t(r.products[0]?.name ?? "Без товара")}</span>
          {r.products.length > 1 && <span className="text-xs text-ink-3">{t("и ещё {n}", { n: r.products.length - 1 })}</span>}
        </span>
      ),
    },
    { key: "kg", label: t("Возврат, кг"), align: "right", value: (r) => r.kg, render: (r) => kg(r.kg) },
    { key: "revenue", label: t("Сумма"), align: "right", value: (r) => r.revenue, render: (r) => money(r.revenue, t) },
  ];

  const productColumns: Column<AgentReturnProduct>[] = [
    {
      key: "name",
      label: t("Продукт"),
      value: (r) => r.name,
      render: (r) => <Name name={t(r.name)} sub={r.code ? t("код {code}", { code: r.code }) : null} />,
    },
    { key: "cat", label: t("Категория"), value: (r) => r.category, render: (r) => t(r.category) },
    { key: "kg", label: t("Возвращено, кг"), align: "right", value: (r) => r.kg, render: (r) => kg(r.kg) },
    { key: "revenue", label: t("Сумма"), align: "right", value: (r) => r.revenue, render: (r) => money(r.revenue, t) },
    { key: "docs", label: t("Документов"), align: "right", value: (r) => r.documents, render: (r) => num(r.documents) },
    { key: "shipped", label: t("Отгружено, кг"), align: "right", value: (r) => r.shippedKg, render: (r) => kg(r.shippedKg) },
    { key: "share", label: t("Доля возврата"), align: "right", value: (r) => r.share, render: (r) => pct(r.share, 1) },
  ];

  const hint =
    data.documents === 0
      ? t("за месяц нет")
      : [
          `${num(data.documents)} ${t(plural(data.documents, ["документ", "документа", "документов"]))}`,
          `${num(data.orders)} ${t(plural(data.orders, ["заказ", "заказа", "заказов"]))}`,
          `${num(data.markets)} ${t(plural(data.markets, ["точка", "точки", "точек"]))}`,
          `${kg(data.kg)} ${t("кг")}`,
        ].join(" · ");

  return (
    <>
      <DataTable
        title={t("Возвраты")}
        hint={hint}
        columns={docColumns}
        rows={data.docs}
        rowKey={(r) => String(r.returnId)}
        expand={(r) => (
          <div className="space-y-1 text-sm">
            <div className="text-xs text-ink-3">{t("Документ возврата № {id}", { id: r.returnId })}</div>
            {r.products.map((p) => (
              <div key={p.productId ?? p.name} className="flex flex-wrap justify-between gap-x-4">
                <span className="text-ink">{t(p.name)}</span>
                <span className="tabular-nums text-ink-2">
                  {kg(p.kg)} {t("кг")} · {money(p.revenue, t)} {t("сум")}
                </span>
              </div>
            ))}
          </div>
        )}
        limit={30}
        empty={t("Возвратов за месяц нет")}
        note={t(
          "Возвраты по его продажам: принятые документы возврата Linko, где он ТП, с датой возврата в этом месяце (по отчётный день), без «Завода». Это те же строки, что вычтены из его факта: отгружено по его заказам {shipped} кг, возвращено {kg} кг ({share}), факт — разница. «Из заказа» — заказ, из которого вернули товар, и день его ввода. Клик по строке — товары документа.",
          { shipped: kg(data.shippedKg), kg: kg(data.kg), share: pct(data.shareKg, 1) },
        )}
      />
      {data.products.length > 0 && (
        <DataTable
          title={t("Что возвращают")}
          hint={t("по товарам за месяц")}
          columns={productColumns}
          rows={data.products}
          rowKey={(r) => String(r.productId ?? r.name)}
          limit={30}
          note={t("Доля возврата — возвращено ÷ отгружено этого товара по заказам ТП за месяц; товар отгружен раньше — доля больше 100% или её нет.")}
        />
      )}
    </>
  );
}
