using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Hr;
using OneBase.Domain.Identity;
using OneBase.Domain.Production;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>«Настройки производства → Цехи» (17.12): название цеха, ключ сравнения названий, сотрудники Verifix цеха — чистые правила.</summary>
public class ProductionSettingsRulesTests
{
    [Fact]
    public void Workshop_name_is_trimmed_and_checked()
    {
        Assert.Equal("Цех вафель", ProductionPlanRules.WorkshopName("  Цех   вафель "));
        Assert.Equal("Назовите цех.", Assert.Throws<FieldValidationException>(() => ProductionPlanRules.WorkshopName("  ")).Message);
        Assert.Throws<FieldValidationException>(() => ProductionPlanRules.WorkshopName("Ц"));
        Assert.Throws<FieldValidationException>(() => ProductionPlanRules.WorkshopName(new string('ц', ProductionPlanRules.MaxWorkshopName + 1)));
        // Названия сравниваются без регистра, лишних пробелов и с «ё» как «е».
        Assert.Equal(ProductionPlanRules.NameKey("Цех  Пирожных"), ProductionPlanRules.NameKey("цех пирожных"));
        Assert.Equal(ProductionPlanRules.NameKey("Цех ёлочек"), ProductionPlanRules.NameKey("Цех елочек"));
        Assert.NotEqual(ProductionPlanRules.NameKey("Цех Кекс"), ProductionPlanRules.NameKey("Цех Кексы"));
    }

    [Fact]
    public void Verifix_employees_of_a_workshop_count_children_once()
    {
        var divisions = new List<PlanDivision>
        {
            new(1, "Кексы", null, "tseh-keks", "Цех Кекс", 3),
            new(2, "Кексы — линия 2", 1, null, null, 2),
            new(3, "Кексы — упаковка", 2, null, null, 4),
            new(4, "Печенье", null, null, null, 7),
        };
        Assert.Equal(9, ProductionPlanRules.VerifixEmployees(divisions, [1]));
        Assert.Equal(9, ProductionPlanRules.VerifixEmployees(divisions, [1, 2]));
        Assert.Equal(16, ProductionPlanRules.VerifixEmployees(divisions, [1, 4]));
        Assert.Equal(0, ProductionPlanRules.VerifixEmployees(divisions, []));
    }
}

