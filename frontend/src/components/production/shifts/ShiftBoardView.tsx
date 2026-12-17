"use client";

import Link from "next/link";
import { useState } from "react";
import { ChevronLeft, ChevronRight, Clock3, Factory, PlayCircle, UserRound, Users } from "lucide-react";
import { useT } from "@/i18n/client";
import { quantity } from "@/lib/procurement";
import { dayRu, shiftStatusLabel, shiftStatusTone } from "@/lib/production";
import { addDay, minutesText, shiftPlan, shiftsHref, windowLabel, type BoardShift, type BoardWorkshop, type ShiftBoard } from "@/lib/production-shifts";
import { primary, secondary } from "../ProdKit";
import { OpenShiftWizard, type WizardStart } from "./OpenShiftWizard";

/**
 * Смены цехов за день: по каждому цеху — смены по номерам (открытые: мастер, время, явка, план и факт, простои; введённые без состава) и
 * задания дня, по которым смена ещё не открыта (кнопка «Открыть смену» — сразу с цехом, номером и заданием). Начальник производства видит все
 * цеха, мастер — свои.
 */
export function ShiftBoardView({ board, openOnStart }: { board: ShiftBoard; openOnStart?: boolean }) {
  const t = useT();
  const canOpen = board.workshops.some((w) => w.canOpen);
  const [start, setStart] = useState<WizardStart | null>(openOnStart && canOpen ? {} : null);

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-2">
        <div className="inline-flex items-center rounded-lg border border-line bg-surface">
          <Link href={shiftsHref(addDay(board.date, -1))} aria-label={t("Предыдущий день")} className="grid size-9 place-items-center text-ink-2 hover:text-ink">
            <ChevronLeft className="size-4" aria-hidden />
          </Link>
          <span className="px-2 text-sm font-semibold tabular-nums text-ink">{dayRu(board.date)}</span>
          <Link href={shiftsHref(addDay(board.date, 1))} aria-label={t("Следующий день")} className="grid size-9 place-items-center text-ink-2 hover:text-ink">
            <ChevronRight className="size-4" aria-hidden />
          </Link>
        </div>
        {board.date !== board.today && (
          <Link href={shiftsHref()} className={`${secondary} h-9`}>
            {t("Сегодня")}
          </Link>
        )}
        {canOpen && (
          <button type="button" onClick={() => setStart({})} className={`${primary} ml-auto h-9`}>
            <PlayCircle className="size-4" aria-hidden /> {t("Открыть смену")}
          </button>
        )}
      </div>

      {board.workshops.length === 0 ? (
        <section className="flex flex-col items-center rounded-2xl border border-line bg-surface px-6 py-12 text-center">
          <span className="grid size-12 place-items-center rounded-2xl bg-accent-soft text-accent-strong">
            <Factory className="size-6" aria-hidden />
          </span>
          <h2 className="mt-3 text-base font-semibold text-ink">{t("Цехов нет")}</h2>
          <p className="mt-1 max-w-md text-sm text-ink-2">{t("Начальник производства отмечает цеха и мастеров в «Плане» → «Цеха».")}</p>
        </section>
      ) : (
        board.workshops.map((w) => <WorkshopCard key={w.departmentId} w={w} onOpen={(s) => setStart({ departmentId: w.departmentId, ...s })} />)
      )}

      <OpenShiftWizard open={start !== null} onClose={() => setStart(null)} workshops={board.workshops} date={board.date} start={start} />
    </div>
  );
}

