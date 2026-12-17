using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Telegram.Reports;

namespace OneBase.Application.Sales.Visits;

/// <summary>
/// Главное за период: посещено точек (разных, с выполненным визитом) и сколько отметок визитов, из них с продажей (в день визита ТП взял в этой
/// точке заказ — как «визит с заказом» карточки ТП и «День ТП») и без продажи, конверсия посещений в продажу (с продажей ÷ посещено), заказы ТП и
/// из них без визита в тот день, проданный вес и сумма (взятые заказы), АКБ — точки с отгрузкой по правилу «Продаж».
/// </summary>
public sealed record AgentPeriodKpi(
    int Visited,
    int VisitMarks,
    int WithSale,
    int WithoutSale,
    decimal? Conversion,
    int Orders,
    int OrdersWithoutVisit,
    decimal Kg,
    decimal Sum,
    int Akb);

/// <summary>
/// Категория отчёта за период: вес и сумма взятых заказов, доля в весе всех продаж ТП (Kg ÷ весь вес; null — веса нет) и сколько точек её взяли.
/// Other — остаток: товары вне категорий отчёта (импорт, бонус) и заказы без строк — чтобы доли складывались в 100%.
/// </summary>
public sealed record AgentPeriodCategory(string Name, decimal Kg, decimal Sum, decimal? Share, int Markets, bool Other = false);

/// <summary>
/// АКБ ТП за период. Base — клиентская база: точки, за которыми ТП закреплён в Linko (ответственный агент), без «Завода» и пропускаемых
/// филиалов. Active — АКБ по правилу «Продаж» (SalesMath.Akb): точки с отгрузкой за период, чистый вес (продажи по дате приёмки минус возвраты)
/// больше нуля; ActiveInBase / ActiveOutsideBase — из них в базе ТП и вне её; ActiveShare — активных из базы ÷ база. WithSales — точки, где ТП
/// взял заказ за период (по дню ввода, как объём и категории), WithSalesInBase — из них в базе. InTransit — точки вне АКБ, у которых в периоде
/// есть заказ «отдан» (у курьера) идущего месяца: в АКБ войдут после доставки.
/// </summary>
public sealed record AgentPeriodAkb(
    int Base,
    int Active,
    int ActiveInBase,
    int ActiveOutsideBase,
    decimal? ActiveShare,
    int WithSales,
    int WithSalesInBase,
    int InTransit = 0);

/// <summary>
/// «Аналитика за период» в карточке ТП: главное, продажи по категориям (по убыванию веса; остаток «прочее» — последним), категории отчёта без
/// продаж (в порядке «Настроек продаж»), АКБ. SalesThrough — по какой день в АКБ есть отгрузки (отчётный день «Продаж», не позже To);
/// OrdersAsOf / VisitsAsOf — когда заказы и визиты Linko последний раз обновились.
/// </summary>
public sealed record AgentPeriodView(
    long AgentId,
    string Agent,
    DateOnly From,
    DateOnly To,
    AgentPeriodKpi Kpi,
    IReadOnlyList<AgentPeriodCategory> Categories,
    IReadOnlyList<string> NotSold,
    AgentPeriodAkb Akb,
    DateOnly? SalesThrough,
    DateTimeOffset? OrdersAsOf,
    DateTimeOffset? VisitsAsOf);

/// <summary>Расчёт «Аналитики за период» из готовых данных — без базы, для тестов.</summary>
public static class AgentPeriodMath
{
    /// <summary>Название остатка «прочее» — товары вне категорий отчёта и заказы без строк.</summary>
    public const string OtherName = "Другие товары";

