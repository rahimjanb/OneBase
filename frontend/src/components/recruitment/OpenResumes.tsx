"use client";

import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { Briefcase, ExternalLink, Loader2, MapPin, Phone, Search, SearchCheck, Star, X } from "lucide-react";
import { button, field, primary } from "@/components/ai/form";
import { PageTabs } from "@/components/recruitment/AiQuestions";
import { CandidateComment } from "@/components/recruitment/CandidateComment";
import { CandidateComments } from "@/components/recruitment/CandidateComments";
import { Badge, ErrorText, Label } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import { freshnessBadge, jobStatusBadge } from "@/lib/hh-freshness";
import { money, scoreTone, toneSoft, toneText } from "@/lib/hh-search";
import {
  activeFilters,
  addSkills,
  EMPTY_FILTERS,
  EXPERIENCE_CHIPS,
  experienceShort,
  filtersFromParams,
  filtersToParams,
  HH_SETTINGS_HREF,
  hhFormFrom,
  hhFormReady,
  hhGate,
  hhResultTone,
  removeSkill,
  skillSuggestions,
  SORTS,
  type ExperienceChip,
  type HhSearchForm,
  type ResumeFilters,
} from "@/lib/open-resumes";
import { openResumesApi, type HhFoundRow, type HhSearchResult, type OpenResumeOptions, type OpenResumePage, type OpenResumeRow } from "@/lib/open-resumes-api";
import { sourceLabel, stageLabel, stageTone, when, type RecruitmentContext } from "@/lib/recruitment";

/**
 * HR → «Подбор» → «Открытые резюме» (21.12.2026). «Наша база» — поиск кандидатов OneBase по резюме: слова из текста резюме, должность, стаж,
 * город и район, навыки (все выбранные), «Сохранённые», источник; у строки — звёздочка «Сохранить» и «Комментарий». «HeadHunter» — ручной
 * поиск в базе резюме hh.uz тем же путём, что и автопоиск (лимиты HH AI Search), без платных действий: найденные — в «HeadHunter AI Search»,
 * «Сохранить» добавляет человека в базу OneBase и в «Сохранённые». Фильтры — в адресе страницы.
 */
export function OpenResumesView({ ctx }: { ctx: RecruitmentContext }) {
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const tab = params.get("tab") === "hh" ? "hh" : "base";
  const [options, setOptions] = useState<OpenResumeOptions | null>(null);
  const [optionsError, setOptionsError] = useState<string | null>(null);
  const [hhStart, setHhStart] = useState<HhSearchForm | null>(null);

  const loadOptions = () => openResumesApi.options().then(setOptions, (e: Error) => setOptionsError(e.message));
  useEffect(() => {
    void loadOptions();
  }, []);

  const canManage = options?.canManage ?? ctx.canManage;

  return (
    <div className="space-y-4">
      <PageTabs
        tabs={[
          ["base", "Наша база"],
          ["hh", "HeadHunter"],
        ]}
        current={tab}
        onChange={(key) => router.replace(key === "hh" ? `${pathname}?tab=hh` : pathname, { scroll: false })}
      />
      <ErrorText error={optionsError} />
      {tab === "base" ? (
        <BaseTab
          options={options}
          canManage={canManage}
          onSearchHh={(f) => {
            setHhStart(hhFormFrom(f));
            router.replace(`${pathname}?tab=hh`, { scroll: false });
          }}
        />
      ) : (
        <HhTab options={options} canManage={canManage} start={hhStart} onSearched={() => void loadOptions()} />
      )}
    </div>
  );
}

// ---------- Общие поля ----------

function ExperienceChips({ value, onChange }: { value: ExperienceChip; onChange: (v: ExperienceChip) => void }) {
  const t = useT();
  return (
    <div className="flex flex-wrap gap-1.5" role="radiogroup" aria-label={t("Опыт работы")}>
      {EXPERIENCE_CHIPS.map((c) => (
        <button
          key={c.code || "any"}
          type="button"
          role="radio"
          aria-checked={value === c.code}
          onClick={() => onChange(c.code)}
          className={`h-8 rounded-full border px-3 text-xs font-medium ${
            value === c.code ? "border-accent bg-accent-soft text-accent-strong" : "border-line bg-surface text-ink-2 hover:bg-muted"
          }`}
        >
          {t(c.label)}
        </button>
      ))}
    </div>
  );
}

