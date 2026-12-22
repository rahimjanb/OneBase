"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ChevronDown, Crown, Loader2, Pause, Play, Plus, UserMinus, UserRoundX, X } from "lucide-react";
import { button, danger, field, primary } from "@/components/ai/form";
import { Badge, Card, ErrorText, Label, textarea, useAction } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import {
  dayLabel,
  dayText,
  dayTone,
  dismissalReasons,
  eventLabel,
  myDepartmentApi,
  reasonLabel,
  requestStatusLabel,
  requestStatusTone,
  requestTypeLabel,
  timeText,
  vacancyStatusLabel,
  vacancyStatusTone,
  type DepartmentPerson,
  type DepartmentRequest,
  type DepartmentVacancy,
  type MyDepartmentView,
  type StaffEvent,
} from "@/lib/my-department";
import { recruitmentApi } from "@/lib/recruitment";

export type MyDepartmentTab = "people" | "shifts" | "work" | "stats" | "requests";

/** Куда можно перейти: разделы, которые пользователю открыты (иначе — просто текст без ссылки). */
export type MyDepartmentLinks = { production: boolean; tasks: boolean; vacancies: boolean; hr: boolean };

const tabs: [MyDepartmentTab, string][] = [
  ["people", "Сотрудники"],
  ["shifts", "Смены"],
  ["work", "Задания"],
  ["stats", "Статистика"],
  ["requests", "Кадровые заявки"],
];

const orderStatus: Record<string, string> = { Draft: "Черновик", Released: "Выпущено", InProgress: "В работе", Completed: "Закрыто", Cancelled: "Отменено" };
const shiftStatus: Record<string, string> = { Draft: "Ввод", Closed: "Ждёт утверждения", Approved: "Утверждена", Superseded: "Заменена", Cancelled: "Отменена" };
const taskStatus: Record<string, string> = { New: "Новая", InProgress: "В работе", Review: "На проверке", Done: "Выполнена", Cancelled: "Отменена" };
const qty = (n: number | null) => (n === null ? "—" : n.toLocaleString("ru-RU", { maximumFractionDigits: 3 }));

type Form = { kind: "hiring" } | { kind: "replacement"; person: DepartmentPerson | null } | { kind: "dismissal"; person: DepartmentPerson | null };

/**
 * «Мой отдел» — рабочее место руководителя подразделения. Вкладки: сотрудники (люди Verifix и OneBase, должности, руководители, явка сегодня),
 * смены (графики и сменные отчёты производства), задания (задания на выпуск и задачи отдела), статистика и кадровые заявки (вакансия, замена,
 * увольнение; пауза, возобновление и закрытие вакансий; история решений). Все действия — через API, права проверяет сервер.
 */