    /// <summary>
    /// orders, visits — взятые заказы и визиты ТП за период (ReportDataService.TakenAsync); categories — категории отчёта по порядку настройки;
    /// baseMarkets — клиентская база ТП; activeMarkets — точки АКБ периода (SalesMath.ActiveMarkets строк факта); inTransitMarkets — точки
    /// с заказами «отдан» (у курьера) идущего месяца.
    /// </summary>
    public static (AgentPeriodKpi Kpi, IReadOnlyList<AgentPeriodCategory> Categories, IReadOnlyList<string> NotSold, AgentPeriodAkb Akb) Build(
        IReadOnlyList<FactOrder> orders,
        IReadOnlyList<FactVisit> visits,
        IReadOnlyList<string> categories,
        IReadOnlySet<long> baseMarkets,
        IReadOnlySet<long> activeMarkets,
        IReadOnlySet<long>? inTransitMarkets = null)
    {
        var done = visits.Where(v => v.Done).ToList();
        var visitDays = done.Select(v => (v.MarketId, v.Day)).ToHashSet();
        var visited = done.Select(v => v.MarketId).ToHashSet();
        var orderDays = orders.Where(o => o.MarketId != null).Select(o => (o.MarketId!.Value, o.Date)).ToHashSet();
        // С продажей — в один из дней визита в этой точке ТП взял в ней заказ (визит и заказ — в один день, как «визит с заказом»).
        var withSale = visitDays.Where(orderDays.Contains).Select(x => x.MarketId).ToHashSet();
        var ordersWithoutVisit = orders.Count(o => o.MarketId is not { } m || !visitDays.Contains((m, o.Date)));
        var kg = orders.Sum(o => o.Kg);
        var sum = orders.Sum(o => o.Sum);
        var kpi = new AgentPeriodKpi(
            visited.Count,
            done.Count,
            withSale.Count,
            visited.Count - withSale.Count,
            SalesMath.Ratio(withSale.Count, visited.Count),
            orders.Count,
            ordersWithoutVisit,
            kg,
            sum,
            activeMarkets.Count);

        var rows = orders
            .SelectMany(o => o.Categories.Select(c => (Name: c.Key, o.MarketId, c.Value.Kg, c.Value.Sum)))
            .GroupBy(x => x.Name)
            .Select(g => new AgentPeriodCategory(
                g.Key,
                g.Sum(x => x.Kg),
                g.Sum(x => x.Sum),
                SalesMath.Ratio(g.Sum(x => x.Kg), kg),
                // Точек, взявших категорию: у точки чистый вес категории за период больше нуля.
                g.Where(x => x.MarketId != null).GroupBy(x => x.MarketId).Count(m => m.Sum(x => x.Kg) > 0)))
            .Where(c => c.Kg != 0 || c.Sum != 0)
            .OrderByDescending(c => c.Kg)
            .ThenBy(c => Order(categories, c.Name))
            .ToList();

        var otherKg = kg - rows.Sum(c => c.Kg);
        var otherSum = sum - rows.Sum(c => c.Sum);
        if (otherKg > 0)
        {
            var otherMarkets = orders.Where(o => o.MarketId != null && o.Kg - o.Categories.Values.Sum(c => c.Kg) > 0).Select(o => o.MarketId).Distinct().Count();
            rows.Add(new AgentPeriodCategory(OtherName, otherKg, otherSum, SalesMath.Ratio(otherKg, kg), otherMarkets, Other: true));
        }

        var sold = rows.Where(c => !c.Other && c.Kg > 0).Select(c => c.Name).ToHashSet();
        var notSold = categories.Where(c => !sold.Contains(c)).ToList();

        var withSales = orders.Where(o => o.MarketId != null).Select(o => o.MarketId!.Value).ToHashSet();
        var activeInBase = activeMarkets.Count(baseMarkets.Contains);
        var akb = new AgentPeriodAkb(
            baseMarkets.Count,
            activeMarkets.Count,
            activeInBase,
            activeMarkets.Count - activeInBase,
            SalesMath.Ratio(activeInBase, baseMarkets.Count),
            withSales.Count,
            withSales.Count(baseMarkets.Contains),
            inTransitMarkets?.Count(m => !activeMarkets.Contains(m)) ?? 0);
        return (kpi, rows, notSold, akb);
    }

    /// <summary>Место категории в «Настройках продаж» (при равном весе — по порядку настройки).</summary>
    private static int Order(IReadOnlyList<string> categories, string name)
    {
        for (var i = 0; i < categories.Count; i++)
        {
            if (categories[i] == name)
            {
                return i;
            }
        }

        return int.MaxValue;
    }
}

/// <summary>
/// «Аналитика за период» карточки ТП: сколько точек посетил, сколько из них купили, что и сколько продано по категориям, АКБ и клиентская база —
/// за любой отрезок до <see cref="MaxDays"/> дней. Работа ТП (визиты, заказы, вес, категории) — по тем же правилам, что «День ТП» и автоотчёты
/// Telegram (ReportDataService.TakenAsync: заказ по дню ввода, кроме отменённых, без «Завода»); АКБ — по правилу «Продаж» (строки факта месяцев
/// отрезка: по дате приёмки, с возвратами; SalesMath.ActiveMarkets — на стыке месяцев вес точки складывается). Только чтение; права — у вызывающего.
/// </summary>
public sealed class AgentPeriodService(IAppDbContext db, SalesDataLoader loader, ReportDataService reports, SalesOptions options)
{
    /// <summary>Самый длинный отрезок — квартал: АКБ собирается из отчётов месяцев (до четырёх на квартал не с 1-го числа).</summary>
    public const int MaxDays = 92;

