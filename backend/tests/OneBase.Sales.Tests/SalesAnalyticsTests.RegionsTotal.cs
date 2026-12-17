using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Все регионы»: строка «Итого» (GroupView.RegionsTotal) и «План на дату» / «Отклонение» / «Вып. на дату» с сервера (17.12.2026):
/// итог — тот же расчёт строки по всему охвату (суммы — суммы строк, проценты — из общих сумм), план на дату — по доле месяца прогноза.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static readonly DateOnly Sep10 = new(2026, 9, 10);

    /// <summary>Север: ТП 1 — 3 визита, 1 заказ; ТП 2 — 2 визита, 1 заказ. Юг: ТП 3 — 4 визита, 1 заказ (и возврат без заказа).</summary>
    private static IReadOnlyList<VisitRecord> TotalVisits() =>
    [
        Visit(1, 10, 1), Visit(1, 10, 2), Visit(1, 15, 3),
        Visit(2, 11, 2), Visit(2, 18, 3),
        Visit(3, 13, 1), Visit(3, 13, 2), Visit(3, 16, 3), Visit(3, 17, 4),
    ];

    private static SaleLine Given(long agent, long market, long branch, decimal kg) => Line(9, agent, market, branch, kg, kg * 10, order: 900 + market);

    private static decimal R(decimal? v) => Math.Round(v!.Value, 6);

    [Fact]
    public void Regions_total_sums_the_rows_and_takes_percentages_from_the_sums()
    {
        var analytics = new SalesAnalytics(Data(planSource: PlanSources.Rop, visits: TotalVisits(), inTransit: [Given(1, 10, 101, 7), Given(3, 13, 102, 3)]));

        var view = analytics.Republic(Sep1, Sep10);
        var total = view.RegionsTotal!;
        var rows = view.Regions;

        Assert.Equal((UnitKinds.Total, "Итого"), (total.Kind, total.Name));
        // Суммы — суммы строк (в том числе «Без региона»: продажа филиала без региона 5 кг).
        Assert.Equal(210m, total.FactKg);
        Assert.Equal(rows.Sum(r => r.FactKg), total.FactKg);
        Assert.Equal(rows.Sum(r => r.Revenue), total.Revenue);
        Assert.Equal(rows.Sum(r => r.PlanKg ?? 0), total.PlanKg);
        Assert.Equal(360m, total.PlanKg);
        Assert.Equal(rows.Sum(r => r.VisitsWithoutOrder), total.VisitsWithoutOrder);
        Assert.Equal(10m, total.InTransitKg);
        Assert.Equal(rows.Sum(r => r.InTransitKg ?? 0), total.InTransitKg);
        Assert.Equal(rows.Sum(r => r.Flags.Critical), total.Flags.Critical);
        Assert.Equal(rows.Sum(r => r.Flags.Risk), total.Flags.Risk);
        Assert.Equal(R(rows.Sum(r => r.ForecastKg)), R(total.ForecastKg));
        Assert.Equal(rows.Sum(r => r.Akb), total.Akb); // точки регионов не пересекаются

        // Проценты — из сумм, не средним строк: выполнение 210 ÷ 360 (регион без плана добавляет факт, но не план); страйк — все заказы
        // ÷ все визиты: Север 2 ÷ 5, Юг 1 ÷ 4, «Без региона» — заказ ТП 4 без визитов (своего страйка нет) → 4 ÷ 9, а не среднее 32,5%.
        Assert.Equal(210m, total.PlanFactKg);
        Assert.Equal(210m / 360m, total.Execution);
        Assert.Equal((0.4m, 0.25m), (rows.Single(r => r.Name == "Север").Strike!.Value, rows.Single(r => r.Name == "Юг").Strike!.Value));
        Assert.Equal(4m / 9m, total.Strike);
        Assert.Equal(view.Kpi.Conversion.Value, total.Strike);
        Assert.NotEqual((rows.Single(r => r.Name == "Север").Strike!.Value + rows.Single(r => r.Name == "Юг").Strike!.Value) / 2, total.Strike);
        Assert.Equal(R(total.ForecastKg / total.PlanKg), R(total.ForecastExecution));

        // Итог — те же цифры, что плитки страницы.
        Assert.Equal((view.Kpi.FactKg, view.Kpi.PlanKg, view.Kpi.Execution, view.Kpi.Akb), (total.FactKg, total.PlanKg, total.Execution, total.Akb));
    }

    [Fact]
    public void Plan_to_date_uses_the_forecast_share_and_the_total_follows_the_rows()
    {
        var analytics = new SalesAnalytics(Data(planSource: PlanSources.Rop, visits: TotalVisits()));
        var view = analytics.Republic(Sep1, Sep10);
        var share = analytics.PlanShareAt(null)!.Value;
        var north = view.Regions.Single(r => r.Name == "Север");

        Assert.Equal(10, view.PlanDay);
        Assert.Equal(10m / 30m, share); // истории нет — ход месяца по дням
        Assert.Equal(Math.Round(300m * share, 3), north.PlanToDateKg);
        Assert.Equal(175m - Math.Round(300m * share, 3), north.DeviationKg);
        Assert.Equal(R(175m / (300m * share)), R(north.ExecutionToDate));
        // На отчётный день «Вып. на дату» и прогноз выполнения — одно и то же число (та же доля месяца).
        Assert.Equal(R(north.ForecastExecution), R(north.ExecutionToDate));

        var total = view.RegionsTotal!;
        Assert.Equal(R(view.Regions.Sum(r => r.PlanToDateKg ?? 0)), R(total.PlanToDateKg));
        Assert.Equal(R(total.PlanFactKg - total.PlanToDateKg), R(total.DeviationKg));
        Assert.Equal(R(total.PlanFactKg / total.PlanToDateKg), R(total.ExecutionToDate));
        // Строка без плана («Без региона») — без колонок «на дату»: её факт есть в итоге факта в плане, плана нет.
        var noRegion = view.Regions.Single(r => r.PlanKg is null);
        Assert.Equal((null, null, null), (noRegion.PlanToDateKg, noRegion.DeviationKg, noRegion.ExecutionToDate));
    }

    [Fact]
    public void Plan_day_recalculates_only_the_to_date_columns()
    {
        var analytics = new SalesAnalytics(Data(planSource: PlanSources.Rop, visits: TotalVisits()));
        var view = analytics.Republic(Sep1, Sep10);

        var on20 = analytics.WithPlanDay(view, 20);
        var north = on20.Regions.Single(r => r.Name == "Север");
        Assert.Equal(20, on20.PlanDay);
        Assert.Equal((200m, -25m), (north.PlanToDateKg!.Value, north.DeviationKg!.Value)); // 300 × 20/30; 175 − 200
        Assert.Equal(175m / 200m, north.ExecutionToDate);
        Assert.Equal(240m, on20.RegionsTotal!.PlanToDateKg); // 360 × 20/30
        Assert.Equal(view.RegionsTotal!.FactKg, on20.RegionsTotal.FactKg); // факт — на отчётный день
        Assert.Equal(view.Regions.Select(r => r.ForecastKg), on20.Regions.Select(r => r.ForecastKg));

        Assert.Same(view, analytics.WithPlanDay(view, null));
        Assert.Same(view, analytics.WithPlanDay(view, 10)); // отчётный день — ответ как есть
        var end = analytics.WithPlanDay(view, 45); // вне месяца — последний день: весь план
        Assert.Equal((30, 300m), (end.PlanDay!.Value, end.Regions.Single(r => r.Name == "Север").PlanToDateKg!.Value));
        Assert.Equal(10m, analytics.WithPlanDay(view, 0).Regions.Single(r => r.Name == "Север").PlanToDateKg); // раньше 1-го — к концу 1-го: 300 × 1/30
    }

    [Fact]
    public void Plan_day_before_the_first_data_of_the_month_is_the_first_of_this_month()
    {
        // Данных за сентябрь ещё нет: отчётный день — 31.08. День плана — 1-е сентября (а не «31.09»), план на дату — к концу 1-го: 300 × 1/30.
        var analytics = new SalesAnalytics(Data(planSource: PlanSources.Rop, current: [], dataThrough: new DateOnly(2026, 8, 31), today: Sep1));
        var view = analytics.Republic(Sep1, Sep1);
        var north = view.Regions.Single(r => r.Name == "Север");

        Assert.Equal(1, view.PlanDay);
        Assert.Equal(1m / 30m, analytics.PlanShareAt(null));
        Assert.Equal((10m, -10m), (north.PlanToDateKg!.Value, north.DeviationKg!.Value));
        Assert.Same(view, analytics.WithPlanDay(view, 1)); // 1-е — день по умолчанию
        // 31-е — не «отчётный день» прошлого месяца, а конец сентября: весь план.
        var end = analytics.WithPlanDay(view, 31);
        Assert.Equal((30, 300m), (end.PlanDay!.Value, end.Regions.Single(r => r.Name == "Север").PlanToDateKg!.Value));
    }

    [Fact]
    public void Region_with_only_orders_at_the_courier_has_a_row_so_rows_add_up_to_the_total()
    {
        // «Восток» — ни продаж, ни плана, ни ТП, только заказ «отдан» 4 кг; «Без региона» — только «отдан» 2 кг (продажи филиала 999 нет).
        var east = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var current = new List<SaleLine> { Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1), Line(4, 3, 13, branch: 102, kg: 40, revenue: 400, order: 4) };
        var view = new SalesAnalytics(Data(planSource: PlanSources.Rop, current: current, inTransit: [Given(9, 20, 103, 4), Given(9, 21, 999, 2), Given(1, 10, 101, 7)],
            regions: [new RegionInfo(North, 101, "Север", Rm1, null, null), new RegionInfo(South, 102, "Юг", Rm1, null, null), new RegionInfo(east, 103, "Восток", Rm1, null, null)]))
            .Republic(Sep1, Sep10);

        Assert.Equal(4m, view.Regions.Single(r => r.Name == "Восток").InTransitKg);
        Assert.Equal(2m, view.Regions.Single(r => r.Id == Guid.Empty.ToString()).InTransitKg);
        Assert.Equal(13m, view.RegionsTotal!.InTransitKg);
        Assert.Equal(view.Regions.Sum(r => r.InTransitKg ?? 0), view.RegionsTotal.InTransitKg);
    }

    [Fact]
    public void Closed_month_has_a_total_but_no_plan_to_date()
    {
        var analytics = new SalesAnalytics(Data(planSource: PlanSources.Rop, visits: TotalVisits(), dataThrough: new DateOnly(2026, 9, 30), today: new DateOnly(2026, 10, 5)));
        var view = analytics.Republic(Sep1, new DateOnly(2026, 9, 30));

        Assert.Null(view.PlanDay);
        Assert.Equal(210m, view.RegionsTotal!.FactKg);
        Assert.Null(view.RegionsTotal.ForecastKg);
        Assert.All(view.Regions.Append(view.RegionsTotal), r => Assert.Equal((null, null, null), (r.PlanToDateKg, r.DeviationKg, r.ExecutionToDate)));
        Assert.Same(view, analytics.WithPlanDay(view, 15));
    }

    [Fact]
    public void Total_without_plans_or_sales_stays_empty_not_zero_percent()
    {
        // Ни планов регионов, ни планов ТП: план, выполнение и колонки «на дату» — пусто, суммы — как есть.
        var noPlan = new SalesAnalytics(Data(plans: [])).Republic(Sep1, Sep10).RegionsTotal!;
        Assert.Equal((null, null, null, null), (noPlan.PlanKg, noPlan.Execution, noPlan.PlanToDateKg, noPlan.ExecutionToDate));
        Assert.Equal(210m, noPlan.FactKg);

        // Продаж нет: факт 0, страйка и прогноза выполнения нет (делить не на что), план на дату есть, отклонение — минус план на дату.
        var noSales = new SalesAnalytics(Data(current: [])).Republic(Sep1, Sep10).RegionsTotal!;
        Assert.Equal((0m, 0m, 0), (noSales.FactKg, noSales.Revenue, noSales.Akb));
        Assert.Null(noSales.Strike);
        Assert.Equal(360m, noSales.PlanKg);
        Assert.Equal(-noSales.PlanToDateKg, noSales.DeviationKg);
        Assert.Equal(0m, noSales.ExecutionToDate);
    }

    [Fact]
    public void Agent_without_region_and_without_sales_gets_the_no_region_row_so_rows_add_up_to_the_total()
    {
        // ТП 5 — без региона и без продаж, 2 визита без заказов: в «Итого» его визиты есть, значит, есть и строка «Без региона».
        var agents = new Dictionary<long, AgentInfo>
        {
            [1] = new(1, "Агент 1", true, North, false, true),
            [2] = new(2, "Агент 2", true, North, false, true),
            [3] = new(3, "Агент 3", true, South, false, true),
            [5] = new(5, "Агент 5", true, null, false, true),
        };
        var current = new List<SaleLine> { Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1), Line(4, 3, 13, branch: 102, kg: 40, revenue: 400, order: 4) };
        var view = new SalesAnalytics(Data(planSource: PlanSources.Rop, agents: agents, current: current,
            visits: [.. TotalVisits(), Visit(5, 30, 2), Visit(5, 31, 3)])).Republic(Sep1, Sep10);

        var noRegion = view.Regions.Single(r => r.Id == Guid.Empty.ToString());
        Assert.Equal(2, noRegion.VisitsWithoutOrder);
        Assert.Equal(view.Regions.Sum(r => r.VisitsWithoutOrder), view.RegionsTotal!.VisitsWithoutOrder);
        Assert.Equal(view.Kpi.VisitsWithoutOrder, view.RegionsTotal.VisitsWithoutOrder);
    }

    [Fact]
    public void Direction_total_covers_only_its_regions()
    {
        var other = Guid.NewGuid();
        var analytics = new SalesAnalytics(Data(
            visits: TotalVisits(),
            directions: [new DirectionInfo(Rm1, "РМ 1", false, null, null, 1), new DirectionInfo(other, "РМ 2", false, null, null, 2)],
            regions: [new RegionInfo(North, 101, "Север", Rm1, null, null), new RegionInfo(South, 102, "Юг", other, null, null)]));

        var rm1 = analytics.Direction(Rm1.ToString(), Sep1, Sep10);
        Assert.Equal((175m, 300m), (rm1.RegionsTotal!.FactKg, rm1.RegionsTotal.PlanKg!.Value));
        Assert.Equal(rm1.Regions.Sum(r => r.FactKg), rm1.RegionsTotal.FactKg);
        Assert.Equal(2m / 5m, rm1.RegionsTotal.Strike); // ТП 1 и 2: 2 заказа ÷ 5 визитов
    }
}
