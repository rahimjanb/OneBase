"use client";

import { useEffect, useState } from "react";
import { BadgeCheck, CircleDashed, FileUser, ListChecks } from "lucide-react";
import { useT } from "@/i18n/client";
import { factSource, recruitmentApi, type ApplicationQualification, type CandidateQualification, type DialogResume } from "@/lib/recruitment";

/**
 * Квалификация AI-рекрутера в карточке кандидата и на доске: по каждой заявке — готово ли к приглашению, что выяснено (значение и откуда:
 * переписка, резюме, HH) и чего не хватает; факты о человеке; резюме, собранное из переписки (только сказанное кандидатом).
 */
export function QualificationCard({ candidateId, applicationId, reloadKey = 0 }: { candidateId: string; applicationId?: string; reloadKey?: number }) {
  const t = useT();
  const [data, setData] = useState<CandidateQualification | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    recruitmentApi.qualification(candidateId).then(
      (q) => alive && (setData(q), setError(null)),
      (e: Error) => alive && setError(e.message),
    );
    return () => {
      alive = false;
    };
  }, [candidateId, reloadKey]);

  if (error) return <p className="text-sm text-bad">{error}</p>;
  if (!data) return <p className="text-sm text-ink-3">{t("Загружаю…")}</p>;
  const apps = applicationId ? [...data.applications].sort((a, b) => (a.applicationId === applicationId ? -1 : b.applicationId === applicationId ? 1 : 0)) : data.applications;
  const known = data.person.filter((l) => l.value);
  return (
    <div className="flex flex-col gap-3">
      {apps.length === 0 && <p className="text-sm text-ink-3">{t("Заявок нет — квалификация начнётся, когда кандидат выберет вакансию.")}</p>}
      {apps.map((a) => (
        <ApplicationBlock key={a.applicationId} a={a} current={a.applicationId === applicationId} />
      ))}
      {known.length > 0 && (
        <div>
          <h4 className="mb-1 text-xs font-semibold uppercase tracking-wide text-ink-3">{t("О кандидате")}</h4>
          <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[minmax(140px,auto)_1fr]">
            {known.map((l) => (
              <FactRow key={l.key} label={l.label} value={l.value!} source={l.source} />
            ))}
          </dl>
        </div>
      )}
      {data.resume && <ResumeBlock r={data.resume} />}
    </div>
  );
}

function ApplicationBlock({ a, current }: { a: ApplicationQualification; current: boolean }) {
  const t = useT();
  const percent = a.total ? Math.round((a.done / a.total) * 100) : 0;
  const roleLabel = a.role === "agent" ? "торговый агент" : a.role === "supervisor" ? "супервайзер" : null;
  // Профиль — только если его не видно из названия вакансии («Торговый агент» — уже понятно).
  const role = roleLabel && !a.vacancy.toLowerCase().includes(roleLabel.split(" ").pop()!) ? t(roleLabel) : null;
  return (
    <div className={`rounded-lg border px-3 py-2 ${current ? "border-accent/40 bg-accent-soft/30" : "border-line"}`}>
      <div className="flex flex-wrap items-center gap-2 text-sm">
        <ListChecks className="size-4 text-ink-3" aria-hidden />
        <span className="font-semibold text-ink">{a.vacancy}</span>
        {role && <span className="text-xs text-ink-3">{role}</span>}
        <span className={`ml-auto inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-xs font-semibold ${a.complete ? "bg-ok-soft text-ok" : "bg-warn-soft text-warn"}`}>
          {a.complete ? <BadgeCheck className="size-3.5" aria-hidden /> : <CircleDashed className="size-3.5" aria-hidden />}
          {a.complete ? t("Квалификация пройдена") : t("{done} из {total}", { done: a.done, total: a.total })}
        </span>
      </div>
      <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-muted" role="progressbar" aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100} aria-label={t("Квалификация")}>
        <div className={`h-full ${a.complete ? "bg-ok" : "bg-accent"}`} style={{ width: `${percent}%` }} />
      </div>
      {a.salaryAboveMax && <p className="mt-1.5 text-xs text-warn">{t("Ожидания по зарплате выше максимума вакансии")}</p>}
      <dl className="mt-2 grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[minmax(140px,auto)_1fr]">
        {a.lines.filter((l) => l.value).map((l) => (
          <FactRow key={l.key} label={l.label} value={l.value!} source={l.source} />
        ))}
      </dl>
      {a.missing.length > 0 && (
        <p className="mt-2 text-xs text-ink-3">
          <span className="font-semibold text-ink-2">{t("Не выяснено:")}</span> {a.missing.map((m) => t(m)).join(", ")}
        </p>
      )}
    </div>
  );
}

function FactRow({ label, value, source }: { label: string; value: string; source: string | null }) {
  const t = useT();
  return (
    <>
      <dt className="text-ink-3">{t(label)}</dt>
      <dd className="min-w-0 [overflow-wrap:anywhere]">
        {value}
        {source && <span className="ml-1.5 text-[11px] text-ink-4">· {t(factSource[source] ?? source)}</span>}
      </dd>
    </>
  );
}

/** Резюме из переписки — то, что кандидат рассказал о себе (пустое не показывается). */
function ResumeBlock({ r }: { r: DialogResume }) {
  const t = useT();
  const rows: [string, string | null][] = [
    ["ФИО", r.fullName],
    ["Возраст", r.age],
    ["Город", r.city],
    ["Контакты", r.contacts.join(", ") || null],
    ["Желаемая должность", r.desiredPosition],
    ["Опыт работы", r.workHistory],
    ["Обязанности", r.duties],
    ["Достижения", r.achievements],
    ["Навыки", r.skills],
    ["Образование", r.education],
    ["Ожидаемая зарплата", r.salaryExpectation],
    ["Готов выйти", r.startDate],
    ["Почему ушёл с прошлой работы", r.reasonForLeaving],
  ];
  return (
    <div className="rounded-lg border border-line px-3 py-2">
      <h4 className="mb-1.5 flex items-center gap-1.5 text-sm font-semibold text-ink">
        <FileUser className="size-4 text-ink-3" aria-hidden />
        {t("Резюме из переписки")}
      </h4>
      <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[minmax(140px,auto)_1fr]">
        {rows.filter(([, v]) => v).map(([label, value]) => (
          <FactRow key={label} label={label} value={value!} source={null} />
        ))}
      </dl>
      {r.jobs.length > 0 && (
        <ul className="mt-2 space-y-1 text-sm">
          {r.jobs.map((j, i) => (
            <li key={i} className="rounded-md bg-muted px-2 py-1">
              <span className="font-medium text-ink">{[j.position, j.company].filter(Boolean).join(" — ")}</span>
              {j.period && <span className="ml-1.5 text-ink-3">{j.period}</span>}
              {j.duties && <p className="text-ink-2">{j.duties}</p>}
              {j.achievements && <p className="text-ink-2">{j.achievements}</p>}
            </li>
          ))}
        </ul>
      )}
      <p className="mt-1.5 text-[11px] text-ink-4">{t("Составлено из ответов кандидата — без домыслов.")}</p>
    </div>
  );
}
