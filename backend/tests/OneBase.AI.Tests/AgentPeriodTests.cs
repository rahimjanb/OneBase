using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Api.Auth;
using OneBase.Api.Controllers;
using OneBase.Application.Sales;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.Visits;
using OneBase.Application.Security;
using OneBase.Application.Telegram.Reports;
using OneBase.Domain.Identity;
using OneBase.Domain.Sales;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>«Аналитика за период» карточки ТП — расчёт без базы: пример ТЗ, доли категорий, «прочее», конверсия, АКБ и клиентская база.</summary>
public class AgentPeriodMathTests
{
    private static readonly DateOnly D = new(2026, 12, 15);
    private static readonly string[] Categories = ["Бамбук", "Кекс", "Трубочки", "Печенье"];

    private static FactOrder Order(long id, long market, DateOnly day, params (string Category, decimal Kg)[] lines) =>
        new(id, 1, market, day, new TimeOnly(10, 0), lines.Sum(l => l.Kg) * 30_000, lines.Sum(l => l.Kg),
            lines.Where(l => l.Category != "").GroupBy(l => l.Category).ToDictionary(g => g.Key, g => new CategoryAmount(g.Sum(l => l.Kg) * 30_000, g.Sum(l => l.Kg))), []);

    private static FactVisit Visit(long market, DateOnly day, bool done = true) => new(1, market, day, new TimeOnly(9, 0), true, done);

    [Fact]
    public void Example_from_the_task_20_visited_18_with_sales_10_tons_83_12_5()
    {
        // 20 точек с визитом, в 18 из них ТП взял заказ: 8,3 т Бамбука, 1,2 т Кекса и 0,5 т Трубочек — всего 10 т.
        var visits = Enumerable.Range(1, 20).Select(m => Visit(m, D)).ToList();
        var orders = new List<FactOrder>();
        for (var m = 1; m <= 18; m++)
        {
            orders.Add(Order(m, m, D, ("Бамбук", 8_300m / 18), m <= 12 ? ("Кекс", 100m) : ("Кекс", 0m), m <= 5 ? ("Трубочки", 100m) : ("Трубочки", 0m)));
        }

        var (kpi, categories, notSold, akb) = AgentPeriodMath.Build(orders, visits, Categories, new HashSet<long>(), new HashSet<long>());

        Assert.Equal((20, 20, 18, 2), (kpi.Visited, kpi.VisitMarks, kpi.WithSale, kpi.WithoutSale));
        Assert.Equal(0.9m, kpi.Conversion);
        Assert.Equal(10_000m, Math.Round(kpi.Kg, 6));
        Assert.Equal(["Бамбук", "Кекс", "Трубочки"], categories.Select(c => c.Name));
        Assert.Equal([0.83m, 0.12m, 0.05m], categories.Select(c => Math.Round(c.Share!.Value, 4)));
        Assert.Equal([8_300m, 1_200m, 500m], categories.Select(c => Math.Round(c.Kg, 6)));
        Assert.Equal([18, 12, 5], categories.Select(c => c.Markets));
        Assert.Equal(1m, Math.Round(categories.Sum(c => c.Share!.Value), 10)); // доли складываются в 100%
        Assert.Equal(["Печенье"], notSold);
        Assert.Equal((18, 0), (akb.WithSales, akb.Active));
    }

