using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Telegram.Reports;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Все РМ»: РМ — пользователи OneBase с ролью «РМ» (27.12.2026 были направления-РМ; 28.12 — пользователи), регионы — из их профиля; у каждого
/// итог его регионов, регионы с супервайзерами и ТП с прогрессом (сначала отстающие), команда по статусам; охват РМ — только его регионы.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static readonly Guid Rm2 = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Channel = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Bazar = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Ivanov = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid Petrov = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid Sidorov = Guid.Parse("00000000-0000-0000-0000-0000000000b3");

    /// <summary>Пользователи-РМ: Иванов — Север, Петров — Юг и регион, которого в «Продажах» нет, Сидоров — регионы в профиле не указаны.</summary>
    private static readonly IReadOnlyList<ReportRmUser> RmUsers =
    [
        new(Ivanov, "Иванов Иван", [North]),
        new(Petrov, "Петров Пётр", [South, Guid.Parse("00000000-0000-0000-0000-0000000000ff")]),
        new(Sidorov, "Сидоров Сидор", []),
    ];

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
    public void All_rms_lists_rm_users_with_their_profile_regions_team_and_agents_worst_first()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms(RmUsers);

        // Все пользователи-РМ, и без регионов; имя — ФИО пользователя, Id — пользователь.
        Assert.Equal(["Иванов Иван", "Петров Пётр", "Сидоров Сидор"], view.Managers.Select(m => m.Name));
        var north = view.Managers[0];
        Assert.Equal(Ivanov.ToString(), north.Id);
        Assert.Equal([North], north.RegionIds);
        Assert.Equal(175m, north.Unit.FactKg); // ТП 1 + ТП 2 + продажа без ТП в филиале Севера
        var region = Assert.Single(north.Regions);
        Assert.Equal("Север", region.Row.Name);
        Assert.Equal("СВ Север", region.Supervisor);
        Assert.Equal("Дилер 1", region.Dealer);

        // ТП: сначала тот, кто сильнее отстаёт от своего плана.
        Assert.Equal([2L, 1L], north.Agents.Select(a => a.AgentId));
        Assert.Equal(2, north.Team.Agents);
        Assert.Equal(1, north.Team.OnTrack);
        Assert.Equal(1, north.Team.Lagging);
        Assert.Equal(0, north.Team.NoPlan);
        Assert.Equal(1, north.Team.Supervisors);

        // Регион профиля, которого нет в «Продажах», не считается; у ТП 3 плана нет; супервайзер региона не заведён.
        var south = view.Managers[1];
        Assert.Equal([South], south.RegionIds);
        Assert.Equal(30m, south.Unit.FactKg);
        Assert.Equal(1, south.Team.Agents);
        Assert.Equal(1, south.Team.NoPlan);
        Assert.Equal(0, south.Team.Supervisors);

        // РМ без регионов в профиле — строка без данных и без статуса (всей организации видно, кому их указать).
        var empty = view.Managers[2];
        Assert.Empty(empty.RegionIds);
        Assert.Empty(empty.Regions);
        Assert.Empty(empty.Agents);
        Assert.Equal(0m, empty.Unit.FactKg);
        Assert.Null(empty.Status);

        // Итог и команда всех РМ — их регионы вместе; канал «Базар» ни у кого в профиле — не входит.
        Assert.Equal(205m, view.Total.FactKg);
        Assert.Equal(3, view.TotalTeam.Agents);
        Assert.Equal(1, view.TotalTeam.Supervisors);
    }

    [Fact]
    public void Shared_region_of_two_rms_counts_once_in_the_total()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms([new(Ivanov, "Иванов Иван", [North]), new(Petrov, "Петров Пётр", [North, South])]);

        Assert.Equal(175m, view.Managers[0].Unit.FactKg);
        Assert.Equal(205m, view.Managers[1].Unit.FactKg);
        Assert.Equal(205m, view.Total.FactKg);
        Assert.Equal(3, view.TotalTeam.Agents);
    }

    [Fact]
    public void Rm_scope_sees_only_rms_of_his_regions_and_only_his_regions()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms(RmUsers, new HashSet<Guid> { South });

        // Иванов (Север) и Сидоров (без регионов) — не его регионы.
        var only = Assert.Single(view.Managers);
        Assert.Equal("Петров Пётр", only.Name);
        Assert.Equal([3L], only.Agents.Select(a => a.AgentId));
        Assert.Equal(30m, view.Total.FactKg);
    }

    [Fact]
    public void Changed_profile_regions_are_picked_up_on_the_next_request()
    {
        var analytics = new SalesAnalytics(RmsData());
        Assert.Equal(175m, analytics.CachedRms([new(Ivanov, "Иванов Иван", [North])]).Managers[0].Unit.FactKg);

        // Тот же месяц (кэш аналитики жив), регионы в окне пользователя поменяли — уже по новым.
        var moved = analytics.CachedRms([new(Ivanov, "Иванов Иван", [South])]);
        Assert.Equal(30m, moved.Managers[0].Unit.FactKg);
        Assert.Empty(analytics.CachedRms([]).Managers);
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
