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
/// HR → «Оргструктура» → «Штат и норматив» на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): начальные данные миграции
/// (штатка 212 ставок, нормативы и история из «Полевого контроля»), ставки, снятые по нормативу, норматив меняет только HR (история, аудит,
/// «План ТП» «Численности»), «+ ставка» у HR и РМ своего участка, агенты по факту из Linko. Каждый тест возвращает всё к исходному.
/// </summary>
public class HrStaffingDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly IReadOnlySet<string> Hr = new HashSet<string> { Permissions.HrRead };
    private static readonly IReadOnlySet<string> Sales = new HashSet<string> { Permissions.SalesRead };
    private const string Tashkent = "Ташкент город";
    private const string Yangiyul = "Янгиюль · Зангиота · Назарбек · Килес";
    private const long LinkoIds = 880_000_000;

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
            fixture.Clock.Now = null;
            await db.SalesUserScopes.Where(s => s.UserId == fixture.ViewerId).ExecuteDeleteAsync();
            await db.LinkoOrders.Where(o => o.Id >= LinkoIds && o.Id < LinkoIds + 1000).ExecuteDeleteAsync();
            await db.LinkoUsers.Where(u => u.Id >= LinkoIds && u.Id < LinkoIds + 1000 || u.Id == 338 || u.Id == 249 || u.Id == 252).ExecuteDeleteAsync();
            await HrOrgSnapshot.ClearAsync(db);
            await saved.AddBackAsync(db);
        }
    }

    private async Task<HrHeadcountAccess> RmOfKhorazmAsync(IServiceProvider sp, OneBaseDbContext db)
    {
        db.SalesUserScopes.Add(new SalesUserScope { UserId = fixture.ViewerId, Level = SalesScopeLevel.Rm, RegionIds = [fixture.KhorazmId], UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return await sp.GetRequiredService<HrStaffingService>().ContextAsync(fixture.ViewerId, Sales, default);
    }

    [PostgresFact]
    public async Task Migration_seeds_the_field_control_staff_norms_and_history() => await WithOrgAsync(async (sp, db) =>
    {
        // Штатка: 212 ставок на 22 участках, статусы как в артефакте; 9 ставок открыты через «+ ставку».
        var slots = await db.HrOrgSlots.AsNoTracking().ToListAsync();
        Assert.Equal(212, slots.Count);
        Assert.Equal(22, slots.Select(s => s.RegionId).Distinct().Count());
        Assert.Equal(
            new Dictionary<string, int> { ["active"] = 133, ["frozen"] = 7, ["vacancy_new"] = 66, ["vacancy_replace"] = 6 },
            slots.GroupBy(s => s.Status).ToDictionary(g => g.Key, g => g.Count()));
        Assert.Equal(9, slots.Count(s => s.IsNew));
        var almazar = slots.Single(s => s.Code == "NEW-MWD4LZIL0");
        Assert.Equal((HrSlotRoles.TpCandy, "Алмазар", 3_500_000L), (almazar.Role, almazar.Note, almazar.Salary!.Value));
        var k01 = slots.Single(s => s.Code == "U01-K01");
        Assert.Equal(("ТП16 Дилрабо Мирзо Улугбек2", 549L), (k01.PersonName, k01.LinkoUserId!.Value));
        Assert.Equal(27, await db.HrOrgNormChanges.CountAsync());

        var nodes = await db.HrOrgNodes.AsNoTracking().Where(n => n.Kind == HrOrgKinds.Region).ToDictionaryAsync(n => n.Title);
        Assert.Equal(("Александр Шахар", 16, 0, 2), (nodes[Tashkent].Dealer, nodes[Tashkent].TpNorm, nodes[Tashkent].TwizosNorm, nodes[Tashkent].SvrPlan));
        Assert.Equal(136, nodes.Values.Sum(n => n.TpNorm));
        Assert.All(nodes.Values, n => Assert.Equal(0, n.TwizosNorm));

        var staffing = sp.GetRequiredService<HrStaffingService>();
        var hr = await staffing.ContextAsync(fixture.AdminId, Hr, default);
        var list = await staffing.ListAsync(hr, default);
        Assert.Equal(("all", true, true), (list.Scope, list.CanEditNorm, list.CanOpenSlots));
        Assert.Equal(22, list.Rows.Count);
        Assert.Equal((Tashkent, "Навои"), (list.Rows[0].Title, list.Rows[^1].Title));
        Assert.Equal(list.LinkoTo.AddDays(-29), list.LinkoFrom);

        var t = list.Totals;
        Assert.Equal(new HrStaffingRoleStat(22, 21, 15, 6, 0, 1, 2, 0), t.Svr);
        Assert.Equal(new HrStaffingRoleStat(136, 139, 118, 21, 0, 0, 1, 3), t.TpCandy);
        Assert.Equal(new HrStaffingRoleStat(0, 0, 0, 0, 0, 0, 42, 0), t.TpTwizos);
        Assert.Equal((22, 158, 160, 133, 27, 0, 1, 118), (t.Regions, t.Norm, t.Slots, t.Busy, t.Vacancies, t.Replacing, t.Gap, t.TpBusy));

        // Ташкент: норматив СВР 2 при 4 живых ставках — сняты две «новые»; ТП 16 при 17 — снята новая «Алмазар»; Twizos 0 — сняты все 6.
        var tashkent = list.Rows[0];
        Assert.Equal(("PM 1", "Аваз", "Александр Шахар"), (tashkent.PmTitle, tashkent.PmPerson, tashkent.Dealer));
        Assert.Equal(new HrStaffingRoleStat(2, 2, 0, 2, 0, 0, 2, 0), tashkent.Svr);
        Assert.Equal(new HrStaffingRoleStat(16, 16, 14, 2, 0, 0, 1, 0), tashkent.TpCandy);
        Assert.Equal(new HrStaffingRoleStat(0, 0, 0, 0, 0, 0, 6, 0), tashkent.TpTwizos);
        Assert.Equal((18, 18, 14, 4, 0, 14), (tashkent.Norm, tashkent.Slots, tashkent.Busy, tashkent.Vacancies, tashkent.Gap, tashkent.TpBusy));
        var regions = nodes.Values.ToDictionary(n => n.Id);
        var cut = HrStaffingService.CutSlots(slots, regions);
        Assert.Equal(["NEW-MWD4LZIL0", "NEW-MWFX7S350", "NEW-MWXNKRSQ0"],
            slots.Where(s => s.RegionId == nodes[Tashkent].Id && s.Role != HrSlotRoles.TpTwizos && cut.Contains(s.Id)).Select(s => s.Code).Order(StringComparer.Ordinal));

        // Янгиюль: старая штатка заморожена до выбора дилера, 6 новых ставок ТП открыты; ставки СВР нет при нормативе 1.
        var yangiyul = list.Rows.Single(r => r.Title == Yangiyul);
        Assert.Equal(new HrStaffingRoleStat(1, 0, 0, 0, 0, 1, 0, 0), yangiyul.Svr);
        Assert.Equal(new HrStaffingRoleStat(6, 6, 0, 6, 0, 0, 0, 0), yangiyul.TpCandy);
        // Самарканд и Андижан: людей больше норматива — занятые не снимаются, «сверх норматива».
        Assert.Equal(2, list.Rows.Single(r => r.Title == "Самарканд").TpCandy.Over);
        Assert.Equal(1, list.Rows.Single(r => r.Title == "Андижан").TpCandy.Over);

        // История: последние 12 записей, сначала новые; подпись — рекрутёр «Полевого контроля».
        Assert.Equal(12, list.History.Count);
        var last = list.History[0];
        Assert.Equal((Tashkent, HrSlotRoles.Svr, 3, 2, "Рекрутёр (HR) · «Полевой контроль»"), (last.Region, last.Role, last.From, last.To, last.By));
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 7, 16, 46, 770, TimeSpan.Zero), last.At);
        Assert.True(list.History.Zip(list.History.Skip(1)).All(p => p.First.At >= p.Second.At));

        // «Численность по регионам»: план ТП — тот же норматив.
        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        var rows = (await headcount.ListAsync(await headcount.ContextAsync(fixture.AdminId, Hr, default), default)).Rows;
        Assert.All(list.Rows, r => Assert.Equal((r.TpCandy.Norm + r.TpTwizos.Norm, r.Svr.Norm), rows.Where(h => h.NodeId == r.RegionId).Select(h => (h.TpPlan, h.SvrPlan)).Single()));
    });

    [PostgresFact]
    public async Task Hr_changes_norm_with_history_rm_only_sees_it() => await WithOrgAsync(async (sp, db) =>
    {
        var staffing = sp.GetRequiredService<HrStaffingService>();
        var hr = await staffing.ContextAsync(fixture.AdminId, Hr, default);
        var chirchik = (await staffing.ListAsync(hr, default)).Rows.Single(r => r.Title == "Чирчик");
        Assert.Equal(new HrStaffingRoleStat(0, 0, 0, 0, 0, 0, 2, 0), chirchik.TpTwizos);

        // Twizos 0 → 1: одна из двух вакансий оживает, вторая (последняя по коду) — снята по нормативу.
        var list = await staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput(HrSlotRoles.TpTwizos, 1), default);
        var row = list.Rows.Single(r => r.RegionId == chirchik.RegionId);
        Assert.Equal(new HrStaffingRoleStat(1, 1, 0, 1, 0, 0, 1, 0), row.TpTwizos);
        var cut = HrStaffingService.CutSlots(await db.HrOrgSlots.AsNoTracking().Where(s => s.RegionId == chirchik.RegionId).ToListAsync(),
            await db.HrOrgNodes.AsNoTracking().Where(n => n.Id == chirchik.RegionId).ToDictionaryAsync(n => n.Id));
        Assert.Equal(["U02-T02"], await db.HrOrgSlots.Where(s => cut.Contains(s.Id)).Select(s => s.Code).ToListAsync());
        var first = list.History[0];
        Assert.Equal(("Чирчик", HrSlotRoles.TpTwizos, 0, 1, "Администратор"), (first.Region, first.Role, first.From, first.To, first.By));

        // ТП кондитерка 5 → 3: две последние вакансии сняты; «План ТП» «Численности» = 3 + 1.
        row = (await staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput(HrSlotRoles.TpCandy, 3), default)).Rows.Single(r => r.RegionId == chirchik.RegionId);
        Assert.Equal(new HrStaffingRoleStat(3, 3, 0, 3, 0, 0, 2, 0), row.TpCandy);
        Assert.Equal((4, 4), (row.Norm - row.Svr.Norm, row.Slots - row.Svr.Slots));
        var headcount = sp.GetRequiredService<HrOrgHeadcountService>();
        var plan = (await headcount.ListAsync(await headcount.ContextAsync(fixture.AdminId, Hr, default), default)).Rows.Single(r => r.NodeId == chirchik.RegionId);
        Assert.Equal(4, plan.TpPlan);

        // То же значение — без записи; ошибки ввода — ничего не меняется.
        var changes = await db.HrOrgNormChanges.CountAsync();
        await staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput(HrSlotRoles.TpCandy, 3), default);
        Assert.Contains("от 0 до 999", (await Assert.ThrowsAsync<FieldValidationException>(() =>
            staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput(HrSlotRoles.Svr, 1000), default))).Message);
        await Assert.ThrowsAsync<FieldValidationException>(() => staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput(HrSlotRoles.Svr, -1), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => staffing.SetNormAsync(hr, chirchik.RegionId, new HrStaffingNormInput("boss", 1), default));
        var pm1 = await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Title == "PM 1");
        Assert.Contains("только у участка", (await Assert.ThrowsAsync<FieldValidationException>(() =>
            staffing.SetNormAsync(hr, pm1.Id, new HrStaffingNormInput(HrSlotRoles.Svr, 1), default))).Message);
        await Assert.ThrowsAsync<FieldNotFoundException>(() => staffing.SetNormAsync(hr, Guid.NewGuid(), new HrStaffingNormInput(HrSlotRoles.Svr, 1), default));
        Assert.Equal(changes, await db.HrOrgNormChanges.CountAsync());
        Assert.Equal(29, changes);

        // Журнал аудита и история узла «Оргструктуры» — по записи на изменение, с должностью.
        var audit = await db.AuditLogs.AsNoTracking().Where(a => a.Action == HrStaffingService.NormAction && a.EntityId == chirchik.RegionId.ToString()).ToListAsync();
        Assert.Equal(2, audit.Count);
        var org = sp.GetRequiredService<HrOrgService>();
        var history = await org.HistoryAsync(await org.ContextAsync(fixture.AdminId, Hr, default), chirchik.RegionId, default);
        Assert.Equal(["norm", "norm"], history.Select(h => h.Action));
        Assert.Equal([new HrOrgChange("tpNorm", "5", "3")], history[0].Changes);
        Assert.Equal([new HrOrgChange("twizosNorm", "0", "1")], history[1].Changes);

        // План ТП в «Численности» (HR) — тот же норматив: правка оттуда меняет ТП кондитерку и попадает в историю норматива.
        await headcount.SaveAsync(await headcount.ContextAsync(fixture.AdminId, Hr, default), chirchik.RegionId, new HrHeadcountInput(null, null, 6), default);
        var node = await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Id == chirchik.RegionId);
        Assert.Equal((5, 1), (node.TpNorm, node.TwizosNorm));
        // План меньше Twizos — Twizos урезается до плана.
        await headcount.SaveAsync(await headcount.ContextAsync(fixture.AdminId, Hr, default), chirchik.RegionId, new HrHeadcountInput(null, null, 0), default);
        node = await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Id == chirchik.RegionId);
        Assert.Equal((0, 0), (node.TpNorm, node.TwizosNorm));
        var log = (await staffing.ListAsync(hr, default)).History;
        Assert.Equal([(HrSlotRoles.TpCandy, 5, 0), (HrSlotRoles.TpCandy, 3, 5), (HrSlotRoles.TpTwizos, 1, 0)],
            log.Take(3).Select(l => (l.Role, l.From, l.To)).OrderBy(x => x.Role == HrSlotRoles.TpTwizos).ThenBy(x => x.To).ToList());

        // Окно правки узла «Оргструктуры»: план СВР — тот же норматив, тоже в истории.
        var access = await org.ContextAsync(fixture.AdminId, Hr, default);
        var view = (await org.TreeAsync(access, default)).Root.SelectMany(Flat).Single(n => n.Id == chirchik.RegionId);
        await org.UpdateAsync(access, view.Id, new HrOrgNodeInput(view.ParentId, view.Kind, view.Title, view.Tag, view.PersonName, view.Meta, view.Tone,
            view.Own.Positions, view.Own.Filled, view.Own.Vacancies, null, view.DepartmentId, view.EmployeeId, 3, null), default);
        Assert.Equal((HrSlotRoles.Svr, 1, 3), (await staffing.ListAsync(hr, default)).History.Select(l => (l.Role, l.From, l.To)).First());

        // РМ Хорезма: видит только свой участок, норматив не меняет.
        var rm = await RmOfKhorazmAsync(sp, db);
        var mine = await staffing.ListAsync(rm, default);
        Assert.Equal(("rm", false, true), (mine.Scope, mine.CanEditNorm, mine.CanOpenSlots));
        var khorazm = Assert.Single(mine.Rows);
        Assert.Equal("Хорезм", khorazm.Title);
        Assert.Equal(new HrStaffingRoleStat(8, 8, 8, 0, 0, 0, 0, 0), khorazm.TpCandy);
        Assert.All(mine.History, h => Assert.Equal("Хорезм", h.Region));
        Assert.Contains("меняет HR", (await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            staffing.SetNormAsync(rm, khorazm.RegionId, new HrStaffingNormInput(HrSlotRoles.TpCandy, 9), default))).Message);
    });

    [PostgresFact]
    public async Task Hr_and_rm_open_new_slots_with_codes_and_cut_beyond_norm() => await WithOrgAsync(async (sp, db) =>
    {
        var staffing = sp.GetRequiredService<HrStaffingService>();
        var hr = await staffing.ContextAsync(fixture.AdminId, Hr, default);
        var nodes = await db.HrOrgNodes.AsNoTracking().Where(n => n.Kind == HrOrgKinds.Region).ToDictionaryAsync(n => n.Title, n => n.Id);

        // Янгиюль: ставки СВР нет при нормативе 1 — открываем; код по штатке участка (U07-SV1 заморожена → U07-SV2), оклад — медиана СВР.
        var opened = await staffing.OpenSlotsAsync(hr, nodes[Yangiyul], new HrStaffingSlotsInput(HrSlotRoles.Svr, 1, null), default);
        Assert.Equal(["U07-SV2"], opened.Codes);
        var row = opened.Staffing.Rows.Single(r => r.Title == Yangiyul);
        Assert.Equal(new HrStaffingRoleStat(1, 1, 0, 1, 0, 0, 0, 0), row.Svr);
        Assert.Equal(0, row.Gap);
        var sv2 = await db.HrOrgSlots.AsNoTracking().SingleAsync(s => s.Code == "U07-SV2");
        Assert.Equal((HrSlotStatuses.VacancyNew, true, fixture.AdminId), (sv2.Status, sv2.IsNew, sv2.CreatedById!.Value));
        Assert.True(sv2.Salary > 0);

        // Ташкент: две ставки ТП сверх норматива 16 — открыты, но сняты по нормативу (вместе с прежней новой «Алмазар»).
        opened = await staffing.OpenSlotsAsync(hr, nodes[Tashkent], new HrStaffingSlotsInput(HrSlotRoles.TpCandy, 2, "  Учтепа  "), default);
        Assert.Equal(["U01-K17", "U01-K18"], opened.Codes);
        Assert.Equal(new HrStaffingRoleStat(16, 16, 14, 2, 0, 0, 3, 0), opened.Staffing.Rows[0].TpCandy);
        var k17 = await db.HrOrgSlots.AsNoTracking().SingleAsync(s => s.Code == "U01-K17");
        Assert.Equal(("Учтепа", 3_500_000L), (k17.Note, k17.Salary!.Value));

        // HR поднимает норматив до 18: оживают две, снятой остаётся последняя по коду новая.
        var list = await staffing.SetNormAsync(hr, nodes[Tashkent], new HrStaffingNormInput(HrSlotRoles.TpCandy, 18), default);
        Assert.Equal(new HrStaffingRoleStat(18, 18, 14, 4, 0, 0, 1, 0), list.Rows[0].TpCandy);

        // РМ Хорезма открывает ставку Twizos на своём участке; на чужом — отказ.
        var rm = await RmOfKhorazmAsync(sp, db);
        opened = await staffing.OpenSlotsAsync(rm, nodes["Хорезм"], new HrStaffingSlotsInput(HrSlotRoles.TpTwizos, 1, null), default);
        Assert.Equal(["U20-T04"], opened.Codes);
        Assert.Equal(2_500_000L, (await db.HrOrgSlots.AsNoTracking().SingleAsync(s => s.Code == "U20-T04")).Salary);
        Assert.Single(opened.Staffing.Rows);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => staffing.OpenSlotsAsync(rm, nodes["Бухара"], new HrStaffingSlotsInput(HrSlotRoles.TpCandy, 1, null), default));

        // Ошибки ввода — ничего не открывается.
        var count = await db.HrOrgSlots.CountAsync();
        Assert.Contains("от 1 до 10", (await Assert.ThrowsAsync<FieldValidationException>(() =>
            staffing.OpenSlotsAsync(hr, nodes[Tashkent], new HrStaffingSlotsInput(HrSlotRoles.TpCandy, 11, null), default))).Message);
        await Assert.ThrowsAsync<FieldValidationException>(() => staffing.OpenSlotsAsync(hr, nodes[Tashkent], new HrStaffingSlotsInput(HrSlotRoles.TpCandy, 0, null), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => staffing.OpenSlotsAsync(hr, nodes[Tashkent], new HrStaffingSlotsInput("rm", 1, null), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => staffing.OpenSlotsAsync(hr, nodes[Tashkent], new HrStaffingSlotsInput(HrSlotRoles.Svr, 1, new string('x', 301)), default));
        Assert.Equal(count, await db.HrOrgSlots.CountAsync());
        Assert.Equal(216, count);

        // Аудит и история узла: «Открыты ставки».
        Assert.Equal(3, await db.AuditLogs.CountAsync(a => a.Action == HrStaffingService.OpenedAction));
        var org = sp.GetRequiredService<HrOrgService>();
        var access = await org.ContextAsync(fixture.AdminId, Hr, default);
        var history = await org.HistoryAsync(access, nodes[Tashkent], default);
        Assert.Equal([new HrOrgChange("tpNorm", "16", "18")], history[0].Changes);
        Assert.Equal([new HrOrgChange("slotsOpened", "ТП кондитерка", "U01-K17, U01-K18")], history[1].Changes);

        // Новый участок без ставок — следующий номер участка; регион со ставками нельзя удалить или сделать другим узлом.
        var pm2 = (await org.TreeAsync(access, default)).Root.SelectMany(Flat).Single(n => n.Title == "PM 2");
        var fresh = await org.CreateAsync(access, new HrOrgNodeInput(pm2.Id, "region", "Учкурган", null, null, null, null, 5, 0, 5, null, null, null), default);
        Assert.Equal(5, (await db.HrOrgNodes.AsNoTracking().SingleAsync(n => n.Id == fresh.Id)).TpNorm);
        opened = await staffing.OpenSlotsAsync(hr, fresh.Id, new HrStaffingSlotsInput(HrSlotRoles.TpCandy, 1, null), default);
        Assert.Equal(["U23-K01"], opened.Codes);
        Assert.Contains("ставки штатки", (await Assert.ThrowsAsync<FieldValidationException>(() => org.DeleteAsync(access, fresh.Id, default))).Message);
        Assert.Contains("ставки штатки", (await Assert.ThrowsAsync<FieldValidationException>(() => org.UpdateAsync(access, fresh.Id,
            new HrOrgNodeInput(pm2.Id, "role", "Учкурган", null, null, null, null, 5, 0, 5, null, null, null), default))).Message);
    });

    [PostgresFact]
    public async Task Linko_agents_by_fact_per_region_with_staff_marks() => await WithOrgAsync(async (sp, db) =>
    {
        fixture.Clock.Now = new DateTimeOffset(2026, 12, 17, 7, 0, 0, TimeSpan.Zero);
        var id = LinkoIds;
        void Order(long agent, long branch, string name, DateOnly date, decimal kg, string status = "delivered") => db.LinkoOrders.Add(new LinkoOrder
        {
            Id = id++, CreatedAt = date.ToDateTime(new TimeOnly(9, 0)), CreatedDate = date, Status = status, MarketId = 1, BranchId = branch,
            BranchName = name, AgentId = agent, TotalWeight = kg, TotalPrice = kg * 30_000,
        });

        db.LinkoUsers.AddRange(
            new LinkoUser { Id = 338, FirstName = "7. Аг Севара", SecondName = "Юлдашева", IsActive = true, PositionName = "Agent" },
            new LinkoUser { Id = 249, FirstName = "4. Аг Отаназар", SecondName = "Назаров", IsActive = true, PositionName = "Agent" },
            new LinkoUser { Id = 252, FirstName = "Аброр", SecondName = "Бекбергенов", IsActive = true, PositionName = "Супервайзер" },
            new LinkoUser { Id = LinkoIds + 1, FirstName = "12 Новый", SecondName = "Агент,", IsActive = true, PositionName = "Экспедитор" },
            new LinkoUser { Id = LinkoIds + 2, FirstName = "Оператор", IsActive = true, PositionName = "Оператор" });
        var d = new DateOnly(2026, 12, 1);
        Order(338, 5, "Хоразм", d.AddDays(5), 100);
        Order(338, 5, "Хоразм", new DateOnly(2026, 11, 25), 50);
        Order(338, 5, "Хоразм", new DateOnly(2026, 11, 10), 999);          // вне окна 30 дней
        Order(249, 5, "Хоразм", d.AddDays(2), 70, "cancelled");             // отменённый — не в счёт
        Order(252, 5, "Хоразм", d.AddDays(3), 10);
        Order(LinkoIds + 1, 5, "Хоразм", d.AddDays(1), 20);
        Order(LinkoIds + 1, 5, "Хоразм", d.AddDays(4), 20);
        Order(LinkoIds + 1, 7, "Бухоро", d.AddDays(6), 5);                  // основной филиал — Хоразм
        Order(LinkoIds + 2, 5, "Хоразм", d.AddDays(1), 1);                  // оператор — не агент
        await db.SaveChangesAsync();

        var staffing = sp.GetRequiredService<HrStaffingService>();
        var list = await staffing.ListAsync(await staffing.ContextAsync(fixture.AdminId, Hr, default), default);
        Assert.True(list.LinkoAvailable);
        Assert.Equal((new DateOnly(2026, 11, 18), new DateOnly(2026, 12, 17)), (list.LinkoFrom, list.LinkoTo));

        var khorazm = list.Rows.Single(r => r.Title == "Хорезм");
        Assert.Equal(["Хоразм"], khorazm.LinkoBranches);
        Assert.Equal(2, khorazm.LinkoTp);
        Assert.Equal(
            [
                new HrStaffingAgent(LinkoIds + 1, "Новый Агент", HrStaffingService.AgentTp, 3, 45, 45, d.AddDays(6), true, false, "Экспедитор"),
                new HrStaffingAgent(338, "Аг Севара Юлдашева", HrStaffingService.AgentTp, 2, 150, 100, d.AddDays(5), true, true, null),
                new HrStaffingAgent(252, "Аброр Бекбергенов", HrStaffingService.AgentSvr, 1, 10, 10, d.AddDays(3), true, true, null),
            ],
            khorazm.Agents);
        // «В штатке работают, но заказов нет»: 7 ставок ТП Хорезма, кроме 338 (у 249 только отменённый заказ).
        Assert.Equal(7, khorazm.Silent.Count);
        Assert.Equal(("U20-K02", 249L), (khorazm.Silent[0].Code, khorazm.Silent[0].LinkoUserId));
        Assert.DoesNotContain(khorazm.Silent, s => s.LinkoUserId == 338);

        // Бухара: филиал сопоставлен, агентов нет — 0; участок без филиала — без подсказки (null).
        var bukhara = list.Rows.Single(r => r.Title == "Бухара");
        Assert.Equal(["Бухоро"], bukhara.LinkoBranches);
        Assert.Equal(0, bukhara.LinkoTp);
        Assert.Null(list.Rows.Single(r => r.Title == "Чирчик").LinkoTp);
        Assert.Equal(2, list.Totals.LinkoTp);
    });

    private static IEnumerable<HrOrgNodeView> Flat(HrOrgNodeView n) => n.Children.SelectMany(Flat).Prepend(n);
}
