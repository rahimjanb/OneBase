"use client";

import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { Ban, CheckCircle2, CircleHelp, Download, EyeOff, FileText, Loader2, Lock, MapPin, RotateCcw, Sparkles, ThumbsDown, ThumbsUp, UserPlus, XCircle } from "lucide-react";
import { button, field, primary } from "@/components/ai/form";
import { ErrorText, textarea, useAction } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import {
  analysisLabel,
  duration,
  eventLabel,
  experienceText,
  hhSearchApi,
  money,
  monthYear,
  prospectStatusLabel,
  recommendationLabel,
  recommendationTone,
  requirementStatusLabel,
  requirementTone,
  reviewLabel,
  skillGroupLabel,
  openingStatusLabel,
  type ContactQuote,
  type MatchView,
  type ProspectView,
  type ResumeEntry,
} from "@/lib/hh-search";
import { when } from "@/lib/recruitment";
import { Breakdown, Bullets, CategoryPill, Fact, MatchRing, Pill } from "./parts";

const TABS: [string, string][] = [
  ["overview", "Обзор"],
  ["personal", "Личная информация"],
  ["experience", "Опыт работы"],
  ["education", "Образование"],
  ["skills", "Навыки"],
  ["analysis", "AI-анализ"],
  ["salary", "Зарплата и условия"],
  ["original", "Оригинальное резюме"],
  ["history", "История"],
];

/**
 * Подробная карточка найденного в базе HH: шапка (крупный процент соответствия выбранной вакансии, категория, полнота, рекомендация AI, факты)
 * и действия HR (полное резюме — с подтверждением расхода, AI-анализ, решение, в базу OneBase, скрыть), переключатель вакансий (оценка
 * относительно выбранной; «Оценить для другой вакансии»), девять вкладок. Недоступные данные не показываются как настоящие. Платные
 * контакты при открытии карточки не открываются.
 */
