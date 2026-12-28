using OneBase.Application.Sales.Metrics;
using OneBase.Application.Sales.Rms;
using OneBase.Application.Sales.WorkTime;
using OneBase.Domain.Hr;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Все РМ» (28.12.2026): кадры РМ из HR «Численность по регионам» (регионы продаж → участки HR по названию, участок — один раз) и опоздания
/// команды из «Рабочего времени» за месяц по сегодня.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static HrOrgNode HrRegion(string title, int tp, int twizos, int filled, int vacancies, int svrPlan, int svrFilled) => new()
    {
        Kind = HrOrgKinds.Region,
        Title = title,
        TpNorm = tp,
        TwizosNorm = twizos,
        Filled = filled,
        Vacancies = vacancies,
        SvrPlan = svrPlan,
        SvrFilled = svrFilled,
    };

    [Fact]
    public void Rm_staff_sums_matched_hr_regions_once_and_counts_shortage_per_region()
    {
        var fergana = HrRegion("Фергана · Маргилан", 8, 2, 7, 2, 2, 1); // не хватает 3 ТП и 1 СВР
        var namangan = HrRegion("Наманган", 5, 0, 6, 0, 1, 1);          // ТП больше плана — нехватки нет
        var bukhara = HrRegion("Бухара", 10, 0, 4, 3, 2, 2);            // не хватает 6 ТП
        var regions = new List<RmsPeopleService.SalesRegionRef>
        {
            new("rm1", "Фаргона"), new("rm1", "Маргилон"), new("rm1", "Наманган"),
            new("rm2", "Бухоро"), new("rm2", "Наманган"),
            new("rm3", "Завод"), // с участком HR не совпал
        };

        var result = RmsPeopleService.StaffOf(regions, [fergana, namangan, bukhara]);

        // РМ 1: «Фаргона» и «Маргилон» — один участок «Фергана · Маргилан»; лишние люди Намангана не закрывают нехватку Ферганы.
        var rm1 = result.ByRm["rm1"];
        Assert.Equal(["Фергана · Маргилан", "Наманган"], rm1.Regions.Select(r => r.Title)); // сначала участки с нехваткой
        Assert.Equal(["Маргилон", "Фаргона"], rm1.Regions[0].SalesRegions);
        Assert.Equal((15, 13, 3, 2), (rm1.TpPlan, rm1.TpFact, rm1.TpShortage, rm1.TpVacancies));
        Assert.Equal((3, 2, 1), (rm1.SvrPlan, rm1.SvrFact, rm1.SvrShortage));

        var rm2 = result.ByRm["rm2"];
        Assert.Equal((15, 10, 6, 3, 0), (rm2.TpPlan, rm2.TpFact, rm2.TpShortage, rm2.TpVacancies, rm2.SvrShortage));

        // У РМ без участков HR кадров нет; в итоге участок двух РМ (Наманган) — один раз.
        Assert.False(result.ByRm.ContainsKey("rm3"));
        var total = Assert.IsType<RmStaff>(result.Total);
        Assert.Equal(3, total.Regions.Count);
        Assert.Equal((25, 17, 9, 1), (total.TpPlan, total.TpFact, total.TpShortage, total.SvrShortage));

        Assert.Null(RmsPeopleService.StaffOf([new("rm3", "Завод")], [fergana]).Total);
    }

    private static WorkReportRow WorkRow(long agent, int planned, int late, int lateMinutes, int absences, int early) =>
        new(agent, $"ТП {agent}", "Регион", null, null, planned, planned, planned, late, lateMinutes, early, early * 15, 0, 0, absences, 0, 0, 0,
            planned > 0 ? 0 : 5);

    [Fact]
    public void Rm_lates_count_team_agents_with_schedule_and_skip_foreign_agents()
    {
        var view = new SalesAnalytics(RmsData()).CachedRms(RmUsers);
        var rows = new[]
        {
            WorkRow(1, 10, 3, 50, 1, 0),
            WorkRow(2, 0, 0, 0, 0, 0),   // графика нет — опоздание не считается
            WorkRow(3, 8, 1, 10, 0, 2),
            WorkRow(99, 9, 7, 300, 2, 0), // ТП не из команд РМ экрана
        };

        var result = RmsPeopleService.LatesOf(view.Managers, rows);

        var north = result.ByRm[view.Managers[0].Id];
        Assert.Equal(new RmLates(1, 1, 3, 50, 1, 0), north);
        Assert.Equal([2L, 1L], result.Work[view.Managers[0].Id].Select(w => w.AgentId)); // в порядке ТП команды
        Assert.False(result.Work[view.Managers[0].Id][0].Schedule);
        Assert.Equal(new RmLates(1, 1, 1, 10, 0, 2), result.ByRm[view.Managers[1].Id]);
        Assert.Equal(new RmLates(2, 2, 4, 60, 1, 2), result.Total);
    }

    [Fact]
    public void Rm_lates_window_is_month_to_today_and_none_for_future_month()
    {
        var period = new SalesAnalytics(RmsData()).CachedRms(RmUsers).Period;
        var today = new DateOnly(2026, 12, 28);

        Assert.Equal((new DateOnly(2026, 12, 1), today), RmsPeopleService.Window(period with { Year = 2026, Month = 12 }, today));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), RmsPeopleService.Window(period with { Year = 2026, Month = 11 }, today));
        Assert.Null(RmsPeopleService.Window(period with { Year = 2027, Month = 1 }, today));
    }
}
