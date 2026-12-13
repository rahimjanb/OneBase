// «Сверка с Linko» (Первичка → Республика): ответ GET /api/sales/primary/reconcile и чистые функции страницы — подпись дней, «·» в мелких
// разницах, таблица для «Копировать» и Excel. Считает всё сервер (PrimaryReconcileMath); здесь — только вид.

/** День документа: число месяца и возврат ли («10в»). */
export type ReconcileDay = { day: number; return: boolean };

/** Товар с расхождением: код, название Linko, название в таблице ГП, кг и суммы обеих сторон, разницы (Linko − таблица), дни. */
export type ReconcileItem = {
  code: string | null;
  name: string;
  sheetName: string | null;
  linkoKg: number;
  sheetKg: number;
  diffKg: number;
  linkoSum: number;
  sheetSum: number;
  diffSum: number;
  linkoDays: ReconcileDay[];
  sheetDays: ReconcileDay[];
};

/** Регион: Linko против таблицы ГП, совпало по весу, «в пути», суммы, возвраты (кг, положительные) и товары с расхождением. */
export type ReconcileRow = {
  region: string;
  linkoKg: number;
  sheetKg: number;
  matched: boolean;
  diffKg: number;
  inTransitKg: number;
  linkoSum: number;
  sheetSum: number;
  diffSum: number;
  linkoReturnKg: number;
  sheetReturnKg: number;
  transfers: number;
  items: ReconcileItem[];
};

export type ReconcileTotal = Omit<ReconcileRow, "region" | "matched" | "transfers" | "items"> & { matched: number; regions: number };

/**
 * Сверка за месяц. status: ready; no-sheet — лист отгрузок ГП не привязан; no-weight — привязан без веса. sheetThrough — последний день строк
 * таблицы в этом месяце (null — строк нет); notRegions — контрагенты таблицы без региона; months — «ГГГГ-ММ» с весом в таблице.
 */
export type ReconcileView = {
  year: number;
  month: number;
  status: "ready" | "no-sheet" | "no-weight";
  linkoSyncedAt: string | null;
  sheetThrough: string | null;
  rows: ReconcileRow[];
  total: ReconcileTotal;
  notRegions: { name: string; kg: number }[];
  months: string[];
  kgTolerance: number;
  sumTolerance: number;
};

/** Разница меньше допуска — «·» (0,5 кг, 1 000 сум). */
export function quiet(value: number, tolerance: number): boolean {
  return Math.abs(value) < tolerance;
}

/** Дни документов: «05, 08, 10в» (mark — пометка возврата), нет — «—». */
export function daysText(days: ReconcileDay[], mark: string): string {
  return days.length === 0 ? "—" : days.map((d) => `${String(d.day).padStart(2, "0")}${d.return ? mark : ""}`).join(", ");
}

/** Число для «Копировать» и Excel: точное (до тысячных), десятичная запятая — как tsvValue в lib/sales/format. */
function cell(value: number): string {
  return String(Math.round(value * 1000) / 1000).replace(".", ",");
}

/** Подписи таблицы для «Копировать» и Excel — уже переведённые. */
export type ReconcileLabels = {
  region: string;
  linkoKg: string;
  sheetKg: string;
  matched: string;
  diffKg: string;
  inTransit: string;
  linkoSum: string;
  sheetSum: string;
  diffSum: string;
  returns: string;
  yes: string;
  no: string;
  total: string;
  product: string;
  linkoDays: string;
  sheetDays: string;
  returnMark: string;
  /** Заголовок разбора региона: «Самарканд: товары с расхождением («в» — возврат)». */
  detail: (region: string) => string;
};

/**
 * Таблица для «Копировать» и Excel: сводка (точные числа, разницы в допуске — пусто), итог «13 / 17», затем разборы раскрытых регионов —
 * пустая строка, заголовок и товары. Как карточка «Полевого контроля».
 */
export function reconcileTable(view: ReconcileView, open: ReadonlySet<string>, l: ReconcileLabels): string[][] {
  const diff = (v: number, tolerance: number) => (quiet(v, tolerance) ? "" : cell(v));
  const out: string[][] = [
    [l.region, l.linkoKg, l.sheetKg, l.matched, l.diffKg, l.inTransit, l.linkoSum, l.sheetSum, l.diffSum, l.returns],
    ...view.rows.map((r) => [
      r.region,
      cell(r.linkoKg),
      cell(r.sheetKg),
      r.matched ? l.yes : l.no,
      diff(r.diffKg, view.kgTolerance),
      r.inTransitKg ? cell(r.inTransitKg) : "",
      cell(r.linkoSum),
      cell(r.sheetSum),
      diff(r.diffSum, view.sumTolerance),
      r.linkoReturnKg || r.sheetReturnKg ? `${cell(r.linkoReturnKg)} / ${cell(r.sheetReturnKg)}` : "",
    ]),
    [
      l.total,
      cell(view.total.linkoKg),
      cell(view.total.sheetKg),
      `${view.total.matched} / ${view.total.regions}`,
      diff(view.total.diffKg, view.kgTolerance),
      view.total.inTransitKg ? cell(view.total.inTransitKg) : "",
      cell(view.total.linkoSum),
      cell(view.total.sheetSum),
      diff(view.total.diffSum, view.sumTolerance),
      `${cell(view.total.linkoReturnKg)} / ${cell(view.total.sheetReturnKg)}`,
    ],
  ];
  for (const r of view.rows.filter((row) => open.has(row.region) && row.items.length > 0)) {
    out.push([], [l.detail(r.region)], [l.product, l.linkoKg, l.sheetKg, l.diffKg, l.linkoSum, l.sheetSum, l.diffSum, l.linkoDays, l.sheetDays]);
    for (const x of r.items) {
      out.push([
        [x.code, x.name].filter(Boolean).join(" "),
        cell(x.linkoKg),
        cell(x.sheetKg),
        diff(x.diffKg, view.kgTolerance),
        cell(x.linkoSum),
        cell(x.sheetSum),
        diff(x.diffSum, view.sumTolerance),
        daysText(x.linkoDays, l.returnMark),
        daysText(x.sheetDays, l.returnMark),
      ]);
    }
  }
  return out;
}
