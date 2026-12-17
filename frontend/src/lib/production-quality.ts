import type { ProcDocument } from "@/lib/procurement";

/**
 * Проверка готовой продукции (этап 6Б): заводится закрытием задания на выпуск. Контролёр качества записывает внешний вид, вес, качество,
 * соответствие карте, объём, фото, замечания и решает: одобрено, на доработку, отклонено. Выход приходуется на склад только после
 * одобрения; после доработки — новый круг проверки.
 */
export type OutputCheckStatus = "Pending" | "InProgress" | "Approved" | "Rework" | "Rejected";

export const outputCheckStatusLabel: Record<OutputCheckStatus, string> = {
  Pending: "Ожидает проверки",
  InProgress: "Проверяется",
  Approved: "Одобрено",
  Rework: "На доработку",
  Rejected: "Отклонено",
};

export const outputCheckStatusTone: Record<OutputCheckStatus, string> = {
  Pending: "bg-warn-soft text-warn",
  InProgress: "bg-accent-soft text-accent-strong",
  Approved: "bg-ok-soft text-ok",
  Rework: "bg-warn-soft text-warn",
  Rejected: "bg-bad-soft text-bad",
};

export type OutputCheck = {
  id: string;
  number: string;
  round: number;
  status: OutputCheckStatus;
  quantity: number;
  unit: string;
  appearanceOk: boolean | null;
  appearanceNote: string | null;
  weightOk: boolean | null;
  weightValue: number | null;
  weightNote: string | null;
  qualityOk: boolean | null;
  qualityNote: string | null;
  recipeOk: boolean | null;
  recipeNote: string | null;
  volumeOk: boolean | null;
  volumeQty: number | null;
  volumeNote: string | null;
  remarks: string | null;
  checkedByName: string | null;
  checkedAt: string | null;
  decidedByName: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  requestedByName: string | null;
  requestComment: string | null;
  createdAt: string;
  version: number;
  documents: ProcDocument[];
};

export type OrderOutputCheck = {
  orderId: string;
  orderNumber: string;
  product: string;
  /** Круги проверки — последний первым. */
  rounds: OutputCheck[];
  can: { record: boolean; recheck: boolean };
  receivable: boolean;
};

export type OutputCheckRow = {
  id: string;
  number: string;
  round: number;
  status: OutputCheckStatus;
  orderId: string;
  orderNumber: string;
  product: string;
  departmentName: string;
  quantity: number;
  unit: string;
  createdAt: string;
  decidedAt: string | null;
  decidedByName: string | null;
};

/** Пункты проверки по ТЗ: внешний вид, вес (с весом образца), качество, соответствие карте, объём (с проверенным объёмом). */
export type Criterion = "appearance" | "weight" | "quality" | "recipe" | "volume";

export const criteria: { key: Criterion; label: string }[] = [
  { key: "appearance", label: "Внешний вид" },
  { key: "weight", label: "Вес" },
  { key: "quality", label: "Качество" },
  { key: "recipe", label: "Соответствие технологической карте" },
  { key: "volume", label: "Объём" },
];

export type CheckForm = Record<`${Criterion}Ok`, boolean | null> &
  Record<`${Criterion}Note`, string> & { weightValue: string; volumeQty: string; remarks: string };

const num = (n: number | null) => (n === null ? "" : String(n).replace(".", ","));

export function formOf(c: OutputCheck): CheckForm {
  return {
    appearanceOk: c.appearanceOk,
    appearanceNote: c.appearanceNote ?? "",
    weightOk: c.weightOk,
    weightNote: c.weightNote ?? "",
    qualityOk: c.qualityOk,
    qualityNote: c.qualityNote ?? "",
    recipeOk: c.recipeOk,
    recipeNote: c.recipeNote ?? "",
    volumeOk: c.volumeOk,
    volumeNote: c.volumeNote ?? "",
    weightValue: num(c.weightValue),
    // Объём по умолчанию — выход задания: контролёр подтверждает или исправляет.
    volumeQty: c.volumeQty !== null ? num(c.volumeQty) : num(c.quantity),
    remarks: c.remarks ?? "",
  };
}

export type Decision = "approve" | "rework" | "reject";
export type CheckProblem = "weight" | "volume" | "unmarked" | "comment";

const parse = (text: string) => {
  const t = text.trim().replace(/\s/g, "").replace(",", ".");
  if (!t) return null;
  const n = Number(t);
  return Number.isFinite(n) ? n : NaN;
};

const digits = (n: number) => Math.round(n * 1000) === n * 1000;

/** Проверка формы как на сервере: вес — больше нуля, объём — не меньше нуля (до трёх знаков); одобрить — всё «соответствует»; доработка и отказ — с комментарием. */
export function checkProblem(form: CheckForm, decision: Decision | null, comment: string): CheckProblem | null {
  const weight = parse(form.weightValue);
  if (weight !== null && (Number.isNaN(weight) || weight <= 0 || !digits(weight))) return "weight";
  const volume = parse(form.volumeQty);
  if (volume !== null && (Number.isNaN(volume) || volume < 0 || !digits(volume))) return "volume";
  if (decision === "approve" && criteria.some((c) => form[`${c.key}Ok`] !== true)) return "unmarked";
  if ((decision === "rework" || decision === "reject") && !comment.trim()) return "comment";
  return null;
}

/** Тело PUT /api/production/output-checks/{id}: форма целиком и решение. */
export function checkBody(form: CheckForm, decision: Decision | null, comment: string, version: number) {
  return {
    appearanceOk: form.appearanceOk,
    appearanceNote: form.appearanceNote.trim() || null,
    weightOk: form.weightOk,
    weightValue: parse(form.weightValue),
    weightNote: form.weightNote.trim() || null,
    qualityOk: form.qualityOk,
    qualityNote: form.qualityNote.trim() || null,
    recipeOk: form.recipeOk,
    recipeNote: form.recipeNote.trim() || null,
    volumeOk: form.volumeOk,
    volumeQty: parse(form.volumeQty),
    volumeNote: form.volumeNote.trim() || null,
    remarks: form.remarks.trim() || null,
    decision,
    comment: comment.trim() || null,
    version,
  };
}

/** Сколько пунктов отмечено «соответствует». */
export const passed = (c: Pick<OutputCheck, `${Criterion}Ok`>) => criteria.filter((x) => c[`${x.key}Ok`] === true).length;
