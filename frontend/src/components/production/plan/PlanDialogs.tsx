"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { Loader2, Plus, Trash2 } from "lucide-react";
import { Sheet } from "@/components/field/Sheet";
import { ErrorNote } from "@/components/tasks/TaskBadges";
import { useT } from "@/i18n/client";
import { bff } from "@/lib/bff";
import { parseNumber } from "@/lib/procurement";
import {
  dayMonth,
  mismatched,
  planHref,
  proposalKindLabel,
  unitDigits,
  validQuantity,
  weekdayIndex,
  weekdayShort,
  weekLabel,
  type PlanProduct,
  type PlanProposal,
  type PlanView,
} from "@/lib/production-plan";
import { field, newKey } from "../ProdKit";
import { DialogFooter, numberText, qty, ReasonField, textarea, useAction } from "./plan-kit";

/** Действующие техкарты для выбора продукта — загружаются при открытии диалога. */
function useProducts() {
  const [products, setProducts] = useState<PlanProduct[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    let live = true;
    bff<PlanProduct[]>("production/plans/products")
      .then((list) => live && setProducts(list))
      .catch((e) => live && setError(e instanceof Error ? e.message : String(e)));
    return () => {
      live = false;
    };
  }, []);
  return { products, error };
}

const productLabel = (p: PlanProduct) => `${p.name} · ${p.code} · ${p.unit}`;

function useDone(onClose: () => void) {
  const router = useRouter();
  return () => {
    onClose();
    router.refresh();
  };
}

// ---------- Новый план ----------

