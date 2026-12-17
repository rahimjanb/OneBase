using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>Правила показателей производства без базы: проценты, итоги периода (брак в %, испарение, явка), эффективность работников.</summary>
public class ProductionDashboardRulesTests
{
    private static readonly Guid Shop = Guid.NewGuid();

    private static DashFact Fact(decimal? plan, decimal? fact, string unit = "кг", decimal defect = 0, int present = 0, int late = 0, int absent = 0, decimal? pieceKg = null,
        DateOnly? date = null) =>
        new(Guid.NewGuid(), Shop, date ?? new DateOnly(2031, 3, 3), unit, plan, fact, defect, 2, false, 0, 0, false, 15, false, present + late + absent, present, late, absent,
            pieceKg);

    [Fact]
    public void Totals_sum_plan_and_fact_per_unit_and_count_defects_only_against_output_that_converts_to_kilograms()
    {
        Assert.Equal(102.5m, ProductionDashboardRules.Percent(2000, 2050));
        Assert.Null(ProductionDashboardRules.Percent(0, 10));

        var kg = Fact(1000, 950, defect: 50, present: 2, late: 1, absent: 1);
        var piece = Fact(500, 400, "шт", defect: 10, pieceKg: 0.5m);
        var liters = Fact(null, 30, "л", defect: 5);
        var t = ProductionDashboardRules.Totals([kg, piece, liters], [new(Shop, kg.Date, "кг", 1000), new(Shop, kg.Date, "кг", 1000)]);
        Assert.Equal([("кг", 2000m, 950m, (decimal?)47.5m), ("шт", 0m, 400m, null), ("л", 0m, 30m, null)], t.Units.Select(u => (u.Unit, u.Plan, u.Fact, u.Percent)));
        // Брак 50 + 10 кг к (950 + 50) + (400 × 0,5 + 10) кг; литры в массу не переводятся и в процент не входят.
        Assert.Equal((65m, 4.96m), (t.DefectKg, t.DefectPercent!.Value));
        Assert.Equal((6m, 45, 3, 0, 4, 2, 1, 1), (t.WasteKg, t.DowntimeMinutes, t.Shifts, t.Pending, t.Crew, t.Present, t.Late, t.Absent));
        Assert.Null(t.EvaporationPercent);
        var empty = ProductionDashboardRules.Totals([], []);
        Assert.Equal((0, (decimal?)null, 0), (empty.Units.Count, empty.DefectPercent, empty.Shifts));
    }

    [Fact]
    public void Workers_count_worked_shifts_lateness_absence_plan_percent_and_output_per_worker_in_their_main_unit()
    {
        var a = Fact(1000, 950, present: 1, late: 1, absent: 1);
        var b = Fact(1000, 1100, present: 2);
        var facts = new Dictionary<Guid, DashFact> { [a.ShiftId] = a, [b.ShiftId] = b };
        var crew = new List<DashCrew>
        {
            new(a.ShiftId, "1", "Алиев", "Тестомес", ProductionCrewAttendance.Present), new(b.ShiftId, "1", "Алиев", "Тестомес", ProductionCrewAttendance.Present),
            new(a.ShiftId, "2", "Бекова", null, ProductionCrewAttendance.Late), new(b.ShiftId, "2", "Бекова", null, ProductionCrewAttendance.Present),
            new(a.ShiftId, "3", "Валиев", null, ProductionCrewAttendance.Absent),
        };
        var workers = ProductionDashboardRules.Workers(crew, facts, new Dictionary<Guid, string> { [Shop] = "Цех кексов" });
        Assert.Equal([("Алиев", 2, 0, 0, (decimal?)102.5m, (decimal?)512.5m, "кг"), ("Бекова", 2, 1, 0, 102.5m, 512.5m, "кг"), ("Валиев", 0, 0, 1, null, null, null)],
            workers.Select(w => (w.Name, w.Shifts, w.Late, w.Absent, w.PlanPercent, w.OutputPerShift, w.Unit)));
        Assert.All(workers, w => Assert.Equal("Цех кексов", w.Workshop));
    }
}

