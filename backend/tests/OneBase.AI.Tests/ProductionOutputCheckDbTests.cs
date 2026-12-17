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

/// <summary>
/// Проверка готовой продукции (этап 6Б) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): закрытие задания заводит
/// проверку OQC- и уведомляет контролёров; до одобрения выход не приходуется; результаты пишет только контроль качества; одобрить — только
/// когда все пункты соответствуют; доработка и отклонение — с комментарием; решение неизменяемо; после доработки — новый круг (один);
/// отклонённая продукция на склад не приходуется, одобренная — приходуется, кладовщику — уведомление; очередь «Качества»; права.
/// </summary>
public class ProductionOutputCheckDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Technologist = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] Master = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];
    private static readonly string[] Keeper = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];
    private static readonly string[] Controller = [Permissions.ProcurementRequest, Permissions.QualityCheck];
    private static readonly string[] Employee = [Permissions.ProcurementRequest];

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

    private static ProductionOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<ProductionOrderService>();
    private static ProductionOutputCheckService Checks(IServiceProvider sp) => sp.GetRequiredService<ProductionOutputCheckService>();

    private async Task<int> NotesAsync(User user, string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.CountAsync(n => n.RecipientId == user.Id && n.Kind == UserNotificationKind.ProductQuality && n.Title.StartsWith(title));
    }

    private static OutputCheckInput AllOk(decimal volume, string? decision = null, string? comment = null) =>
        new(true, null, true, 512, null, true, null, true, null, true, volume, null, "Без замечаний", decision, comment);

    [PostgresFact]
    public async Task Finished_product_is_received_only_after_quality_approval_rework_opens_a_new_round_and_rejected_output_is_not_stock()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        User tech, chief, master, keeper, qc, outsider, boss;
        Guid shopId, raw, central;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var shop = new Department { Code = $"oq-{s}", Name = $"Цех ОТК {s}" };
            User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = shop };
            (tech, chief, master, keeper, qc, outsider) = (Person("oq-tech", "Технолог"), Person("oq-chief", "Главный технолог"), Person("oq-mst", "Мастер"),
                Person("oq-kpr", "Кладовщик"), Person("oq-qc", "Контролёр"), Person("oq-out", "Посторонний"));
            boss = Person("oq-boss", "Начальник производства");
            // Начальник производства — право «План производства» в базе: ему решения по проверке (доработка, отклонение, одобрение).
            var bossRole = new Role { Name = $"Начальник производства ОТК {s}" };
            bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
            boss.Roles.Add(new UserRole { Role = bossRole });
            // Контролёр качества — роль в базе (по ней находят, кому слать «ждёт проверки»).
            var qcRole = new Role { Name = $"Контролёр качества {s}" };
            qcRole.Permissions.Add(new RolePermission { Code = Permissions.QualityCheck });
            qc.Roles.Add(new UserRole { Role = qcRole });
            // Кладовщик — роль в базе: за складом никто не закреплён, «продукция одобрена» уходит всем с правом склада.
            var keeperRole = new Role { Name = $"Кладовщик ОТК {s}" };
            keeperRole.Permissions.Add(new RolePermission { Code = Permissions.ProcurementWarehouse });
            keeper.Roles.Add(new UserRole { Role = keeperRole });
            db.Departments.Add(shop);
            db.Roles.AddRange(qcRole, keeperRole, bossRole);
            db.Users.AddRange(tech, chief, master, keeper, qc, outsider, boss);
            await db.SaveChangesAsync();
            shopId = shop.Id;
            raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
        }

        Task<Guid> ItemAsync(string name) => As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"OQ-{Guid.NewGuid():N}"[..14], $"{name} {s}", raw, "кг", null, null, 0), default));
        var (sugar, cake) = (await ItemAsync("Сахар"), await ItemAsync("Кекс"));
        await As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(sugar, 500, 9_000)], "Приход"), default));
        var recipe = await As(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
            new ProductionRecipeInput($"OQ-{s}", $"Кекс {s}", null, $"Кекс {s}", "кг", 100, null, [new(sugar, 50)], OutputItemId: cake), default));
        await Do(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, recipe, default));
        await Do(chief, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, recipe, default));

        async Task<Guid> CompletedAsync(decimal output)
        {
            var id = await As(master, Master, (sp, c) => Orders(sp).CreateAsync(c, new ProductionOrderInput(recipe, shopId, central, 100, FieldClock.Today, master.Id, null), default));
            await Do(master, Master, (sp, c) => Orders(sp).ReleaseAsync(c, id, default));
            await Do(keeper, Keeper, (sp, c) => Orders(sp).IssueAsync(c, id, new ProductionIssueInput([new(sugar, 50)]), default));
            await Do(master, Master, (sp, c) => Orders(sp).CompleteAsync(c, id, new ProductionCompleteInput(output), default));
            return id;
        }

        // Закрытие задания: проверка OQC- «ожидает проверки», контролёру — уведомление; до одобрения выход не приходуется.
        var a = await CompletedAsync(100);
        var view = await As(qc, Controller, (sp, c) => Checks(sp).OrderAsync(c, a, default));
        var first = view.Rounds.Single();
        Assert.StartsWith("OQC-", first.Number);
        Assert.Equal((1, ProductionOutputCheckStatus.Pending, 100m, "кг"), (first.Round, first.Status, first.Quantity, first.Unit));
        Assert.True(view.Can.Record && !view.Can.Recheck && !view.Receivable);
        Assert.Equal(1, await NotesAsync(qc, "Готовая продукция ждёт проверки"));
        var byMaster = await As(master, Master, (sp, c) => Checks(sp).OrderAsync(c, a, default));
        Assert.False(byMaster.Can.Record || byMaster.Can.Recheck);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, Employee, (sp, c) => Checks(sp).OrderAsync(c, a, default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, Employee, (sp, c) => sp.GetRequiredService<ProcurementDocumentService>()
            .ListAsync(c, ProductionOutputCheckService.Doc, first.Id, default)));
        Assert.Empty(await As(master, Master, (sp, c) => sp.GetRequiredService<ProcurementDocumentService>().ListAsync(c, ProductionOutputCheckService.Doc, first.Id, default)));
        var order = await As(keeper, Keeper, (sp, c) => Orders(sp).GetAsync(c, a, default));
        Assert.Equal(ProductionOutputCheckStatus.Pending, order.OutputCheck);
        Assert.False(order.Can.Receive);
        await Assert.ThrowsAsync<FieldConflictException>(() => As(keeper, Keeper, (sp, c) => Orders(sp).ReceiveOutputAsync(c, a, default)));

        // Результаты — только контроль качества; вес больше нуля; частичные результаты — «проверяется», в истории задания.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(keeper, Keeper, (sp, c) => Checks(sp).SaveAsync(c, first.Id, AllOk(100), default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(master, Master, (sp, c) => Checks(sp).SaveAsync(c, first.Id, AllOk(100), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, AllOk(100) with { WeightValue = 0 }, default)));
        var partial = new OutputCheckInput(AppearanceOk: true, WeightOk: false, WeightValue: 480, WeightNote: "Легче нормы на 20 г");
        await Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, partial, default));
        view = await As(qc, Controller, (sp, c) => Checks(sp).OrderAsync(c, a, default));
        Assert.Equal((ProductionOutputCheckStatus.InProgress, 480m, "Легче нормы на 20 г"), (view.Rounds[0].Status, view.Rounds[0].WeightValue!.Value, view.Rounds[0].WeightNote!));
        order = await As(master, Master, (sp, c) => Orders(sp).GetAsync(c, a, default));
        Assert.Contains(order.History, h => h.Text == $"Результаты проверки записаны ({first.Number}): соответствует 1 из 5");
        Assert.Contains(order.History, h => h.Text == $"Продукция ждёт проверки качества ({first.Number}): 100 кг");

        // Одобрить — только когда всё соответствует; доработка — с комментарием; мастеру — уведомление; выход всё ещё не приходуется.
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, partial with { Decision = "approve" }, default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, partial with { Decision = "rework" }, default)));
        await Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, partial with { Decision = "rework", Comment = "Довести вес до нормы", Version = view.Rounds[0].Version },
            default));
        Assert.Equal(1, await NotesAsync(master, "Продукция на доработку"));
        Assert.Equal(1, await NotesAsync(boss, "Продукция на доработку"));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, first.Id, AllOk(100, "approve"), default)));
        var conflict = await Assert.ThrowsAsync<FieldConflictException>(() => As(keeper, Keeper, (sp, c) => Orders(sp).ReceiveOutputAsync(c, a, default)));
        Assert.Contains("доработке", conflict.Message);
        var rework = await As(qc, Controller, (sp, c) => Checks(sp).ListAsync(c, new OutputCheckSearch("rework", $"Кекс {s}"), default));
        Assert.Equal([first.Id], rework.Items.Select(r => r.Id));

        // После доработки — на повторную проверку: мастер с комментарием, посторонний — нет; второй раз — нет; новый круг ждёт проверки.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(outsider, Employee, (sp, c) => Checks(sp).RecheckAsync(c, first.Id, new("Доработали"), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(master, Master, (sp, c) => Checks(sp).RecheckAsync(c, first.Id, new(null), default)));
        Assert.True((await As(master, Master, (sp, c) => Checks(sp).OrderAsync(c, a, default))).Can.Recheck);
        await Do(master, Master, (sp, c) => Checks(sp).RecheckAsync(c, first.Id, new("Доложили начинку, вес 500 г"), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(master, Master, (sp, c) => Checks(sp).RecheckAsync(c, first.Id, new("Ещё раз"), default)));
        view = await As(qc, Controller, (sp, c) => Checks(sp).OrderAsync(c, a, default));
        Assert.Equal([(2, ProductionOutputCheckStatus.Pending), (1, ProductionOutputCheckStatus.Rework)], view.Rounds.Select(r => (r.Round, r.Status)));
        Assert.Equal("Доложили начинку, вес 500 г", view.Rounds[0].RequestComment);
        Assert.Equal(1, await NotesAsync(qc, "Продукция после доработки ждёт проверки"));
        Assert.Empty((await As(qc, Controller, (sp, c) => Checks(sp).ListAsync(c, new OutputCheckSearch("rework", $"Кекс {s}"), default))).Items);

        // Второй круг отклонён (с причиной): отклонённая продукция как готовая на склад не приходуется.
        await Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, view.Rounds[0].Id, AllOk(100) with { QualityOk = false, Decision = "reject", Comment = "Пригар" }, default));
        order = await As(keeper, Keeper, (sp, c) => Orders(sp).GetAsync(c, a, default));
        Assert.Equal(ProductionOutputCheckStatus.Rejected, order.OutputCheck);
        Assert.False(order.Can.Receive);
        conflict = await Assert.ThrowsAsync<FieldConflictException>(() => As(keeper, Keeper, (sp, c) => Orders(sp).ReceiveOutputAsync(c, a, default)));
        Assert.Contains("отклонена", conflict.Message);
        Assert.Contains(order.History, h => h.Text == $"Готовая продукция отклонена ({view.Rounds[0].Number})" && h.Comment == "Пригар");
        Assert.Equal(1, await NotesAsync(boss, "Продукция отклонена"));

        // Второе задание одобрено — кладовщику уведомление, выход приходуется; задание без выхода проверки не заводит.
        var b = await CompletedAsync(98);
        var second = (await As(qc, Controller, (sp, c) => Checks(sp).OrderAsync(c, b, default))).Rounds.Single();
        await Do(qc, Controller, (sp, c) => Checks(sp).SaveAsync(c, second.Id, AllOk(98, "approve"), default));
        Assert.Equal(1, await NotesAsync(keeper, "Продукция одобрена"));
        Assert.Equal(1, await NotesAsync(boss, "Продукция одобрена"));
        Assert.True((await As(keeper, Keeper, (sp, c) => Orders(sp).GetAsync(c, b, default))).Can.Receive);
        var receipt = await As(keeper, Keeper, (sp, c) => Orders(sp).ReceiveOutputAsync(c, b, default));
        Assert.StartsWith("PRC-", receipt.Number);
        var none = await CompletedAsync(0);
        Assert.Empty((await As(qc, Controller, (sp, c) => Checks(sp).OrderAsync(c, none, default))).Rounds);

        // Очередь «Качества»: открытых по этому цеху нет; решённые — отклонённый второй круг и одобренное второе задание.
        Assert.Empty((await As(qc, Controller, (sp, c) => Checks(sp).ListAsync(c, new OutputCheckSearch("open", $"Кекс {s}"), default))).Items);
        var decided = await As(qc, Controller, (sp, c) => Checks(sp).ListAsync(c, new OutputCheckSearch("decided", $"Кекс {s}"), default));
        Assert.Equal([ProductionOutputCheckStatus.Approved, ProductionOutputCheckStatus.Rejected], decided.Items.Select(r => r.Status));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(outsider, Employee, (sp, c) => Checks(sp).ListAsync(c, new OutputCheckSearch(), default)));
    }
}