    public async Task<AgentPeriodView?> BuildAsync(long agentId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var user = await db.LinkoUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == agentId, ct);
        var name = user is { } u && !string.IsNullOrWhiteSpace(u.DisplayName) ? u.DisplayName : $"ТП {agentId}";
        var (view, empty) = await CoreAsync(_ => [agentId], agentId, name, from, to, ct);
        return user is null && empty ? null : view;
    }

    /// <summary>
    /// Команда СВР за период: ТП каждого месяца отрезка — отмеченные в окне пользователя (team) или ТП его регионов (SalesAnalytics.TeamAgents:
    /// без ТП другого региона, продавшего в его филиале), без него самого.
    /// Точка, купившая у двух ТП команды, в АКБ и в базе — одна.
    /// </summary>
    public async Task<AgentPeriodView> BuildTeamAsync(IReadOnlyCollection<long>? team, IReadOnlyCollection<Guid> regions, long? self, string name, DateOnly from,
        DateOnly to, CancellationToken ct) =>
        (await CoreAsync(report => report.TeamAgents(team, regions).Where(a => a != self).ToList(), 0, name, from, to, ct)).View;

    /// <summary>Расчёт отрезка для ТП месяца (agentsOf — по отчёту месяца); Empty — ни заказов, ни визитов, ни продаж, ни базы.</summary>
    private async Task<(AgentPeriodView View, bool Empty)> CoreAsync(Func<SalesAnalytics, IReadOnlyCollection<long>> agentsOf, long id, string name, DateOnly from,
        DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            throw new ArgumentException($"Период — от 1 до {MaxDays} дней.");
        }

        // Месяцы отрезка — каждый из своего отчёта «Продаж» (до четырёх на квартал не с 1-го числа), ТП — по составу месяца.
        var analytics = await loader.LoadAsync(to.Year, to.Month, ct);
        var months = new List<(SalesAnalytics Report, DateOnly Month, DateOnly Start, DateOnly End, IReadOnlyCollection<long> Agents)>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
        {
            var report = month.Year == to.Year && month.Month == to.Month ? analytics : await loader.LoadAsync(month.Year, month.Month, ct);
            var monthEnd = month.AddMonths(1).AddDays(-1);
            months.Add((report, month, from > month ? from : month, monthEnd < to ? monthEnd : to, agentsOf(report)));
        }

        var agents = months.SelectMany(m => m.Agents).ToHashSet();
        var taken = await reports.TakenAsync(agents, from, to, analytics, withPromos: false, ct);

        // АКБ — строки факта ТП по месяцам отрезка.
        var lines = new List<SaleLine>();
        var inTransit = new HashSet<long>();
        DateOnly? salesThrough = null;
        foreach (var (report, month, start, end, monthAgents) in months)
        {
            foreach (var agent in monthAgents)
            {
                if (report.HasAgent(agent))
                {
                    lines.AddRange(report.ScopeLines(start, end, agent: agent));
                }

                inTransit.UnionWith(report.AgentInTransitMarkets(agent, start, end));
            }

            var through = report.Period.DataThrough;
            if (through >= month)
            {
                salesThrough = through < end ? through : end;
            }
        }

        var active = SalesMath.ActiveMarkets(lines);
        var skipped = options.NotSecondaryBranchesLower();
        var ids = agents.ToList();
        var baseMarkets = ids.Count == 0
            ? []
            : (await db.LinkoMarkets.AsNoTracking()
                .Where(m => m.ResponsibleAgentId != null && ids.Contains(m.ResponsibleAgentId.Value) && (m.BranchName == null || !skipped.Contains(m.BranchName.ToLower())))
                .Select(m => m.Id)
                .ToListAsync(ct))
            .ToHashSet();
        var empty = taken.Orders.Count == 0 && taken.Visits.Count == 0 && lines.Count == 0 && baseMarkets.Count == 0;

        var (kpi, categories, notSold, akb) = AgentPeriodMath.Build(taken.Orders, taken.Visits, analytics.ReportCategoryNames(), baseMarkets, active, inTransit);
        return (new AgentPeriodView(id, name, from, to, kpi, categories, notSold, akb, salesThrough, taken.OrdersAsOf, taken.VisitsAsOf), empty);
    }
}