function WorkshopCard({ w, onOpen }: { w: BoardWorkshop; onOpen: (s: WizardStart) => void }) {
  const t = useT();
  return (
    <section className="rounded-2xl border border-line bg-surface p-4" aria-label={w.name}>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <h2 className="text-base font-semibold text-ink">{w.name}</h2>
        {w.isMaster && <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[11px] font-semibold text-accent-strong">{t("мой цех")}</span>}
        <span className="text-xs text-ink-3">{t("Смен в день: {n}", { n: w.shiftsPerDay })}</span>
      </div>
      <div className={`grid gap-3 ${w.windows.length > 1 ? "lg:grid-cols-2" : ""} ${w.windows.length > 2 ? "2xl:grid-cols-3" : ""}`}>
        {w.windows.map((win) => {
          const shifts = w.shifts.filter((s) => s.shiftNo === win.shiftNo);
          const tasks = w.tasks.filter((task) => !task.openedShiftNos.includes(win.shiftNo));
          return (
            <div key={win.shiftNo} className="rounded-xl border border-line bg-muted/30 p-3">
              <div className="mb-2 flex items-center gap-2">
                <span className="text-sm font-semibold text-ink">{t("смена {n}", { n: win.shiftNo })}</span>
                <span className="inline-flex items-center gap-1 text-xs tabular-nums text-ink-3">
                  <Clock3 className="size-3.5" aria-hidden /> {windowLabel(win.startsAt, win.endsAt)}
                </span>
              </div>
              <ul className="space-y-2">
                {shifts.map((s) => (
                  <li key={s.id}>
                    <ShiftCard s={s} />
                  </li>
                ))}
              </ul>
              {tasks.length > 0 && (
                <ul className={`space-y-1.5 ${shifts.length > 0 ? "mt-2" : ""}`}>
                  {tasks.map((task) => {
                    const plan = shiftPlan(task.shifts, win.shiftNo);
                    return (
                      <li key={task.orderId} className="flex flex-wrap items-center gap-2 rounded-lg border border-dashed border-line bg-surface px-3 py-2">
                        <span className="min-w-0 flex-1 text-sm">
                          <span className="text-ink">{task.productName}</span>
                          <span className="block text-xs tabular-nums text-ink-3">
                            {task.number}
                            {plan !== null ? ` · ${t("план смены: {q}", { q: `${quantity(plan)} ${t(task.unit)}` })}` : ` · ${t("план задания: {q}", { q: `${quantity(task.plannedQty)} ${t(task.unit)}` })}`}
                          </span>
                        </span>
                        {w.canOpen && (
                          <button type="button" onClick={() => onOpen({ shiftNo: win.shiftNo, orderId: task.orderId })} className={`${secondary} h-8 text-xs`}>
                            <PlayCircle className="size-3.5" aria-hidden /> {t("Открыть смену")}
                          </button>
                        )}
                      </li>
                    );
                  })}
                </ul>
              )}
              {shifts.length === 0 && tasks.length === 0 && <p className="text-xs text-ink-3">{t("Заданий на эту смену нет")}</p>}
            </div>
          );
        })}
      </div>
    </section>
  );
}

function ShiftCard({ s }: { s: BoardShift }) {
  const t = useT();
  const down = minutesText(s.downtimeMinutes);
  return (
    <Link href={`/production/shifts/${s.id}`} className="block rounded-lg border border-line bg-surface px-3 py-2 hover:border-accent/50">
      <span className="flex flex-wrap items-center gap-2">
        <span className="font-medium tabular-nums text-accent-strong">{s.number}</span>
        <span className={`inline-flex rounded-md px-1.5 py-0.5 text-[11px] font-semibold ${shiftStatusTone[s.status]}`}>{t(shiftStatusLabel[s.status])}</span>
        {s.kind === "Correction" && <span className="text-[11px] text-warn">{t("корректировка")}</span>}
        {!s.opened && <span className="rounded bg-muted px-1.5 py-0.5 text-[11px] text-ink-3">{t("без состава")}</span>}
      </span>
      <span className="mt-0.5 block text-sm text-ink">{s.productName}</span>
      <span className="mt-1 flex flex-wrap gap-x-3 gap-y-0.5 text-xs tabular-nums text-ink-2">
        {s.masterName && (
          <span className="inline-flex items-center gap-1">
            <UserRound className="size-3.5 text-ink-3" aria-hidden /> {s.masterName}
          </span>
        )}
        {s.opened && (
          <span className="inline-flex items-center gap-1">
            <Users className="size-3.5 text-ink-3" aria-hidden /> {t("на месте {p} из {n}", { p: s.present, n: s.crew })}
            {s.absent > 0 && <span className="text-bad"> · {t("отсутствуют {n}", { n: s.absent })}</span>}
            {s.unchecked > 0 && <span className="text-warn"> · {t("не проверено {n}", { n: s.unchecked })}</span>}
          </span>
        )}
        <span>
          {s.planQty !== null && `${t("план {q}", { q: quantity(s.planQty) })} · `}
          {t("факт {q}", { q: s.goodOutput !== null ? `${quantity(s.goodOutput)} ${t(s.unit)}` : "—" })}
        </span>
        {s.downtimeMinutes > 0 && (
          <span className="text-warn">{down.h > 0 ? t("простои {h} ч {m} мин", { h: down.h, m: down.m }) : t("простои {m} мин", { m: down.m })}</span>
        )}
      </span>
    </Link>
  );
}
