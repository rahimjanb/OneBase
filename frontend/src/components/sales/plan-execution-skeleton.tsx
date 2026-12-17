/**
 * Скелетон «Выполнения плана» — тот же макет, что у страницы (plan-execution.tsx): фильтры, строка рабочих дней, пять плиток KPI,
 * таблица с шапкой, строками регионов и вложенными строками ТП (на телефоне — карточки регионов). Высоты блоков — как у настоящих,
 * поэтому шапка, фильтры и плитки при приходе данных не сдвигаются. Без данных и хуков — подключается в RouteSkeleton.
 */
function Sk({ className = "", style }: { className?: string; style?: React.CSSProperties }) {
  return <span aria-hidden className={`skel block ${className}`} style={style} />;
}

/** Ширины колонок шапки и чисел (План … Прогноз) — как у настоящей таблицы на 1440 px. */
const COLUMN_WIDTHS = [56, 72, 64, 84, 48, 76, 84, 96, 56];

function Tile({ bar = false }: { bar?: boolean }) {
  return (
    <div className="flex min-w-0 flex-col rounded-xl border border-line bg-surface px-4 py-3.5 shadow-sm max-lg:px-3.5 max-lg:py-3">
      <Sk className="my-[2.75px] h-[11px] w-24" />
      <Sk className="mt-1.5 h-[1.5625rem] w-28 max-lg:h-[1.393rem]" />
      {/* Подпись — две строки, как у плитки страницы (min-h 3.25em при text-xs leading-relaxed). */}
      <div className="mt-1.5 min-h-[3.25em] text-xs leading-relaxed">
        {bar ? <Sk className="mt-1 h-1.5 w-full rounded-full" /> : <Sk className="my-[3.75px] h-3 w-32 max-w-full" />}
        <Sk className={`${bar ? "mt-[7px]" : "my-[3.75px]"} h-3 w-24 max-w-full`} />
      </div>
    </div>
  );
}

/** Строка текста text-xs: высота — как у строки (1lh), полоса — по центру. */
function Line({ className = "" }: { className?: string }) {
  return (
    <span className={`flex h-[1lh] max-w-full items-center ${className}`}>
      <Sk className="h-3 w-full" />
    </span>
  );
}

function Numbers({ strong = false }: { strong?: boolean }) {
  return (
    <>
      {COLUMN_WIDTHS.map((w, i) => (
        <span key={i} className="flex justify-end px-2 last:pr-4 sm:last:pr-5">
          <Sk className={strong ? "h-3.5" : "h-3"} style={{ width: Math.round(w * (strong ? 0.9 : 0.75)) }} />
        </span>
      ))}
    </>
  );
}

const grid = { gridTemplateColumns: `minmax(220px,1.6fr) repeat(${COLUMN_WIDTHS.length}, minmax(0,1fr))` };

