using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Production;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>Правила отходов без базы: перевод выпуска в единицу категории, допустимое количество, превышение, вес отходов.</summary>
public class ProductionWasteRulesTests
{
    [Fact]
    public void Output_is_converted_to_the_category_unit_and_the_allowed_quantity_follows_the_basis()
    {
        Assert.Equal(950m, ProductionWasteRules.OutputIn("кг", 950, "кг", null));
        Assert.Equal(400m, ProductionWasteRules.OutputIn("кг", 800, "шт", 0.5m));
        Assert.Null(ProductionWasteRules.OutputIn("кг", 800, "шт", null));
        Assert.Equal(950_000m, ProductionWasteRules.OutputIn("г", 950, "кг", null));
        Assert.Null(ProductionWasteRules.OutputIn("л", 950, "кг", null));
        Assert.Equal(800m, ProductionWasteRules.OutputIn("шт", 800, "шт", null));
        Assert.Null(ProductionWasteRules.OutputIn("кг", null, "кг", null));

        Assert.Equal(14.25m, ProductionWasteRules.Allowed(ProductionWasteBasis.Percent, 1.5m, "кг", 950, "кг", null));
        Assert.Equal(10m, ProductionWasteRules.Allowed(ProductionWasteBasis.PerShift, 10, "шт", null, "кг", null));
        Assert.Null(ProductionWasteRules.Allowed(ProductionWasteBasis.Percent, 2, "л", 950, "кг", null));
        Assert.True(ProductionWasteRules.Exceeded(14.26m, 14.25m));
        Assert.False(ProductionWasteRules.Exceeded(14.25m, 14.25m));
        Assert.False(ProductionWasteRules.Exceeded(500, null));
        Assert.Equal((1.5m, (decimal?)null, 2000m), (ProductionWasteRules.Kg(1500, "г")!.Value, ProductionWasteRules.Kg(3, "шт"), ProductionWasteRules.Kg(2, "т")!.Value));
        Assert.Equal("1,5 % от годного выпуска", ProductionWasteRules.NormText(ProductionWasteBasis.Percent, 1.5m, "кг"));
        Assert.Equal("10 шт на смену", ProductionWasteRules.NormText(ProductionWasteBasis.PerShift, 10, "шт"));
    }
}

