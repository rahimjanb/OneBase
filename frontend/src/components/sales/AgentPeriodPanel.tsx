import Form from "next/form";
import Link from "next/link";
import { getT } from "@/i18n/server";
import type { T } from "@/i18n/core";
import { KpiTile, Note } from "@/components/sales/bits";
import { dateTime, kg, money, monthGenitive, num, ordersLabel, outletsLabel, pct } from "@/lib/sales/format";
import {
  MAX_PERIOD_DAYS,
  PERIOD_PRESETS,
  barWidth,
  periodHref,
  periodTitle,
  sharePct,
  tons,
  type AgentPeriodAkb,
  type AgentPeriodCategory,
  type AgentPeriodView,
  type PeriodChoice,
} from "@/lib/sales/agent-period";

/**
 * «Аналитика за период» в карточке ТП: период (сегодня, вчера, неделя, месяц, свой), главное — посещено, с продажей и без, объём в тоннах,
 * АКБ, конверсия; продажи по категориям (тонны, доля, полоса); АКБ и клиентская база. Цифры — с сервера (/api/sales/agents/{id}/period);
 * period, from, to — в адресе карточки, остальные её параметры (месяц, план) сохраняются. data = null — ответа нет (сеть, права).
 */
export async function AgentPeriodPanel({
  data,
  choice,
  path,
  query,
  today,
  team = false,
}: {
  data: AgentPeriodView | null;
  choice: PeriodChoice;
  path: string;
  query: string;
  today: string;
  /** «Моя команда» СВР: те же цифры по всем ТП команды — подписи «ТП команды» вместо «ТП». */
  team?: boolean;
}) {
  const t = await getT();
  const title = periodTitle(choice.from, choice.to, (m) => monthGenitive(m, t));
  const params = new URLSearchParams(query);
  const keep = ["year", "month", "plan"].filter((k) => params.get(k));

  return (
    <section aria-labelledby="agent-period-title" className="mb-6 rounded-xl border border-line bg-surface p-4 shadow-sm sm:p-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="agent-period-title" className="text-base font-semibold text-ink">
            {t("Аналитика за период")}
          </h2>
          <p className="mt-0.5 text-xs text-ink-3">{title}</p>
        </div>
        <nav aria-label={t("Период аналитики")} className="flex max-w-full flex-wrap gap-1">
          {PERIOD_PRESETS.map((p) => {
            const on = p.key === choice.preset;
            return (
              <Link
                key={p.key}
                href={periodHref(path, query, p.key, p.key === "custom" ? { from: choice.from, to: choice.to } : undefined)}
                scroll={false}
                aria-current={on ? "true" : undefined}
                className={`inline-flex h-9 shrink-0 items-center rounded-lg border px-3 text-[13px] font-medium ${
                  on ? "border-accent bg-accent-soft text-accent-strong" : "border-line text-ink-2 hover:bg-muted hover:text-ink"
                }`}
              >
                {t(p.label)}
              </Link>
            );
          })}
        </nav>
      </div>

      {/* Свой период — и после ошибки в датах, чтобы их можно было исправить на месте. */}
      {(choice.preset === "custom" || choice.error) && (
        <Form action={path} scroll={false} className="mt-3 flex flex-wrap items-end gap-2">
          {keep.map((k) => (
            <input key={k} type="hidden" name={k} value={params.get(k)!} />
          ))}
          <input type="hidden" name="period" value="custom" />
          <label className="text-[11px] text-ink-3">
            {t("С")}
            <input type="date" name="from" defaultValue={choice.from} max={today} required className="mt-0.5 block h-9 rounded-lg border border-line bg-surface px-2 text-sm text-ink focus:border-accent focus:outline-none" />
          </label>
          <label className="text-[11px] text-ink-3">
            {t("По")}
            <input type="date" name="to" defaultValue={choice.to} max={today} required className="mt-0.5 block h-9 rounded-lg border border-line bg-surface px-2 text-sm text-ink focus:border-accent focus:outline-none" />
          </label>
          <button type="submit" className="h-9 rounded-lg bg-accent px-4 text-sm font-medium text-white hover:bg-accent-strong">
            {t("Показать")}
          </button>
          <span className="pb-2 text-[11px] text-ink-3">{t("не больше {n} дней", { n: MAX_PERIOD_DAYS })}</span>
        </Form>
      )}
      {choice.error && (
        <p role="alert" className="mt-2 text-xs text-bad">
          {t(choice.error)} {t("Показан этот месяц.")}
        </p>
      )}

      {!data ? (
        <p className="mt-4 rounded-lg bg-muted px-4 py-3 text-sm text-ink-3">{t("Аналитику за период загрузить не удалось — обновите страницу.")}</p>
      ) : (
        <PeriodBody data={data} team={team} t={t} />
      )}
    </section>
  );
}