function SkillsInput({ value, onChange, suggestions, id }: { value: string[]; onChange: (v: string[]) => void; suggestions: string[]; id: string }) {
  const t = useT();
  const [typed, setTyped] = useState("");
  const add = (raw: string) => {
    const next = addSkills(value, raw);
    if (next.length !== value.length) onChange(next);
    setTyped("");
  };
  return (
    <div>
      <div className="flex gap-2">
        <input
          className={field}
          list={id}
          value={typed}
          placeholder={t("Навык и Enter: 1С, Excel, продажи")}
          onChange={(e) => {
            // Выбор из подсказок или запятая — сразу в список.
            const v = e.target.value;
            if (v.includes(",") || suggestions.includes(v)) add(v);
            else setTyped(v);
          }}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              add(typed);
            }
            if (e.key === "Backspace" && typed === "" && value.length > 0) onChange(value.slice(0, -1));
          }}
          onBlur={() => typed.trim() && add(typed)}
        />
        <datalist id={id}>
          {skillSuggestions(suggestions, value, typed).map((s) => (
            <option key={s} value={s} />
          ))}
        </datalist>
      </div>
      {value.length > 0 && (
        <div className="mt-2 flex flex-wrap gap-1.5">
          {value.map((s) => (
            <span key={s} className="inline-flex items-center gap-1 rounded-full bg-accent-soft px-2.5 py-0.5 text-xs font-medium text-accent-strong">
              {s}
              <button type="button" aria-label={t("Убрать навык {s}", { s })} onClick={() => onChange(removeSkill(value, s))} className="hover:text-ink">
                <X className="size-3" />
              </button>
            </span>
          ))}
          {value.length > 1 && <span className="self-center text-[11px] text-ink-3">{t("нужны все навыки")}</span>}
        </div>
      )}
    </div>
  );
}

function PlaceInputs({
  region,
  district,
  regions,
  districts,
  onChange,
  idPrefix,
}: {
  region: string;
  district: string;
  regions: string[];
  districts: string[];
  onChange: (v: { region?: string; district?: string }) => void;
  idPrefix: string;
}) {
  const t = useT();
  return (
    <>
      <Label label="Город или регион">
        <input className={field} list={`${idPrefix}-regions`} value={region} placeholder={t("Ташкент, Самарканд…")} onChange={(e) => onChange({ region: e.target.value })} />
        <datalist id={`${idPrefix}-regions`}>
          {regions.map((r) => (
            <option key={r} value={r} />
          ))}
        </datalist>
      </Label>
      <Label label="Район">
        <input className={field} list={`${idPrefix}-districts`} value={district} placeholder={t("Чиланзар, Юнусабад…")} onChange={(e) => onChange({ district: e.target.value })} />
        <datalist id={`${idPrefix}-districts`}>
          {districts.map((d) => (
            <option key={d} value={d} />
          ))}
        </datalist>
      </Label>
    </>
  );
}

function Pager({ page, pages, busy, onPage }: { page: number; pages: number; busy: boolean; onPage: (p: number) => void }) {
  if (pages <= 1) return null;
  return (
    <div className="flex items-center gap-2 text-sm">
      <button className={button} disabled={busy || page <= 1} onClick={() => onPage(page - 1)} aria-label="←">
        ←
      </button>
      <span className="text-ink-2">
        {page} / {pages}
      </span>
      <button className={button} disabled={busy || page >= pages} onClick={() => onPage(page + 1)} aria-label="→">
        →
      </button>
    </div>
  );
}

// ---------- «Наша база» ----------

