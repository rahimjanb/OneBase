using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Альтернативное сырьё на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): технолог ведёт альтернативы в карте (проверки,
/// единицы, повтор пары, отключение, история); при нехватке в задании — предложение с допустимым количеством; мастер предлагает (повтор
/// ключа — то же предложение), задание без подтверждения не меняется; отзыв, отклонение с причиной, подтверждение другим технологом —
/// потребность основного меньше, строка альтернативы «вместо»; выдача альтернативы; закрытие — норма основного перенесена на альтернативу,
/// перерасхода нет; уведомления технологам и мастеру; посторонний и кладовщик замену не предлагают.
/// </summary>
public class ProductionAlternativeDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] TechPerms = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] MasterPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];
    private static readonly string[] KeeperPerms = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];
    private static readonly string[] EmployeePerms = [Permissions.ProcurementRequest];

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

    private static ProductionAlternativeService Alt(IServiceProvider sp) => sp.GetRequiredService<ProductionAlternativeService>();

    private static ProductionOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<ProductionOrderService>();

    private async Task<int> NotesAsync(User user, string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.CountAsync(n => n.RecipientId == user.Id && n.Kind == UserNotificationKind.MaterialSubstitution && n.Title.StartsWith(title));
    }

    [PostgresFact]
    public async Task Technologist_keeps_alternatives_master_proposes_and_only_a_confirmed_substitution_changes_the_order()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        User tech, chief, master, keeper, outsider, floor;
        Guid shopId, raw, central;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var shop = new Department { Code = $"alt-{s}", Name = $"Цех замен {s}" };
            User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = shop };
            (tech, chief, master, keeper, outsider, floor) = (Person("al-tech", "Технолог"), Person("al-chief", "Главный технолог"), Person("al-mst", "Мастер"),
                Person("al-kpr", "Кладовщик"), Person("al-out", "Посторонний"), Person("al-flr", "Мастер цеха"));
            // Роль технолога в базе: по ней находят, кому подтверждать замену.
            var techRole = new Role { Name = $"Технолог {s}" };
            techRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionRecipes });
            tech.Roles.Add(new UserRole { Role = techRole });
            chief.Roles.Add(new UserRole { Role = techRole });
            db.Departments.Add(shop);
            db.Roles.Add(techRole);
            db.Users.AddRange(tech, chief, master, keeper, outsider, floor);
            // Мастер цеха без прав «Производства»: видит своё задание и предлагает замену.
            db.ProductionWorkshops.Add(new ProductionWorkshop { Department = shop, Members = [new ProductionWorkshopMember { User = floor }] });
            await db.SaveChangesAsync();
            shopId = shop.Id;
            raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
        }

        Task<Guid> ItemAsync(string name) => As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"AL-{Guid.NewGuid():N}"[..14], $"{name} {s}", raw, "кг", null, null, 0, TracksBatches: false, ShelfLifeDays: 365), default));
        var flour = await ItemAsync("Мука");
        var sugar = await ItemAsync("Сахар");
        var syrup = await ItemAsync("Сироп");
        var other = await ItemAsync("Крахмал");
        var recipeService = (IServiceProvider sp) => sp.GetRequiredService<ProductionRecipeService>();
        var recipe = await As(tech, TechPerms, (sp, c) => recipeService(sp).CreateAsync(c,
            new ProductionRecipeInput($"AL-{s}", $"Пряник {s}", null, $"Пряник {s} (выход)", "кг", 100, null,
                [new ProductionRecipeLineInput(flour, 50), new ProductionRecipeLineInput(sugar, 20)]), default));
        await Do(tech, TechPerms, (sp, c) => recipeService(sp).SubmitAsync(c, recipe, default));
        await Do(chief, TechPerms, (sp, c) => recipeService(sp).ApproveAsync(c, recipe, default));

        // Альтернативы ведёт только технолог; основное — из состава карты; не то же сырьё; единица — из единиц альтернативы; пара — одна.
        var input = new RecipeAlternativeInput(sugar, syrup, 1.1m, "кг", 50, 30, "Не для глазури", "Только при нехватке сахара");
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, MasterPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input, default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input with { MainItemId = other }, default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input with { AltItemId = sugar }, default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input with { UnitCode = "шт" }, default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input with { MaxPercent = 120 }, default)));
        var altId = await As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input, default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, null, input, default)));
        // Коэффициент в граммах: 1 100 г на кг сахара — те же 1,1 кг на складе.
        await As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, altId, input with { Factor = 1100, UnitCode = "г", MaxQty = 30_000 }, default));
        var view = await As(keeper, KeeperPerms, (sp, c) => Alt(sp).RecipeAsync(c, recipe, default));
        var a = view.Items.Single();
        Assert.Equal((1100m, "г", 1.1m, 50m, 30_000m, true, true), (a.Factor, a.UnitCode, a.WarehouseFactor, a.MaxPercent, a.MaxQty!.Value, a.InVersion, a.IsActive));
        Assert.False(view.CanEdit);
        Assert.Equal([flour, sugar], view.Mains.Select(m => m.ItemId));
        Assert.Equal(2, view.History.Count);
        Assert.Contains(view.History, h => h.Text == $"Альтернатива изменена: Сахар {s} → Сироп {s}" && h.Comment!.StartsWith("коэффициент: 1,1 кг → "));
        Assert.Contains(view.History, h => h.Text == $"Добавлена альтернатива: Сахар {s} → Сироп {s}"
                                           && h.Comment == "коэффициент 1 кг = 1,1 кг; до 50 % потребности; не больше 30 кг на задание");

        // Склад: мука 100, сахар 10, сироп 25. Задание на 200 кг: сахара нужно 40, годного 10 — нехватка 30.
        await As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(flour, 100, 5_000), new(sugar, 10, 9_000), new(syrup, 25, 7_000)], "Приход"), default));
        var order = await As(master, MasterPerms, (sp, c) => Orders(sp).CreateAsync(c,
            new ProductionOrderInput(recipe, shopId, central, 200, FieldClock.Today, master.Id, null, Guid.NewGuid()), default));
        var subs = await As(master, MasterPerms, (sp, c) => Alt(sp).OrderAsync(c, order, default));
        Assert.False(subs.Can.Propose); // черновик задания — замен ещё нет
        await Do(master, MasterPerms, (sp, c) => Orders(sp).ReleaseAsync(c, order, default));
        subs = await As(master, MasterPerms, (sp, c) => Alt(sp).OrderAsync(c, order, default));
        var main = subs.Mains.Single();
        // Мастер цеха без прав «Производства» открывает задание своего цеха — без действий склада и производства; посторонний — нет.
        var seen = await As(floor, EmployeePerms, (sp, c) => Orders(sp).GetAsync(c, order, default));
        Assert.False(seen.Can.Issue || seen.Can.Complete || seen.Can.Cancel || seen.Can.Edit);
        Assert.True((await As(floor, EmployeePerms, (sp, c) => Alt(sp).OrderAsync(c, order, default))).Can.Propose);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, EmployeePerms, (sp, c) => Orders(sp).GetAsync(c, order, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, EmployeePerms, (sp, c) => Alt(sp).OrderAsync(c, order, default)));
        var option = main.Alternatives.Single();
        // Допустимо 20 (50 % от 40); сиропа свободно 25 — предложение: 20 кг сахара → 22 кг сиропа.
        Assert.Equal((40m, 40m, 10m, 30m), (main.Required, main.LeftToIssue, main.Available, main.Shortage));
        Assert.Equal((1.1m, 25m, 20m, 20m, 22m), (option.Factor, option.AltFree, option.AllowedMain, option.SuggestedMain, option.SuggestedAlt));
        Assert.True(subs.Can.Propose && !subs.Can.Decide);

        // Предлагает мастер; посторонний и кладовщик — нет; больше допустимого — нет; отключённая альтернатива — нет.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, EmployeePerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20), default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(keeper, KeeperPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 25), default)));
        await As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, altId, input with { Factor = 1100, UnitCode = "г", MaxQty = 30_000, IsActive = false }, default));
        await Assert.ThrowsAsync<FieldConflictException>(() => As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20), default)));
        await As(tech, TechPerms, (sp, c) => Alt(sp).SaveAsync(c, recipe, altId, input with { Factor = 1100, UnitCode = "г", MaxQty = 30_000 }, default));

        // Предложение и повтор с тем же ключом — одно; задание не меняется без подтверждения; технологам — уведомление. Мастер отзывает.
        var key = Guid.NewGuid();
        var first = await As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20, null, key), default));
        Assert.Equal(first, await As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20, null, key), default)));
        var o = await As(master, MasterPerms, (sp, c) => Orders(sp).GetAsync(c, order, default));
        Assert.Equal(40m, o.Lines.Single(l => l.ItemId == sugar).Required);
        Assert.DoesNotContain(o.Lines, l => l.ItemId == syrup);
        Assert.Equal((1, 1), (await NotesAsync(tech, "Нужно подтвердить замену сырья"), await NotesAsync(chief, "Нужно подтвердить замену сырья")));
        // Пока ждёт — по этой альтернативе больше не заменить.
        await Assert.ThrowsAsync<FieldValidationException>(() => As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 5), default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(master, MasterPerms, (sp, c) => Alt(sp).ApproveAsync(c, order, first, new(), default)));
        await Do(master, MasterPerms, (sp, c) => Alt(sp).CancelAsync(c, order, first, new(), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(tech, TechPerms, (sp, c) => Alt(sp).ApproveAsync(c, order, first, new(), default)));

        // Отклонение — только с причиной; мастеру — уведомление.
        var second = await As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20, "Сахар задерживается"), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(tech, TechPerms, (sp, c) => Alt(sp).RejectAsync(c, order, second, new(), default)));
        await Do(tech, TechPerms, (sp, c) => Alt(sp).RejectAsync(c, order, second, new("Сироп этой партии слишком жидкий"), default));
        Assert.Equal(1, await NotesAsync(master, "Замена сырья отклонена"));
        // Мастер цеха без прав «Производства» предлагает и сам отзывает.
        var byFloor = await As(floor, EmployeePerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20), default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(outsider, EmployeePerms, (sp, c) => Alt(sp).CancelAsync(c, order, byFloor, new(), default)));
        await Do(floor, EmployeePerms, (sp, c) => Alt(sp).CancelAsync(c, order, byFloor, new(), default));

        // Подтверждение другим технологом: сахара нужно 20, сироп +22 «вместо сахара»; повторно не подтвердить; мастеру — уведомление.
        var third = await As(master, MasterPerms, (sp, c) => Alt(sp).ProposeAsync(c, order, new SubstitutionInput(altId, 20), default));
        await Do(chief, TechPerms, (sp, c) => Alt(sp).ApproveAsync(c, order, third, new("Можно"), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(tech, TechPerms, (sp, c) => Alt(sp).ApproveAsync(c, order, third, new(), default)));
        Assert.Equal(1, await NotesAsync(master, "Замена сырья подтверждена"));
        o = await As(master, MasterPerms, (sp, c) => Orders(sp).GetAsync(c, order, default));
        var sugarLine = o.Lines.Single(l => l.ItemId == sugar);
        var syrupLine = o.Lines.Single(l => l.ItemId == syrup);
        Assert.Equal((20m, 22m, $"Сахар {s}"), (sugarLine.Required, syrupLine.Required, syrupLine.SubstituteFor));
        Assert.Contains(o.History, h => h.Action == "substitution-approved");
        subs = await As(master, MasterPerms, (sp, c) => Alt(sp).OrderAsync(c, order, default));
        Assert.Equal([ProductionSubstitutionStatus.Approved, ProductionSubstitutionStatus.Cancelled, ProductionSubstitutionStatus.Rejected, ProductionSubstitutionStatus.Cancelled],
            subs.Items.Select(x => x.Status));
        Assert.Equal((0m, 40m), (subs.Mains.Single().Alternatives.Single().AllowedMain, subs.Mains.Single().Original)); // доля 50 % исчерпана

        // Склад: сироп выдаётся по заданию как обычное сырьё, в истории — «вместо сахара». Закрытие: норма сахара 20, сиропа 22 — перерасхода нет.
        await As(keeper, KeeperPerms, (sp, c) => Orders(sp).IssueAsync(c, order, new ProductionIssueInput([new(flour, 100), new(sugar, 10), new(syrup, 22)]), default));
        o = await As(master, MasterPerms, (sp, c) => Orders(sp).GetAsync(c, order, default));
        Assert.Contains(o.History, h => h.Action == "issued" && h.Text.Contains($"Сироп {s} 22 кг (вместо «Сахар {s}»)"));
        await Do(master, MasterPerms, (sp, c) => Orders(sp).CompleteAsync(c, order, new(200), default));
        o = await As(master, MasterPerms, (sp, c) => Orders(sp).GetAsync(c, order, default));
        syrupLine = o.Lines.Single(l => l.ItemId == syrup);
        sugarLine = o.Lines.Single(l => l.ItemId == sugar);
        Assert.Equal((22m, false, 20m), (syrupLine.ActualNorm!.Value, syrupLine.Overconsumed, sugarLine.ActualNorm!.Value));
        Assert.Equal(22m, o.Check!.Lines.Single(l => l.ItemId == syrup).NormOnFact);
        Assert.False((await As(master, MasterPerms, (sp, c) => Alt(sp).OrderAsync(c, order, default))).Can.Propose); // закрыто — замен нет
    }
}