function PeriodBody({ data, team, t }: { data: AgentPeriodView; team: boolean; t: T }) {
  const k = data.kpi;
  const a = data.akb;
  return (
    <>
      <div className="mt-4 grid grid-cols-2 gap-3 sm:grid-cols-3 xl:grid-cols-6">
        <KpiTile label={t("Посещено точек")} value={num(k.visited)} title={t("Разные точки с выполненным визитом Linko за период")}>
          {t("отметок визитов: {n}", { n: num(k.visitMarks) })}
        </KpiTile>
        <KpiTile
          label={t("Точек с продажами")}
          value={num(k.withSale)}
          tone={k.withSale > 0 ? "ok" : "ink"}
          title={team ? t("Посещённые точки, где в день визита ТП команды взял заказ") : t("Посещённые точки, где в день визита ТП взял заказ")}
        >
          {k.ordersWithoutVisit > 0 ? t("ещё заказов без визита: {n}", { n: num(k.ordersWithoutVisit) }) : t("заказ в день визита")}
        </KpiTile>
        <KpiTile label={t("Точек без продаж")} value={num(k.withoutSale)} tone={k.withoutSale > 0 ? "warn" : "ink"} title={t("Посещённые точки без заказа в день визита")}>
          {t("посещены, заказа нет")}
        </KpiTile>
        <KpiTile label={t("Общий объём")} value={tons(k.kg)} unit={t("т")} title={t("{sum} сум", { sum: money(k.sum, t) })}>
          {`${kg(k.kg)} ${t("кг")} · ${ordersLabel(k.orders, t)}`}
        </KpiTile>
        {/* Число — вся АКБ (и точки вне базы), подпись — сколько из них в базе и их доля, как в блоке АКБ: «183 из 367 в базе · 50%», «+7 вне базы». */}
        <KpiTile label={t("АКБ")} value={num(k.akb)} tone="accent" title={t("Точки с отгрузкой за период по правилу «Продаж»: чистый вес больше нуля")}>
          {a.activeShare != null
            ? t("{active} из {base} в базе · {pct}", { active: num(a.activeInBase), base: num(a.base), pct: pct(a.activeShare) })
            : t("клиентской базы в Linko нет")}
          {a.activeShare != null && a.activeOutsideBase > 0 && <span className="block">{t("+{n} вне базы", { n: num(a.activeOutsideBase) })}</span>}
          {a.inTransit > 0 && <span className="block">{t("ещё {n} — у курьера", { n: num(a.inTransit) })}</span>}
        </KpiTile>
        <KpiTile label={t("Конверсия в продажи")} value={pct(k.conversion)} title={t("Точек с продажами ÷ посещено точек")}>
          {t("{a} из {b} посещённых точек", { a: num(k.withSale), b: num(k.visited) })}
        </KpiTile>
      </div>

      <div className="mt-4 grid gap-4 lg:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)]">
        <Categories rows={data.categories} notSold={data.notSold} total={k.kg} team={team} t={t} />
        <Akb akb={a} team={team} t={t} />
      </div>

      <Note>
        {t(
          "Визиты, точки с продажами, объём и категории — заказы, взятые ТП за период (по дню оформления, все статусы, кроме отменённых; без «Завода»), как во вкладке «День ТП». Доля категории — её вес ÷ весь проданный вес. АКБ — по правилу «Продаж»: точки с отгрузкой за период (по дате приёмки, за вычетом возвратов, чистый вес больше нуля).",
        )}
        {data.salesThrough && data.salesThrough < data.to ? ` ${t("Отгрузки есть по {date}.", { date: periodTitle(data.salesThrough, data.salesThrough, (m) => monthGenitive(m, t)) })}` : ""}
        {data.ordersAsOf ? ` ${t("Заказы Linko обновлены: {date}.", { date: dateTime(data.ordersAsOf) })}` : ""}
      </Note>
    </>
  );
}