/// <summary>
/// Отходы по цехам (этап 8) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): у цеха свои категории и нормативы; меняют
/// их только начальник производства и уполномоченный; история изменений; мастер вносит факт в смене; превышение — предупреждение, без
/// объяснения смена не закрывается, при закрытии — уведомление начальнику и ответственному за категорию; журнал факта.
/// </summary>
public class ProductionWasteDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Technologist = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] Master = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];
    private static readonly string[] Operator = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionOperate];
    private static readonly string[] Keeper = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];
    private static readonly string[] Boss = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionPlan];
    private static readonly string[] Normer = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionWasteNorms];
    private static readonly string[] Floor = [Permissions.ProcurementRequest];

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

    private static ProductionShiftService Shifts(IServiceProvider sp) => sp.GetRequiredService<ProductionShiftService>();
    private static ProductionWasteService Waste(IServiceProvider sp) => sp.GetRequiredService<ProductionWasteService>();

    private async Task<int> NotesAsync(User user)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.CountAsync(n => n.RecipientId == user.Id && n.Kind == UserNotificationKind.ProductionWaste && n.Title.StartsWith("Отходы выше нормы"));
    }

    private static ProductionShiftInput Input(ProductionShiftDetail d, Guid supervisor, params ProductionShiftWasteInput[] wastes) =>
        new(d.ShiftDate, d.ShiftNo, "Линия 1", supervisor, 950, null, null, null, [], [new(1, true)], [], [], d.Version, Wastes: wastes);

    [PostgresFact]
    public async Task Each_workshop_has_its_own_waste_norms_changed_only_by_authorized_users_and_exceeding_them_needs_an_explanation_and_notifies_the_head()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        User tech, master, op, keeper, floor, boss, normer, owner, worker;
        Guid shopId, otherShopId, raw, central;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var shop = new Department { Code = $"wst-{s}", Name = $"Цех отходов {s}" };
            var other = new Department { Code = $"wso-{s}", Name = $"Другой цех {s}" };
            User Person(string login, string name, Department? d = null) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = d ?? shop };
            (tech, master, op, keeper, floor) = (Person("ws-tech", "Технолог"), Person("ws-mst", "Мастер задания"), Person("ws-op", "Оператор"), Person("ws-kpr", "Кладовщик"),
                Person("ws-floor", "Мастер смены"));
            (boss, normer, owner, worker) = (Person("ws-boss", "Начальник производства"), Person("ws-norm", "Нормировщик"), Person("ws-own", "Ответственный за обрезь"),
                Person("ws-wrk", "Работник", other));
            var bossRole = new Role { Name = $"Начальник отходов {s}" };
            bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
            boss.Roles.Add(new UserRole { Role = bossRole });
            db.Departments.AddRange(shop, other);
            db.Roles.Add(bossRole);
            db.Users.AddRange(tech, master, op, keeper, floor, boss, normer, owner, worker);
            db.ProductionWorkshops.AddRange(new ProductionWorkshop { Department = shop }, new ProductionWorkshop { Department = other });
            await db.SaveChangesAsync();
            (shopId, otherShopId) = (shop.Id, other.Id);
            raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
        }

        // Нормативы: технолог без права — нет; уполномоченный и начальник производства — да; проверки ввода; история «было → стало».
        WasteCategoryInput Cat(Guid dep, string name, string unit, ProductionWasteBasis basis, decimal norm, Guid? responsible = null, bool active = true, string? comment = null,
            uint? version = null) => new(dep, name, unit, basis, norm, responsible, active, comment, version);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(tech, Technologist, (sp, c) => Waste(sp).SaveCategoryAsync(c, null,
            Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 2), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, null,
            Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 150), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, null,
            Cat(shopId, "Обрезь", "мешок", ProductionWasteBasis.PerShift, 2), default)));
        var trim = await As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, null, Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 2, owner.Id), default));
        var pack = await As(boss, Boss, (sp, c) => Waste(sp).SaveCategoryAsync(c, null, Cat(shopId, "Упаковка", "шт", ProductionWasteBasis.PerShift, 10), default));
        var foreign = await As(boss, Boss, (sp, c) => Waste(sp).SaveCategoryAsync(c, null, Cat(otherShopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 5), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(boss, Boss, (sp, c) => Waste(sp).SaveCategoryAsync(c, null,
            Cat(shopId, "обрезь", "кг", ProductionWasteBasis.Percent, 1), default)));
        var dir = await As(normer, Normer, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default));
        var shopView = dir.Workshops.Single(w => w.DepartmentId == shopId);
        Assert.True(dir.CanEdit);
        Assert.Equal(["Обрезь", "Упаковка"], shopView.Categories.Select(c => c.Name));
        Assert.Equal(5m, dir.Workshops.Single(w => w.DepartmentId == otherShopId).Categories.Single().Norm);
        var trimView = shopView.Categories.Single(c => c.Id == trim);
        await As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, trim,
            Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 1.5m, owner.Id, comment: "Новый нож", version: trimView.Version), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, trim,
            Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 1, owner.Id, version: trimView.Version), default)));
        shopView = (await As(boss, Boss, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default))).Workshops.Single(w => w.DepartmentId == shopId);
        Assert.Equal(["waste-category-changed", "waste-category-added", "waste-category-added"], shopView.History.Select(h => h.Action));
        Assert.Contains("норматив 2 % от годного выпуска → 1,5 % от годного выпуска", shopView.History[0].Text);
        Assert.Equal("Новый нож", shopView.History[0].Comment);
        // Сохранение без изменений не пишет историю.
        await As(normer, Normer, (sp, c) => Waste(sp).SaveCategoryAsync(c, trim, Cat(shopId, " Обрезь ", "кг", ProductionWasteBasis.Percent, 1.5m, owner.Id, comment: "Новый нож",
            version: shopView.Categories.Single(x => x.Id == trim).Version), default));
        Assert.Equal(3, (await As(boss, Boss, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default))).Workshops.Single(w => w.DepartmentId == shopId).History.Count);
        Assert.False((await As(tech, Technologist, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default))).CanEdit);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(worker, Floor, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default)));

        // Смена цеха: категории цеха (не чужого) с нормой; до ввода — проверки «внесите»; превышение — «объясните».
        var flour = await As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"WS-{Guid.NewGuid():N}"[..14], $"Мука {s}", raw, "кг", null, null, 0), default));
        await As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(flour, 2000, 5_000)], "Приход"), default));
        var recipe = await As(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
            new ProductionRecipeInput($"WS-{s}", $"Пряник {s}", null, null, "кг", 1000, null, [new(flour, 1050, StageKey: "form")],
                Stages: [new("form", "Формовка", ProductionStageKind.Other)]), default));
        await Do(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, recipe, default));
        await Do(boss, Boss, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, recipe, default));
        var orders = (IServiceProvider sp) => sp.GetRequiredService<ProductionOrderService>();
        var order = await As(master, Master, (sp, c) => orders(sp).CreateAsync(c, new ProductionOrderInput(recipe, shopId, central, 1000, FieldClock.Today, master.Id, null), default));
        await Do(master, Master, (sp, c) => orders(sp).ReleaseAsync(c, order, default));
        await Do(keeper, Keeper, (sp, c) => orders(sp).IssueAsync(c, order, new([new(flour, 1050)]), default));
        var id = await As(op, Operator, (sp, c) => Shifts(sp).CreateAsync(c, new ProductionShiftCreateInput(order, FieldClock.Today, 1), default));
        var d = await As(op, Operator, (sp, c) => Shifts(sp).GetAsync(c, id, default));
        Assert.Equal(["Обрезь", "Упаковка"], d.Waste!.Rows.Select(r => r.Name));
        Assert.Contains(d.Problems, p => p == "Отходы: внесите «Обрезь», кг (0 — если не было).");
        await Assert.ThrowsAsync<FieldValidationException>(() => As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, floor.Id, new ProductionShiftWasteInput(foreign, 1, null)), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, floor.Id, new ProductionShiftWasteInput(trim, -1, null)), default)));

        // Обрезь 20 кг при норме 1,5 % от 950 кг = 14,25 кг — превышение; упаковка 4 шт при 10 на смену — в норме; вес отходов — только кг.
        await As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, floor.Id, new(trim, 20, null), new(pack, 4, null)), default));
        d = await As(op, Operator, (sp, c) => Shifts(sp).GetAsync(c, id, default));
        var row = d.Waste!.Rows.Single(r => r.CategoryId == trim);
        Assert.Equal((20m, 14.25m, true, $"Ответственный за обрезь {s}"), (row.Quantity!.Value, row.AllowedQty!.Value, row.Exceeded, row.ResponsibleName!));
        Assert.Equal((10m, false), (d.Waste.Rows.Single(r => r.CategoryId == pack).AllowedQty!.Value, d.Waste.Rows.Single(r => r.CategoryId == pack).Exceeded));
        Assert.Contains("Отходы: «Обрезь» выше нормы — объясните превышение.", d.Problems);
        Assert.DoesNotContain(d.Problems, p => p.StartsWith("Отходы: внесите"));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(op, Operator, (sp, c) => Shifts(sp).CloseAsync(c, id, default)));
        using (var scope = fixture.Services.CreateScope())
        {
            Assert.Equal(20m, await scope.ServiceProvider.GetRequiredService<OneBaseDbContext>().ProductionShifts.Where(x => x.Id == id).Select(x => x.WasteKg).SingleAsync());
        }

        // С объяснением — закрывается: история смены, уведомление начальнику и ответственному за категорию (нормировщику — нет).
        await As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, floor.Id, new(trim, 20, "Новая форма, перекос листа"), new(pack, 4, null)), default));
        await Do(op, Operator, (sp, c) => Shifts(sp).CloseAsync(c, id, default));
        d = await As(boss, Boss, (sp, c) => Shifts(sp).GetAsync(c, id, default));
        Assert.Contains(d.History, h => h.Action == "waste-exceeded" && h.Text.Contains("«Обрезь» 20 кг при норме 14,25 кг (1,5 % от годного выпуска)") && h.Comment == "Новая форма, перекос листа");
        Assert.Equal((1, 1, 0, 0), (await NotesAsync(boss), await NotesAsync(owner), await NotesAsync(normer), await NotesAsync(op)));

        // Норматив поменяли после закрытия — закрытая смена показывает норму на момент закрытия.
        trimView = (await As(boss, Boss, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default))).Workshops.Single(w => w.DepartmentId == shopId)
            .Categories.Single(c => c.Id == trim);
        await As(boss, Boss, (sp, c) => Waste(sp).SaveCategoryAsync(c, trim, Cat(shopId, "Обрезь", "кг", ProductionWasteBasis.Percent, 3, owner.Id, version: trimView.Version), default));
        row = (await As(boss, Boss, (sp, c) => Shifts(sp).GetAsync(c, id, default))).Waste!.Rows.Single(r => r.CategoryId == trim);
        Assert.Equal((1.5m, 14.25m, true), (row.Norm, row.AllowedQty!.Value, row.Exceeded));

        // Журнал: факт закрытых смен; «только превышения».
        var journal = (await As(boss, Boss, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, false, default))).Journal.Where(j => j.ShiftId == id).ToList();
        Assert.Equal(["Обрезь", "Упаковка"], journal.Select(j => j.Category));
        Assert.Equal($"Мастер смены {s}", journal[0].ResponsibleName);
        var exceeded = (await As(boss, Boss, (sp, c) => Waste(sp).DirectoryAsync(c, null, null, true, default))).Journal.Where(j => j.ShiftId == id).ToList();
        Assert.Equal("Обрезь", Assert.Single(exceeded).Category);
    }
}