function BaseTab({ options, canManage, onSearchHh }: { options: OpenResumeOptions | null; canManage: boolean; onSearchHh: (f: ResumeFilters) => void }) {
  const t = useT();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const [filters, setFilters] = useState<ResumeFilters>(() => filtersFromParams(params));
  const [page, setPage] = useState<OpenResumePage | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const set = (patch: Partial<ResumeFilters>) => setFilters((f) => ({ ...f, page: 1, ...patch }));

  useEffect(() => {
    let alive = true;
    const timer = setTimeout(() => {
      setLoading(true);
      router.replace(`${pathname}${filtersToParams(filters)}`, { scroll: false });
      openResumesApi.search(filters).then(
        (p) => {
          if (!alive) return;
          setPage(p);
          setError(null);
          setLoading(false);
        },
        (e: Error) => {
          if (!alive) return;
          setError(e.message);
          setLoading(false);
        },
      );
    }, 300);
    return () => {
      alive = false;
      clearTimeout(timer);
    };
  }, [filters]); // eslint-disable-line react-hooks/exhaustive-deps

  const patchRow = (id: string, patch: Partial<OpenResumeRow>) =>
    setPage((p) => (p ? { ...p, items: p.items.map((r) => (r.id === id ? { ...r, ...patch } : r)) } : p));

  const count = activeFilters(filters);
  const pages = page ? Math.max(1, Math.ceil(page.total / page.pageSize)) : 1;
  const manage = page?.canManage ?? canManage;

  return (
    <div className="space-y-4">
      <section className="space-y-3 rounded-xl border border-line bg-surface p-4">
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          <Label label="Ключевые слова" className="sm:col-span-2">
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-ink-3" aria-hidden />
              <input
                className={`${field} pl-9`}
                value={filters.q}
                placeholder={t("Слова из резюме: склад, 1С, водитель категории C")}
                onChange={(e) => set({ q: e.target.value })}
              />
            </div>
          </Label>
          <Label label="Должность">
            <input className={field} value={filters.position} placeholder={t("Торговый представитель")} onChange={(e) => set({ position: e.target.value })} />
          </Label>
          <Label label="Источник">
            <select className={field} value={filters.source} onChange={(e) => set({ source: e.target.value })}>
              <option value="">{t("Любой")}</option>
              {(options?.sources ?? []).map((s) => (
                <option key={s} value={s}>
                  {t(sourceLabel[s] ?? s)}
                </option>
              ))}
            </select>
          </Label>
          <PlaceInputs
            idPrefix="base"
            region={filters.region}
            district={filters.district}
            regions={options?.regions ?? []}
            districts={options?.districts ?? []}
            onChange={(v) => set(v)}
          />
          <Label label="Навыки" className="sm:col-span-2">
            <SkillsInput id="base-skills" value={filters.skills} onChange={(skills) => set({ skills })} suggestions={options?.skills ?? []} />
          </Label>
        </div>
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-xs font-medium text-ink-3">{t("Опыт работы")}</span>
            <ExperienceChips value={filters.experience} onChange={(experience) => set({ experience })} />
          </div>
          <label className="flex items-center gap-2 text-sm text-ink-2">
            <input type="checkbox" className="size-4 accent-[var(--color-accent)]" checked={filters.onlySaved} onChange={(e) => set({ onlySaved: e.target.checked })} />
            <Star className="size-4 text-warn" aria-hidden />
            {t("Только сохранённые")}
          </label>
          <label className="flex items-center gap-2 text-sm text-ink-2" title={t("Кому открыли контакты в HeadHunter AI Search — они здесь, а не в списках найденных HH")}>
            <input type="checkbox" className="size-4 accent-[var(--color-accent)]" checked={filters.contacts} onChange={(e) => set({ contacts: e.target.checked })} />
            <Phone className="size-4 text-ok" aria-hidden />
            {t("Контакты открыты")}
          </label>
          <div className="ml-auto flex flex-wrap items-center gap-2">
            <select className={`${field} h-9 w-auto`} value={filters.sort} aria-label={t("Порядок")} onChange={(e) => setFilters((f) => ({ ...f, sort: e.target.value, page: 1 }))}>
              {SORTS.map((s) => (
                <option key={s.code} value={s.code}>
                  {t(s.label)}
                </option>
              ))}
            </select>
            {count > 0 && (
              <button type="button" className={button} onClick={() => setFilters({ ...EMPTY_FILTERS, sort: filters.sort })}>
                {t("Сбросить ({n})", { n: count })}
              </button>
            )}
            <button type="button" className={button} onClick={() => onSearchHh(filters)} title={t("Те же условия — в базе резюме hh.uz")}>
              <SearchCheck className="size-4" />
              {t("Искать в HH")}
            </button>
          </div>
        </div>
      </section>

      <ErrorText error={error} />
      <div className="flex items-center gap-2 text-sm text-ink-2">
        {loading && <Loader2 className="size-4 animate-spin text-ink-3" />}
        {page && <span>{t("Найдено кандидатов: {n}", { n: page.total })}</span>}
      </div>

      {!page ? (
        <p className="text-sm text-ink-3">{t("Загрузка…")}</p>
      ) : page.items.length === 0 ? (
        <p className="rounded-xl border border-dashed border-line p-6 text-center text-sm text-ink-3">
          {t(
            filters.contacts
              ? "Кандидатов с открытыми контактами по этим условиям нет."
              : filters.onlySaved
                ? "Сохранённых кандидатов по этим условиям нет."
                : "Кандидатов по этим условиям нет. Попробуйте убрать часть фильтров или поискать в HH.",
          )}
        </p>
      ) : (
        <ul className="space-y-2">
          {page.items.map((r) => (
            <ResumeRow key={r.id} row={r} canManage={manage} wanted={filters.skills} onChange={(patch) => patchRow(r.id, patch)} />
          ))}
        </ul>
      )}
      {page && <Pager page={filters.page} pages={pages} busy={loading} onPage={(p) => setFilters((f) => ({ ...f, page: p }))} />}
    </div>
  );
}

