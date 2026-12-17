using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>«Выполнение плана» на данных месяца: регионы как во «Вторичке», ТП региона + «прочие» = факт региона, охват РМ, план в сумах.</summary>
public partial class SalesAnalyticsTests
{
    private static readonly Dictionary<DateOnly, string> NoHolidays = [];

    [Fact]
    public void Plan_execution_regions_match_secondary_and_agents_add_up_to_the_region()
    {
        var view = new SalesAnalytics(Data(planSource: PlanSources.Rop)).PlanExecution(null, "kg", NoHolidays, PlanThresholds.Default);

        Assert.Equal(["Север", "Юг", "Без региона"], view.Regions.Select(r => r.Name));
        Assert.Equal(26, view.Days.Total); // сентябрь без праздников: 30 − 4 воскресенья
        Assert.Equal(9, view.Days.Passed); // 1–10 без воскресенья 6-го

        var north = view.Regions[0];
        Assert.Equal("region", north.PlanFrom);
        Assert.Equal(300m, north.Row.Plan);
        Assert.Equal(175m, north.Row.Fact); // весь факт региона, как «Вторичка»
        Assert.Equal([("Агент 1", 100m), ("Агент 2", 50m)], north.Agents.Select(a => (a.Name, a.Row.Fact)));
        Assert.Equal(25m, north.Other); // продажа без агента
        Assert.Equal(north.Row.Fact, north.Agents.Sum(a => a.Row.Fact) + north.Other);

        // Итог — тот же план и факт, что у республики; с планами регионов он равен и сумме строк («Без региона» — фактом, без плана).
        var republic = new SalesAnalytics(Data(planSource: PlanSources.Rop)).Republic(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 10));
        Assert.Equal(republic.Kpi.PlanKg, view.Total.Plan);
        Assert.Equal(republic.Kpi.PlanFactKg, view.Total.Fact);
        Assert.Equal(republic.Kpi.FactKg, view.Total.Fact);
        Assert.Equal(view.Regions.Sum(r => r.Row.Fact), view.Total.Fact);
    }

    [Fact]
    public void Plan_execution_total_without_region_plans_is_the_republic_not_the_sum_of_rows()
    {
        // Планов регионов на месяц нет. ТП 1 «Севера» (план 1000 кг) продал 300 на «Севере» и 100 на «Юге»; на «Юге» планов нет, его продажи — 500.
        // Строки: «Север» — план 1000, факт 400 (все продажи ТП с планом), «Юг» — без плана, все его 500. Сложив строки, итог был бы 900 из
        // 1000 (90%): продажа ТП 1 на «Юге» — дважды, продажи без плана — в выполнение. Итог — как «Республика»: 400 из 1000.
        var data = Data(
            plans: [new PlanRow(null, 1, 9, null, 1000)],
            current:
            [
                Line(1, 1, 10, branch: 101, kg: 300, revenue: 3000, order: 1),
                Line(2, 1, 13, branch: 102, kg: 100, revenue: 1000, order: 2),
                Line(3, 3, 14, branch: 102, kg: 400, revenue: 4000, order: 3),
            ]);

        var view = new SalesAnalytics(data).PlanExecution(null, "kg", NoHolidays, PlanThresholds.Default);

        var north = view.Regions.Single(r => r.Name == "Север");
        var south = view.Regions.Single(r => r.Name == "Юг");
        Assert.Equal(("agents", 1000m, 400m), (north.PlanFrom, north.Row.Plan!.Value, north.Row.Fact));
        Assert.Equal((null, null, 500m), (south.PlanFrom, south.Row.Plan, south.Row.Fact));

        var republic = new SalesAnalytics(data).Republic(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 10)).Kpi;
        Assert.Equal((1000m, 400m), (view.Total.Plan!.Value, view.Total.Fact));
        Assert.Equal((republic.PlanKg, republic.PlanFactKg!.Value), (view.Total.Plan, view.Total.Fact));
        Assert.Equal(0.4m, view.Total.FactShare);

        // РМ «Севера» и «Юга» — тот же итог; РМ одного «Юга» — плана нет, итог — продажи «Юга».
        Assert.Equal(view.Total, new SalesAnalytics(data).PlanExecution([North, South], "kg", NoHolidays, PlanThresholds.Default).Total);
        var southOnly = new SalesAnalytics(data).PlanExecution([South], "kg", NoHolidays, PlanThresholds.Default).Total;
        Assert.Equal((null, 500m), (southOnly.Plan, southOnly.Fact));
    }

    [Fact]
    public void Plan_execution_of_a_regional_manager_shows_only_his_regions()
    {
        var view = new SalesAnalytics(Data()).PlanExecution([South], "kg", NoHolidays, PlanThresholds.Default);

        var south = Assert.Single(view.Regions);
        Assert.Equal("Юг", south.Name);
        Assert.Equal(60m, view.Total.Plan);
        Assert.Equal(30m, view.Total.Fact); // 40 − 10 возврат
    }

    [Fact]
    public void Agent_plan_counts_only_in_his_own_region()
    {
        var data = Data(
            plans: [new PlanRow(North, null, 9, null, 300), new PlanRow(South, null, 9, null, 60), new PlanRow(null, 1, 9, null, 120)],
            current:
            [
                Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1),
                Line(2, 1, 13, branch: 102, kg: 20, revenue: 200, order: 2), // агент «Севера» продал на «Юге»
                Line(4, 3, 13, branch: 102, kg: 40, revenue: 400, order: 3),
            ]);

        var view = new SalesAnalytics(data).PlanExecution(null, "kg", NoHolidays, PlanThresholds.Default);

        var north = view.Regions.Single(r => r.Name == "Север");
        var south = view.Regions.Single(r => r.Name == "Юг");
        Assert.Equal(120m, north.Agents.Single(a => a.AgentId == 1).Row.Plan);
        var guest = south.Agents.Single(a => a.AgentId == 1);
        Assert.False(guest.Home);
        Assert.Null(guest.Row.Plan);
        Assert.Equal(20m, guest.Row.Fact);
        Assert.Equal(120m, north.AgentsPlan);
        Assert.Null(south.AgentsPlan);
    }

    [Fact]
    public void Plan_execution_in_sums_uses_agents_with_a_sum_plan()
    {
        var data = Data(revenuePlans: [new PlanRow(null, 1, 9, null, 2000), new PlanRow(null, 3, 9, null, 500)]);

        var view = new SalesAnalytics(data).PlanExecution(null, "sum", NoHolidays, PlanThresholds.Default);

        Assert.Equal("sum", view.Metric);
        var north = view.Regions.Single(r => r.Name == "Север");
        Assert.Equal("agents", north.PlanFrom);
        Assert.Equal(2000m, north.Row.Plan);
        Assert.Equal(1000m, north.Row.Fact); // выручка агента 1; агент 2 без плана в сумах чужой план не выполняет
        Assert.Equal(500m, north.Agents.Single(a => a.AgentId == 2).Row.Fact);
        Assert.Equal(250m, north.Other);
        Assert.Equal(2500m, view.Total.Plan);
        // Итог — плитка «Выручка / план»: выручка ТП с планом в сумах 1000 + (400 − 100); «Без региона» (50, плана нет) в итог не входит.
        Assert.Equal(1300m, view.Total.Fact);
        Assert.Equal(50m, view.Regions.Single(r => r.Name == "Без региона").Row.Fact);
        var tile = new SalesAnalytics(data).Republic(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 10)).Kpi.RevenuePlan!;
        Assert.Equal((tile.Plan, tile.Fact), (view.Total.Plan!.Value, view.Total.Fact));
    }

    [Fact]
    public void Plan_execution_total_in_sums_leaves_out_revenue_of_regions_without_a_sum_plan()
    {
        // План в сумах — только у ТП 1 «Севера»: 1 млрд, к 15.09 по плану 500 млн (13 из 26 рабочих дней), его выручка 400 млн. У «Юга» плана
        // в сумах нет, выручка 2 млрд. Сложив строки, итог был бы 2,4 млрд: прогноз 480%, «зелёный», отставание +1,9 млрд.
        var data = Data(
            revenuePlans: [new PlanRow(null, 1, 9, null, 1_000_000_000)],
            current:
            [
                Line(1, 1, 10, branch: 101, kg: 100, revenue: 400_000_000, order: 1),
                Line(2, 3, 13, branch: 102, kg: 500, revenue: 2_000_000_000, order: 2),
            ],
            dataThrough: new DateOnly(2026, 9, 15));

        var view = new SalesAnalytics(data).PlanExecution(null, "sum", NoHolidays, PlanThresholds.Default);

        Assert.Equal(2_000_000_000m, view.Regions.Single(r => r.Name == "Юг").Row.Fact); // строка региона без плана — его выручка, как была
        var total = view.Total;
        Assert.Equal((1_000_000_000m, 400_000_000m), (total.Plan!.Value, total.Fact));
        Assert.Equal((500_000_000m, -100_000_000m, 0.8m), (R(total.PlanToDate), R(total.Lag), R(total.Forecast))); // 1 млрд ÷ 26 × 13 — дробь
        Assert.Equal(TargetLevel.Bad, total.Level);
        var tile = new SalesAnalytics(data).Republic(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 15)).Kpi.RevenuePlan!;
        Assert.Equal((tile.Plan, tile.Fact), (total.Plan!.Value, total.Fact));
    }

    [Fact]
    public void Plan_execution_shows_the_no_region_row_when_its_agent_has_only_a_sum_plan()
    {
        // ТП 5 — без региона, без продаж, но с планом в сумах: план есть в итоге — есть и строка «Без региона».
        var data = Data(revenuePlans: [new PlanRow(null, 1, 9, null, 2000), new PlanRow(null, 5, 9, null, 700)],
            current: [Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1)]);

        var view = new SalesAnalytics(data).PlanExecution(null, "sum", NoHolidays, PlanThresholds.Default);

        Assert.Equal(700m, view.Regions.Single(r => r.Name == "Без региона").Row.Plan);
        Assert.Equal(2700m, view.Total.Plan);
        Assert.Equal(view.Regions.Sum(r => r.Row.Plan ?? 0), view.Total.Plan);
    }

    [Fact]
    public void Seller_with_a_plan_outside_the_sales_rep_directory_counts_in_his_region()
    {
        // 3 — «Филиал Оператор», не ТП по справочнику, но с планом в сумах из Linko: план и выручка региона его включают, как «Выручка / план».
        var data = Data(revenuePlans: [new PlanRow(null, 1, 9, null, 2000), new PlanRow(null, 3, 9, null, 500)], agents: RepsAndOperator(),
            salesRepJobs: ["Агент"]);

        var view = new SalesAnalytics(data).PlanExecution(null, "sum", NoHolidays, PlanThresholds.Default);

        var south = view.Regions.Single(r => r.Name == "Юг");
        Assert.Equal(500m, south.Row.Plan);
        Assert.Equal(300m, south.Row.Fact);
        var seller = Assert.Single(south.Agents);
        Assert.Equal((3L, true, 500m), (seller.AgentId, seller.Home, seller.Row.Plan!.Value));
        Assert.Equal(2500m, view.Total.Plan);
    }
}