export function HhProspectView({ id }: { id: string }) {
  const t = useT();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const [v, setV] = useState<ProspectView | null>(null);
  const [confirmFull, setConfirmFull] = useState(false);
  const [quote, setQuote] = useState<ContactQuote | null>(null);
  const [confirmCheck, setConfirmCheck] = useState(false);
  const [notice, setNotice] = useState<{ tone: "ok" | "warn" | "bad"; text: string } | null>(null);
  const { busy, error, run } = useAction();
  const tab = params.get("tab") ?? "overview";

  useEffect(() => {
    run("load", async () => setV(await hhSearchApi.prospect(id)));
  }, [id]); // eslint-disable-line react-hooks/exhaustive-deps

  // AI-анализ в очереди — обновлять, пока не будет готов.
  const pending = v?.matches.some((m) => m.analysisStatus === "Pending" && m.analysisNote?.startsWith("В очереди"));
  useEffect(() => {
    if (!pending) return;
    const timer = setInterval(() => hhSearchApi.prospect(id).then(setV, () => undefined), 5000);
    return () => clearInterval(timer);
  }, [pending, id]);

  const setParam = (k: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value) next.set(k, value);
    else next.delete(k);
    router.replace(`${pathname}?${next.toString()}`, { scroll: false });
  };

  if (!v) return error ? <ErrorText error={error} /> : <div className="h-64 animate-pulse rounded-[14px] bg-muted" aria-busy />;

  const match = v.matches.find((m) => m.vacancyId === params.get("vacancy")) ?? v.matches[0] ?? null;
  const entry = (match && v.resumes.find((r) => r.id === match.resumeRowId)) ?? v.resumes[0];
  const r = entry.data;
  const name = v.contacts?.fullName ?? null;
  const act = (key: string, fn: () => Promise<ProspectView | void>) => run(key, async () => {
    const next = await fn();
    setV(next ?? (await hhSearchApi.prospect(id)));
  });

  const uncertain = v.opening?.status === "Uncertain" || (v.opening?.status === "Sending" && Date.now() - new Date(v.opening.at).getTime() > 120_000);
  const canAskContacts = v.canOpenContacts && !v.contacts && !v.contactsHidden && !v.doNotContact && !uncertain;
  const askContacts = () => run("quote", async () => setQuote(await hhSearchApi.contactsQuote(id, match?.vacancyId ?? null)));
  const openContacts = () => {
    const vacancyId = quote?.vacancyId ?? null;
    setQuote(null);
    run("contacts", async () => {
      const res = await hhSearchApi.openContacts(id, vacancyId);
      setNotice({ tone: res.status === "Opened" ? "ok" : res.status === "Uncertain" ? "warn" : "bad", text: res.message });
      setV(await hhSearchApi.prospect(id));
    });
  };
  const checkContacts = () => {
    setConfirmCheck(false);
    run("check", async () => {
      const res = await hhSearchApi.checkContacts(id);
      setNotice({ tone: res.status === "Opened" ? "ok" : "warn", text: res.message });
      setV(await hhSearchApi.prospect(id));
    });
  };

  return (
    <div className="space-y-4">
      {/* Шапка */}
      <section className="rounded-[14px] border border-line bg-surface p-5 max-md:p-4">
        <div className="flex flex-wrap gap-5">
          <div className="flex flex-col items-center gap-1.5">
            <MatchRing score={match?.score ?? null} size={96} preliminary={match?.basis === "short"} />
            {match?.score != null && <CategoryPill score={match.score} />}
          </div>
          <div className="min-w-[240px] flex-1">
            <h2 className="text-[20px] font-semibold text-ink">{name ?? r.title ?? t("Резюме без названия")}</h2>
            {name && r.title && <p className="text-[14px] text-ink-2">{r.title}</p>}
            <p className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-[13px] text-ink-2">
              {r.area && (
                <span className="inline-flex items-center gap-1">
                  <MapPin className="size-3.5 text-ink-4" />
                  {r.area}
                </span>
              )}
              <span>{t("опыт {x}", { x: experienceText(r.experienceMonths) })}</span>
              <span>{t("ожидания: {x}", { x: r.salaryAmount != null ? money(r.salaryAmount, r.salaryCurrency) : t("не указаны") })}</span>
            </p>
            <p className="mt-2 flex flex-wrap gap-1">
              <Pill tone={v.status === "New" ? "accent" : "neutral"}>{t(prospectStatusLabel[v.status])}</Pill>
              {match && <Pill tone={match.review === "Rejected" ? "bad" : match.review === "New" ? "neutral" : "ok"}>{t(reviewLabel[match.review])}</Pill>}
              {match?.basis === "short" && <Pill tone="warn">{t("предварительно — по краткому резюме")}</Pill>}
              {match?.completeness != null && (
                <Pill tone={match.completeness >= 50 ? "ok" : match.completeness >= 40 ? "warn" : "bad"}>
                  {t("полнота анализа {n}%", { n: match.completeness })}
                </Pill>
              )}
              {match?.unconfirmed != null && match.unconfirmed > 0 && <Pill tone="warn">{t("неподтверждённых критериев: {n}", { n: match.unconfirmed })}</Pill>}
              {v.doNotContact && (
                <Pill tone="bad">
                  <Ban className="size-3" />
                  {t("запрет связи")}
                </Pill>
              )}
              {v.candidateId && (
                <Link href={`/hr/recruitment/candidates/${v.candidateId}`} className="inline-flex">
                  <Pill tone="ok">{t("в базе OneBase — открыть карточку")}</Pill>
                </Link>
              )}
            </p>
            {match?.recommendation && (
              <p className="mt-2 text-[13px] text-ink">
                <span className="text-ink-3">{t("Рекомендация AI")}: </span>
                <Pill tone={recommendationTone[match.recommendation]}>{t(recommendationLabel[match.recommendation])}</Pill>
                {match.details?.recommendationText && <span className="ml-1.5 text-ink-2">{match.details.recommendationText}</span>}
              </p>
            )}
            {match && match.analysisStatus !== "Done" && (
              <p className={`mt-2 text-[13px] ${match.analysisStatus === "Failed" ? "text-bad" : "text-ink-3"}`}>
                {t(analysisLabel[match.analysisStatus])}
                {match.analysisNote && `: ${match.analysisNote}`}
              </p>
            )}
          </div>
        </div>

        {/* Действия */}
        <div className="mt-4 flex flex-wrap gap-2 border-t border-line pt-4">
          {canAskContacts && (
            <button type="button" className={primary} disabled={!!busy} onClick={askContacts}>
              {busy === "quote" || busy === "contacts" ? <Loader2 className="size-4 animate-spin" /> : <Lock className="size-4" />}
              {t("Открыть контакты HeadHunter")}
            </button>
          )}
          {r.siteUrl && (
            <a href={r.siteUrl} target="_blank" rel="noopener noreferrer" className={button}>
              <FileText className="size-4" />
              {t("Резюме на hh.uz")}
            </a>
          )}
          {v.canManage && !entry.full && (
            <button type="button" className={button} disabled={!!busy || v.fullLeftToday <= 0} onClick={() => setConfirmFull(true)}
              title={v.fullLeftToday <= 0 ? t("Суточное число полных резюме исчерпано") : undefined}>
              <Download className="size-4" />
              {t("Загрузить полное резюме")}
            </button>
          )}
          {v.canManage && match && v.aiAllowed && (
            <button type="button" className={button} disabled={!!busy} onClick={() => act("analyze", () => hhSearchApi.analyze(match.id))}>
              {busy === "analyze" ? <Loader2 className="size-4 animate-spin" /> : <Sparkles className="size-4" />}
              {match.analysisStatus === "Done" ? t("Пересчитать AI-оценку") : t("Проанализировать")}
            </button>
          )}
          {v.canManage && match && match.review !== "Added" && (
            <>
              {match.review !== "Shortlisted" && (
                <button type="button" className={button} disabled={!!busy} onClick={() => act("review", () => hhSearchApi.review(id, match.id, "shortlisted", null))}>
                  <ThumbsUp className="size-4" />
                  {t("Отобрать для проверки")}
                </button>
              )}
              {match.review !== "Rejected" && (
                <button type="button" className={button} disabled={!!busy} onClick={() => act("review", () => hhSearchApi.review(id, match.id, "rejected", null))}>
                  <ThumbsDown className="size-4" />
                  {t("Не подходит")}
                </button>
              )}
              {match.review !== "New" && (
                <button type="button" className={button} disabled={!!busy} onClick={() => act("review", () => hhSearchApi.review(id, match.id, "new", null))}>
                  <RotateCcw className="size-4" />
                  {t("Снять решение")}
                </button>
              )}
            </>
          )}
          {v.canManage && (!v.candidateId || (match && match.review !== "Added")) && (
            <button type="button" className={primary} disabled={!!busy || v.doNotContact}
              title={v.doNotContact ? t("По этому человеку действует запрет связи") : undefined}
              onClick={() => run("base", async () => {
                const res = await hhSearchApi.addToBase(id, match?.vacancyId ?? null);
                router.push(`/hr/recruitment/candidates/${res.candidateId}`);
              })}>
              {busy === "base" ? <Loader2 className="size-4 animate-spin" /> : <UserPlus className="size-4" />}
              {match ? t("В базу OneBase и к вакансии {code}", { code: match.vacancyCode }) : t("Добавить в базу OneBase")}
            </button>
          )}
          {v.canManage && (
            <button type="button" className={button} disabled={!!busy} onClick={() => act("dismiss", () => hhSearchApi.dismiss(id, v.status !== "Dismissed"))}>
              <EyeOff className="size-4" />
              {v.status === "Dismissed" ? t("Вернуть в список") : t("Скрыть")}
            </button>
          )}
        </div>
        {uncertain && (
          <div className="mt-3 flex flex-wrap items-center justify-between gap-2 rounded-xl border border-warn/40 bg-warn-soft px-3 py-2.5 text-[13px] text-warn">
            <span>
              {t("Открытие контактов осталось без ответа HH ({when}) — контакт мог быть списан. Повторно вслепую не открываем.", { when: when(v.opening!.at) })}
            </span>
            {v.canOpenContacts && (
              <button type="button" className={button} disabled={!!busy} onClick={() => setConfirmCheck(true)}>
                {busy === "check" ? <Loader2 className="size-4 animate-spin" /> : <RotateCcw className="size-4" />}
                {t("Проверить, открылись ли контакты")}
              </button>
            )}
          </div>
        )}
        {notice && (
          <p className={`mt-3 rounded-xl px-3 py-2 text-[13px] ${notice.tone === "ok" ? "bg-ok-soft text-ok" : notice.tone === "warn" ? "bg-warn-soft text-warn" : "bg-bad-soft text-bad"}`} role="status">
            {notice.text}
          </p>
        )}
        <ErrorText error={error} />
      </section>

      {/* Вакансии */}
      <section className="flex flex-wrap items-center gap-2" aria-label={t("Вакансии")}>
        <span className="text-[13px] text-ink-3">{t("Соответствие вакансии")}:</span>
        {v.matches.map((m) => (
          <button key={m.id} type="button" onClick={() => setParam("vacancy", m.vacancyId)} aria-pressed={m.id === match?.id}
            className={`inline-flex items-center gap-2 rounded-[10px] border px-3 py-1.5 text-[13px] ${m.id === match?.id ? "border-accent bg-accent-soft text-ink" : "border-line bg-surface text-ink-2 hover:border-accent/60"}`}>
            <span className="font-medium">{m.vacancyCode}</span>
            <span className="max-w-[220px] truncate">{m.vacancyTitle}</span>
            <b className="tabular-nums">{m.score != null ? `${m.score}%` : "—"}</b>
          </button>
        ))}
        {v.canManage && (
          <span className="w-full sm:w-[320px]">
          <select className={field} value="" disabled={!!busy}
            onChange={(e) => e.target.value && act("vacancy", async () => {
              const vacancyId = e.target.value;
              await hhSearchApi.addVacancy(id, vacancyId);
              setParam("vacancy", vacancyId);
            })}>
            <option value="">{t("Оценить для другой вакансии…")}</option>
            {v.openVacancies.filter((o) => !v.matches.some((m) => m.vacancyId === o.id)).map((o) => (
              <option key={o.id} value={o.id}>
                {o.code} · {o.title}
              </option>
            ))}
          </select>
          </span>
        )}
      </section>

      {/* Вкладки */}
      <div className="flex gap-1.5 overflow-x-auto pb-1 md:flex-wrap md:overflow-visible" role="tablist">
        {TABS.map(([key, label]) => (
          <button key={key} role="tab" aria-selected={tab === key} className={`${tab === key ? primary : button} shrink-0`} onClick={() => setParam("tab", key === "overview" ? null : key)}>
            {t(label)}
          </button>
        ))}
      </div>

      <section className="rounded-[14px] border border-line bg-surface p-5 max-md:p-4" role="tabpanel">
        {tab === "overview" && <Overview v={v} m={match} entry={entry} name={name} />}
        {tab === "personal" && <Personal v={v} entry={entry} onOpen={canAskContacts ? askContacts : undefined} />}
        {tab === "experience" && <Experience entry={entry} m={match} />}
        {tab === "education" && <EducationTab entry={entry} />}
        {tab === "skills" && <Skills entry={entry} m={match} />}
        {tab === "analysis" && <Analysis m={match} />}
        {tab === "salary" && <Salary entry={entry} m={match} />}
        {tab === "original" && <Original entry={entry} />}
        {tab === "history" && <History v={v} onComment={(text) => act("comment", () => hhSearchApi.comment(id, text))} busy={!!busy} />}
      </section>

      {confirmFull && (
        <Confirm
          title="Загрузить полное резюме?"
          onCancel={() => setConfirmFull(false)}
          onConfirm={() => {
            setConfirmFull(false);
            act("full", () => hhSearchApi.full(id, entry.id));
          }}
        >
          <p>{t("Полное резюме (обязанности, навыки, курсы) загружается через API HH и расходует 1 запрос из пакета запросов к API HH и дневной лимит просмотров.")}</p>
          <p className="mt-2">{t("Контакты при этом не открываются и не списываются. Сегодня по настройкам OneBase можно ещё: {n}.", { n: v.fullLeftToday })}</p>
          {v.canViewFound === false && <p className="mt-2 text-bad">{t("По последней проверке у компании нет доступа к просмотру найденных резюме — HH, скорее всего, откажет.")}</p>}
        </Confirm>
      )}

      {quote && (
        <Confirm title="Открыть контакты HeadHunter?" confirmLabel={quote.canOpen ? "Подтвердить и открыть" : "Закрыть"}
          onCancel={() => setQuote(null)} onConfirm={quote.canOpen ? openContacts : () => setQuote(null)}>
          <dl className="space-y-1.5">
            <div><dt className="inline text-ink-3">{t("Кандидат")}: </dt><dd className="inline text-ink">{[quote.title, quote.area].filter(Boolean).join(", ") || "—"}</dd></div>
            <div><dt className="inline text-ink-3">{t("Вакансия")}: </dt><dd className="inline text-ink">{quote.vacancyCode ? `${quote.vacancyCode} · ${quote.vacancyTitle}` : "—"}{quote.score != null && ` · ${quote.score}%`}</dd></div>
            {(quote.recommendation || quote.reason) && (
              <div><dt className="inline text-ink-3">{t("Причина рекомендации AI")}: </dt><dd className="inline text-ink">{[quote.recommendation, quote.reason].filter(Boolean).join(" — ")}</dd></div>
            )}
          </dl>
          <p className="mt-3 rounded-lg bg-warn-soft px-3 py-2 text-warn">
            <b>{t("Платное действие.")}</b> {quote.cost}
          </p>
          <p className="mt-2 text-[13px] text-ink-3">
            {t("Сегодня по настройкам OneBase можно открыть ещё: {n}.", { n: quote.contactsLeftToday })}
            {quote.unlimitedApi ? ` ${t("Пакет запросов API: без ограничения.")}` : quote.packageLeft != null ? ` ${t("Пакет запросов API: осталось {n}.", { n: quote.packageLeft.toLocaleString("ru-RU") })}` : ""}
          </p>
          {quote.partlyHidden.length > 0 && (
            <p className="mt-2 text-[13px] text-warn">{t("Соискатель скрыл часть данных: {x} — их HH не покажет.", { x: quote.partlyHidden.join(", ") })}</p>
          )}
          {!quote.canOpen && quote.blocked && <p className="mt-2 font-medium text-bad">{quote.blocked}</p>}
        </Confirm>
      )}

      {confirmCheck && (
        <Confirm title="Проверить, открылись ли контакты?" onCancel={() => setConfirmCheck(false)} onConfirm={checkContacts}>
          <p>{t("OneBase запросит обычный просмотр резюме: если компания уже открыла контакты, HH их покажет — они сохранятся без нового списания. Если не покажет — значит, открытия не было, и контакты можно открыть снова.")}</p>
          <p className="mt-2 text-[13px] text-ink-3">{t("Проверка расходует 1 запрос из пакета API HH (не контакт).")}</p>
        </Confirm>
      )}
    </div>
  );
}

