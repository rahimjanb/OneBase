using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Sales.Visits;
using OneBase.Domain.Sales;
using OneBase.Infrastructure.Linko;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>«Маршрут ТП»: GPS заказа из Linko (orders.location) и расстояние до точки — без базы.</summary>
public class AgentRouteGpsTests
{
    [Fact]
    public void Order_location_from_linko_is_read_and_empty_or_zero_point_is_no_gps()
    {
        var order = JsonSerializer.Deserialize<LinkoOrderDto>(
            """{"id":1,"created_date":"2026-12-11T09:32:15.123456","status":"delivered","location":{"lat":41.311081,"lon":69.240562},"tm":"1.5"}""",
            LinkoClient.Json)!;
        Assert.Equal((41.311081, 69.240562), order.Location!.Point!.Value);
        var none = JsonSerializer.Deserialize<LinkoOrderDto>("""{"id":2,"created_date":"2026-12-11T09:00:00","location":null}""", LinkoClient.Json)!;
        Assert.Null(none.Location?.Point);

        Assert.Null(new LinkoLocation(0, 0).Point); // телефон не определил место
        Assert.Null(new LinkoLocation(null, 69.2).Point);
        Assert.Null(new LinkoLocation(95, 10).Point);
        Assert.Equal((41.3, 69.2), new LinkoLocation(41.3, 69.2).Point!.Value);
    }

    [Fact]
    public void Distance_to_market_needs_both_points()
    {
        Assert.InRange(AgentDayService.DistanceToMarket(41.5501, 60.6301, 41.55, 60.63)!.Value, 13, 15);
        Assert.InRange(AgentDayService.DistanceToMarket(41.55, 60.63, 41.60, 60.70)!.Value, 7_900, 8_200);
        Assert.Null(AgentDayService.DistanceToMarket(null, 60.63, 41.55, 60.63));
        Assert.Null(AgentDayService.DistanceToMarket(41.55, 60.63, 0, 0)); // у точки нет координат
        Assert.Null(AgentDayService.DistanceToMarket(41.55, 60.63, null, null));
        Assert.Equal(300, AgentDayService.GpsCheckMeters);
    }
}

