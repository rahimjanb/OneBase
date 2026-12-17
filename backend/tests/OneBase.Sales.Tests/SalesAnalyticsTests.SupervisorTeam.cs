using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// Команда СВР (17.12.2026): «Моя команда» СВР без отмеченных ТП — только ТП его регионов (регион ТП — как его считает раздел продаж, по нему же
/// SalesScope.CanSeeAgent открывает карточку), а не любой ТП с продажей в его филиале; RouteSplit и MarketKg по нескольким ТП — область
/// команды для блока продаж Analytik (SalesPeriodEngine).
/// </summary>
public partial class SalesAnalyticsTests
{
    /// <summary>Как Data() по умолчанию, и ТП 3 (регион Юг) один раз продал в филиале Севера: 7 кг в точку 15.</summary>
    private static MonthData WithVisitor() => Data(current:
    [
        Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1),
        Line(2, 2, 11, branch: 101, kg: 50, revenue: 500, order: 2),
        Line(3, null, 12, branch: 101, kg: 25, revenue: 250, order: 3),
        Line(4, 3, 13, branch: 102, kg: 40, revenue: 400, order: 4),
        Line(5, 3, 13, branch: 102, kg: -10, revenue: -100, order: null),
        Line(6, 4, 14, branch: 999, kg: 5, revenue: 50, order: 5),
        Line(7, 3, 15, branch: 101, kg: 7, revenue: 70, order: 6), // ТП Юга в филиале Севера
    ]);

    [Fact]
    public void Supervisor_without_a_team_sees_only_agents_of_his_regions_not_visitors_from_other_regions()
    {
        var analytics = new SalesAnalytics(WithVisitor());

        // СВР Севера без отмеченных ТП: ТП 3 продал в его филиале, но регион ТП 3 — Юг (его карточка СВР Севера закрыта). Весь факт ТП 3,
        // его точки и план в «Моей команде» Севера были бы чужим регионом.
        Assert.Equal([1L, 2L], analytics.TeamAgents(null, [North]).Order());
        var north = analytics.Team(null, [North], null);
        Assert.False(north.Chosen);
        Assert.Equal([1L, 2L], north.Agents.Select(a => a.AgentId).Order());
        Assert.Equal(150m, north.Kpi.FactKg);
        Assert.Equal([10L, 11L], north.NewMarkets.Select(m => m.MarketId).Order());
        Assert.Equal(("Север", 2), (Assert.Single(north.Regions).Name, north.Regions.Single().Agents));

        // СВР Юга — ТП 3 со всеми его продажами, и в филиале Севера тоже (как в его карточке).
        var south = analytics.Team(null, [South], null);
        Assert.Equal([3L], south.Agents.Select(a => a.AgentId));
        Assert.Equal(37m, south.Kpi.FactKg);

        // Отмеченная команда — как раньше: ТП из любого региона, все их продажи.
        var chosen = analytics.Team([1, 3], [North], null);
        Assert.True(chosen.Chosen);
        Assert.Equal(137m, chosen.Kpi.FactKg);
    }

    [Fact]
    public void Route_split_and_market_kg_by_several_agents_count_only_their_lines_and_a_shared_point_once()
    {
        var analytics = new SalesAnalytics(Data(current:
        [
            Line(1, 1, 10, branch: 101, kg: 100, revenue: 1000, order: 1),
            Line(2, 2, 11, branch: 101, kg: 50, revenue: 500, order: 2),
            Line(3, 3, 10, branch: 102, kg: 40, revenue: 400, order: 3), // ТП Юга — в ту же точку 10
            Line(4, 3, 13, branch: 102, kg: -10, revenue: -100, order: null), // возврат
            Line(5, null, 12, branch: 101, kg: 25, revenue: 250, order: 4), // без ТП — не команда
        ]));

        // Команда ТП 1 и ТП 3: только их строки (без ТП 2 и продаж без ТП), точка 10 у двоих — одна в АКБ, точка 13 — только возврат.
        var team = analytics.RouteSplit(Sep1, Sep10, agents: [1, 3]);
        Assert.Equal(new RouteSales(2, 1300, 130, 1), team.Total.Total);
        Assert.Equal(-10m, team.Total.ReturnsKg);
        Assert.Equal(["Север", "Юг"], team.Regions.Select(r => r.Name).Order());
        Assert.Equal(130m, team.Days.Sum(d => d.Kg));
        Assert.Equal([(10L, 140m), (13L, -10m)], analytics.MarketKg(Sep1, Sep10, agents: [1, 3]).OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));

        // Один ТП — как раньше; пустая команда — ничего, а не вся республика.
        Assert.Equal(new RouteSales(1, 1000, 100, 1), analytics.RouteSplit(Sep1, Sep10, agent: 1).Total.Total);
        Assert.Equal(new RouteSales(0, 0, 0, 0), analytics.RouteSplit(Sep1, Sep10, agents: []).Total.Total);
        Assert.Empty(analytics.MarketKg(Sep1, Sep10, agents: []));
    }
}
