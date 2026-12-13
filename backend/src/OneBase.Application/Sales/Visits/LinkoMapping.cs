using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;

namespace OneBase.Application.Sales.Visits;

/// <summary>
/// Запись без пары в OneBase. Kind: agent_unknown — визиты или заказы сотрудника, которого нет в справочнике Linko (уволен: API пользователей
/// отдаёт только действующих, а его визиты не перечитывались с тех пор, как агенты заводятся по визиту); market_unknown — точки нет в копии;
/// market_no_gps — у точки с визитами нет координат (на карте маршрута её не поставить); scope_agent_unknown — пользователь OneBase привязан
/// к ТП, которого нет в Linko; visit_incomplete — визит без точки или без сотрудника.
/// </summary>
public sealed record LinkoMappingIssue(string Kind, long? LinkoId, string? Name, int Visits, int Orders, DateOnly? From, DateOnly? To);

/// <summary>Проверка сопоставления: сколько всего записей без пары по видам и первые строки каждого вида.</summary>
public sealed record LinkoMappingReport(DateTimeOffset CheckedAt, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<LinkoMappingIssue> Issues);

/// <summary>
/// Ошибки сопоставления Linko ↔ OneBase (раздел «Интеграции → Linko»): визиты и заказы ссылаются на сотрудника и точку по id Linko; что из них не
/// находится в копии справочников — сюда, а не в чужую запись с похожим именем. Только чтение.
/// </summary>
public sealed class LinkoMappingService(IAppDbContext db, TimeProvider clock)
{
    /// <summary>Строк каждого вида в ответе — остальное только в счётчике.</summary>
    public const int RowsPerKind = 100;

    /// <summary>Координаты точек проверяются по визитам за эти дни: давние точки на карту не попадут.</summary>
    public const int RecentDays = 90;

    public async Task<LinkoMappingReport> CheckAsync(CancellationToken ct)
    {
        var issues = new List<LinkoMappingIssue>();
        var counts = new Dictionary<string, int>();

        // Сотрудник визита или заказа без записи в справочнике.
        var visitAgents = await db.LinkoVisits.AsNoTracking()
            .Where(v => v.UserId != null && !db.LinkoUsers.Any(u => u.Id == v.UserId))
            .GroupBy(v => v.UserId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count(), From = g.Min(v => v.Day), To = g.Max(v => v.Day) }).ToListAsync(ct);
        var orderAgents = await db.LinkoOrders.AsNoTracking()
            .Where(o => o.AgentId != null && !db.LinkoUsers.Any(u => u.Id == o.AgentId))
            .GroupBy(o => o.AgentId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count(), From = g.Min(o => o.CreatedDate), To = g.Max(o => o.CreatedDate) }).ToListAsync(ct);
        var agents = visitAgents.Select(v => v.Id).Union(orderAgents.Select(o => o.Id)).Select(id =>
        {
            var v = visitAgents.FirstOrDefault(x => x.Id == id);
            var o = orderAgents.FirstOrDefault(x => x.Id == id);
            return new LinkoMappingIssue("agent_unknown", id, null, v?.Count ?? 0, o?.Count ?? 0,
                Min(v?.From, o?.From), Max(v?.To, o?.To));
        }).OrderByDescending(i => i.Visits + i.Orders).ToList();
        Add("agent_unknown", agents);

        // Точка визита или заказа без записи в справочнике.
        var visitMarkets = await db.LinkoVisits.AsNoTracking()
            .Where(v => v.MarketId != null && !db.LinkoMarkets.Any(m => m.Id == v.MarketId))
            .GroupBy(v => v.MarketId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count(), From = g.Min(v => v.Day), To = g.Max(v => v.Day) }).ToListAsync(ct);
        var orderMarkets = await db.LinkoOrders.AsNoTracking()
            .Where(o => o.MarketId != null && !db.LinkoMarkets.Any(m => m.Id == o.MarketId))
            .GroupBy(o => o.MarketId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count(), From = g.Min(o => o.CreatedDate), To = g.Max(o => o.CreatedDate) }).ToListAsync(ct);
        var markets = visitMarkets.Select(v => v.Id).Union(orderMarkets.Select(o => o.Id)).Select(id =>
        {
            var v = visitMarkets.FirstOrDefault(x => x.Id == id);
            var o = orderMarkets.FirstOrDefault(x => x.Id == id);
            return new LinkoMappingIssue("market_unknown", id, null, v?.Count ?? 0, o?.Count ?? 0, Min(v?.From, o?.From), Max(v?.To, o?.To));
        }).OrderByDescending(i => i.Visits + i.Orders).ToList();
        Add("market_unknown", markets);

        // Точки с недавними визитами без координат: на карте маршрута их не поставить.
        var since = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5)).DateTime).AddDays(-RecentDays);
        var noGps = await (from m in db.LinkoMarkets.AsNoTracking()
                           where m.Lat == null || m.Lon == null || (m.Lat == 0 && m.Lon == 0)
                           join v in db.LinkoVisits.AsNoTracking().Where(v => v.Day >= since && v.Status == "done") on (long?)m.Id equals v.MarketId
                           group v by new { m.Id, m.Name } into g
                           select new { g.Key.Id, g.Key.Name, Count = g.Count(), From = g.Min(v => v.Day), To = g.Max(v => v.Day) }).ToListAsync(ct);
        Add("market_no_gps", noGps.OrderByDescending(x => x.Count)
            .Select(x => new LinkoMappingIssue("market_no_gps", x.Id, x.Name, x.Count, 0, x.From, x.To)).ToList());

        // Пользователь OneBase с охватом «ТП», которого нет в Linko.
        var scoped = await db.SalesUserScopes.AsNoTracking()
            .Where(s => s.AgentId != null && !db.LinkoUsers.Any(u => u.Id == s.AgentId))
            .Join(db.Users.AsNoTracking(), s => s.UserId, u => u.Id, (s, u) => new { s.AgentId, u.FullName }).ToListAsync(ct);
        Add("scope_agent_unknown", scoped.Select(s => new LinkoMappingIssue("scope_agent_unknown", s.AgentId, s.FullName, 0, 0, null, null)).ToList());

        // Визит без точки или без сотрудника: ни на карту, ни в день ТП.
        var incomplete = await db.LinkoVisits.AsNoTracking().Where(v => v.MarketId == null || v.UserId == null)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), From = g.Min(v => v.Day), To = g.Max(v => v.Day) }).FirstOrDefaultAsync(ct);
        Add("visit_incomplete", incomplete is null ? [] : [new LinkoMappingIssue("visit_incomplete", null, null, incomplete.Count, 0, incomplete.From, incomplete.To)]);

        return new LinkoMappingReport(clock.GetUtcNow(), counts, issues);

        void Add(string kind, IReadOnlyList<LinkoMappingIssue> found)
        {
            counts[kind] = found.Count;
            issues.AddRange(found.Take(RowsPerKind));
        }
    }

    private static DateOnly? Min(DateOnly? a, DateOnly? b) => a is null ? b : b is null ? a : a < b ? a : b;

    private static DateOnly? Max(DateOnly? a, DateOnly? b) => a is null ? b : b is null ? a : a > b ? a : b;
}