function SavedStar({
  candidateId,
  saved,
  canManage,
  onChange,
}: {
  candidateId: string;
  saved: boolean;
  canManage: boolean;
  onChange: (saved: boolean) => void;
}) {
  const t = useT();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const label = t(saved ? "Убрать из сохранённых" : "Сохранить кандидата");
  if (!canManage)
    return saved ? (
      <span title={t("Сохранён")} className="inline-flex size-8 items-center justify-center">
        <Star className="size-4 fill-current text-warn" aria-label={t("Сохранён")} />
      </span>
    ) : null;
  return (
    <span className="inline-flex flex-col items-center">
      <button
        type="button"
        aria-pressed={saved}
        aria-label={label}
        title={error ? t(error) : label}
        disabled={busy}
        onClick={async () => {
          setBusy(true);
          setError(null);
          try {
            const v = await openResumesApi.setSaved(candidateId, !saved);
            onChange(v.saved);
          } catch (e) {
            setError((e as Error).message);
          } finally {
            setBusy(false);
          }
        }}
        className={`inline-flex size-8 items-center justify-center rounded-lg hover:bg-muted disabled:opacity-50 ${error ? "ring-1 ring-bad" : ""}`}
      >
        {busy ? <Loader2 className="size-4 animate-spin text-ink-3" /> : <Star className={`size-4 ${saved ? "fill-current text-warn" : "text-ink-3"}`} />}
      </button>
    </span>
  );
}

