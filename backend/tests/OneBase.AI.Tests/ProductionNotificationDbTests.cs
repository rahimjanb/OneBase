using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>Тексты уведомлений производства (этап 10) и их важность — чистые правила.</summary>
public class ProductionNotificationRulesTests
{
    [Fact]
    public void Titles_missed_products_and_closed_shift_notice()
    {
        Assert.Equal("Изменился дневной план: Цех кексов, 15.12, 16.12",
            ProductionPlanRules.DayChangedTitle("Цех кексов", [new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 16)]));
        Assert.Equal("Не выполнен план: Цех кексов, 15.12", ProductionPlanRules.MissedTitle("Цех кексов", new DateOnly(2026, 12, 15)));

        // Не выполнены — где факт меньше плана; хуже выполненные — первыми; без плана и выполненные — не в списке; продукт из двух строк — одной.
        var missed = ProductionPlanRules.Missed([("Кекс", "кг", 600m, 450m), ("Пряник", "шт", 0m, 0m), ("Торт", "шт", 100m, 100m), ("Хлеб", "кг", 400m, 0m),
            ("Кекс", "кг", 200m, 150m)]);
        Assert.Equal(["«Хлеб»: выпущено 0 из 400 кг (0 %)", "«Кекс»: выпущено 600 из 800 кг (75 %)"], missed.Select(ProductionPlanRules.MissedLine));

        var (title, body) = ProductionShiftCrewRules.ClosedNotice("SHF-1", "Цех кексов", new DateOnly(2026, 12, 16), 2, "Кекс", "кг", 425, 500, "PRD-7");
        Assert.Equal("Не выполнен план смены: SHF-1 — 85 %", title);
        Assert.Equal("Цех кексов, 16.12.2026, смена 2; Кекс: годный выход 425 из 500 кг; задание PRD-7; смена ждёт утверждения", body);
        (title, body) = ProductionShiftCrewRules.ClosedNotice("SHF-2", "Цех кексов", new DateOnly(2026, 12, 16), 1, "Кекс", "кг", 520, 500, "PRD-7");
        Assert.Equal(("Смена SHF-2 закрыта — ждёт утверждения", "Цех кексов, 16.12.2026, смена 1; Кекс: годный выход 520 из 500 кг; задание PRD-7"), (title, body));
        (title, body) = ProductionShiftCrewRules.ClosedNotice("SHF-3", "Цех кексов", new DateOnly(2026, 12, 16), 1, "Кекс", "кг", 90, null, "PRD-8");
        Assert.Equal(("Смена SHF-3 закрыта — ждёт утверждения", "Цех кексов, 16.12.2026, смена 1; Кекс: годный выход 90 кг; задание PRD-8"), (title, body));
    }

    [Fact]
    public void Production_trouble_is_a_warning_and_good_news_is_info()
    {
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.ProductionPlan, "Не выполнен план: Цех, 15.12"));
        Assert.Equal("info", NotificationCatalog.Severity(UserNotificationKind.ProductionPlan, "Изменился дневной план: Цех, 15.12"));
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.ProductionShift, "Не выполнен план смены: SHF-1 — 85 %"));
        Assert.Equal("info", NotificationCatalog.Severity(UserNotificationKind.ProductionShift, "Смена SHF-1 открыта: Цех"));
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.MaterialNeed, "Нехватка сырья под план: неделя 14.12 — 20.12.2026"));
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.MaterialNeed, "Сырьё под план отклонено: Мука"));
        Assert.Equal("info", NotificationCatalog.Severity(UserNotificationKind.MaterialNeed, "Сырьё поступило и готово к производству: неделя 14.12 — 20.12.2026"));
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.ProductionWaste, "Отходы выше нормы: смена SHF-1"));
        Assert.Equal("warning", NotificationCatalog.Severity(UserNotificationKind.ProductionEvaporation, "Испарение вне нормы: смена SHF-1"));
        Assert.Equal("info", NotificationCatalog.Severity(UserNotificationKind.ProductionEvaporation, "Испарение ждёт подтверждения: смена SHF-1"));
        Assert.All(new[] { UserNotificationKind.ProductionPlan, UserNotificationKind.ProductionShift, UserNotificationKind.MaterialNeed },
            k => Assert.Equal(NotificationCatalog.Tasks, NotificationCatalog.Of(k).Category));
    }
}

