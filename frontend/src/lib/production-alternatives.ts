/**
 * Альтернативное сырьё (этап 5): блок технологической карты и замена сырья в задании на выпуск. Сервер считает и проверяет всё сам
 * (допустимое количество, свободный остаток, права, блокировка задания); здесь — типы ответа и чистые функции экрана: подписи и цвета
 * статусов, коэффициент в единицах склада, количество альтернативы (как на сервере), проверка форм до отправки.
 */

export type AlternativeUnitOption = { code: string; factor: number };

export type RecipeAlternative = {
  id: string;
  mainItemId: string;
  mainName: string;
  mainSku: string;
  mainUnit: string;
  altItemId: string;
  altName: string;
  altSku: string;
  altUnit: string;
  factor: number;
  unitCode: string;
  unitFactor: number;
  warehouseFactor: number;
  maxPercent: number;
  maxQty: number | null;
  limits: string | null;
  conditions: string | null;
  isActive: boolean;
  inVersion: boolean;
  altActive: boolean;
  altStock: number;
  units: AlternativeUnitOption[];
  version: number;
  createdAt: string;
  updatedAt: string | null;
  used: number;
};

export type AlternativeMainOption = { itemId: string; name: string; sku: string; unitCode: string };
export type AlternativeEvent = { id: string; alternativeId: string; text: string; actorName: string; comment: string | null; createdAt: string };

export type RecipeAlternativesView = {
  code: string;
  items: RecipeAlternative[];
  mains: AlternativeMainOption[];
  canEdit: boolean;
  history: AlternativeEvent[];
};

export type SubstitutionStatus = "Pending" | "Approved" | "Rejected" | "Cancelled";

export type SubstitutionOption = {
  alternativeId: string;
  altItemId: string;
  altName: string;
  altUnit: string;
  factor: number;
  unitCode: string;
  factorInUnit: number;
  maxPercent: number;
  maxQty: number | null;
  limits: string | null;
  conditions: string | null;
  altAvailable: number;
  altFree: number;
  allowedMain: number;
  suggestedMain: number;
  suggestedAlt: number;
  altActive: boolean;
};

export type SubstitutionMain = {
  itemId: string;
  name: string;
  unitCode: string;
  required: number;
  original: number;
  leftToIssue: number;
  available: number;
  shortage: number;
  pending: number;
  alternatives: SubstitutionOption[];
};

export type Substitution = {
  id: string;
  alternativeId: string;
  mainItemId: string;
  mainName: string;
  mainUnit: string;
  altItemId: string;
  altName: string;
  altUnit: string;
  factor: number;
  mainQty: number;
  altQty: number;
  mainAvailable: number;
  altAvailable: number;
  status: SubstitutionStatus;
  reason: string | null;
  requestedByName: string;
  createdAt: string;
  decidedByName: string | null;
  decidedAt: string | null;
  decisionComment: string | null;
  canDecide: boolean;
  canCancel: boolean;
  version: number;
};

export type OrderSubstitutionsView = {
  mains: SubstitutionMain[];
  items: Substitution[];
  can: { propose: boolean; decide: boolean };
  approvers: string[];
};

export const substitutionStatusLabel: Record<SubstitutionStatus, string> = {
  Pending: "Ждёт подтверждения",
  Approved: "Подтверждена",
  Rejected: "Отклонена",
  Cancelled: "Отозвана",
};

export const substitutionStatusTone: Record<SubstitutionStatus, string> = {
  Pending: "bg-warn-soft text-warn",
  Approved: "bg-ok-soft text-ok",
  Rejected: "bg-bad-soft text-bad",
  Cancelled: "bg-muted text-ink-3",
};

/** Штучные единицы — альтернатива в них выдаётся целыми (как ProductionCalc.Counted на сервере). */
export const countedUnits = ["шт", "упак", "пачка", "коробка", "компл"];

const round = (value: number, digits: number) => {
  const k = 10 ** digits;
  return Math.round((value + Number.EPSILON) * k) / k;
};

/** Коэффициент в единицах склада: единиц склада альтернативы на единицу склада основного (до шести знаков, как на сервере). */
export function warehouseFactor(factor: number, unitFactor: number): number {
  return round(factor * unitFactor, 6);
}

/** Сколько альтернативы (её единица склада) вместо mainQty основного: штучное — вверх до целого, остальное — до трёх знаков. */
export function altQty(mainQty: number, factor: number, unit: string): number {
  const value = mainQty * factor;
  return countedUnits.includes(unit) ? Math.ceil(round(value, 6)) : round(value, 3);
}

const massKg: Record<string, number> = { кг: 1, г: 0.001, т: 1000 };

/**
 * Единицы для коэффициента альтернативы (как на сервере): единица склада, единицы закупки карточки, единицы массы — если единица склада —
 * масса. Factor — сколько единиц склада в одной такой единице.
 */
export function alternativeUnits(unitCode: string, units: { unitCode: string; factor: number }[] = []): AlternativeUnitOption[] {
  const list: AlternativeUnitOption[] = [{ code: unitCode, factor: 1 }];
  for (const u of units) if (u.factor > 0) list.push({ code: u.unitCode, factor: u.factor });
  const own = massKg[unitCode];
  if (own) for (const code of ["кг", "г", "т"]) list.push({ code, factor: massKg[code] / own });
  return list.filter((u, i) => list.findIndex((x) => x.code === u.code) === i);
}

export type ProposalProblem = "number" | "positive" | "digits" | "allowed" | "free";

/**
 * Проверка формы предложения замены до отправки (сервер проверит заново под блокировкой): число больше нуля, до трёх знаков, не больше
 * допустимого по альтернативе, альтернативы на складе хватает.
 */
export function proposalProblem(mainQty: number | null, option: Pick<SubstitutionOption, "allowedMain" | "altFree" | "factor" | "altUnit">): ProposalProblem | null {
  if (mainQty === null || Number.isNaN(mainQty)) return "number";
  if (mainQty <= 0) return "positive";
  if (round(mainQty, 3) !== mainQty) return "digits";
  if (mainQty > option.allowedMain) return "allowed";
  if (altQty(mainQty, option.factor, option.altUnit) > option.altFree) return "free";
  return null;
}

export type AlternativeForm = { mainItemId: string; altItemId: string; factor: number | null; maxPercent: number | null; maxQty: number | null; maxQtyText: string };
export type AlternativeProblem = "main" | "alt" | "same" | "factor" | "percent" | "maxQty";

/** Проверка формы альтернативы до отправки: основное и альтернатива выбраны и разные, коэффициент больше нуля, доля 0–100 %, лимит — пусто или больше нуля. */
export function alternativeProblem(form: AlternativeForm): AlternativeProblem | null {
  if (!form.mainItemId) return "main";
  if (!form.altItemId) return "alt";
  if (form.mainItemId === form.altItemId) return "same";
  if (form.factor === null || !(form.factor > 0) || round(form.factor, 6) !== form.factor) return "factor";
  if (form.maxPercent === null || !(form.maxPercent > 0) || form.maxPercent > 100) return "percent";
  if (form.maxQtyText.trim() !== "" && (form.maxQty === null || !(form.maxQty > 0))) return "maxQty";
  return null;
}

/** Ждущие решения — сверху, затем по времени (новые выше): так блок задания показывает, что требует действия. */
export function sortSubstitutions(items: Substitution[]): Substitution[] {
  return [...items].sort((a, b) => (a.status === "Pending" ? 0 : 1) - (b.status === "Pending" ? 0 : 1) || b.createdAt.localeCompare(a.createdAt));
}
