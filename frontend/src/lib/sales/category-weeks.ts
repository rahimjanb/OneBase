// «Неделя к неделе по категориям» («Продажи → Ассортимент»): типы ответа /api/sales/category-weeks и помощники таблицы. Числа считает сервер
// (SalesAnalytics.CategoryWeeks); здесь — только изменение к прошлой неделе и подписи.

/** Продажи за отрезок: кг и сумма нетто, АКБ — точки с покупкой (чистый вес больше нуля), заказы — разные заказы. */
export type WeekTotals = { kg: number; revenue: number; akb: number; orders: number };

/** Строка: категория (id — как у карточки категории, "total" — все категории), неделя и прошлая неделя за те же дни. */
export type CategoryWeekRow = { id: string; name: string; week: WeekTotals; previous: WeekTotals };

export type CategoryWeeksView = {
  scope: string;
  scopeName: string;
  /** Понедельник недели, ГГГГ-ММ-ДД. */
  week: string;
  from: string;
  to: string;
  prevFrom: string;
  prevTo: string;
  /** Неделя идёт: to — последний день данных, прошлая неделя — за те же дни. */
  partial: boolean;
  prevWeek: string | null;
  nextWeek: string | null;
  rows: CategoryWeekRow[];
  total: CategoryWeekRow;
};

export type WeekMetric = keyof WeekTotals;

/** Показатели таблицы в порядке колонок. */
export const WEEK_METRICS: { key: WeekMetric; label: string }[] = [
  { key: "akb", label: "АКБ" },
  { key: "kg", label: "Объём, кг" },
  { key: "revenue", label: "Сумма" },
  { key: "orders", label: "Заказы" },
];

/** Изменение к прошлой неделе долей (0,12 — +12%); на прошлой неделе было 0 или меньше — null (не с чем сравнить). */
export function weekChange(now: number, before: number): number | null {
  return before > 0 ? (now - before) / before : null;
}

/** Даты отрезка: «08.12–14.12»; один день — «08.12». */
export function weekRange(from: string, to: string): string {
  const dm = (iso: string) => `${iso.slice(8, 10)}.${iso.slice(5, 7)}`;
  return from === to ? dm(from) : `${dm(from)}–${dm(to)}`;
}
