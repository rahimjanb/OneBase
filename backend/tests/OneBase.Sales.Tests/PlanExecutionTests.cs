using OneBase.Application.Sales.Metrics;
using OneBase.Domain.Sales;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Выполнение плана» (ТЗ «Аналитика отставания от плана в профиле РМ»): рабочие дни, формулы строки, пороги цвета и раскладка
/// региона по ТП. Сентябрь 2026: 1-е — вторник и праздник, воскресенья 6, 13, 20, 27 — рабочих дней 25.
/// </summary>
public class PlanExecutionTests
{
    private static readonly DateOnly September = new(2026, 9, 1);
    private static readonly Dictionary<DateOnly, string> Independence = new() { [new DateOnly(2026, 9, 1)] = "День независимости" };
    private static readonly PlanThresholds Defaults = PlanThresholds.Default;

    /// <summary>Данные по 10.09 включительно, сегодняшнего неполного дня нет.</summary>
    private static PlanWorkDays TenDays() => PlanExecutionMath.Days(September, workedDays: 10, fullDays: 10, closed: false, todayShare: 0, Independence);

    [Fact]
    public void Working_days_skip_sundays_and_holidays()
    {
        var days = TenDays();

        Assert.Equal(25, days.Total); // 30 − 4 воскресенья − праздник
        Assert.Equal(8, days.Passed); // 1–10: без воскресенья 6-го и праздника 1-го
        Assert.Equal(8m, days.Elapsed);
        Assert.Equal(17, days.Remaining);
        Assert.False(days.TodayInProgress);
        Assert.Equal(new DateOnly(2026, 9, 10), days.ReportDay);
        Assert.Equal([new PlanHoliday(new DateOnly(2026, 9, 1), "День независимости")], days.Holidays);
    }

    [Fact]
    public void Unfinished_today_counts_by_its_share_and_stays_in_remaining_days()
    {
        // 10.09 (четверг) идёт: прошли целиком 2–9 без воскресенья — 7 дней, сегодня — половина.
        var days = PlanExecutionMath.Days(September, workedDays: 10, fullDays: 9, closed: false, todayShare: 0.5m, Independence);

        Assert.True(days.TodayInProgress);
        Assert.Equal(7, days.Passed);
        Assert.Equal(7.5m, days.Elapsed);
        Assert.Equal(18, days.Remaining); // сегодняшний — ещё в оставшихся
    }

    [Fact]
    public void Sunday_in_progress_adds_no_plan()
    {
        // 06.09 — воскресенье: план на него не начисляется, продажи — в факте.
        var days = PlanExecutionMath.Days(September, workedDays: 6, fullDays: 5, closed: false, todayShare: 0.8m, Independence);

        Assert.False(days.TodayInProgress);
        Assert.Equal(4, days.Passed);
        Assert.Equal(4m, days.Elapsed);
        Assert.Equal(21, days.Remaining);
    }

    [Fact]
    public void Row_follows_the_formulas()
    {
        var row = PlanExecutionMath.Row(300, 175, TenDays(), closed: false, Defaults);

        Assert.Equal(300m, row.Plan);
        Assert.Equal(12m, row.DailyPlan); // 300 ÷ 25
        Assert.Equal(96m, row.PlanToDate); // 12 × 8
        Assert.Equal(175m / 300m, row.FactShare);
        Assert.Equal(79m, row.Lag); // факт − план на дату: опережаем
        Assert.Equal(79m / 300m, row.LagShare);
        Assert.Equal(125m / 17m, row.RequiredDaily); // (300 − 175) ÷ 17
        Assert.Equal(175m / 96m, row.Forecast);
        Assert.Equal(175m / 96m * 300m, row.ForecastAmount);
        Assert.Equal(TargetLevel.Good, row.Level);
    }

    [Fact]
    public void Lag_is_negative_when_behind()
    {
        var row = PlanExecutionMath.Row(300, 60, TenDays(), closed: false, Defaults);

        Assert.Equal(-36m, row.Lag); // 60 − 96
        Assert.Equal(-36m / 300m, row.LagShare);
        Assert.Equal(60m / 96m, row.Forecast);
        Assert.Equal(TargetLevel.Bad, row.Level);
    }

