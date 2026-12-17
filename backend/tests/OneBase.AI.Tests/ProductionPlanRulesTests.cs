using OneBase.Application.Production;
using OneBase.Domain.Production;

namespace OneBase.AI.Tests;

/// <summary>Правила плана производства: неделя с понедельника, рабочие дни цеха, раскладка по дням без потерь, точность по единице.</summary>
public class ProductionPlanRulesTests
{
    [Theory]
    [InlineData("2026-12-14", "2026-12-14")]
    [InlineData("2026-12-16", "2026-12-14")]
    [InlineData("2026-12-20", "2026-12-14")]
    [InlineData("2026-12-21", "2026-12-21")]
    public void Week_starts_on_monday(string date, string monday) =>
        Assert.Equal(DateOnly.Parse(monday), ProductionPlanRules.WeekStart(DateOnly.Parse(date)));

    [Fact]
    public void Work_days_mask_round_trips_and_rejects_bad_days()
    {
        Assert.Equal(0b0011111, ProductionPlanRules.Mask([1, 2, 3, 4, 5]));
        Assert.Equal([1, 3, 7], ProductionPlanRules.Days(ProductionPlanRules.Mask([7, 1, 3, 3])!.Value));
        Assert.Null(ProductionPlanRules.Mask([]));
        Assert.Null(ProductionPlanRules.Mask([0, 2]));
        Assert.Null(ProductionPlanRules.Mask([8]));
        var week = new DateOnly(2026, 12, 14);
        Assert.Equal([week, week.AddDays(2), week.AddDays(6)], ProductionPlanRules.WorkDates(week, ProductionPlanRules.Mask([1, 3, 7])!.Value));
        Assert.Equal(6, ProductionPlanRules.WorkDates(week, ProductionPlanRules.DefaultWorkDays).Count);
    }

    [Fact]
    public void Distribution_keeps_the_exact_week_total()
    {
        var week = new DateOnly(2026, 12, 14);
        var five = ProductionPlanRules.WorkDates(week, 0b0011111);

        // 1000,5 кг на 5 дней — поровну.
        Assert.All(ProductionPlanRules.Distribute(1000.5m, five, "кг").Values, v => Assert.Equal(200.1m, v));

        // 100 кг на 3 дня — остаток по 0,001 первым дням, сумма точная.
        var three = ProductionPlanRules.Distribute(100m, five.Take(3).ToList(), "кг");
        Assert.Equal([33.334m, 33.333m, 33.333m], three.OrderBy(x => x.Key).Select(x => x.Value));
        Assert.Equal(100m, three.Values.Sum());

        // Штучное — целыми: 7 шт на 5 дней — 2, 2, 1, 1, 1.
        var pieces = ProductionPlanRules.Distribute(7m, five, "шт");
        Assert.Equal([2m, 2m, 1m, 1m, 1m], pieces.OrderBy(x => x.Key).Select(x => x.Value));

        // Меньше, чем дней: 2 шт на 5 дней — первым двум по одной, остальным ноль.
        Assert.Equal([1m, 1m, 0m, 0m, 0m], ProductionPlanRules.Distribute(2m, five, "шт").OrderBy(x => x.Key).Select(x => x.Value));

        // Нечётная масса и дни не по порядку: сумма всё равно точная.
        var odd = ProductionPlanRules.Distribute(0.007m, [week.AddDays(4), week, week.AddDays(2)], "т");
        Assert.Equal(0.007m, odd.Values.Sum());
        Assert.Equal(0.003m, odd[week]);

        Assert.Empty(ProductionPlanRules.Distribute(10m, [], "кг"));
        Assert.Empty(ProductionPlanRules.Distribute(0m, five, "кг"));
    }

    [Fact]
    public void Quantity_precision_follows_the_unit()
    {
        Assert.True(ProductionPlanRules.ValidQuantity(1.5m, "кг"));
        Assert.True(ProductionPlanRules.ValidQuantity(0.001m, "кг"));
        Assert.False(ProductionPlanRules.ValidQuantity(0.0001m, "кг"));
        Assert.False(ProductionPlanRules.ValidQuantity(1.5m, "шт"));
        Assert.True(ProductionPlanRules.ValidQuantity(12m, "шт"));
        Assert.False(ProductionPlanRules.ValidQuantity(0m, "кг"));
        Assert.True(ProductionPlanRules.ValidQuantity(0m, "кг", allowZero: true));
        Assert.False(ProductionPlanRules.ValidQuantity(-1m, "кг", allowZero: true));
        Assert.False(ProductionPlanRules.ValidQuantity(ProductionRules.MaxQuantity + 1, "кг"));
    }

    [Fact]
    public void Gap_lock_and_labels()
    {
        Assert.Equal(-3m, ProductionPlanRules.Gap(10m, [3m, 4m]));
        Assert.Equal(0m, ProductionPlanRules.Gap(7m, [3m, 4m]));
        Assert.False(ProductionPlanRules.Locked(null));
        Assert.False(ProductionPlanRules.Locked(ProductionOrderStatus.Draft));
        Assert.False(ProductionPlanRules.Locked(ProductionOrderStatus.Cancelled));
        Assert.True(ProductionPlanRules.Locked(ProductionOrderStatus.Released));
        Assert.True(ProductionPlanRules.Locked(ProductionOrderStatus.InProgress));
        Assert.True(ProductionPlanRules.Locked(ProductionOrderStatus.Completed));
        Assert.Equal("14.12 — 20.12.2026", ProductionPlanRules.WeekLabel(new DateOnly(2026, 12, 14)));
        Assert.True(ProductionPlanRules.InWeek(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20)));
        Assert.False(ProductionPlanRules.InWeek(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 21)));
        Assert.Equal("Заменён", ProductionPlanRules.Label(ProductionPlanStatus.Superseded));
    }
}