    [Fact]
    public void Sale_is_counted_on_the_day_of_the_visit_and_orders_without_visit_are_kept_apart()
    {
        var visits = new[]
        {
            Visit(1, D), Visit(1, D.AddDays(1)), // повторный визит в ту же точку — одна посещённая точка, две отметки
            Visit(2, D),
            Visit(3, D),
            Visit(4, D, done: false), // в маршруте, но не посещена
        };
        var orders = new[]
        {
            Order(1, 1, D.AddDays(1), ("Кекс", 40m)), // заказ во второй визит — точка с продажей
            Order(2, 2, D.AddDays(2), ("Кекс", 10m)), // визит был 15-го, заказ 17-го без визита — продажи «с визита» нет
            Order(3, 4, D, ("Бамбук", 50m)), // точка не посещена — заказ без визита
        };

        var (kpi, _, _, akb) = AgentPeriodMath.Build(orders, visits, Categories, new HashSet<long> { 1, 2, 3, 4, 5 }, new HashSet<long> { 1, 4, 9 });

        Assert.Equal((3, 4, 1, 2), (kpi.Visited, kpi.VisitMarks, kpi.WithSale, kpi.WithoutSale));
        Assert.Equal(1m / 3m, kpi.Conversion);
        Assert.Equal((3, 2), (kpi.Orders, kpi.OrdersWithoutVisit));
        // База — 5 точек; АКБ — 3 точки, из них в базе 2 (40%), одна — вне базы; заказы взяты в трёх точках, все в базе.
        Assert.Equal((5, 3, 2, 1, 0.4m), (akb.Base, akb.Active, akb.ActiveInBase, akb.ActiveOutsideBase, akb.ActiveShare));
        Assert.Equal((3, 3), (akb.WithSales, akb.WithSalesInBase));
        Assert.Equal(3, kpi.Akb);
    }

    [Fact]
    public void Goods_outside_report_categories_go_to_other_last_and_empty_period_has_no_shares()
    {
        var orders = new[]
        {
            Order(1, 1, D, ("Кекс", 30m), ("", 10m)), // 10 кг — товар вне категорий отчёта (бонус)
            Order(2, 2, D, ("Печенье", 60m)),
        };
        var (kpi, categories, notSold, _) = AgentPeriodMath.Build(orders, [], Categories, new HashSet<long>(), new HashSet<long>());
        Assert.Equal(100m, kpi.Kg);
        Assert.Equal(["Печенье", "Кекс", AgentPeriodMath.OtherName], categories.Select(c => c.Name));
        Assert.Equal([0.6m, 0.3m, 0.1m], categories.Select(c => c.Share!.Value));
        Assert.True(categories[^1].Other);
        Assert.Equal(1, categories[^1].Markets);
        Assert.Equal(["Бамбук", "Трубочки"], notSold);
        Assert.Equal((0, 0, (decimal?)null), (kpi.Visited, kpi.WithSale, kpi.Conversion)); // визитов нет — конверсии нет, а не 0%

        var (empty, none, all, akb) = AgentPeriodMath.Build([], [], Categories, new HashSet<long> { 1 }, new HashSet<long>());
        Assert.Equal((0m, 0, (decimal?)null), (empty.Kg, empty.Orders, empty.Conversion));
        Assert.Empty(none);
        Assert.Equal(Categories, all);
        Assert.Equal((1, 0, 0m), (akb.Base, akb.Active, akb.ActiveShare!.Value));
    }

    [Fact]
    public void Equal_weight_keeps_settings_order()
    {
        var orders = new[] { Order(1, 1, D, ("Трубочки", 5m), ("Бамбук", 5m)) };
        var (_, categories, _, _) = AgentPeriodMath.Build(orders, [], Categories, new HashSet<long>(), new HashSet<long>());
        Assert.Equal(["Бамбук", "Трубочки"], categories.Select(c => c.Name));
    }

    [Fact]
    public void Points_with_orders_at_the_courier_are_shown_apart_and_not_counted_in_akb()
    {
        // АКБ — точки 1 и 2; «отдан» (у курьера) — в точках 2, 3 и 4: точка 2 уже в АКБ, ещё две войдут после доставки.
        var (kpi, _, _, akb) = AgentPeriodMath.Build([], [], Categories, new HashSet<long> { 1, 2, 3, 4 }, new HashSet<long> { 1, 2 }, new HashSet<long> { 2, 3, 4 });
        Assert.Equal((2, 2, 2), (kpi.Akb, akb.Active, akb.InTransit));
        Assert.Equal(0.5m, akb.ActiveShare);
        Assert.Equal(0, AgentPeriodMath.Build([], [], Categories, new HashSet<long>(), new HashSet<long> { 1 }).Akb.InTransit);
    }
}