/// <summary>
/// Показатели производства (этап 9) на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): неделя к неделе, день к дню,
/// цех к цеху, план к факту; брак, отходы, испарение, сырьё, недостаток, простои, работники; начальник и руководство видят всё, мастер цеха —
/// свой цех, мастер смены — свои смены, без прав — 403.
/// </summary>
public class ProductionDashboardDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly string[] Boss = [Permissions.ProcurementRequest, Permissions.ProductionRead, Permissions.ProductionPlan];
    private static readonly string[] Director = [Permissions.ProcurementRequest, Permissions.ProductionRead];
    private static readonly string[] Floor = [Permissions.ProcurementRequest];

    private async Task<ProductionWeekDashboard> As(User user, string[] permissions, DateOnly week, Guid? workshop = null)
    {
        using var scope = fixture.Services.CreateScope();
        var ctx = await scope.ServiceProvider.GetRequiredService<ProcurementRequestService>().ContextAsync(user.Id, permissions.ToHashSet(), CancellationToken.None);
        return await scope.ServiceProvider.GetRequiredService<ProductionDashboardService>().DashboardAsync(ctx, week, workshop, CancellationToken.None);
    }

    [PostgresFact]
    public async Task Dashboard_compares_weeks_days_and_workshops_and_shows_each_user_only_what_they_may_see()
    {
        var s = Guid.NewGuid().ToString("N")[..6];
        // Неделя далеко в будущем — данные других тестов в неё не попадают.
        var start = ProductionPlanRules.WeekStart(new DateOnly(2031, 3, 5).AddDays(Random.Shared.Next(0, 400) * 7));
        var prev = start.AddDays(-7);
        User boss, director, master, floor, worker;
        Guid shopA, shopB;
        string nameA, nameB;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await DbSeeder.SeedProcurementAsync(db, CancellationToken.None);
            var a = new Department { Code = $"dsa-{s}", Name = $"Цех кексов {s}" };
            var b = new Department { Code = $"dsb-{s}", Name = $"Цех пряников {s}" };
            User Person(string login, string name) => new() { Login = $"{login}-{s}", FullName = $"{name} {s}", Department = a };
            (boss, director, master, floor, worker) = (Person("ds-boss", "Начальник"), Person("ds-dir", "Директор"), Person("ds-mst", "Мастер цеха"), Person("ds-floor", "Мастер смены"),
                Person("ds-wrk", "Работник"));
            var bossRole = new Role { Name = $"Начальник показателей {s}" };
            bossRole.Permissions.Add(new RolePermission { Code = Permissions.ProductionPlan });
            boss.Roles.Add(new UserRole { Role = bossRole });
            var wa = new ProductionWorkshop { Department = a };
            var wb = new ProductionWorkshop { Department = b };
            wa.Members.Add(new ProductionWorkshopMember { User = master });
            db.AddRange(a, b, bossRole, boss, director, master, floor, worker, wa, wb);
            await db.SaveChangesAsync();
            (shopA, shopB, nameA, nameB) = (a.Id, b.Id, a.Name, b.Name);

            var raw = await db.ProcurementCategories.Where(c => c.Code == "raw_materials").Select(c => c.Id).SingleAsync();
            var central = await db.ProcurementWarehouses.Where(w => w.IsDefault).Select(w => w.Id).SingleAsync();
            var flour = new ProcurementItem { Sku = $"DS-{s}", Name = $"Мука {s}", CategoryId = raw, UnitCode = "кг" };
            var cake = new ProductionRecipe { Code = $"DSA-{s}", Name = $"Кекс {s}", OutputName = "Кекс", OutputUnit = "кг", OutputQuantity = 1000, Status = ProductionRecipeStatus.Active };
            var gingerbread = new ProductionRecipe
            {
                Code = $"DSB-{s}", Name = $"Пряник {s}", OutputName = "Пряник", OutputUnit = "шт", OutputQuantity = 1000, PieceKg = 0.5m, Status = ProductionRecipeStatus.Active,
            };
            ProductionOrder Order(ProductionRecipe r, Department d, string no) => new()
            {
                Number = $"DS-{s}-{no}", Recipe = r, Department = d, WarehouseId = central, PlannedQty = 1000, PlannedDate = start, Status = ProductionOrderStatus.Released,
                CreatedById = boss.Id,
            };
            var (orderA, orderB) = (Order(cake, a, "A"), Order(gingerbread, b, "B"));
            var n = 0;
            ProductionShift Shift(ProductionOrder o, DateOnly date, ProductionShiftStatus status, decimal good, decimal? plan, decimal? waste, User? supervisor = null) => new()
            {
                Number = $"DSH-{s}-{++n}", Order = o, ShiftDate = date, ShiftNo = 1, OperatorId = boss.Id, SupervisorId = (supervisor ?? master).Id, Status = status,
                GoodOutput = good, WasteKg = waste, CreatedById = boss.Id, OpenedAt = DateTimeOffset.UtcNow,
                Report = ProductionShiftCrewRules.Serialize(new ShiftSummary(plan, 1000, o.Recipe!.OutputUnit, good, null, 0, waste, null, null, 0, 0, 0, 0, 0, 0, [])),
            };
            var a1 = Shift(orderA, start, ProductionShiftStatus.Approved, 950, 1000, 10);
            var a2 = Shift(orderA, start.AddDays(1), ProductionShiftStatus.Closed, 1100, 1000, 5);
            var a0 = Shift(orderA, prev, ProductionShiftStatus.Approved, 700, 800, 0);
            var draft = Shift(orderA, start.AddDays(2), ProductionShiftStatus.Draft, 999, 1000, 0);
            var b1 = Shift(orderB, start, ProductionShiftStatus.Closed, 400, 500, null, floor);
            db.AddRange(flour, cake, gingerbread, orderA, orderB, a1, a2, a0, draft, b1);
            a1.Defects.Add(new ProductionShiftDefect { StageNo = 1, Name = "Брак", QuantityKg = 50 });
            b1.Defects.Add(new ProductionShiftDefect { StageNo = 1, Name = "Брак", QuantityKg = 10 });
            db.AddRange(new ProductionShiftDowntime { Shift = a1, StartedAt = DateTimeOffset.UtcNow, Minutes = 30, Reason = ProductionDowntimeReason.Equipment, CreatedById = boss.Id },
                new ProductionShiftDowntime { Shift = a0, StartedAt = DateTimeOffset.UtcNow, Minutes = 60, Reason = ProductionDowntimeReason.Power, CreatedById = boss.Id });
            var people = new Dictionary<string, User>();
            ProductionShiftCrewMember Crew(ProductionShift sh, string name, ProductionCrewAttendance at)
            {
                // В составе — пользователь или сотрудник HR (ограничение базы); ключ работника в показателях — его пользователь.
                if (!people.TryGetValue(name, out var u))
                {
                    db.Users.Add(u = people[name] = new User { Login = $"ds-{name}-{s}".ToLowerInvariant(), FullName = $"{name} {s}", Department = a });
                }

                return new ProductionShiftCrewMember { Shift = sh, UserId = u.Id, Name = $"{name} {s}", Attendance = at, AddedById = boss.Id };
            }

            db.AddRange(Crew(a1, "Алиев", ProductionCrewAttendance.Present), Crew(a1, "Бекова", ProductionCrewAttendance.Late), Crew(a1, "Валиев", ProductionCrewAttendance.Absent),
                Crew(a2, "Алиев", ProductionCrewAttendance.Present), Crew(a2, "Бекова", ProductionCrewAttendance.Present), Crew(a0, "Алиев", ProductionCrewAttendance.Present),
                Crew(b1, "Гулова", ProductionCrewAttendance.Present));
            a1.Materials.Add(new ProductionShiftMaterial { Item = flour, Kind = ProductionShiftMaterialKind.Weighed, Quantity = 1100 });
            a2.Materials.Add(new ProductionShiftMaterial { Item = flour, Kind = ProductionShiftMaterialKind.Weighed, Quantity = 1200 });
            a0.Materials.Add(new ProductionShiftMaterial { Item = flour, Kind = ProductionShiftMaterialKind.Weighed, Quantity = 800 });
            db.Add(new ProductionEvaporation
            {
                Shift = a1, StageNo = 2, StageName = "Выпечка", InputKg = 1000, OutputKg = 875, ActualKg = 125, ActualPercent = 12.5m, NormPercent = 10, DeviationPercent = 2.5m,
                OutOfRange = true, Status = ProductionEvaporationStatus.Pending, RecordedAt = DateTimeOffset.UtcNow,
            });
            var trim = new ProductionWasteCategory { Workshop = wa, Name = "Обрезь", Unit = "кг", Basis = ProductionWasteBasis.Percent, Norm = 0.5m };
            db.AddRange(trim, new ProductionShiftWaste
            {
                Shift = a1, Category = trim, CategoryName = "Обрезь", Unit = "кг", Basis = ProductionWasteBasis.Percent, Norm = 0.5m, Quantity = 10, AllowedQty = 4.75m, Exceeded = true,
                Reason = "Новая форма",
            });
            var plan = new ProductionWeekPlan { Number = $"DSP-{s}", Department = a, WeekStart = start, Status = ProductionPlanStatus.Approved, CreatedById = boss.Id };
            var old = new ProductionWeekPlan { Number = $"DSQ-{s}", Department = a, WeekStart = prev, Status = ProductionPlanStatus.Approved, CreatedById = boss.Id };
            var draftPlan = new ProductionWeekPlan { Number = $"DSR-{s}", Department = a, WeekStart = start, VersionNo = 2, Status = ProductionPlanStatus.Draft, CreatedById = boss.Id };
            ProductionDayPlan Day(ProductionWeekPlan p, DateOnly date, decimal qty) => new() { Plan = p, Key = Guid.NewGuid(), Date = date, Quantity = qty, Unit = "кг", ProductName = "Кекс", RecipeId = cake.Id, RecipeCode = cake.Code };
            db.AddRange(plan, old, draftPlan, Day(plan, start, 1000), Day(plan, start.AddDays(1), 1000), Day(old, prev, 800), Day(draftPlan, start, 5000));
            db.Add(new ProductionMaterialNeed
            {
                WeekStart = start, Item = flour, Unit = "кг", IsActive = true, PlannedQty = 2300, ShortageQty = 300, UncoveredQty = 100, Days = "[]", Workshops = a.Name,
                NeededBy = start, Late = true, Status = ProductionNeedStatus.PurchaseRequired, CalculatedAt = DateTimeOffset.UtcNow, StatusChangedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        // Начальник производства по цеху кексов: план и факт недели, брак, отходы, испарение, простои, явка; прошлая неделя; по дням.
        var d = await As(boss, Boss, start, shopA);
        Assert.Equal(("all", start), (d.Scope, d.WeekStart));
        Assert.Equal([("кг", 2000m, 2050m, (decimal?)102.5m)], d.Week.Units.Select(u => (u.Unit, u.Plan, u.Fact, u.Percent)));
        Assert.Equal((50m, (decimal?)2.38m, 15m, 1, 125m, (decimal?)12.5m, 1, 30), (d.Week.DefectKg, d.Week.DefectPercent, d.Week.WasteKg, d.Week.WasteExceeded,
            d.Week.EvaporationKg, d.Week.EvaporationPercent, d.Week.EvaporationOut, d.Week.DowntimeMinutes));
        Assert.Equal((2, 1, 5, 3, 1, 1), (d.Week.Shifts, d.Week.Pending, d.Week.Crew, d.Week.Present, d.Week.Late, d.Week.Absent));
        Assert.Equal([("кг", 800m, 700m, (decimal?)87.5m)], d.Previous.Units.Select(u => (u.Unit, u.Plan, u.Fact, u.Percent)));
        Assert.Equal(60, d.Previous.DowntimeMinutes);
        Assert.Equal(7, d.ByDay.Count);
        Assert.Equal([(950m, (decimal?)95m), (1100m, 110m)], d.ByDay.Take(2).Select(x => (x.Totals.Units.Single().Fact, x.Totals.Units.Single().Percent)));
        Assert.Empty(d.ByDay[2].Totals.Units);
        Assert.Equal([(2300m, 800m)], d.Raw.Select(r => (r.Used, r.Previous)));
        Assert.Equal([(ProductionDowntimeReason.Equipment, "оборудование", 30, 1)], d.Downtime.Select(x => (x.Reason, x.Label, x.Minutes, x.Count)));
        Assert.Equal([(300m, 100m, true)], d.Shortages.Select(x => (x.Shortage, x.Uncovered, x.Late)));
        Assert.Equal([$"DSH-{s}-2", $"DSH-{s}-1"], d.Shifts.Select(x => x.Number));
        var first = d.Shifts.Single(x => x.Number == $"DSH-{s}-1");
        Assert.Equal((95m, 50m, true, 12.5m, true, 30, 3, 2), (first.Percent!.Value, first.DefectKg, first.WasteExceeded, first.EvaporationPercent!.Value, first.EvaporationOut,
            first.DowntimeMinutes, first.Crew, first.Present));
        Assert.Equal([($"Алиев {s}", 2, 0, 0, (decimal?)102.5m, (decimal?)512.5m), ($"Бекова {s}", 2, 1, 0, 102.5m, 512.5m), ($"Валиев {s}", 0, 0, 1, null, null)],
            d.Workers.Select(w => (w.Name, w.Shifts, w.Late, w.Absent, w.PlanPercent, w.OutputPerShift)));

        // Цех к цеху: у цеха пряников нет недельного плана — план из смены; брак в % через массу штуки.
        d = await As(director, Director, start);
        Assert.Equal("all", d.Scope);
        var shops = d.ByWorkshop.Where(w => w.DepartmentId == shopA || w.DepartmentId == shopB).ToList();
        Assert.Equal([nameA, nameB], shops.Select(w => w.Name));
        var bRow = shops.Single(w => w.DepartmentId == shopB).Week;
        Assert.Equal([("шт", 500m, 400m, (decimal?)80m)], bRow.Units.Select(u => (u.Unit, u.Plan, u.Fact, u.Percent)));
        Assert.Equal(4.76m, bRow.DefectPercent);

        // Мастер цеха — только свой цех; чужой по фильтру — 403. Мастер смены — только своя смена. Без прав — 403.
        d = await As(master, Floor, start);
        Assert.Equal("workshops", d.Scope);
        Assert.Equal([shopA], d.Workshops.Select(w => w.DepartmentId));
        Assert.Equal([nameA], d.ByWorkshop.Select(w => w.Name));
        Assert.Equal(2050m, d.Week.Units.Single().Fact);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => As(master, Floor, start, shopB));
        d = await As(floor, Floor, start);
        Assert.Equal("shifts", d.Scope);
        Assert.Equal([$"DSH-{s}-5"], d.Shifts.Select(x => x.Number));
        Assert.Equal([("шт", 500m, 400m)], d.Week.Units.Select(u => (u.Unit, u.Plan, u.Fact)));
        Assert.Empty(d.Shortages);
        var denied = await Assert.ThrowsAsync<FieldForbiddenException>(() => As(worker, Floor, start));
        Assert.Equal(ProductionDashboardService.Denied, denied.Message);
    }
}
