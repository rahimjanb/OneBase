using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Hr;
using OneBase.Domain.Identity;
using OneBase.Domain.Production;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Управление сменами на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): доска смен — мастеру свой цех, постороннему ничего;
/// открытие — цех, задание, мастер (мастер цеха — только на себя), состав только из работающих сотрудников Verifix производства (подразделения
/// отдела «Производство» и цехов) с проверенной явкой и заменой отсутствующего, подтверждение; одна смена с номером на задание; та же смена цеха по другому заданию — не пересечение; пересекающаяся смена
/// другого цеха — только начальник производства с причиной; состав и простои — мастер (простои — и оператор); закрыть открытую смену может
/// только её мастер или начальник производства, после проверки состава, простоев, отходов, сырья и комментария; отчёт сохраняется, начальнику
/// производства — уведомление, повторно не закрыть, после закрытия состав не правится; корректировка копирует состав и простои; мастера меняет
/// начальник производства с причиной — новый мастер видит и ведёт смену.
/// </summary>
public class ProductionShiftCrewDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] PlannerPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];
    private static readonly string[] EmployeePerms = [Permissions.ProcurementRequest];
    private static readonly string[] OperatorPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionOperate];
    private static readonly string[] TechPerms = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] KeeperPerms = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];

    private sealed record Org(string S, Department Shop, Department Other, User Planner, User Master, User Master2, User Operator, User Staffer, User Outsider,
        HrEmployee Baker1, HrEmployee Baker2, HrEmployee Packer, HrEmployee Helper, HrEmployee Clerk, HrEmployee Liner, long Root, long Accounting, Guid Flour,
        Guid OrderA, Guid OrderB, Guid OrderC);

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

    private static ProductionShiftCrewService Crew(IServiceProvider sp) => sp.GetRequiredService<ProductionShiftCrewService>();

    private static ProductionShiftService Shifts(IServiceProvider sp) => sp.GetRequiredService<ProductionShiftService>();

    /// <summary>
    /// Цех (2 смены, первая с 07:00 по 12 ч) с мастером без прав производства, другой цех (1 смена) со своим мастером; сотрудники Verifix цеха:
    /// два пекаря и упаковщик (связан с пользователем-сотрудником цеха); в подразделении другого цеха — подсобник; бухгалтер — в подразделении
    /// отдела не из производства (внутри корневого «Производства»); наладчик — в участке корневого «Производства», пока не привязанного;
    /// техкарта без этапов; три выпущенных задания на сегодня — два в цехе, одно в другом.
    /// </summary>
    private async Task<Org> SeedAsync()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
        var shop = new Department { Code = $"tseh-sc-{s}", Name = $"Цех Смен {s}" };
        var other = new Department { Code = $"tseh-so-{s}", Name = $"Цех Другой {s}" };
        var books = new Department { Code = $"buh-sc-{s}", Name = $"Бухгалтерия {s}" };
        User Person(string login, string name, Department? dep = null) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = dep ?? shop };
        var planner = Person("sc-boss", "Начальник производства");
        var master = Person("sc-mst", "Мастер смены");
        var master2 = Person("sc-mst2", "Мастер другого цеха", other);
        var op = Person("sc-op", "Оператор");
        var staffer = Person("sc-staff", "Упаковщик");
        var outsider = Person("sc-out", "Посторонний", other);
        var tech = Person("sc-tech", "Технолог");
        var chief = Person("sc-chief", "Главный технолог");
        var keeper = Person("sc-kpr", "Кладовщик");
        db.Departments.AddRange(shop, other, books);
        db.Users.AddRange(planner, master, master2, op, staffer, outsider, tech, chief, keeper);
        // Право «План производства» — в роли: по ней находят начальника производства для отчёта о закрытой смене.
        var bossRole = new Role { Name = $"Начальник производства {s}" };
        bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
        db.Roles.Add(bossRole);
        planner.Roles.Add(new UserRole { Role = bossRole });
        var division = 800_000_000L + Random.Shared.Next(1, 90_000_000);
        db.HrReferences.AddRange(
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division, Name = $"Цех смен {s}", DepartmentCode = shop.Code },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 1, Name = $"Упаковка {s}", ParentId = division },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 2, Name = $"Участок другого цеха {s}", DepartmentCode = other.Code },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 3, Name = $"Бухгалтерия {s}", DepartmentCode = books.Code, ParentId = division + 4 },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 4, Name = $"Производство {s}" },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 5, Name = $"Наладка {s}", ParentId = division + 4 },
            new HrReference { Kind = HrReferenceKinds.Job, VerifixId = division, Name = "Пекарь" });
        var baker1 = new HrEmployee { VerifixId = division, FirstName = "Алишер", FullName = $"Пекарь Первый {s}", Status = HrEmployeeStatus.Working, DivisionId = division, JobId = division };
        var baker2 = new HrEmployee { VerifixId = division + 1, FirstName = "Бобур", FullName = $"Пекарь Второй {s}", Status = HrEmployeeStatus.Working, DivisionId = division, JobId = division };
        var packer = new HrEmployee
        {
            VerifixId = division + 2, FirstName = "Олим", FullName = $"Упаковщик Verifix {s}", Status = HrEmployeeStatus.Working, DivisionId = division + 1, UserId = staffer.Id,
        };
        HrEmployee Worker(long id, string name, long divisionId, Guid? user = null) =>
            new() { VerifixId = id, FirstName = name, FullName = $"{name} {s}", Status = HrEmployeeStatus.Working, DivisionId = divisionId, UserId = user };
        var helper = Worker(division + 3, "Подсобник другого цеха", division + 2);
        var clerk = Worker(division + 4, "Бухгалтер Verifix", division + 3, outsider.Id);
        var liner = Worker(division + 5, "Наладчик линии", division + 5);
        db.HrEmployees.AddRange(baker1, baker2, packer, helper, clerk, liner);
        await db.SaveChangesAsync();
        var raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
        var central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();

        var flour = await As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"SC-{Guid.NewGuid():N}"[..14], $"Мука {s}", raw, "кг", null, null, 0, TracksBatches: false, ShelfLifeDays: 365), default));
        var recipe = await As(tech, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
            new ProductionRecipeInput($"SC-{s}", $"Кекс {s}", null, $"Кекс {s} (выход)", "кг", 100, null, [new ProductionRecipeLineInput(flour, 60)]), default));
        await Do(tech, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, recipe, default));
        await Do(chief, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, recipe, default));

        var plans = (IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();
        await As(planner, PlannerPerms, (sp, c) => plans(sp).SaveWorkshopAsync(c, shop.Id, new WorkshopInput(true, [1, 2, 3, 4, 5, 6, 7], 2, [master.Id], "07:00", 12), default));
        await As(planner, PlannerPerms, (sp, c) => plans(sp).SaveWorkshopAsync(c, other.Id, new WorkshopInput(true, [1, 2, 3, 4, 5, 6, 7], 1, [master2.Id]), default));

        async Task<Guid> OrderAsync(Department dep, decimal qty)
        {
            var orders = (IServiceProvider sp) => sp.GetRequiredService<ProductionOrderService>();
            var id = await As(planner, PlannerPerms, (sp, c) => orders(sp).CreateAsync(c, new ProductionOrderInput(recipe, dep.Id, central, qty, FieldClock.Today, null, null), default));
            await Do(planner, PlannerPerms, (sp, c) => orders(sp).ReleaseAsync(c, id, default));
            return id;
        }

        return new Org(s, shop, other, planner, master, master2, op, staffer, outsider, baker1, baker2, packer, helper, clerk, liner, division + 4, division + 3, flour,
            await OrderAsync(shop, 100), await OrderAsync(shop, 50), await OrderAsync(other, 100));
    }

    private static ShiftOpenInput Open(Org org, Guid order, IReadOnlyList<ShiftCrewPick> crew, Guid? master = null, int shiftNo = 1, bool confirmed = true,
        string? overlap = null, Guid? key = null, Guid? department = null) =>
        new(department ?? org.Shop.Id, order, FieldClock.Today, shiftNo, null, null, master, crew, confirmed, overlap, null, key);

    [PostgresFact]
    public async Task Shift_opening_crew_overlaps_closing_correction_and_master_change()
    {
        var org = await SeedAsync();
        var (planner, master) = (org.Planner, org.Master);
        var today = FieldClock.Today;

        // Время смен цеха — из справочника: первая 07:00–19:00, вторая 19:00–07:00; неверное время и лишние часы — ошибка.
        var plans = (IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();
        var shopRow = (await As(planner, PlannerPerms, (sp, c) => plans(sp).WorkshopsAsync(c, default))).Items.Single(w => w.DepartmentId == org.Shop.Id);
        Assert.Equal(("07:00", 12), (shopRow.FirstShiftStart, shopRow.ShiftHours));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.Shop.Id, new WorkshopInput(true, [1], 2, [master.Id], "7 утра", 12), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => plans(sp).SaveWorkshopAsync(c, org.Shop.Id, new WorkshopInput(true, [1], 2, [master.Id], "07:00", 13), default)));

        // Доска: мастер без прав производства видит свой цех и может открыть смену; посторонний — нет.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Outsider, EmployeePerms, (sp, c) => Crew(sp).BoardAsync(c, today, default)));
        var board = await As(master, EmployeePerms, (sp, c) => Crew(sp).BoardAsync(c, today, default));
        var shop = Assert.Single(board.Workshops);
        Assert.Equal((org.Shop.Id, true, true), (shop.DepartmentId, shop.CanOpen, shop.IsMaster));
        Assert.Equal([7, 19], shop.Windows.Select(w => w.StartsAt.ToOffset(TimeSpan.FromHours(5)).Hour));
        Assert.Equal(new[] { org.OrderA, org.OrderB }.Order(), shop.Tasks.Select(t => t.OrderId).Order());

        // Форма: мастеру — только он сам и задания своего цеха; другой цех — запрещено.
        var form = await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenFormAsync(c, org.Shop.Id, today, default));
        Assert.Equal((master.Id, false), (form.Masters.Single().Id, form.CanPickMaster));
        Assert.Equal(master.Id, form.DefaultMasterId);
        Assert.Contains(form.Orders, o => o.Id == org.OrderA);
        Assert.DoesNotContain(form.Orders, o => o.Id == org.OrderC);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, EmployeePerms, (sp, c) => Crew(sp).OpenFormAsync(c, org.Other.Id, today, default)));
        var bossForm = await As(planner, PlannerPerms, (sp, c) => Crew(sp).OpenFormAsync(c, org.Shop.Id, today, default));
        Assert.True(bossForm.CanPickMaster);
        Assert.Contains(bossForm.Masters, p => p.Id == org.Staffer.Id);

        // Кандидаты: сотрудники Verifix цеха (с дочерним участком), упаковщик со связанным пользователем — одной строкой; подобрать двоих.
        var candidates = await As(master, EmployeePerms, (sp, c) =>
            Crew(sp).CandidatesAsync(c, new ShiftCandidateQuery(org.Shop.Id, today, 1, null, null, org.OrderA, null, null, 2), default));
        Assert.Contains(candidates.Items, x => x.EmployeeId == org.Baker1.Id && x.InWorkshop && x.Position == "Пекарь");
        var packerRow = Assert.Single(candidates.Items, x => x.EmployeeId == org.Packer.Id);
        Assert.Equal(org.Staffer.Id, packerRow.UserId);
        Assert.DoesNotContain(candidates.Items, x => x.UserId == org.Staffer.Id && x.EmployeeId == null);
        Assert.Equal(2, candidates.Items.Count(x => x.Suggested));
        Assert.False(candidates.CanOverlap);

        ShiftCrewPick Emp(HrEmployee e, ProductionCrewAttendance a = ProductionCrewAttendance.Present, int? replaces = null) => new(e.Id, null, a, false, replaces);

        // Открытие: мастер — только на себя; явка проверена у всех; подтверждение; без повторов; заменить можно только отсутствующего.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1)], planner.Id), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1, ProductionCrewAttendance.Unchecked)]), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1)], confirmed: false), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, EmployeePerms, (sp, c) =>
            Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Packer), new ShiftCrewPick(null, org.Staffer.Id, ProductionCrewAttendance.Present)]), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1), Emp(org.Baker2, replaces: 0)]), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker2, ProductionCrewAttendance.Absent)]), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1)], shiftNo: 3), default)));

        var crewA = new[] { Emp(org.Baker1), Emp(org.Baker2, ProductionCrewAttendance.Absent), Emp(org.Packer, replaces: 1) };
        var a1 = await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, crewA), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1)]), default)));

        // Та же смена цеха по другому заданию — не пересечение; повтор с тем же ключом — та же смена.
        var key = Guid.NewGuid();
        var b1 = await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderB, [Emp(org.Baker1)], key: key), default));
        Assert.Equal(b1, await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderB, [Emp(org.Baker1)], key: key), default)));
        var slots = (await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenFormAsync(c, org.Shop.Id, today, default))).Slots;
        Assert.Equal(1, Assert.Single(slots).ShiftNo);

        // Пересекающаяся смена другого цеха (08:00–20:00): мастер не может, начальник — только с причиной; причина записана в составе.
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            As(org.Master2, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderC, [Emp(org.Baker1)], department: org.Other.Id), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(planner, PlannerPerms, (sp, c) =>
            Crew(sp).OpenAsync(c, Open(org, org.OrderC, [Emp(org.Baker1)], org.Master2.Id, department: org.Other.Id), default)));
        var busy = await As(planner, PlannerPerms, (sp, c) =>
            Crew(sp).CandidatesAsync(c, new ShiftCandidateQuery(org.Other.Id, today, 1, null, null, org.OrderC, null, "Пекарь Первый " + org.S), default));
        Assert.Contains(busy.Items.Single().Busy!.ShiftId, new[] { a1, b1 });
        // Руководитель другого цеха — тоже мастер цеха: ему «смена открыта»; назначенному мастеру — «вы назначены»; открывшему — ничего.
        var head = new User { Login = $"sc-head-{org.S}", FullName = $"Руководитель другого цеха {org.S}", DepartmentId = org.Other.Id };
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            db.Users.Add(head);
            db.WorkDepartmentHeads.Add(new WorkDepartmentHead { DepartmentId = org.Other.Id, UserId = head.Id });
            await db.SaveChangesAsync();
        }

        var c1 = await As(planner, PlannerPerms, (sp, c) =>
            Crew(sp).OpenAsync(c, Open(org, org.OrderC, [Emp(org.Baker1)], org.Master2.Id, overlap: "Помогает в цехе другом два часа", department: org.Other.Id), default));
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var row = await db.ProductionShiftCrew.AsNoTracking().SingleAsync(x => x.ShiftId == c1);
            Assert.Equal(("Помогает в цехе другом два часа", planner.Id), (row.OverlapReason, row.OverlapApprovedById));
            var number = await db.ProductionShifts.AsNoTracking().Where(x => x.Id == c1).Select(x => x.Number).SingleAsync();
            var opened = $"Смена {number} открыта: {org.Other.Name}";
            Assert.True(await db.UserNotifications.AnyAsync(n => n.RecipientId == org.Master2.Id && n.Kind == UserNotificationKind.ProductionShift
                                                                 && n.Title == $"Вы назначены мастером смены {number}"));
            var note = await db.UserNotifications.AsNoTracking().SingleAsync(n => n.RecipientId == head.Id && n.Title == opened);
            Assert.Equal(UserNotificationKind.ProductionShift, note.Kind);
            Assert.Contains("состав 1: на месте 1, отсутствуют 0", note.Body);
            Assert.False(await db.UserNotifications.AnyAsync(n => (n.RecipientId == org.Master2.Id || n.RecipientId == planner.Id) && n.Title == opened));
        }

        // Состав: ведёт мастер; чужой мастер — нет; повтор и снятие отсутствия у заменённого — конфликт.
        var d = await As(master, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default));
        var ops = d.Ops!;
        var absent = ops.Crew.Single(x => x.EmployeeId == org.Baker2.Id);
        Assert.Equal(("Упаковщик Verifix " + org.S, true), (absent.ReplacedByName, ops.CanCrew));
        Assert.Equal((2, 1, 0), (ops.Summary.Present, ops.Summary.Absent, ops.Summary.Unchecked));
        Assert.Equal(org.Shop.Id, ops.DepartmentId);
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            Do(org.Master2, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, a1, new ShiftCrewAddInput(null, org.Outsider.Id, ProductionCrewAttendance.Present), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            Do(master, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, a1, new ShiftCrewAddInput(null, org.Staffer.Id, ProductionCrewAttendance.Present), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            Do(master, EmployeePerms, (sp, c) => Crew(sp).UpdateCrewAsync(c, a1, absent.Id, new ShiftCrewUpdateInput(ProductionCrewAttendance.Present), default)));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(master, EmployeePerms, (sp, c) => Crew(sp).RemoveCrewAsync(c, a1, absent.Id, default)));
        // В состав — только сотрудники Verifix производства: пользователь без Verifix — нет; подсобник другого цеха — да.
        var noVerifix = await Assert.ThrowsAsync<FieldValidationException>(() =>
            Do(master, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, a1, new ShiftCrewAddInput(null, org.Operator.Id), default)));
        Assert.Contains("нет среди сотрудников Verifix", noVerifix.Message);
        await Do(master, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, a1, new ShiftCrewAddInput(org.Helper.Id, null), default));

        // Смотрят смену её цех и начальник; посторонний и мастер другого цеха — нет; в журнале мастера — только его цех.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Outsider, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(org.Master2, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default)));
        var list = await As(master, EmployeePerms, (sp, c) => Shifts(sp).SearchAsync(c, new ProductionShiftSearch(Search: org.S), default));
        Assert.Equal(new[] { a1, b1 }.Order(), list.Items.Select(x => x.Id).Order());
        Assert.True(list.CanOpen && !list.CanCreate);
        Assert.True(list.Items.All(x => x.Opened && x.MasterName == master.FullName));

        // Простои: оператор может; вне времени смены и «другое» без описания — ошибка.
        var start = ops.StartsAt!.Value;
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            Do(org.Operator, OperatorPerms, (sp, c) => Crew(sp).AddDowntimeAsync(c, a1, new ShiftDowntimeInput(start.AddHours(-1), 30, ProductionDowntimeReason.Equipment), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            Do(org.Operator, OperatorPerms, (sp, c) => Crew(sp).AddDowntimeAsync(c, a1, new ShiftDowntimeInput(start.AddHours(1), 30, ProductionDowntimeReason.Other), default)));
        await Do(org.Operator, OperatorPerms, (sp, c) => Crew(sp).AddDowntimeAsync(c, a1, new ShiftDowntimeInput(start.AddHours(1), 30, ProductionDowntimeReason.Equipment), default));

        // Закрыть пока нельзя: явка нового человека, отходы, сырьё, комментарий; оператор открытую смену не закрывает.
        d = await As(master, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default));
        Assert.False(d.Can.Close);
        Assert.Contains("Внесите отходы смены, кг (0 — если не было).", d.Problems);
        Assert.Contains("Состав смены: не проверена явка — 1.", d.Problems);
        var newcomer = d.Ops!.Crew.Single(x => x.EmployeeId == org.Helper.Id);
        await Do(master, EmployeePerms, (sp, c) => Crew(sp).UpdateCrewAsync(c, a1, newcomer.Id, new ShiftCrewUpdateInput(ProductionCrewAttendance.Late, "Пробки"), default));
        await As(master, EmployeePerms, (sp, c) => Shifts(sp).SaveAsync(c, a1, new ProductionShiftInput(today.AddDays(1), 2, "Линия 1", planner.Id, 90, null, null, "Без замечаний",
            null, null, null, [new ProductionShiftMaterialInput(org.Flour, ProductionShiftMaterialKind.Weighed, 55)], d.Version, null, 1.5m, false), default));
        d = await As(master, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default));
        Assert.Equal((today, 1, master.Id), (d.ShiftDate, d.ShiftNo, d.SupervisorId!.Value));
        Assert.Empty(d.Problems);
        Assert.True(d.Can.Close);
        Assert.Equal((55m, 55m, 90m), (d.Ops!.Summary.Raw.Single().ThisShift, d.Ops.Summary.Raw.Single().Used, d.Ops.Summary.PlanPercent!.Value));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.Operator, OperatorPerms, (sp, c) => Shifts(sp).CloseAsync(c, a1, default)));
        await Do(master, EmployeePerms, (sp, c) => Shifts(sp).CloseAsync(c, a1, default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(master, EmployeePerms, (sp, c) => Shifts(sp).CloseAsync(c, a1, default)));
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            Do(master, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, a1, new ShiftCrewAddInput(org.Baker2.Id, null, ProductionCrewAttendance.Present), default)));
        d = await As(planner, PlannerPerms, (sp, c) => Shifts(sp).GetAsync(c, a1, default));
        Assert.Equal((ProductionShiftStatus.Closed, true, 30), (d.Status, d.Ops!.Frozen, d.Ops.Summary.DowntimeMinutes));
        Assert.NotNull(d.Ops.Summary.At);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            // Закрыта: начальнику — «ждёт утверждения» (плана смены нет — недобор не считается), вид — смены производства; закрывшему мастеру — нет.
            var closed = await db.UserNotifications.AsNoTracking().SingleAsync(n => n.RecipientId == planner.Id && n.Title == $"Смена {d.Number} закрыта — ждёт утверждения");
            Assert.Equal(UserNotificationKind.ProductionShift, closed.Kind);
            Assert.Contains("годный выход 90 кг", closed.Body);
            Assert.False(await db.UserNotifications.AnyAsync(n => n.RecipientId == master.Id && n.Title.Contains(d.Number + " закрыта")));
            Assert.NotNull((await db.ProductionShifts.AsNoTracking().SingleAsync(x => x.Id == a1)).Report);
        }

        // Вернуть свою закрытую смену — только с причиной; утвердить — начальник; корректировка копирует состав, замену и простои.
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(master, EmployeePerms, (sp, c) => Shifts(sp).ReturnAsync(c, a1, null, default)));
        await Do(planner, PlannerPerms, (sp, c) => Shifts(sp).ApproveAsync(c, a1, default));
        var fix = await As(master, EmployeePerms, (sp, c) => Shifts(sp).CorrectAsync(c, a1, default));
        var copy = await As(master, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, fix, default));
        Assert.Equal((ProductionShiftKind.Correction, 4, 1), (copy.Kind, copy.Ops!.Crew.Count, copy.Ops.Downtimes.Count));
        Assert.Equal(org.Packer.Id, copy.Ops.Crew.Single(x => x.ReplacesName == "Пекарь Второй " + org.S).EmployeeId);
        Assert.False(copy.Ops.Frozen);

        // Мастера меняет начальник производства с причиной; новый мастер видит, ведёт и закрывает смену, прежний — больше не закрывает.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(master, EmployeePerms, (sp, c) => Crew(sp).SetMasterAsync(c, b1, new ShiftMasterInput(org.Staffer.Id, "Болен"), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(planner, PlannerPerms, (sp, c) => Crew(sp).SetMasterAsync(c, b1, new ShiftMasterInput(org.Staffer.Id, null), default)));
        // Человек из состава смены видит «Смены» (свои смены — этап 11), но чужую смену не ведёт.
        Assert.True(await As(org.Staffer, EmployeePerms, (sp, c) => Shifts(sp).OpensAsync(c, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(org.Staffer, EmployeePerms, (sp, c) => Shifts(sp).CancelAsync(c, b1, "не его смена", default)));
        await Do(planner, PlannerPerms, (sp, c) => Crew(sp).SetMasterAsync(c, b1, new ShiftMasterInput(org.Staffer.Id, "Основной мастер заболел"), default));
        Assert.True(await As(org.Staffer, EmployeePerms, (sp, c) => Shifts(sp).OpensAsync(c, default)));
        var byNew = await As(org.Staffer, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, b1, default));
        Assert.Equal((org.Staffer.Id, true, true), (byNew.SupervisorId!.Value, byNew.Can.Edit, byNew.Ops!.CanCrew));
        var byOld = await As(master, EmployeePerms, (sp, c) => Shifts(sp).GetAsync(c, b1, default));
        Assert.False(byOld.Can.Edit || byOld.Ops!.CanCrew);
        Assert.Contains(byOld.History, e => e.Action == "master" && e.Comment == "Основной мастер заболел");
    }

    [PostgresFact]
    public async Task Crew_is_picked_only_from_production_verifix_employees()
    {
        var org = await SeedAsync();
        var (planner, master) = (org.Planner, org.Master);
        var today = FieldClock.Today;
        var plans = (IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();
        ShiftCandidateQuery Query(string? search = null, int? count = null) => new(org.Shop.Id, today, 1, null, null, org.OrderA, null, search, count);
        ShiftCrewPick Emp(HrEmployee e) => new(e.Id, null, ProductionCrewAttendance.Present);

        // Кандидаты: только работающие сотрудники Verifix производства — свой цех первым, подсобник другого цеха с названием подразделения;
        // ни пользователей без Verifix, ни бухгалтера, ни наладчика из ещё не привязанного «Производства».
        var list = await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query(), default));
        Assert.True(list.WorkshopLinked && list.ProductionLinked);
        Assert.All(list.Items, x => Assert.NotNull(x.EmployeeId));
        Assert.DoesNotContain(list.Items, x => x.UserId == org.Operator.Id || x.UserId == master.Id || x.UserId == planner.Id);
        Assert.DoesNotContain(list.Items, x => x.EmployeeId == org.Clerk.Id || x.EmployeeId == org.Liner.Id);
        var helper = Assert.Single(list.Items, x => x.EmployeeId == org.Helper.Id);
        Assert.Equal((false, $"Участок другого цеха {org.S}"), (helper.InWorkshop, helper.Division));
        var order = list.Items.Select(x => x.EmployeeId).ToList();
        Assert.True(order.IndexOf(org.Baker1.Id) < order.IndexOf(org.Helper.Id));

        // Поиск — только среди работников производства.
        Assert.Empty((await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query("Бухгалтер Verifix " + org.S), default))).Items);
        Assert.Empty((await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query(org.Operator.FullName), default))).Items);
        var found = await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query("подсобник другого цеха " + org.S), default));
        Assert.Equal(org.Helper.Id, Assert.Single(found.Items).EmployeeId);

        // Автоподбор берёт людей цеха; из других подразделений производства — только тех, кто работал в цехе (подсобник не работал).
        var auto = await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query(count: 10), default));
        Assert.Contains(auto.Items, x => x.Suggested && x.EmployeeId == org.Baker1.Id);
        Assert.DoesNotContain(auto.Items, x => x.Suggested && !x.InWorkshop);

        // Открытие: бухгалтер (по Verifix не в производстве), его пользователь и наладчик непривязанного «Производства» — ошибка с объяснением.
        var clerk = await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1), Emp(org.Clerk)]), default)));
        Assert.Contains("не в производстве", clerk.Message);
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, EmployeePerms, (sp, c) =>
            Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1), new ShiftCrewPick(null, org.Outsider.Id, ProductionCrewAttendance.Present)]), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Liner)]), default)));

        // Привязать подразделения ко всему «Производству» — только начальник производства; отдел не из производства и подразделение цеха — нет.
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            As(master, EmployeePerms, (sp, c) => plans(sp).SaveProductionDivisionsAsync(c, new ProductionDivisionsInput([org.Root]), default)));
        var foreign = await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => plans(sp).SaveProductionDivisionsAsync(c, new ProductionDivisionsInput([org.Root, org.Accounting]), default)));
        Assert.Contains($"«Бухгалтерия {org.S}»", foreign.Message);
        var taken = await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(planner, PlannerPerms, (sp, c) => plans(sp).SaveProductionDivisionsAsync(c, new ProductionDivisionsInput([org.Baker1.DivisionId!.Value]), default)));
        Assert.Contains("и так в производстве", taken.Message);

        // Корневое «Производство» привязано: его участок — в производстве, наладчик — в подборе и в смене; бухгалтерия внутри него привязана к
        // своему отделу — бухгалтера по-прежнему нет.
        var before = (await As(planner, PlannerPerms, (sp, c) => plans(sp).WorkshopsAsync(c, default))).ProductionEmployees!.Value;
        var dir = await As(planner, PlannerPerms, (sp, c) => plans(sp).SaveProductionDivisionsAsync(c, new ProductionDivisionsInput([org.Root]), default));
        Assert.Equal([org.Root], dir.ProductionDivisionIds!);
        Assert.Equal(before + 1, dir.ProductionEmployees);
        var liner = Assert.Single((await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query("наладчик линии " + org.S), default))).Items);
        Assert.Equal((org.Liner.Id, false, $"Наладка {org.S}"), (liner.EmployeeId, liner.InWorkshop, liner.Division));
        Assert.Empty((await As(master, EmployeePerms, (sp, c) => Crew(sp).CandidatesAsync(c, Query("Бухгалтер Verifix " + org.S), default))).Items);
        var shift = await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenAsync(c, Open(org, org.OrderA, [Emp(org.Baker1), Emp(org.Liner)]), default));
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            Assert.True(await db.ProcurementAuditLogs.AnyAsync(l => l.Text == $"Работники производства в Verifix: подразделения отдела «Производство» — Производство {org.S}"));
            // Прежняя запись состава без сотрудника Verifix (до этого правила) остаётся в смене, но «подставить состав» её не берёт.
            db.ProductionShiftCrew.Add(new ProductionShiftCrewMember
            {
                ShiftId = shift, UserId = org.Operator.Id, Name = org.Operator.FullName, Attendance = ProductionCrewAttendance.Present, AddedById = master.Id,
            });
            await db.SaveChangesAsync();
        }

        var slot = Assert.Single((await As(master, EmployeePerms, (sp, c) => Crew(sp).OpenFormAsync(c, org.Shop.Id, today, default))).Slots);
        Assert.Equal(new[] { org.Baker1.Id, org.Liner.Id }.Order(), slot.Crew.Select(x => x.EmployeeId!.Value).Order());

        // Привязку сняли — наладчик снова не в производстве.
        dir = await As(planner, PlannerPerms, (sp, c) => plans(sp).SaveProductionDivisionsAsync(c, new ProductionDivisionsInput([]), default));
        Assert.Empty(dir.ProductionDivisionIds!);
        Assert.Equal(before, dir.ProductionEmployees);
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            Do(master, EmployeePerms, (sp, c) => Crew(sp).AddCrewAsync(c, shift, new ShiftCrewAddInput(org.Liner.Id, null, ProductionCrewAttendance.Present), default)));
    }
}