/// <summary>
/// «Аналитика за период» на базе (PostgreSQL): взятые заказы (без отменённых и «Завода»), визиты, категории отчёта по строкам, «прочее»,
/// АКБ по правилу «Продаж» (по дате приёмки, с возвратом; на стыке месяцев), клиентская база; охват API — как у карточки ТП; границы периода.
/// </summary>
public class AgentPeriodDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private const long Agent = 9_420_001, Other = 9_420_002, BonusType = 9_420_099, BonusProduct = 9_420_300;
    private const long M1 = 9_420_101, M2 = 9_420_102, M3 = 9_420_103, M4 = 9_420_104, M5 = 9_420_105;
    private static readonly DateOnly D18 = new(2026, 11, 18), D19 = new(2026, 11, 19), D20 = new(2026, 11, 20);

    private static DateTime At(DateOnly day, int hour) => day.ToDateTime(new TimeOnly(hour, 0));

    private static ClaimsPrincipal Principal(Guid user) =>
        new(new ClaimsIdentity([new Claim(OneBaseClaims.UserId, user.ToString()), new Claim(OneBaseClaims.Permission, Permissions.SalesRead)], "test"));

    private async Task<ActionResult<AgentPeriodView>> AsUser(Guid user, long agent, DateOnly? from, DateOnly? to)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var controller = new SalesController(sp.GetRequiredService<SalesDataLoader>(), sp.GetRequiredService<SalesAccess>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Principal(user), RequestServices = sp } },
        };
        return await controller.AgentPeriod(agent, from, to, sp.GetRequiredService<AgentPeriodService>(), new MemoryCache(new MemoryCacheOptions()),
            sp.GetRequiredService<SalesCacheSignal>(), default);
    }

    [PostgresFact]
    public async Task Period_counts_taken_orders_categories_akb_by_sales_rules_and_base_and_follows_sales_scope()
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var s = Guid.NewGuid().ToString("N")[..6];

        db.LinkoUsers.AddRange(new LinkoUser { Id = Agent, FirstName = "Азиз", SecondName = "Период", IsActive = true, JobName = "Агент" },
            new LinkoUser { Id = Other, FirstName = "Бобур", SecondName = "Другой", IsActive = true, JobName = "Агент" });
        db.LinkoProductTypes.Add(new LinkoProductType { Id = BonusType, Name = "Бонус" });
        db.LinkoProducts.Add(new LinkoProduct { Id = BonusProduct, Name = "Бонусный товар", Code = "B1", TypeId = BonusType });
        // База ТП — четыре точки, где он ответственный в Linko; M5 закреплена за другим ТП.
        LinkoMarket Market(long id, long responsible) => new() { Id = id, Name = $"Точка {id % 1000}", BranchId = 5, BranchName = "Хоразм", ResponsibleAgentId = responsible };
        db.LinkoMarkets.AddRange(Market(M1, Agent), Market(M2, Agent), Market(M3, Agent), Market(M4, Agent), Market(M5, Other));

        var visitId = 9_420_400L;
        void Visit(DateOnly day, long market, string status = "done") =>
            db.LinkoVisits.Add(new LinkoVisit { Id = visitId++, Date = At(day, 10), Day = day, Status = status, IsInPlan = true, MarketId = market, UserId = Agent });
        Visit(D18, M1);
        Visit(D18, M2);
        Visit(D18, M3);
        Visit(D19, M1); // повторный визит
        Visit(D19, M4);
        Visit(D19, M5, status: "pending"); // в маршруте, не посещена

        var lineId = 9_420_600L;
        void Order(long id, DateOnly created, DateOnly? accepted, long market, string status, string branch = "Хоразм", long agent = Agent, params (long Product, decimal Kg)[] lines)
        {
            db.LinkoOrders.Add(new LinkoOrder
            {
                Id = id, CreatedAt = At(created, 11), CreatedDate = created, AcceptedAt = accepted is { } a ? At(a, 9) : null, AcceptedDate = accepted,
                Status = status, MarketId = market, BranchId = branch == "Завод" ? 4 : 5, BranchName = branch, AgentId = agent,
                TotalWeight = lines.Sum(l => l.Kg), TotalPrice = lines.Sum(l => l.Kg) * 30_000,
            });
            foreach (var (product, kg) in lines)
            {
                db.LinkoOrderLines.Add(new LinkoOrderLine { Id = lineId++, OrderId = id, ProductId = product, Amount = kg, Price = 30_000, TotalPrice = kg * 30_000, TotalWeight = kg });
            }
        }

        Order(9_420_501, D18, D19, M1, "delivered", lines: [(200, 300m), (100, 100m)]); // Бамбук 300 + Кекс 100
        Order(9_420_502, D18, D19, M2, "delivered", lines: [(100, 200m)]); // Кекс 200 — потом возвращён целиком
        Order(9_420_503, D19, null, M5, "not_delivered", lines: [(200, 100m)]); // взят, ещё не отгружен; без визита, вне базы
        Order(9_420_504, D18, D19, M3, "cancelled", lines: [(100, 50m)]); // отменён — нигде не в счёте
        Order(9_420_505, D19, D20, M4, "delivered", lines: [(BonusProduct, 50m)]); // товар вне категорий отчёта
        Order(9_420_506, D18, D19, M1, "delivered", branch: "Завод", lines: [(200, 1_000m)]); // «Завод» — не вторичка
        Order(9_420_507, new DateOnly(2026, 10, 27), new DateOnly(2026, 10, 28), M3, "delivered", lines: [(100, 40m)]); // октябрь — для стыка месяцев
        db.LinkoOrderReturns.Add(new LinkoOrderReturn
        {
            Id = 9_420_701, CreatedDate = D20, Status = "delivered", MarketId = M2, AgentId = Agent, BranchId = 5, BranchName = "Хоразм", TotalWeight = 200, TotalPrice = 6_000_000,
            Lines = [new LinkoOrderReturnLine { Id = 9_420_702, OrderId = 9_420_502, ProductId = 100, Amount = 200, Price = 30_000, TotalWeight = 200 }],
        });

        // Охват: РМ направления «Хорезм» видит ТП Хоразма, РМ «Бухары» — нет; ТП — только себя.
        var kh = new SalesDirection { Name = $"Хорезм {s}", ManagerName = "РМ 1" };
        var bu = new SalesDirection { Name = $"Бухара {s}", ManagerName = "РМ 2" };
        db.SalesDirections.AddRange(kh, bu);
        (await db.SalesRegions.SingleAsync(r => r.Id == fixture.KhorazmId)).Direction = kh;
        (await db.SalesRegions.SingleAsync(r => r.Id == fixture.BukharaId)).Direction = bu;
        var users = new[] { "p-rm1", "p-rm2", "p-tp", "p-admin" }.Select(l => new User { Login = $"{l}-{s}", FullName = $"{l} {s}" }).ToArray();
        db.Users.AddRange(users);
        await db.SaveChangesAsync();
        sp.GetRequiredService<SalesCacheSignal>().Invalidate();
        var admin = sp.GetRequiredService<SalesScopeAdmin>();
        await admin.SetAsync(users[3].Id, users[0].Id, new SalesScopeInput(SalesScopeLevel.Rm, [kh.Id], null, null), default);
        await admin.SetAsync(users[3].Id, users[1].Id, new SalesScopeInput(SalesScopeLevel.Rm, [bu.Id], null, null), default);
        await admin.SetAsync(users[3].Id, users[2].Id, new SalesScopeInput(SalesScopeLevel.Agent, null, null, Other), default);

        var view = (await AsUser(users[0].Id, Agent, D18, D20)).Value!;
        Assert.Equal(("Азиз Период", D18, D20), (view.Agent, view.From, view.To));
        var k = view.Kpi;
        // Посещено M1–M4 (5 отметок); с продажей — M1, M2 (заказ в день визита) и M4 (бонус 19-го); у M3 заказ отменён.
        Assert.Equal((4, 5, 3, 1, 0.75m), (k.Visited, k.VisitMarks, k.WithSale, k.WithoutSale, k.Conversion));
        // Взято: 400 + 200 + 100 + 50 кг; без отменённого и «Завода»; заказ M5 — без визита.
        Assert.Equal((4, 1, 750m, 22_500_000m), (k.Orders, k.OrdersWithoutVisit, k.Kg, k.Sum));
        Assert.Equal(["Бамбук", "Кекс", AgentPeriodMath.OtherName], view.Categories.Select(c => c.Name));
        Assert.Equal([400m, 300m, 50m], view.Categories.Select(c => c.Kg));
        Assert.Equal([400m / 750m, 300m / 750m, 50m / 750m], view.Categories.Select(c => c.Share!.Value));
        Assert.Equal([2, 2, 1], view.Categories.Select(c => c.Markets));
        Assert.DoesNotContain("Бамбук", view.NotSold);
        Assert.Contains("Трубочки", view.NotSold);
        // АКБ по правилу «Продаж»: M1 и M4 (отгружены); M2 вернула всё — чистый вес 0; M5 ещё не отгружена; «Завод» не вторичка.
        var a = view.Akb;
        Assert.Equal((4, 2, 2, 0, 0.5m), (a.Base, a.Active, a.ActiveInBase, a.ActiveOutsideBase, a.ActiveShare));
        Assert.Equal((4, 3), (a.WithSales, a.WithSalesInBase));
        Assert.Equal(2, k.Akb);
        Assert.Equal(D20, view.SalesThrough);

        // Вчера (один день): только 19-е — визиты M1 и M4, заказы M5 (без визита) и M4; АКБ дня — отгрузки 19-го (M1; M2 вернёт 20-го).
        var day = (await AsUser(users[0].Id, Agent, D19, D19)).Value!;
        Assert.Equal((2, 1, 2, 1, 150m), (day.Kpi.Visited, day.Kpi.WithSale, day.Kpi.Orders, day.Kpi.OrdersWithoutVisit, day.Kpi.Kg));
        Assert.Equal((2, 2), (day.Akb.Active, day.Akb.ActiveInBase)); // 19-го отгружены M1 и M2 (возврат M2 — 20-го)

        // Стык месяцев: с 25.10 — октябрьская отгрузка M3 входит в АКБ и её заказ — во взятые.
        var across = (await AsUser(users[0].Id, Agent, new DateOnly(2026, 10, 25), D20)).Value!;
        Assert.Equal((3, 3), (across.Akb.Active, across.Akb.ActiveInBase));
        Assert.Equal((5, 790m), (across.Kpi.Orders, across.Kpi.Kg));

        // Охват: чужой РМ и другой ТП — 404, как у карточки ТП; ТП видит себя.
        Assert.IsType<NotFoundResult>((await AsUser(users[1].Id, Agent, D18, D20)).Result);
        Assert.IsType<NotFoundResult>((await AsUser(users[2].Id, Agent, D18, D20)).Result);
        await admin.SetAsync(users[3].Id, users[2].Id, new SalesScopeInput(SalesScopeLevel.Agent, null, null, Agent), default);
        Assert.Equal(4, (await AsUser(users[2].Id, Agent, D18, D20)).Value!.Kpi.Visited);

        // Границы: конец позже сегодня, конец раньше начала, больше 92 дней — 400; сервис — исключение.
        var today = OneBase.Application.Field.FieldClock.Today;
        Assert.IsType<BadRequestObjectResult>((await AsUser(users[0].Id, Agent, today, today.AddDays(1))).Result);
        Assert.IsType<BadRequestObjectResult>((await AsUser(users[0].Id, Agent, D20, D18)).Result);
        Assert.IsType<BadRequestObjectResult>((await AsUser(users[0].Id, Agent, D20.AddDays(-AgentPeriodService.MaxDays), D20)).Result);
        await Assert.ThrowsAsync<ArgumentException>(() => sp.GetRequiredService<AgentPeriodService>().BuildAsync(Agent, D20, D18, default));
        Assert.Null(await sp.GetRequiredService<AgentPeriodService>().BuildAsync(9_420_555, D18, D20, default)); // такого ТП нет

        // Идущий месяц: заказ «отдан» (у курьера) сегодня — взят, но в АКБ не входит, пока не доставлен; показывается отдельно.
        Order(9_420_508, today, today, M3, "given", lines: [(100, 30m)]);
        await db.SaveChangesAsync();
        sp.GetRequiredService<SalesCacheSignal>().Invalidate();
        var courier = (await sp.GetRequiredService<AgentPeriodService>().BuildAsync(Agent, today, today, default))!;
        Assert.Equal((1, 30m), (courier.Kpi.Orders, courier.Kpi.Kg));
        Assert.Equal((0, 0, 1), (courier.Kpi.Akb, courier.Akb.Active, courier.Akb.InTransit));
    }
}
