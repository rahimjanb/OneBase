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

/// <summary>Роли производства (этап 11) и расчёт доступа к цехам — чистые правила.</summary>
public class ProductionAccessRulesTests
{
    /// <summary>Права роли в базе: заданные при создании и добавленные при запуске (Upgrades).</summary>
    private static IReadOnlyList<string> Perms(string role) =>
        SystemRoles.All.Single(r => r.Name == role).Permissions.Concat(SystemRoles.Upgrades.Where(u => u.Role == role).Select(u => u.Permission)).Distinct().ToList();

    [Fact]
    public void Every_role_of_the_spec_exists_with_its_own_rights()
    {
        // Директор / руководство — смотрит производство, но план, задания и смены не ведёт.
        Assert.Contains(Permissions.ProductionRead, Perms(SystemRoles.Director));
        Assert.DoesNotContain(Permissions.ProductionPlan, Perms(SystemRoles.Director));
        Assert.DoesNotContain(Permissions.ProductionManage, Perms(SystemRoles.Director));
        // Начальник производства — план (утвердить, корректировать) и задания.
        Assert.Contains(Permissions.ProductionPlan, Perms(SystemRoles.ProductionHeadRole));
        Assert.Contains(Permissions.ProductionManage, Perms(SystemRoles.ProductionHeadRole));
        // Мастер смены — ничего «на все цеха»: только испарение; цех и смены — по закреплению в «Цехах» и назначению мастером смены.
        Assert.Contains(Permissions.ProductionEvaporation, Perms(SystemRoles.ShiftMasterRole));
        Assert.DoesNotContain(Perms(SystemRoles.ShiftMasterRole), p => p is Permissions.ProductionRead or Permissions.ProductionManage or Permissions.ProductionOperate
            or Permissions.ProductionPlan);
        // Работник производства — без прав производства: видит только свои смены и свой цех.
        Assert.DoesNotContain(Perms(SystemRoles.ProductionWorkerRole), p => p.StartsWith("production.", StringComparison.Ordinal));
        Assert.Contains(Permissions.ProductionRecipes, Perms(SystemRoles.TechnologistRole));
        Assert.Contains(Permissions.ProcurementManage, Perms("Снабжение"));
        Assert.Contains(Permissions.ProcurementWarehouse, Perms(SystemRoles.WarehouseRole));
        Assert.Contains(Permissions.QualityCheck, Perms(SystemRoles.LabRole));
        Assert.Contains(Permissions.HrRecruitmentManage, Perms("HR"));
        Assert.Equal(SystemRoles.All.Count, SystemRoles.All.Select(r => r.Name).Distinct().Count());
    }

    [Fact]
    public void Workshop_limit_narrows_global_access_and_membership_grants_own_workshops()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var free = new ProcurementContext(Guid.NewGuid(), new HashSet<string> { Permissions.ProductionRead }, null, new HashSet<Guid>());
        Assert.True(free.InWorkshop(a) && free.InWorkshop(b));
        var limited = free with { Workshops = new HashSet<Guid> { a } };
        Assert.True(limited.InWorkshop(a));
        Assert.False(limited.InWorkshop(b));

        // Закреплённый за цехом A: все цеха не видит, A — видит; мастер цеха B (руководитель отдела) — видит и B.
        var access = new ProductionPlanService.PlanAccess(false, new HashSet<Guid> { b }, false, new HashSet<Guid> { a });
        Assert.True(access.Sees(a) && access.Sees(b) && access.SeesAny);
        Assert.False(access.Sees(Guid.NewGuid()));
        Assert.Equal(new[] { a, b }.Order(), access.Own.Order());
        Assert.True(new ProductionPlanService.PlanAccess(false, new HashSet<Guid>(), true).Sees(Guid.NewGuid()));
        Assert.False(new ProductionPlanService.PlanAccess(false, new HashSet<Guid>(), false).SeesAny);
    }
}