function Overview({ v, m, entry, name }: { v: ProspectView; m: MatchView | null; entry: ResumeEntry; name: string | null }) {
  const t = useT();
  const r = entry.data;
  const d = m?.details;
  return (
    <div className="space-y-5">
      {m && (
        <div className="rounded-xl bg-muted/40 p-4">
          <p className="text-[13px] font-semibold text-ink">{t("Заключение AI")}</p>
          <dl className="mt-2 grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
            <Fact label="Кандидат">{name ?? t("ФИО скрыто до открытия контактов")}</Fact>
            <Fact label="Вакансия">
              {m.vacancyCode} · {m.vacancyTitle}
            </Fact>
            <Fact label="Опыт">{experienceText(r.experienceMonths)}</Fact>
            <Fact label="AI Match Score">{m.score != null ? `${m.score}%` : t("не оценено")}</Fact>
          </dl>
          {m.summary ? <p className="mt-3 text-[14px] leading-relaxed text-ink">{m.summary}</p> : <p className="mt-3 text-[13px] text-ink-3">{t("AI-оценки пока нет.")}</p>}
          {d && (
            <div className="mt-3 grid gap-4 sm:grid-cols-2">
              <Bullets title="Сильные стороны" items={d.strengths} tone="ok" />
              <Bullets title="Что проверить" items={d.toVerify} tone="warn" />
            </div>
          )}
          {m.recommendation && (
            <p className="mt-3 text-[13px]">
              <span className="text-ink-3">{t("Рекомендация AI")}: </span>
              <b className="text-ink">{t(recommendationLabel[m.recommendation])}</b>
              {d?.recommendationText && <span className="text-ink-2"> — {d.recommendationText}</span>}
              <span className="block text-[12px] text-ink-4">{t("Решение о кандидате принимает HR.")}</span>
            </p>
          )}
        </div>
      )}
      <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Fact label="Название резюме">{r.title ?? "—"}</Fact>
        <Fact label="Желаемая должность">{r.title ?? "—"}</Fact>
        <Fact label="Город">{r.area ?? "—"}</Fact>
        <Fact label="Опыт">{experienceText(r.experienceMonths)}</Fact>
        <Fact label="Зарплатные ожидания">{r.salaryAmount != null ? money(r.salaryAmount, r.salaryCurrency) : t("не указаны")}</Fact>
        <Fact label="Подходящая вакансия OneBase">{m ? `${m.vacancyCode} · ${m.vacancyTitle}` : "—"}</Fact>
        <Fact label="Резюме опубликовано">{r.createdAt ? when(r.createdAt) : "—"}</Fact>
        <Fact label="Резюме обновлено">{r.updatedAt ? when(r.updatedAt) : "—"}</Fact>
        <Fact label="Найден в OneBase">{when(v.firstFoundAt)}</Fact>
        <Fact label="Оригинальное резюме">
          {r.siteUrl ? (
            <a className="text-accent-strong hover:underline" href={r.siteUrl} target="_blank" rel="noopener noreferrer">
              {t("открыть на hh.uz")}
            </a>
          ) : (
            "—"
          )}
        </Fact>
        <Fact label="Данные">{entry.full ? t("полное резюме") : t("краткое резюме из выдачи поиска")}</Fact>
      </dl>
    </div>
  );
}

