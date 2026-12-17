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
/// Учёт испарения (этап 7) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): норматив — из выхода этапа выпечки техкарты;
/// во вводе — расчёт по массам; при закрытии — снимок «ждёт подтверждения» с ответственным (мастер смены), вне допуска — уведомление
/// начальнику производства и уполномоченному технологу; подтверждают только они; возврат на уточнение — с причиной и уведомлением мастеру
/// и оператору; повторное закрытие с другими массами — снова «ждёт»; история в смене; список для подтверждающих; массы выпечки мастер
/// смены вносит только с правом «ввод испарения».
/// </summary>
public class ProductionEvaporationDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Technologist = [Permissions.ProcurementRequest, Permissions.ProductionRecipes, Permissions.ProductionRead];
    private static readonly string[] Master = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage];
    private static readonly string[] Operator = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionOperate];
    private static readonly string[] Keeper = [Permissions.ProcurementRequest, Permissions.ProcurementWarehouse];
    private static readonly string[] Boss = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionPlan];
    private static readonly string[] Confirmer = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionRecipes, Permissions.ProductionEvaporationConfirm];
    private static readonly string[] Floor = [Permissions.ProcurementRequest];
    private static readonly string[] FloorWithRight = [Permissions.ProcurementRequest, Permissions.ProductionEvaporation];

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
    private static ProductionEvaporationService Evaporation(IServiceProvider sp) => sp.GetRequiredService<ProductionEvaporationService>();

    private async Task<int> NotesAsync(User user, string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.CountAsync(n => n.RecipientId == user.Id && n.Kind == UserNotificationKind.ProductionEvaporation && n.Title.StartsWith(title));
    }

    /// <summary>Смена: формовка, выпечка 1 120 → out кг, годный выход.</summary>
    private static ProductionShiftInput Input(ProductionShiftDetail d, decimal? bakeOut, string? reason = null, Guid? supervisor = null, string? comment = null) =>
        new(d.ShiftDate, d.ShiftNo, "Линия 1", supervisor, 950, null, null, null, [],
            [new(1, true), new(2, true, bakeOut is null ? null : 1120, bakeOut, null, null, reason, comment)], [], [], d.Version);

    [PostgresFact]
    public async Task Evaporation_norm_comes_from_the_baking_yield_is_recorded_on_close_and_confirmed_only_by_the_head_or_an_authorized_technologist()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        User tech, chief, master, op, keeper, floor, boss, confirmer;
        Guid shopId, raw, central;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var shop = new Department { Code = $"ev-{s}", Name = $"Цех испарения {s}" };
            User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = shop };
            (tech, chief, master, op, keeper) = (Person("ev-tech", "Технолог"), Person("ev-chief", "Главный технолог"), Person("ev-mst", "Мастер"), Person("ev-op", "Оператор"),
                Person("ev-kpr", "Кладовщик"));
            (floor, boss, confirmer) = (Person("ev-floor", "Мастер смены"), Person("ev-boss", "Начальник производства"), Person("ev-conf", "Технолог по испарению"));
            // Роли в базе — по ним находят, кому слать «испарение вне нормы»: начальнику (план производства) и уполномоченному технологу.
            var bossRole = new Role { Name = $"Начальник испарения {s}" };
            bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
            boss.Roles.Add(new UserRole { Role = bossRole });
            var confRole = new Role { Name = $"Технолог испарения {s}" };
            confRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionEvaporationConfirm });
            confirmer.Roles.Add(new UserRole { Role = confRole });
            db.Departments.Add(shop);
            db.Roles.AddRange(bossRole, confRole);
            db.Users.AddRange(tech, chief, master, op, keeper, floor, boss, confirmer);
            await db.SaveChangesAsync();
            shopId = shop.Id;
            raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
        }

        // Техкарта: формовка → выпечка, выход 87,5 % (допуск 86–89) — испарение 12,5 % (допуск 11–14).
        var flour = await As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().CreateItemAsync(c,
            new ProcurementCatalogInput($"EV-{Guid.NewGuid():N}"[..14], $"Мука {s}", raw, "кг", null, null, 0), default));
        await As(keeper, Keeper, (sp, c) => sp.GetRequiredService<ProcurementStockService>().ReceiptAsync(c,
            new ProcurementStockOperationInput([new(flour, 2000, 5_000)], "Приход"), default));
        var recipe = await As(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().CreateAsync(c,
            new ProductionRecipeInput($"EV-{s}", $"Хлеб {s}", null, null, "кг", 1000, null, [new(flour, 1150, StageKey: "form")],
                Stages: [new("form", "Формовка", ProductionStageKind.Other), new("bake", "Выпечка", ProductionStageKind.Baking, null, 87.5m, 86, 89)]), default));
        await Do(tech, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().SubmitAsync(c, recipe, default));
        await Do(chief, Technologist, (sp, c) => sp.GetRequiredService<ProductionRecipeService>().ApproveAsync(c, recipe, default));
        var orders = (IServiceProvider sp) => sp.GetRequiredService<ProductionOrderService>();
        var order = await As(master, Master, (sp, c) => orders(sp).CreateAsync(c, new ProductionOrderInput(recipe, shopId, central, 1000, FieldClock.Today, master.Id, null), default));
        await Do(master, Master, (sp, c) => orders(sp).ReleaseAsync(c, order, default));
        await Do(keeper, Keeper, (sp, c) => orders(sp).IssueAsync(c, order, new([new(flour, 1150)]), default));

        // Во вводе — расчёт по массам без статуса: 1 120 → 900 — 19,64 % при норме 12,5 % (11–14), вне допуска.
        var id = await As(op, Operator, (sp, c) => Shifts(sp).CreateAsync(c, new ProductionShiftCreateInput(order, FieldClock.Today, 1), default));
        var d = await As(op, Operator, (sp, c) => Shifts(sp).GetAsync(c, id, default));
        var empty = await As(op, Operator, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default));
        var row = empty.Rows.Single();
        Assert.Equal(("Выпечка", 12.5m, 11m, 14m, (decimal?)null, (ProductionEvaporationStatus?)null), (row.StageName, row.NormPercent, row.MinPercent!.Value, row.MaxPercent!.Value,
            row.ActualPercent, row.Status));
        Assert.True(empty.Can.Enter && !empty.Can.Confirm);
        await As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, 900, "Перегрев печи", floor.Id), default));
        row = (await As(op, Operator, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default))).Rows.Single();
        Assert.Equal((220m, 19.64m, 7.14m, true, (ProductionEvaporationStatus?)null), (row.ActualKg!.Value, row.ActualPercent!.Value, row.DeviationPercent!.Value, row.OutOfRange, row.Status));

        // Закрытие: снимок «ждёт подтверждения», ответственный — мастер смены; вне допуска — начальнику и технологу по испарению.
        await Do(op, Operator, (sp, c) => Shifts(sp).CloseAsync(c, id, default));
        var view = await As(confirmer, Confirmer, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default));
        row = view.Rows.Single();
        Assert.Equal((ProductionEvaporationStatus.Pending, $"Мастер смены {s}", "Перегрев печи"), (row.Status!.Value, row.ResponsibleName!, row.Reason!));
        Assert.True(view.Can.Confirm && !view.Can.Enter);
        Assert.Contains($"Технолог по испарению {s}", view.Confirmers);
        Assert.Contains(view.History, h => h.Action == "evaporation-recorded" && h.Text.Contains("19,64 %") && h.Text.Contains("вне допуска") && h.Comment == "Перегрев печи");
        Assert.Equal(1, await NotesAsync(boss, "Испарение вне нормы"));
        Assert.Equal(1, await NotesAsync(confirmer, "Испарение вне нормы"));

        // Подтверждают только начальник производства и уполномоченный технолог; возврат — с причиной.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(tech, Technologist, (sp, c) => Evaporation(sp).ConfirmAsync(c, row.Id!.Value, new(), default)));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => Do(op, Operator, (sp, c) => Evaporation(sp).ConfirmAsync(c, row.Id!.Value, new(), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => Do(confirmer, Confirmer, (sp, c) => Evaporation(sp).ReturnAsync(c, row.Id!.Value, new(" "), default)));
        await Do(confirmer, Confirmer, (sp, c) => Evaporation(sp).ReturnAsync(c, row.Id!.Value, new("Перевесьте выпечку после остывания", row.Version), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(confirmer, Confirmer, (sp, c) => Evaporation(sp).ReturnAsync(c, row.Id!.Value, new("Ещё раз"), default)));
        Assert.Equal(1, await NotesAsync(floor, "Испарение возвращено на уточнение"));
        Assert.Equal(1, await NotesAsync(op, "Испарение возвращено на уточнение"));
        Assert.Equal(ProductionEvaporationStatus.Returned, (await As(boss, Boss, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default))).Rows.Single().Status);
        var returned = await As(boss, Boss, (sp, c) => Evaporation(sp).ListAsync(c, "returned", default));
        Assert.Contains(returned.Items, x => x.ShiftId == id && x.StageName == "Выпечка");

        // Смену вернули на ввод, перевесили — 985 кг: 12,05 % в допуске; при повторном закрытии — снова «ждёт», уведомление только технологу.
        await Do(master, Master, (sp, c) => Shifts(sp).ReturnAsync(c, id, "Перевесить выпечку", default));
        d = await As(op, Operator, (sp, c) => Shifts(sp).GetAsync(c, id, default));
        Assert.Null((await As(op, Operator, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default))).Rows.Single().Status);
        await As(op, Operator, (sp, c) => Shifts(sp).SaveAsync(c, id, Input(d, 985, null, floor.Id, "Перевесили после остывания"), default));
        await Do(op, Operator, (sp, c) => Shifts(sp).CloseAsync(c, id, default));
        view = await As(boss, Boss, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default));
        row = view.Rows.Single();
        Assert.Equal((ProductionEvaporationStatus.Pending, 12.05m, -0.45m, false), (row.Status!.Value, row.ActualPercent!.Value, row.DeviationPercent!.Value, row.OutOfRange));
        Assert.Equal(1, await NotesAsync(confirmer, "Испарение ждёт подтверждения"));
        Assert.Equal(0, await NotesAsync(boss, "Испарение ждёт подтверждения"));

        // Начальник подтверждает; второй раз — нет; утверждение смены испарение не трогает; история — три записи.
        await Do(boss, Boss, (sp, c) => Evaporation(sp).ConfirmAsync(c, row.Id!.Value, new("Норма", row.Version), default));
        await Assert.ThrowsAsync<FieldConflictException>(() => Do(confirmer, Confirmer, (sp, c) => Evaporation(sp).ConfirmAsync(c, row.Id!.Value, new(), default)));
        await Do(master, Master, (sp, c) => Shifts(sp).ApproveAsync(c, id, default));
        view = await As(master, Master, (sp, c) => Evaporation(sp).ShiftAsync(c, id, default));
        Assert.Equal((ProductionEvaporationStatus.Confirmed, $"Начальник производства {s}", "Норма"), (view.Rows.Single().Status!.Value, view.Rows.Single().DecidedByName!,
            view.Rows.Single().DecisionComment!));
        Assert.Equal(["evaporation-confirmed", "evaporation-recorded", "evaporation-returned", "evaporation-recorded"], view.History.Select(h => h.Action));
        Assert.False(view.Can.Confirm);

        // Список: ждущих по этой смене нет, во «всех» — есть; посторонний не видит.
        Assert.DoesNotContain((await As(confirmer, Confirmer, (sp, c) => Evaporation(sp).ListAsync(c, null, default))).Items, x => x.ShiftId == id);
        Assert.Contains((await As(master, Master, (sp, c) => Evaporation(sp).ListAsync(c, "all", default))).Items, x => x.ShiftId == id && x.Status == ProductionEvaporationStatus.Confirmed);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(floor, Floor, (sp, c) => Evaporation(sp).ListAsync(c, null, default)));

        // Мастер смены (открытой с составом) без права «ввод испарения» массы выпечки не вносит, остальное — вносит; с правом — вносит.
        var second = await As(op, Operator, (sp, c) => Shifts(sp).CreateAsync(c, new ProductionShiftCreateInput(order, FieldClock.Today, 2), default));
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var sh = await db.ProductionShifts.SingleAsync(x => x.Id == second);
            (sh.OpenedAt, sh.OpenedById, sh.SupervisorId) = (DateTimeOffset.UtcNow, floor.Id, floor.Id);
            await db.SaveChangesAsync();
        }

        var d2 = await As(floor, Floor, (sp, c) => Shifts(sp).GetAsync(c, second, default));
        Assert.False((await As(floor, Floor, (sp, c) => Evaporation(sp).ShiftAsync(c, second, default))).Can.Enter);
        var denied = await Assert.ThrowsAsync<FieldForbiddenException>(() => As(floor, Floor, (sp, c) => Shifts(sp).SaveAsync(c, second, Input(d2, 980), default)));
        Assert.Contains("ввод испарения", denied.Message);
        var v2 = await As(floor, Floor, (sp, c) => Shifts(sp).SaveAsync(c, second, Input(d2, null) with { Comment = "Тесто подошло" }, default));
        Assert.True((await As(floor, FloorWithRight, (sp, c) => Evaporation(sp).ShiftAsync(c, second, default))).Can.Enter);
        await As(floor, FloorWithRight, (sp, c) => Shifts(sp).SaveAsync(c, second, Input(d2, 980) with { Version = v2 }, default));
        Assert.Equal(12.5m, (await As(floor, Floor, (sp, c) => Evaporation(sp).ShiftAsync(c, second, default))).Rows.Single().ActualPercent);
    }
}