function ResumeRow({ row: r, canManage, wanted, onChange }: { row: OpenResumeRow; canManage: boolean; wanted: string[]; onChange: (patch: Partial<OpenResumeRow>) => void }) {
  const t = useT();
  const lower = useMemo(() => wanted.map((w) => w.toLowerCase()), [wanted]);
  const exp = experienceShort(r.experienceMonths);
  const title = r.desiredPosition ?? r.lastJob;
  return (
    <li className="rounded-xl border border-line bg-surface p-3 sm:p-4">
      <div className="grid gap-3 lg:grid-cols-[minmax(0,1.6fr)_minmax(0,1.3fr)_minmax(0,1.4fr)]">
        <div className="flex min-w-0 gap-2">
          <SavedStar candidateId={r.id} saved={r.saved} canManage={canManage} onChange={(saved) => onChange({ saved })} />
          <div className="min-w-0">
            <Link href={`/hr/recruitment/candidates/${r.id}`} className="font-semibold text-ink hover:text-accent-strong">
              {r.fullName}
            </Link>
            {title && (
              <p className="flex items-center gap-1.5 text-sm text-ink-2">
                <Briefcase className="size-3.5 shrink-0 text-ink-3" aria-hidden />
                <span className="truncate">
                  {title}
                  {r.desiredPosition && r.lastJob && r.lastJob !== r.desiredPosition && <span className="text-ink-3"> · {t("последняя: {job}", { job: r.lastJob })}</span>}
                </span>
              </p>
            )}
            <p className="mt-0.5 flex flex-wrap items-center gap-x-2 gap-y-0.5 text-xs text-ink-3">
              {exp && <span>{t("опыт: {exp}", { exp: t(exp.key, exp.vars) })}</span>}
              {r.place && (
                <span className="inline-flex items-center gap-1">
                  <MapPin className="size-3" aria-hidden />
                  {r.place}
                </span>
              )}
              {r.sources.map((s) => (
                <Badge key={s}>{t(sourceLabel[s] ?? s)}</Badge>
              ))}
              {r.doNotContact && <Badge className="bg-bad-soft text-bad">{t("не писать")}</Badge>}
              {r.contactsOpenedAt && (
                <Badge className="bg-ok-soft text-ok">
                  {t("контакты открыты {date}", { date: when(r.contactsOpenedAt) })}
                </Badge>
              )}
            </p>
          </div>
        </div>
        <div className="min-w-0">
          {r.skills.length > 0 ? (
            <div className="flex flex-wrap gap-1">
              {r.skills.map((s) => (
                <span
                  key={s}
                  className={`rounded-full px-2 py-0.5 text-[11px] font-medium ${
                    lower.some((w) => s.toLowerCase().includes(w)) ? "bg-ok-soft text-ok" : "bg-muted text-ink-2"
                  }`}
                >
                  {s}
                </span>
              ))}
              {r.skillsTotal > r.skills.length && <span className="self-center text-[11px] text-ink-3">+{r.skillsTotal - r.skills.length}</span>}
            </div>
          ) : (
            <p className="text-xs text-ink-3">{t(r.resumes > 0 ? "Навыки в резюме не выделены" : "Резюме нет")}</p>
          )}
          {r.snippet && <p className="mt-1.5 line-clamp-2 text-xs italic text-ink-3">«{r.snippet}»</p>}
          {r.applications.length > 0 && (
            <div className="mt-2 flex flex-wrap gap-1">
              {r.applications.map((a) => (
                <Badge key={a.id} className={stageTone[a.stage]}>
                  {a.vacancyCode} {a.vacancyTitle}: {t(stageLabel[a.stage])}
                </Badge>
              ))}
            </div>
          )}
        </div>
        <div className="min-w-0 border-t border-line pt-2 lg:border-l lg:border-t-0 lg:pl-3 lg:pt-0">
          {/* Лента комментариев сотрудников (та же, что в карточке и на доске): в строке — последний, вся — по кнопке. */}
          <p className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-ink-3">
            {t("Комментарии")}
            {(r.comments ?? 0) > 0 && <span className="ml-1 tabular-nums">{r.comments}</span>}
          </p>
          <CandidateComments
            candidateId={r.id}
            compact
            preview={{ count: r.comments ?? 0, last: r.lastComment ?? null }}
            onChange={(s) => onChange({ comments: s.count, lastComment: s.last })}
          />
          {/* «Заметка о кандидате» (поле, которое учитывает AI) — в строке, только если она есть; добавить — в карточке кандидата. */}
          {r.comment && (
            <div className="mt-2 border-t border-line pt-2">
              <p className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-ink-3">{t("Заметка о кандидате")}</p>
              <CandidateComment
                candidateId={r.id}
                canEdit={canManage}
                compact
                value={{ text: r.comment, updatedAt: r.commentUpdatedAt, updatedBy: r.commentUpdatedBy }}
                onSaved={(v) => onChange({ comment: v.text, commentUpdatedAt: v.updatedAt, commentUpdatedBy: v.updatedBy })}
              />
            </div>
          )}
          <p className="mt-2 text-[11px] text-ink-4">{t("активность {date}", { date: when(r.lastActivityAt) })}</p>
        </div>
      </div>
    </li>
  );
}

