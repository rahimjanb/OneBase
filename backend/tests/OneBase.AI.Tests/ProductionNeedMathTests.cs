using OneBase.Application.Production;
using OneBase.Domain.Production;

namespace OneBase.AI.Tests;

/// <summary>
/// Покрытие потребности в сырье: порядок «остаток → на приёмке → в пути → заказано → требуется закупка», день потребности по накопленному
/// расходу, к заявке — только сверх уже заявленного, опоздание поставки и приоритет.
/// </summary>
public class ProductionNeedMathTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private static IReadOnlyList<(DateOnly, decimal)> Days(params decimal[] qty) => qty.Select((q, i) => (Today.AddDays(i), q)).ToList();

    [Fact]
    public void Stock_covers_everything_ready_without_need_date()
    {
        var r = ProductionNeedMath.Evaluate(new NeedInput(Days(10, 10), 25, 0, [], 0), Today);
        Assert.Equal((ProductionNeedStatus.Ready, 0m, 0m, (DateOnly?)null, ProductionNeedPriority.None), (r.Status, r.Shortage, r.Uncovered, r.NeededBy, r.Priority));
    }

    [Fact]
    public void Need_date_is_first_day_cumulative_exceeds_stock()
    {
        Assert.Equal(Today.AddDays(2), ProductionNeedMath.NeededBy(Days(10, 10, 10, 10), 25));
        Assert.Equal(Today, ProductionNeedMath.NeededBy(Days(10), 0));
        Assert.Null(ProductionNeedMath.NeededBy(Days(10, 10), 20));
    }

    [Fact]
    public void Coverage_order_on_site_transit_ordered_purchase()
    {
        // Нужно 100, на складе 40: недостаток 60.
        var arrived = ProductionNeedMath.Evaluate(new NeedInput(Days(50, 50), 40, 60, [], 0), Today);
        Assert.Equal(ProductionNeedStatus.Arrived, arrived.Status);

        var transit = ProductionNeedMath.Evaluate(new NeedInput(Days(50, 50), 40, 20, [new NeedIncoming(40, Today.AddDays(1), true, false)], 0), Today);
        Assert.Equal((ProductionNeedStatus.InTransit, 40m, 0m), (transit.Status, transit.InTransit, transit.Uncovered));

        var ordered = ProductionNeedMath.Evaluate(new NeedInput(Days(50, 50), 40, 0,
            [new NeedIncoming(30, Today.AddDays(1), true, false), new NeedIncoming(30, Today.AddDays(5), false, false)], 0), Today);
        Assert.Equal((ProductionNeedStatus.Ordered, 30m, 30m, Today.AddDays(5)), (ordered.Status, ordered.InTransit, ordered.Ordered, ordered.ExpectedDate));
        // Нужно уже завтра (накоплено 100 > 40 на второй день — нет, на первый: 50 > 40), поставка — через 5 дней: опоздание, высокий приоритет.
        Assert.True(ordered.Late);
        Assert.Equal(ProductionNeedPriority.Critical, ordered.Priority);

        var buy = ProductionNeedMath.Evaluate(new NeedInput(Days(50, 50), 40, 10, [new NeedIncoming(20, null, false, false)], 0), Today);
        Assert.Equal((ProductionNeedStatus.PurchaseRequired, 60m, 30m, 30m), (buy.Status, buy.Shortage, buy.Uncovered, buy.ToRequest));
    }

    [Fact]
    public void Requests_reduce_what_to_request_but_not_status()
    {
        var r = ProductionNeedMath.Evaluate(new NeedInput(Days(100), 0, 0, [], 70), Today);
        Assert.Equal((ProductionNeedStatus.PurchaseRequired, 100m, 30m), (r.Status, r.Uncovered, r.ToRequest));
        var all = ProductionNeedMath.Evaluate(new NeedInput(Days(100), 0, 0, [], 150), Today);
        Assert.Equal(0m, all.ToRequest);
    }

    [Fact]
    public void Priority_by_days_left()
    {
        Assert.Equal(ProductionNeedPriority.Critical, ProductionNeedMath.Priority(ProductionNeedStatus.PurchaseRequired, Today.AddDays(2), false, Today));
        Assert.Equal(ProductionNeedPriority.High, ProductionNeedMath.Priority(ProductionNeedStatus.PurchaseRequired, Today.AddDays(5), false, Today));
        Assert.Equal(ProductionNeedPriority.Normal, ProductionNeedMath.Priority(ProductionNeedStatus.PurchaseRequired, Today.AddDays(6), false, Today));
        Assert.Equal(ProductionNeedPriority.Normal, ProductionNeedMath.Priority(ProductionNeedStatus.Ordered, Today.AddDays(4), false, Today));
        Assert.Equal(ProductionNeedPriority.High, ProductionNeedMath.Priority(ProductionNeedStatus.Ordered, Today.AddDays(4), true, Today));
        Assert.Equal(ProductionNeedPriority.None, ProductionNeedMath.Priority(ProductionNeedStatus.Ready, Today, true, Today));
    }

    [Fact]
    public void Shipped_delivery_counts_first_and_on_time_is_not_late()
    {
        var r = ProductionNeedMath.Evaluate(new NeedInput(Days(0, 0, 0, 0, 60), 0, 0,
            [new NeedIncoming(60, Today.AddDays(3), true, false), new NeedIncoming(60, null, false, false)], 0), Today);
        Assert.Equal((ProductionNeedStatus.InTransit, false, Today.AddDays(3), Today.AddDays(4)), (r.Status, r.Late, r.ExpectedDate, r.NeededBy));
    }
}
