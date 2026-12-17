/**
 * «Снабжение → Потребности» (этап 4): сырьё под утверждённые планы производства на неделю — один реестр, который пересчитывает сервер
 * (после утверждения и изменения плана, при открытии, по кнопке). Здесь — типы ответа и чистые функции экрана: подписи статусов и
 * приоритетов, фильтр, выбор строк для заявки, ссылки.
 */

export type NeedStatus = "PurchaseRequired" | "Ordered" | "InTransit" | "Arrived" | "Ready";
export type NeedPriority = "None" | "Normal" | "High" | "Critical";

export type NeedDay = { date: string; quantity: number };
export type NeedRequestRef = { id: string; number: string; status: string; quantity: number };
export type NeedDelivery = {
  kind: "tender" | "order";
  id: string;
  number: string;
  supplier: string;
  date: string | null;
  quantity: number;
  onSite: number;
  shipped: boolean;
  overdue: boolean;
};

export type NeedRow = {
  id: string;
  itemId: string;
  sku: string;
  name: string;
  unit: string;
  isActive: boolean;
  planned: number;
  issued: number;
  remaining: number;
  available: number;
  reserved: number;
  onSite: number;
  inTransit: number;
  ordered: number;
  inRequests: number;
  shortage: number;
  uncovered: number;
  toRequest: number;
  days: NeedDay[];
  workshops: string;
  neededBy: string | null;
  expectedDate: string | null;
  late: boolean;
  status: NeedStatus;
  priority: NeedPriority;
  statusChangedAt: string;
  requests: NeedRequestRef[];
  deliveries: NeedDelivery[];
};

export type NeedTotals = { items: number; purchaseRequired: number; ordered: number; inTransit: number; arrived: number; ready: number; urgent: number; toRequest: number };

export type NeedsView = {
  weekStart: string;
  days: string[];
  today: string;
  calculatedAt: string | null;
  items: NeedRow[];
  totals: NeedTotals;
  problems: string[];
  plans: { id: string; number: string; workshop: string; versionNo: number }[];
  can: { request: boolean; ship: boolean; recalculate: boolean };
};

export type NeedEvent = { id: string; action: string; text: string; actorName: string; createdAt: string };

/** Статус в плане — то же самое коротко (для карточки плана). */
export type NeedBrief = { status: NeedStatus; neededBy: string | null; priority: NeedPriority; uncovered: number };

export const needStatusOrder: NeedStatus[] = ["PurchaseRequired", "Ordered", "InTransit", "Arrived", "Ready"];

export const needStatusLabel: Record<NeedStatus, string> = {
  PurchaseRequired: "Требуется закупка",
  Ordered: "Заказано",
  InTransit: "В пути",
  Arrived: "Поступило",
  Ready: "Готово к производству",
};

export const needStatusTone: Record<NeedStatus, string> = {
  PurchaseRequired: "bg-bad-soft text-bad",
  Ordered: "bg-warn-soft text-warn",
  InTransit: "bg-accent-soft text-accent-strong",
  Arrived: "bg-accent-soft text-accent-strong",
  Ready: "bg-ok-soft text-ok",
};

export const needPriorityLabel: Record<NeedPriority, string> = { None: "", Normal: "обычный", High: "высокий", Critical: "срочно" };

/** Фильтр экрана: всё, по статусу или «срочные» (высокий и срочный приоритет). */
export type NeedFilter = "all" | "urgent" | NeedStatus;

export function filterNeeds(rows: readonly NeedRow[], filter: NeedFilter, q: string): NeedRow[] {
  const text = q.trim().toLocaleLowerCase("ru");
  return rows.filter(
    (r) =>
      (filter === "all" || (filter === "urgent" ? r.priority === "High" || r.priority === "Critical" : r.status === filter)) &&
      (text === "" || r.name.toLocaleLowerCase("ru").includes(text) || r.sku.toLocaleLowerCase("ru").includes(text) || r.workshops.toLocaleLowerCase("ru").includes(text)),
  );
}

/** Сколько строк в каждом фильтре (для подписей на кнопках). */
export function filterCounts(rows: readonly NeedRow[]): Record<NeedFilter, number> {
  const counts = { all: 0, urgent: 0, PurchaseRequired: 0, Ordered: 0, InTransit: 0, Arrived: 0, Ready: 0 } as Record<NeedFilter, number>;
  for (const r of rows) {
    if (!r.isActive) continue;
    counts.all += 1;
    counts[r.status] += 1;
    if (r.priority === "High" || r.priority === "Critical") counts.urgent += 1;
  }
  return counts;
}

/** Что можно заявить: действующие строки, где непокрытое больше уже заявленного. */
export const requestable = (rows: readonly NeedRow[]) => rows.filter((r) => r.isActive && r.toRequest > 0);

/** Выбор для заявки: только то, что можно заявить (лишние и снятые отбрасываются). */
export function requestSelection(rows: readonly NeedRow[], selected: ReadonlySet<string>): string[] {
  return requestable(rows)
    .filter((r) => selected.has(r.id))
    .map((r) => r.id);
}

/** Адрес реестра: неделя (понедельник) и фильтр. */
export function needsHref(week: string, filter?: NeedFilter): string {
  const p = new URLSearchParams({ week });
  if (filter && filter !== "all") p.set("filter", filter);
  return `/procurement/needs?${p.toString()}`;
}

/** Ссылка на поставку в «Снабжении»: тендер — карточка тендера, покупка — заказ. */
export const deliveryHref = (d: Pick<NeedDelivery, "kind" | "id">) => (d.kind === "tender" ? `/procurement/tenders/${d.id}` : `/procurement/orders/${d.id}`);

/** Сколько дней до потребности (отрицательное — уже прошла). */
export function daysUntil(date: string, today: string): number {
  return Math.round((Date.parse(`${date}T00:00:00Z`) - Date.parse(`${today}T00:00:00Z`)) / 86_400_000);
}

const filters: readonly string[] = ["all", "urgent", ...needStatusOrder];
export const parseFilter = (value: string | undefined): NeedFilter => (value && filters.includes(value) ? (value as NeedFilter) : "all");