export function MyDepartment({ initial, tab: initialTab, links }: { initial: MyDepartmentView; tab: MyDepartmentTab; links: MyDepartmentLinks }) {
  const t = useT();
  const router = useRouter();
  const [data, setData] = useState(initial);
  const [tab, setTab] = useState<MyDepartmentTab>(initialTab);
  const [form, setForm] = useState<Form | null>(null);
  const { busy, error, run } = useAction();
  // После любого действия — тихо перечитать отдел: сводка, счётчик заявок, отметки у сотрудников и действия вакансий идут с сервера.
  const reload = () => void myDepartmentApi.view(data.department.id).then(setData, () => undefined);
  const choose = (next: MyDepartmentTab) => {
    setTab(next);
    const q = new URLSearchParams();
    if (data.departments.length > 1) q.set("department", data.department.id);
    if (next !== "people") q.set("tab", next);
    router.replace(`/my-department${q.size ? `?${q}` : ""}`, { scroll: false });
  };
  const openForm = (next: Form) => {
    setForm(next);
    setTab("requests");
  };
  const s = data.stats;
  const waiting = s.requestsWaiting;

  return (
    <div className="space-y-5">
      {data.departments.length > 1 && (
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <label className="flex w-full max-w-sm items-center gap-2 text-sm text-ink-2">
            {t("Отдел")}
            <select
              className={field}
              value={data.department.id}
              onChange={(e) => {
                const q = new URLSearchParams({ department: e.target.value });
                if (tab !== "people") q.set("tab", tab);
                router.push(`/my-department?${q}`);
              }}
            >
              {data.departments.map((d) => (
                <option key={d.id} value={d.id}>
                  {t(d.name)}
                </option>
              ))}
            </select>
          </label>
          {data.allDepartments && <span className="text-[13px] text-ink-3">{t("Администратор видит все отделы.")}</span>}
        </div>
      )}

      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        <Summary label="Людей в отделе" value={s.people} />
        <Summary label="На месте сегодня" value={data.hrLinked ? s.present : null} note={data.hrLinked && s.late ? t("опоздали: {n}", { n: s.late }) : null} />
        <Summary label="Открытые вакансии" value={s.openVacancies} note={s.vacancyHeadcount ? t("нужно людей: {n}", { n: s.vacancyHeadcount }) : null} />
        <Summary label="Заявки у HR" value={waiting} />
      </div>

      <div role="tablist" className="flex gap-1 overflow-x-auto border-b border-line">
        {tabs.map(([key, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={tab === key}
            onClick={() => choose(key)}
            className={`-mb-px flex h-10 shrink-0 items-center gap-1.5 border-b-2 px-3 text-[14px] font-medium ${tab === key ? "border-accent text-ink" : "border-transparent text-ink-2 hover:text-ink"}`}
          >
            {t(label)}
            {key === "requests" && waiting > 0 && <span className="rounded-full bg-warn-soft px-1.5 text-[12px] tabular-nums text-warn">{waiting}</span>}
          </button>
        ))}
      </div>

      <ErrorText error={error} />

      {tab === "people" && <People data={data} onForm={openForm} />}
      {tab === "shifts" && <Shifts data={data} links={links} />}
      {tab === "work" && <Work data={data} links={links} />}
      {tab === "stats" && <Stats data={data} />}
      {tab === "requests" && (
        <Requests
          data={data}
          links={links}
          form={form}
          onForm={setForm}
          busy={busy}
          run={run}
          onRequest={(r) => {
            setData((d) => ({ ...d, requests: [r, ...d.requests.filter((x) => x.id !== r.id)] }));
            reload();
          }}
          onVacancy={(v) => {
            setData((d) => ({ ...d, vacancies: d.vacancies.map((x) => (x.id === v.id ? v : x)) }));
            reload();
          }}
          reload={reload}
        />
      )}
    </div>
  );
}

function Summary({ label, value, note }: { label: string; value: number | null; note?: string | null }) {
  const t = useT();
  return (
    <div className="rounded-xl border border-line bg-surface px-4 py-3">
      <div className="text-xs text-ink-3">{t(label)}</div>
      <div className="mt-1 text-2xl font-semibold tabular-nums text-ink">{value ?? "—"}</div>
      {note && <div className="text-xs text-ink-3">{note}</div>}
    </div>
  );
}

function Empty({ children }: { children: string }) {
  const t = useT();
  return <p className="rounded-xl border border-dashed border-line p-6 text-center text-sm text-ink-3">{t(children)}</p>;
}

// ---------- Сотрудники ----------

function People({ data, onForm }: { data: MyDepartmentView; onForm: (f: Form) => void }) {
  const t = useT();
  return (
    <div className="grid gap-4 lg:grid-cols-[1fr_300px]">
      <Card title="Сотрудники отдела">
        {!data.hrLinked && (
          <p className="mb-3 rounded-lg bg-muted px-3 py-2 text-xs text-ink-2">
            {t("К отделу не привязаны подразделения Verifix: явки и графиков нет, в списке — пользователи OneBase отдела.")}
          </p>
        )}
        {data.people.length === 0 ? (
          <Empty>В отделе пока никого нет.</Empty>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  <th className="py-2 pr-3 font-medium">{t("Сотрудник")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Должность")}</th>
                  <th className="py-2 pr-3 font-medium">{t("График")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Сегодня")}</th>
                  <th className="py-2 font-medium" />
                </tr>
              </thead>
              <tbody>
                {data.people.map((p) => (
                  <tr key={p.key} className="border-b border-line/60 last:border-0">
                    <td className="py-2 pr-3">
                      <div className="flex items-center gap-1.5 font-medium text-ink">
                        {p.isHead && <Crown aria-label={t("Руководитель")} className="size-3.5 text-warn" />}
                        {p.name}
                      </div>
                      <div className="text-xs text-ink-3">
                        {p.source === "onebase" ? t("только в OneBase") : p.source === "verifix" ? t("Verifix") : t("Verifix и OneBase")}
                        {p.openDismissal !== null && <span className="ml-2 text-bad">{t("заявка на увольнение № {n}", { n: p.openDismissal })}</span>}
                      </div>
                    </td>
                    <td className="py-2 pr-3 text-ink-2">{p.position ?? "—"}</td>
                    <td className="py-2 pr-3 text-ink-2">{p.schedule ?? "—"}</td>
                    <td className="py-2 pr-3">
                      {p.today ? (
                        <span title={p.todayNote ?? undefined}>
                          <Badge className={dayTone[p.today]}>{t(dayLabel[p.today])}</Badge>
                          {p.firstIn && <span className="ml-1.5 text-xs tabular-nums text-ink-3">{timeText(p.firstIn)}</span>}
                          {p.lateMinutes ? <span className="ml-1 text-xs text-warn">+{p.lateMinutes} {t("мин")}</span> : null}
                        </span>
                      ) : (
                        <span className="text-xs text-ink-3">—</span>
                      )}
                    </td>
                    <td className="py-2 text-right">
                      <PersonMenu person={p} onForm={onForm} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
      <div className="space-y-4">
        <Card title="Руководители">
          {data.heads.length === 0 ? (
            <p className="text-sm text-ink-3">
              {t("Не назначены.")}{" "}
              {data.allDepartments ? (
                <Link href="/settings/departments" className="text-accent-strong hover:underline">
                  {t("Назначить в «Настройки → Отделы»")}
                </Link>
              ) : (
                t("Назначает администратор в «Настройки → Отделы».")
              )}
            </p>
          ) : (
            <ul className="space-y-2 text-sm">
              {data.heads.map((h) => (
                <li key={h.userId}>
                  <div className="font-medium text-ink">{h.name}</div>
                  <div className="text-xs text-ink-3">{h.position ?? t("Руководитель отдела")}</div>
                </li>
              ))}
            </ul>
          )}
        </Card>
        <Card title="Должности">
          {data.positions.length === 0 ? (
            <p className="text-sm text-ink-3">—</p>
          ) : (
            <ul className="space-y-1.5 text-sm">
              {data.positions.map((p) => (
                <li key={p.name} className="flex justify-between gap-3">
                  <span className="text-ink-2">{p.name === "Без должности" ? t(p.name) : p.name}</span>
                  <span className="tabular-nums text-ink">{p.people}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  );
}

function PersonMenu({ person, onForm }: { person: DepartmentPerson; onForm: (f: Form) => void }) {
  const t = useT();
  if (person.isHead) return null;
  return (
    <details className="relative inline-block text-left">
      <summary className="inline-flex h-8 cursor-pointer list-none items-center gap-1 rounded-lg border border-line px-2.5 text-xs text-ink-2 hover:bg-muted [&::-webkit-details-marker]:hidden">
        {t("Заявка")}
        <ChevronDown className="size-3.5" />
      </summary>
      <div className="absolute right-0 z-20 mt-1 w-52 rounded-lg border border-line bg-surface-solid p-1 shadow-lg">
        <button type="button" className="flex w-full items-center gap-2 rounded-md px-2.5 py-2 text-left text-sm hover:bg-muted" onClick={() => onForm({ kind: "replacement", person })}>
          <UserRoundX className="size-4 text-ink-3" />
          {t("Заявка на замену")}
        </button>
        <button
          type="button"
          disabled={person.openDismissal !== null}
          className="flex w-full items-center gap-2 rounded-md px-2.5 py-2 text-left text-sm hover:bg-muted disabled:opacity-50"
          onClick={() => onForm({ kind: "dismissal", person })}
        >
          <UserMinus className="size-4 text-ink-3" />
          {t("Заявка на увольнение")}
        </button>
      </div>
    </details>
  );
}

// ---------- Смены ----------

function Shifts({ data, links }: { data: MyDepartmentView; links: MyDepartmentLinks }) {
  const t = useT();
  return (
    <div className="grid gap-4 lg:grid-cols-[300px_1fr]">
      <Card title="Графики работы">
        {data.schedules.length === 0 ? (
          <p className="text-sm text-ink-3">{data.hrLinked ? t("У сотрудников нет графиков в Verifix.") : t("Графики приходят из Verifix — подразделения к отделу не привязаны.")}</p>
        ) : (
          <ul className="space-y-1.5 text-sm">
            {data.schedules.map((s) => (
              <li key={s.name} className="flex justify-between gap-3">
                <span className="text-ink-2">{s.name}</span>
                <span className="tabular-nums text-ink">{s.people}</span>
              </li>
            ))}
          </ul>
        )}
      </Card>
      <Card title="Сменные отчёты за 14 дней">
        {data.shifts.length === 0 ? (
          <Empty>Сменных отчётов по заданиям отдела за 14 дней нет.</Empty>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  <th className="py-2 pr-3 font-medium">{t("Смена")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Продукт")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Оператор")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Мастер")}</th>
                  <th className="py-2 pr-3 text-right font-medium">{t("Годный выход")}</th>
                  <th className="py-2 font-medium">{t("Статус")}</th>
                </tr>
              </thead>
              <tbody>
                {data.shifts.map((s) => (
                  <tr key={s.id} className="border-b border-line/60 last:border-0">
                    <td className="py-2 pr-3">
                      {links.production ? (
                        <Link href={`/production/shifts/${s.id}`} className="font-medium text-accent-strong hover:underline">
                          {s.number}
                        </Link>
                      ) : (
                        <span className="font-medium text-ink">{s.number}</span>
                      )}
                      <div className="text-xs text-ink-3">
                        {dayText(s.date)} · {t("смена {n}", { n: s.shiftNo })}
                        {s.line ? ` · ${s.line}` : ""}
                      </div>
                    </td>
                    <td className="py-2 pr-3 text-ink-2">
                      {s.product}
                      <div className="text-xs text-ink-3">{s.orderNumber}</div>
                    </td>
                    <td className="py-2 pr-3 text-ink-2">{s.operator ?? "—"}</td>
                    <td className="py-2 pr-3 text-ink-2">{s.supervisor ?? "—"}</td>
                    <td className="py-2 pr-3 text-right tabular-nums text-ink">
                      {qty(s.goodOutput)} <span className="text-xs text-ink-3">{s.unit}</span>
                    </td>
                    <td className="py-2">
                      <Badge>{t(shiftStatus[s.status] ?? s.status)}</Badge>
                      {s.kind === "Correction" && <span className="ml-1 text-xs text-ink-3">{t("корректировка")}</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}

// ---------- Задания ----------

function Work({ data, links }: { data: MyDepartmentView; links: MyDepartmentLinks }) {
  const t = useT();
  return (
    <div className="space-y-4">
      <Card title="Производственные задания">
        {data.orders.length === 0 ? (
          <Empty>Открытых заданий на выпуск и заданий за 14 дней нет.</Empty>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-line text-left text-xs text-ink-3">
                  <th className="py-2 pr-3 font-medium">{t("Задание")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Продукт")}</th>
                  <th className="py-2 pr-3 text-right font-medium">{t("План")}</th>
                  <th className="py-2 pr-3 text-right font-medium">{t("Факт")}</th>
                  <th className="py-2 pr-3 font-medium">{t("Мастер")}</th>
                  <th className="py-2 font-medium">{t("Статус")}</th>
                </tr>
              </thead>
              <tbody>
                {data.orders.map((o) => (
                  <tr key={o.id} className="border-b border-line/60 last:border-0">
                    <td className="py-2 pr-3">
                      {links.production ? (
                        <Link href={`/production/orders/${o.id}`} className="font-medium text-accent-strong hover:underline">
                          {o.number}
                        </Link>
                      ) : (
                        <span className="font-medium text-ink">{o.number}</span>
                      )}
                      <div className="text-xs text-ink-3">{dayText(o.plannedDate)}</div>
                    </td>
                    <td className="py-2 pr-3 text-ink-2">{o.product}</td>
                    <td className="py-2 pr-3 text-right tabular-nums text-ink">
                      {qty(o.plannedQty)} <span className="text-xs text-ink-3">{o.unit}</span>
                    </td>
                    <td className="py-2 pr-3 text-right tabular-nums text-ink">{qty(o.outputQty)}</td>
                    <td className="py-2 pr-3 text-ink-2">{o.responsible ?? "—"}</td>
                    <td className="py-2">
                      <Badge>{t(orderStatus[o.status] ?? o.status)}</Badge>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
      <Card title="Задачи отдела">
        {data.tasks.length === 0 ? (
          <Empty>Открытых задач у отдела нет.</Empty>
        ) : (
          <ul className="divide-y divide-line/60 text-sm">
            {data.tasks.map((task) => (
              <li key={task.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                <div className="min-w-0">
                  {links.tasks ? (
                    <Link href={`/tasks/task/${task.id}`} className="font-medium text-ink hover:text-accent-strong hover:underline">
                      {task.title}
                    </Link>
                  ) : (
                    <span className="font-medium text-ink">{task.title}</span>
                  )}
                  <div className="text-xs text-ink-3">
                    {task.assignee ?? t("без исполнителя")} · {t(taskStatus[task.status] ?? task.status)}
                  </div>
                </div>
                <span className={`text-xs tabular-nums ${task.overdue ? "font-medium text-bad" : "text-ink-3"}`}>
                  {task.due ? `${t("срок")} ${dayText(task.due)}` : t("без срока")}
                  {task.overdue && ` · ${t("просрочена")}`}
                </span>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}

// ---------- Статистика ----------

function Stats({ data }: { data: MyDepartmentView }) {
  const t = useT();
  const s = data.stats;
  const day = [
    ["На месте вовремя", s.present - s.late, "bg-ok"],
    ["Опоздали", s.late, "bg-warn"],
    ["Нет на работе", s.absent, "bg-bad"],
    ["Отпуск / больничный", s.onLeave, "bg-ink-4"],
    ["Ещё не пришли", s.notYet, "bg-line-strong"],
  ] as const;
  const counted = day.reduce((sum, [, n]) => sum + n, 0);
  const requests = data.requests;
  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <Card title={t("Явка сегодня, {date}", { date: dayText(data.today) })}>
        {!data.hrLinked ? (
          <p className="text-sm text-ink-3">{t("Явка считается по Verifix — подразделения к отделу не привязаны.")}</p>
        ) : (
          <>
            <div className="flex h-3 overflow-hidden rounded-full bg-muted" aria-hidden>
              {counted > 0 && day.map(([label, n, tone]) => (n > 0 ? <span key={label} className={`${tone} border-r-2 border-surface last:border-0`} style={{ width: `${(n / counted) * 100}%` }} /> : null))}
            </div>
            <ul className="mt-3 space-y-1.5 text-sm">
              {day.map(([label, n, tone]) => (
                <li key={label} className="flex items-center justify-between gap-3">
                  <span className="flex items-center gap-2 text-ink-2">
                    <span className={`size-2 rounded-full ${tone}`} />
                    {t(label)}
                  </span>
                  <span className="tabular-nums text-ink">{n}</span>
                </li>
              ))}
              <li className="flex justify-between gap-3 border-t border-line pt-1.5 text-ink-3">
                <span>{t("Выходной, нет графика или нет данных")}</span>
                <span className="tabular-nums">{s.people - counted}</span>
              </li>
            </ul>
          </>
        )}
      </Card>
      <Card title="Кадры">
        <Rows
          rows={[
            ["Людей в отделе", s.people],
            ["Открытые вакансии", s.openVacancies],
            ["Нужно людей по вакансиям", s.vacancyHeadcount],
            ["Заявки ждут решения HR", s.requestsWaiting],
            ["Заявок на увольнение за всё время", requests.filter((r) => r.type === "dismissal").length],
          ]}
        />
      </Card>
      <Card title="Задачи">
        <Rows
          rows={[
            ["Открытые задачи", s.openTasks],
            ["Просрочены", s.overdueTasks],
          ]}
        />
      </Card>
      <Card title="Производство">
        <Rows
          rows={[
            ["Открытые задания на выпуск", s.openOrders],
            ["Сменных отчётов на этой неделе", s.shiftsWeek],
            ["Утверждено смен за 14 дней", data.shifts.filter((x) => x.status === "Approved").length],
          ]}
        />
      </Card>
    </div>
  );
}

function Rows({ rows }: { rows: [string, number][] }) {
  const t = useT();
  return (
    <ul className="space-y-1.5 text-sm">
      {rows.map(([label, n]) => (
        <li key={label} className="flex justify-between gap-3">
          <span className="text-ink-2">{t(label)}</span>
          <span className="tabular-nums text-ink">{n}</span>
        </li>
      ))}
    </ul>
  );
}

// ---------- Кадровые заявки ----------

type RunFn = (what: string, action: () => Promise<void>) => Promise<void>;

function Requests({
  data,
  links,
  form,
  onForm,
  busy,
  run,
  onRequest,
  onVacancy,
  reload,
}: {
  data: MyDepartmentView;
  links: MyDepartmentLinks;
  form: Form | null;
  onForm: (f: Form | null) => void;
  busy: string | null;
  run: RunFn;
  onRequest: (r: DepartmentRequest) => void;
  onVacancy: (v: DepartmentVacancy) => void;
  reload: () => void;
}) {
  const t = useT();
  const [closing, setClosing] = useState<{ id: string; reason: string } | null>(null);
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-2">
        <button className={primary} onClick={() => onForm({ kind: "hiring" })}>
          <Plus className="size-4" />
          {t("Заявка на вакансию")}
        </button>
        <button className={button} onClick={() => onForm({ kind: "replacement", person: null })}>
          <UserRoundX className="size-4" />
          {t("Заявка на замену")}
        </button>
        <button className={button} onClick={() => onForm({ kind: "dismissal", person: null })}>
          <UserMinus className="size-4" />
          {t("Заявка на увольнение")}
        </button>
      </div>

      {form?.kind === "hiring" && (
        <HiringForm departmentId={data.department.id} busy={busy} run={run} onClose={() => onForm(null)} onDone={() => {
            onForm(null);
            reload();
          }} />
      )}
      {form && form.kind !== "hiring" && (
        <PersonForm
          key={`${form.kind}-${form.person?.key ?? ""}`}
          kind={form.kind}
          data={data}
          initialPerson={form.person}
          busy={busy}
          run={run}
          onClose={() => onForm(null)}
          onDone={(r) => {
            onForm(null);
            onRequest(r);
          }}
        />
      )}

      <Card title="Вакансии отдела">
        {data.vacancies.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Вакансий нет. Заявка на вакансию уходит в HR — после одобрения здесь появится вакансия.")}</p>
        ) : (
          <ul className="divide-y divide-line/60">
            {data.vacancies.map((v) => (
              <li key={v.id} className="py-3 text-sm">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div>
                    {links.vacancies ? (
                      <Link href={`/hr/recruitment/vacancies/${v.id}`} className="font-semibold text-ink hover:text-accent-strong hover:underline">
                        {v.code} · {v.title}
                      </Link>
                    ) : (
                      <span className="font-semibold text-ink">
                        {v.code} · {v.title}
                      </span>
                    )}
                    <div className="text-xs text-ink-3">
                      {t("нужно: {n}", { n: v.headcount })} · {t("кандидатов в работе: {n}", { n: v.activeCandidates })}
                      {v.recruiter && ` · ${t("рекрутер")}: ${v.recruiter}`}
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge className={vacancyStatusTone[v.status]}>{t(vacancyStatusLabel[v.status])}</Badge>
                    {v.actions.includes("Paused") && (
                      <button className={button} disabled={!!busy} onClick={() => run(`v-${v.id}`, async () => onVacancy(await myDepartmentApi.vacancyStatus(v.id, "Paused", null)))}>
                        <Pause className="size-4" />
                        {t("Приостановить")}
                      </button>
                    )}
                    {v.actions.includes("Open") && (
                      <button className={button} disabled={!!busy} onClick={() => run(`v-${v.id}`, async () => onVacancy(await myDepartmentApi.vacancyStatus(v.id, "Open", null)))}>
                        <Play className="size-4" />
                        {t("Возобновить")}
                      </button>
                    )}
                    {v.actions.includes("Closed") && (
                      <button className={danger} disabled={!!busy} onClick={() => setClosing({ id: v.id, reason: "" })}>
                        <X className="size-4" />
                        {t("Закрыть")}
                      </button>
                    )}
                  </div>
                </div>
                {closing?.id === v.id && (
                  <div className="mt-2 flex flex-wrap gap-2">
                    <input
                      className={`${field} max-w-md`}
                      placeholder={t("Почему закрываете (обязательно)")}
                      value={closing.reason}
                      onChange={(e) => setClosing({ ...closing, reason: e.target.value })}
                      maxLength={1000}
                    />
                    <button
                      className={danger}
                      disabled={!!busy || !closing.reason.trim()}
                      onClick={() =>
                        run(`v-${v.id}`, async () => {
                          onVacancy(await myDepartmentApi.vacancyStatus(v.id, "Closed", closing.reason));
                          setClosing(null);
                        })
                      }
                    >
                      {busy === `v-${v.id}` && <Loader2 className="size-4 animate-spin" />}
                      {t("Закрыть вакансию")}
                    </button>
                    <button className={button} onClick={() => setClosing(null)}>
                      {t("Отмена")}
                    </button>
                    <p className="w-full text-xs text-ink-3">{t("Отклики кандидатов по вакансии будут закрыты. Открыть её снова сможет только HR.")}</p>
                  </div>
                )}
                {v.history.length > 0 && <History events={v.history} />}
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card title="Заявки отдела">
        {data.requests.length === 0 ? (
          <p className="text-sm text-ink-3">{t("Заявок пока нет.")}</p>
        ) : (
          <ul className="divide-y divide-line/60">
            {data.requests.map((r) => (
              <li key={`${r.type}-${r.id}`} className="py-3 text-sm">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <span className="text-xs font-medium uppercase tracking-wide text-ink-3">{t(requestTypeLabel[r.type])}</span>{" "}
                    <span className="font-semibold text-ink">
                      № {r.number} · {r.type === "hiring" ? r.title : r.person}
                    </span>
                    <span className="text-ink-2">
                      {r.type === "hiring" ? ` — ${r.headcount} ${t("чел.")}` : ` — ${r.title}`}
                    </span>
                  </div>
                  <Badge className={requestStatusTone[r.status]}>{t(requestStatusLabel[r.status])}</Badge>
                </div>
                <div className="mt-1 text-xs text-ink-3">
                  {r.createdBy ?? "—"} · {new Date(r.createdAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}
                  {r.desiredDate && ` · ${r.type === "dismissal" ? t("желаемая дата") : t("нужен к")} ${dayText(r.desiredDate)}`}
                  {r.vacancyCode && ` · ${t("вакансия")} ${r.vacancyCode}`}
                  {r.replacementNumber !== null && ` · ${t("заявка на замену № {n}", { n: r.replacementNumber })}`}
                </div>
                {r.reasonKind && <p className="mt-1 text-ink-2">{t(reasonLabel(r.reasonKind))}</p>}
                {r.reason && <p className="mt-1 text-ink-2">{r.reason}</p>}
                {r.comment && (
                  <p className="mt-1 text-ink-2">
                    <span className="text-ink-3">{t("Комментарий руководителя")}:</span> {r.comment}
                  </p>
                )}
                {r.decisionComment && (
                  <p className="mt-1 text-ink-2">
                    <span className="text-ink-3">{t("Ответ HR")}:</span> {r.decisionComment}
                  </p>
                )}
                {r.type === "dismissal" && r.status === "Approved" && (
                  <p className="mt-1 text-xs text-ink-3">{t("Согласование HR не увольняет сотрудника: увольнение оформляет HR в кадровой системе.")}</p>
                )}
                {r.canCancel && (
                  <button
                    className={`${danger} mt-2`}
                    disabled={!!busy}
                    onClick={() =>
                      run(`c-${r.id}`, async () => {
                        if (r.type === "dismissal") onRequest(await myDepartmentApi.cancelDismissal(r.id));
                        else {
                          await recruitmentApi.cancelRequest(r.id);
                          reload();
                        }
                      })
                    }
                  >
                    {busy === `c-${r.id}` && <Loader2 className="size-4 animate-spin" />}
                    {t("Отозвать")}
                  </button>
                )}
                {r.history.length > 0 && <History events={r.history} />}
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}

function History({ events }: { events: StaffEvent[] }) {
  const t = useT();
  return (
    <details className="mt-2">
      <summary className="cursor-pointer text-xs text-ink-3 hover:text-ink-2">{t("История ({n})", { n: events.length })}</summary>
      <ol className="mt-1.5 space-y-1 border-l border-line pl-3 text-xs">
        {events.map((e, i) => (
          <li key={i} className="text-ink-2">
            <span className="tabular-nums text-ink-3">{new Date(e.at).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}</span> · {t(eventLabel(e))}
            {e.actor && ` · ${e.actor}`}
            {e.comment && <span className="text-ink-3"> — {e.comment}</span>}
          </li>
        ))}
      </ol>
    </details>
  );
}

const num = (v: string) => (v.trim() === "" ? null : Number(v.replace(/\s/g, "")));

function HiringForm({ departmentId, busy, run, onClose, onDone }: { departmentId: string; busy: string | null; run: RunFn; onClose: () => void; onDone: () => void }) {
  const t = useT();
  const [input, setInput] = useState({
    position: "",
    headcount: 1,
    requirements: "",
    reason: "",
    comment: "",
    salaryFrom: null as number | null,
    salaryTo: null as number | null,
    desiredStart: "",
  });
  return (
    <Card title="Заявка на вакансию">
      <form
        className="grid gap-3 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          run("hiring", async () => {
            await recruitmentApi.createRequest({
              departmentId,
              position: input.position,
              headcount: input.headcount,
              reason: input.reason || null,
              requirements: input.requirements || null,
              salaryFrom: input.salaryFrom,
              salaryTo: input.salaryTo,
              desiredStart: input.desiredStart || null,
              managerComment: input.comment || null,
            });
            onDone();
          });
        }}
      >
        <Label label="Должность">
          <input className={field} value={input.position} onChange={(e) => setInput({ ...input, position: e.target.value })} maxLength={200} required />
        </Label>
        <Label label="Сколько человек">
          <input className={field} type="number" min={1} max={100} value={input.headcount} onChange={(e) => setInput({ ...input, headcount: Number(e.target.value) || 1 })} />
        </Label>
        <Label label="Требования к кандидату" className="sm:col-span-2">
          <textarea className={textarea} value={input.requirements} onChange={(e) => setInput({ ...input, requirements: e.target.value })} maxLength={4000} />
        </Label>
        <Label label="Причина" hint="Новая ставка, рост объёма, второй цех…">
          <input className={field} value={input.reason} onChange={(e) => setInput({ ...input, reason: e.target.value })} maxLength={1000} />
        </Label>
        <Label label="Когда нужен">
          <input className={field} type="date" value={input.desiredStart} onChange={(e) => setInput({ ...input, desiredStart: e.target.value })} />
        </Label>
        <Label label="Зарплата от, сум">
          <input className={field} inputMode="numeric" value={input.salaryFrom ?? ""} onChange={(e) => setInput({ ...input, salaryFrom: num(e.target.value) })} />
        </Label>
        <Label label="Зарплата до, сум">
          <input className={field} inputMode="numeric" value={input.salaryTo ?? ""} onChange={(e) => setInput({ ...input, salaryTo: num(e.target.value) })} />
        </Label>
        <Label label="Комментарий руководителя" className="sm:col-span-2">
          <input className={field} value={input.comment} onChange={(e) => setInput({ ...input, comment: e.target.value })} maxLength={2000} />
        </Label>
        <div className="flex gap-2 sm:col-span-2">
          <button type="submit" className={primary} disabled={!!busy || !input.position.trim()}>
            {busy === "hiring" && <Loader2 className="size-4 animate-spin" />}
            {t("Отправить в HR")}
          </button>
          <button type="button" className={button} onClick={onClose}>
            {t("Отмена")}
          </button>
        </div>
      </form>
    </Card>
  );
}

function PersonForm({
  kind,
  data,
  initialPerson,
  busy,
  run,
  onClose,
  onDone,
}: {
  kind: "replacement" | "dismissal";
  data: MyDepartmentView;
  initialPerson: DepartmentPerson | null;
  busy: string | null;
  run: RunFn;
  onClose: () => void;
  onDone: (r: DepartmentRequest) => void;
}) {
  const t = useT();
  const people = data.people.filter((p) => !p.isHead && (kind === "replacement" || p.openDismissal === null));
  const [key, setKey] = useState(initialPerson?.key ?? "");
  const [reasonKind, setReasonKind] = useState("");
  const [reason, setReason] = useState("");
  const [comment, setComment] = useState("");
  const [requirements, setRequirements] = useState("");
  const [date, setDate] = useState("");
  const [needReplacement, setNeedReplacement] = useState(false);
  const person = people.find((p) => p.key === key) ?? null;
  const dismissal = kind === "dismissal";
  const ready = person !== null && reason.trim() !== "" && (!dismissal || reasonKind !== "");
  return (
    <Card title={dismissal ? "Заявка на увольнение" : "Заявка на замену"}>
      <form
        className="grid gap-3 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          if (!person) return;
          run(kind, async () => {
            const who = { employeeId: person.employeeId, userId: person.employeeId ? null : person.userId };
            onDone(
              dismissal
                ? await myDepartmentApi.dismiss(data.department.id, {
                    ...who,
                    reasonKind,
                    reason,
                    comment: comment || null,
                    desiredDate: date || null,
                    needReplacement,
                  })
                : await myDepartmentApi.replace(data.department.id, { ...who, reason, comment: comment || null, requirements: requirements || null, desiredStart: date || null }),
            );
          });
        }}
      >
        <Label label="Сотрудник" className="sm:col-span-2">
          <select className={field} value={key} onChange={(e) => setKey(e.target.value)} required>
            <option value="">{t("Выберите сотрудника")}</option>
            {people.map((p) => (
              <option key={p.key} value={p.key}>
                {p.name}
                {p.position ? ` — ${p.position}` : ""}
              </option>
            ))}
          </select>
        </Label>
        {dismissal && (
          <Label label="Причина увольнения">
            <select className={field} value={reasonKind} onChange={(e) => setReasonKind(e.target.value)} required>
              <option value="">{t("Выберите причину")}</option>
              {dismissalReasons.map(([code, label]) => (
                <option key={code} value={code}>
                  {t(label)}
                </option>
              ))}
            </select>
          </Label>
        )}
        <Label label={dismissal ? "Желаемая дата увольнения" : "Когда нужен новый сотрудник"}>
          <input className={field} type="date" min={data.today} value={date} onChange={(e) => setDate(e.target.value)} />
        </Label>
        <Label label={dismissal ? "Подробнее о причине" : "Причина замены"} className="sm:col-span-2">
          <textarea className={textarea} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} required />
        </Label>
        {!dismissal && (
          <Label label="Требования к новому сотруднику" className="sm:col-span-2">
            <textarea className={textarea} value={requirements} onChange={(e) => setRequirements(e.target.value)} maxLength={4000} />
          </Label>
        )}
        <Label label="Комментарий руководителя" className="sm:col-span-2">
          <input className={field} value={comment} onChange={(e) => setComment(e.target.value)} maxLength={2000} />
        </Label>
        {dismissal && (
          <label className="flex items-center gap-2 text-sm text-ink-2 sm:col-span-2">
            <input type="checkbox" checked={needReplacement} onChange={(e) => setNeedReplacement(e.target.checked)} className="size-4 accent-[var(--color-accent)]" />
            {t("Нужна замена — подать заявку на замену вместе с этой")}
          </label>
        )}
        {dismissal && (
          <p className="rounded-lg bg-muted px-3 py-2 text-xs text-ink-2 sm:col-span-2">
            {t("Заявка уходит в HR на рассмотрение. Сотрудник не увольняется автоматически: решение и оформление — за HR.")}
          </p>
        )}
        <div className="flex gap-2 sm:col-span-2">
          <button type="submit" className={dismissal ? danger : primary} disabled={!!busy || !ready}>
            {busy === kind && <Loader2 className="size-4 animate-spin" />}
            {t("Отправить в HR")}
          </button>
          <button type="button" className={button} onClick={onClose}>
            {t("Отмена")}
          </button>
        </div>
      </form>
    </Card>
  );
}