/** Составить недельный план цеха (начальник производства): пустой или с продуктами прошлой недели. */
export function CreatePlanDialog({ week, workshopId, workshopName, onClose }: { week: string; workshopId: string; workshopName: string; onClose: () => void }) {
  const t = useT();
  const router = useRouter();
  const { busy, error, run } = useAction();
  const [copy, setCopy] = useState(true);
  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    void run<{ id: string }>("production/plans", "POST", { departmentId: workshopId, weekStart: week, copyPrevious: copy }, (r) => {
      onClose();
      router.push(planHref(week, workshopId, r.id));
    });
  };
  return (
    <Sheet open onClose={onClose} title={t("Новый недельный план")} subtitle={`${workshopName} · ${weekLabel(week)}`} footer={<DialogFooter form="pp-create" label={t("Составить план")} busy={busy} onClose={onClose} />}>
      <form id="pp-create" onSubmit={submit} className="space-y-3 text-sm text-ink-2">
        <p>{t("План создаётся черновиком: продукты и количество можно менять до утверждения.")}</p>
        <label className="flex items-start gap-2">
          <input type="checkbox" checked={copy} onChange={(e) => setCopy(e.target.checked)} className="mt-0.5 size-4 accent-[var(--color-accent)]" />
          <span>{t("Взять продукты и количество из утверждённого плана прошлой недели (только с действующими техкартами)")}</span>
        </label>
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

// ---------- Продукты плана ----------

type Row = { id: string; key: string | null; recipeId: string; amount: string; responsibleId: string; comment: string };

/** Продукты черновика: продукт (действующая техкарта), количество, ответственный, комментарий; общий комментарий плана. */
export function LinesDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const { products, error: loadError } = useProducts();
  const [rows, setRows] = useState<Row[]>(() =>
    plan.lines.map((l) => ({ id: l.id, key: l.key, recipeId: l.recipeId, amount: numberText(l.quantity), responsibleId: l.responsibleId ?? "", comment: l.comment ?? "" })),
  );
  const [comment, setComment] = useState(plan.comment ?? "");
  // Строка с прежней (не действующей) версией техкарты остаётся выбранной: сервер её примет без смены продукта.
  const options = (row: Row): PlanProduct[] => {
    const list = products ?? [];
    const line = plan.lines.find((l) => l.key === row.key);
    return line && !list.some((p) => p.id === line.recipeId)
      ? [{ id: line.recipeId, code: line.recipeCode, name: line.productName, unit: line.unit, versionNo: line.recipeVersion }, ...list]
      : list;
  };
  const unitOf = (row: Row) => options(row).find((p) => p.id === row.recipeId)?.unit ?? "";
  const update = (id: string, patch: Partial<Row>) => setRows((list) => list.map((r) => (r.id === id ? { ...r, ...patch } : r)));

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const lines = [];
    const seen = new Set<string>();
    for (const row of rows) {
      const product = options(row).find((p) => p.id === row.recipeId);
      if (!product) return setError(t("Выберите продукт в каждой строке."));
      const code = product.code;
      if (seen.has(code)) return setError(t("«{name}» уже есть в плане — один продукт — одна строка.", { name: product.name }));
      seen.add(code);
      const n = parseNumber(row.amount);
      if (!validQuantity(n, product.unit)) {
        return setError(
          unitDigits(product.unit) === 0
            ? t("«{name}»: количество в «{unit}» — целое больше нуля.", { name: product.name, unit: product.unit })
            : t("«{name}»: количество — больше нуля, не больше трёх знаков после запятой.", { name: product.name }),
        );
      }
      lines.push({ key: row.key, recipeId: row.recipeId, quantity: n, responsibleId: row.responsibleId || null, comment: row.comment.trim() || null });
    }
    void run(`production/plans/${plan.id}`, "PUT", { lines, comment: comment.trim() || null, version: plan.version }, done);
  };

  return (
    <Sheet
      open
      onClose={onClose}
      size="xl"
      title={t("Продукты плана")}
      subtitle={`${plan.number} · ${t("версия {n}", { n: plan.versionNo })} · ${plan.departmentName} · ${weekLabel(plan.weekStart)}`}
      footer={<DialogFooter form="pp-lines" label={t("Сохранить")} busy={busy} onClose={onClose} />}
    >
      <form id="pp-lines" onSubmit={submit} className="space-y-3">
        {products === null && !loadError && (
          <p className="flex items-center gap-2 text-sm text-ink-3">
            <Loader2 className="size-4 animate-spin" aria-hidden /> {t("Загружаем техкарты…")}
          </p>
        )}
        <ErrorNote text={loadError} />
        {products !== null && products.length === 0 && <p className="rounded-lg bg-warn-soft px-3 py-2 text-sm text-ink">{t("Действующих техкарт нет — сначала утвердите техкарту у технолога.")}</p>}
        <div className="space-y-2">
          {rows.map((row, i) => (
            <div key={row.id} className="grid gap-2 rounded-xl border border-line p-2.5 sm:grid-cols-[minmax(0,2.2fr)_minmax(0,1fr)_minmax(0,1.4fr)_minmax(0,1.6fr)_auto] sm:items-end">
              <label>
                <span className="mb-1 block text-xs text-ink-3">
                  {i + 1}. {t("Продукт")}
                </span>
                <select value={row.recipeId} onChange={(e) => update(row.id, { recipeId: e.target.value })} className={field}>
                  <option value="">{t("Выберите продукт")}</option>
                  {options(row).map((p) => (
                    <option key={p.id} value={p.id}>
                      {productLabel(p)}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                <span className="mb-1 block text-xs text-ink-3">{t("Количество, {unit}", { unit: unitOf(row) })}</span>
                <input value={row.amount} onChange={(e) => update(row.id, { amount: e.target.value })} inputMode="decimal" className={field} />
              </label>
              <label>
                <span className="mb-1 block text-xs text-ink-3">{t("Ответственный")}</span>
                <select value={row.responsibleId} onChange={(e) => update(row.id, { responsibleId: e.target.value })} className={field}>
                  <option value="">{t("не назначен")}</option>
                  {plan.people.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                <span className="mb-1 block text-xs text-ink-3">{t("Комментарий")}</span>
                <input value={row.comment} onChange={(e) => update(row.id, { comment: e.target.value })} maxLength={1000} className={field} />
              </label>
              <button
                type="button"
                onClick={() => setRows((list) => list.filter((r) => r.id !== row.id))}
                aria-label={t("Убрать строку")}
                className="grid size-10 place-items-center rounded-lg text-ink-3 hover:bg-muted hover:text-bad"
              >
                <Trash2 className="size-4" aria-hidden />
              </button>
            </div>
          ))}
        </div>
        <button
          type="button"
          onClick={() => setRows((list) => [...list, { id: newKey(), key: null, recipeId: "", amount: "", responsibleId: "", comment: "" }])}
          disabled={rows.length >= 100}
          className="inline-flex items-center gap-1.5 text-sm font-medium text-accent-strong hover:underline disabled:opacity-50"
        >
          <Plus className="size-4" aria-hidden /> {t("Добавить продукт")}
        </button>
        <label className="block">
          <span className="mb-1.5 block text-sm font-medium text-ink">{t("Комментарий к плану")}</span>
          <textarea value={comment} onChange={(e) => setComment(e.target.value)} maxLength={2000} className={textarea} />
        </label>
        <p className="text-xs text-ink-3">{t("Сырьё на план считается по действующим техкартам — оно видно под календарём после сохранения.")}</p>
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

// ---------- Утвердить / корректировать / отменить ----------

export function ApproveDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, run } = useAction();
  const gaps = mismatched(plan.lines).filter((l) => l.days.length > 0);
  const empty = plan.lines.filter((l) => l.days.length === 0);
  return (
    <Sheet
      open
      onClose={onClose}
      title={t("Утвердить план")}
      subtitle={`${plan.number} · ${t("версия {n}", { n: plan.versionNo })} · ${plan.departmentName}`}
      footer={<DialogFooter form="pp-approve" label={t("Утвердить")} busy={busy} onClose={onClose} />}
    >
      <form
        id="pp-approve"
        onSubmit={(e) => {
          e.preventDefault();
          void run(`production/plans/${plan.id}/approve`, "POST", { version: plan.version }, done);
        }}
        className="space-y-3 text-sm text-ink-2"
      >
        <p>{t("После утверждения недельный план не правят — только корректировкой (новой версией с причиной).")}</p>
        {empty.length > 0 && (
          <p>{t("Продукты без дней ({n}) разложатся поровну по рабочим дням цеха; если неделя уже идёт — с сегодняшнего дня.", { n: empty.length })}</p>
        )}
        {plan.revisesId && <p>{t("Эта версия заменит действующую версию {n}; задания на выпуск перейдут к дням новой версии.", { n: plan.revisesVersion ?? "" })}</p>}
        {gaps.length > 0 && (
          <p className="rounded-lg bg-warn-soft px-3 py-2 text-ink">
            {t("Сумма дней не совпадает с недельным планом: {list}.", { list: gaps.map((l) => l.productName).join(", ") })}
          </p>
        )}
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

export function ReviseDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const router = useRouter();
  const { busy, error, setError, run } = useAction();
  const [reason, setReason] = useState("");
  return (
    <Sheet
      open
      onClose={onClose}
      title={t("Корректировка плана")}
      subtitle={`${plan.number} · ${t("версия {n}", { n: plan.versionNo })} · ${plan.departmentName}`}
      footer={<DialogFooter form="pp-revise" label={t("Начать корректировку")} busy={busy} onClose={onClose} />}
    >
      <form
        id="pp-revise"
        onSubmit={(e) => {
          e.preventDefault();
          if (!reason.trim()) return setError(t("Напишите причину корректировки."));
          void run<{ id: string }>(`production/plans/${plan.id}/revise`, "POST", { reason: reason.trim(), version: plan.version }, (r) => {
            onClose();
            router.push(planHref(plan.weekStart, plan.departmentId, r.id));
          });
        }}
        className="space-y-3 text-sm text-ink-2"
      >
        <p>{t("Создастся новая версия-черновик с теми же продуктами и днями. До её утверждения действует текущая версия, а её дни не меняют.")}</p>
        <ReasonField value={reason} onChange={setReason} required />
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

export function CancelDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const [reason, setReason] = useState("");
  const required = plan.status === "Approved";
  return (
    <Sheet
      open
      onClose={onClose}
      title={plan.status === "Draft" && plan.revisesId ? t("Отменить корректировку") : t("Отменить план")}
      subtitle={`${plan.number} · ${t("версия {n}", { n: plan.versionNo })} · ${plan.departmentName}`}
      footer={<DialogFooter form="pp-cancel" label={t("Отменить")} busy={busy} onClose={onClose} danger />}
    >
      <form
        id="pp-cancel"
        onSubmit={(e) => {
          e.preventDefault();
          if (required && !reason.trim()) return setError(t("Напишите причину отмены утверждённого плана."));
          void run(`production/plans/${plan.id}/cancel`, "POST", { reason: reason.trim() || null, version: plan.version }, done);
        }}
        className="space-y-3 text-sm text-ink-2"
      >
        <p>{t("Ничего не удаляется: версия остаётся в истории со статусом «Отменён».")}</p>
        {plan.status === "Draft" && plan.revisesId && <p>{t("Действующая версия {n} остаётся в силе.", { n: plan.revisesVersion ?? "" })}</p>}
        {required && <p>{t("Утверждённый план отменяют, только если по его дням нет заданий на выпуск в работе.")}</p>}
        <ReasonField value={reason} onChange={setReason} required={required} />
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

// ---------- Дни: распределить, дополнительное задание ----------

export function DistributeDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const [lines, setLines] = useState<string[]>(() => plan.lines.map((l) => l.key));
  const work = plan.days.filter((d) => plan.workDays.includes(weekdayIndex(d) + 1) && (plan.status !== "Approved" || d >= plan.today));
  const [dates, setDates] = useState<string[]>(work);
  const [reason, setReason] = useState("");
  const toggle = (list: string[], value: string) => (list.includes(value) ? list.filter((x) => x !== value) : [...list, value]);
  return (
    <Sheet
      open
      onClose={onClose}
      title={t("Распределить по дням")}
      subtitle={`${plan.number} · ${plan.departmentName} · ${weekLabel(plan.weekStart)}`}
      footer={<DialogFooter form="pp-distribute" label={t("Распределить")} busy={busy} onClose={onClose} />}
    >
      <form
        id="pp-distribute"
        onSubmit={(e) => {
          e.preventDefault();
          if (lines.length === 0) return setError(t("Отметьте продукты."));
          if (dates.length === 0) return setError(t("Отметьте дни."));
          void run(`production/plans/${plan.id}/days/distribute`, "POST", { lineKeys: lines, dates: [...dates].sort(), reason: reason.trim() || null, version: plan.version }, done);
        }}
        className="space-y-4 text-sm"
      >
        <p className="text-ink-2">
          {t("Недельный объём делится поровну по отмеченным дням с точностью единицы — сумма дней равна плану недели. Дни с заданием на выпуск и прошедшие дни утверждённого плана не трогаются.")}
        </p>
        <fieldset>
          <legend className="mb-1.5 font-medium text-ink">{t("Продукты")}</legend>
          <div className="space-y-1">
            {plan.lines.map((l) => (
              <label key={l.key} className="flex items-center gap-2">
                <input type="checkbox" checked={lines.includes(l.key)} onChange={() => setLines((x) => toggle(x, l.key))} className="size-4 accent-[var(--color-accent)]" />
                <span className="text-ink">{l.productName}</span>
                <span className="text-ink-3">{qty(l.quantity, l.unit)}</span>
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset>
          <legend className="mb-1.5 font-medium text-ink">{t("Дни")}</legend>
          <div className="flex flex-wrap gap-1.5">
            {plan.days.map((d) => (
              <label key={d} className={`flex items-center gap-1.5 rounded-lg border px-2 py-1 ${dates.includes(d) ? "border-accent bg-accent-soft text-ink" : "border-line text-ink-2"}`}>
                <input type="checkbox" checked={dates.includes(d)} onChange={() => setDates((x) => toggle(x, d))} className="size-3.5 accent-[var(--color-accent)]" />
                {t(weekdayShort[weekdayIndex(d)])} {dayMonth(d)}
              </label>
            ))}
          </div>
        </fieldset>
        {plan.status === "Approved" && (
          <ReasonField value={reason} onChange={setReason} required={dates.some((d) => d <= plan.today)} hint={t("Обязательна, если меняются сегодняшний или прошедшие дни.")} />
        )}
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

export function ExtraDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const { products, error: loadError } = useProducts();
  const [recipeId, setRecipeId] = useState("");
  const [date, setDate] = useState(plan.days.find((d) => d >= plan.today) ?? plan.days[0]);
  const [amount, setAmount] = useState("");
  const [comment, setComment] = useState("");
  const [reason, setReason] = useState("");
  const product = products?.find((p) => p.id === recipeId);
  const needReason = plan.status === "Approved" && date <= plan.today;
  return (
    <Sheet
      open
      onClose={onClose}
      title={t("Дополнительное задание")}
      subtitle={`${plan.number} · ${plan.departmentName}`}
      footer={<DialogFooter form="pp-extra" label={t("Добавить")} busy={busy} onClose={onClose} />}
    >
      <form
        id="pp-extra"
        onSubmit={(e) => {
          e.preventDefault();
          if (!product) return setError(t("Выберите продукт."));
          const n = parseNumber(amount);
          if (!validQuantity(n, product.unit)) return setError(t("Количество — больше нуля, {hint}.", { hint: unitDigits(product.unit) === 0 ? t("целое число") : t("до трёх знаков после запятой") }));
          if (needReason && !reason.trim()) return setError(t("Напишите причину: день уже наступил."));
          void run(`production/plans/${plan.id}/extras`, "POST", { recipeId, date, quantity: n, comment: comment.trim() || null, reason: reason.trim() || null, version: plan.version }, done);
        }}
        className="space-y-3 text-sm"
      >
        <p className="text-ink-2">{t("Задание сверх недельного плана на один день — например, срочный заказ. В план недели не входит, видно отдельной строкой.")}</p>
        <ErrorNote text={loadError} />
        <label className="block">
          <span className="mb-1.5 block font-medium text-ink">{t("Продукт")}</span>
          <select value={recipeId} onChange={(e) => setRecipeId(e.target.value)} className={field}>
            <option value="">{products === null ? t("Загружаем техкарты…") : t("Выберите продукт")}</option>
            {(products ?? []).map((p) => (
              <option key={p.id} value={p.id}>
                {productLabel(p)}
              </option>
            ))}
          </select>
        </label>
        <div className="grid grid-cols-2 gap-2">
          <label>
            <span className="mb-1.5 block font-medium text-ink">{t("День")}</span>
            <select value={date} onChange={(e) => setDate(e.target.value)} className={field}>
              {plan.days.map((d) => (
                <option key={d} value={d}>
                  {t(weekdayShort[weekdayIndex(d)])} {dayMonth(d)}
                </option>
              ))}
            </select>
          </label>
          <label>
            <span className="mb-1.5 block font-medium text-ink">{t("Количество, {unit}", { unit: product?.unit ?? "" })}</span>
            <input value={amount} onChange={(e) => setAmount(e.target.value)} inputMode="decimal" className={field} />
          </label>
        </div>
        <label className="block">
          <span className="mb-1.5 block font-medium text-ink">{t("Комментарий")}</span>
          <input value={comment} onChange={(e) => setComment(e.target.value)} maxLength={1000} className={field} />
        </label>
        {plan.status === "Approved" && <ReasonField value={reason} onChange={setReason} required={needReason} />}
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

// ---------- Предложения мастера ----------

/** Предложение мастера по неделе: изменить недельный план (текстом) или дополнительное задание на день. */
export function ProposeDialog({ plan, onClose }: { plan: PlanView; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const { products } = useProducts();
  const [kind, setKind] = useState<"WeekChange" | "Extra">("WeekChange");
  const [recipeId, setRecipeId] = useState("");
  const [date, setDate] = useState(plan.days.find((d) => d >= plan.today) ?? plan.days[0]);
  const [amount, setAmount] = useState("");
  const [text, setText] = useState("");
  const product = products?.find((p) => p.id === recipeId);
  return (
    <Sheet
      open
      onClose={onClose}
      title={t("Предложить изменение")}
      subtitle={`${plan.number} · ${plan.departmentName}`}
      footer={<DialogFooter form="pp-propose" label={t("Отправить")} busy={busy} onClose={onClose} />}
    >
      <form
        id="pp-propose"
        onSubmit={(e) => {
          e.preventDefault();
          if (!text.trim()) return setError(t("Напишите, почему предлагаете изменение."));
          if (kind === "WeekChange") return void run(`production/plans/${plan.id}/proposals`, "POST", { kind, text: text.trim() }, done);
          if (!product) return setError(t("Выберите продукт."));
          const n = parseNumber(amount);
          if (!validQuantity(n, product.unit)) return setError(t("Количество — больше нуля, {hint}.", { hint: unitDigits(product.unit) === 0 ? t("целое число") : t("до трёх знаков после запятой") }));
          void run(`production/plans/${plan.id}/proposals`, "POST", { kind, recipeId, date, quantity: n, text: text.trim() }, done);
        }}
        className="space-y-3 text-sm"
      >
        <p className="text-ink-2">{t("Утверждённый план меняет только начальник производства — он получит уведомление и примет или отклонит предложение. Количество за день и перенос предлагают из ячейки дня.")}</p>
        <div className="flex gap-1 rounded-lg bg-muted p-1" role="tablist">
          {(["WeekChange", "Extra"] as const).map((k) => (
            <button key={k} type="button" role="tab" aria-selected={kind === k} onClick={() => setKind(k)} className={`flex-1 rounded-md px-2 py-1.5 ${kind === k ? "bg-surface font-medium text-ink shadow-sm" : "text-ink-2"}`}>
              {t(proposalKindLabel[k])}
            </button>
          ))}
        </div>
        {kind === "Extra" && (
          <>
            <select value={recipeId} onChange={(e) => setRecipeId(e.target.value)} className={field} aria-label={t("Продукт")}>
              <option value="">{products === null ? t("Загружаем техкарты…") : t("Выберите продукт")}</option>
              {(products ?? []).map((p) => (
                <option key={p.id} value={p.id}>
                  {productLabel(p)}
                </option>
              ))}
            </select>
            <div className="grid grid-cols-2 gap-2">
              <select value={date} onChange={(e) => setDate(e.target.value)} className={field} aria-label={t("День")}>
                {plan.days.map((d) => (
                  <option key={d} value={d}>
                    {t(weekdayShort[weekdayIndex(d)])} {dayMonth(d)}
                  </option>
                ))}
              </select>
              <input value={amount} onChange={(e) => setAmount(e.target.value)} inputMode="decimal" className={field} placeholder={t("Количество, {unit}", { unit: product?.unit ?? "" })} />
            </div>
          </>
        )}
        <textarea value={text} onChange={(e) => setText(e.target.value)} maxLength={2000} className={textarea} placeholder={kind === "WeekChange" ? t("Что изменить в плане недели и почему") : t("Почему нужно дополнительное задание")} />
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}

/** Решение начальника производства: принять (изменение входит в план с причиной из предложения) или отклонить — с причиной. */
export function DecideDialog({ plan, proposal, accept, onClose }: { plan: PlanView; proposal: PlanProposal; accept: boolean; onClose: () => void }) {
  const t = useT();
  const done = useDone(onClose);
  const { busy, error, setError, run } = useAction();
  const [comment, setComment] = useState("");
  return (
    <Sheet
      open
      onClose={onClose}
      title={accept ? t("Принять предложение") : t("Отклонить предложение")}
      subtitle={`${t(proposalKindLabel[proposal.kind])} · ${proposal.authorName}`}
      footer={<DialogFooter form="pp-decide" label={accept ? t("Принять") : t("Отклонить")} busy={busy} onClose={onClose} danger={!accept} />}
    >
      <form
        id="pp-decide"
        onSubmit={(e) => {
          e.preventDefault();
          if (!accept && !comment.trim()) return setError(t("Напишите причину отказа — её увидит мастер."));
          void run(`production/plans/proposals/${proposal.id}/${accept ? "accept" : "reject"}`, "POST", { comment: comment.trim() || null }, done);
        }}
        className="space-y-3 text-sm text-ink-2"
      >
        <p className="rounded-lg bg-muted/50 px-3 py-2 text-ink">{proposal.text}</p>
        {accept && proposal.kind !== "WeekChange" && <p>{t("Изменение сразу войдёт в план {n}; в истории будет указано, что это предложение мастера.", { n: plan.number })}</p>}
        {accept && proposal.kind === "WeekChange" && <p>{t("Изменение недельного плана вносится корректировкой: примите предложение и начните корректировку.")}</p>}
        <label className="block">
          <span className="mb-1.5 block font-medium text-ink">
            {t("Комментарий")}
            {accept && <span className="font-normal text-ink-3"> {t("необязательно")}</span>}
          </span>
          <textarea value={comment} onChange={(e) => setComment(e.target.value)} maxLength={2000} className={textarea} />
        </label>
        <ErrorNote text={error} />
      </form>
    </Sheet>
  );
}
