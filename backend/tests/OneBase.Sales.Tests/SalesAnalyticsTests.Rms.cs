using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Все РМ» (27.12.2026): РМ — направления-РМ (не каналы и не «Без направления»), у каждого итог его регионов, регионы с супервайзерами
/// и ТП с прогрессом (сначала отстающие), команда по статусам; охват РМ — только его регионы.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static readonly Guid Rm2 = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Channel = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Bazar = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static MonthData RmsData() => Data(
        directions:
        [
            new DirectionInfo(Rm1, "Север и центр", false, "Иванов И.", null, 1),
            new DirectionInfo(Rm2, "Юг", false, "Петров П.", null, 2),
            new DirectionInfo(Channel, "Базар", true, null, null, 3),
        ],
        regions:
        [
            new RegionInfo(North, 101, "Север", Rm1, "СВ Север", "Дилер 1"),
            new RegionInfo(South, 102, "Юг", Rm2, null, null),
            new RegionInfo(Bazar, 103, "Базар", Channel, null, null),
        ],
        plans:
        [
            new PlanRow(North, null, 9, null, 300),
            new PlanRow(South, null, 9, null, 60),
            new PlanRow(North, 1, 9, null, 120), // ТП 1: 100 из 120 к 10-му — в графике
            new PlanRow(North, 2, 9, null, 400), // ТП 2: 50 из 400 — сильно отстаёт
        ]);

    [Fact]
    public void All_rms_lists_regional_managers_with_their_regions_team_and_agents_worst_first()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms();

        // Канал «Базар» — не РМ; порядок — как в настройках.
        Assert.Equal(["Север и центр", "Юг"], view.Managers.Select(m => m.Name));
        var north = view.Managers[0];
        Assert.Equal("Иванов И.", north.Manager);
        Assert.Equal(Rm1.ToString(), north.Id);
        Assert.Equal(175m, north.Unit.FactKg); // ТП 1 + ТП 2 + продажа без ТП в филиале Севера
        Assert.Equal(("Север", "СВ Север", "Дилер 1"), (Assert.Single(north.Regions).Row.Name, north.Regions[0].Supervisor, north.Regions[0].Dealer));

        // ТП: сначала тот, кто сильнее отстаёт от своего плана.
        Assert.Equal([2L, 1L], north.Agents.Select(a => a.AgentId));
        Assert.Equal(2, north.Team.Agents);
        Assert.Equal(1, north.Team.OnTrack);
        Assert.Equal(1, north.Team.Lagging);
        Assert.Equal(0, north.Team.NoPlan);
        Assert.Equal(1, north.Team.Supervisors);

        // У ТП 3 плана нет; супервайзер региона не заведён.
        var south = view.Managers[1];
        Assert.Equal(30m, south.Unit.FactKg);
        Assert.Equal((1, 1, 0), (south.Team.Agents, south.Team.NoPlan, south.Team.Supervisors));

        // Итог и команда всех РМ — их регионы вместе, без канала.
        Assert.Equal(205m, view.Total.FactKg);
        Assert.Equal(3, view.TotalTeam.Agents);
        Assert.Equal(1, view.TotalTeam.Supervisors);
    }

    [Fact]
    public void Rm_scope_sees_only_his_regions()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms(new HashSet<Guid> { South });

        var only = Assert.Single(view.Managers);
        Assert.Equal("Юг", only.Name);
        Assert.Equal([3L], only.Agents.Select(a => a.AgentId));
        Assert.Equal(30m, view.Total.FactKg);
    }

    [Fact]
    public void Rm_status_follows_execution_to_date_and_is_empty_without_a_plan()
    {
        var withPlan = new UnitRow("1", "РМ", null, 100, 50, 0.5m, 150, 1.5m, 0, 0, null, 0, 0, 0, [], new FlagCounts(0, 0),
            ExecutionLevel: TargetLevel.Bad, ForecastExecutionLevel: TargetLevel.Good, ExecutionToDateLevel: TargetLevel.Warning);
        Assert.Equal(TargetLevel.Warning, SalesAnalytics.StatusOf(withPlan));
        Assert.Equal(TargetLevel.Good, SalesAnalytics.StatusOf(withPlan with { ExecutionToDateLevel = null }));
        Assert.Null(SalesAnalytics.StatusOf(withPlan with { PlanKg = null }));
    }
}
