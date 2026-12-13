using Microsoft.EntityFrameworkCore;
using OneBase.Application.DataSources;
using OneBase.Application.Sales.Pnl;

namespace OneBase.Application.Sales.Primary;

public sealed partial class PrimaryService
{
    /// <summary>
    /// «Сверка с Linko» за месяц (по умолчанию — последний месяц таблицы ГП с весом): перемещения Linko «Завод → склад региона» против таблицы ГП
    /// (привязка «Отгрузки дилерам (ГП)», столбцы веса и артикула). Правила — PrimaryReconcileMath. Контрагент таблицы сводится к региону по
    /// дилеру региона и его другим именам («Настройки продаж → Регионы»), как в акте сверки.
    /// </summary>
    public Task<PrimaryReconcileView> ReconcileAsync(int? year, int? month, CancellationToken ct = default) =>
        SalesViewCache.GetAsync(cache, signal, $"sales:primary:reconcile:{year}:{month}", () => BuildReconcileAsync(year, month, ct));

    private async Task<PrimaryReconcileView> BuildReconcileAsync(int? yearArg, int? monthArg, CancellationToken ct)
    {
        var syncedAt = (await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "stock_transfers").Select(s => s.LastSuccessAt).ToListAsync(ct)).FirstOrDefault();
        var field = DataSourceCatalog.DealerShipments;
        var exportTypes = options.ReconcileExportSaleTypes;
        var anySheet = await db.SalesDealerLedger.AsNoTracking().AnyAsync(e => e.Field == field, ct);
        var weighed = await db.SalesDealerLedger.AsNoTracking()
            .Where(e => e.Field == field && e.Kg != null)
            .GroupBy(e => new { e.Date.Year, e.Date.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Last = g.Max(e => e.Date) })
            .ToListAsync(ct);
        var months = weighed.OrderBy(m => m.Year).ThenBy(m => m.Month).Select(m => $"{m.Year:D4}-{m.Month:D2}").ToList();
        var latest = weighed.OrderByDescending(m => m.Last).FirstOrDefault();
        var year = yearArg ?? latest?.Year ?? DateTime.Today.Year;
        var month = monthArg is >= 1 and <= 12 ? monthArg.Value : latest?.Month ?? DateTime.Today.Month;
        var empty = new PrimaryReconcileTotal(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        if (!anySheet || weighed.Count == 0)
        {
            return new PrimaryReconcileView(year, month, anySheet ? PrimaryReconcileStatus.NoWeight : PrimaryReconcileStatus.NoSheet, syncedAt, null, [], empty, [], months);
        }

        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        var stocks = await db.LinkoStocks.AsNoTracking().Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        var stockNames = stocks.ToDictionary(s => s.Id, s => s.Name.Trim());
        var factoryIds = stocks.Where(s => options.IsFactoryStock(s.Name)).Select(s => s.Id).ToHashSet();
        var exportIds = stocks.Where(s => options.IsExportStock(s.Name)).Select(s => s.Id).ToHashSet();

        var accepted = options.ReconcileAcceptedStatuses;
        var inTransit = options.ReconcileInTransitStatuses;
        var statuses = accepted.Concat(inTransit).Distinct().ToList();
        // Месяц — по дате доставки; без неё — выдача, приёмка, создание (PrimaryMath.TransferDate): такие берутся все, месяц отбирает расчёт.
        var lines = await (
                from l in db.LinkoStockTransferLines
                join t in db.LinkoStockTransfers on l.TransferId equals t.Id
                where statuses.Contains(t.Status) && t.FromStockId != null && t.ToStockId != null
                      && (t.DeliveryDate == null || (t.DeliveryDate >= first && t.DeliveryDate <= last))
                select new { t.Status, Line = new PrimaryTransferLine(t.Id, t.FromStockId, t.ToStockId, t.DeliveryDate, t.GivenAt, t.AcceptedAt, t.CreatedAt, l.ProductId, l.Amount, l.TotalWeight, l.TotalPrice) })
            .AsNoTracking()
            .ToListAsync(ct);

        var regions = await db.SalesRegions.AsNoTracking().Select(r => new { r.Name, r.DealerName, r.DealerAliases }).ToListAsync(ct);
        var dealerRegions = regions.Where(r => !options.IsExcludedBranch(r.Name) && !options.IsIgnoredBranch(r.Name)).ToList();
        var dealerRegionNames = dealerRegions.Select(r => r.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string StockName(long id) => stockNames.GetValueOrDefault(id) ?? $"Склад {id}";

        // Контрагент строки первички — сам регион (название), суммы — сумма строки перемещения (WeightOnly: SumFactory = сумма Linko).
        PrimaryTransfers Rows(IEnumerable<string> wanted)
        {
            var set = wanted.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return PrimaryMath.Transfers(lines.Where(l => set.Contains(l.Status)).Select(l => l.Line), factoryIds, exportIds, StockName, options,
                dealerRegionNames.Contains, region => region, PrimaryPricing.WeightOnly);
        }

        var acceptedRows = Rows(accepted).Rows;
        var transitRows = Rows(inTransit).Rows;

        // Дилер региона, его другие имена и само название региона → регион (как в акте сверки: PnlMath.DealerKey).
        var regionOfKey = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var r in dealerRegions)
        {
            var name = r.Name.Trim();
            foreach (var alias in new[] { r.DealerName, name }.Concat(r.DealerAliases ?? []).Where(a => !string.IsNullOrWhiteSpace(a)))
            {
                regionOfKey.TryAdd(PnlMath.DealerKey(alias!), name);
            }
        }

        var sheetRows = await db.SalesDealerLedger.AsNoTracking()
            .Where(e => e.Field == field && e.Date >= first && e.Date <= last)
            .Select(e => new { e.Date, e.Dealer, e.DealerKey, e.Kg, e.Amount, e.ProductCode, e.ProductName, e.SaleType })
            .ToListAsync(ct);
        var sheet = sheetRows
            .Where(e => !PrimaryReconcileMath.IsExport(e.SaleType, exportTypes))
            .Select(e => new PrimaryReconcileSheetLine(e.Date, e.Dealer, e.DealerKey, e.Kg ?? 0, e.Amount, e.ProductCode, e.ProductName, (e.Kg ?? 0) < 0 || e.Amount < 0))
            .ToList();

        var productIds = acceptedRows.Select(r => r.ProductId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        var products = (await db.LinkoProducts.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Code, p.Name }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => new PrimaryReconcileProduct(p.Code, p.Name));

        var (rows, total, notRegions) = PrimaryReconcileMath.Build(year, month, acceptedRows, transitRows, sheet,
            key => regionOfKey.GetValueOrDefault(key), products);
        // Последний день строк таблицы в этом месяце; null — за месяц в таблице строк с весом нет (вся сверка — «нет»).
        var through = weighed.Where(m => m.Year == year && m.Month == month).Select(m => (DateOnly?)m.Last).FirstOrDefault();
        return new PrimaryReconcileView(year, month, PrimaryReconcileStatus.Ready, syncedAt, through, rows, total, notRegions, months);
    }
}