function Personal({ v, entry, onOpen }: { v: ProspectView; entry: ResumeEntry; onOpen?: () => void }) {
  const t = useT();
  const r = entry.data;
  const list = (items: string[]) => (items.length > 0 ? items.join(", ") : t("не указано"));
  return (
    <div className="space-y-4">
      <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Fact label="ФИО">{v.contacts?.fullName ?? <span className="text-ink-3">{t("скрыто до открытия контактов")}</span>}</Fact>
        <Fact label="Город">{r.area ?? t("не указан")}</Fact>
        <Fact label="Желаемая должность">{r.title ?? t("не указана")}</Fact>
        <Fact label="Зарплатные ожидания">{r.salaryAmount != null ? money(r.salaryAmount, r.salaryCurrency) : t("не указаны")}</Fact>
        <Fact label="Тип занятости">{list(r.employments)}</Fact>
        <Fact label="График">{list(r.schedules)}</Fact>
        <Fact label="Формат работы">{list(r.workFormats)}</Fact>
        <Fact label="Готовность к переезду">{r.relocation ? `${r.relocation}${r.relocationAreas.length ? `: ${r.relocationAreas.join(", ")}` : ""}` : t("не указана")}</Fact>
        <Fact label="Командировки">{r.businessTrips ?? t("не указано")}</Fact>
      </dl>
      <div className="rounded-xl border border-line p-4">
        <p className="flex items-center gap-2 text-[13px] font-semibold text-ink">
          <Lock className="size-4 text-ink-3" />
          {t("Контакты")}
        </p>
        {v.contacts ? (
          <ul className="mt-2 space-y-1 text-[14px] text-ink">
            {v.contacts.contacts.map((c) => (
              <li key={`${c.kind}-${c.value}`}>
                {c.value} <span className="text-[12px] text-ink-3">({c.kind}{c.verified ? `, ${t("подтверждён")}` : ""})</span>
              </li>
            ))}
            {v.contacts.sites.map((s) => (
              <li key={s} className="text-ink-2">{s}</li>
            ))}
            <li className="text-[12px] text-ink-3">{t("Открыты {when}{by}", { when: v.contactsOpenedAt ? when(v.contactsOpenedAt) : "—", by: v.contactsOpenedBy ? ` · ${v.contactsOpenedBy}` : "" })}</li>
          </ul>
        ) : (
          <div className="mt-1 space-y-2 text-[13px] text-ink-3">
            <p>
              {v.contactsHidden
                ? t("Соискатель скрыл телефоны и почту — открывать контакты бессмысленно (HH всё равно спишет оплату).")
                : t("Контакты не открыты. Открытие контактов в HH платное и выполняется только кнопкой HR с подтверждением.")}
            </p>
            {v.opening && (
              <p>
                {t("Последнее открытие: {status} · {when}{by}", { status: t(openingStatusLabel[v.opening.status]), when: when(v.opening.at), by: v.opening.user ? ` · ${v.opening.user}` : "" })}
                {v.opening.error && <span className="block">{v.opening.error}</span>}
              </p>
            )}
            {!v.canOpenContacts && !v.contactsHidden && <p>{t("Открывать платные контакты может сотрудник с правом «Подбор персонала: открытие платных контактов HH».")}</p>}
            {onOpen && (
              <button type="button" className={primary} onClick={onOpen}>
                <Lock className="size-4" />
                {t("Открыть контакты HeadHunter")}
              </button>
            )}
          </div>
        )}
      </div>
    </div>
  );
}