export function PlanExecutionSkeleton() {
  return (
    <>
      {/* Фильтры: регион, ТП, единицы, сортировка; на телефоне — сетка 2 × 2. */}
      <div className="flex flex-wrap items-end gap-2.5 max-lg:grid max-lg:grid-cols-2">
        <Sk className="h-9 w-52 rounded-lg max-lg:h-11 max-lg:w-full" />
        <Sk className="h-9 w-60 rounded-lg max-lg:h-11 max-lg:w-full" />
        {/* Переключатели — в рамке: на 2 px выше списков. */}
        <Sk className="h-[calc(2.25rem+2px)] w-[97px] rounded-lg max-lg:h-[calc(2.75rem+2px)] max-lg:w-full" />
        <Sk className="h-[calc(2.25rem+2px)] w-[336px] rounded-lg max-lg:h-11 max-lg:w-full" />
      </div>

      {/* Рабочие дни и цвета. */}
      {/* Рабочие дни идущего месяца (до 1280 px — в две строки, на телефоне — в три) и легенда цветов — двумя блоками, как у страницы. */}
      <div className="mt-4 flex flex-col gap-2 text-xs">
        <div>
          <Line className="w-[52rem]" />
          <Line className="w-full xl:hidden" />
          <Line className="w-2/3 sm:hidden" />
        </div>
        <Line className="w-72" />
      </div>

      {/* Пять плиток: план, факт, выполнение (с полосой), отставание, прогноз. */}
      <div className="mt-3 grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5 max-sm:[&>*:last-child]:col-span-2">
        <Tile />
        <Tile />
        <Tile bar />
        <Tile />
        <Tile />
      </div>

      <section className="mt-6 rounded-xl border border-line bg-surface p-4 sm:p-5">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
          <Sk className="my-1 h-4 w-56" />
          <div className="flex gap-2">
            <Sk className="h-8 w-28 rounded-lg" />
            <Sk className="h-8 w-20 rounded-lg" />
          </div>
        </div>

        {/* Компьютер: шапка таблицы, регионы, у первого — раскрытые ТП. */}
        <div className="-mx-4 max-lg:hidden sm:-mx-5">
          <div className="grid h-[37px] items-center border-b border-line" style={grid}>
            <span className="pl-4 sm:pl-5">
              <Sk className="h-3 w-24" />
            </span>
            {COLUMN_WIDTHS.map((w, i) => (
              <span key={i} className="flex justify-end px-2 last:pr-4 sm:last:pr-5">
                <Sk className="h-3" style={{ width: w }} />
              </span>
            ))}
          </div>
          {[0, 1, 2, 3, 4, 5].map((r) => (
            <div key={r}>
              <div className={`grid h-[57px] items-center border-b border-line ${r === 0 ? "bg-muted/60" : ""}`} style={grid}>
                <span className="flex items-start gap-1.5 pl-4 sm:pl-5">
                  <Sk className="mt-0.5 size-4 rounded" />
                  <span className="flex flex-col gap-1.5">
                    <Sk className="h-3.5" style={{ width: 96 + ((r * 37) % 60) }} />
                    <Sk className="h-2.5 w-32" />
                  </span>
                </span>
                <Numbers strong />
              </div>
              {r === 0 &&
                [0, 1, 2].map((a) => (
                  <div key={a} className="grid h-[53px] items-center border-b border-line" style={grid}>
                    <span className="ml-9 flex flex-col gap-1.5 border-l-2 border-line pl-6 sm:ml-10">
                      <Sk className="h-3" style={{ width: 120 - a * 14 }} />
                      <Sk className="h-2.5 w-20" />
                    </span>
                    <Numbers />
                  </div>
                ))}
            </div>
          ))}
        </div>

        {/* Телефон: карточки регионов с шестью показателями. */}
        <div className="space-y-3 lg:hidden">
          {[0, 1, 2].map((r) => (
            <div key={r} className="rounded-xl border border-line">
              {/* Шапка карточки: название (строка text-base) и подпись 11 px, справа — плашка прогноза. */}
              <div className="flex items-start gap-2 px-3.5 pb-2 pt-3">
                <Sk className="mt-0.5 size-4 rounded" />
                <span className="min-w-0 flex-1">
                  <span className="flex h-[1.5rem] items-center">
                    <Sk className="h-3.5 w-32" />
                  </span>
                  <span className="flex h-[16.5px] items-center">
                    <Sk className="h-2.5 w-40 max-w-full" />
                  </span>
                </span>
                <Sk className="h-5 w-12 rounded-full" />
              </div>
              {/* Шесть показателей: подпись (на телефоне — две строки) и число. */}
              <div className="grid grid-cols-3 gap-x-3 gap-y-2.5 px-3.5 pb-3 pl-[2.375rem]">
                {[0, 1, 2, 3, 4, 5].map((i) => (
                  <span key={i} className="min-w-0">
                    <span className="block text-[10px] max-sm:min-h-[2lh]">
                      <span className="flex h-[1lh] items-center">
                        <Sk className="h-2 w-14 max-w-full" />
                      </span>
                    </span>
                    <span className="mt-0.5 flex h-[1.25rem] items-center">
                      <Sk className="h-3.5 w-16 max-w-full" />
                    </span>
                  </span>
                ))}
              </div>
            </div>
          ))}
        </div>
      </section>
    </>
  );
}
