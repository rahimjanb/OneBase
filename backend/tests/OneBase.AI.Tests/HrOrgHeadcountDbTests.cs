using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Hr;
using OneBase.Application.Security;
using OneBase.Domain.Hr;
using OneBase.Domain.Sales;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// «Численность по регионам» на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): заполнение СВР миграцией (план 1, факт — есть ли
/// СВР), итоги и нехватка, РМ «Продаж» (по регионам и направлению) и PM оргструктуры, связанный с пользователем, видят и правят только факт своих
/// регионов, HR — план и факт любого региона, журнал аудита и история узла. Каждый тест возвращает расписание и назначения к исходным.
/// </summary>
public class HrOrgHeadcountDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly IReadOnlySet<string> Hr = new HashSet<string> { Permissions.HrRead };
    private static readonly IReadOnlySet<string> Sales = new HashSet<string> { Permissions.SalesRead };
    private static readonly IReadOnlySet<string> Files = new HashSet<string> { Permissions.FilesRead };
    private const long TestVerifixId = 990_001;

    private static HrOrgNodeView Node(HrOrgTree tree, string title) => All(tree.Root).Single(n => n.Title == title);

    private static IEnumerable<HrOrgNodeView> All(IEnumerable<HrOrgNodeView> nodes) => nodes.SelectMany(n => All(n.Children).Prepend(n));

    private static HrOrgNodeInput Input(HrOrgNodeView n) =>
        new(n.ParentId, n.Kind, n.Title, n.Tag, n.PersonName, n.Meta, n.Tone, n.Own.Positions, n.Own.Filled, n.Own.Vacancies, null, n.DepartmentId, n.EmployeeId);

    /// <summary>Выполнить тест и вернуть всё как было: узлы оргструктуры, охваты «Продаж», направление Бухоро, тестового сотрудника HR.</summary>
    private async Task WithOrgAsync(Func<IServiceProvider, OneBaseDbContext, Task> test)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var saved = await HrOrgSnapshot.TakeAsync(db);
        try
        {
            await test(scope.ServiceProvider, db);
        }
        finally
        {
            await db.SalesUserScopes.Where(s => s.UserId == fixture.ViewerId || s.UserId == fixture.DataAdminId).ExecuteDeleteAsync();
            await db.SalesRegions.Where(r => r.Id == fixture.BukharaId).ExecuteUpdateAsync(u => u.SetProperty(r => r.DirectionId, (Guid?)null));
            await db.SalesDirections.Where(d => d.Name == "Тест численности").ExecuteDeleteAsync();
            await HrOrgSnapshot.ClearAsync(db);
            await db.HrEmployees.Where(e => e.VerifixId == TestVerifixId).ExecuteDeleteAsync();
            await saved.AddBackAsync(db);
        }
    }

    [PostgresFact]
    public async Task Migration_backfills_svr_and_hr_sees_every_region_with_totals() => await WithOrgAsync(async (sp, db) =>
    {
        // Заполнение миграцией: факт СВР — один, если СВР указан; план СВР — норматив СВР «Штата и норматива» (Ташкент и Самарканд — 2, Кибрай и
        // Пискент — 0, остальные — 1); у остальных узлов — 0.
        var nodes = await db.HrOrgNodes.AsNoTracking().ToListAsync();
        var regions = nodes.Where(n => n.Kind == HrOrgKinds.Region).ToList();
        Assert.Equal(22, regions.Count);
        Assert.All(regions, r => Assert.Equal(r.PersonName is null ? 0 : 1, r.SvrFilled));
        Assert.All(regions, r => Assert.Equal(r.Title switch { "Ташкент город" or "Самарканд" => 2, "Кибрай" or "Пискент · Бука · Нурафшон" => 0, _ => 1 }, r.SvrPlan));
        Assert.All(nodes.Where(n => n.Kind != HrOrgKinds.Region), n => Assert.Equal((0, 0), (n.SvrPlan, n.SvrFilled)));
        Assert.All(nodes, n => Assert.Null(n.FactUpdatedAt));

        var org = sp.GetRequiredService<HrOrgService>();
        var tree = await org.TreeAsync(await org.ContextAsync(fixture.AdminId, Hr, default), default);
        Assert.Equal(new HrOrgSvr(22, 15), tree.SvrTotals);
        Assert.Equal(new HrOrgSvr(22, 15), Node(tree, "Коммерческий директор").SvrTotal);
        Assert.Equal(new HrOrgSvr(7, 2), Node(tree, "PM 1").SvrTotal);
        Assert.Equal(new HrOrgSvr(2, 1), Node(tree, "Ташкент город").Svr);
        Assert.Equal(new HrOrgSvr(1, 0), Node(tree, "Чирчик").Svr);
        Assert.Equal(new HrOrgSvr(0, 0), Node(tree, "PM 1").Svr);
        // Прежние итоги ставок не изменились.
        Assert.Equal(new HrOrgStaffing(228, 145, 31), tree.Totals);

        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        Assert.True(await headcount.CanSeeAsync(fixture.AdminId, Hr, default));
        var hr = await headcount.ContextAsync(fixture.AdminId, Hr, default);
        var list = await headcount.ListAsync(hr, default);
        Assert.Equal("all", list.Scope);
        Assert.True(list.CanEditPlan);
        Assert.Equal(22, list.Rows.Count);
        Assert.Equal("Ташкент город", list.Rows[0].Title);
        Assert.Equal("Навои", list.Rows[^1].Title);
        Assert.All(list.Rows, r => Assert.True(r.CanEditFact && r.CanEditPlan));
        // План ТП — норматив ТП «Штата и норматива» (136), а не ставки расписания (212).
        Assert.Equal(new HrHeadcountTotals(22, 136, 133, 19, 27, 22, 15, 7, 9, 7, 7), list.Totals);

        var tashkent = list.Rows.Single(r => r.Title == "Ташкент город");
        Assert.Equal(("PM 1", "Аваз", "Мухлиса Мирзахматова"), (tashkent.PmTitle, tashkent.PmPerson, tashkent.SvrName));
        Assert.Equal((16, 14, 2, 4, 2, 1, 1), (tashkent.TpPlan, tashkent.TpFact, tashkent.TpShortage, tashkent.TpVacancies, tashkent.SvrPlan, tashkent.SvrFact, tashkent.SvrShortage));
        var chirchik = list.Rows.Single(r => r.Title == "Чирчик");
        Assert.Equal((5, 0, 1), (chirchik.TpShortage, chirchik.SvrFact, chirchik.SvrShortage));

        // Подсказка Linko не ломает страницу: филиал «Хоразм» сопоставлен с «Хорезмом», ТП считаются, если данные загрузились.
        var khorazm = list.Rows.Single(r => r.Title == "Хорезм");
        if (list.LinkoAvailable)
        {
            Assert.Equal(["Хоразм"], khorazm.LinkoBranches);
            Assert.True(khorazm.LinkoAgents >= 0);
            Assert.Null(list.Rows.Single(r => r.Title == "Чирчик").LinkoAgents);
        }

        // Посторонний — без доступа.
        Assert.False(await headcount.CanSeeAsync(fixture.DataAdminId, Files, default));
        Assert.Null(await headcount.TryContextAsync(fixture.DataAdminId, Files, default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => headcount.ContextAsync(fixture.DataAdminId, Files, default));
        // Право «Продажи» без охвата РМ — тоже без доступа (это не региональный менеджер).
        Assert.False(await headcount.CanSeeAsync(fixture.ViewerId, Sales, default));
    });

    [PostgresFact]
    public async Task Sales_rm_sees_and_edits_only_facts_of_own_regions_and_it_is_audited() => await WithOrgAsync(async (sp, db) =>
    {
        var scopeRow = new SalesUserScope { UserId = fixture.ViewerId, Level = SalesScopeLevel.Rm, RegionIds = [fixture.KhorazmId], UpdatedAt = DateTimeOffset.UtcNow };
        db.SalesUserScopes.Add(scopeRow);
        await db.SaveChangesAsync();

        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        Assert.True(await headcount.CanSeeAsync(fixture.ViewerId, Sales, default));
        var rm = await headcount.ContextAsync(fixture.ViewerId, Sales, default);
        Assert.False(rm.Hr);
        var list = await headcount.ListAsync(rm, default);
        Assert.Equal("rm", list.Scope);
        Assert.False(list.CanEditPlan);
        var khorazm = Assert.Single(list.Rows);
        Assert.Equal(("Хорезм", "PM 4", "Аброр Бекбергенов"), (khorazm.Title, khorazm.PmTitle, khorazm.SvrName));
        Assert.True(khorazm.CanEditFact);
        Assert.False(khorazm.CanEditPlan);
        Assert.Equal(new HrHeadcountTotals(1, 8, 9, 0, 0, 1, 1, 0, 0, 0, 0), list.Totals);

        // Факт ТП и СВР своего региона.
        var saved = await headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(11, 2), default);
        var row = Assert.Single(saved.Rows);
        Assert.Equal((8, 11, 0, 1, 2, 0), (row.TpPlan, row.TpFact, row.TpShortage, row.SvrPlan, row.SvrFact, row.SvrShortage));
        Assert.Equal("Наблюдатель", row.FactUpdatedBy);
        Assert.NotNull(row.FactUpdatedAt);
        Assert.Equal(row.FactUpdatedAt, saved.UpdatedAt);

        // Только один показатель — второй не меняется.
        row = Assert.Single((await headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(null, 1), default)).Rows);
        Assert.Equal((11, 1), (row.TpFact, row.SvrFact));

        var tree = await sp.GetRequiredService<HrOrgService>().TreeAsync(await sp.GetRequiredService<HrOrgService>().ContextAsync(fixture.AdminId, Hr, default), default);
        Assert.Equal(new HrOrgStaffing(44, 34, 2), Node(tree, "PM 4").Total);
        Assert.Equal(new HrOrgSvr(4, 4), Node(tree, "PM 4").SvrTotal);

        // Чужой регион, план, не регион, число вне 0…999 — отказ, ничего не меняется.
        var nodes = await db.HrOrgNodes.AsNoTracking().Where(n => n.Kind == HrOrgKinds.Region || n.Kind == HrOrgKinds.Pm).ToDictionaryAsync(n => n.Title, n => n.Id);
        var logged = await db.AuditLogs.CountAsync(a => a.Action.StartsWith("hr.org."));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => headcount.SaveAsync(rm, nodes["Бухара"], new HrHeadcountInput(1, null), default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(null, null, 20), default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(12, null, null, 2), default));
        Assert.Contains("только для региона",
            (await Assert.ThrowsAsync<FieldValidationException>(() => headcount.SaveAsync(rm, nodes["PM 4"], new HrHeadcountInput(1, null), default))).Message);
        Assert.Contains("от 0 до 999",
            (await Assert.ThrowsAsync<FieldValidationException>(() => headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(1000, null), default))).Message);
        Assert.Contains("от 0 до 999",
            (await Assert.ThrowsAsync<FieldValidationException>(() => headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(null, -1), default))).Message);
        await Assert.ThrowsAsync<FieldValidationException>(() => headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(null, null), default));
        await Assert.ThrowsAsync<FieldNotFoundException>(() => headcount.SaveAsync(rm, Guid.NewGuid(), new HrHeadcountInput(1, null), default));
        Assert.Equal(logged, await db.AuditLogs.CountAsync(a => a.Action.StartsWith("hr.org.")));
        var stored = await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Id == khorazm.NodeId);
        Assert.Equal((12, 11, 0, 1, 1), (stored.Positions, stored.Filled, stored.Vacancies, stored.SvrPlan, stored.SvrFilled));
        Assert.Equal(fixture.ViewerId, stored.FactUpdatedById);

        // Без изменений — без записи в журнал.
        await headcount.SaveAsync(rm, khorazm.NodeId, new HrHeadcountInput(11, 1), default);
        var entries = await db.AuditLogs.AsNoTracking().Where(a => a.EntityId == khorazm.NodeId.ToString()).OrderBy(a => a.Timestamp).ThenBy(a => a.Id).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal((HrOrgHeadcountService.FactAction, fixture.ViewerId.ToString()), (e.Action, e.ActorId)));

        // В истории узла — «fact» с прежними и новыми значениями и именем РМ.
        var org = sp.GetRequiredService<HrOrgService>();
        var history = await org.HistoryAsync(await org.ContextAsync(fixture.AdminId, Hr, default), khorazm.NodeId, default);
        Assert.Equal(2, history.Count);
        Assert.All(history, h => Assert.Equal(("fact", "Наблюдатель"), (h.Action, h.Actor)));
        Assert.Equal([new HrOrgChange("svrFilled", "2", "1")], history[0].Changes);
        Assert.Equal([new HrOrgChange("filled", "9", "11"), new HrOrgChange("svrFilled", "1", "2")], history[1].Changes);

        // РМ направления: регион направления тоже его.
        var direction = new SalesDirection { Name = "Тест численности" };
        db.SalesDirections.Add(direction);
        await db.SaveChangesAsync();
        await db.SalesRegions.Where(r => r.Id == fixture.BukharaId).ExecuteUpdateAsync(u => u.SetProperty(r => r.DirectionId, direction.Id));
        scopeRow.RegionIds = [];
        scopeRow.DirectionIds = [direction.Id];
        await db.SaveChangesAsync();
        Assert.Equal(new[] { nodes["Бухара"] }, (await headcount.RegionsOfAsync(fixture.ViewerId, default)).ToArray());
        var byDirection = await headcount.ListAsync(await headcount.ContextAsync(fixture.ViewerId, Sales, default), default);
        Assert.Equal(["Бухара"], byDirection.Rows.Select(r => r.Title));
    });

    [PostgresFact]
    public async Task Pm_linked_to_user_is_rm_of_regions_under_that_pm() => await WithOrgAsync(async (sp, db) =>
    {
        var employee = new HrEmployee { VerifixId = TestVerifixId, FirstName = "Бунёд", FullName = "Бунёд", Status = "W", UserId = fixture.DataAdminId };
        db.HrEmployees.Add(employee);
        await db.SaveChangesAsync();
        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        Assert.False(await headcount.CanSeeAsync(fixture.DataAdminId, Files, default));

        var pm2 = await db.HrOrgNodes.SingleAsync(n => n.Title == "PM 2");
        pm2.EmployeeId = employee.Id;
        await db.SaveChangesAsync();

        Assert.True(await headcount.CanSeeAsync(fixture.DataAdminId, Files, default));
        var rm = await headcount.ContextAsync(fixture.DataAdminId, Files, default);
        var list = await headcount.ListAsync(rm, default);
        Assert.Equal(["Коканд", "Фергана · Маргилан", "Наманган", "Андижан"], list.Rows.Select(r => r.Title));
        // Без доступа к «Продажам» — без подсказки Linko.
        Assert.False(list.LinkoAvailable);
        Assert.All(list.Rows, r => Assert.Null(r.LinkoAgents));

        var kokand = list.Rows[0];
        var saved = await headcount.SaveAsync(rm, kokand.NodeId, new HrHeadcountInput(12, 0), default);
        // Людей больше плана: нехватки нет, «сверх плана» — дело экрана; нехватка СВР появилась.
        Assert.Equal((7, 12, 0, 1, 0, 1), (saved.Rows[0].TpPlan, saved.Rows[0].TpFact, saved.Rows[0].TpShortage, saved.Rows[0].SvrPlan, saved.Rows[0].SvrFact, saved.Rows[0].SvrShortage));
        saved = await headcount.SaveAsync(rm, list.Rows[2].NodeId, new HrHeadcountInput(5, null), default);
        // Нехватка — сумма нехваток регионов: 3 (Наманган 8 − 5), хотя людей в сумме больше плана (31 при плане 26): лишние ТП Коканда не
        // закрывают Наманган.
        Assert.Equal(new HrHeadcountTotals(4, 26, 31, 3, 1, 4, 3, 1, 2, 1, 1), saved.Totals);

        var khorazm = await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Title == "Хорезм");
        await Assert.ThrowsAsync<FieldForbiddenException>(() => headcount.SaveAsync(rm, khorazm.Id, new HrHeadcountInput(1, null), default));

        // HR после ввода РМ может править узел целиком: факт больше ставок не мешает сохранить другое поле.
        var org = sp.GetRequiredService<HrOrgService>();
        var hrAccess = await org.ContextAsync(fixture.AdminId, Hr, default);
        var node = Node(await org.TreeAsync(hrAccess, default), "Коканд");
        var updated = await org.UpdateAsync(hrAccess, node.Id, Input(node) with { Vacancies = 2 }, default);
        Assert.Equal(new HrOrgStaffing(11, 12, 2), updated.Own);
        // А сделать «занято больше ставок» самому HR нельзя.
        await Assert.ThrowsAsync<FieldValidationException>(() => org.UpdateAsync(hrAccess, node.Id, Input(updated) with { Filled = 13 }, default));
    });

    [PostgresFact]
    public async Task Hr_edits_plans_and_facts_of_any_region_and_node_editor_keeps_svr() => await WithOrgAsync(async (sp, db) =>
    {
        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        var hr = await headcount.ContextAsync(fixture.AdminId, Hr, default);
        var chirchik = (await headcount.ListAsync(hr, default)).Rows.Single(r => r.Title == "Чирчик");

        // План и факт сразу — одна запись «hr.org.updated» с прежними и новыми значениями.
        var saved = await headcount.SaveAsync(hr, chirchik.NodeId, new HrHeadcountInput(3, 1, 10, 2), default);
        var row = saved.Rows.Single(r => r.NodeId == chirchik.NodeId);
        Assert.Equal((10, 3, 7, 2, 1, 1), (row.TpPlan, row.TpFact, row.TpShortage, row.SvrPlan, row.SvrFact, row.SvrShortage));
        Assert.Equal("Администратор", row.FactUpdatedBy);
        Assert.Equal(new HrHeadcountTotals(22, 141, 136, 21, 27, 23, 16, 7, 9, 7, 7), saved.Totals);
        var entry = Assert.Single(await db.AuditLogs.AsNoTracking().Where(a => a.EntityId == chirchik.NodeId.ToString()).ToListAsync());
        Assert.Equal("hr.org.updated", entry.Action);

        var org = sp.GetRequiredService<HrOrgService>();
        var access = await org.ContextAsync(fixture.AdminId, Hr, default);
        var history = Assert.Single(await org.HistoryAsync(access, chirchik.NodeId, default));
        Assert.Equal("updated", history.Action);
        // План ТП — норматив ТП кондитерки «Штата и норматива» (Twizos у Чирчика 0); ставки расписания не меняются.
        Assert.Contains(new HrOrgChange("tpNorm", "5", "10"), history.Changes);
        Assert.DoesNotContain(history.Changes, c => c.Field == "positions");
        Assert.Contains(new HrOrgChange("filled", "0", "3"), history.Changes);
        Assert.Contains(new HrOrgChange("svrPlan", "1", "2"), history.Changes);
        Assert.Contains(new HrOrgChange("svrFilled", "0", "1"), history.Changes);

        // Окно правки узла: без СВР в запросе — СВР не меняется; план СВР — правка с историей, факт без изменений — дата факта прежняя.
        var tree = await org.TreeAsync(access, default);
        var node = Node(tree, "Чирчик");
        var factAt = node.FactUpdatedAt;
        Assert.NotNull(factAt);
        var updated = await org.UpdateAsync(access, node.Id, Input(node) with { Vacancies = 5 }, default);
        Assert.Equal(new HrOrgSvr(2, 1), updated.Svr);
        updated = await org.UpdateAsync(access, node.Id, Input(updated) with { SvrPlan = 3 }, default);
        Assert.Equal(new HrOrgSvr(3, 1), updated.Svr);
        Assert.Equal(factAt, updated.FactUpdatedAt);
        updated = await org.UpdateAsync(access, node.Id, Input(updated) with { SvrFilled = 2, PersonName = "Шерзод Каримов" }, default);
        Assert.Equal(new HrOrgSvr(3, 2), updated.Svr);
        Assert.True(updated.FactUpdatedAt > factAt);
        Assert.Contains(new HrOrgChange("svrPlan", "2", "3"), (await org.HistoryAsync(access, node.Id, default))[1].Changes);

        // СВР — только у региона; числа — от 0 до 999.
        var pm1 = Node(tree, "PM 1");
        Assert.Contains("только у региона",
            (await Assert.ThrowsAsync<FieldValidationException>(() => org.UpdateAsync(access, pm1.Id, Input(pm1) with { SvrPlan = 1 }, default))).Message);
        Assert.Contains("от 0 до 999",
            (await Assert.ThrowsAsync<FieldValidationException>(() => org.UpdateAsync(access, node.Id, Input(updated) with { SvrFilled = 1000 }, default))).Message);
        Assert.Equal(new HrOrgSvr(0, 0), (await org.UpdateAsync(access, pm1.Id, Input(pm1) with { SvrPlan = 0 }, default)).Svr);

        // Новый регион без СВР в запросе — по плану один СВР; работает, если он указан. Новая роль — без СВР.
        var pm2 = Node(tree, "PM 2");
        var empty = await org.CreateAsync(access, new HrOrgNodeInput(pm2.Id, "region", "Учкурган", null, null, null, null, 5, 0, 5, null, null, null), default);
        Assert.Equal(new HrOrgSvr(1, 0), empty.Svr);
        var named = await org.CreateAsync(access, new HrOrgNodeInput(pm2.Id, "region", "Чуст", null, "Азиз", null, null, 3, 1, 0, null, null, null), default);
        Assert.Equal(new HrOrgSvr(1, 1), named.Svr);
        var custom = await org.CreateAsync(access, new HrOrgNodeInput(pm2.Id, "region", "Касансай", null, null, null, null, 2, 0, 0, null, null, null, 2, 0), default);
        Assert.Equal(new HrOrgSvr(2, 0), custom.Svr);
        var role = await org.CreateAsync(access, new HrOrgNodeInput(pm2.Id, "role", "Аналитик", null, null, null, null, 1, 0, 1, null, null, null), default);
        Assert.Equal(new HrOrgSvr(0, 0), role.Svr);
        Assert.Equal(new HrOrgSvr(8, 5), Node(await org.TreeAsync(access, default), "PM 2").SvrTotal);

        // Регион стал ролью — СВР обнулился (прежние значения — в истории).
        var asRole = await org.UpdateAsync(access, custom.Id, Input(custom) with { Kind = "role" }, default);
        Assert.Equal(new HrOrgSvr(0, 0), asRole.Svr);
        Assert.Contains(new HrOrgChange("svrPlan", "2", "0"), (await org.HistoryAsync(access, custom.Id, default))[0].Changes);

        // Итоги считаются одинаково и на сервере.
        Assert.Equal(new HrHeadcountTotals(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), HrOrgHeadcountService.TotalsOf([]));
        Assert.Equal(0, HrOrgHeadcountService.Shortage(3, 5));
        Assert.Equal(2, HrOrgHeadcountService.Shortage(5, 3));
    });
}
