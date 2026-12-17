using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Неделя к неделе по категориям» (Ассортимент): неделя пн–вс к прошлой неделе за те же дни — АКБ, кг, сумма, заказы по категориям отчёта;
/// неделя через границу месяца, идущая неделя, неделя по умолчанию, границы данных, охват региона.
/// </summary>
public class CategoryWeeksTests
{
    private static readonly Guid North = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid South = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Rm1 = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private const long Bamboo = 1;
    private const long Cake = 2;
    private const long Bonus = 16;

    /// <summary>Строка продажи: день, ТТ, кг (выручка — кг × 10), заказ (null — возврат), тип товара, филиал (101 — Север, 102 — Юг).</summary>
    private static SaleLine L(int month, int day, long market, decimal kg, long? order, long type = Bamboo, long branch = 101, long agent = 1) =>
        new(new DateOnly(2026, month, day), agent, market, branch, type, type == Cake ? 200 : type == Bonus ? 900 : 100, kg, kg * 10, order);

    private static SalesAnalytics October(IReadOnlyList<SaleLine> lines, int through = 31, DateOnly? today = null) => new(new MonthData
    {
        Year = 2026,
        Month = 10,
        Today = today ?? DateOnly.MaxValue,
        DataThrough = new DateOnly(2026, 10, through),
        Current = lines.Where(l => l.Date.Month == 10 && l.Date.Day <= through).ToList(),
        Previous = lines.Where(l => l.Date.Month == 9).ToList(),
        Visits = [],
        History = [],
        Plans = [],
        YearRegionPlans = [],
        Agents = new Dictionary<long, AgentInfo>
        {
            [1] = new(1, "ТП 1", true, North, false, true),
            [3] = new(3, "ТП 3", true, South, false, true),
        },
        Regions = [new RegionInfo(North, 101, "Север", Rm1, null, null), new RegionInfo(South, 102, "Юг", Rm1, null, null)],
        Directions = [new DirectionInfo(Rm1, "РМ 1", false, null, null, 1)],
        Markets = new Dictionary<long, MarketInfo>(),
        Categories = new Dictionary<long, string> { [Bamboo] = "Бамбук", [Cake] = "Кекс", [Bonus] = "бонус" },
        CategoryMap = SalesCategories.Build(new Dictionary<string, string> { ["Бамбук"] = "1", ["Кекс"] = "2" },
            new Dictionary<long, string> { [Bamboo] = "Бамбук", [Cake] = "Кекс", [Bonus] = "бонус" }),
        Products = new Dictionary<long, ProductInfo>
        {
            [100] = new(100, "Бамбук 002", "002", Bamboo),
            [200] = new(200, "Кекс 318", "318", Cake),
            [900] = new(900, "Бокал", null, Bonus),
        },
        ActiveSkus = new HashSet<long> { 100, 200 },
        Top = TopProductSet.From([]),
        MarketAssignments = [],
        Targets = new SalesTargets(0.7m, 1_439_000m, 125m, 4m),
        Thresholds = new FlagThresholds(),
    });

    private static readonly AssortmentScope Republic = new(null, null, null, false);

