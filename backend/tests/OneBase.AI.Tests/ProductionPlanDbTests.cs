using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Production;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// План производства на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): справочник цехов и мастера; недельный план — один
/// на цех и неделю, правит и утверждает только начальник производства, утверждённый не правится; раскладка по рабочим дням без потерь (кг и
/// штуки), правка дней, перенос, автораспределение, дополнительные задания; мастер делит день по сменам и создаёт задание на выпуск из дня —
/// второе на тот же день не создать, день с заданием в работе не меняют; предложения мастера — принять (изменение входит в план с причиной)
/// и отклонить (только с причиной); корректировка — новая версия, задания переходят к её дням, прежняя версия «заменена» и видна в истории;
/// чужой цех не виден; устаревшая версия — конфликт; копия прошлой недели. Текущая неделя: сегодня и прошлое — только с причиной.
/// </summary>
public class ProductionPlanDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] PlannerPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];
    private static readonly string[] MasterPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];
    private static readonly string[] EmployeePerms = [Permissions.ProcurementRequest];
    private static readonly string[] ViewerPerms = [Permissions.ProductionRead];
    private static readonly string[] TechPerms = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] KeeperPerms = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];

    private sealed record Org(string S, Department Shop, Department Other, User Planner, User Master, User Master2, User Viewer, User Outsider, Guid Kek, Guid Tort);

    private async Task<T> As<T>(User user, string[] permissions, Func<IServiceProvider, ProcurementContext, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        var ctx = await scope.ServiceProvider.GetRequiredService<ProcurementRequestService>().ContextAsync(user.Id, permissions.ToHashSet(), CancellationToken.None);
        return await act(scope.ServiceProvider, ctx);
    }

    private static ProductionPlanService Plans(IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();

    private Task<PlanView> View(User user, string[] perms, Guid id) => As(user, perms, (sp, c) => Plans(sp).GetAsync(c, id, default));

    /// <summary>Цеха, люди, позиция сырья, две действующие техкарты: «Кекс» в кг и «Торт» в штуках; цеха — в справочнике (пн–пт, 2 смены).</summary>
    private async Task<Org> SeedAsync()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
        var shop = new Department { Code = $"tseh-pl-{s}", Name = $"Цех План {s}" };
        var other = new Department { Code = $"tseh-ot-{s}", Name = $"Цех Другой {s}" };
        User Person(string login, string name, Department? dep = null) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = dep ?? shop };
        var planner = Person("pl-boss", "Начальник производства");
        var master = Person("pl-mst", "Мастер смены");
        var master2 = Person("pl-mst2", "Мастер другого цеха", other);
        var viewer = Person("pl-view", "Технолог-наблюдатель");
        var outsider = Person("pl-out", "Посторонний");
        var tech = Person("pl-tech", "Технолог");
        var chief = Person("pl-chief", "Главный технолог");
        var keeper = Person("pl-kpr", "Кладовщик");
        db.Departments.AddRange(shop, other);
        db.Users.AddRange(planner, master, master2, viewer, outsider, tech, chief, keeper);
        await db.SaveChangesAsync();
        var raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();

        var flour = await As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"PL-{Guid.NewGuid():N}"[..14], $"Мука {s}", raw, "кг", null, null, 0, TracksBatches: false, ShelfLifeDays: 365), default));

        async Task<Guid> RecipeAsync(string code, string name, string unit)
        {
            var id = await As(tech, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
                new ProductionRecipeInput(code, name, null, $"{name} (выход)", unit, 100, null, [new ProductionRecipeLineInput(flour, 60)]), default));
            await As(tech, TechPerms, async (sp, c) =>
            {
                await sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, id, default);
                return true;
            });
            await As(chief, TechPerms, async (sp, c) =>
            {
                await sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, id, default);
                return true;
            });
            return id;
        }

        var kek = await RecipeAsync($"PK-{s}", $"Кекс {s}", "кг");
        var tort = await RecipeAsync($"PT-{s}", $"Торт {s}", "шт");
        await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveWorkshopAsync(c, shop.Id, new WorkshopInput(true, [1, 2, 3, 4, 5], 2, [master.Id]), default));
        await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveWorkshopAsync(c, other.Id, new WorkshopInput(true, [1, 2, 3, 4, 5, 6], 1, [master2.Id]), default));
        return new Org(s, shop, other, planner, master, master2, viewer, outsider, kek, tort);
    }

    [PostgresFact]
    public async Task Week_plan_versions_days_shifts_orders_and_master_proposals()
    {
        var org = await SeedAsync();
        var (planner, master) = (org.Planner, org.Master);
        var week = ProductionPlanRules.WeekStart(FieldClock.Today).AddDays(14);
        var days = ProductionPlanRules.Week(week);

        // Справочник: правит только начальник производства; мастер видит свой цех; посторонний не видит план вовсе.
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            As(master, MasterPerms, (sp, c) => Plans(sp).SaveWorkshopAsync(c, org.Shop.Id, new WorkshopInput(true, [1], 1, []), default)));
        var directory = await As(master, MasterPerms, (sp, c) => Plans(sp).WorkshopsAsync(c, default));
        var row = directory.Items.Single(w => w.DepartmentId == org.Shop.Id);
        Assert.Equal([1, 2, 3, 4, 5], row.WorkDays);
        Assert.Equal((2, master.Id), (row.ShiftsPerDay, row.Masters.Single().Id));
        Assert.False(directory.CanEdit);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Outsider, EmployeePerms, (sp, c) => Plans(sp).WeekAsync(c, week, default)));

        // Признак меню (/api/auth/me): мастер цеха без прав производства — да, посторонний — нет; продукты — действующие техкарты.
        Assert.True(await As(org.Master2, EmployeePerms, (sp, c) => Plans(sp).OpensAsync(c, default)));
        Assert.False(await As(org.Outsider, EmployeePerms, (sp, c) => Plans(sp).OpensAsync(c, default)));
        var products = await As(master, MasterPerms, (sp, c) => Plans(sp).ProductsAsync(c, default));
        Assert.Contains(products, p => p.Id == org.Kek && p.Unit == "кг");
        Assert.Contains(products, p => p.Id == org.Tort && p.Unit == "шт");
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Outsider, EmployeePerms, (sp, c) => Plans(sp).ProductsAsync(c, default)));

        // Создать план: только начальник производства; второй план на ту же неделю — конфликт; неделя — с понедельника.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, MasterPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week.AddDays(1)), default)));
        var id = await As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week), default)));
        var draft = await View(planner, PlannerPerms, id);
        Assert.Equal((ProductionPlanStatus.Draft, 1, true, true), (draft.Status, draft.VersionNo, draft.Can.Edit, draft.Can.Approve));

        // Кандидаты: сотрудник отдела-цеха без прав производства — в мастерах справочника (начальнику) и в ответственных плана цеха; сотрудник другого цеха — нет.
        var plannerRow = (await As(planner, PlannerPerms, (sp, c) => Plans(sp).WorkshopsAsync(c, default))).Items.Single(w => w.DepartmentId == org.Shop.Id);
        Assert.Contains(plannerRow.Staff, p => p.Id == org.Outsider.Id);
        Assert.Empty(row.Staff);
        Assert.Contains(draft.People, p => p.Id == org.Outsider.Id);
        Assert.DoesNotContain(draft.People, p => p.Id == org.Master2.Id);

        // Строки: штучное — целым, один продукт — одна строка; мастер строки не правит.
        await Assert.ThrowsAsync<FieldValidationException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(null, org.Tort, 1.5m, null, null)], null, draft.Version), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveLinesAsync(c, id,
            new PlanLinesInput([new PlanLineInput(null, org.Kek, 10, null, null), new PlanLineInput(null, org.Kek, 20, null, null)], null, draft.Version), default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, MasterPerms, (sp, c) =>
            Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(null, org.Kek, 10, null, null)], null, draft.Version), default)));
        draft = await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput(
            [new PlanLineInput(null, org.Kek, 1000.5m, master.Id, "к празднику"), new PlanLineInput(null, org.Tort, 7, null, null)], "План недели", draft.Version), default));
        Assert.Equal(["кг", "шт"], draft.Lines.Select(l => l.Unit));
        Assert.Equal(604.5m, draft.Materials.Single().Required); // 60 кг муки на 100 выхода: 600,3 — на 1 000,5 кг кекса и 4,2 — на 7 тортов.

        // Устаревшая версия — конфликт (план изменили в другом окне).
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            As(planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, draft.Version - 1), default)));

        // Утвердить: продукты без дней — поровну по рабочим дням цеха (пн–пт), сумма точная.
        var plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, draft.Version), default));
        Assert.Equal(ProductionPlanStatus.Approved, plan.Status);
        var kek = plan.Lines.Single(l => l.RecipeId == org.Kek);
        var tort = plan.Lines.Single(l => l.RecipeId == org.Tort);
        Assert.Equal(days.Take(5), kek.Days.Select(d => d.Date));
        Assert.All(kek.Days, d => Assert.Equal(200.1m, d.Quantity));
        Assert.Equal([2m, 2m, 1m, 1m, 1m], tort.Days.Select(d => d.Quantity));
        Assert.Equal((0m, 0m), (kek.Gap, tort.Gap));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, null), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(kek.Key, org.Kek, 5, null, null)], null, null), default)));

        // Мастер: видит свой цех, может предложить и делить по сменам, но не менять дни; мастер другого цеха без доступа к производству план не видит.
        var asMaster = await View(master, MasterPerms, id);
        Assert.Equal((true, false, true, true, false), (asMaster.Can.Propose, asMaster.Can.Days, asMaster.Can.Shifts, asMaster.Can.CreateOrders, asMaster.Can.Approve));
        await Assert.ThrowsAsync<FieldNotFoundException>(() => View(org.Master2, EmployeePerms, id));
        var otherWeek = await As(org.Master2, EmployeePerms, (sp, c) => Plans(sp).WeekAsync(c, week, default));
        Assert.Equal([org.Other.Id], otherWeek.Workshops.Select(w => w.DepartmentId));
        var asViewer = await View(org.Viewer, ViewerPerms, id);
        Assert.False(asViewer.Can.Days || asViewer.Can.Shifts || asViewer.Can.Propose || asViewer.Can.CreateOrders);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, MasterPerms, (sp, c) =>
            Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(kek.Key, null, days[1], 300)], null, null), default)));

        // Начальник: правит день (будущая неделя — без причины), переносит, раскладывает заново, добавляет дополнительное задание.
        plan = await As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(kek.Key, null, days[1], 300)], null, plan.Version), default));
        Assert.Equal(99.9m, plan.Lines.Single(l => l.Key == kek.Key).Gap);
        plan = await As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).MoveAsync(c, id, new PlanMoveInput(kek.Key, null, days[2], days[3], 50, null, plan.Version), default));
        var moved = plan.Lines.Single(l => l.Key == kek.Key).Days;
        Assert.Equal((150.1m, 250.1m), (moved.Single(d => d.Date == days[2]).Quantity, moved.Single(d => d.Date == days[3]).Quantity));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).MoveAsync(c, id, new PlanMoveInput(kek.Key, null, days[2], days[3], 1000, null, null), default)));
        plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).DistributeAsync(c, id, new PlanDistributeInput([kek.Key], null, null, plan.Version), default));
        Assert.All(plan.Lines.Single(l => l.Key == kek.Key).Days, d => Assert.Equal(200.1m, d.Quantity));
        plan = await As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).AddExtraAsync(c, id, new PlanExtraInput(org.Tort, days[4], 3, "Заказ сети", null, plan.Version), default));
        Assert.Equal(3m, plan.Extras.Single().Quantity);
        Assert.Equal((7m, 7m, 3m), (plan.Totals.Single(t => t.Unit == "шт").Planned, plan.Totals.Single(t => t.Unit == "шт").Days, plan.Totals.Single(t => t.Unit == "шт").Extra));
        Assert.Equal(0m, plan.Lines.Single(l => l.Key == tort.Key).Gap);

        // Мастер делит понедельник по сменам (у цеха 2 смены); третьей смены нет.
        var monday = plan.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[0]);
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, MasterPerms, (sp, c) =>
            Plans(sp).SaveShiftsAsync(c, monday.Id, new PlanShiftsInput([new PlanShiftInput(3, 1)], null), default)));
        plan = await As(master, MasterPerms, (sp, c) =>
            Plans(sp).SaveShiftsAsync(c, monday.Id, new PlanShiftsInput([new PlanShiftInput(1, 120), new PlanShiftInput(2, 80.1m)], plan.Version), default));
        monday = plan.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[0]);
        Assert.Equal((200.1m, 2), (monday.ShiftsTotal, monday.Shifts.Count));

        // Задание на выпуск по дню: мастер создаёт; второе на тот же день — конфликт; в задании — ссылка на план.
        var orderId = await As(master, MasterPerms, (sp, c) => Plans(sp).CreateOrderAsync(c, monday.Id, new PlanOrderInput(null, null), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(master, MasterPerms, (sp, c) => Plans(sp).CreateOrderAsync(c, monday.Id, new PlanOrderInput(null, null), default)));
        var order = await As(master, MasterPerms, (sp, c) => sp.GetRequiredService<ProductionOrderService>().GetAsync(c, orderId, default));
        Assert.Equal((200.1m, days[0], org.Shop.Id, plan.Number, master.Id), (order.PlannedQty, order.PlannedDate, order.DepartmentId, order.FromPlan!.Number, order.ResponsibleId!.Value));
        await As(master, MasterPerms, async (sp, c) =>
        {
            await sp.GetRequiredService<ProductionOrderService>().ReleaseAsync(c, orderId, default);
            return true;
        });
        plan = await View(planner, PlannerPerms, id);
        monday = plan.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[0]);
        Assert.True(monday.Locked);
        Assert.Equal((orderId, ProductionOrderStatus.Released), (monday.Order!.Id, monday.Order.Status));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(kek.Key, null, days[0], 100)], "меньше", null), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).MoveAsync(c, id, new PlanMoveInput(kek.Key, null, days[0], days[1], 10, "перенос", null), default)));
        // Автораспределение не трогает день с заданием.
        plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).DistributeAsync(c, id, new PlanDistributeInput([kek.Key], null, null, null), default));
        Assert.Equal(200.1m, plan.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[0]).Quantity);

        // Предложения мастера: начальник принимает (изменение входит в план с причиной) и отклоняет — только с причиной.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).ProposeAsync(c, id, new PlanProposalInput(ProductionPlanProposalKind.WeekChange, null, null, null, null, null, null, "Сам себе"), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, MasterPerms, (sp, c) =>
            Plans(sp).ProposeAsync(c, id, new PlanProposalInput(ProductionPlanProposalKind.DayQuantity, kek.Key, null, days[1], null, 250, null, " "), default)));
        plan = await As(master, MasterPerms, (sp, c) => Plans(sp).ProposeAsync(c, id,
            new PlanProposalInput(ProductionPlanProposalKind.DayQuantity, kek.Key, null, days[1], null, 250, null, "Тесто на вторник готово заранее"), default));
        plan = await As(master, MasterPerms, (sp, c) => Plans(sp).ProposeAsync(c, id,
            new PlanProposalInput(ProductionPlanProposalKind.WeekChange, null, null, null, null, null, null, "Добавить печенье на пятницу"), default));
        Assert.Equal(2, plan.Proposals.Count(p => p.Status == ProductionPlanProposalStatus.Pending));
        var dayProposal = plan.Proposals.Single(p => p.Kind == ProductionPlanProposalKind.DayQuantity);
        Assert.Equal((200.1m, 250m, kek.ProductName), (dayProposal.Current!.Value, dayProposal.Quantity!.Value, dayProposal.ProductName));
        var weekProposal = plan.Proposals.Single(p => p.Kind == ProductionPlanProposalKind.WeekChange);
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            As(master, MasterPerms, (sp, c) => Plans(sp).DecideAsync(c, dayProposal.Id, true, new PlanDecisionInput(null), default)));
        plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).DecideAsync(c, dayProposal.Id, true, new PlanDecisionInput("Согласен"), default));
        Assert.Equal(250m, plan.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[1]).Quantity);
        // Принятое предложение помнит «было» на момент предложения, а не нынешний объём дня (уже 250).
        Assert.Equal(200.1m, plan.Proposals.Single(p => p.Id == dayProposal.Id).Current);
        Assert.Contains(plan.History, e => e.Action == "proposal_accepted" && e.Comment!.Contains("Тесто на вторник"));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => Plans(sp).DecideAsync(c, weekProposal.Id, false, new PlanDecisionInput(" "), default)));
        plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).DecideAsync(c, weekProposal.Id, false, new PlanDecisionInput("Нет сырья на печенье"), default));
        Assert.Equal(ProductionPlanProposalStatus.Rejected, plan.Proposals.Single(p => p.Id == weekProposal.Id).Status);
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            As(planner, PlannerPerms, (sp, c) => Plans(sp).DecideAsync(c, weekProposal.Id, true, new PlanDecisionInput(null), default)));

        // Корректировка: только с причиной; новая версия — черновик, прежняя действует; дни прежней версии в это время не меняют.
        await Assert.ThrowsAsync<FieldValidationException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).ReviseAsync(c, id, new PlanReasonInput(" ", null), default)));
        var v2Id = await As(planner, PlannerPerms, (sp, c) => Plans(sp).ReviseAsync(c, id, new PlanReasonInput("Сеть добавила заказ тортов", null), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).ReviseAsync(c, id, new PlanReasonInput("ещё раз", null), default)));
        plan = await View(planner, PlannerPerms, id);
        Assert.Equal((ProductionPlanStatus.Approved, v2Id, false, false), (plan.Status, plan.DraftId!.Value, plan.Can.Days, plan.Can.Revise));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(kek.Key, null, days[4], 1)], null, null), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(master, MasterPerms, (sp, c) =>
            Plans(sp).SaveShiftsAsync(c, monday.Id, new PlanShiftsInput([new PlanShiftInput(1, 200.1m)], null), default)));

        // В новой версии: продукт с заданием не убрать; торты — 10 шт; после утверждения задание — у дня новой версии, прежняя версия «заменена».
        var v2 = await View(planner, PlannerPerms, v2Id);
        Assert.Equal((2, ProductionPlanStatus.Draft, plan.Number, "Сеть добавила заказ тортов"), (v2.VersionNo, v2.Status, v2.Number, v2.Reason));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Plans(sp).SaveLinesAsync(c, v2Id, new PlanLinesInput([new PlanLineInput(tort.Key, org.Tort, 10, null, null)], null, v2.Version), default)));
        v2 = await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveLinesAsync(c, v2Id, new PlanLinesInput(
            [new PlanLineInput(kek.Key, org.Kek, 1000.5m, master.Id, "к празднику"), new PlanLineInput(tort.Key, org.Tort, 10, null, null)], "План недели", v2.Version), default));
        Assert.Equal(("changed", 7m), (v2.Lines.Single(l => l.Key == tort.Key).Change, v2.Lines.Single(l => l.Key == tort.Key).PreviousQuantity!.Value));
        v2 = await As(planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, v2Id, new PlanReasonInput(null, v2.Version), default));
        Assert.Equal(ProductionPlanStatus.Approved, v2.Status);
        Assert.Equal(-3m, v2.Lines.Single(l => l.Key == tort.Key).Gap);
        var v2Monday = v2.Lines.Single(l => l.Key == kek.Key).Days.Single(d => d.Date == days[0]);
        Assert.Equal((orderId, 200.1m), (v2Monday.Order!.Id, v2Monday.ShiftsTotal));
        Assert.Equal(ProductionPlanStatus.Superseded, (await View(planner, PlannerPerms, id)).Status);
        Assert.Contains(v2.History, e => e.VersionNo == 1 && e.Action == "approved");
        Assert.Contains(v2.History, e => e.VersionNo == 2 && e.Action == "approved" && e.Text.Contains("заменяет версию 1"));
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var dayPlanId = await db.ProductionOrders.Where(o => o.Id == orderId).Select(o => o.DayPlanId).SingleAsync();
            Assert.Equal(v2Id, await db.ProductionDayPlans.Where(d => d.Id == dayPlanId).Select(d => d.PlanId).SingleAsync());
            Assert.Equal(2, await db.ProductionWeekPlans.CountAsync(p => p.DepartmentId == org.Shop.Id && p.WeekStart == week));
        }

        // Утверждённый план с заданием не отменить; обзор недели — версия 2 и расхождения у двух продуктов.
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) => Plans(sp).CancelAsync(c, v2Id, new PlanReasonInput("Отбой", null), default)));
        var overview = await As(planner, PlannerPerms, (sp, c) => Plans(sp).WeekAsync(c, week.AddDays(3), default));
        var shopRow = overview.Workshops.Single(w => w.DepartmentId == org.Shop.Id);
        Assert.Equal((week, 2, 2, (int?)null), (overview.WeekStart, shopRow.ApprovedVersion!.Value, shopRow.Mismatches, shopRow.DraftVersion));
        Assert.Equal(10m, shopRow.Totals.Single(t => t.Unit == "шт").Planned);

        // Следующая неделя — копия прошлой; черновик отменяется без причины; новый план — та же нумерация, следующая версия.
        var next = await As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week.AddDays(7), true), default));
        var copied = await View(planner, PlannerPerms, next);
        Assert.Equal([1000.5m, 10m], copied.Lines.Select(l => l.Quantity));
        Assert.Empty(copied.Lines.SelectMany(l => l.Days));
        copied = await As(planner, PlannerPerms, (sp, c) => Plans(sp).CancelAsync(c, next, new PlanReasonInput(null, copied.Version), default));
        Assert.Equal(ProductionPlanStatus.Cancelled, copied.Status);
        var again = await As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week.AddDays(7)), default));
        var againView = await View(planner, PlannerPerms, again);
        Assert.Equal((copied.Number, 2), (againView.Number, againView.VersionNo));
    }

    [PostgresFact]
    public async Task Current_week_spreads_from_today_and_today_or_past_need_a_reason()
    {
        var org = await SeedAsync();
        // Среда 16.12.2026, 10:00 по Ташкенту: понедельник и вторник прошли.
        fixture.Clock.Now = new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.Zero);
        try
        {
            var week = new DateOnly(2026, 12, 14);
            var days = ProductionPlanRules.Week(week);
            var id = await As(org.Planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week), default));
            var plan = await As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(null, org.Kek, 100, null, null)], null, null), default));
            plan = await As(org.Planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, null), default));
            var line = plan.Lines.Single();
            Assert.Equal([days[2], days[3], days[4]], line.Days.Select(d => d.Date));
            Assert.Equal([33.334m, 33.333m, 33.333m], line.Days.Select(d => d.Quantity));

            // Сегодня — только с причиной; будущий день — без причины; прошедший день — тоже с причиной.
            await Assert.ThrowsAsync<FieldValidationException>(() => As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(line.Key, null, days[2], 40)], null, null), default)));
            plan = await As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(line.Key, null, days[2], 40)], "Сломалась печь, догоняем", null), default));
            plan = await As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(line.Key, null, days[4], 30)], null, null), default));
            await Assert.ThrowsAsync<FieldValidationException>(() => As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(line.Key, null, days[0], 5)], null, null), default)));
            Assert.Contains(plan.History, e => e.Action == "days" && e.Comment == "Сломалась печь, догоняем");

            // Автораспределение меняет сегодняшний день — нужна причина; прошедшие дни не трогает.
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                As(org.Planner, PlannerPerms, (sp, c) => Plans(sp).DistributeAsync(c, id, new PlanDistributeInput(null, null, null, null), default)));
            plan = await As(org.Planner, PlannerPerms, (sp, c) =>
                Plans(sp).DistributeAsync(c, id, new PlanDistributeInput(null, null, "Выровнять", null), default));
            Assert.Equal([33.334m, 33.333m, 33.333m], plan.Lines.Single().Days.Select(d => d.Quantity));
            Assert.Equal(0m, plan.Lines.Single().Gap);
        }
        finally
        {
            fixture.Clock.Now = null;
        }
    }
}
