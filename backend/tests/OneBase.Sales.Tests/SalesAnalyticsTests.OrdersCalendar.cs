using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// Календарь месяца «Доставлено / Заявки»: какие заказы — заявки (SecondarySales.OrderedLines) и календарь по ним у страны, РМ и региона
/// (SalesAnalytics.WithCalendarBasis): те же строки, клетка — заявки дня ввода, ТП региона + «Прочие заявки» = строка региона.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static readonly DateOnly OrderedFrom = new(2026, 9, 1), OrderedTo = new(2026, 9, 10);

    private static RawOrderLine Raw(long id, string status, string created, string? accepted = null, string branch = "Самарканд",
        long market = 100, decimal kg = 10, string? currency = null) =>
        new(id, status, DateOnly.Parse(created), null, accepted is null ? null : DateOnly.Parse(accepted), 101, branch, 1, market, 500, 4, kg,
            kg * 1000, currency);

    /// <summary>Данные месяца с заявками: Ordered — init-свойство, общий Data() им не нагружаем.</summary>
    private static MonthData WithOrdered(MonthData data, IReadOnlyList<SaleLine> ordered)
    {
        typeof(MonthData).GetProperty(nameof(MonthData.Ordered))!.SetValue(data, ordered);
        return data;
    }

    [Fact]
    public void Orders_are_everything_entered_in_the_month_except_cancelled_dated_by_entry_day()
    {
        var lines = SecondarySales.OrderedLines(
            [
                Raw(1, "delivered", "2026-09-02", accepted: "2026-09-03"),
                Raw(2, "given", "2026-09-04"),                              // у курьера
                Raw(3, "not_delivered", "2026-09-05"),                      // не доставлен — заявка всё равно была
                Raw(4, "cancelled", "2026-09-05"),                          // отменён — не заявка
                Raw(5, "delivered", "2026-08-31", accepted: "2026-09-01"),  // введён в прошлом месяце: продажа сентября, но не заявка
                Raw(6, "delivered", "2026-09-10", accepted: "2026-09-12"),  // введён в последний день, доставлен позже — заявка
                Raw(7, "delivered", "2026-09-11"),                          // после отчётного дня
                Raw(8, "delivered", "2026-09-06", branch: "Завод"),         // исключённый филиал
                Raw(9, "delivered", "2026-09-06", branch: "К К Мерч"),      // пропускаемый филиал
                Raw(10, "delivered", "2026-09-07", currency: "USD"),        // не в сумах: вес есть, денег нет
            ],
            OrderedFrom, OrderedTo, new SalesOptions(), channels: false);

        Assert.Equal([1L, 2, 3, 6, 10], lines.Select(l => l.OrderId!.Value));
        Assert.Equal([2, 4, 5, 10, 7], lines.Select(l => l.Date.Day));
        Assert.All(lines, l => Assert.Equal(l.Date, l.CreatedDate));
        Assert.Equal(0m, lines.Single(l => l.OrderId == 10).Revenue);
        Assert.Equal(10m, lines.Single(l => l.OrderId == 10).Kg);
    }

    [Fact]
    public void Ordered_statuses_come_from_settings_and_channel_points_go_to_their_channel_region()
    {
        const long havas = 26614;
        var options = new SalesOptions
        {
            OrderedStatuses = ["delivered"],
            ChannelRegions = [new SalesChannelRegion { Name = "Сети", Direction = "КА", Markets = [havas] }],
        };
        RawOrderLine[] orders = [Raw(1, "delivered", "2026-09-02", accepted: "2026-09-03", branch: "Завод", market: havas), Raw(2, "given", "2026-09-04")];

        var ordered = SecondarySales.OrderedLines(orders, OrderedFrom, new DateOnly(2026, 9, 30), options, channels: true);
        var sold = SecondarySales.Build(orders, [], [], OrderedFrom, new DateOnly(2026, 9, 30), options, channels: true);

        var line = Assert.Single(ordered); // «отдан» в настройке не указан
        Assert.Equal(sold.Lines.Single(l => l.OrderId == 1).BranchId, line.BranchId); // точка «Сетей» — в регион-канал, как у продаж
        Assert.Empty(SecondarySales.OrderedLines(orders.Take(1), OrderedFrom, new DateOnly(2026, 9, 30), options, channels: false)); // «Завод»
    }

    private static MonthData OrdersData() => WithOrdered(
        Data(agents: new Dictionary<long, AgentInfo>
        {
            [1] = new(1, "Агент 1", true, North, false, true),
            [2] = new(2, "Агент 2", true, North, false, true),
            [3] = new(3, "Агент 3", true, South, false, true),
            [5] = new(5, "Агент 5", true, null, false, true), // без региона в профиле и пока только с заявками
        }),
        [
            Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1),
            Line(2, 2, 11, branch: 101, kg: 80, revenue: 800, order: 20),
            Line(2, 2, 15, branch: 101, kg: 20, revenue: 200, order: 23),
            Line(3, null, 12, branch: 101, kg: 7, revenue: 70, order: 21),
            Line(4, 5, 16, branch: 101, kg: 30, revenue: 300, order: 22),
            Line(5, 3, 13, branch: 102, kg: 40, revenue: 400, order: 4),
            Line(6, 4, 14, branch: 999, kg: 5, revenue: 50, order: 5),
        ]);

    [Fact]
    public void Country_calendar_by_orders_keeps_rows_and_splits_each_region_into_its_reps()
    {
        var analytics = new SalesAnalytics(OrdersData());
        var shown = analytics.Republic(OrderedFrom, OrderedTo);

        var view = analytics.WithCalendarBasis(shown, SalesAnalytics.OrdersBasis, wholeCountry: true);

        Assert.Equal(shown.Calendar.Rows.Select(r => (r.Id, r.Name)), view.Calendar.Rows.Select(r => (r.Id, r.Name)));
        var north = view.Calendar.Rows.Single(r => r.Name == "Север");
        Assert.Equal([100m, 100m, 7m, 30m, null], north.Days.Take(5));
        Assert.Equal(237m, north.Total);
        Assert.Equal(
            [("Агент 1", 100m), ("Агент 2", 100m), ("Агент 5", 30m), ("Прочие заявки", 7m)],
            north.Children!.Select(c => (c.Name, c.Total)));
        Assert.Equal(north.Total, north.Children!.Sum(c => c.Total));
        Assert.Equal(282m, view.Calendar.Total); // все заявки страны
        Assert.Equal(view.Calendar.Total, view.Calendar.TotalDays.Sum(d => d ?? 0));

        // АКБ — уникальные точки: у «Агента 2» две заявки в разные точки в один день.
        var akb = analytics.WithCalendarBasis(analytics.Republic(OrderedFrom, OrderedTo, "akb"), SalesAnalytics.OrdersBasis, wholeCountry: true);
        var north2 = akb.Calendar.Rows.Single(r => r.Name == "Север");
        Assert.Equal(2m, north2.Days[1]);
        Assert.Equal(5m, north2.Total);
        Assert.Equal("akb", akb.Calendar.Metric);
    }

    [Fact]
    public void Manager_and_region_calendars_by_orders_cover_only_their_regions()
    {
        var analytics = new SalesAnalytics(OrdersData());

        var mine = analytics.WithCalendarBasis(analytics.MyRegions([South], OrderedFrom, OrderedTo), SalesAnalytics.OrdersBasis);
        Assert.Equal(["Юг"], mine.Calendar.Rows.Select(r => r.Name));
        Assert.Equal(40m, mine.Calendar.Total);

        var shown = analytics.Region(North, OrderedFrom, OrderedTo, "kg", null);
        var region = analytics.WithCalendarBasis(shown, North, SalesAnalytics.OrdersBasis);
        Assert.Equal(["Агент 1", "Агент 2", "Агент 5"], region.Calendar.Rows.Select(r => r.Name));
        Assert.Equal(237m, region.Calendar.Total); // с заявкой без ТП, как итог календаря продаж региона
        Assert.Equal([100m, 100m, 30m], region.Calendar.Rows.Select(r => r.Total));
    }

    [Fact]
    public void Delivered_basis_leaves_the_sales_calendar_as_it_was()
    {
        var analytics = new SalesAnalytics(OrdersData());
        var shown = analytics.Republic(OrderedFrom, OrderedTo);

        Assert.Same(shown, analytics.WithCalendarBasis(shown, null, wholeCountry: true));
        Assert.Same(shown, analytics.WithCalendarBasis(shown, SalesAnalytics.DeliveredBasis, wholeCountry: true));
        Assert.Same(shown, analytics.WithCalendarBasis(shown, "что-то", wholeCountry: true));
    }
}
