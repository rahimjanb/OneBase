"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import {
  AlertTriangle,
  Ban,
  CalendarPlus,
  ChevronLeft,
  ChevronRight,
  CircleCheckBig,
  GitBranch,
  ListPlus,
  MessageSquarePlus,
  Pencil,
  Settings2,
  Shuffle,
} from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity, stampRu } from "@/lib/procurement";
import {
  addDays,
  mismatched,
  planHref,
  weekLabel,
  weekStartOf,
  workshopSettingsHref,
  type PlanProposal,
  type PlanView,
  type PlanWeekOverview,
  type PlanWeekRow,
} from "@/lib/production-plan";
import { card, primary, secondary } from "../ProdKit";
import { DayDialog } from "./DayDialog";
import { ApproveDialog, CancelDialog, CreatePlanDialog, DecideDialog, DistributeDialog, ExtraDialog, LinesDialog, ProposeDialog, ReviseDialog } from "./PlanDialogs";
import { PlanGrid, type CellTarget } from "./PlanGrid";
import { PlanHistory, PlanMaterials, PlanProposals, PlanTotals } from "./PlanSections";
import { PlanStatusPill } from "./plan-kit";

type Dialog =
  | { kind: "create" | "lines" | "approve" | "revise" | "cancel" | "distribute" | "extra" | "propose" }
  | { kind: "day"; target: CellTarget }
  | { kind: "decide"; proposal: PlanProposal; accept: boolean }
  | null;

/**
 * «Производство → План»: неделя (переключатель), цеха недели (статус плана, расхождения, предложения) и план выбранного цеха —
 * недельный календарь, итоги, сырьё, предложения мастеров, версии и история. Кнопки — по правам из ответа сервера (plan.can).
 */
export function PlanScreen({ overview, workshopId, plan }: { overview: PlanWeekOverview; workshopId: string | null; plan: PlanView | null }) {
  const t = useT();
  const [dialog, setDialog] = useState<Dialog>(null);
  const close = () => setDialog(null);
  const row = overview.workshops.find((w) => w.departmentId === workshopId);

  return (
    <div className="mx-auto max-w-[1600px] space-y-4">
      <WeekBar overview={overview} workshopId={workshopId} />
      <div className="grid gap-4 2xl:grid-cols-[260px_minmax(0,1fr)]">
        <Workshops overview={overview} selected={workshopId} />
        <div className="min-w-0 space-y-4">
          {!row ? (
            <NoWorkshops canPlan={overview.canPlan} />
          ) : !plan ? (
            <NoPlan overview={overview} row={row} onCreate={() => setDialog({ kind: "create" })} />
          ) : (
            <PlanBody plan={plan} open={setDialog} />
          )}
        </div>
      </div>

      {dialog?.kind === "create" && row && <CreatePlanDialog week={overview.weekStart} workshopId={row.departmentId} workshopName={row.name} onClose={close} />}
      {plan && dialog?.kind === "lines" && <LinesDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "approve" && <ApproveDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "revise" && <ReviseDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "cancel" && <CancelDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "distribute" && <DistributeDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "extra" && <ExtraDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "propose" && <ProposeDialog plan={plan} onClose={close} />}
      {plan && dialog?.kind === "day" && <DayDialog plan={plan} target={dialog.target} onClose={close} />}
      {plan && dialog?.kind === "decide" && <DecideDialog plan={plan} proposal={dialog.proposal} accept={dialog.accept} onClose={close} />}
    </div>
  );
}