/// <summary>
/// «Маршрут ТП» на базе: синхронизация сохраняет GPS заказа и отмечает разовую дозагрузку; день ТП — отметки визитов с повторами, GPS заказов,
/// расстояние до точки и «далеко»; неделя — те же числа по дням; сопоставление — визиты и заказы без сотрудника и точки в справочниках.
/// </summary>
public class AgentRouteDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private const long Agent = 9_410_001, MarketM = 9_410_101, MarketN = 9_410_102, MarketG = 9_410_103, UnknownAgent = 9_410_999, UnknownMarket = 9_410_998,
        ScopedUnknownAgent = 9_410_997;
    private static readonly DateOnly D = new(2025, 3, 3);
    private static readonly long[] VisitIds = Enumerable.Range(0, 7).Select(i => 9_410_401L + i).ToArray();
    private static readonly long[] OrderIds = Enumerable.Range(0, 4).Select(i => 9_410_301L + i).ToArray();

    private static DateTime At(DateOnly day, int hour, int minute = 0, int second = 0) => day.ToDateTime(new TimeOnly(hour, minute, second));

    [PostgresFact]
    public async Task Sync_stores_order_gps_and_marks_the_one_time_backfill()
    {
        await fixture.ResetAsync();
        fixture.Clock.Now = new DateTimeOffset(2026, 12, 4, 6, 0, 0, TimeSpan.Zero);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        try
        {
            object Order(long id, object? location) => new
            {
                id,
                created_date = new DateTime(2026, 12, 3, 10, 0, 0),
                accepted_time = new DateTime(2026, 12, 3, 16, 0, 0),
                status = "delivered",
                market = new { id = 5501, name = "Магазин" },
                branch = new { id = 901, name = "Тест GPS" },
                agent = new { id = 60, name = "Агент" },
                total_price = 300_000,
                total_weight = 10,
                products = new[] { new { id, product = new { id = 100, name = "Кекс 1 кг" }, amount = 10, price = 30_000, total_price = 300_000, total_weight = 10 } },
                tm = 1,
                location,
            };
            fixture.Linko.Orders.Add(Order(DataManagerDb.FakeLinkoIds + 501, new { lat = 41.311081, lon = 69.240562 }));
            fixture.Linko.Orders.Add(Order(DataManagerDb.FakeLinkoIds + 502, new { lat = 0.0, lon = 0.0 }));
            fixture.Linko.Orders.Add(Order(DataManagerDb.FakeLinkoIds + 503, null));

            var report = await scope.ServiceProvider.GetRequiredService<LinkoSyncService>().SyncAsync(LinkoSyncMode.Incremental);
            Assert.True(report.Success, string.Join("; ", report.Entities.Where(e => e.Error is not null).Select(e => $"{e.Entity}: {e.Error}")));

            var gps = await db.LinkoOrders.AsNoTracking().Where(o => o.Id >= DataManagerDb.FakeLinkoIds + 501 && o.Id <= DataManagerDb.FakeLinkoIds + 503)
                .OrderBy(o => o.Id).Select(o => new { o.Lat, o.Lon }).ToListAsync();
            Assert.Equal(new (double?, double?)[] { (41.311081, 69.240562), (null, null), (null, null) }, gps.Select(g => (g.Lat, g.Lon)));

            // Первая загрузка — полная с историей: обе разовые дозагрузки (скидки строк и GPS) отмечены, дальше заказы — по изменениям.
            var states = await db.LinkoSyncStates.AsNoTracking()
                .Where(s => s.Entity == LinkoSyncService.OrderDiscountsState || s.Entity == LinkoSyncService.OrderLocationsState)
                .ToDictionaryAsync(s => s.Entity, s => s.LastSuccessAt);
            Assert.NotNull(states[LinkoSyncService.OrderDiscountsState]);
            Assert.NotNull(states[LinkoSyncService.OrderLocationsState]);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [PostgresFact]
    public async Task Day_week_and_mapping_show_real_marks_order_gps_and_unmatched_records()
    {
        fixture.Clock.Now = new DateTimeOffset(2025, 3, 10, 6, 0, 0, TimeSpan.Zero);
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        await CleanAsync(db);
        try
        {
            db.LinkoUsers.Add(new LinkoUser { Id = Agent, FirstName = "Тест", SecondName = "Маршрут", IsActive = true, JobName = "Агент" });
            db.LinkoMarkets.AddRange(
                new LinkoMarket { Id = MarketM, Name = "Магазин «М»", BranchId = 5, BranchName = "Хоразм", Lat = 41.55, Lon = 60.63 },
                new LinkoMarket { Id = MarketN, Name = "Минимаркет «Н»", BranchId = 5, BranchName = "Хоразм", Lat = 41.60, Lon = 60.70 },
                new LinkoMarket { Id = MarketG, Name = "Киоск «Г»", BranchId = 5, BranchName = "Хоразм" }); // без координат
            var v = 0;
            void Visit(DateOnly day, DateTime date, long market, string status = "done", bool inPlan = true, long user = Agent) =>
                db.LinkoVisits.Add(new LinkoVisit { Id = VisitIds[v++], Date = date, Day = day, Status = status, IsInPlan = inPlan, MarketId = market, UserId = user });
            Visit(D, At(D, 9), MarketM);
            Visit(D, At(D, 15, 30), MarketM); // повторный визит в ту же точку
            Visit(D, D.ToDateTime(TimeOnly.MinValue), MarketN, status: "pending"); // точка маршрута без визита
            Visit(D, At(D, 12), MarketG, inPlan: false);
            Visit(D.AddDays(1), At(D.AddDays(1), 10), MarketN);
            Visit(D.AddDays(2), At(D.AddDays(2), 11), UnknownMarket, inPlan: false); // точки нет в справочнике
            Visit(D, At(D, 10), MarketM, user: UnknownAgent); // сотрудника нет в справочнике

            void Order(int i, DateTime at, long market, decimal sum, double? lat, double? lon, string status = "delivered") =>
                db.LinkoOrders.Add(new LinkoOrder
                {
                    Id = OrderIds[i], CreatedAt = at, CreatedDate = DateOnly.FromDateTime(at), Status = status, MarketId = market, BranchId = 5, BranchName = "Хоразм",
                    AgentId = Agent, TotalPrice = sum, TotalWeight = sum / 30_000, Lat = lat, Lon = lon,
                });
            Order(0, At(D, 9, 1, 30), MarketM, 300_000, 41.5501, 60.6301); // у точки — 14 м
            Order(1, At(D, 14), MarketN, 150_000, 41.55, 60.63); // без визита и в 8 км от точки — «требует проверки»
            Order(2, At(D, 12, 5), MarketG, 60_000, null, null); // без GPS
            Order(3, At(D, 16), MarketM, 90_000, 41.55, 60.63, status: AgentDayService.Cancelled); // отменён — не в счёте
            db.SalesUserScopes.Add(new SalesUserScope { UserId = fixture.ViewerId, Level = SalesScopeLevel.Agent, AgentId = ScopedUnknownAgent });
            await db.SaveChangesAsync();

            // День: отметки визитов по порядку (с повтором), GPS заказов и расстояние до точки, порог «далеко».
            var day = (await sp.GetRequiredService<AgentDayService>().BuildAsync(Agent, D, default))!;
            var m = day.Stops[0];
            Assert.Equal(("done", new TimeOnly(9, 0)), (m.Status, m.At!.Value));
            Assert.Equal([new TimeOnly(9, 0), new TimeOnly(15, 30)], m.Marks!);
            var near = Assert.Single(m.Orders);
            Assert.Equal((new TimeOnly(9, 1, 30), 41.5501, false), (near.At, near.Lat!.Value, near.Far));
            Assert.InRange(near.DistanceM!.Value, 13, 15);
            var missed = day.Stops.Single(s => s.MarketId == MarketN);
            Assert.Equal("missed", missed.Status);
            var far = Assert.Single(missed.Orders);
            Assert.True(far.Far);
            Assert.InRange(far.DistanceM!.Value, 7_900, 8_200);
            var noGps = Assert.Single(day.Stops.Single(s => s.MarketId == MarketG).Orders);
            Assert.Equal(((double?)null, (int?)null, false), (noGps.Lat, noGps.DistanceM, noGps.Far));
            var s = day.Summary;
            Assert.Equal((3, 2, 1, 1), (s.VisitMarks, s.OrdersWithGps, s.OrdersFar, s.Missed));
            Assert.Equal((new TimeOnly(9, 0), new TimeOnly(15, 30), 390), (s.FirstMark!.Value, s.LastMark!.Value, s.SpanMinutes!.Value)); // последняя — повторный визит
            Assert.Equal((3, 1, 1), (s.Orders, s.OrdersWithoutVisit, s.Cancelled));
            Assert.Equal(300, day.GpsCheckMeters);

            // Неделя: те же правила по дням, итог и медианы по дням с отметками.
            var days = sp.GetRequiredService<AgentDaysService>();
            var week = (await days.BuildAsync(Agent, D, D.AddDays(2), default))!;
            Assert.Equal(3, week.Days.Count);
            var r0 = week.Days[0];
            Assert.Equal((s.Planned, s.Done, s.DoneInPlan, s.OffPlan, s.Missed, s.VisitMarks), (r0.Planned, r0.Done, r0.DoneInPlan, r0.OffPlan, r0.Missed, r0.VisitMarks));
            Assert.Equal((s.FirstMark, s.LastMark, s.SpanMinutes), (r0.FirstMark, r0.LastMark, r0.SpanMinutes));
            Assert.Equal((s.Orders, s.OrdersWithoutVisit, s.OrdersWithGps, s.OrdersFar, s.Sum), (r0.Orders, r0.OrdersWithoutVisit, r0.OrdersWithGps, r0.OrdersFar, r0.Sum));
            Assert.Equal((1, 1, 0, 1, (int?)null), (week.Days[1].Planned, week.Days[1].Done, week.Days[1].Missed, week.Days[1].VisitMarks, week.Days[1].SpanMinutes));
            Assert.Equal((0, 1, 1), (week.Days[2].Planned, week.Days[2].Done, week.Days[2].OffPlan));
            var t = week.Total;
            Assert.Equal((3, 3, 3, 4, 1, 5), (t.Days, t.ActiveDays, t.Planned, t.Done, t.Missed, t.VisitMarks));
            Assert.Equal((3, 1, 2, 1, 510_000m), (t.Orders, t.OrdersWithoutVisit, t.OrdersWithGps, t.OrdersFar, t.Sum));
            Assert.Equal((new TimeOnly(10, 0), new TimeOnly(11, 0), 390), (t.MedianFirstMark!.Value, t.MedianLastMark!.Value, t.MedianSpanMinutes!.Value));
            Assert.Null(await days.BuildAsync(9_410_555, D, D, default));
            await Assert.ThrowsAsync<ArgumentException>(() => days.BuildAsync(Agent, D, D.AddDays(-1), default));
            await Assert.ThrowsAsync<ArgumentException>(() => days.BuildAsync(Agent, D, D.AddDays(AgentDaysService.MaxDays), default));

            // Сопоставление: сотрудник и точка без записи в справочнике, точка без координат, пользователь с несуществующим ТП — не теряются.
            var mapping = await sp.GetRequiredService<LinkoMappingService>().CheckAsync(default);
            var agent = mapping.Issues.Single(i => i.Kind == "agent_unknown" && i.LinkoId == UnknownAgent);
            Assert.Equal((1, 0, (DateOnly?)D, (DateOnly?)D), (agent.Visits, agent.Orders, agent.From, agent.To));
            Assert.Equal(1, mapping.Issues.Single(i => i.Kind == "market_unknown" && i.LinkoId == UnknownMarket).Visits);
            Assert.Equal("Киоск «Г»", mapping.Issues.Single(i => i.Kind == "market_no_gps" && i.LinkoId == MarketG).Name);
            Assert.Contains(mapping.Issues, i => i.Kind == "scope_agent_unknown" && i.LinkoId == ScopedUnknownAgent);
            Assert.DoesNotContain(mapping.Issues, i => i.LinkoId is MarketM or MarketN or Agent);
            Assert.True(mapping.Counts["agent_unknown"] >= 1);
        }
        finally
        {
            await CleanAsync(db);
            fixture.Clock.Now = null;
        }
    }

    private async Task CleanAsync(OneBaseDbContext db)
    {
        await db.SalesUserScopes.Where(x => x.UserId == fixture.ViewerId && x.AgentId == ScopedUnknownAgent).ExecuteDeleteAsync();
        await db.LinkoOrders.Where(x => OrderIds.Contains(x.Id)).ExecuteDeleteAsync();
        await db.LinkoVisits.Where(x => VisitIds.Contains(x.Id)).ExecuteDeleteAsync();
        await db.LinkoMarkets.Where(x => x.Id == MarketM || x.Id == MarketN || x.Id == MarketG).ExecuteDeleteAsync();
        await db.LinkoUsers.Where(x => x.Id == Agent).ExecuteDeleteAsync();
    }
}