/// <summary>
/// Уведомления производства (этап 10) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): «не выполнен план» по прошедшему
/// дню — начальнику, мастеру цеха и ответственным, один раз, после закрытия смен дня (или в полдень следующего дня), с отметкой в истории;
/// «изменился дневной план» — только у утверждённого плана, мастеру и ответственному за продукт, не тому, кто изменил; брак сырья под план —
/// начальнику производства.
/// </summary>
public class ProductionNotificationDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] PlannerPerms = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionPlan];

    private sealed record Org(string S, Department Shop, User Boss, User Master, User Responsible, User Outsider, ProductionRecipe Cake, Guid Warehouse);

    /// <summary>Цех с мастером (справочник), начальник производства (право в роли), ответственный за продукт, посторонний, техкарта «Кекс» в кг.</summary>
    private async Task<Org> SeedAsync()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
        var shop = new Department { Code = $"nt-{s}", Name = $"Цех уведомлений {s}" };
        User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = shop };
        var (boss, master, responsible, outsider) = (Person("nt-boss", "Начальник"), Person("nt-mst", "Мастер"), Person("nt-resp", "Ответственный"), Person("nt-out", "Посторонний"));
        var role = new Role { Name = $"Начальник уведомлений {s}" };
        role.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
        boss.Roles.Add(new UserRole { Role = role });
        var workshop = new ProductionWorkshop { Department = shop };
        workshop.Members.Add(new ProductionWorkshopMember { User = master });
        var cake = new ProductionRecipe { Code = $"NT-{s}", Name = $"Кекс {s}", OutputName = "Кекс", OutputUnit = "кг", OutputQuantity = 100, Status = ProductionRecipeStatus.Active };
        db.AddRange(shop, role, boss, master, responsible, outsider, workshop, cake);
        await db.SaveChangesAsync();
        var central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
        return new Org(s, shop, boss, master, responsible, outsider, cake, central);
    }

    private async Task<T> As<T>(User user, string[] permissions, Func<IServiceProvider, ProcurementContext, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        var ctx = await scope.ServiceProvider.GetRequiredService<ProcurementRequestService>().ContextAsync(user.Id, permissions.ToHashSet(), CancellationToken.None);
        return await act(scope.ServiceProvider, ctx);
    }

    private async Task<List<UserNotification>> NotesAsync(string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        return await db.UserNotifications.AsNoTracking().Where(n => n.Title == title).ToListAsync();
    }

    private async Task<ProductionReminderResult> RemindAsync(DateOnly today, TimeOnly now)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProductionReminderService>().RemindAsync(today, now, CancellationToken.None);
    }

    [PostgresFact]
    public async Task Missed_day_plan_notifies_boss_masters_and_responsible_once_after_the_day_shifts_close()
    {
        var org = await SeedAsync();
        // Неделя далеко в будущем — дни других тестов в неё не попадают. Вт — выполнен, Ср — недобор, Чт — заданий нет вовсе.
        var week = ProductionPlanRules.WeekStart(new DateOnly(2034, 2, 6).AddDays(Random.Shared.Next(0, 400) * 7));
        var (tue, wed, thu) = (week.AddDays(1), week.AddDays(2), week.AddDays(3));
        Guid planId, draftShift;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var plan = new ProductionWeekPlan { Number = $"NTP-{org.S}", DepartmentId = org.Shop.Id, WeekStart = week, Status = ProductionPlanStatus.Approved, CreatedById = org.Boss.Id };
            var line = new ProductionWeekPlanLine
            {
                Plan = plan, LineNo = 1, RecipeCode = org.Cake.Code, RecipeId = org.Cake.Id, ProductName = org.Cake.Name, Unit = "кг", Quantity = 1500,
                ResponsibleId = org.Responsible.Id,
            };
            ProductionDayPlan Day(DateOnly date, decimal qty) => new() { Plan = plan, Line = line, Date = date, Quantity = qty };
            var (dTue, dWed, dThu) = (Day(tue, 300), Day(wed, 800), Day(thu, 400));
            ProductionOrder Order(ProductionDayPlan day, string no, Guid? responsible) => new()
            {
                Number = $"NTO-{org.S}-{no}", RecipeId = org.Cake.Id, DepartmentId = org.Shop.Id, WarehouseId = org.Warehouse, PlannedQty = day.Quantity, PlannedDate = day.Date,
                Status = ProductionOrderStatus.InProgress, CreatedById = org.Boss.Id, ResponsibleId = responsible, DayPlanId = day.Id,
            };
            var (oTue, oWed) = (Order(dTue, "T", null), Order(dWed, "W", org.Outsider.Id));
            var n = 0;
            ProductionShift Shift(ProductionOrder o, DateOnly date, ProductionShiftStatus status, decimal? good) => new()
            {
                Number = $"NTS-{org.S}-{++n}", Order = o, ShiftDate = date, ShiftNo = n, OperatorId = org.Boss.Id, SupervisorId = org.Master.Id, Status = status,
                GoodOutput = good, CreatedById = org.Boss.Id,
            };
            var open = Shift(oWed, wed, ProductionShiftStatus.Draft, null);
            db.AddRange(plan, line, dTue, dWed, dThu, oTue, oWed, Shift(oTue, tue, ProductionShiftStatus.Approved, 300), Shift(oWed, wed, ProductionShiftStatus.Closed, 450),
                Shift(oWed, wed, ProductionShiftStatus.Approved, 150), open);
            await db.SaveChangesAsync();
            (planId, draftShift) = (plan.Id, open.Id);
        }

        var wedTitle = ProductionPlanRules.MissedTitle(org.Shop.Name, wed);
        var thuTitle = ProductionPlanRules.MissedTitle(org.Shop.Name, thu);

        // Ночью после дня — рано; утром, пока смена дня открыта, — ждём; вторник выполнен — его нет.
        await RemindAsync(thu, new TimeOnly(5, 0));
        await RemindAsync(thu, new TimeOnly(8, 0));
        Assert.Empty(await NotesAsync(wedTitle));
        Assert.Empty(await NotesAsync(ProductionPlanRules.MissedTitle(org.Shop.Name, tue)));

        // Полдень следующего дня — уведомление, даже если смена так и не закрыта: 450 + 150 из 800 кг. Начальники производства — все с правом
        // (в общей тестовой базе их несколько), поэтому сверяются люди этого цеха; ответственный задания (здесь — «посторонний») тоже получает.
        var ours = new[] { org.Boss.Id, org.Master.Id, org.Responsible.Id, org.Outsider.Id };
        await RemindAsync(thu, new TimeOnly(12, 30));
        var notes = await NotesAsync(wedTitle);
        Assert.Equal(ours.Order(), notes.Select(x => x.RecipientId).Where(ours.Contains).Order());
        Assert.Equal(notes.Count, notes.Select(x => x.RecipientId).Distinct().Count());
        Assert.All(notes, x => Assert.Equal((UserNotificationKind.ProductionPlan, $"«{org.Cake.Name}»: выпущено 600 из 800 кг (75 %)", $"/production/plan?week={week:yyyy-MM-dd}&workshop={org.Shop.Id}"),
            (x.Kind, x.Body, x.Link)));

        // Повтор — без дублей; в истории плана — одна отметка от системы.
        await RemindAsync(thu, new TimeOnly(13, 0));
        await RemindAsync(thu.AddDays(1), new TimeOnly(9, 0));
        Assert.Equal(notes.Count, (await NotesAsync(wedTitle)).Count);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var events = await db.ProcurementAuditLogs.AsNoTracking()
                .Where(e => e.DocType == ProductionPlanRules.PlanDoc && e.DocId == planId && e.Action == ProductionReminderService.MissedAction).ToListAsync();
            var wedEvent = Assert.Single(events, e => e.Text.StartsWith($"Не выполнен план дня {wed:dd.MM.yyyy}"));
            Assert.Null(wedEvent.ActorId);
            Assert.Equal($"Не выполнен план дня {wed:dd.MM.yyyy} — «{org.Cake.Name}»: выпущено 600 из 800 кг (75 %)", wedEvent.Text);
        }

        // Четверг без заданий: на следующий день утром (смен нет — ждать нечего) — «0 из 400»; ответственному задания нет — только мастер, начальник, ответственный продукта.
        var thuNotes = await NotesAsync(thuTitle);
        Assert.Equal(new[] { org.Boss.Id, org.Master.Id, org.Responsible.Id }.Order(), thuNotes.Select(x => x.RecipientId).Where(ours.Contains).Order());
        Assert.All(thuNotes, x => Assert.Equal($"«{org.Cake.Name}»: выпущено 0 из 400 кг (0 %)", x.Body));
        Assert.NotEqual(Guid.Empty, draftShift);
    }

    [PostgresFact]
    public async Task Changing_days_of_an_approved_plan_notifies_masters_and_the_responsible_but_not_the_author()
    {
        var org = await SeedAsync();
        // План — не дальше года вперёд; цех свой, поэтому неделя может совпасть с другими тестами.
        var week = ProductionPlanRules.WeekStart(FieldClock.Today).AddDays(Random.Shared.Next(3, 40) * 7);
        var plans = (IServiceProvider sp) => sp.GetRequiredService<ProductionPlanService>();
        var id = await As(org.Boss, PlannerPerms, (sp, c) => plans(sp).CreateAsync(c, new PlanCreateInput(org.Shop.Id, week), default));
        var view = await As(org.Boss, PlannerPerms, (sp, c) => plans(sp).GetAsync(c, id, default));
        view = await As(org.Boss, PlannerPerms, (sp, c) =>
            plans(sp).SaveLinesAsync(c, id, new PlanLinesInput([new PlanLineInput(null, org.Cake.Id, 500, org.Responsible.Id, null)], null, view.Version), default));
        var key = view.Lines.Single().Key;

        // Черновик ещё не действует — дни меняются молча.
        view = await As(org.Boss, PlannerPerms, (sp, c) => plans(sp).SaveDaysAsync(c, id, new PlanDaysInput([new PlanDayCellInput(key, null, week, 200)], null, view.Version), default));
        Assert.Empty(await NotesAsync(ProductionPlanRules.DayChangedTitle(org.Shop.Name, [week])));

        view = await As(org.Boss, PlannerPerms, (sp, c) => plans(sp).ApproveAsync(c, id, new PlanReasonInput(null, view.Version), default));
        Assert.Equal(ProductionPlanStatus.Approved, view.Status);
        view = await As(org.Boss, PlannerPerms, (sp, c) => plans(sp).SaveDaysAsync(c, id,
            new PlanDaysInput([new PlanDayCellInput(key, null, week.AddDays(1), 150), new PlanDayCellInput(key, null, week.AddDays(2), 50)], "Перенос сырья", view.Version), default));
        var title = ProductionPlanRules.DayChangedTitle(org.Shop.Name, [week.AddDays(1), week.AddDays(2)]);
        var notes = await NotesAsync(title);
        Assert.Equal(new[] { org.Master.Id, org.Responsible.Id }.Order(), notes.Select(n => n.RecipientId).Order());
        var before = view.Lines.Single().Days.ToDictionary(d => d.Date, d => d.Quantity);
        Assert.All(notes, n =>
        {
            Assert.Equal(UserNotificationKind.ProductionPlan, n.Kind);
            Assert.Contains($"«{org.Cake.Name}» {week.AddDays(1):dd.MM}:", n.Body);
            Assert.Contains("стало 150 кг", n.Body);
            Assert.DoesNotContain("Перенос сырья", n.Body);
        });
        Assert.Equal(150m, before[week.AddDays(1)]);
    }

    [PostgresFact]
    public async Task Rejected_raw_material_needed_by_the_plan_reaches_the_production_boss()
    {
        var org = await SeedAsync();
        var today = new DateOnly(2036, 4, 7).AddDays(Random.Shared.Next(0, 400) * 7);
        var week = ProductionPlanRules.WeekStart(today);
        Guid item, spare;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            var flour = new ProcurementItem { Sku = $"NT-{org.S}", Name = $"Мука {org.S}", CategoryId = raw, UnitCode = "кг" };
            var salt = new ProcurementItem { Sku = $"NTS-{org.S}", Name = $"Соль {org.S}", CategoryId = raw, UnitCode = "кг" };
            db.AddRange(flour, salt, new ProductionMaterialNeed
            {
                WeekStart = week, Item = flour, Unit = "кг", Days = "[]", Workshops = org.Shop.Name, IsActive = true, PlannedQty = 500, RemainingQty = 300, ShortageQty = 300,
                NeededBy = today.AddDays(1), Status = ProductionNeedStatus.PurchaseRequired,
            });
            await db.SaveChangesAsync();
            (item, spare) = (flour.Id, salt.Id);
        }

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            var notifier = scope.ServiceProvider.GetRequiredService<UserNotifier>();
            await ProductionNeedService.RejectedAsync(db, notifier, item, $"Мука {org.S}", "партия B-1", org.Master.Id, today, CancellationToken.None);
            // Сырьё, которого план не требует, — никого не тревожит.
            await ProductionNeedService.RejectedAsync(db, notifier, spare, $"Соль {org.S}", "партия B-2", org.Master.Id, today, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        var notes = await NotesAsync($"Сырьё под план отклонено: Мука {org.S}");
        var note = Assert.Single(notes, n => n.RecipientId == org.Boss.Id);
        Assert.Equal((UserNotificationKind.MaterialNeed, $"партия B-1; осталось обеспечить под план: 300 кг; нужно к {today.AddDays(1):dd.MM}; цеха: {org.Shop.Name}", $"/procurement/needs?week={week:yyyy-MM-dd}"),
            (note.Kind, note.Body, note.Link));
        Assert.DoesNotContain(notes, n => n.RecipientId == org.Master.Id || n.RecipientId == org.Outsider.Id);
        Assert.Empty(await NotesAsync($"Сырьё под план отклонено: Соль {org.S}"));
    }
}