function Categories({ rows, notSold, total, team, t }: { rows: AgentPeriodCategory[]; notSold: string[]; total: number; team: boolean; t: T }) {
  return (
    <div className="min-w-0 rounded-xl border border-line p-4">
      <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
        <h3 className="text-sm font-semibold text-ink">{t("Продажи по категориям")}</h3>
        {rows.length > 0 && <span className="text-xs tabular-nums text-ink-3">{t("всего {n} т", { n: tons(total) })}</span>}
      </div>
      {rows.length === 0 ? (
        <p className="mt-3 text-sm text-ink-3">{team ? t("За период ТП команды не взяли ни одного заказа.") : t("За период ТП не взял ни одного заказа.")}</p>
      ) : (
        <>
          <ol className="mt-3 space-y-3.5">
            {rows.map((c, i) => (
              <li key={c.name}>
                <div className="flex items-baseline justify-between gap-3 text-sm">
                  <span className={`min-w-0 truncate ${c.other ? "text-ink-2" : "font-medium text-ink"}`}>{c.other ? t(c.name) : c.name}</span>
                  <span className="shrink-0 whitespace-nowrap tabular-nums">
                    <span className="font-semibold text-ink">
                      {tons(c.kg)} {t("т")}
                    </span>
                    <span className="ml-2 inline-block min-w-[3.25rem] text-right text-ink-3">{sharePct(c.share)}</span>
                  </span>
                </div>
                <div className="mt-1.5 h-2 overflow-hidden rounded-full bg-muted" aria-hidden>
                  <div
                    className={`h-full rounded-full ${c.other ? "bg-ink-4" : i === 0 ? "bg-accent" : "bg-accent/55"}`}
                    style={{ width: `${barWidth(c.share)}%` }}
                  />
                </div>
                <div className="mt-1 text-xs tabular-nums text-ink-3">
                  {outletsLabel(c.markets, t)} · {kg(c.kg)} {t("кг")} · {money(c.sum, t)} {t("сум")}
                </div>
              </li>
            ))}
          </ol>
          <div className="mt-3 flex items-baseline justify-between gap-3 border-t border-line pt-3 text-sm">
            <span className="font-semibold text-ink">{t("Итого")}</span>
            <span className="whitespace-nowrap tabular-nums">
              <span className="font-semibold text-ink">
                {tons(total)} {t("т")}
              </span>
              <span className="ml-2 inline-block min-w-[3.25rem] text-right text-ink-3">100%</span>
            </span>
          </div>
        </>
      )}
      {notSold.length > 0 && <p className="mt-3 text-xs text-ink-3">{t("Не продавались: {list}", { list: notSold.join(", ") })}</p>}
    </div>
  );
}

function Akb({ akb: a, team, t }: { akb: AgentPeriodAkb; team: boolean; t: T }) {
  // Подписи переводятся здесь, один раз: в некоторых есть числа.
  const rows: { label: string; value: string; hint: string }[] = [
    { label: t("Клиентская база"), value: num(a.base), hint: team ? t("точки, закреплённые в Linko за ТП команды") : t("точки, за которыми ТП закреплён в Linko") },
    {
      label: t("Активные точки (АКБ)"),
      value: num(a.active),
      hint: a.activeOutsideBase > 0
        ? t("из базы {in}, вне базы {out}", { in: num(a.activeInBase), out: num(a.activeOutsideBase) })
        : t("отгрузка за период, чистый вес больше нуля"),
    },
    {
      // Не путать с плиткой «Точек с продажами»: там посещённые точки с заказом в день визита, здесь — все точки с заказом, и без визита.
      label: t("Точек с заказами за период (с визитом и без)"),
      value: num(a.withSales),
      hint: team ? t("ТП команды взял заказ; из базы {n}", { n: num(a.withSalesInBase) }) : t("ТП взял заказ; из базы {n}", { n: num(a.withSalesInBase) }),
    },
    { label: t("% активных от базы"), value: pct(a.activeShare), hint: t("активные точки базы ÷ клиентская база") },
  ];
  if (a.inTransit > 0) {
    rows.splice(2, 0, { label: t("У курьера"), value: num(a.inTransit), hint: t("заказ «отдан» ещё не доставлен — точка войдёт в АКБ после доставки") });
  }
  return (
    <div className="min-w-0 rounded-xl border border-line p-4">
      <h3 className="text-sm font-semibold text-ink">{t("АКБ — активная клиентская база")}</h3>
      <div className="mt-2 flex flex-wrap items-baseline gap-x-2">
        <span className="text-[1.75rem] font-semibold leading-none tabular-nums text-ink">{pct(a.activeShare)}</span>
        <span className="text-xs text-ink-3">
          {a.base > 0 ? t("{active} из {base} точек базы активны", { active: num(a.activeInBase), base: num(a.base) }) : t("клиентской базы в Linko нет")}
        </span>
      </div>
      <div className="mt-2 h-2 overflow-hidden rounded-full bg-muted" aria-hidden>
        <div className="h-full rounded-full bg-accent" style={{ width: `${barWidth(a.activeShare)}%` }} />
      </div>
      <ul className="mt-3 divide-y divide-line">
        {rows.map((r) => (
          <li key={r.label} className="flex items-start justify-between gap-3 py-2">
            <div className="min-w-0">
              <div className="text-sm text-ink">{r.label}</div>
              <div className="mt-0.5 text-xs text-ink-3">{r.hint}</div>
            </div>
            <div className="shrink-0 text-sm font-semibold tabular-nums text-ink">{r.value}</div>
          </li>
        ))}
      </ul>
    </div>
  );
}
