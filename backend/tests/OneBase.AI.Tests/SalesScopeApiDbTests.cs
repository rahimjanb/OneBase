using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Api.Auth;
using OneBase.Api.Controllers;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Sales;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Sales;
using OneBase.Infrastructure.Persistence;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// Изоляция данных «Продаж» в API по охвату пользователя (PostgreSQL, ONEBASE_TEST_POSTGRES). Сентябрь 2026 из общей базы теста: Хоразм —
/// ТП 51 (магазин 1001), Бухоро — ТП 52 (магазин 1002). Направление «Хорезм» у РМ 1, «Бухара» — у РМ 2; СВР — Бухоро; ТП — 51. Чужой регион,
/// направление, ТП и магазин — 404 даже по прямому id; списки — только свои люди; страницы страны — 403; выгрузки — по праву.
/// </summary>
public class SalesScopeApiDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly SalesController.PeriodQuery September = new(2026, 9);

    private sealed record Org(Guid DirKh, Guid DirBu, Guid Rm1, Guid Rm2, Guid Sv, Guid Tp, Guid Director, Guid Admin);

    private Org? _org;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private async Task<Org> OrgAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_org is not null)
            {
                return _org;
            }

            // xUnit создаёт класс заново на каждый тест: свои имена на каждую подготовку; регионы переходят к направлениям этого теста.
            var s = Guid.NewGuid().ToString("N")[..6];
            using var scope = fixture.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var kh = new SalesDirection { Name = $"Хорезм РМ {s}", ManagerName = "РМ 1" };
            var bu = new SalesDirection { Name = $"Бухара РМ {s}", ManagerName = "РМ 2" };
            db.SalesDirections.AddRange(kh, bu);
            (await db.SalesRegions.SingleAsync(r => r.Id == fixture.KhorazmId)).Direction = kh;
            (await db.SalesRegions.SingleAsync(r => r.Id == fixture.BukharaId)).Direction = bu;
            foreach (var (id, name) in new[] { (51L, "Азиз"), (52L, "Бобур") })
            {
                if (!await db.LinkoUsers.AnyAsync(u => u.Id == id))
                {
                    db.LinkoUsers.Add(new LinkoUser { Id = id, FirstName = name, SecondName = "ТП", IsActive = true, JobName = "Агент" });
                }
            }

            var users = new[] { "s-rm1", "s-rm2", "s-sv", "s-tp", "s-director", "s-admin" }.Select(l => new User { Login = $"{l}-{s}", FullName = $"{l} {s}" }).ToArray();
            // ТП 51 закреплён за одним пользователем: прежнее закрепление (подготовка другого теста) снимается.
            await db.SalesUserScopes.Where(x => x.AgentId == 51).ExecuteDeleteAsync();
            db.Users.AddRange(users);
            await db.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<SalesCacheSignal>().Invalidate();
            _org = new Org(kh.Id, bu.Id, users[0].Id, users[1].Id, users[2].Id, users[3].Id, users[4].Id, users[5].Id);

            var admin = scope.ServiceProvider.GetRequiredService<SalesScopeAdmin>();
            await admin.SetAsync(_org.Admin, _org.Rm1, new SalesScopeInput(SalesScopeLevel.Rm, [kh.Id], null, null), default);
            await admin.SetAsync(_org.Admin, _org.Rm2, new SalesScopeInput(SalesScopeLevel.Rm, [bu.Id], null, null), default);
            await admin.SetAsync(_org.Admin, _org.Sv, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], null), default);
            await admin.SetAsync(_org.Admin, _org.Tp, new SalesScopeInput(SalesScopeLevel.Agent, null, null, 51), default);
            return _org;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static ClaimsPrincipal Principal(Guid user, IEnumerable<string>? permissions = null)
    {
        var claims = new List<Claim> { new(OneBaseClaims.UserId, user.ToString()) };
        claims.AddRange((permissions ?? [Permissions.SalesRead]).Select(p => new Claim(OneBaseClaims.Permission, p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    /// <summary>Контроллер от имени пользователя (свой экземпляр на вызов — охват кэшируется в контроллере на запрос).</summary>
    private async Task<T> As<T>(Guid user, Func<SalesController, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var controller = new SalesController(sp.GetRequiredService<SalesDataLoader>(), sp.GetRequiredService<SalesAccess>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Principal(user), RequestServices = sp } },
        };
        return await act(controller);
    }

    private static bool NotFound<T>(ActionResult<T> r) => r.Result is NotFoundResult or NotFoundObjectResult;
    private static T Ok<T>(ActionResult<T> r) => r.Value ?? throw new Xunit.Sdk.XunitException($"ожидался ответ, а не {r.Result?.GetType().Name}");

    [PostgresFact]
    public async Task Rm_sees_only_own_direction_regions_agents_and_stores_even_by_direct_id()
    {
        var org = await OrgAsync();
        Ok(await As(org.Rm1, c => c.Region(fixture.KhorazmId, September, null, null)));
        Assert.True(NotFound(await As(org.Rm1, c => c.Region(fixture.BukharaId, September, null, null))));      // регион РМ 2
        Ok(await As(org.Rm1, c => c.Direction(org.DirKh.ToString(), September, null, null)));
        Assert.True(NotFound(await As(org.Rm1, c => c.Direction(org.DirBu.ToString(), September, null, null))));   // направление РМ 2
        Assert.True(NotFound(await As(org.Rm2, c => c.Region(fixture.KhorazmId, September, null, null))));      // и наоборот

        var agents = await As(org.Rm1, c => c.Agents(September, default));
        Assert.Contains(agents.Agents, a => a.AgentId == 51);
        Assert.DoesNotContain(agents.Agents, a => a.AgentId == 52);
        Assert.All(agents.Agents, a => Assert.Equal(fixture.KhorazmId.ToString(), a.RegionId));
        Assert.DoesNotContain(agents.Regions, r => r.Id == fixture.BukharaId.ToString());
        Ok(await As(org.Rm1, c => c.Agent(51, September, default)));
        Assert.True(NotFound(await As(org.Rm1, c => c.Agent(52, September, default))));                          // ТП РМ 2

        Ok(await As(org.Rm1, c => c.Store(1001, September, null, default)));
        Assert.True(NotFound(await As(org.Rm1, c => c.Store(1002, September, null, default, c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Abstractions.IAppDbContext>()))));                  // магазин Бухоро

        // Ассортимент, категория, товар: своё — да; чужой регион, экспорт «Завода» — 404; без параметров — своё направление.
        var assortment = Ok(await As(org.Rm1, c => c.Assortment(September, null, null, default)));
        Assert.DoesNotContain(assortment.Regions, r => r.Id == fixture.BukharaId.ToString());
        Assert.True(NotFound(await As(org.Rm1, c => c.Assortment(September, null, fixture.BukharaId, default))));
        Assert.True(NotFound(await As(org.Rm1, c => c.Assortment(September, org.DirBu.ToString(), null, default))));
        Assert.True(NotFound(await As(org.Rm1, c => c.Product(100, September, null, fixture.BukharaId, null, false, default))));
        Assert.True(NotFound(await As(org.Rm1, c => c.Product(100, September, null, null, 52, false, default))));
        Assert.True(NotFound(await As(org.Rm1, c => c.Product(100, September, null, null, null, true, default))));
        var product = Ok(await As(org.Rm1, c => c.Product(100, September, null, null, null, false, default)));
        Assert.Equal(900, product.FactKg); // только Хоразм, без 500 кг Бухоро
    }

    [PostgresFact]
    public async Task Supervisor_sees_own_region_team_and_agent_only_himself()
    {
        var org = await OrgAsync();
        Ok(await As(org.Sv, c => c.Region(fixture.BukharaId, September, null, null)));
        Assert.True(NotFound(await As(org.Sv, c => c.Region(fixture.KhorazmId, September, null, null))));
        Assert.True(NotFound(await As(org.Sv, c => c.Direction(org.DirBu.ToString(), September, null, null)))); // направление — уровень РМ
        Ok(await As(org.Sv, c => c.Agent(52, September, default)));
        Assert.True(NotFound(await As(org.Sv, c => c.Agent(51, September, default))));                           // ТП другого СВР
        var team = await As(org.Sv, c => c.Agents(September, default));
        Assert.Equal(new[] { 52L }, team.Agents.Select(a => a.AgentId).ToArray());

        // ТП: только он — карточка, свой магазин (своими продажами); чужой ТП, чужой магазин, регион целиком — 404.
        Ok(await As(org.Tp, c => c.Agent(51, September, default)));
        Assert.True(NotFound(await As(org.Tp, c => c.Agent(52, September, default))));
        Assert.True(NotFound(await As(org.Tp, c => c.Region(fixture.KhorazmId, September, null, null))));
        var store = Ok(await As(org.Tp, c => c.Store(1001, September, 52, default, c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Abstractions.IAppDbContext>())));  // agent=52 в запросе не помогает — только свои продажи
        Assert.Equal(900, store.FactKg);
        Assert.True(NotFound(await As(org.Tp, c => c.Store(1002, September, null, default, c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Abstractions.IAppDbContext>()))));
        var own = await As(org.Tp, c => c.Agents(September, default));
        Assert.Equal(new[] { 51L }, own.Agents.Select(a => a.AgentId).ToArray());
        Assert.True(NotFound(await As(org.Tp, c => c.Assortment(September, null, fixture.KhorazmId, default))));
        Assert.Equal(900, Ok(await As(org.Tp, c => c.Product(100, September, null, null, null, false, default))).FactKg); // по себе
        Assert.True(NotFound(await As(org.Tp, c => c.Product(100, September, null, null, 52, false, default))));
    }

    /// <summary>
    /// «Мои регионы»: СВР с двумя регионами — оба одним экраном (своя страница), ассортимент, категория и товар без выбора — по обоим, по одному —
    /// по выбранному. СВР с одним регионом — его регион; вся организация и ТП — 404.
    /// </summary>
    [PostgresFact]
    public async Task Supervisor_with_several_regions_sees_all_of_them_on_my_regions()
    {
        var org = await OrgAsync();
        Guid sv2;
        using (var scope = fixture.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<OneBaseDbContext>();
            var user = db.Users.Add(new User { Login = $"s-sv2-{Guid.NewGuid():N}"[..20], FullName = "s-sv2" }).Entity;
            await db.SaveChangesAsync();
            sv2 = user.Id;
            var admin = sp.GetRequiredService<SalesScopeAdmin>();
            await admin.SetAsync(org.Admin, sv2, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId, fixture.BukharaId], null), default);
            var access = sp.GetRequiredService<SalesAccess>();
            // Главная любого СВР — «Моя команда»; «Мои регионы» и страница региона остаются ему открыты.
            Assert.Equal("/sales/team", await admin.HomeAsync(await access.ScopeAsync(sv2, default), default));
            Assert.Equal("/sales/team", await admin.HomeAsync(await access.ScopeAsync(org.Sv, default), default));
        }

        var my = Ok(await As(sv2, c => c.MyRegions(September, null, null, "kg", null, default)));
        Assert.Equal(new[] { fixture.KhorazmId, fixture.BukharaId }.Select(x => x.ToString()).Order(), my.Cards.Select(x => x.Id).Order());
        var kh = Ok(await As(sv2, c => c.Region(fixture.KhorazmId, September, null, null)));
        var bu = Ok(await As(sv2, c => c.Region(fixture.BukharaId, September, null, null)));
        Assert.Equal(kh.Kpi.FactKg + bu.Kpi.FactKg, my.Kpi.FactKg);

        var assortment = Ok(await As(sv2, c => c.Assortment(September, null, null, default)));
        Assert.Equal("Мои регионы", assortment.ScopeName);
        Assert.Contains(assortment.Regions, r => r.Id == fixture.KhorazmId.ToString());
        Assert.Contains(assortment.Regions, r => r.Id == fixture.BukharaId.ToString());
        Assert.Equal(1400, Ok(await As(sv2, c => c.Product(100, September, null, null, null, false, default))).FactKg);              // оба региона
        Assert.Equal(900, Ok(await As(sv2, c => c.Product(100, September, null, fixture.KhorazmId, null, false, default))).FactKg); // один выбран
        Assert.True(NotFound(await As(sv2, c => c.Product(100, September, null, null, null, true, default))));                     // экспорт — нет
        Assert.True(NotFound(await As(sv2, c => c.Direction(org.DirKh.ToString(), September, null, null))));                       // направление — уровень РМ

        // Один регион — «Мои регионы» из одного; вся организация и ТП — 404 (у них своя страница).
        Assert.Equal(fixture.BukharaId.ToString(), Assert.Single(Ok(await As(org.Sv, c => c.MyRegions(September, null, null, "kg", null, default))).Cards).Id);
        Assert.Equal(500, Ok(await As(org.Sv, c => c.Product(100, September, null, null, null, false, default))).FactKg);
        Assert.True(NotFound(await As(org.Director, c => c.MyRegions(September, null, null, "kg", null, default))));
        Assert.True(NotFound(await As(org.Tp, c => c.MyRegions(September, null, null, "kg", null, default))));
    }

    /// <summary>
    /// СВР со своей командой (ТП отмечены в окне пользователя): видит только ТП команды и себя, их продажи, точки и «Мою команду»; ТП его
    /// регионов вне команды, регионы целиком, «Мои регионы» и ассортимент без ТП — 404. Без отмеченных ТП «Моя команда» — все ТП его регионов.
    /// </summary>
    [PostgresFact]
    public async Task Supervisor_with_a_team_sees_only_team_agents_their_sales_and_points()
    {
        var org = await OrgAsync();
        Guid sv;
        var self = Random.Shared.NextInt64(9_000_000, 9_999_999);
        using (var scope = fixture.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<OneBaseDbContext>();
            db.LinkoUsers.Add(new LinkoUser { Id = self, FirstName = "Сардор", SecondName = "Супер", IsActive = true, JobName = "Супервайзер" });
            var user = db.Users.Add(new User { Login = $"s-svt-{Guid.NewGuid():N}"[..20], FullName = "s-svt" }).Entity;
            await db.SaveChangesAsync();
            sv = user.Id;
            var admin = sp.GetRequiredService<SalesScopeAdmin>();
            var view = await admin.SetAsync(org.Admin, sv,
                new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId, fixture.BukharaId], self, [52, self]), default);
            Assert.Equal(new[] { 52L }, view.TeamIds);     // сам СВР в команду не входит
            Assert.Equal(self, view.AgentId);
            var access = sp.GetRequiredService<SalesAccess>();
            var mine = await access.ScopeAsync(sv, default);
            Assert.True(mine.HasTeam);
            Assert.True(mine.CanSeeAgent(52, fixture.BukharaId));
            Assert.True(mine.CanSeeAgent(self, null));
            Assert.False(mine.CanSeeAgent(51, fixture.KhorazmId));                                   // ТП его региона, но не команды
            Assert.False(mine.CanSeeRegion(fixture.BukharaId));
            Assert.Equal("/sales/team", await admin.HomeAsync(mine, default));

            // Чужой ТП в команде и чужой Linko-сотрудник «сам» — ошибка проверки; сам СВР не может быть у двух пользователей.
            await Assert.ThrowsAsync<FieldValidationException>(() => admin.SetAsync(org.Admin, sv,
                new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], self, [8_888_888_888]), default));
            var other = db.Users.Add(new User { Login = $"s-svx-{Guid.NewGuid():N}"[..20], FullName = "s-svx" }).Entity;
            await db.SaveChangesAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => admin.SetAsync(org.Admin, other.Id,
                new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], self, null), default));
        }

        Ok(await As(sv, c => c.Agent(52, September, default)));
        Assert.True(NotFound(await As(sv, c => c.Agent(51, September, default))));
        Assert.True(NotFound(await As(sv, c => c.Region(fixture.BukharaId, September, null, null))));
        Assert.True(NotFound(await As(sv, c => c.Region(fixture.KhorazmId, September, null, null))));
        Assert.True(NotFound(await As(sv, c => c.MyRegions(September, null, null, "kg", null, default))));
        Assert.Equal(new[] { 52L }, (await As(sv, c => c.Agents(September, default))).Agents.Select(a => a.AgentId).ToArray());

        var team = Ok(await As(sv, c => c.Team(September, default)));
        Assert.True(team.Chosen);
        Assert.Equal(self, team.SupervisorId);
        Assert.Equal(new[] { 52L }, team.Agents.Select(a => a.AgentId).ToArray());
        Assert.Equal(500, team.Kpi.FactKg);
        Assert.Equal(fixture.BukharaId.ToString(), Assert.Single(team.Regions).Id);

        // «Аналитика за период» команды — только ТП команды (500 кг ТП 52); не СВР — 404.
        Task<ActionResult<OneBase.Application.Sales.Visits.AgentPeriodView>> Period(SalesController c)
        {
            var sp = c.HttpContext.RequestServices;
            return c.TeamPeriod(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), sp.GetRequiredService<OneBase.Application.Sales.Visits.AgentPeriodService>(),
                new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()), sp.GetRequiredService<SalesCacheSignal>(), default);
        }

        Assert.Equal(500, Ok(await As(sv, Period)).Kpi.Kg);
        Assert.True(NotFound(await As(org.Rm1, Period)));

        // Точки: точка ТП команды — да (его продажами), чужая — 404, чужой ТП в запросе — 404.
        IAppDbContext Db(SalesController c) => c.HttpContext.RequestServices.GetRequiredService<IAppDbContext>();
        Assert.Equal(500, Ok(await As(sv, c => c.Store(1002, September, null, default, Db(c)))).FactKg);
        Assert.True(NotFound(await As(sv, c => c.Store(1001, September, null, default, Db(c)))));
        Assert.True(NotFound(await As(sv, c => c.Store(1002, September, 51, default, Db(c)))));

        // Ассортимент и товар: без ТП — 404 (регионы не целиком), по ТП команды — да, по чужому ТП — 404.
        Assert.True(NotFound(await As(sv, c => c.Assortment(September, null, null, default))));
        Assert.Equal(500, Ok(await As(sv, c => c.Product(100, September, null, null, 52, false, default))).FactKg);
        Assert.True(NotFound(await As(sv, c => c.Product(100, September, null, null, 51, false, default))));
        Assert.True(NotFound(await As(sv, c => c.Product(100, September, null, fixture.KhorazmId, null, false, default))));

        // СВР без отмеченных ТП — «Моя команда» из всех ТП его регионов; не СВР — 404.
        var regional = Ok(await As(org.Sv, c => c.Team(September, default)));
        Assert.False(regional.Chosen);
        Assert.Equal(new[] { 52L }, regional.Agents.Select(a => a.AgentId).ToArray());
        Assert.Equal(500, regional.Kpi.FactKg);
        Assert.True(NotFound(await As(org.Rm1, c => c.Team(September, default))));
        Assert.True(NotFound(await As(org.Tp, c => c.Team(September, default))));

        // Снятие команды возвращает охват по регионам сразу.
        using (var scope = fixture.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<SalesScopeAdmin>().SetAsync(org.Admin, sv,
                new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId, fixture.BukharaId], self, []), default);
        }

        Ok(await As(sv, c => c.Agent(51, September, default)));
        Ok(await As(sv, c => c.Region(fixture.KhorazmId, September, null, null)));
    }

    /// <summary>
    /// Блок продаж Analytik (дашборд, отчёты, прогнозы, база симулятора) у СВР с командой — по ТП команды и по нему самому: у команды нет одного
    /// AgentId, и фильтр «ТП = −1» давал «Выручка 0 сум» при данных за весь период.
    /// </summary>
    [PostgresFact]
    public async Task Analytik_sales_block_of_a_supervisor_team_counts_the_team()
    {
        var org = await OrgAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var user = db.Users.Add(new User { Login = $"s-sva-{Guid.NewGuid():N}"[..20], FullName = "s-sva" }).Entity;
        await db.SaveChangesAsync();
        await sp.GetRequiredService<SalesScopeAdmin>().SetAsync(org.Admin, user.Id,
            new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId, fixture.BukharaId], null, [52]), default);

        var resolved = await sp.GetRequiredService<OneBase.Application.Analytik.Query.AnalytikAccess>().ResolveAsync(user.Id, default);
        Assert.Equal(new[] { 52L }, resolved.Sales.TeamIds);
        var p = resolved with { Permissions = new HashSet<string> { Permissions.SalesRead } };
        var sales = sp.GetRequiredService<OneBase.AI.Analytik.SalesAnalytik>();
        var period = OneBase.Application.Analytik.Business.AnalytikPeriod.Of("custom", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), new DateOnly(2026, 12, 17));
        var block = await sales.BlockAsync(period, p, default);
        decimal? Kpi(string code) => block!.Kpis.Single(k => k.Code == code).Value;
        Assert.Equal(500m, Kpi("sales.kg"));                  // ТП 52 (Бухоро), без 900 кг ТП 51 его же регионов
        Assert.Equal(500m * 30_000, Kpi("sales.revenue"));
        Assert.Equal(1m, Kpi("sales.akb"));
        Assert.Equal(500m, (await sales.DailyAsync("kg", period.From, period.To, p, default)).Sum(x => x.Value));
    }

    /// <summary>
    /// PUT /api/users/{id}/sales-scope без команды (teamIds = null) — как /api/users: команда и сам СВР в Linko прежние; agentId без команды меняет
    /// только его самого; [] — снимает команду. Смена уровня (СВР → РМ) команду по-прежнему снимает.
    /// </summary>
    [PostgresFact]
    public async Task Supervisor_scope_without_team_keeps_the_team_and_self()
    {
        var org = await OrgAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var self = Random.Shared.NextInt64(7_000_000, 7_999_999);
        var other = self + 1_000_000;
        db.LinkoUsers.AddRange(new LinkoUser { Id = self, FirstName = "Сардор", SecondName = "Св", IsActive = true, JobName = "Супервайзер" },
            new LinkoUser { Id = other, FirstName = "Олим", SecondName = "Св", IsActive = true, JobName = "Супервайзер" });
        var user = db.Users.Add(new User { Login = $"s-svk-{Guid.NewGuid():N}"[..20], FullName = "s-svk" }).Entity;
        await db.SaveChangesAsync();
        var admin = sp.GetRequiredService<SalesScopeAdmin>();
        var controller = new SalesAccessController(sp.GetRequiredService<SalesAccess>(), admin)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Principal(org.Admin, [Permissions.UsersManage]), RequestServices = sp } },
        };

        await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], self, [52]), default);
        var kept = await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId, fixture.BukharaId], null), default);
        Assert.Equal(self, kept.AgentId);
        Assert.Equal(new[] { 52L }, kept.TeamIds);
        Assert.Equal(2, kept.RegionIds.Count);
        Assert.True((await sp.GetRequiredService<SalesAccess>().ScopeAsync(user.Id, default)).HasTeam);

        var selfOnly = await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], other), default);
        Assert.Equal(other, selfOnly.AgentId);
        Assert.Equal(new[] { 52L }, selfOnly.TeamIds);

        var cleared = await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], null, []), default);
        Assert.Equal(((long?)null, 0), (cleared.AgentId, cleared.TeamIds!.Count));

        // СВР → РМ → СВР без команды: команда не возвращается.
        await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], self, [52]), default);
        await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Rm, null, [fixture.BukharaId], null), default);
        var again = await controller.Put(user.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], null), default);
        Assert.Equal(((long?)null, 0), (again.AgentId, again.TeamIds!.Count));
    }

    [PostgresFact]
    public async Task Lists_and_totals_contain_only_people_of_the_scope_and_the_organization_keeps_everything()
    {
        var org = await OrgAsync();
        var problems = await As(org.Rm1, c => c.Problems(September, null, null, true, default));
        Assert.All(problems.Agents, a => Assert.Equal(fixture.KhorazmId.ToString(), a.RegionId));
        Assert.Null(problems.Fact); // факт республики — только всей организации
        var plans = await As(org.Rm1, c => c.Plans(September, default));
        Assert.All(plans.Agents, a => Assert.NotEqual(fixture.BukharaId.ToString(), a.RegionId));
        var kpi = await As(org.Rm1, c => c.Kpi(September, new OnlySales(), default));
        Assert.All(kpi.Regions, r => Assert.NotEqual(fixture.BukharaId.ToString(), r.Id));
        Assert.DoesNotContain(kpi.RegionOptions, r => r.Id == fixture.BukharaId.ToString());

        // Директор без назначения — вся организация: оба региона, оба ТП, факт республики.
        var all = await As(org.Director, c => c.Agents(September, default));
        Assert.Contains(all.Agents, a => a.AgentId == 51);
        Assert.Contains(all.Agents, a => a.AgentId == 52);
        Ok(await As(org.Director, c => c.Region(fixture.BukharaId, September, null, null)));
        Assert.NotNull((await As(org.Director, c => c.Problems(September, null, null, true, default))).Fact);
        Assert.Equal(1400, Ok(await As(org.Director, c => c.Product(100, September, null, null, null, false, default))).FactKg);
    }

    [PostgresFact]
    public async Task Transfer_moves_access_immediately()
    {
        var org = await OrgAsync();
        using (var scope = fixture.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<SalesScopeAdmin>();
            var transferred = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>().Users.Add(new User { Login = $"s-moved-{Guid.NewGuid():N}"[..20], FullName = "s-moved" }).Entity;
            await scope.ServiceProvider.GetRequiredService<OneBaseDbContext>().SaveChangesAsync();
            await admin.SetAsync(org.Admin, transferred.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.KhorazmId], null), default);
            Ok(await As(transferred.Id, c => c.Region(fixture.KhorazmId, September, null, null)));
            await admin.SetAsync(org.Admin, transferred.Id, new SalesScopeInput(SalesScopeLevel.Supervisor, null, [fixture.BukharaId], null), default);
            Assert.True(NotFound(await As(transferred.Id, c => c.Region(fixture.KhorazmId, September, null, null)))); // прежняя команда закрыта сразу
            Ok(await As(transferred.Id, c => c.Region(fixture.BukharaId, September, null, null)));
        }
    }

    /// <summary>
    /// РМ открыты «Рек. остаток» с автозаказом, аутсток, акции, ДМП и «Система» — только по его регионам, как сборка РМ «Полевого контроля»
    /// (05.12.2026): в ответе нет ни id, ни названия чужого региона; СВР и ТП — 403; вся организация видит всё. Деньги в KPI — РМ (свои ТП).
    /// </summary>
    [PostgresFact]
    public async Task Rm_opens_stock_outstock_promo_dmp_and_system_only_for_own_regions()
    {
        var org = await OrgAsync();
        var bukhara = fixture.BukharaId.ToString();
        void NoBukhara<T>(T value)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(value);
            Assert.DoesNotContain(bukhara, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Бухоро", json);
        }

        static bool Forbidden<T>(ActionResult<T> r) => r.Result is ObjectResult { StatusCode: StatusCodes.Status403Forbidden };

        // «Рек. остаток»: охват «страна» и чужой регион у РМ — его регионы; списки регионов — только свои.
        foreach (var scope in new[] { null, $"region:{bukhara}", $"rm:{org.DirBu}", "plant", "export" })
        {
            var stock = Ok(await As(org.Rm1, c => c.Stock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.StockService>(),
                null, scope, null, null, null, null, null, default)));
            NoBukhara(stock);
            Assert.All(stock.ScopeRegions, r => Assert.Equal(fixture.KhorazmId.ToString(), r.Id));
            Assert.Empty(stock.Excluded);
            Assert.Empty(stock.OtherStocks);
        }

        var full = Ok(await As(org.Director, c => c.Stock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.StockService>(),
            null, null, null, null, null, null, null, default)));
        var mine = Ok(await As(org.Rm1, c => c.Stock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.StockService>(),
            null, null, null, null, null, null, null, default)));
        Assert.Equal(("Вся страна", "Мои регионы"), (full.ScopeName, mine.ScopeName));
        Assert.True(full.Regions.Count >= mine.Regions.Count);

        // Аутсток: чужой регион и календарь чужого региона — не отдаются.
        var outs = Ok(await As(org.Rm1, c => c.Outstock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.OutstockService>(),
            2026, 9, bukhara, "all", null, bukhara, default)));
        NoBukhara(outs);
        Assert.Null(outs.RegionId);
        Assert.Null(outs.CalendarRegionId);

        // «Система»: маршрут и качество — его регионы, итог «Мои регионы», денег нет.
        var system = Ok(await As(org.Rm1, c => c.SystemHealth(September, c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Health.SystemService>(),
            c.HttpContext.RequestServices.GetRequiredService<OneBase.AI.Security.IUserPermissions>(), default)));
        NoBukhara(system);
        Assert.Equal(("Мои регионы", true), (system.Quality.Total.Name, system.MoneyHidden));

        // Акции и ДМП: данных в базе может не быть (404) — если есть, то без Бухоро.
        var promo = await As(org.Rm1, c => c.Promo(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Promo.PromoService>(), null, null, null, default));
        if (promo.Value is { } p)
        {
            NoBukhara(p);
        }

        var dmp = await As(org.Rm1, c => c.Dmp(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Dmp.DmpService>(), null, default));
        if (dmp.Value is { } d)
        {
            NoBukhara(d);
        }

        // СВР и ТП — по-прежнему 403.
        foreach (var limited in new[] { org.Sv, org.Tp })
        {
            Assert.True(Forbidden(await As(limited, c => c.Stock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.StockService>(),
                null, null, null, null, null, null, null, default))));
            Assert.True(Forbidden(await As(limited, c => c.Outstock(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Stock.OutstockService>(),
                null, null, null, null, null, null, default))));
            Assert.True(Forbidden(await As(limited, c => c.Dmp(c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Dmp.DmpService>(), null, default))));
        }

        // KPI: оклады и премии — РМ (его ТП), вся организация без права «Финансы» — нет.
        var permissions = (SalesController c) => c.HttpContext.RequestServices.GetRequiredService<OneBase.AI.Security.IUserPermissions>();
        Assert.True((await As(org.Rm1, c => c.Kpi(September, permissions(c), default))).Money);
        Assert.False((await As(org.Director, c => c.Kpi(September, permissions(c), default))).Money);
    }

    [PostgresFact]
    public async Task Plan_execution_is_open_to_rm_for_own_regions_and_closed_to_supervisor_and_agent()
    {
        var org = await OrgAsync();
        var db = (SalesController c) => c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Abstractions.IAppDbContext>();

        // РМ — только регионы своего направления (Хорезм), в сумах — так же; итог — по его регионам.
        foreach (var metric in new[] { "kg", "sum" })
        {
            var mine = Ok(await As(org.Rm1, c => c.PlanExecution(September, db(c), metric, default)));
            Assert.Equal(metric, mine.Metric);
            Assert.All(mine.Regions, r => Assert.Equal(fixture.KhorazmId.ToString(), r.Id));
            Assert.DoesNotContain(fixture.BukharaId.ToString(), System.Text.Json.JsonSerializer.Serialize(mine), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(mine.Regions.Sum(r => r.Row.Fact), mine.Total.Fact);
        }

        // Вся организация — все регионы с данными, включая регионы РМ. Итог — как «Республика», а не сумма строк: в кг план и «факт в плане»
        // (без плана — весь факт), в сумах — плитка «Выручка / план».
        var all = Ok(await As(org.Director, c => c.PlanExecution(September, db(c), "kg", default)));
        Assert.Contains(all.Regions, r => r.Id == fixture.KhorazmId.ToString());
        var republic = (await As(org.Director, c => c.Republic(September, null, null))).Kpi;
        Assert.Equal((republic.PlanKg, republic.PlanKg is null ? republic.FactKg : republic.PlanFactKg!.Value), (all.Total.Plan, all.Total.Fact));
        var allSum = Ok(await As(org.Director, c => c.PlanExecution(September, db(c), "sum", default)));
        Assert.Equal((republic.RevenuePlan?.Plan, republic.RevenuePlan?.Fact ?? republic.Revenue), (allSum.Total.Plan, allSum.Total.Fact));

        // СВР и ТП — 403, как остальные разделы РМ.
        foreach (var limited in new[] { org.Sv, org.Tp })
        {
            var denied = await As(limited, c => c.PlanExecution(September, db(c), "kg", default));
            Assert.True(denied.Result is ObjectResult { StatusCode: StatusCodes.Status403Forbidden });
        }
    }

    private Task<ActionResult<OneBase.Application.Sales.Metrics.RmsView>> RmsAs(Guid user) => As(user, c => c.Rms(September,
        c.HttpContext.RequestServices.GetRequiredService<IAppDbContext>(),
        c.HttpContext.RequestServices.GetRequiredService<OneBase.Application.Sales.Rms.RmsPeopleService>(), default));

    [PostgresFact]
    public async Task All_rms_shows_rm_only_himself_and_closes_to_supervisor_and_agent()
    {
        var org = await OrgAsync();

        // РМ — только он сам (РМ 2 — другие регионы) и только его регионы (Хорезм), без чужих регионов в ответе.
        var mine = Ok(await RmsAs(org.Rm1));
        var rm = Assert.Single(mine.Managers);
        Assert.Equal(org.Rm1.ToString(), rm.Id);
        Assert.All(rm.Regions, r => Assert.Equal(fixture.KhorazmId.ToString(), r.Row.Id));
        Assert.All(rm.Agents, a => Assert.Equal(fixture.KhorazmId.ToString(), a.RegionId));
        Assert.DoesNotContain(fixture.BukharaId.ToString(), System.Text.Json.JsonSerializer.Serialize(mine), StringComparison.OrdinalIgnoreCase);

        // Вся организация — все РМ, среди них и РМ 1.
        var all = Ok(await RmsAs(org.Director));
        Assert.Contains(all.Managers, m => m.Id == rm.Id);
        Assert.True(all.Managers.Count >= mine.Managers.Count);

        // СВР и ТП — 403, как остальные разделы РМ.
        foreach (var limited in new[] { org.Sv, org.Tp })
        {
            var denied = await RmsAs(limited);
            Assert.True(denied.Result is ObjectResult { StatusCode: StatusCodes.Status403Forbidden });
        }
    }

    /// <summary>
    /// РМ на «Все РМ» — пользователи OneBase с ролью «РМ», регионы — из их профиля (регионы направлений и выбранные регионы); поменяли
    /// регионы в окне пользователя или отключили пользователя — следующий запрос уже по-новому (кэш аналитики месяца тот же).
    /// </summary>
    [PostgresFact]
    public async Task All_rms_are_users_with_rm_role_and_regions_from_their_profile()
    {
        var org = await OrgAsync();
        var all = Ok(await RmsAs(org.Director));
        var rm1 = Assert.Single(all.Managers, m => m.Id == org.Rm1.ToString());
        Assert.StartsWith("s-rm1 ", rm1.Name); // ФИО пользователя, а не название направления
        Assert.Equal([fixture.KhorazmId], rm1.RegionIds);
        Assert.Equal([fixture.BukharaId], Assert.Single(all.Managers, m => m.Id == org.Rm2.ToString()).RegionIds);
        Assert.DoesNotContain(all.Managers, m => m.Id == org.Sv.ToString() || m.Id == org.Tp.ToString() || m.Id == org.Director.ToString());

        using (var scope = fixture.Services.CreateScope())
        {
            // РМ 1 в окне пользователя — регион Бухоро вместо направления; РМ 2 отключён.
            await scope.ServiceProvider.GetRequiredService<SalesScopeAdmin>()
                .SetAsync(org.Admin, org.Rm1, new SalesScopeInput(SalesScopeLevel.Rm, null, [fixture.BukharaId], null), default);
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await db.Users.Where(u => u.Id == org.Rm2).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false));
        }

        var after = Ok(await RmsAs(org.Director));
        Assert.Equal([fixture.BukharaId], Assert.Single(after.Managers, m => m.Id == org.Rm1.ToString()).RegionIds);
        Assert.DoesNotContain(after.Managers, m => m.Id == org.Rm2.ToString());

        // Сам РМ 1 теперь видит себя по Бухоро.
        var mine = Assert.Single(Ok(await RmsAs(org.Rm1)).Managers);
        Assert.Equal([fixture.BukharaId], mine.RegionIds);
    }

    [PostgresFact]
    public async Task Country_pages_are_forbidden_to_a_limited_scope_by_the_filter()
    {
        var org = await OrgAsync();
        async Task<IActionResult?> Run(Guid user)
        {
            using var scope = fixture.Services.CreateScope();
            var http = new DefaultHttpContext { User = Principal(user), RequestServices = scope.ServiceProvider };
            var context = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), null!);
            var called = false;
            await new SalesOrganizationOnlyAttribute().OnActionExecutionAsync(context, () =>
            {
                called = true;
                return Task.FromResult(new ActionExecutedContext(context, [], null!));
            });
            return called ? null : context.Result;
        }

        foreach (var limited in new[] { org.Rm1, org.Sv, org.Tp })
        {
            var result = Assert.IsType<ObjectResult>(await Run(limited));
            Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
        }

        Assert.Null(await Run(org.Director)); // вся организация — действие выполняется
    }

    /// <summary>
    /// AI (консультант, AI-сотрудники, Telegram-агент от имени пользователя, оповещения, «Мой день», кэш ответов) считает по всей стране —
    /// от имени РМ / СВР / ТП он данных продаж и финансов не получает; у всей организации права прежние.
    /// </summary>
    [PostgresFact]
    public async Task Ai_acting_for_a_limited_scope_gets_no_sales_or_finance_data()
    {
        var org = await OrgAsync();
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var role = new Role { Name = $"Продажи-AI {Guid.NewGuid():N}"[..24] };
        foreach (var code in new[] { Permissions.SalesRead, Permissions.FinanceRead, Permissions.AgentsRun, Permissions.SalesExport })
        {
            role.Permissions.Add(new RolePermission { Code = code });
        }

        db.Roles.Add(role);
        foreach (var user in await db.Users.Include(u => u.Roles).Where(u => u.Id == org.Rm1 || u.Id == org.Tp || u.Id == org.Director).ToListAsync())
        {
            user.Roles.Add(new UserRole { Role = role });
        }

        await db.SaveChangesAsync();
        async Task<IReadOnlySet<string>> AiRights(Guid user)
        {
            using var s = fixture.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<OneBase.AI.Security.IUserPermissions>().GetAsync(user);
        }

        foreach (var limited in new[] { org.Rm1, org.Tp })
        {
            var rights = await AiRights(limited);
            Assert.DoesNotContain(Permissions.SalesRead, rights);
            Assert.DoesNotContain(Permissions.FinanceRead, rights);
            Assert.DoesNotContain(Permissions.SalesExport, rights);
            Assert.Contains(Permissions.AgentsRun, rights); // консультант остаётся — без данных продаж
        }

        var director = await AiRights(org.Director);
        Assert.Contains(Permissions.SalesRead, director);
        Assert.Contains(Permissions.FinanceRead, director);
    }

    /// <summary>
    /// Ни одно действие «Продаж» не остаётся без решения об охвате: либо «только вся организация», либо проверяет охват само, либо без данных.
    /// Выгрузки Excel — только с правом «Выгрузки Excel» и только всей организации.
    /// </summary>
    [Fact]
    public void Every_sales_action_declares_its_scope_and_exports_need_the_export_right()
    {
        var controllers = new[] { typeof(SalesController), typeof(SalesSetupController), typeof(SalesPnlController), typeof(SalesSyncController) };
        var undecided = new List<string>();
        foreach (var type in controllers)
        {
            var classOrgOnly = type.GetCustomAttribute<SalesOrganizationOnlyAttribute>() is not null;
            foreach (var action in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                         .Where(m => m.GetCustomAttributes().Any(a => a is Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute)))
            {
                var decided = classOrgOnly || action.GetCustomAttribute<SalesOrganizationOnlyAttribute>() is not null
                    || action.GetCustomAttribute<SalesScopedAttribute>() is not null || action.GetCustomAttribute<SalesNoDataAttribute>() is not null;
                if (!decided)
                {
                    undecided.Add($"{type.Name}.{action.Name}");
                }

                var route = action.GetCustomAttributes().OfType<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().First().Template ?? "";
                if (route.Contains("xlsx") || route.Contains("/act/"))
                {
                    Assert.Contains(action.GetCustomAttributes<HasPermissionAttribute>(), a => a.Policy == PermissionPolicyProvider.Prefix + Permissions.SalesExport);
                    Assert.NotNull(action.GetCustomAttribute<SalesOrganizationOnlyAttribute>());
                }
            }
        }

        Assert.Empty(undecided);
    }

    /// <summary>Права пользователя для «KPI»: только «Продажи», без «Финансов» (деньги скрыты).</summary>
    private sealed class OnlySales : OneBase.AI.Security.IUserPermissions
    {
        public Task<IReadOnlySet<string>> GetAsync(Guid userId, CancellationToken ct) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { Permissions.SalesRead });
    }
}