// ---------- «HeadHunter» ----------

const EMPTY_HH: HhSearchForm = { keywords: "", position: "", skills: [], experience: "", region: "", district: "", vacancyId: "" };

function HhTab({
  options,
  canManage,
  start,
  onSearched,
}: {
  options: OpenResumeOptions | null;
  canManage: boolean;
  start: HhSearchForm | null;
  onSearched: () => void;
}) {
  const t = useT();
  const [form, setForm] = useState<HhSearchForm>(start ?? EMPTY_HH);
  const [result, setResult] = useState<HhSearchResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (!options) return <p className="text-sm text-ink-3">{t("Загрузка…")}</p>;
  const gate = hhGate({ ...options.hh, canManage: options.hh.canManage && canManage });
  const left = result?.searchesLeftToday ?? options.hh.searchesLeftToday;

  const search = async (page: number) => {
    setBusy(true);
    setError(null);
    try {
      setResult(await openResumesApi.searchHh(form, page));
      onSearched();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  const patchItem = (id: string, patch: Partial<HhFoundRow>) =>
    setResult((r) => (r ? { ...r, items: r.items.map((x) => (x.prospectId === id ? { ...x, ...patch } : x)) } : r));

  if (!gate.ok && gate.reason !== "quota")
    return (
      <div className="rounded-xl border border-warn/30 bg-warn-soft p-4 text-sm text-warn">
        <p>{t(gate.message)}</p>
        {(gate.reason === "not_connected" || gate.reason === "no_access") && (
          <Link href={HH_SETTINGS_HREF} className="mt-2 inline-flex items-center gap-1 font-medium text-accent-strong hover:underline">
            {t("Настройки → Интеграции → HR → HH.uz")}
            <ExternalLink className="size-3.5" />
          </Link>
        )}
      </div>
    );

  return (
    <div className="space-y-4">
      <form
        className="space-y-3 rounded-xl border border-line bg-surface p-4"
        onSubmit={(e) => {
          e.preventDefault();
          void search(0);
        }}
      >
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          <Label label="Ключевые слова" className="sm:col-span-2">
            <input className={field} value={form.keywords} placeholder={t("Слова, которые должны быть в резюме")} onChange={(e) => setForm({ ...form, keywords: e.target.value })} />
          </Label>
          <Label label="Должность" hint="Ищется в названии резюме">
            <input className={field} value={form.position} placeholder={t("Торговый представитель")} onChange={(e) => setForm({ ...form, position: e.target.value })} />
          </Label>
          <Label label="Оценить для вакансии" hint="Необязательно: найденные сразу получат оценку соответствия по правилам, без AI">
            <select className={field} value={form.vacancyId} onChange={(e) => setForm({ ...form, vacancyId: e.target.value })}>
              <option value="">{t("Без вакансии")}</option>
              {options.vacancies.map((v) => (
                <option key={v.id} value={v.id}>
                  {v.code ? `${v.code} · ${v.name}` : v.name}
                </option>
              ))}
            </select>
          </Label>
          <PlaceInputs
            idPrefix="hh"
            region={form.region}
            district={form.district}
            regions={options.regions}
            districts={options.districts}
            onChange={(v) => setForm({ ...form, ...v })}
          />
          <Label label="Навыки" className="sm:col-span-2">
            <SkillsInput id="hh-skills" value={form.skills} onChange={(skills) => setForm({ ...form, skills })} suggestions={options.skills} />
          </Label>
        </div>
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-xs font-medium text-ink-3">{t("Опыт работы")}</span>
            <ExperienceChips value={form.experience} onChange={(experience) => setForm({ ...form, experience })} />
          </div>
          <div className="ml-auto flex flex-wrap items-center gap-3">
            <span className={`text-xs ${left > 0 ? "text-ink-3" : "text-bad"}`}>{t("Поисков HH сегодня осталось: {n}", { n: left })}</span>
            <button type="submit" className={primary} disabled={busy || !hhFormReady(form) || left <= 0}>
              {busy ? <Loader2 className="size-4 animate-spin" /> : <SearchCheck className="size-4" />}
              {t("Найти в HH")}
            </button>
          </div>
        </div>
        <p className="text-xs text-ink-3">
          {t("Поиск бесплатный: тратит только запрос поиска из лимита HH AI Search. Полное резюме и контакты открываются в карточке HH отдельно.")}
        </p>
        {!gate.ok && <p className="text-xs text-bad">{t(gate.message)}</p>}
      </form>

      <ErrorText error={error} />
      {result && (
        <div className="space-y-3">
          {result.status !== "ok" ? (
            <div className={`rounded-xl p-4 text-sm ${hhResultTone(result.status) === "bad" ? "bg-bad-soft text-bad" : "bg-warn-soft text-warn"}`}>
              <p>{t(result.message ?? "HH не ответил. Повторите позже.")}</p>
              {(result.status === "not_connected" || result.status === "no_access") && (
                <Link href={HH_SETTINGS_HREF} className="mt-2 inline-flex items-center gap-1 font-medium text-accent-strong hover:underline">
                  {t("Настройки → Интеграции → HR → HH.uz")}
                  <ExternalLink className="size-3.5" />
                </Link>
              )}
            </div>
          ) : (
            <>
              {result.notice && <p className="rounded-lg bg-warn-soft px-3 py-2 text-sm text-warn">{t(result.notice)}</p>}
              <p className="text-sm text-ink-2">
                {t("Найдено в HH: {n}", { n: result.found })}
                {result.skipped > 0 && <span className="text-ink-3"> · {t("скрыто устаревших и не ищущих работу: {n}", { n: result.skipped })}</span>}
              </p>
              {result.items.length === 0 ? (
                <p className="rounded-xl border border-dashed border-line p-6 text-center text-sm text-ink-3">{t("На этой странице подходящих резюме нет.")}</p>
              ) : (
                <ul className="space-y-2">
                  {result.items.map((x) => (
                    <HhRow key={x.prospectId} row={x} vacancies={options.vacancies} vacancyId={form.vacancyId} canManage={canManage} onChange={(p) => patchItem(x.prospectId, p)} />
                  ))}
                </ul>
              )}
              <Pager page={result.page + 1} pages={result.pages} busy={busy || left <= 0} onPage={(p) => void search(p - 1)} />
              {result.pages > 1 && <p className="text-[11px] text-ink-3">{t("Каждая страница — ещё один запрос поиска HH.")}</p>}
            </>
          )}
        </div>
      )}
    </div>
  );
}

function HhRow({
  row: x,
  vacancies,
  vacancyId,
  canManage,
  onChange,
}: {
  row: HhFoundRow;
  vacancies: OpenResumeOptions["vacancies"];
  vacancyId: string;
  canManage: boolean;
  onChange: (patch: Partial<HhFoundRow>) => void;
}) {
  const t = useT();
  const [picking, setPicking] = useState(false);
  const [pick, setPick] = useState(vacancyId);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fresh = freshnessBadge(x.freshness, x.resumeAgeDays, x.jobSearchStatus);
  const status = jobStatusBadge(x.freshness, x.jobSearchStatus);
  const exp = experienceShort(x.experienceMonths);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const v = await openResumesApi.saveHh(x.prospectId, pick || null);
      onChange({ saved: v.saved, candidateId: v.candidateId, status: "InBase" });
      setPicking(false);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <li className="rounded-xl border border-line bg-surface p-3 sm:p-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <Link href={`/hr/recruitment/hh-search/${x.prospectId}`} className="font-semibold text-ink hover:text-accent-strong">
              {x.title ?? x.name ?? t("Резюме без названия")}
            </Link>
            {x.score != null && <Badge className={toneSoft[scoreTone(x.score)]}>{x.score}%</Badge>}
            {x.new && <Badge className="bg-accent-soft text-accent-strong">{t("новый")}</Badge>}
            {x.candidateId && <Badge className="bg-ok-soft text-ok">{t("в базе OneBase")}</Badge>}
            {x.saved && (
              <Badge className="bg-warn-soft text-warn">
                <Star className="mr-1 size-3 fill-current" aria-hidden />
                {t("сохранён")}
              </Badge>
            )}
            {x.doNotContact && <Badge className="bg-bad-soft text-bad">{t("не писать")}</Badge>}
          </div>
          <p className="mt-0.5 flex flex-wrap gap-x-2 text-xs text-ink-3">
            {x.name && x.title && <span>{x.name}</span>}
            {x.area && <span>{x.area}</span>}
            {exp && <span>{t("опыт: {exp}", { exp: t(exp.key, exp.vars) })}</span>}
            {x.salaryAmount != null && <span>{money(x.salaryAmount, x.salaryCurrency)}</span>}
            {fresh && <span className={toneText[fresh.tone]}>{t(fresh.text, fresh.vars)}</span>}
            {status && <span>{t(status.text)}</span>}
          </p>
          {x.jobs.length > 0 && <p className="mt-1 line-clamp-2 text-xs text-ink-2">{x.jobs.join(" · ")}</p>}
          {x.skills.length > 0 && (
            <div className="mt-1.5 flex flex-wrap gap-1">
              {x.skills.slice(0, 10).map((s) => (
                <span key={s} className="rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium text-ink-2">
                  {s}
                </span>
              ))}
            </div>
          )}
        </div>
        <div className="flex shrink-0 flex-wrap items-center gap-2 sm:flex-col sm:items-end">
          {x.candidateId && (
            <Link href={`/hr/recruitment/candidates/${x.candidateId}`} className={button}>
              {t("Карточка кандидата")}
            </Link>
          )}
          {x.siteUrl && (
            <a href={x.siteUrl} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 text-xs font-medium text-accent-strong hover:underline">
              hh.uz
              <ExternalLink className="size-3" />
            </a>
          )}
          {canManage && !x.saved && !x.doNotContact && !picking && (
            <button type="button" className={primary} onClick={() => (vacancyId ? void save() : setPicking(true))} disabled={busy}>
              {busy ? <Loader2 className="size-4 animate-spin" /> : <Star className="size-4" />}
              {t("Сохранить")}
            </button>
          )}
        </div>
      </div>
      {picking && (
        <div className="mt-3 flex flex-col gap-2 rounded-lg bg-muted/60 p-3 sm:flex-row sm:items-end">
          <Label label="Вакансия" hint="Необязательно: с вакансией кандидат сразу попадёт в подбор (этап «Новые»)" className="flex-1">
            <select className={field} value={pick} onChange={(e) => setPick(e.target.value)}>
              <option value="">{t("Только в базу, без вакансии")}</option>
              {vacancies.map((v) => (
                <option key={v.id} value={v.id}>
                  {v.code ? `${v.code} · ${v.name}` : v.name}
                </option>
              ))}
            </select>
          </Label>
          <div className="flex gap-2">
            <button type="button" className={primary} disabled={busy} onClick={() => void save()}>
              {busy && <Loader2 className="size-4 animate-spin" />}
              {t("Сохранить")}
            </button>
            <button type="button" className={button} disabled={busy} onClick={() => setPicking(false)}>
              {t("Отмена")}
            </button>
          </div>
        </div>
      )}
      <ErrorText error={error} />
    </li>
  );
}
