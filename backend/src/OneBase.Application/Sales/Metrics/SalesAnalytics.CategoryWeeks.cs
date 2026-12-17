namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// Продажи за отрезок: кг и сумма нетто (заказы минус возвраты), АКБ — ТТ с чистым весом больше нуля (каналы не входят), заказы — разные
/// заказы (возвраты не заказы).
/// </summary>
public sealed record WeekTotals(decimal Kg, decimal Revenue, int Akb, int Orders);

/// <summary>Строка сравнения: категория (Id — как у карточки категории, "total" — все категории отчёта), неделя и прошлая неделя за те же дни.</summary>
public sealed record CategoryWeekRow(string Id, string Name, WeekTotals Week, WeekTotals Previous);

/// <summary>
/// «Неделя к неделе по категориям»: неделя From–To (пн–вс; идущая — по последний день данных, Partial) и прошлая неделя за те же дни недели
/// (PrevFrom–PrevTo). Week — понедельник недели; PrevWeek / NextWeek — понедельники соседних недель (null — дальше данных нет). Total —
/// все категории отчёта вместе: АКБ и заказы — разные точки и заказы, поэтому не сумма строк.
/// </summary>
public sealed record CategoryWeeksView(
    string Scope,
    string ScopeName,
    DateOnly Week,
    DateOnly From,
    DateOnly To,
    DateOnly PrevFrom,
    DateOnly PrevTo,
    bool Partial,
    DateOnly? PrevWeek,
    DateOnly? NextWeek,
    IReadOnlyList<CategoryWeekRow> Rows,
    CategoryWeekRow Total);

// Сравнение недель по категориям — те же строки и правила, что у карточек категорий «Ассортимента» и страницы категории (охват —
// AssortmentScope, без регионов-каналов «Урикзор» и «Сети»): строки этого и прошлого месяца расчёта, поэтому две соседние недели всегда
// в данных месяца, в котором кончается выбранная неделя.
public sealed partial class SalesAnalytics
{
    /// <summary>Понедельник недели дня.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>
    /// Неделя по умолчанию — последняя полная неделя (пн–вс) по последний полный день данных месяца расчёта: идущий сегодня день (данные
    /// «по сегодня», Sales:IncludeToday) не полный — в воскресенье по умолчанию прошлая неделя, а не идущая.
    /// </summary>
    public DateOnly DefaultWeek()
    {
        var through = _d.DataThrough >= _d.Today ? _d.DataThrough.AddDays(-1) : _d.DataThrough;
        var monday = MondayOf(through);
        return through == monday.AddDays(6) ? monday : monday.AddDays(-7);
    }

    /// <summary>
    /// Сравнение недели, начинающейся в monday, с прошлой неделей за те же дни в охвате; prevWeek / nextWeek — понедельники соседних недель
    /// для перехода (решает вызывающий: данные есть не во всех месяцах). Охвата нет или неделя не в данных этого расчёта (вторая неделя
    /// раньше прошлого месяца или неделя позже последнего дня данных) — null.
    /// </summary>
    public CategoryWeeksView? CategoryWeeks(AssortmentScope s, DateOnly monday, DateOnly? prevWeek, DateOnly? nextWeek)
    {
        monday = MondayOf(monday);
        var to = monday.AddDays(6) < _d.DataThrough ? monday.AddDays(6) : _d.DataThrough;
        var prevFrom = monday.AddDays(-7);
        var monthStart = new DateOnly(_d.Year, _d.Month, 1);
        if (to < monday || prevFrom < monthStart.AddMonths(-1) || ScopeOf(s) is not { } scope)
        {
            return null;
        }

        return View($"category-weeks:{s.Key}:{monday:yyyy-MM-dd}:{prevWeek:yyyy-MM-dd}:{nextWeek:yyyy-MM-dd}", () =>
        {
            var prevTo = prevFrom.AddDays(to.DayNumber - monday.DayNumber);
            var lines = scope.Now.Concat(scope.Before).Where(l => l.Date >= prevFrom && l.Date <= to && SalesCategories.IsConfigured(GroupOf(l.CategoryId))).ToList();
            var week = lines.Where(l => l.Date >= monday).ToList();
            var previous = lines.Where(l => l.Date <= prevTo).ToList();
            var weekBy = week.ToLookup(l => GroupOf(l.CategoryId));
            var previousBy = previous.ToLookup(l => GroupOf(l.CategoryId));

            // Категории отчёта из «Настроек продаж»; снятые (нет продаж в этом и прошлом месяце и плана) не показываются, как в «Ассортименте».
            // Порядок — как у карточек категорий: по объёму месяца в охвате (от недели к неделе строки не прыгают), при равенстве — как в настройках.
            var monthKg = scope.Now.GroupBy(l => GroupOf(l.CategoryId) ?? 0).ToDictionary(g => g.Key, g => g.Sum(l => l.Kg));
            var rows = ReportCategoryGroups()
                .Select((g, order) => (g.Group, g.Name, Order: order))
                .Where(g => _liveCategories.Value.Contains(g.Group) || weekBy[g.Group].Any() || previousBy[g.Group].Any())
                .OrderByDescending(g => monthKg.GetValueOrDefault(g.Group))
                .ThenBy(g => g.Order)
                .Select(g => new CategoryWeekRow(g.Group.ToString(System.Globalization.CultureInfo.InvariantCulture), g.Name, TotalsOf(weekBy[g.Group]), TotalsOf(previousBy[g.Group])))
                .ToList();
            // Неделя идёт: не по воскресенье или по сегодняшний неполный день.
            var partial = to < monday.AddDays(6) || to >= _d.Today;
            return new CategoryWeeksView(scope.Kind, scope.Name, monday, monday, to, prevFrom, prevTo, partial, prevWeek, nextWeek, rows,
                new CategoryWeekRow("total", "Все категории", TotalsOf(week), TotalsOf(previous)));
        });
    }

    private static WeekTotals TotalsOf(IEnumerable<SaleLine> lines)
    {
        var list = lines as IReadOnlyCollection<SaleLine> ?? lines.ToList();
        return new WeekTotals(list.Sum(l => l.Kg), list.Sum(l => l.Revenue), SalesMath.Akb(list),
            list.Where(l => l.OrderId != null).Select(l => l.OrderId).Distinct().Count());
    }
}