    [Fact]
    public void No_plan_or_zero_plan_gives_only_the_fact()
    {
        foreach (var plan in new decimal?[] { null, 0m })
        {
            var row = PlanExecutionMath.Row(plan, 40, TenDays(), closed: false, Defaults);

            Assert.Equal(40m, row.Fact);
            Assert.Null(row.DailyPlan);
            Assert.Null(row.PlanToDate);
            Assert.Null(row.FactShare);
            Assert.Null(row.Lag);
            Assert.Null(row.RequiredDaily);
            Assert.Null(row.Forecast);
            Assert.Null(row.Level);
        }
    }

    [Fact]
    public void First_day_without_full_working_days_has_no_forecast()
    {
        // 01.09 — праздник, данные только за него: план на дату 0 — прогноза и цвета нет, деления на ноль нет.
        var days = PlanExecutionMath.Days(September, workedDays: 1, fullDays: 0, closed: false, todayShare: 0.3m, Independence);
        var row = PlanExecutionMath.Row(250, 5, days, closed: false, Defaults);

        Assert.Equal(0m, days.Elapsed);
        Assert.Equal(0m, row.PlanToDate);
        Assert.Null(row.Forecast);
        Assert.Null(row.Level);
        Assert.Equal(245m / 25m, row.RequiredDaily);
    }

    [Fact]
    public void Plan_already_done_needs_nothing_per_day()
    {
        var row = PlanExecutionMath.Row(100, 130, TenDays(), closed: false, Defaults);

        Assert.Equal(0m, row.RequiredDaily);
        Assert.Equal(TargetLevel.Good, row.Level);
    }

    [Fact]
    public void Closed_month_compares_with_the_whole_plan()
    {
        var days = PlanExecutionMath.Days(September, workedDays: 30, fullDays: 30, closed: true, todayShare: 0, Independence);
        var row = PlanExecutionMath.Row(300, 270, days, closed: true, Defaults);

        Assert.Equal(25, days.Passed);
        Assert.Equal(0, days.Remaining);
        Assert.Equal(300m, row.PlanToDate);
        Assert.Equal(-30m, row.Lag);
        Assert.Null(row.RequiredDaily);
        Assert.Equal(0.9m, row.Forecast);
        Assert.Equal(TargetLevel.Warning, row.Level);
    }

    [Fact]
    public void Thresholds_split_green_yellow_red_and_are_configurable()
    {
        Assert.Equal(TargetLevel.Good, PlanExecutionMath.Level(1m, Defaults));
        Assert.Equal(TargetLevel.Warning, PlanExecutionMath.Level(0.95m, Defaults));
        Assert.Equal(TargetLevel.Warning, PlanExecutionMath.Level(0.9m, Defaults));
        Assert.Equal(TargetLevel.Bad, PlanExecutionMath.Level(0.89m, Defaults));
        Assert.Null(PlanExecutionMath.Level(null, Defaults));

        var custom = PlanThresholds.From(new Dictionary<string, decimal> { [SalesTargetKeys.PlanPaceGood] = 0.97m, [SalesTargetKeys.PlanPaceBad] = 0.8m });
        Assert.Equal(TargetLevel.Good, PlanExecutionMath.Level(0.97m, custom));
        Assert.Equal(TargetLevel.Warning, PlanExecutionMath.Level(0.85m, custom));

        // Красный выше зелёного не бывает: порог красного опускается до зелёного, жёлтого нет.
        var swapped = PlanThresholds.From(new Dictionary<string, decimal> { [SalesTargetKeys.PlanPaceGood] = 0.9m, [SalesTargetKeys.PlanPaceBad] = 1.1m });
        Assert.Equal(0.9m, swapped.Bad);
        Assert.Equal(TargetLevel.Bad, PlanExecutionMath.Level(0.89m, swapped));
    }
}