function Experience({ entry, m }: { entry: ResumeEntry; m: MatchView | null }) {
  const t = useT();
  const r = entry.data;
  return (
    <div className="space-y-4">
      <dl className="grid gap-3 sm:grid-cols-2">
        <Fact label="Общий стаж">{experienceText(r.experienceMonths)}</Fact>
        <Fact label="Стаж по профилю вакансии">
          {m?.details?.relevantExperienceMonths != null ? experienceText(m.details.relevantExperienceMonths) : <span className="text-ink-3">{t("будет после AI-оценки")}</span>}
        </Fact>
      </dl>
      {!entry.full && <p className="rounded-lg bg-warn-soft px-3 py-2 text-[13px] text-warn">{t("В кратком резюме из выдачи поиска нет обязанностей и достижений — они есть в полном резюме.")}</p>}
      {r.jobs.length === 0 ? (
        <p className="text-[13px] text-ink-3">{t("Опыт работы в резюме не указан.")}</p>
      ) : (
        <ol className="space-y-3">
          {r.jobs.map((j, i) => (
            <li key={i} className="rounded-xl border border-line p-4">
              <div className="flex flex-wrap items-baseline justify-between gap-2">
                <p className="text-[15px] font-semibold text-ink">{j.position ?? "—"}</p>
                <p className="text-[12px] tabular-nums text-ink-3">
                  {monthYear(j.start) ?? "—"} — {j.end ? monthYear(j.end) : t("по настоящее время")}
                  {duration(j.start, j.end) && ` · ${duration(j.start, j.end)}`}
                </p>
              </div>
              <p className="text-[13px] text-ink-2">
                {j.company ?? "—"}
                {j.industry && ` · ${j.industry}`}
                {j.area && ` · ${j.area}`}
              </p>
              {j.description ? <p className="mt-2 whitespace-pre-line text-[14px] leading-relaxed text-ink">{j.description}</p> : null}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}

function EducationTab({ entry }: { entry: ResumeEntry }) {
  const t = useT();
  const r = entry.data;
  const groups: [string, string][] = [
    ["primary", "Учебные заведения"],
    ["additional", "Дополнительные курсы"],
    ["attestation", "Тесты и экзамены"],
    ["elementary", "Среднее образование"],
  ];
  return (
    <div className="space-y-4">
      <Fact label="Уровень образования">{r.educationLevel ?? t("не указан")}</Fact>
      {groups.map(([kind, label]) => {
        const items = r.education.filter((e) => e.kind === kind);
        return items.length === 0 ? null : (
          <div key={kind}>
            <p className="text-[13px] font-semibold text-ink">{t(label)}</p>
            <ul className="mt-1 space-y-1.5">
              {items.map((e, i) => (
                <li key={i} className="text-[14px] text-ink">
                  {e.name ?? "—"}
                  <span className="text-ink-2">{[e.organization, e.result].filter(Boolean).map((x) => ` · ${x}`).join("")}</span>
                  {e.year && <span className="tabular-nums text-ink-3"> · {e.year}</span>}
                </li>
              ))}
            </ul>
          </div>
        );
      })}
      {r.certificates.length > 0 && <Bullets title="Сертификаты" items={r.certificates} />}
      {r.education.length === 0 && r.certificates.length === 0 && <p className="text-[13px] text-ink-3">{t("Образование в резюме не указано.")}</p>}
    </div>
  );
}

function Skills({ entry, m }: { entry: ResumeEntry; m: MatchView | null }) {
  const t = useT();
  const r = entry.data;
  const checked = m?.details?.skills ?? [];
  const groups = ["professional", "technical", "tools", "languages", "other"];
  return (
    <div className="space-y-4">
      {checked.length > 0 ? (
        <>
          <p className="text-[12px] text-ink-3">
            <CheckCircle2 className="mr-1 inline size-3.5 text-ok" />
            {t("подтверждён опытом")} · <CircleHelp className="mx-1 inline size-3.5 text-ink-4" />
            {t("только перечислен в резюме")}
          </p>
          {groups.map((g) => {
            const items = checked.filter((s) => s.group === g);
            return items.length === 0 ? null : (
              <div key={g}>
                <p className="text-[13px] font-semibold text-ink">{t(skillGroupLabel[g])}</p>
                <p className="mt-1 flex flex-wrap gap-1.5">
                  {items.map((s) => (
                    <span key={s.name} className={`inline-flex items-center gap-1 rounded-md px-2 py-1 text-[13px] ${s.confirmed ? "bg-ok-soft text-ink" : "bg-muted text-ink-2"}`}>
                      {s.confirmed ? <CheckCircle2 className="size-3.5 text-ok" /> : <CircleHelp className="size-3.5 text-ink-4" />}
                      {s.name}
                    </span>
                  ))}
                </p>
              </div>
            );
          })}
        </>
      ) : (
        <p className="text-[13px] text-ink-3">{t("Разбор навыков по группам появится после AI-оценки. Ниже — навыки, как они указаны в резюме.")}</p>
      )}
      <Bullets title="Навыки из резюме" items={r.skills} />
      <Bullets title="Языки" items={r.languages} />
      {r.driverLicenses.length > 0 && <Bullets title="Водительские права" items={[r.driverLicenses.join(", ")]} />}
      {r.about && (
        <div>
          <p className="text-[12px] font-semibold text-ink-3">{t("О себе")}</p>
          <p className="mt-1 whitespace-pre-line text-[14px] text-ink">{r.about}</p>
        </div>
      )}
      {r.skills.length === 0 && checked.length === 0 && !entry.full && <p className="text-[13px] text-ink-3">{t("В кратком резюме навыков нет — они есть в полном резюме.")}</p>}
    </div>
  );
}

function Analysis({ m }: { m: MatchView | null }) {
  const t = useT();
  if (!m) return <p className="text-[13px] text-ink-3">{t("Нет соответствия вакансии.")}</p>;
  const d = m.details;
  if (!d) return <p className="text-[13px] text-ink-3">{t(analysisLabel[m.analysisStatus])}{m.analysisNote ? `: ${m.analysisNote}` : ""}</p>;
  return (
    <div className="space-y-5">
      <div className="grid gap-5 lg:grid-cols-[minmax(0,360px)_1fr]">
        <div>
          <p className="mb-2 text-[13px] font-semibold text-ink">{t("Расчёт AI Match Score")}</p>
          <Breakdown criteria={d.criteria} total={m.score} />
          <p className="mt-3 text-[12px] text-ink-3">
            {t("Полнота анализа {n}% — доля оценки, подтверждённая цитатами из резюме. Неподтверждённых критериев: {u}.", { n: m.completeness ?? 0, u: m.unconfirmed ?? 0 })}
            {m.basis === "short" && ` ${t("Оценка предварительная — по краткому резюме из выдачи поиска.")}`}
          </p>
        </div>
        <ul className="space-y-3">
          {d.criteria.map((c) => (
            <li key={c.code} className="rounded-xl border border-line p-3">
              <p className="flex flex-wrap items-baseline justify-between gap-2 text-[14px] font-semibold text-ink">
                {t(c.label)}
                <span className="text-[13px] font-normal tabular-nums text-ink-2">
                  {t("вес {w}", { w: c.weight })} · <b className="text-ink">{c.points}</b>/{c.weight}
                </span>
              </p>
              <dl className="mt-1.5 grid gap-1.5 text-[13px] sm:grid-cols-2">
                {c.requirement && <Fact label="Требование вакансии">{c.requirement}</Fact>}
                {c.candidate && <Fact label="Данные кандидата">{c.candidate}</Fact>}
              </dl>
              {c.quotes.length > 0 && (
                <ul className="mt-1.5 space-y-1">
                  {c.quotes.map((q) => (
                    <li key={q.text} className="flex gap-1.5 text-[13px]">
                      {q.verified ? <CheckCircle2 className="mt-0.5 size-3.5 shrink-0 text-ok" /> : <XCircle className="mt-0.5 size-3.5 shrink-0 text-ink-4" />}
                      <span className={q.verified ? "text-ink" : "text-ink-3 line-through"}>«{q.text}»</span>
                      {!q.verified && <span className="text-[11px] text-ink-3">{t("нет в резюме — не засчитано")}</span>}
                    </li>
                  ))}
                </ul>
              )}
              {c.missing && <p className="mt-1 text-[13px] text-warn">{t("Нет данных или не хватает")}: {c.missing}</p>}
              {c.comment && <p className="mt-1 text-[13px] text-ink-2">{c.comment}</p>}
            </li>
          ))}
        </ul>
      </div>

      {d.requirements.length > 0 && (
        <div>
          <p className="mb-2 text-[13px] font-semibold text-ink">{t("Требования вакансии")}</p>
          <div className="overflow-x-auto rounded-xl border border-line">
            <table className="w-full min-w-[640px] border-collapse text-left text-[13px]">
              <thead>
                <tr className="bg-muted/50 text-ink-3">
                  <th className="px-3 py-2 font-semibold">{t("Требование")}</th>
                  <th className="px-3 py-2 font-semibold">{t("Итог")}</th>
                  <th className="px-3 py-2 font-semibold">{t("Подтверждение из резюме")}</th>
                  <th className="px-3 py-2 font-semibold">{t("Комментарий AI")}</th>
                </tr>
              </thead>
              <tbody>
                {d.requirements.map((x) => (
                  <tr key={x.requirement} className="border-t border-line align-top">
                    <td className="px-3 py-2 text-ink">{x.requirement}</td>
                    <td className="px-3 py-2"><Pill tone={requirementTone[x.status]}>{t(requirementStatusLabel[x.status])}</Pill></td>
                    <td className="px-3 py-2 text-ink-2">{x.quote ? `«${x.quote}»` : "—"}</td>
                    <td className="px-3 py-2 text-ink-2">{x.comment ?? "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <Bullets title="Сильные стороны" items={d.strengths} tone="ok" />
        <Bullets title="Слабые стороны" items={d.weaknesses} tone="bad" />
        <Bullets title="Недостающие навыки" items={d.missing} tone="warn" />
        <Bullets title="Неподтверждённые требования" items={d.unconfirmed} tone="neutral" />
        <Bullets title="Несоответствия" items={d.mismatches} tone="bad" />
        <Bullets title="Проверить на собеседовании" items={d.toVerify} tone="accent" />
      </div>

      <p className="text-[12px] text-ink-4">
        {t("Оценка v{v} · {when} · модель {model}", { v: m.version, when: m.analyzedAt ? when(m.analyzedAt) : "—", model: m.model ?? "—" })}
        {d.confidence != null && ` · ${t("уверенность модели {n}%", { n: Math.round(d.confidence * 100) })}`}
        {d.hiddenProtected > 0 && ` · ${t("скрыто строк с личными признаками: {n}", { n: d.hiddenProtected })}`}
      </p>
      {m.history.length > 1 && (
        <div>
          <p className="mb-1 text-[13px] font-semibold text-ink">{t("Предыдущие оценки")}</p>
          <ul className="space-y-0.5 text-[13px] text-ink-2">
            {m.history.map((h) => (
              <li key={h.version} className="tabular-nums">
                v{h.version} · {when(h.createdAt)} · <b className="text-ink">{h.score}%</b> · {t("полнота {n}%", { n: h.completeness })} ·{" "}
                {h.model === "weights" ? t("пересчёт по новым весам") : h.basis === "short" ? t("по краткому резюме") : t("по полному резюме")}
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}

function Salary({ entry, m }: { entry: ResumeEntry; m: MatchView | null }) {
  const t = useT();
  const r = entry.data;
  const s = m?.details?.salary;
  const range = m ? [m.salaryFrom, m.salaryTo].some((x) => x != null) ? `${m.salaryFrom != null ? money(m.salaryFrom) : "…"} — ${m.salaryTo != null ? money(m.salaryTo) : "…"}` : t("не указана") : "—";
  const verdict = !s || s.status === "unknown"
    ? t("Сравнить нельзя: нет данных или ожидания в другой валюте — выводов не делаем.")
    : s.status === "within" ? t("Ожидания в пределах вилки вакансии.")
    : s.status === "above" ? t("Ожидания выше вилки на {d}.", { d: money(s.difference) })
    : t("Ожидания ниже вилки на {d}.", { d: money(Math.abs(s.difference ?? 0)) });
  return (
    <div className="space-y-4">
      <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Fact label="Ожидания кандидата">{r.salaryAmount != null ? money(r.salaryAmount, r.salaryCurrency) : t("не указаны")}</Fact>
        <Fact label="Вилка вакансии">{range}</Fact>
        <Fact label="Разница">{verdict}</Fact>
        <Fact label="Желаемый график">{r.schedules.length ? r.schedules.join(", ") : t("не указан")}</Fact>
        <Fact label="Формат работы">{r.workFormats.length ? r.workFormats.join(", ") : t("не указан")}</Fact>
        <Fact label="Тип занятости">{r.employments.length ? r.employments.join(", ") : t("не указан")}</Fact>
        <Fact label="Условия вакансии">{m?.conditions ?? m?.employment ?? t("не указаны")}</Fact>
        <Fact label="Выход на работу">{t("в резюме HH не указывается")}</Fact>
      </dl>
    </div>
  );
}

function Original({ entry }: { entry: ResumeEntry }) {
  const t = useT();
  const r = entry.data;
  return (
    <div className="space-y-3">
      <p className="text-[13px] text-ink-2">
        {t("Ответ API HH по этому резюме — без возраста, даты рождения, пола, фото, гражданства, ФИО и контактов (OneBase их не хранит).")}
      </p>
      <div className="flex flex-wrap gap-2">
        {r.siteUrl && (
          <a href={r.siteUrl} target="_blank" rel="noopener noreferrer" className={button}>
            <FileText className="size-4" />
            {t("Открыть на hh.uz")}
          </a>
        )}
        <span className="self-center text-[12px] text-ink-3">{t("Скачать PDF — на hh.uz под своим входом: файл через API без отдельного разрешения HH не загружается.")}</span>
      </div>
      <p className="text-[12px] text-ink-3">
        {entry.full ? t("Полное резюме, загружено {when}", { when: entry.fullFetchedAt ? when(entry.fullFetchedAt) : "—" }) : t("Краткое резюме из выдачи поиска")}
        {` · ID ${entry.resumeId}`}
      </p>
      <pre className="max-h-[520px] overflow-auto rounded-xl bg-muted/50 p-3 text-[12px] leading-relaxed text-ink-2">{JSON.stringify(entry.raw, null, 2)}</pre>
    </div>
  );
}

function History({ v, onComment, busy }: { v: ProspectView; onComment: (text: string) => void; busy: boolean }) {
  const t = useT();
  const [text, setText] = useState("");
  return (
    <div className="space-y-4">
      {v.canManage && (
        <div className="space-y-2">
          <textarea className={textarea} rows={2} placeholder={t("Комментарий HR")} value={text} onChange={(e) => setText(e.target.value)} />
          <button type="button" className={button} disabled={busy || !text.trim()} onClick={() => {
            onComment(text.trim());
            setText("");
          }}>
            {t("Добавить комментарий")}
          </button>
        </div>
      )}
      <ol className="space-y-2">
        {v.events.map((e, i) => (
          <li key={i} className="flex gap-3 border-b border-line pb-2 text-[13px] last:border-0">
            <span className="w-[120px] shrink-0 tabular-nums text-ink-3">{when(e.at)}</span>
            <span className="min-w-0">
              <b className="text-ink">{t(eventLabel[e.kind] ?? e.kind)}</b>
              {e.vacancyCode && <span className="text-ink-3"> · {e.vacancyCode}</span>}
              {e.actor && <span className="text-ink-3"> · {e.actor}</span>}
              {e.text && <span className="block text-ink-2">{e.text}</span>}
            </span>
          </li>
        ))}
      </ol>
    </div>
  );
}

/** Окно подтверждения действия, которое расходует ресурсы HH: «Подтвердить» / «Отмена». */
export function Confirm({ title, children, onConfirm, onCancel, confirmLabel = "Подтвердить" }: {
  title: string;
  children: React.ReactNode;
  onConfirm: () => void;
  onCancel: () => void;
  confirmLabel?: string;
}) {
  const t = useT();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && onCancel();
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onCancel]);
  return (
    <div className="fixed inset-0 z-50 grid place-items-center bg-black/40 p-4" role="dialog" aria-modal aria-labelledby="hh-confirm-title">
      <div className="w-full max-w-md rounded-2xl border border-line bg-surface p-5 shadow-xl">
        <h3 id="hh-confirm-title" className="text-[16px] font-semibold text-ink">{t(title)}</h3>
        <div className="mt-2 text-[14px] leading-relaxed text-ink-2">{children}</div>
        <div className="mt-4 flex justify-end gap-2">
          <button type="button" className={button} onClick={onCancel} autoFocus>
            {t("Отмена")}
          </button>
          <button type="button" className={primary} onClick={onConfirm}>
            {t(confirmLabel)}
          </button>
        </div>
      </div>
    </div>
  );
}
