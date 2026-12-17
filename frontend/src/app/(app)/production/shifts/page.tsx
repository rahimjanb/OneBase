import Link from "next/link";
import { requireShifts } from "@/components/production/guard";
import { ShiftsView } from "@/components/production/ShiftsView";
import { EvaporationQueue } from "@/components/production/shifts/EvaporationQueue";
import { ShiftBoardView } from "@/components/production/shifts/ShiftBoardView";
import { PageBody, PageHeader } from "@/components/shell/PageHeader";
import { getT } from "@/i18n/server";
import type { ShiftForm, ShiftList } from "@/lib/production";
import type { EvaporationList } from "@/lib/production-evaporation";
import { shiftsHref, type ShiftBoard } from "@/lib/production-shifts";
import { apiGet, apiTry } from "@/lib/server-api";
import { qs } from "@/lib/tasks";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Смены · OneBase") };
}

type SearchParams = Record<string, string | string[] | undefined>;
const one = (sp: SearchParams, key: string) => {
  const v = sp[key];
  return (Array.isArray(v) ? v[0] : v) || undefined;
};

/**
 * «Производство → Смены»: доска смен цехов за день (?date=; ?open=1 — сразу открыть смену) и журнал сменных отчётов (?view=journal; фильтры и
 * ?order= — смены задания и прежняя «Смена без состава»). Доски нет (назначенный мастер смены без цеха) — сразу журнал.
 */
export default async function ShiftsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const path = "/production/shifts";
  await requireShifts();
  const t = await getT();
  const sp = await searchParams;
  const wantsJournal = one(sp, "view") === "journal" || !!one(sp, "order") || !!one(sp, "status") || !!one(sp, "q") || !!one(sp, "page");
  const date = one(sp, "date");
  const [board, evaporation] = await Promise.all([
    wantsJournal ? null : apiTry<ShiftBoard>(`/api/production/shifts/board${qs({ date })}`),
    apiTry<EvaporationList>("/api/production/evaporations"),
  ]);
  const journal = !board;
  const [data, form] = journal
    ? await Promise.all([
        apiGet<ShiftList>(`/api/production/shifts${qs({ q: one(sp, "q"), status: one(sp, "status"), order: one(sp, "order"), page: one(sp, "page") })}`, path),
        apiTry<ShiftForm>("/api/production/shifts/form"),
      ])
    : [null, null];
  const tab = (active: boolean) =>
    `inline-flex h-9 items-center rounded-lg px-3 text-sm font-medium ${active ? "bg-surface text-ink shadow-sm" : "text-ink-2 hover:text-ink"}`;
  return (
    <>
      <PageHeader
        title={t("Смены")}
        subtitle={
          journal
            ? t("Сменные отчёты: замесы, выпечка, брак по этапам, упаковка — ввод оператора, закрытие и утверждение")
            : t("Смены цехов за день: мастер, состав и явка, план и факт, простои; открытие и закрытие смены")
        }
        breadcrumbs={[{ label: "OneBase", href: "/" }, { label: t("Отделы"), href: "/departments" }, { label: t("Производство"), href: "/production" }, { label: t("Смены") }]}
      />
      <PageBody>
        <div className="space-y-4">
          {(board || wantsJournal) && (
            <nav className="inline-flex rounded-xl border border-line bg-muted p-1" aria-label={t("Вид")}>
              <Link href={shiftsHref(date)} className={tab(!journal)} aria-current={!journal ? "page" : undefined}>
                {t("Доска смен")}
              </Link>
              <Link href={shiftsHref(date, true)} className={tab(journal)} aria-current={journal ? "page" : undefined}>
                {t("Журнал")}
              </Link>
            </nav>
          )}
          {evaporation && <EvaporationQueue data={evaporation} />}
          {board ? (
            <ShiftBoardView board={board} openOnStart={one(sp, "open") === "1"} />
          ) : (
            data && <ShiftsView data={data} form={form} order={one(sp, "order")} />
          )}
        </div>
      </PageBody>
    </>
  );
}
