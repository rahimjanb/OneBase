using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;

namespace OneBase.Application.Sales.Visits;

/// <summary>
/// День ТП в сводке недели или месяца — те же правила, что у «Дня ТП» (<see cref="AgentDayService"/>): точки маршрута (план), выполнено (точек
/// с визитом: по маршруту и вне), не посетил (точки маршрута прошедшего дня без визита), отметки визитов (с повторами), первая и последняя отметка
/// и время между ними, заказы (без отменённых), из них без визита, с GPS телефона и оформленные дальше порога от точки, сумма.
/// </summary>
public sealed record AgentDaysRow(
    DateOnly Day,
    int Planned,
    int Done,
    int DoneInPlan,
    int OffPlan,
    int Missed,
    int Ahead,
    int VisitMarks,
    TimeOnly? FirstMark,
    TimeOnly? LastMark,
    int? SpanMinutes,
    int Orders,
    int OrdersWithoutVisit,
    int OrdersWithGps,
    int OrdersFar,
    decimal Sum);

/// <summary>
/// Итог периода: дней в периоде и дней с отметками, суммы счётчиков, медианы первой и последней отметки и окна между ними (по дням с отметками).
/// </summary>
public sealed record AgentDaysTotal(
    int Days,
    int ActiveDays,
    int Planned,
    int Done,
    int Missed,
    int VisitMarks,
    int Orders,
    int OrdersWithoutVisit,
    int OrdersWithGps,
    int OrdersFar,
    decimal Sum,
    TimeOnly? MedianFirstMark,
    TimeOnly? MedianLastMark,
    int? MedianSpanMinutes);

/// <summary>История маршрута ТП за период (неделя, месяц): строка на каждый день периода, итог; порог «далеко от точки».</summary>
public sealed record AgentDaysView(
    long AgentId,
    string Agent,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<AgentDaysRow> Days,
    AgentDaysTotal Total,
    DateTimeOffset? VisitsSyncedAt,
    int GpsCheckMeters = AgentDayService.GpsCheckMeters);

/// <summary>
/// «Маршрут ТП» за неделю или месяц: по дням — сколько точек маршрута, сколько посетил и пропустил, когда первая и последняя отметка в Linko,
/// заказы и где они оформлены. Три запроса на весь период (визиты, заказы, координаты точек), без подсчёта по одному дню. Только чтение копии Linko;
/// права проверяет вызывающий.
/// </summary>
public sealed class AgentDaysService(IAppDbContext db, TimeProvider clock)
{
    /// <summary>Самый длинный период — два месяца: больше на одной странице не читается, а запрос остаётся лёгким.</summary>
    public const int MaxDays = 62;

    public async Task<AgentDaysView?> BuildAsync(long agentId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            throw new ArgumentException($"Период — от 1 до {MaxDays} дней.");
        }

        var user = await db.LinkoUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == agentId, ct);
        var visits = await db.LinkoVisits.AsNoTracking()
            .Where(v => v.UserId == agentId && v.Day >= from && v.Day <= to && v.MarketId != null)
            .Select(v => new { v.Day, Market = v.MarketId!.Value, v.Date, v.Status, v.IsInPlan }).ToListAsync(ct);
        var orders = await db.LinkoOrders.AsNoTracking()
            .Where(o => o.AgentId == agentId && o.CreatedDate >= from && o.CreatedDate <= to && o.MarketId != null && o.Status != AgentDayService.Cancelled)
            .Select(o => new { Day = o.CreatedDate, Market = o.MarketId!.Value, o.TotalPrice, o.Lat, o.Lon }).ToListAsync(ct);
        if (user is null && visits.Count == 0 && orders.Count == 0)
        {
            return null;
        }

        var orderMarkets = orders.Where(o => o.Lat is not null).Select(o => o.Market).Distinct().ToList();
        var coords = await db.LinkoMarkets.AsNoTracking().Where(m => orderMarkets.Contains(m.Id))
            .Select(m => new { m.Id, m.Lat, m.Lon }).ToDictionaryAsync(m => m.Id, ct);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5)).DateTime);
        var visitsByDay = visits.ToLookup(v => v.Day);
        var ordersByDay = orders.ToLookup(o => o.Day);
        var rows = new List<AgentDaysRow>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var dayVisits = visitsByDay[day].ToList();
            var done = dayVisits.Where(v => v.Status == "done").GroupBy(v => v.Market)
                .Select(g => new { Market = g.Key, InPlan = g.Any(v => v.IsInPlan) }).ToList();
            var doneMarkets = done.Select(d => d.Market).ToHashSet();
            var notVisited = dayVisits.Where(v => v.Status != "done" && v.IsInPlan && !doneMarkets.Contains(v.Market)).Select(v => v.Market).Distinct().Count();
            var marks = dayVisits.Where(v => v.Status == "done").Select(v => v.Date).ToList();
            var dayOrders = ordersByDay[day].ToList();
            var far = dayOrders.Count(o =>
                AgentDayService.DistanceToMarket(o.Lat, o.Lon, coords.GetValueOrDefault(o.Market)?.Lat, coords.GetValueOrDefault(o.Market)?.Lon) > AgentDayService.GpsCheckMeters);
            rows.Add(new AgentDaysRow(
                day,
                dayVisits.Where(v => v.IsInPlan).Select(v => v.Market).Distinct().Count(),
                done.Count,
                done.Count(d => d.InPlan),
                done.Count(d => !d.InPlan),
                day < today ? notVisited : 0,
                day < today ? 0 : notVisited,
                marks.Count,
                marks.Count == 0 ? null : TimeOnly.FromDateTime(marks.Min()),
                marks.Count == 0 ? null : TimeOnly.FromDateTime(marks.Max()),
                marks.Count < 2 ? null : (int)Math.Round((marks.Max() - marks.Min()).TotalMinutes),
                dayOrders.Count,
                dayOrders.Count(o => !doneMarkets.Contains(o.Market)),
                dayOrders.Count(o => o.Lat is not null),
                far,
                dayOrders.Sum(o => o.TotalPrice)));
        }

        var active = rows.Where(r => r.FirstMark is not null).ToList();
        static TimeOnly? MedianTime(IEnumerable<TimeOnly> times)
        {
            var list = times.Order().ToList();
            return list.Count == 0 ? null : list[list.Count / 2];
        }

        var spans = active.Select(r => r.SpanMinutes).OfType<int>().Order().ToList();
        var total = new AgentDaysTotal(
            rows.Count,
            active.Count,
            rows.Sum(r => r.Planned),
            rows.Sum(r => r.Done),
            rows.Sum(r => r.Missed),
            rows.Sum(r => r.VisitMarks),
            rows.Sum(r => r.Orders),
            rows.Sum(r => r.OrdersWithoutVisit),
            rows.Sum(r => r.OrdersWithGps),
            rows.Sum(r => r.OrdersFar),
            rows.Sum(r => r.Sum),
            MedianTime(active.Select(r => r.FirstMark!.Value)),
            MedianTime(active.Select(r => r.LastMark!.Value)),
            spans.Count == 0 ? null : spans[spans.Count / 2]);

        var synced = await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "visits").Select(s => s.LastSuccessAt).FirstOrDefaultAsync(ct);
        return new AgentDaysView(agentId, user is { } u && !string.IsNullOrWhiteSpace(u.DisplayName) ? u.DisplayName : $"ТП {agentId}", from, to, rows, total, synced);
    }
}