    [Fact]
    public void Week_across_the_month_boundary_is_compared_with_the_previous_week_by_category()
    {
        // 1 октября 2026 — четверг: неделя 28.09–04.10 через границу месяца, прошлая — 21.09–27.09 (строки прошлого месяца).
        var lines = new[]
        {
            L(9, 29, 10, 5, 1),
            L(10, 2, 10, 3, 2),
            L(10, 3, 11, 2, 3),
            L(10, 3, 11, 1, 3, type: Cake), // тот же заказ 3 с кексом: в «Все категории» — один заказ
            L(10, 3, 11, 7, 3, type: Bonus), // тип вне категорий отчёта — не в таблице и не в итоге
            L(9, 22, 12, 4, 4),
            L(9, 23, 12, -4, null), // возврат погасил покупку: ТТ не в АКБ, заказ остаётся
            L(9, 24, 13, 6, 5, type: Cake),
            L(9, 20, 14, 100, 6), // до прошлой недели
            L(10, 5, 14, 100, 7), // после недели
        };

        var view = October(lines).CategoryWeeks(Republic, new DateOnly(2026, 10, 1), null, null)!;

        Assert.Equal((new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 4), new DateOnly(2026, 9, 21), new DateOnly(2026, 9, 27), false),
            (view.From, view.To, view.PrevFrom, view.PrevTo, view.Partial));
        Assert.Equal(["Бамбук", "Кекс"], view.Rows.Select(r => r.Name));
        var bamboo = view.Rows[0];
        Assert.Equal(new WeekTotals(10, 100, 2, 3), bamboo.Week);
        Assert.Equal(new WeekTotals(0, 0, 0, 1), bamboo.Previous);
        var cake = view.Rows[1];
        Assert.Equal(new WeekTotals(1, 10, 1, 1), cake.Week);
        Assert.Equal(new WeekTotals(6, 60, 1, 1), cake.Previous);
        Assert.Equal(new WeekTotals(11, 110, 2, 3), view.Total.Week); // ТТ 10 и 11, заказы 1–3
        Assert.Equal(new WeekTotals(6, 60, 1, 2), view.Total.Previous);
        Assert.Equal("total", view.Total.Id);
    }

    [Fact]
    public void Running_week_is_compared_with_the_same_days_of_the_previous_week()
    {
        // Данные по среду 14.10: неделя 12.10–14.10 (идёт), прошлая — 05.10–07.10; четверг 08.10 в сравнение не входит.
        var lines = new[] { L(10, 12, 10, 2, 1), L(10, 14, 11, 3, 2), L(10, 6, 10, 4, 3), L(10, 8, 12, 50, 4) };

        var view = October(lines, through: 14).CategoryWeeks(Republic, new DateOnly(2026, 10, 16), new DateOnly(2026, 10, 5), null)!;

        Assert.Equal((new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 7), true),
            (view.From, view.To, view.PrevFrom, view.PrevTo, view.Partial));
        Assert.Equal((5m, 2), (view.Total.Week.Kg, view.Total.Week.Akb));
        Assert.Equal((4m, 1), (view.Total.Previous.Kg, view.Total.Previous.Akb));
        Assert.Equal((new DateOnly(2026, 10, 5), (DateOnly?)null), (view.PrevWeek, view.NextWeek));
    }

    [Fact]
    public void Default_week_is_the_last_full_week_of_the_data()
    {
        Assert.Equal(new DateOnly(2026, 10, 5), October([], through: 14).DefaultWeek()); // среда — прошлая полная неделя
        Assert.Equal(new DateOnly(2026, 10, 12), October([], through: 18).DefaultWeek()); // воскресенье — неделя полная
        // Данные «по сегодня», а сегодня воскресенье: день не кончился — по умолчанию прошлая неделя, а идущая помечена «неделя идёт».
        var sunday = October([], through: 18, today: new DateOnly(2026, 10, 18));
        Assert.Equal(new DateOnly(2026, 10, 5), sunday.DefaultWeek());
        Assert.True(sunday.CategoryWeeks(Republic, new DateOnly(2026, 10, 12), null, null)!.Partial);
        Assert.False(sunday.CategoryWeeks(Republic, new DateOnly(2026, 10, 5), null, null)!.Partial);
        Assert.Equal(new DateOnly(2026, 10, 26), SalesAnalytics.MondayOf(new DateOnly(2026, 11, 1)));
    }

    [Fact]
    public void Weeks_outside_the_data_of_the_calculation_are_not_shown()
    {
        var october = October([L(10, 2, 10, 1, 1)], through: 14);
        Assert.Null(october.CategoryWeeks(Republic, new DateOnly(2026, 9, 7), null, null)); // прошлая неделя начинается 31.08 — в августе
        Assert.Null(october.CategoryWeeks(Republic, new DateOnly(2026, 10, 19), null, null)); // неделя после последнего дня данных
        Assert.NotNull(october.CategoryWeeks(Republic, new DateOnly(2026, 9, 14), null, null)); // 14.09 и 07.09 — в прошлом месяце
    }

    [Fact]
    public void Categories_go_in_the_order_of_the_category_cards_by_month_volume()
    {
        // Кекса за октябрь больше, чем бамбука, — кекс первым, хотя в настройках он второй; порядок не зависит от выбранной недели.
        var lines = new[] { L(10, 6, 10, 2, 1), L(10, 20, 11, 50, 2, type: Cake) };

        Assert.Equal(["Кекс", "Бамбук"], October(lines).CategoryWeeks(Republic, new DateOnly(2026, 10, 5), null, null)!.Rows.Select(r => r.Name));
    }

    [Fact]
    public void Region_scope_counts_only_its_lines()
    {
        var lines = new[] { L(10, 6, 10, 2, 1), L(10, 6, 20, 9, 2, branch: 102, agent: 3) };

        var south = October(lines).CategoryWeeks(new AssortmentScope(null, South, null, false), new DateOnly(2026, 10, 5), null, null)!;

        Assert.Equal(("Юг", 9m, 1, 1), (south.ScopeName, south.Total.Week.Kg, south.Total.Week.Akb, south.Total.Week.Orders));
        Assert.Null(October(lines).CategoryWeeks(new AssortmentScope(null, Guid.NewGuid(), null, false), new DateOnly(2026, 10, 5), null, null));
    }
}
