namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// «Возвраты» карточки ТП за месяц: возвраты по его продажам — документы возврата Linko, где он ТП (строки — из его заказов: в копии
/// Linko ТП заказа и ТП возврата совпадают у всех строк). Те же строки, что вычитаются из его факта (MonthData.Returns): статус из
/// Sales:ReturnStatuses, дата возврата в месяце по отчётный день, без «Завода» и пропускаемых филиалов. Отгружено — строки его заказов,
/// вошедшие в факт месяца (до вычета возвратов): отгружено − возвраты = факт ТП. Documents — документов возврата, Orders — заказов, из
/// которых вернули товар, Markets — точек. ShareKg и ShareRevenue — возвраты ÷ отгружено (нет отгрузок — null).
/// </summary>
public sealed record AgentReturns(
    int Documents,
    int Orders,
    int Markets,
    decimal Kg,
    decimal Revenue,
    decimal ShippedKg,
    decimal ShippedRevenue,
    decimal? ShareKg,
    decimal? ShareRevenue,
    IReadOnlyList<AgentReturnDoc> Docs,
    IReadOnlyList<AgentReturnProduct> Products);

/// <summary>Документ возврата: точка, заказы, из которых вернули товар (Date — день ввода заказа; заказа нет в копии Linko — null), товары.</summary>
public sealed record AgentReturnDoc(
    long ReturnId,
    DateOnly Date,
    long? MarketId,
    string MarketName,
    IReadOnlyList<ReturnOrderRef> Orders,
    IReadOnlyList<ReturnDocProduct> Products,
    decimal Kg,
    decimal Revenue);

public sealed record ReturnOrderRef(long OrderId, DateOnly? Date);

public sealed record ReturnDocProduct(long? ProductId, string Name, decimal Kg, decimal Revenue);

/// <summary>Возвращённый товар за месяц: ShippedKg — отгружено этого товара по заказам ТП в месяце, Share — возвращено ÷ отгружено.</summary>
public sealed record AgentReturnProduct(
    long? ProductId,
    string Name,
    string? Code,
    string Category,
    decimal Kg,
    decimal Revenue,
    int Documents,
    decimal ShippedKg,
    decimal? Share);

public sealed partial class SalesAnalytics
{
    /// <summary>Возвраты ТП за месяц (см. AgentReturns); строки его факта — lines (заказы с OrderId, возвраты — без).</summary>
    private AgentReturns AgentReturnsOf(long id, IReadOnlyList<SaleLine> lines)
    {
        var returns = _d.Returns.Where(r => r.AgentId == id).ToList();
        var shipped = lines.Where(l => l.OrderId != null).ToList();
        var shippedKg = shipped.Sum(l => l.Kg);
        var shippedRevenue = shipped.Sum(l => l.Revenue);
        var kg = returns.Sum(r => r.Kg);
        var revenue = returns.Sum(r => r.Revenue);

        var docs = returns.GroupBy(r => r.ReturnId)
            .Select(g =>
            {
                var market = g.Select(r => r.MarketId).FirstOrDefault(m => m != null);
                var orders = g.Where(r => r.OrderId != null).Select(r => r.OrderId!.Value).Distinct().Order()
                    .Select(o => new ReturnOrderRef(o, _d.ReturnOrderDates.TryGetValue(o, out var d) ? d : null))
                    .ToList();
                var products = g.GroupBy(r => r.ProductId)
                    .Select(p => new ReturnDocProduct(p.Key, ReturnProductName(p.Key), p.Sum(r => r.Kg), p.Sum(r => r.Revenue)))
                    .OrderByDescending(p => p.Kg).ThenBy(p => p.Name)
                    .ToList();
                return new AgentReturnDoc(g.Key, g.Max(r => r.Date), market, market is { } m ? MarketName(m) : "Без точки", orders, products,
                    g.Sum(r => r.Kg), g.Sum(r => r.Revenue));
            })
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.ReturnId)
            .ToList();

        var shippedByProduct = shipped.Where(l => l.ProductId != null).GroupBy(l => l.ProductId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Kg));
        var products = returns.GroupBy(r => r.ProductId)
            .Select(g =>
            {
                var info = g.Key is { } pid && _d.Products.TryGetValue(pid, out var p) ? p : null;
                var shippedProduct = g.Key is { } key ? shippedByProduct.GetValueOrDefault(key) : 0;
                var returned = g.Sum(r => r.Kg);
                return new AgentReturnProduct(g.Key, ReturnProductName(g.Key), info?.Code, _cats.NameOf(GroupOf(info?.CategoryId)), returned,
                    g.Sum(r => r.Revenue), g.Select(r => r.ReturnId).Distinct().Count(), shippedProduct, SalesMath.Ratio(returned, shippedProduct));
            })
            .OrderByDescending(p => p.Kg).ThenBy(p => p.Name)
            .ToList();

        return new AgentReturns(
            docs.Count,
            returns.Where(r => r.OrderId != null).Select(r => r.OrderId).Distinct().Count(),
            returns.Where(r => r.MarketId != null).Select(r => r.MarketId).Distinct().Count(),
            kg,
            revenue,
            shippedKg,
            shippedRevenue,
            SalesMath.Ratio(kg, shippedKg),
            SalesMath.Ratio(revenue, shippedRevenue),
            docs,
            products);
    }

    private string ReturnProductName(long? productId) => productId is { } id ? ProductName(id) : "Без товара";
}