/// <summary>
/// «Настройки → Отделы → Производство → Цехи» на настоящем PostgreSQL: новый цех — новый отдел, название цеха, подразделения Verifix цеха,
/// кто открывает настройки производства.
/// </summary>
public class ProductionSettingsDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Planner = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];
    private static readonly string[] Production = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];

    private async Task<T> As<T>(User user, string[] permissions, Func<ProductionPlanService, ProcurementContext, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        var ctx = await scope.ServiceProvider.GetRequiredService<ProcurementRequestService>().ContextAsync(user.Id, permissions.ToHashSet(), CancellationToken.None);
        return await act(scope.ServiceProvider.GetRequiredService<ProductionPlanService>(), ctx);
    }

    private async Task<(string S, User Boss, Department A, Department B, Department Office)> SeedAsync()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var (a, b, office) = (new Department { Code = $"ps-a-{s}", Name = $"Цех кексов {s}" }, new Department { Code = $"ps-b-{s}", Name = $"Цех печенья {s}" },
            new Department { Code = $"ps-office-{s}", Name = $"Бухгалтерия {s}" });
        var boss = new User { Login = $"ps-boss-{s}", FullName = $"Начальник {s}", Department = a };
        db.AddRange(a, b, office, boss, new ProductionWorkshop { Department = a }, new ProductionWorkshop { Department = b });
        await db.SaveChangesAsync();
        return (s, boss, a, b, office);
    }

    private static WorkshopInput Same(WorkshopView w, string? name = null, IReadOnlyList<long>? divisions = null) =>
        new(true, w.WorkDays, w.ShiftsPerDay, w.Masters.Select(m => m.Id).ToList(), w.FirstShiftStart, w.ShiftHours, null, name, divisions);

    [Fact]
    public async Task New_workshop_is_a_new_department_and_only_the_production_head_creates_and_renames_it()
    {
        var (s, boss, a, b, _) = await SeedAsync();

        // Новый цех: отдел с кодом латиницей и действующий цех в нём — пн–сб, две смены с 08:00.
        var created = await As(boss, Planner, (p, c) => p.CreateWorkshopAsync(c, new WorkshopCreateInput($"  Цех   вафель {s} "), default));
        var shop = created.Directory.Items.Single(w => w.DepartmentId == created.DepartmentId);
        Assert.Equal($"Цех вафель {s}", shop.Name);
        Assert.Equal($"tseh-vafel-{s}", shop.Code);
        Assert.True(shop.IsWorkshop && shop.IsActive);
        Assert.Equal([1, 2, 3, 4, 5, 6], shop.WorkDays);
        Assert.Equal(2, shop.ShiftsPerDay);
        Assert.Equal("08:00", shop.FirstShiftStart);

        // То же название (другой регистр, пробелы) — отказ: такой отдел уже есть, его отмечают цехом.
        var twice = await Assert.ThrowsAsync<FieldConflictException>(() => As(boss, Planner, (p, c) => p.CreateWorkshopAsync(c, new WorkshopCreateInput($"цех ВАФЕЛЬ {s}"), default)));
        Assert.Contains("уже есть", twice.Message);
        // Без права «План производства» цех не создать.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(boss, Production, (p, c) => p.CreateWorkshopAsync(c, new WorkshopCreateInput($"Цех пряников {s}"), default)));

        // Переименование: название отдела меняется, в истории цеха — «переименован»; чужое название — отказ.
        var dir = await As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, created.DepartmentId, Same(shop, $"Цех вафель и трубочек {s}"), default));
        Assert.Equal($"Цех вафель и трубочек {s}", dir.Items.Single(w => w.DepartmentId == created.DepartmentId).Name);
        await Assert.ThrowsAsync<FieldConflictException>(() =>
            As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, created.DepartmentId, Same(shop, b.Name.ToUpperInvariant()), default)));

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            Assert.Equal($"Цех вафель и трубочек {s}", await db.Departments.Where(d => d.Id == created.DepartmentId).Select(d => d.Name).SingleAsync());
            var workshopId = await db.ProductionWorkshops.Where(w => w.DepartmentId == created.DepartmentId).Select(w => w.Id).SingleAsync();
            var history = await db.ProcurementAuditLogs.Where(l => l.DocId == workshopId).OrderBy(l => l.CreatedAt).Select(l => l.Text).ToListAsync();
            Assert.StartsWith($"Создан цех «Цех вафель {s}» (новый отдел tseh-vafel-{s})", history[0]);
            Assert.Contains($"Цех «Цех вафель {s}» переименован в «Цех вафель и трубочек {s}»", history[1]);
        }

        // Основной отдел компании здесь не переименовывается (проверка — до сохранения: базу не меняет).
        Guid main;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            main = await db.Departments.Where(d => d.Code == "production").Select(d => d.Id).FirstOrDefaultAsync();
            if (main == Guid.Empty)
            {
                var production = new Department { Code = "production", Name = "Производство" };
                db.Departments.Add(production);
                await db.SaveChangesAsync();
                main = production.Id;
            }
        }

        var renameMain = await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, main, new WorkshopInput(true, [1, 2, 3, 4, 5], 1, [], Name: $"Завод {s}"), default)));
        Assert.Equal("Основные отделы компании здесь не переименовываются.", renameMain.Message);
        Assert.Equal(a.Name, (await As(boss, Planner, (p, c) => p.WorkshopsAsync(c, default))).Items.Single(w => w.DepartmentId == a.Id).Name);
    }

    [Fact]
    public async Task Verifix_divisions_bind_to_a_workshop_but_other_departments_keep_theirs()
    {
        var (s, boss, a, b, office) = await SeedAsync();
        var id = Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000);
        var (root, child, foreign, other) = (id, id + 1, id + 2, id + 3);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            HrReference Division(long vid, string name, long? parent, string? code) =>
                new() { Kind = HrReferenceKinds.Division, VerifixId = vid, Name = $"{name} {s}", ParentId = parent, DepartmentCode = code, State = "A" };
            db.HrReferences.AddRange(Division(root, "Кексы", null, null), Division(child, "Кексы — линия 2", root, null), Division(foreign, "Бухгалтерия", null, office.Code),
                Division(other, "Печенье", null, b.Code));
            HrEmployee Worker(long vid, long division, string status = HrEmployeeStatus.Working) =>
                new() { VerifixId = vid, FirstName = "Работник", FullName = $"Работник {vid}", Status = status, DivisionId = division };
            db.HrEmployees.AddRange(Worker(id + 10, root), Worker(id + 11, root), Worker(id + 12, child), Worker(id + 13, child, HrEmployeeStatus.Dismissed),
                Worker(id + 14, other));
            await db.SaveChangesAsync();
        }

        var start = (await As(boss, Planner, (p, c) => p.WorkshopsAsync(c, default))).Items.Single(w => w.DepartmentId == a.Id);
        var dir = await As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, a.Id, Same(start, divisions: [root]), default));
        var shop = dir.Items.Single(w => w.DepartmentId == a.Id);
        Assert.Equal([root], shop.DivisionIds);
        // Работающие в подразделении и дочернем, уволенный — нет.
        Assert.Equal(3, shop.VerifixEmployees);
        Assert.Equal(office.Name, dir.Divisions!.Single(d => d.Id == foreign).DepartmentName);

        // Подразделение отдела не из производства не забрать — его перепривязывают в настройках Verifix.
        var taken = await Assert.ThrowsAsync<FieldValidationException>(() =>
            As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, a.Id, Same(shop, divisions: [root, foreign]), default)));
        Assert.Contains("перепривязать его можно в настройках Verifix", taken.Message);

        // У другого цеха — можно: подразделение переходит, снятое отвязывается.
        dir = await As(boss, Planner, (p, c) => p.SaveWorkshopAsync(c, a.Id, Same(shop, divisions: [other]), default));
        Assert.Equal([other], dir.Items.Single(w => w.DepartmentId == a.Id).DivisionIds);
        Assert.Empty(dir.Items.Single(w => w.DepartmentId == b.Id).DivisionIds!);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var codes = await db.HrReferences.Where(r => r.Kind == HrReferenceKinds.Division && r.VerifixId >= root && r.VerifixId <= other)
                .ToDictionaryAsync(r => r.VerifixId, r => r.DepartmentCode);
            Assert.Null(codes[root]);
            Assert.Equal(office.Code, codes[foreign]);
            Assert.Equal(a.Code, codes[other]);
        }

        // Мастер и остальные справочник видят без подразделений Verifix: они — только начальнику производства.
        var view = await As(boss, Production, (p, c) => p.WorkshopsAsync(c, default));
        Assert.Null(view.Divisions);
        Assert.False(view.CanEdit);
    }

    [Fact]
    public async Task Production_settings_open_for_the_head_the_waste_norms_right_and_the_users_admin()
    {
        var (_, boss, _, _, _) = await SeedAsync();
        Assert.True(await As(boss, Planner, (p, c) => p.SettingsOpensAsync(c, default)));
        Assert.True(await As(boss, [Permissions.ProductionWasteNorms], (p, c) => p.SettingsOpensAsync(c, default)));
        Assert.True(await As(boss, [Permissions.UsersManage], (p, c) => p.SettingsOpensAsync(c, default)));
        Assert.False(await As(boss, Production, (p, c) => p.SettingsOpensAsync(c, default)));
    }
}