/** Неделя: назад, вперёд, текущая, выбор даты; «Цехи» — начальнику производства: переход в «Настройки производства». */
function WeekBar({ overview, workshopId }: { overview: PlanWeekOverview; workshopId: string | null }) {
  const t = useT();
  const router = useRouter();
  const week = overview.weekStart;
  const current = weekStartOf(overview.today);
  const when = week === current ? t("текущая неделя") : week < current ? t("прошедшая неделя") : t("будущая неделя");
  const arrow = "grid size-9 place-items-center rounded-lg border border-line text-ink-2 hover:bg-muted";
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-2xl border border-line bg-surface px-3 py-2">
      <Link href={planHref(addDays(week, -7), workshopId)} aria-label={t("Предыдущая неделя")} className={arrow}>
        <ChevronLeft className="size-4" aria-hidden />
      </Link>
      <div className="min-w-44 px-1 text-center">
        <p className="text-base font-semibold tabular-nums text-ink">{weekLabel(week)}</p>
        <p className="text-xs text-ink-3">{when}</p>
      </div>
      <Link href={planHref(addDays(week, 7), workshopId)} aria-label={t("Следующая неделя")} className={arrow}>
        <ChevronRight className="size-4" aria-hidden />
      </Link>
      {week !== current && (
        <Link href={planHref(current, workshopId)} className={secondary}>
          {t("Текущая неделя")}
        </Link>
      )}
      <label className="ml-auto flex items-center gap-2 text-sm text-ink-3">
        <span className="max-sm:sr-only">{t("Неделя с датой")}</span>
        <input
          type="date"
          value={week}
          onChange={(e) => e.target.value && router.push(planHref(weekStartOf(e.target.value), workshopId))}
          className="h-9 rounded-lg border border-line bg-surface px-2 text-sm text-ink"
        />
      </label>
      {overview.canPlan && (
        <Link href={workshopId ? `${workshopSettingsHref}?workshop=${workshopId}` : workshopSettingsHref} className={secondary}>
          <Settings2 className="size-4" aria-hidden /> {t("Цехи")}
        </Link>
      )}
    </div>
  );
}

function rowStatus(row: PlanWeekRow, t: ReturnType<typeof useT>): string {
  if (row.approvedVersion !== null && row.draftVersion !== null) return t("утверждён, версия {a}; корректировка {b}", { a: row.approvedVersion, b: row.draftVersion });
  if (row.approvedVersion !== null) return t("утверждён, версия {n}", { n: row.approvedVersion });
  if (row.draftVersion !== null) return t("черновик, версия {n}", { n: row.draftVersion });
  return t("плана нет");
}

/** Цеха недели: выбранный выделен; у каждого — статус плана, итоги, расхождения и предложения мастеров. */
function Workshops({ overview, selected }: { overview: PlanWeekOverview; selected: string | null }) {
  const t = useT();
  if (overview.workshops.length === 0) return <div className="max-2xl:hidden" />;
  return (
    <nav aria-label={t("Цеха")} className="flex gap-2 overflow-x-auto pb-1 2xl:flex-col 2xl:overflow-visible 2xl:pb-0">
      {overview.workshops.map((w) => {
        const active = w.departmentId === selected;
        return (
          <Link
            key={w.departmentId}
            href={planHref(overview.weekStart, w.departmentId)}
            aria-current={active ? "page" : undefined}
            className={`min-w-52 shrink-0 rounded-xl border px-3 py-2.5 text-sm 2xl:min-w-0 ${active ? "border-accent bg-accent-soft" : "border-line bg-surface hover:bg-muted"}`}
          >
            <span className="flex items-center justify-between gap-2">
              <span className="truncate font-medium text-ink">{w.name}</span>
              {w.isMaster && <span className="shrink-0 rounded bg-muted px-1.5 text-xs text-ink-2">{t("мой цех")}</span>}
            </span>
            <span className={`block text-xs ${w.approvedVersion !== null ? "text-ink-2" : "text-ink-3"}`}>{rowStatus(w, t)}</span>
            {w.totals.length > 0 && <span className="block text-xs tabular-nums text-ink-3">{w.totals.map((u) => `${quantity(u.planned)} ${u.unit}`).join(" · ")}</span>}
            {(w.mismatches > 0 || w.pendingProposals > 0) && (
              <span className="mt-1 flex flex-wrap gap-1">
                {w.mismatches > 0 && (
                  <span className="inline-flex items-center gap-1 rounded bg-warn-soft px-1.5 text-xs font-medium text-warn">
                    <AlertTriangle className="size-3" aria-hidden /> {t("расхождений: {n}", { n: w.mismatches })}
                  </span>
                )}
                {w.pendingProposals > 0 && <span className="rounded bg-accent-soft px-1.5 text-xs font-medium text-accent-strong">{t("предложений: {n}", { n: w.pendingProposals })}</span>}
              </span>
            )}
          </Link>
        );
      })}
    </nav>
  );
}

