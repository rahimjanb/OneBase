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
/// Потребность в сырье под план на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): после утверждения недельного плана —
/// строки реестра по позициям (столько же, сколько в блоке «Сырьё» плана), по дням, недостаток и день потребности, снабжению — уведомление;
/// статус в карточке плана; заявка на закупку из реестра — черновик на непокрытое, вторая не создаётся; договор поставщика — «заказано»,
/// отгрузка — «в пути»; приход на склад — «готово к производству» и уведомление начальнику производства; отмена плана — потребность снята;
/// постороннему реестр закрыт, кладовщику — без заявки.
/// </summary>
public class ProductionNeedDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] PlannerPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];
    private static readonly string[] BuyerPerms = [Permissions.ProcurementRequest, Permissions.ProcurementRead, Permissions.ProcurementManage];
    private static readonly string[] EmployeePerms = [Permissions.ProcurementRequest];
    private static readonly string[] TechPerms = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] KeeperPerms = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];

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

    private static ProductionNeedService Needs(IServiceProvider sp) => sp.GetRequiredService<ProductionNeedService>();

    private static ProductionPlanService Plans(IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();

    private async Task<int> NotesAsync(User user, string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.CountAsync(n => n.RecipientId == user.Id && n.Kind == UserNotificationKind.MaterialNeed && n.Title.StartsWith(title));
    }

    [PostgresFact]
    public async Task Approved_plan_builds_needs_request_once_order_ship_receive_and_cancel()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        User planner, buyer, keeper, outsider, tech, chief, master;
        Guid shopId, raw, flour, sugar;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var shop = new Department { Code = $"tseh-nd-{s}", Name = $"Цех Потребностей {s}" };
            User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = shop };
            (planner, buyer, keeper, outsider, tech, chief, master) = (Person("nd-boss", "Начальник производства"), Person("nd-buy", "Снабженец"),
                Person("nd-kpr", "Кладовщик"), Person("nd-out", "Посторонний"), Person("nd-tech", "Технолог"), Person("nd-chief", "Главный технолог"),
                Person("nd-mst", "Мастер"));
            db.Departments.Add(shop);
            db.Users.AddRange(planner, buyer, keeper, outsider, tech, chief, master);
            // Роли в базе: по ним находят снабженцев (уведомление о закупке) и начальника производства (сырьё готово).
            var buyRole = new Role { Name = $"Снабжение {s}" };
            buyRole.Permissions.Add(new RolePermission { Code = Permissions.ProcurementManage });
            var bossRole = new Role { Name = $"Начальник производства {s}" };
            bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
            db.Roles.AddRange(buyRole, bossRole);
            buyer.Roles.Add(new UserRole { Role = buyRole });
            planner.Roles.Add(new UserRole { Role = bossRole });
            await db.SaveChangesAsync();
            shopId = shop.Id;
            raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
        }

        Task<Guid> ItemAsync(string name) => As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"ND-{Guid.NewGuid():N}"[..14], $"{name} {s}", raw, "кг", null, null, 0, TracksBatches: false, ShelfLifeDays: 365), default));
        flour = await ItemAsync("Мука");
        sugar = await ItemAsync("Сахар");
        var recipe = await As(tech, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
            new ProductionRecipeInput($"ND-{s}", $"Кекс {s}", null, $"Кекс {s} (выход)", "кг", 100, null,
                [new ProductionRecipeLineInput(flour, 60), new ProductionRecipeLineInput(sugar, 20)]), default));
        await Do(tech, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, recipe, default));
        await Do(chief, TechPerms, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, recipe, default));
        await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveWorkshopAsync(c, shopId, new WorkshopInput(true, [1, 2, 3, 4, 5, 6, 7], 1, [master.Id]), default));
        // Остаток муки — 100 кг.
        await As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(flour, 100, 5_000)], "Приход муки"), default));

        // План на неделю через три: 600 кг кекса — на 7 дней не делится ровно: сумма по дням всё равно равна потребности плана.
        var week = ProductionPlanRules.WeekStart(FieldClock.Today).AddDays(21);
        var days = ProductionPlanRules.Week(week);
        var id = await As(planner, PlannerPerms, (sp, c) => Plans(sp).CreateAsync(c, new PlanCreateInput(shopId, week), default));
        var plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(null, recipe, 600, null, null)], null, null), default));
        plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, plan.Version), default));
        var line = plan.Lines.Single();
        if (line.Days.Count == 0)
        {
            plan = await As(planner, PlannerPerms, (sp, c) => Plans(sp).DistributeAsync(c, id, new PlanDistributeInput([line.Key], null, "раскладка", null), default));
        }

        var flourNeed = plan.Materials.Single(m => m.ItemId == flour).Required;
        var sugarNeed = plan.Materials.Single(m => m.ItemId == sugar).Required;
        Assert.True(flourNeed > 100 && sugarNeed > 0);
        // В карточке плана — статус снабжения по позициям.
        Assert.Equal(ProductionNeedStatus.PurchaseRequired, plan.Materials.Single(m => m.ItemId == flour).Need?.Status);

        // Реестр: столько же, сколько в плане; по дням; недостаток и день потребности; снабженцу — уведомление.
        var view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        var f = view.Items.Single(r => r.ItemId == flour);
        var g = view.Items.Single(r => r.ItemId == sugar);
        Assert.Equal((flourNeed, flourNeed, 100m, flourNeed - 100), (f.Planned, f.Remaining, f.Available, f.Shortage));
        Assert.Equal(7, f.Days.Count);
        Assert.Equal(f.Remaining, f.Days.Sum(d => d.Quantity));
        Assert.Equal(days[1], f.NeededBy); // 2-й день: накоплено больше 100 кг.
        Assert.Equal((ProductionNeedStatus.PurchaseRequired, days[0], sugarNeed), (g.Status, g.NeededBy, g.ToRequest));
        Assert.Contains($"Цех Потребностей {s}", f.Workshops);
        Assert.Contains(view.Plans, p => p.Id == id);
        Assert.True(view.Can.Request && view.Can.Ship);
        Assert.Equal(1, await NotesAsync(buyer, "Нужна закупка сырья"));

        // Пересчёт без изменений — без нового уведомления.
        await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        Assert.Equal(1, await NotesAsync(buyer, "Нужна закупка сырья"));

        // Доступ: постороннему — нет, кладовщику — смотреть, но не заявлять.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, EmployeePerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default)));
        await As(keeper, KeeperPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            As(keeper, KeeperPerms, (sp, c) => Needs(sp).CreateRequestAsync(c, new NeedRequestInput(week, [f.Id, g.Id], null), default)));

        // Заявка из реестра: черновик «Закупка сырья» на непокрытое; повтор — второй заявки нет.
        var made = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).CreateRequestAsync(c, new NeedRequestInput(week, [f.Id, g.Id], Guid.NewGuid()), default));
        Assert.Equal(2, made.Items);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var request = await db.ProcurementRequests.Include(r => r.Items).SingleAsync(r => r.Id == made.RequestId);
            Assert.Equal((ProcurementRequestKind.Raw, ProcurementRequestStatus.Draft), (request.Kind, request.Status));
            Assert.Equal(flourNeed - 100, request.Items.Single(i => i.ItemId == flour).Quantity);
            Assert.Equal(sugarNeed, request.Items.Single(i => i.ItemId == sugar).Quantity);
        }

        await Assert.ThrowsAsync<FieldConflictException>(() =>
            As(buyer, BuyerPerms, (sp, c) => Needs(sp).CreateRequestAsync(c, new NeedRequestInput(week, [f.Id, g.Id], Guid.NewGuid()), default)));
        view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        f = view.Items.Single(r => r.ItemId == flour);
        Assert.Equal((ProductionNeedStatus.PurchaseRequired, 0m, flourNeed - 100), (f.Status, f.ToRequest, f.InRequests));
        Assert.Equal(made.Number, f.Requests.Single().Number);

        // Договор поставщика на муку — «заказано»; отгрузил — «в пути».
        Guid tenderId;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var supplier = new ProcurementSupplier { Name = $"Мельница {s}" };
            db.ProcurementSuppliers.Add(supplier);
            var tender = new ProcurementTender
            {
                Number = $"TN-ND-{s}", Title = $"Мука {s}", TenderDate = FieldClock.Today, SupplierId = supplier.Id, CategoryId = raw, ResponsibleId = buyer.Id,
                DeliveryDate = days[0], Status = ProcurementTenderStatus.Contracted,
            };
            tender.Items.Add(new ProcurementTenderItem { Name = $"Мука {s}", UnitCode = "кг", Quantity = flourNeed - 100, Price = 5_000, ItemId = flour, LineNo = 1 });
            db.ProcurementTenders.Add(tender);
            await db.SaveChangesAsync();
            tenderId = tender.Id;
        }

        view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        f = view.Items.Single(r => r.ItemId == flour);
        Assert.Equal((ProductionNeedStatus.Ordered, flourNeed - 100, 0m, false), (f.Status, f.Ordered, f.Uncovered, f.Late));
        Assert.Equal(tenderId, f.Deliveries.Single().Id);
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            Do(keeper, KeeperPerms, (sp, c) => Needs(sp).ShipAsync(c, "tender", tenderId, new NeedShipInput(true), week, default)));
        await Do(buyer, BuyerPerms, (sp, c) => Needs(sp).ShipAsync(c, "tender", tenderId, new NeedShipInput(true), week, default));
        view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        f = view.Items.Single(r => r.ItemId == flour);
        Assert.Equal((ProductionNeedStatus.InTransit, flourNeed - 100), (f.Status, f.InTransit));
        var history = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).HistoryAsync(c, f.Id, default));
        Assert.Contains(history, e => e.Text.Contains("Заказано → В пути"));

        // Пришло на склад с запасом — «готово к производству», начальнику производства — уведомление.
        await As(keeper, KeeperPerms, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(flour, flourNeed, 5_000)], "Приход муки по договору"), default));
        view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default));
        Assert.Equal(ProductionNeedStatus.Ready, view.Items.Single(r => r.ItemId == flour).Status);
        Assert.Equal(1, await NotesAsync(planner, "Сырьё поступило"));
        Assert.Equal(1, await NotesAsync(master, "Сырьё поступило"));

        // Отмена плана — потребность снята (строка остаётся в истории).
        await As(planner, PlannerPerms, (sp, c) => Plans(sp).CancelAsync(c, id, new PlanReasonInput("Заказ отменён", null), default));
        view = await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, true, default));
        Assert.All(view.Items.Where(r => r.ItemId == flour || r.ItemId == sugar), r => Assert.False(r.IsActive));
        Assert.DoesNotContain((await As(buyer, BuyerPerms, (sp, c) => Needs(sp).GetAsync(c, week, false, default))).Items, r => r.ItemId == flour);
    }
}
