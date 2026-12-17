using OneBase.Application.Sales;
using OneBase.Application.Sales.Metrics;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Возвраты» карточки ТП (17.12.2026): возвраты по его продажам — те же строки возвратов, что вычитаются из его факта (SecondarySales.Build →
/// MonthData.Returns), с документом, точкой, заказом, из которого вернули товар, и товарами. Отгружено − возвраты = факт ТП.
/// </summary>
public partial class SalesAnalyticsTests
{
    private static readonly SalesOptions ReturnOptions = new(); // возвраты — delivered; «Завод» исключён, «К К Мерч» пропускается

    private static RawOrderLine SoldLine(long order, long agent, long market, long product, decimal kg, string accepted = "2026-09-03") =>
        new(order, "delivered", new DateOnly(2026, 9, 1), null, DateOnly.Parse(accepted), 101, "Север", agent, market, product, 1, kg, kg * 1000);

    private static RawReturnLine ReturnedLine(long doc, long agent, long market, long product, decimal kg, long? order, string created = "2026-09-05",
        string status = "delivered", string branch = "Север") =>
        new(doc, status, DateOnly.Parse(created), 101, branch, agent, market, product, 1, kg, kg * 1000, order);

    /// <summary>ТП 1: заказы 1 (точка 10, товар 500, 100 кг) и 2 (точка 11, товар 501, 40 кг); возвраты 70 и 71 — его, остальные — нет.</summary>
    private static (SalesAnalytics Analytics, SecondarySalesResult Built) ReturnsCase()
    {
        RawOrderLine[] orders = [SoldLine(1, 1, 10, 500, 100), SoldLine(2, 1, 11, 501, 40), SoldLine(5, 2, 12, 500, 50)];
        RawReturnLine[] returns =
        [
            ReturnedLine(70, 1, 10, 500, 10, order: 1),
            ReturnedLine(70, 1, 10, 500, 2, order: 1), // вторая строка того же товара в том же документе
            ReturnedLine(71, 1, 11, 501, 4, order: 2, created: "2026-09-08"),
            ReturnedLine(71, 1, 11, 500, 3, order: 3, created: "2026-09-08"), // заказа 3 нет в копии Linko — дата заказа неизвестна
            ReturnedLine(72, 1, 10, 500, 5, order: 1, status: "not_delivered"), // не принят — не возврат
            ReturnedLine(73, 1, 10, 500, 6, order: 1, branch: "Завод"), // экспорт и опт — не вторичка
            ReturnedLine(74, 1, 10, 500, 7, order: 1, branch: "К К Мерч"), // пропускаемый филиал
            ReturnedLine(75, 1, 10, 500, 8, order: 1, created: "2026-09-12"), // позже отчётного дня
            ReturnedLine(76, 2, 12, 500, 9, order: 5), // чужой ТП
        ];
        var built = SecondarySales.Build(orders, returns, [], Sep1, new DateOnly(2026, 9, 10), ReturnOptions);
        var products = new Dictionary<long, ProductInfo>
        {
            [500] = new(500, "Печенье 1 кг", "A500", 1),
            [501] = new(501, "Вафли 0,5 кг", "A501", 1),
        };
        var data = Data(current: built.Lines, returns: built.Returns, products: products,
            returnOrderDates: new Dictionary<long, DateOnly> { [1] = new(2026, 8, 30), [2] = new(2026, 9, 3) });
        return (new SalesAnalytics(data), built);
    }

    [Fact]
    public void Agent_returns_are_the_returns_subtracted_from_his_fact()
    {
        var (analytics, built) = ReturnsCase();
        var agent = analytics.Agent(1);
        var r = agent.Returns!;

        // Только принятые возвраты ТП 1 в месяце по отчётный день: 12 + 4 + 3 = 19 кг; отгружено 140 → факт 121.
        Assert.Equal((2, 3, 2), (r.Documents, r.Orders, r.Markets));
        Assert.Equal((19m, 19_000m), (r.Kg, r.Revenue));
        Assert.Equal((140m, 140_000m), (r.ShippedKg, r.ShippedRevenue));
        Assert.Equal(121m, agent.FactKg);
        Assert.Equal(r.ShippedKg - r.Kg, agent.FactKg);
        Assert.Equal(r.ShippedRevenue - r.Revenue, agent.Revenue);
        Assert.Equal(19m / 140m, r.ShareKg);
        Assert.Equal(19m / 140m, r.ShareRevenue);

        // Блок — ровно минус в факте: строки возвратов SecondarySales с этим ТП.
        Assert.Equal(-built.Lines.Where(l => l.AgentId == 1 && l.OrderId == null).Sum(l => l.Kg), r.Kg);
    }

    [Fact]
    public void Return_documents_show_the_point_the_orders_and_the_products_newest_first()
    {
        var r = ReturnsCase().Analytics.Agent(1).Returns!;

        Assert.Equal([71L, 70L], r.Docs.Select(d => d.ReturnId));
        var newest = r.Docs[0];
        Assert.Equal((new DateOnly(2026, 9, 8), 11L, 7m, 7_000m), (newest.Date, newest.MarketId!.Value, newest.Kg, newest.Revenue));
        Assert.Equal([new ReturnOrderRef(2, new DateOnly(2026, 9, 3)), new ReturnOrderRef(3, null)], newest.Orders);
        Assert.Equal([("Вафли 0,5 кг", 4m), ("Печенье 1 кг", 3m)], newest.Products.Select(p => (p.Name, p.Kg)));

        var oldest = r.Docs[1];
        Assert.Equal([new ReturnOrderRef(1, new DateOnly(2026, 8, 30))], oldest.Orders);
        Assert.Equal([(500L, 12m)], oldest.Products.Select(p => (p.ProductId!.Value, p.Kg))); // две строки товара — одной позицией
    }

    [Fact]
    public void Returned_products_add_up_per_product_with_the_share_of_what_was_shipped()
    {
        var products = ReturnsCase().Analytics.Agent(1).Returns!.Products;

        Assert.Equal(2, products.Count);
        var cookies = products[0];
        Assert.Equal((500L, "Печенье 1 кг", "A500", "Печенье"), (cookies.ProductId!.Value, cookies.Name, cookies.Code, cookies.Category));
        Assert.Equal((15m, 2, 100m, 0.15m), (cookies.Kg, cookies.Documents, cookies.ShippedKg, cookies.Share));
        var wafers = products[1];
        Assert.Equal((501L, 4m, 1, 40m, 0.1m), (wafers.ProductId!.Value, wafers.Kg, wafers.Documents, wafers.ShippedKg, wafers.Share));
    }

    [Fact]
    public void Agent_without_returns_gets_zeros_and_without_shipments_no_share()
    {
        var (analytics, _) = ReturnsCase();

        // ТП 2: отгрузил 50 кг, вернули 9 кг (документ 76 — его, у ТП 1 его нет).
        var second = analytics.Agent(2).Returns!;
        Assert.Equal((1, 9m, 50m), (second.Documents, second.Kg, second.ShippedKg));
        Assert.Equal(9m / 50m, second.ShareKg);

        // ТП 3 в этом месяце ничего не отгрузил и не вернул: нули, доли нет.
        var third = analytics.Agent(3).Returns!;
        Assert.Equal((0, 0, 0, 0m, 0m), (third.Documents, third.Orders, third.Markets, third.Kg, third.ShippedKg));
        Assert.Null(third.ShareKg);
        Assert.Empty(third.Docs);
        Assert.Empty(third.Products);
    }
}