function NoWorkshops({ canPlan }: { canPlan: boolean }) {
  const t = useT();
  return (
    <div className={`${card} text-center`}>
      <p className="font-medium text-ink">{t("Цехов для планирования нет")}</p>
      <p className="mt-1 text-sm text-ink-3">
        {canPlan
          ? t("Создайте цехи в «Настройки → Отделы → Производство → Цехи»: рабочие дни, смены, мастера и сотрудники.")
          : t("Цехи настраивает начальник производства; мастер видит план своего цеха.")}
      </p>
      {canPlan && (
        <Link href={workshopSettingsHref} className={`${primary} mt-3`}>
          <Settings2 className="size-4" aria-hidden /> {t("Настроить цехи")}
        </Link>
      )}
    </div>
  );
}

function NoPlan({ overview, row, onCreate }: { overview: PlanWeekOverview; row: PlanWeekRow; onCreate: () => void }) {
  const t = useT();
  return (
    <div className={`${card} text-center`}>
      <p className="font-medium text-ink">{t("План цеха «{name}» на неделю {week} не составлен", { name: row.name, week: weekLabel(overview.weekStart) })}</p>
      <p className="mt-1 text-sm text-ink-3">{overview.canPlan ? t("Составьте черновик: продукты, количество, ответственные — и утвердите.") : t("Недельный план составляет и утверждает начальник производства.")}</p>
      {overview.canPlan && (
        <button type="button" onClick={onCreate} className={`${primary} mt-3`}>
          <CalendarPlus className="size-4" aria-hidden /> {t("Составить план")}
        </button>
      )}
    </div>
  );
}