/// <summary>
/// Разграничение прав производства (этап 11) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): закреплённый за цехом в
/// «Цехах» видит и меняет задания и смены только своего цеха, сколько бы прав ни дала роль; не закреплённый — все цеха; начальник
/// производства — все, даже если он мастер цеха; работник — только смены, где он в составе; сотрудник цеха без прав — план и смены своего
/// цеха только для просмотра.
/// </summary>
public class ProductionAccessDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Production = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionOperate];
    private static readonly string[] Planner = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];
    private static readonly string[] Employee = [Permissions.ProcurementRequest, Permissions.WorkTasks];
    private static readonly string[] ShiftMaster = [Permissions.ProcurementRequest, Permissions.WorkTasks, Permissions.ProductionEvaporation];

    private sealed record Org(string S, Department A, Department B, User Boss, User OperatorA, User Free, User Worker, User StaffA, User MasterA, Guid OrderA, Guid OrderB,
        Guid ShiftA, Guid ShiftB);

    /// <summary>
    /// Цеха A и B, по выпущенному заданию и смене во вводе в каждом; работник — в составе смены B. Закрепление в «Цехах» делает начальник
    /// производства через справочник: мастер A — «Мастер смены», оператор A и сотрудник без прав — сотрудники A; начальник — мастер A.
    /// </summary>
    private async Task<Org> SeedAsync()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        Guid orderA, orderB, shiftA, shiftB;
        Department a, b;
        User boss, opA, free, worker, staffA, masterA;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            (a, b) = (new Department { Code = $"ac-a-{s}", Name = $"Цех A {s}" }, new Department { Code = $"ac-b-{s}", Name = $"Цех B {s}" });
            User Person(string login, string name, Department d) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = d };
            (boss, opA, free, worker, staffA, masterA) = (Person("ac-boss", "Начальник", a), Person("ac-opa", "Оператор A", a), Person("ac-free", "Свободный", b),
                Person("ac-wrk", "Работник", b), Person("ac-staff", "Сотрудник A", a), Person("ac-mst", "Мастер A", a));
            var central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
            var recipe = new ProductionRecipe { Code = $"AC-{s}", Name = $"Кекс {s}", OutputName = "Кекс", OutputUnit = "кг", OutputQuantity = 100, Status = ProductionRecipeStatus.Active };
            ProductionOrder Order(Department d, string no) => new()
            {
                Number = $"ACO-{s}-{no}", Recipe = recipe, Department = d, WarehouseId = central, PlannedQty = 100, PlannedDate = FieldClock.Today,
                Status = ProductionOrderStatus.Released, CreatedById = boss.Id,
            };
            var (oa, ob) = (Order(a, "A"), Order(b, "B"));
            ProductionShift Shift(ProductionOrder o, string no) => new()
            {
                Number = $"ACS-{s}-{no}", Order = o, ShiftDate = FieldClock.Today, ShiftNo = 1, OperatorId = opA.Id, CreatedById = boss.Id,
            };
            var (sa, sb) = (Shift(oa, "A"), Shift(ob, "B"));
            db.AddRange(a, b, boss, opA, free, worker, staffA, masterA, recipe, oa, ob, sa, sb,
                new ProductionWorkshop { Department = a }, new ProductionWorkshop { Department = b });
            await db.SaveChangesAsync();
            db.ProductionShiftCrew.Add(new ProductionShiftCrewMember { ShiftId = sb.Id, UserId = worker.Id, Name = worker.FullName, AddedById = boss.Id });
            await db.SaveChangesAsync();
            (orderA, orderB, shiftA, shiftB) = (oa.Id, ob.Id, sa.Id, sb.Id);
        }

        await As(boss, Planner, (sp, c) => sp.GetRequiredService<ProductionPlanService>().SaveWorkshopAsync(c, a.Id,
            new WorkshopInput(true, [1, 2, 3, 4, 5, 6], 2, [masterA.Id, boss.Id], MemberIds: [opA.Id, staffA.Id]), default));
        return new Org(s, a, b, boss, opA, free, worker, staffA, masterA, orderA, orderB, shiftA, shiftB);
    }

    private async Task<T> As<T>(User user, string[] permissions, Func<IServiceProvider, ProcurementContext, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        var ctx = await scope.ServiceProvider.GetRequiredService<ProcurementRequestService>().ContextAsync(user.Id, permissions.ToHashSet(), CancellationToken.None);
        return await act(scope.ServiceProvider, ctx);
    }

    private Task Do(User user, string[] permissions, Func<IServiceProvider, ProcurementContext, Task> act) => As(user, permissions, async (sp, c) =>
    {
        await act(sp, c);
        return true;
    });

    private Task<ProcurementContext> ContextOf(User user, string[] permissions) => As(user, permissions, (_, c) => Task.FromResult(c));

    private async Task<List<string>> OrdersSeen(Org org, User user, string[] permissions) =>
        (await As(user, permissions, (sp, c) => sp.GetRequiredService<ProductionOrderService>().SearchAsync(c, new ProductionOrderSearch(Search: org.S), default)))
        .Items.Select(o => o.Number).Order().ToList();

    private async Task<List<string>> ShiftsSeen(Org org, User user, string[] permissions) =>
        (await As(user, permissions, (sp, c) => sp.GetRequiredService<ProductionShiftService>().SearchAsync(c, new ProductionShiftSearch(Search: org.S), default)))
        .Items.Select(x => x.Number).Order().ToList();

    [PostgresFact]
    public async Task Workshop_staff_see_and_change_only_their_workshop()
    {
        var org = await SeedAsync();
        var (oa, ob, sa, sb) = ($"ACO-{org.S}-A", $"ACO-{org.S}-B", $"ACS-{org.S}-A", $"ACS-{org.S}-B");

        // Оператор с правами роли «Производство», закреплённый за A: задания и смены только A, задание и смену B не открыть и не изменить.
        Assert.Equal(new HashSet<Guid> { org.A.Id }, (await ContextOf(org.OperatorA, Production)).Workshops);
        Assert.Equal([oa], await OrdersSeen(org, org.OperatorA, Production));
        Assert.Equal([sa], await ShiftsSeen(org, org.OperatorA, Production));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionOrderService>().GetAsync(c, org.OrderB, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionOrderService>().CancelAsync(c, org.OrderB, "чужой цех", default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionShiftService>().GetAsync(c, org.ShiftB, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionShiftService>().CancelAsync(c, org.ShiftB, "чужой цех", default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionOrderService>().CreateAsync(c,
            new ProductionOrderInput(Guid.Empty, org.B.Id, Guid.Empty, 10, FieldClock.Today, null, null), default)));
        // Список цехов для нового задания — только свой.
        var form = await As(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionOrderService>().FormAsync(c, default));
        Assert.Contains(form.Departments, d => d.Id == org.A.Id);
        Assert.DoesNotContain(form.Departments, d => d.Id == org.B.Id);

        // В своём цехе работает: отменяет смену во вводе и задание (без выданного сырья).
        await Do(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionShiftService>().CancelAsync(c, org.ShiftA, "проверка прав", default));
        await Do(org.OperatorA, Production, (sp, c) => sp.GetRequiredService<ProductionOrderService>().CancelAsync(c, org.OrderA, "проверка прав", default));

        // Не закреплённый с теми же правами — оба цеха; начальник производства — все, хотя он мастер цеха A.
        Assert.Null((await ContextOf(org.Free, Production)).Workshops);
        Assert.Equal([oa, ob], await OrdersSeen(org, org.Free, Production));
        Assert.Equal([sa, sb], await ShiftsSeen(org, org.Free, Production));
        Assert.Null((await ContextOf(org.Boss, Planner)).Workshops);
        Assert.Equal([oa, ob], await OrdersSeen(org, org.Boss, Planner));
    }

    [PostgresFact]
    public async Task Worker_sees_only_his_shifts_and_workshop_member_only_reads_his_workshop()
    {
        var org = await SeedAsync();
        var (sa, sb) = ($"ACS-{org.S}-A", $"ACS-{org.S}-B");
        var shifts = (IServiceProvider sp) => sp.GetRequiredService<ProductionShiftService>();

        // Работник без прав производства: «Смены» открыты, видна только смена, где он в составе; изменить её нельзя; заданий не видит.
        Assert.True(await As(org.Worker, Employee, (sp, c) => shifts(sp).OpensAsync(c, default)));
        Assert.Equal([sb], await ShiftsSeen(org, org.Worker, Employee));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Worker, Employee, (sp, c) => shifts(sp).GetAsync(c, org.ShiftA, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.Worker, Employee, (sp, c) => shifts(sp).CancelAsync(c, org.ShiftB, "не мой ввод", default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Worker, Employee, (sp, c) => sp.GetRequiredService<ProductionOrderService>()
            .SearchAsync(c, new ProductionOrderSearch(), default)));

        // Сотрудник цеха A без прав: план и смены своего цеха — просмотр; цех B не виден; составить план и изменить смену нельзя.
        var plan = await As(org.StaffA, Employee, (sp, c) => sp.GetRequiredService<ProductionPlanService>().WeekAsync(c, FieldClock.Today, default));
        Assert.Contains(plan.Workshops, w => w.DepartmentId == org.A.Id);
        Assert.DoesNotContain(plan.Workshops, w => w.DepartmentId == org.B.Id);
        Assert.False(plan.CanPlan);
        Assert.Equal([sa], await ShiftsSeen(org, org.StaffA, Employee));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.StaffA, Employee, (sp, c) => shifts(sp).CancelAsync(c, org.ShiftA, "без прав", default)));

        // Мастер смены (роль) цеха A: свой цех виден, чужой — нет; смену без назначения мастером не ведёт.
        Assert.Equal([sa], await ShiftsSeen(org, org.MasterA, ShiftMaster));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.MasterA, ShiftMaster, (sp, c) => shifts(sp).CancelAsync(c, org.ShiftA, "не его смена", default)));
    }

    [PostgresFact]
    public async Task Workshop_members_are_kept_by_the_directory_and_a_person_is_either_master_or_member()
    {
        var org = await SeedAsync();
        var plans = (IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();
        var shop = (await As(org.Boss, Planner, (sp, c) => plans(sp).WorkshopsAsync(c, default))).Items.Single(w => w.DepartmentId == org.A.Id);
        Assert.Equal(new[] { org.OperatorA.Id, org.StaffA.Id }.Order(), shop.Members!.Select(m => m.Id).Order());

        // Без списка сотрудников (прежний клиент) — закрепление не меняется; один человек — либо мастер, либо сотрудник цеха.
        await As(org.Boss, Planner, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.A.Id, new WorkshopInput(true, [1, 2, 3, 4, 5], 2, [org.MasterA.Id, org.Boss.Id]), default));
        Assert.Equal(new HashSet<Guid> { org.A.Id }, (await ContextOf(org.OperatorA, Production)).Workshops);
        var error = await Assert.ThrowsAsync<FieldValidationException>(() => As(org.Boss, Planner, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.A.Id,
            new WorkshopInput(true, [1, 2, 3, 4, 5], 2, [org.MasterA.Id], MemberIds: [org.MasterA.Id]), default)));
        Assert.Contains("уже мастер", error.Message);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.OperatorA, Production, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.A.Id,
            new WorkshopInput(true, [1, 2, 3, 4, 5], 2, [], MemberIds: []), default)));

        // Открепили — снова все цеха; история цеха записала сотрудников.
        await As(org.Boss, Planner, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.A.Id,
            new WorkshopInput(true, [1, 2, 3, 4, 5], 2, [org.MasterA.Id, org.Boss.Id], MemberIds: [org.StaffA.Id]), default));
        Assert.Null((await ContextOf(org.OperatorA, Production)).Workshops);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var workshop = await db.ProductionWorkshops.AsNoTracking().Where(w => w.DepartmentId == org.A.Id).Select(w => w.Id).SingleAsync();
        var texts = await db.ProcurementAuditLogs.AsNoTracking().Where(e => e.DocType == ProductionPlanRules.WorkshopDoc && e.DocId == workshop).OrderBy(e => e.CreatedAt)
            .Select(e => e.Text).ToListAsync();
        Assert.EndsWith($"сотрудники цеха — {org.StaffA.FullName}", texts.Last());
    }
}