function PlanBody({ plan, open }: { plan: PlanView; open: (dialog: Dialog) => void }) {
  const t = useT();
  const can = plan.can;
  const gaps = mismatched(plan.lines);
  const pending = plan.proposals.filter((p) => p.status === "Pending").length;
  const interactive = can.days || can.shifts || can.createOrders || can.propose;
  return (
    <>
      <section className={card}>
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 className="flex flex-wrap items-center gap-2 text-lg font-semibold text-ink">
              {plan.departmentName}
              <span className="text-sm font-normal text-ink-3">
                {plan.number} · {t("версия {n}", { n: plan.versionNo })}
              </span>
              <PlanStatusPill status={plan.status} />
            </h2>
            <p className="mt-0.5 text-sm text-ink-3">
              {t("Составил {name} {at}", { name: plan.createdByName, at: stampRu(plan.createdAt) })}
              {plan.approvedByName && ` · ${t("утвердил {name} {at}", { name: plan.approvedByName, at: stampRu(plan.approvedAt) })}`}
            </p>
            {plan.reason && <p className="mt-1 text-sm text-ink-2">{t("Причина корректировки: {text}", { text: plan.reason })}</p>}
            {plan.comment && <p className="mt-1 text-sm text-ink-2">{plan.comment}</p>}
            {plan.cancelReason && <p className="mt-1 text-sm text-bad">{t("Причина отмены: {text}", { text: plan.cancelReason })}</p>}
          </div>
          <div className="flex flex-wrap gap-2">
            {can.cancel && (
              <button type="button" onClick={() => open({ kind: "cancel" })} className={`${secondary} text-bad`}>
                <Ban className="size-4" aria-hidden /> {plan.status === "Draft" && plan.revisesId ? t("Отменить корректировку") : t("Отменить")}
              </button>
            )}
            {can.revise && (
              <button type="button" onClick={() => open({ kind: "revise" })} className={secondary}>
                <GitBranch className="size-4" aria-hidden /> {t("Корректировка")}
              </button>
            )}
            {can.propose && (
              <button type="button" onClick={() => open({ kind: "propose" })} className={secondary}>
                <MessageSquarePlus className="size-4" aria-hidden /> {t("Предложить изменение")}
              </button>
            )}
            {can.days && plan.lines.length > 0 && (
              <button type="button" onClick={() => open({ kind: "distribute" })} className={secondary}>
                <Shuffle className="size-4" aria-hidden /> {t("Распределить по дням")}
              </button>
            )}
            {can.days && (
              <button type="button" onClick={() => open({ kind: "extra" })} className={secondary}>
                <ListPlus className="size-4" aria-hidden /> {t("Дополнительное задание")}
              </button>
            )}
            {can.edit && (
              <button type="button" onClick={() => open({ kind: "lines" })} className={plan.lines.length === 0 ? primary : secondary}>
                <Pencil className="size-4" aria-hidden /> {t("Продукты плана")}
              </button>
            )}
            {can.approve && plan.lines.length > 0 && (
              <button type="button" onClick={() => open({ kind: "approve" })} className={primary}>
                <CircleCheckBig className="size-4" aria-hidden /> {t("Утвердить")}
              </button>
            )}
          </div>
        </div>

        <div className="mt-3 space-y-2">
          {plan.status === "Draft" && plan.revisesId && plan.approvedId && (
            <Banner tone="info">
              {t("Корректировка версии {n}: пока она не утверждена, действует версия {n}.", { n: plan.revisesVersion ?? "" })}{" "}
              <Link href={planHref(plan.weekStart, plan.departmentId, plan.approvedId)} className="font-medium text-accent-strong hover:underline">
                {t("Открыть действующую")}
              </Link>
            </Banner>
          )}
          {plan.status === "Approved" && plan.draftId && (
            <Banner tone="info">
              {t("Идёт корректировка плана — до её утверждения или отмены дни этой версии не меняют.")}{" "}
              <Link href={planHref(plan.weekStart, plan.departmentId, plan.draftId)} className="font-medium text-accent-strong hover:underline">
                {t("Открыть корректировку")}
              </Link>
            </Banner>
          )}
          {plan.status === "Superseded" && (
            <Banner tone="info">
              {t("Эта версия заменена новой.")}{" "}
              {plan.approvedId && (
                <Link href={planHref(plan.weekStart, plan.departmentId, plan.approvedId)} className="font-medium text-accent-strong hover:underline">
                  {t("Открыть действующую версию")}
                </Link>
              )}
            </Banner>
          )}
          {plan.status === "Draft" && !plan.revisesId && plan.lines.length > 0 && (
            <Banner tone="info">{t("Черновик: мастера увидят дневные задания после утверждения. Дни можно разложить заранее или оставить — при утверждении объём разложится поровну по рабочим дням.")}</Banner>
          )}
          {gaps.length > 0 && plan.status !== "Cancelled" && (
            <Banner tone="warn">
              {t("Сумма дневных планов не совпадает с недельным планом: {list}.", {
                list: gaps.map((l) => `${l.productName} (${l.gap > 0 ? "+" : "−"}${quantity(Math.abs(l.gap))} ${l.unit})`).join(", "),
              })}
            </Banner>
          )}
          {pending > 0 && (
            <Banner tone="info">
              <a href="#proposals" className="font-medium text-accent-strong hover:underline">
                {t("Предложений мастеров ждут решения: {n}", { n: pending })}
              </a>
            </Banner>
          )}
        </div>
      </section>

      <PlanGrid plan={plan} onCell={interactive && (plan.status === "Approved" || plan.status === "Draft") ? (target) => open({ kind: "day", target }) : null} />
      {interactive && (plan.status === "Approved" || plan.status === "Draft") && (
        <p className="text-xs text-ink-3">{t("Нажмите на день, чтобы изменить объём, перенести, разделить по сменам, создать задание на выпуск или предложить изменение.")}</p>
      )}

      <div className="grid gap-4 min-[1800px]:grid-cols-2">
        <PlanTotals plan={plan} />
        <PlanMaterials plan={plan} />
      </div>
      <PlanProposals plan={plan} onDecide={(proposal, accept) => open({ kind: "decide", proposal, accept })} />
      <PlanHistory plan={plan} />
    </>
  );
}

function Banner({ tone, children }: { tone: "info" | "warn"; children: React.ReactNode }) {
  return (
    <p className={`flex items-start gap-2 rounded-lg px-3 py-2 text-sm ${tone === "warn" ? "bg-warn-soft text-ink" : "bg-muted/60 text-ink-2"}`}>
      {tone === "warn" && <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warn" aria-hidden />}
      <span>{children}</span>
    </p>
  );
}
