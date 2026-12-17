using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Hr;
using OneBase.Application.Procurement;
using OneBase.Application.Work;
using OneBase.Domain.Hr;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

/// <summary>Смена на доске цеха: документ, задание и продукт, план смены и факт, мастер, время, явка состава, простои.</summary>
public sealed record ShiftBoardShift(Guid Id, string Number, ProductionShiftKind Kind, int ShiftNo, ProductionShiftStatus Status, bool Opened, Guid OrderId, string OrderNumber,
    string ProductName, string Unit, decimal? PlanQty, decimal? GoodOutput, Guid? MasterId, string? MasterName, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int Crew,
    int Present, int Absent, int Unchecked, int DowntimeMinutes);

/// <summary>Задание дня цеха (выпущено или в работе): деление по сменам из дневного плана и номера смен, уже открытых по нему.</summary>
public sealed record ShiftBoardTask(Guid OrderId, string Number, string ProductName, string Unit, decimal PlannedQty, ProductionOrderStatus Status,
    IReadOnlyList<PlanShiftView> Shifts, IReadOnlyList<int> OpenedShiftNos);

public sealed record ShiftBoardWorkshop(Guid DepartmentId, string Name, int ShiftsPerDay, IReadOnlyList<ShiftWindow> Windows, IReadOnlyList<ShiftBoardShift> Shifts,
    IReadOnlyList<ShiftBoardTask> Tasks, bool CanOpen, bool IsMaster);

/// <summary>Смены цехов за день: начальнику производства и всем, кому открыто «Производство», — все цеха, мастеру — свои.</summary>
public sealed record ShiftBoard(DateOnly Date, DateOnly Today, IReadOnlyList<ShiftBoardWorkshop> Workshops, bool Planner);

/// <summary>Задание для открытия смены: продукт, план, дата, деление дня по сменам, уже открытые номера смен.</summary>
public sealed record ShiftOpenOrder(Guid Id, string Number, Guid RecipeId, string RecipeCode, string ProductName, string Unit, decimal PlannedQty, DateOnly PlannedDate,
    ProductionOrderStatus Status, IReadOnlyList<PlanShiftView> Shifts, IReadOnlyList<int> OpenedShiftNos);

public sealed record ShiftCrewSeed(Guid? EmployeeId, Guid? UserId, string Name, string? Position, ProductionCrewAttendance Attendance);

/// <summary>Смена цеха с тем же номером уже открыта по другому заданию: мастер, время и состав — подставляются (это та же смена).</summary>
public sealed record ShiftSlotTemplate(int ShiftNo, Guid ShiftId, string Number, Guid? MasterId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<ShiftCrewSeed> Crew);

/// <summary>
/// Форма открытия смены: цех, дата, время смен по умолчанию, задания цеха, кого можно назначить мастером (начальнику производства — мастера,
/// руководители и сотрудники цеха; мастеру — только он сам), уже открытые смены дня для подстановки.
/// </summary>
public sealed record ShiftOpenForm(Guid DepartmentId, string DepartmentName, DateOnly Date, DateOnly Today, int ShiftsPerDay, IReadOnlyList<ShiftWindow> Windows,
    IReadOnlyList<ShiftOpenOrder> Orders, IReadOnlyList<PlanPerson> Masters, Guid? DefaultMasterId, bool CanPickMaster, bool CanOverlap, IReadOnlyList<ShiftSlotTemplate> Slots);

/// <summary>Другая смена, в которой человек уже стоит в это время.</summary>
public sealed record ShiftBusy(Guid ShiftId, string Number, string DepartmentName, DateOnly Date, int ShiftNo, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>
/// Кандидат в состав: работающий сотрудник Verifix из производства (UserId — связанный пользователь OneBase), должность и график, из
/// подразделений ли цеха и из какого подразделения, день по табелю (код и причина, план начала, приход), опыт — смен на этом продукте и в этом
/// цехе за 90 дней, занятость в пересекающейся смене, уже в этой смене, предложен автоподбором.
/// </summary>
public sealed record ShiftCandidate(string Key, Guid? EmployeeId, Guid? UserId, string Name, string? Position, string? Schedule, bool InWorkshop, string? Day, string? DayReason,
    DateTime? PlanBegin, DateTime? FirstIn, int Experience, int WorkshopShifts, ShiftBusy? Busy, bool InShift, bool Suggested, string? Division = null);

/// <summary>
/// Кандидаты в состав смены. WorkshopLinked — у цеха привязаны подразделения Verifix; ProductionLinked — производство вообще связано с Verifix
/// (без этого ставить в смену некого).
/// </summary>
public sealed record ShiftCandidates(DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<ShiftCandidate> Items, int DefaultCount, int Suggested, bool CanOverlap,
    bool WorkshopLinked = true, bool ProductionLinked = true);

public sealed record ShiftCandidateQuery(Guid? DepartmentId, DateOnly? Date = null, int ShiftNo = 1, DateTimeOffset? StartsAt = null, DateTimeOffset? EndsAt = null,
    Guid? OrderId = null, Guid? ShiftId = null, string? Search = null, int? Count = null);

/// <summary>Человек в составе при открытии: сотрудник Verifix или пользователь, явка, выбран автоподбором, кого заменяет (номер в списке), комментарий.</summary>
public sealed record ShiftCrewPick(Guid? EmployeeId, Guid? UserId, ProductionCrewAttendance Attendance = ProductionCrewAttendance.Unchecked, bool Auto = false, int? Replaces = null,
    string? Comment = null);

/// <summary>
/// Открыть смену: цех, задание, дата и номер смены, время (по умолчанию — из настроек цеха), мастер, состав с проверенной явкой, подтверждение
/// начала; пересечение состава с другими сменами — только начальник производства с причиной.
/// </summary>
public sealed record ShiftOpenInput(Guid? DepartmentId, Guid? OrderId, DateOnly? Date, int ShiftNo, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, Guid? MasterId,
    IReadOnlyList<ShiftCrewPick>? Crew, bool Confirmed = false, string? OverlapReason = null, string? Line = null, Guid? ClientKey = null);

public sealed record ShiftCrewAddInput(Guid? EmployeeId, Guid? UserId, ProductionCrewAttendance Attendance = ProductionCrewAttendance.Unchecked, Guid? ReplacesId = null,
    string? Comment = null, string? OverlapReason = null);

public sealed record ShiftCrewUpdateInput(ProductionCrewAttendance Attendance, string? Comment = null, string? OverlapReason = null);

public sealed record ShiftDowntimeInput(DateTimeOffset? StartedAt, int Minutes, ProductionDowntimeReason Reason, string? Comment = null);

public sealed record ShiftMasterInput(Guid? MasterId, string? Reason);

/// <summary>
/// Управление сменами (этап 3 модуля производства). Начальник производства (право «План производства» или руководитель отдела «Производство»)
/// видит смены всех цехов, открывает смену любого цеха с любым мастером и меняет мастера открытой смены (причина обязательна). Мастер цеха
/// открывает смены своего цеха на себя, ведёт состав и явку, простои, заполняет отчёт и закрывает смену. Открытие: цех → задание дня → мастер →
/// работники — только работающие сотрудники Verifix из подразделений производства (ProductionCrewScope), вручную или автоподбором: цех, должность,
/// опыт на продукте, график и табель Verifix, отсутствия, занятость → явка → замена
/// отсутствующих → подтверждение. Один человек в двух пересекающихся по времени сменах — только с разрешения начальника производства (причина
/// записывается); смены одного цеха с той же датой и номером — одна смена (разные задания), там пересечения нет. Проверка — под блокировкой по
/// людям (pg_advisory_xact_lock), чтобы два мастера одновременно не поставили одного человека. Всё — в истории смены.
/// </summary>
public sealed class ProductionShiftCrewService(IAppDbContext db, IProcurementNumbers numbers, UserNotifier notifier, HrService hr, TimeProvider clock)
{
    private DateOnly Today => ProcurementBatchRules.Today(clock);

    private sealed record Shop(Guid DepartmentId, string Code, string Name, int ShiftsPerDay, TimeOnly? FirstShiftStart, int? ShiftHours);

    private sealed record Person(Guid? EmployeeId, Guid? UserId, string Name, string? Position, string? Schedule, long? DivisionId, string? Division = null);

    private sealed record BusyRow(Guid? EmployeeId, Guid? UserId, ShiftBusy Shift);

    private static long LockKey(Guid id) => BitConverter.ToInt64(id.ToByteArray(), 0);

    /// <summary>Ключ блокировки смены: состав, простои и закрытие одной смены идут по очереди.</summary>
    internal static long ShiftLockKey(Guid shiftId) => LockKey(shiftId) ^ 0x5348_4654_0000_0000;

    private Task<ProductionPlanService.PlanAccess> AccessAsync(ProcurementContext ctx, CancellationToken ct) => ProductionPlanService.ResolveAccessAsync(db, ctx, ct);

    private static void RequireSee(ProductionPlanService.PlanAccess access)
    {
        if (!access.SeesAny)
        {
            throw new FieldForbiddenException("Смены цехов видят начальник производства, мастера и сотрудники цехов и сотрудники с доступом к «Производству».");
        }
    }

    private static void RequireOpen(ProductionPlanService.PlanAccess access, Guid departmentId)
    {
        if (!access.Planner && !access.Master(departmentId))
        {
            throw new FieldForbiddenException("Смену цеха открывает начальник производства или мастер этого цеха.");
        }
    }

    private async Task<Shop> ShopAsync(Guid? departmentId, CancellationToken ct)
    {
        if (departmentId is not { } id)
        {
            throw new FieldValidationException("Выберите цех.");
        }

        return await db.ProductionWorkshops.AsNoTracking().Where(w => w.DepartmentId == id && w.IsActive)
                   .Select(w => new Shop(w.DepartmentId, w.Department!.Code, w.Department.Name, w.ShiftsPerDay, w.FirstShiftStart, w.ShiftHours)).FirstOrDefaultAsync(ct)
               ?? throw new FieldNotFoundException("Цех не найден среди действующих.");
    }

    // ---------- Доска смен ----------

    public async Task<ShiftBoard> BoardAsync(ProcurementContext ctx, DateOnly? date, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequireSee(access);
        var day = date ?? Today;
        var shops = (await db.ProductionWorkshops.AsNoTracking().Where(w => w.IsActive)
                .Select(w => new Shop(w.DepartmentId, w.Department!.Code, w.Department.Name, w.ShiftsPerDay, w.FirstShiftStart, w.ShiftHours)).ToListAsync(ct))
            .Where(w => access.Sees(w.DepartmentId)).OrderBy(w => w.Name).ToList();
        var ids = shops.Select(w => w.DepartmentId).ToList();
        var shifts = await db.ProductionShifts.AsNoTracking()
            .Where(s => s.ShiftDate == day && ids.Contains(s.Order!.DepartmentId) && s.Status != ProductionShiftStatus.Cancelled && s.Status != ProductionShiftStatus.Superseded)
            .Select(s => new
            {
                s.Id, s.Number, s.Kind, s.ShiftNo, s.Status, Opened = s.OpenedAt != null, s.OrderId, OrderNumber = s.Order!.Number, s.Order.DepartmentId, s.Order.DayPlanId,
                Product = s.Order.Recipe!.Name, Unit = s.Order.Recipe.OutputUnit, s.Order.PlannedQty, s.GoodOutput, s.SupervisorId,
                Master = s.Supervisor == null ? null : s.Supervisor.FullName, s.StartsAt, s.EndsAt, Crew = s.Crew.Count(),
                Present = s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Present || c.Attendance == ProductionCrewAttendance.Late),
                Absent = s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Absent), Unchecked = s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Unchecked),
                Downtime = s.Downtimes.Sum(d => (int?)d.Minutes) ?? 0,
            })
            .ToListAsync(ct);
        var tasks = await db.ProductionOrders.AsNoTracking()
            .Where(o => ids.Contains(o.DepartmentId) && o.PlannedDate == day && (o.Status == ProductionOrderStatus.Released || o.Status == ProductionOrderStatus.InProgress))
            .OrderBy(o => o.Number)
            .Select(o => new { o.Id, o.Number, o.DepartmentId, o.DayPlanId, Product = o.Recipe!.Name, Unit = o.Recipe.OutputUnit, o.PlannedQty, o.Status })
            .ToListAsync(ct);
        var splits = await SplitsAsync(shifts.Select(s => s.DayPlanId).Concat(tasks.Select(t => t.DayPlanId)), ct);
        var rows = shops.Select(w =>
        {
            var own = shifts.Where(s => s.DepartmentId == w.DepartmentId).OrderBy(s => s.ShiftNo).ThenBy(s => s.Number)
                .Select(s => new ShiftBoardShift(s.Id, s.Number, s.Kind, s.ShiftNo, s.Status, s.Opened, s.OrderId, s.OrderNumber, s.Product, s.Unit,
                    PlanOf(splits, s.DayPlanId, s.ShiftNo), s.GoodOutput, s.SupervisorId, s.Master, s.StartsAt, s.EndsAt, s.Crew, s.Present, s.Absent, s.Unchecked, s.Downtime))
                .ToList();
            var dayTasks = tasks.Where(t => t.DepartmentId == w.DepartmentId)
                .Select(t => new ShiftBoardTask(t.Id, t.Number, t.Product, t.Unit, t.PlannedQty, t.Status, SplitOf(splits, t.DayPlanId),
                    shifts.Where(s => s.OrderId == t.Id && s.Opened && s.Kind == ProductionShiftKind.Regular).Select(s => s.ShiftNo).Distinct().Order().ToList()))
                .ToList();
            return new ShiftBoardWorkshop(w.DepartmentId, w.Name, w.ShiftsPerDay, ProductionShiftCrewRules.Windows(day, w.ShiftsPerDay, w.FirstShiftStart, w.ShiftHours), own,
                dayTasks, access.Planner || access.Master(w.DepartmentId), access.Master(w.DepartmentId));
        }).ToList();
        return new ShiftBoard(day, Today, rows, access.Planner);
    }

    private async Task<Dictionary<Guid, List<PlanShiftView>>> SplitsAsync(IEnumerable<Guid?> dayPlanIds, CancellationToken ct)
    {
        var ids = dayPlanIds.Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        return (await db.ProductionDayPlanShifts.AsNoTracking().Where(x => ids.Contains(x.DayPlanId)).Select(x => new { x.DayPlanId, x.ShiftNo, x.Quantity }).ToListAsync(ct))
            .GroupBy(x => x.DayPlanId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.ShiftNo).Select(x => new PlanShiftView(x.ShiftNo, x.Quantity)).ToList());
    }

    private static List<PlanShiftView> SplitOf(Dictionary<Guid, List<PlanShiftView>> splits, Guid? dayPlanId) =>
        dayPlanId is { } id && splits.TryGetValue(id, out var list) ? list : [];

    private static decimal? PlanOf(Dictionary<Guid, List<PlanShiftView>> splits, Guid? dayPlanId, int shiftNo) =>
        SplitOf(splits, dayPlanId).FirstOrDefault(x => x.ShiftNo == shiftNo)?.Quantity;

    /// <summary>План смены: количество из деления дня плана по сменам (нет деления — пусто).</summary>
    internal static async Task<decimal?> ShiftPlanAsync(IAppDbContext db, Guid? dayPlanId, int shiftNo, CancellationToken ct) =>
        dayPlanId is { } id
            ? await db.ProductionDayPlanShifts.AsNoTracking().Where(x => x.DayPlanId == id && x.ShiftNo == shiftNo).Select(x => (decimal?)x.Quantity).FirstOrDefaultAsync(ct)
            : null;

    // ---------- Открытие смены ----------

    public async Task<ShiftOpenForm> OpenFormAsync(ProcurementContext ctx, Guid? departmentId, DateOnly? date, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        var shop = await ShopAsync(departmentId, ct);
        RequireOpen(access, shop.DepartmentId);
        var day = date ?? Today;
        var orders = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.DepartmentId == shop.DepartmentId && (o.Status == ProductionOrderStatus.Released || o.Status == ProductionOrderStatus.InProgress))
            .OrderBy(o => o.PlannedDate == day ? 0 : 1).ThenBy(o => o.PlannedDate).ThenBy(o => o.Number).Take(100)
            .Select(o => new { o.Id, o.Number, o.RecipeId, o.Recipe!.Code, o.Recipe.Name, o.Recipe.OutputUnit, o.PlannedQty, o.PlannedDate, o.Status, o.DayPlanId })
            .ToListAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToList();
        var opened = await db.ProductionShifts.AsNoTracking()
            .Where(s => orderIds.Contains(s.OrderId) && s.ShiftDate == day && s.OpenedAt != null && s.Kind == ProductionShiftKind.Regular
                        && (s.Status == ProductionShiftStatus.Draft || s.Status == ProductionShiftStatus.Closed || s.Status == ProductionShiftStatus.Approved))
            .Select(s => new { s.OrderId, s.ShiftNo }).ToListAsync(ct);
        var splits = await SplitsAsync(orders.Select(o => o.DayPlanId), ct);
        var masters = await MasterChoicesAsync(access, ctx, shop, ct);
        Guid? defaultMaster = access.Planner
            ? await db.ProductionWorkshopMembers.AsNoTracking().Where(m => m.Workshop!.DepartmentId == shop.DepartmentId && m.Role == ProductionWorkshopRoles.Master && m.User!.IsActive)
                .OrderBy(m => m.User!.FullName).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct)
            : ctx.UserId;
        if (access.Planner && access.Master(shop.DepartmentId))
        {
            defaultMaster = ctx.UserId;
        }

        return new ShiftOpenForm(shop.DepartmentId, shop.Name, day, Today, shop.ShiftsPerDay,
            ProductionShiftCrewRules.Windows(day, shop.ShiftsPerDay, shop.FirstShiftStart, shop.ShiftHours),
            orders.Select(o => new ShiftOpenOrder(o.Id, o.Number, o.RecipeId, o.Code, o.Name, o.OutputUnit, o.PlannedQty, o.PlannedDate, o.Status, SplitOf(splits, o.DayPlanId),
                opened.Where(x => x.OrderId == o.Id).Select(x => x.ShiftNo).Distinct().Order().ToList())).ToList(),
            masters, defaultMaster, access.Planner, access.Planner, await SlotsAsync(shop.DepartmentId, day, await ProductionCrewScope.DivisionsAsync(db, ct), ct));
    }

    /// <summary>Кого можно назначить мастером: начальнику производства — мастера цеха, руководители и сотрудники отдела-цеха; мастеру — он сам.</summary>
    private async Task<List<PlanPerson>> MasterChoicesAsync(ProductionPlanService.PlanAccess access, ProcurementContext ctx, Shop shop, CancellationToken ct)
    {
        if (!access.Planner)
        {
            return await db.Users.AsNoTracking().Where(u => u.Id == ctx.UserId).Select(u => new PlanPerson(u.Id, u.FullName)).ToListAsync(ct);
        }

        var members = await db.ProductionWorkshopMembers.AsNoTracking().Where(m => m.Workshop!.DepartmentId == shop.DepartmentId && m.User!.IsActive)
            .Select(m => new PlanPerson(m.UserId, m.User!.FullName)).ToListAsync(ct);
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.DepartmentId == shop.DepartmentId && h.User!.IsActive)
            .Select(h => new PlanPerson(h.UserId, h.User!.FullName)).ToListAsync(ct);
        var staff = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.DepartmentId == shop.DepartmentId || u.Roles.Any(r => r.Role.DepartmentId == shop.DepartmentId)))
            .Select(u => new PlanPerson(u.Id, u.FullName)).ToListAsync(ct);
        var first = members.Concat(heads).DistinctBy(p => p.Id).OrderBy(p => p.Name).ToList();
        return first.Concat(staff.Where(p => first.All(f => f.Id != p.Id)).OrderBy(p => p.Name)).ToList();
    }

    /// <summary>
    /// Уже открытые смены цеха за день (по номеру — последняя): мастер, время, состав. Подставить можно только тех, кого и сейчас можно поставить в
    /// смену: работающих сотрудников Verifix из производства.
    /// </summary>
    private async Task<List<ShiftSlotTemplate>> SlotsAsync(Guid departmentId, DateOnly day, HashSet<long> divisions, CancellationToken ct)
    {
        var rows = await db.ProductionShifts.AsNoTracking()
            .Where(s => s.Order!.DepartmentId == departmentId && s.ShiftDate == day && s.OpenedAt != null && s.StartsAt != null && s.EndsAt != null
                        && (s.Status == ProductionShiftStatus.Draft || s.Status == ProductionShiftStatus.Closed || s.Status == ProductionShiftStatus.Approved))
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => new
            {
                s.Id, s.Number, s.ShiftNo, s.SupervisorId, StartsAt = s.StartsAt!.Value, EndsAt = s.EndsAt!.Value,
                Crew = s.Crew.OrderBy(c => c.Name).Select(c => new ShiftCrewSeed(c.EmployeeId, c.UserId, c.Name, c.Position, c.Attendance)).ToList(),
            })
            .ToListAsync(ct);
        var latest = rows.GroupBy(r => r.ShiftNo).Select(g => g.First()).OrderBy(r => r.ShiftNo).ToList();
        var employeeIds = latest.SelectMany(r => r.Crew).Where(c => c.EmployeeId != null).Select(c => c.EmployeeId!.Value).Distinct().ToList();
        var divisionList = divisions.ToList();
        var eligible = employeeIds.Count == 0 || divisionList.Count == 0
            ? []
            : (await db.HrEmployees.AsNoTracking()
                .Where(e => employeeIds.Contains(e.Id) && e.Status == HrEmployeeStatus.Working && e.MissingSince == null && e.DivisionId != null
                            && divisionList.Contains(e.DivisionId.Value))
                .Select(e => e.Id).ToListAsync(ct)).ToHashSet();
        return latest.Select(r => new ShiftSlotTemplate(r.ShiftNo, r.Id, r.Number, r.SupervisorId, r.StartsAt, r.EndsAt,
            r.Crew.Where(c => c.EmployeeId is { } e && eligible.Contains(e)).ToList())).ToList();
    }

    // ---------- Подбор работников ----------

    public async Task<ShiftCandidates> CandidatesAsync(ProcurementContext ctx, ShiftCandidateQuery q, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        Shop shop;
        DateOnly day;
        int shiftNo;
        DateTimeOffset start, end;
        Guid? orderId = q.OrderId;
        var inShift = new List<(Guid? EmployeeId, Guid? UserId)>();
        if (q.ShiftId is { } shiftId)
        {
            var s = await db.ProductionShifts.AsNoTracking().Where(x => x.Id == shiftId)
                        .Select(x => new { x.Order!.DepartmentId, x.ShiftDate, x.ShiftNo, x.StartsAt, x.EndsAt, x.OrderId, x.SupervisorId, x.OpenedAt }).FirstOrDefaultAsync(ct)
                    ?? throw new FieldNotFoundException("Смена не найдена.");
            if (s.OpenedAt is null || s.StartsAt is null || s.EndsAt is null)
            {
                throw new FieldConflictException("Состав ведут у смены, открытой с составом.");
            }

            if (!access.Planner && s.SupervisorId != ctx.UserId)
            {
                throw new FieldForbiddenException("Состав смены ведёт её мастер или начальник производства.");
            }

            shop = await ShopAsync(s.DepartmentId, ct);
            (day, shiftNo, start, end, orderId) = (s.ShiftDate, s.ShiftNo, s.StartsAt.Value, s.EndsAt.Value, s.OrderId);
            inShift = (await db.ProductionShiftCrew.AsNoTracking().Where(c => c.ShiftId == shiftId).Select(c => new { c.EmployeeId, c.UserId }).ToListAsync(ct))
                .Select(c => (c.EmployeeId, c.UserId)).ToList();
        }
        else
        {
            shop = await ShopAsync(q.DepartmentId, ct);
            RequireOpen(access, shop.DepartmentId);
            day = q.Date ?? Today;
            shiftNo = Math.Clamp(q.ShiftNo, 1, 9);
            var w = ProductionShiftCrewRules.Window(day, shiftNo, shop.FirstShiftStart, shop.ShiftHours, shop.ShiftsPerDay);
            (start, end) = ((q.StartsAt ?? w.StartsAt).ToUniversalTime(), (q.EndsAt ?? w.EndsAt).ToUniversalTime());
            if (ProductionShiftCrewRules.WindowProblem(day, start, end) is { } problem)
            {
                throw new FieldValidationException(problem);
            }
        }

        var own = await HrDepartmentScope.DivisionsAsync(db, shop.Code, ct);
        var production = await ProductionCrewScope.DivisionsAsync(db, ct);
        production.UnionWith(own);
        var people = await CandidatePeopleAsync(own, production, q.Search, ct);
        var days = await DaysAsync(ctx, people.Select(p => p.Person), day, ct);
        var busy = await BusyAsync(people.Select(p => p.Person).ToList(), start, end, shop.DepartmentId, day, shiftNo, ct);
        var recipeCode = orderId is { } oid ? await db.ProductionOrders.AsNoTracking().Where(o => o.Id == oid).Select(o => o.Recipe!.Code).FirstOrDefaultAsync(ct) : null;
        var history = await HistoryAsync(shop.DepartmentId, day, ct);

        int Count(Person p, bool sameRecipe) => history.Count(h => Same(p, h.EmployeeId, h.UserId) && (!sameRecipe || h.Code == recipeCode));

        var list = people.Select(x =>
        {
            var p = x.Person;
            var d = p.EmployeeId is { } e ? days.GetValueOrDefault(e) : null;
            var b = busy.FirstOrDefault(r => Same(p, r.EmployeeId, r.UserId))?.Shift;
            return new ShiftCandidate(Key(p), p.EmployeeId, p.UserId, p.Name, p.Position, p.Schedule, x.InWorkshop, d is null ? null : HrDepartmentScope.DayCode(d), d?.Reason,
                d?.PlanBegin, d?.FirstIn, recipeCode is null ? 0 : Count(p, true), Count(p, false), b, inShift.Any(m => Same(p, m.EmployeeId, m.UserId)), false, p.Division);
        }).ToList();
        var defaultCount = await DefaultCountAsync(shop.DepartmentId, recipeCode, day, ct);
        var want = Math.Clamp(q.Count ?? defaultCount, 0, ProductionShiftCrewRules.MaxCrew) - inShift.Count;
        // Мастера цеха ведут смену, а не работают в ней: автоподбор их не берёт (вручную добавить можно). Из других подразделений производства
        // автоподбор берёт только тех, кто работал в этом цехе за 90 дней.
        var masterIds = await db.ProductionWorkshopMembers.AsNoTracking()
            .Where(m => m.Workshop!.DepartmentId == shop.DepartmentId && m.Role == ProductionWorkshopRoles.Master).Select(m => m.UserId).ToListAsync(ct);
        var suggested = list.Where(c => c.Busy is null && !c.InShift && !ProductionShiftCrewRules.Away(c.Day) && !(c.UserId is { } u && masterIds.Contains(u))
                                        && (c.InWorkshop || c.WorkshopShifts > 0))
            .OrderByDescending(c => c.InWorkshop).ThenByDescending(c => c.Experience).ThenByDescending(c => c.WorkshopShifts).ThenBy(c => DayRank(c.Day)).ThenBy(c => c.Name)
            .Take(Math.Max(0, want)).Select(c => c.Key).ToHashSet();
        var items = list.Select(c => suggested.Contains(c.Key) ? c with { Suggested = true } : c)
            .OrderByDescending(c => c.Suggested).ThenByDescending(c => c.InWorkshop).ThenBy(c => c.Busy is not null || ProductionShiftCrewRules.Away(c.Day))
            .ThenByDescending(c => c.Experience).ThenBy(c => c.Name).ToList();
        return new ShiftCandidates(start, end, items, defaultCount, suggested.Count, access.Planner, own.Count > 0, production.Count > 0);
    }

    private static int DayRank(string? code) => code switch { "present" => 0, "late" => 1, "expected" => 2, _ => 3 };

    private static string Key(Person p) => p.EmployeeId is { } e ? $"e:{e}" : $"u:{p.UserId}";

    private static bool Same(Person p, Guid? employeeId, Guid? userId) =>
        (p.EmployeeId is { } e && employeeId == e) || (p.UserId is { } u && userId == u);

    /// <summary>
    /// Люди для состава: работающие сотрудники Verifix из подразделений производства (с поиском — по имени среди них), свои подразделения цеха —
    /// первыми; до 500 человек. Пользователь OneBase, связанный с сотрудником, — в той же строке; пользователи без Verifix в состав не попадают.
    /// </summary>
    private async Task<List<(Person Person, bool InWorkshop)>> CandidatePeopleAsync(HashSet<long> own, HashSet<long> production, string? search, CancellationToken ct)
    {
        if (production.Count == 0)
        {
            return [];
        }

        var text = search?.Trim().ToLower();
        var ownList = own.ToList();
        var divisionList = production.ToList();
        var employees = await db.HrEmployees.AsNoTracking()
            .Where(e => e.DivisionId != null && divisionList.Contains(e.DivisionId.Value) && e.Status == HrEmployeeStatus.Working && e.MissingSince == null)
            .Where(e => text == null || text == "" || e.FullName.ToLower().Contains(text))
            .OrderBy(e => ownList.Contains(e.DivisionId!.Value) ? 0 : 1).ThenBy(e => e.FullName).Take(ProductionCrewScope.MaxCandidates)
            .Select(e => new { e.Id, e.FullName, e.JobId, e.ScheduleId, e.UserId, DivisionId = e.DivisionId!.Value }).ToListAsync(ct);
        var refIds = employees.SelectMany(e => new[] { e.JobId, e.ScheduleId }).Where(i => i != null).Select(i => i!.Value)
            .Concat(employees.Select(e => e.DivisionId)).Distinct().ToList();
        var refs = refIds.Count == 0
            ? []
            : await db.HrReferences.AsNoTracking()
                .Where(r => (r.Kind == HrReferenceKinds.Job || r.Kind == HrReferenceKinds.Schedule || r.Kind == HrReferenceKinds.Division) && refIds.Contains(r.VerifixId))
                .Select(r => new { r.Kind, r.VerifixId, r.Name }).ToListAsync(ct);
        string? Ref(string kind, long? id) => id is { } v ? refs.FirstOrDefault(r => r.Kind == kind && r.VerifixId == v)?.Name : null;
        var userIds = employees.Where(e => e.UserId != null).Select(e => e.UserId!.Value).Distinct().ToList();
        var positions = userIds.Count == 0
            ? []
            : await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).Select(u => new { u.Id, u.Position }).ToDictionaryAsync(u => u.Id, u => u.Position, ct);

        return employees.Select(e => (new Person(e.Id, e.UserId, e.FullName, Ref(HrReferenceKinds.Job, e.JobId) ?? (e.UserId is { } u ? positions.GetValueOrDefault(u) : null),
                Ref(HrReferenceKinds.Schedule, e.ScheduleId), e.DivisionId, Ref(HrReferenceKinds.Division, e.DivisionId)), own.Contains(e.DivisionId)))
            .ToList();
    }

    /// <summary>День по табелю Verifix для сотрудников (по их подразделениям; без подразделений — без табеля).</summary>
    private async Task<Dictionary<Guid, HrDayResult>> DaysAsync(ProcurementContext ctx, IEnumerable<Person> people, DateOnly day, CancellationToken ct)
    {
        var list = people.Where(p => p.EmployeeId != null).ToList();
        var divisions = list.Where(p => p.DivisionId != null).Select(p => p.DivisionId!.Value).ToHashSet();
        var result = new Dictionary<Guid, HrDayResult>();
        if (divisions.Count == 0)
        {
            return result;
        }

        var wanted = list.Select(p => p.EmployeeId!.Value).ToHashSet();
        foreach (var row in await hr.DayAsync(new HrContext(ctx.UserId, false, false, divisions, []), day, null, null, null, ct))
        {
            if (wanted.Contains(row.EmployeeId))
            {
                result[row.EmployeeId] = row.Day;
            }
        }

        return result;
    }

    /// <summary>
    /// Кто из людей уже стоит в другой смене, пересекающейся по времени с [start, end): смены открыты с составом, во вводе, закрыты или
    /// утверждены. Смена того же цеха, даты и номера — та же смена (другое задание), не пересечение.
    /// </summary>
    private async Task<List<BusyRow>> BusyAsync(IReadOnlyCollection<Person> people, DateTimeOffset start, DateTimeOffset end, Guid departmentId, DateOnly day, int shiftNo,
        CancellationToken ct)
    {
        var employees = people.Where(p => p.EmployeeId != null).Select(p => p.EmployeeId!.Value).Distinct().ToList();
        var users = people.Where(p => p.UserId != null).Select(p => p.UserId!.Value).Distinct().ToList();
        if (employees.Count == 0 && users.Count == 0)
        {
            return [];
        }

        return await db.ProductionShiftCrew.AsNoTracking()
            .Where(c => (c.EmployeeId != null && employees.Contains(c.EmployeeId.Value)) || (c.UserId != null && users.Contains(c.UserId.Value)))
            .Where(c => c.Shift!.OpenedAt != null && c.Shift.StartsAt < end && c.Shift.EndsAt > start
                        && (c.Shift.Status == ProductionShiftStatus.Draft || c.Shift.Status == ProductionShiftStatus.Closed || c.Shift.Status == ProductionShiftStatus.Approved)
                        && !(c.Shift.Order!.DepartmentId == departmentId && c.Shift.ShiftDate == day && c.Shift.ShiftNo == shiftNo))
            .OrderBy(c => c.Shift!.StartsAt)
            .Select(c => new BusyRow(c.EmployeeId, c.UserId, new ShiftBusy(c.ShiftId, c.Shift!.Number, c.Shift.Order!.Department!.Name, c.Shift.ShiftDate, c.Shift.ShiftNo,
                c.Shift.StartsAt!.Value, c.Shift.EndsAt!.Value)))
            .ToListAsync(ct);
    }

    /// <summary>Опыт: кто работал в закрытых и утверждённых сменах цеха за 90 дней до даты (кроме отсутствовавших) и на каком продукте.</summary>
    private async Task<List<(Guid? EmployeeId, Guid? UserId, string Code)>> HistoryAsync(Guid departmentId, DateOnly day, CancellationToken ct)
    {
        var from = day.AddDays(-ProductionShiftCrewRules.ExperienceDays);
        return (await db.ProductionShiftCrew.AsNoTracking()
                .Where(c => c.Attendance != ProductionCrewAttendance.Absent && c.Shift!.Order!.DepartmentId == departmentId && c.Shift.ShiftDate >= from && c.Shift.ShiftDate < day
                            && (c.Shift.Status == ProductionShiftStatus.Closed || c.Shift.Status == ProductionShiftStatus.Approved))
                .Select(c => new { c.EmployeeId, c.UserId, c.Shift!.Order!.Recipe!.Code }).ToListAsync(ct))
            .Select(x => (x.EmployeeId, x.UserId, x.Code)).ToList();
    }

    /// <summary>Сколько людей подобрать по умолчанию: работали в последней смене цеха на этом продукте (нет — в последней смене цеха).</summary>
    private async Task<int> DefaultCountAsync(Guid departmentId, string? recipeCode, DateOnly day, CancellationToken ct)
    {
        var q = db.ProductionShifts.AsNoTracking().Where(s => s.Order!.DepartmentId == departmentId && s.OpenedAt != null && s.ShiftDate <= day
                                                           && s.Status != ProductionShiftStatus.Cancelled);
        var same = recipeCode is null ? null : await q.Where(s => s.Order!.Recipe!.Code == recipeCode).OrderByDescending(s => s.OpenedAt)
            .Select(s => (int?)s.Crew.Count(c => c.Attendance != ProductionCrewAttendance.Absent)).FirstOrDefaultAsync(ct);
        return same ?? await q.OrderByDescending(s => s.OpenedAt).Select(s => (int?)s.Crew.Count(c => c.Attendance != ProductionCrewAttendance.Absent)).FirstOrDefaultAsync(ct)
               ?? 0;
    }

    // ---------- Открыть смену ----------

    private sealed record Resolved(Person Person, ProductionCrewAttendance Attendance, bool Auto, int? Replaces, string? Comment, string? Day);

    public async Task<Guid> OpenAsync(ProcurementContext ctx, ShiftOpenInput input, CancellationToken ct)
    {
        if (input.ClientKey is { } key
            && await db.ProductionShifts.AsNoTracking().Where(x => x.CreatedById == ctx.UserId && x.ClientKey == key).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) is { } done)
        {
            return done;
        }

        var access = await AccessAsync(ctx, ct);
        var shop = await ShopAsync(input.DepartmentId, ct);
        RequireOpen(access, shop.DepartmentId);
        var order = await db.ProductionOrders.AsNoTracking().Include(o => o.Recipe).FirstOrDefaultAsync(o => o.Id == input.OrderId, ct)
                    ?? throw new FieldValidationException("Выберите задание на выпуск.");
        if (order.DepartmentId != shop.DepartmentId)
        {
            throw new FieldValidationException("Задание — другого цеха.");
        }

        if (!ProductionRules.Issuable(order.Status))
        {
            throw new FieldConflictException(order.Status == ProductionOrderStatus.Draft
                ? "Задание ещё не выпущено — смену по нему не открыть."
                : "Задание закрыто или отменено — новые смены по нему не вводят.");
        }

        var day = input.Date ?? Today;
        if (input.ShiftNo < 1 || input.ShiftNo > Math.Max(1, shop.ShiftsPerDay))
        {
            throw new FieldValidationException($"Номер смены — от 1 до {Math.Max(1, shop.ShiftsPerDay)} (смен в день у цеха).");
        }

        var window = ProductionShiftCrewRules.Window(day, input.ShiftNo, shop.FirstShiftStart, shop.ShiftHours, shop.ShiftsPerDay);
        // В базе время — в UTC (timestamptz); день смены и подписи — по времени компании.
        var (start, end) = ((input.StartsAt ?? window.StartsAt).ToUniversalTime(), (input.EndsAt ?? window.EndsAt).ToUniversalTime());
        if (ProductionShiftCrewRules.WindowProblem(day, start, end) is { } windowProblem)
        {
            throw new FieldValidationException(windowProblem);
        }

        var masterId = input.MasterId ?? (access.Planner ? (Guid?)null : ctx.UserId) ?? throw new FieldValidationException("Назначьте мастера смены.");
        if (!access.Planner && masterId != ctx.UserId)
        {
            throw new FieldForbiddenException("Мастер цеха открывает смену на себя; другого мастера назначает начальник производства.");
        }

        var master = await db.Users.AsNoTracking().Where(u => u.Id == masterId && u.IsActive).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                     ?? throw new FieldValidationException("Мастер смены — действующий пользователь OneBase.");
        var crew = await ResolveCrewAsync(ctx, input.Crew ?? [], day, ct);
        if (!input.Confirmed)
        {
            throw new FieldValidationException("Подтвердите начало смены.");
        }

        var overlapReason = Clean(input.OverlapReason, 500);
        var line = Clean(input.Line, 100);
        await using var tx = await db.LockedTransactionAsync(PersonKeys(crew.Select(c => c.Person)), ct);
        var conflicts = await BusyAsync(crew.Select(c => c.Person).ToList(), start, end, shop.DepartmentId, day, input.ShiftNo, ct);
        var overlapping = crew.Where(c => conflicts.Any(b => Same(c.Person, b.EmployeeId, b.UserId))).Select(c => c.Person).ToList();
        RequireOverlap(access, overlapping, conflicts, overlapReason);
        var shift = new ProductionShift
        {
            Number = await numbers.NextAsync(ProductionShiftService.Prefix, ct), OrderId = order.Id, ShiftDate = day, ShiftNo = input.ShiftNo, Line = line, OperatorId = masterId,
            SupervisorId = masterId, CreatedById = ctx.UserId, ClientKey = input.ClientKey, OpenedAt = clock.GetUtcNow(), OpenedById = ctx.UserId, StartsAt = start, EndsAt = end,
        };
        db.ProductionShifts.Add(shift);
        var rows = new List<ProductionShiftCrewMember>();
        foreach (var c in crew)
        {
            var overlap = overlapping.Contains(c.Person);
            var row = new ProductionShiftCrewMember
            {
                ShiftId = shift.Id, EmployeeId = c.Person.EmployeeId, UserId = c.Person.UserId, Name = Cut(c.Person.Name, 200)!, Position = Cut(c.Person.Position, 200), Attendance = c.Attendance,
                VerifixDay = c.Day, Auto = c.Auto, Comment = c.Comment, AddedById = ctx.UserId, OverlapReason = overlap ? overlapReason : null,
                OverlapApprovedById = overlap ? ctx.UserId : null,
            };
            rows.Add(row);
        }

        for (var i = 0; i < crew.Count; i++)
        {
            if (crew[i].Replaces is { } r)
            {
                rows[i].ReplacesId = rows[r].Id;
            }

            shift.Crew.Add(rows[i]);
            db.ProductionShiftCrew.Add(rows[i]);
        }

        var working = crew.Count(c => ProductionShiftCrewRules.Working(c.Attendance));
        var absent = crew.Count(c => c.Attendance == ProductionCrewAttendance.Absent);
        Log(ctx, shift.Id, "opened", null, ProductionShiftStatus.Draft,
            $"Смена открыта: {shop.Name}, {day:dd.MM.yyyy}, смена {shift.ShiftNo} ({Time(start)}–{Time(end)}), задание {order.Number}; мастер {master}");
        Log(ctx, shift.Id, "crew", null, null, $"Состав смены: {crew.Count} (на месте {working}, отсутствуют {absent})");
        if (overlapping.Count > 0)
        {
            Log(ctx, shift.Id, "overlap", null, null, $"Пересечение смен разрешено: {string.Join(", ", overlapping.Select(p => p.Name))}", overlapReason);
        }

        if (masterId != ctx.UserId)
        {
            notifier.Notify(masterId, UserNotificationKind.ProductionShift, $"Вы назначены мастером смены {shift.Number}",
                $"{shop.Name}, {day:dd.MM.yyyy}, смена {shift.ShiftNo}: {order.Recipe!.Name}", Link(shift.Id));
        }

        // Мастерам цеха — смена открыта (кроме открывшего и мастера смены: ему — «Вы назначены»). Начальнику производства — отчёт при закрытии.
        var opened = $"{day:dd.MM.yyyy}, смена {shift.ShiftNo} ({Time(start)}–{Time(end)}); {order.Recipe!.Name}; мастер смены: {master}; "
                     + $"состав {crew.Count}: на месте {working}, отсутствуют {absent}";
        foreach (var user in (await ProductionPlanService.WorkshopMastersAsync(db, shop.DepartmentId, ct)).Where(u => u != ctx.UserId && u != masterId))
        {
            notifier.Notify(user, UserNotificationKind.ProductionShift, $"Смена {shift.Number} открыта: {shop.Name}", opened, Link(shift.Id));
        }

        await SaveAsync(ct, $"Смена {input.ShiftNo} по заданию {order.Number} на {day:dd.MM.yyyy} уже открыта — обновите доску смен.");
        await tx.CommitAsync(ct);
        return shift.Id;
    }

    /// <summary>
    /// Состав из формы: каждый — работающий сотрудник Verifix из подразделений производства (пользователь OneBase — через связанного сотрудника),
    /// без повторов; явка проверена у всех, кто-то на месте; заменяющий — на месте и заменяет отсутствующего (одного — один).
    /// </summary>
    private async Task<List<Resolved>> ResolveCrewAsync(ProcurementContext ctx, IReadOnlyList<ShiftCrewPick> picks, DateOnly day, CancellationToken ct)
    {
        if (picks.Count == 0)
        {
            throw new FieldValidationException("Выберите работников смены.");
        }

        if (picks.Count > ProductionShiftCrewRules.MaxCrew)
        {
            throw new FieldValidationException($"В смене — до {ProductionShiftCrewRules.MaxCrew} человек.");
        }

        var people = new List<Person>();
        var production = await ProductionCrewScope.DivisionsAsync(db, ct);
        foreach (var pick in picks)
        {
            var person = await PersonAsync(pick.EmployeeId, pick.UserId, ct);
            ProductionCrewScope.Require(person.Name, person.EmployeeId, person.DivisionId, production);
            people.Add(person);
        }

        var days = await DaysAsync(ctx, people, day, ct);
        var result = new List<Resolved>();
        for (var i = 0; i < picks.Count; i++)
        {
            var p = people[i];
            if (people.Take(i).Any(o => Same(o, p.EmployeeId, p.UserId)))
            {
                throw new FieldValidationException($"{p.Name} — в составе дважды.");
            }

            if (!Enum.IsDefined(picks[i].Attendance))
            {
                throw new FieldValidationException("Неизвестная отметка явки.");
            }

            var d = p.EmployeeId is { } e ? days.GetValueOrDefault(e) : null;
            result.Add(new Resolved(p, picks[i].Attendance, picks[i].Auto, picks[i].Replaces, Clean(picks[i].Comment, 500), d is null ? null : HrDepartmentScope.DayCode(d)));
        }

        if (result.Count(r => r.Attendance == ProductionCrewAttendance.Unchecked) is > 0 and var n)
        {
            throw new FieldValidationException($"Проверьте явку: не отмечено у {n}.");
        }

        if (!result.Any(r => ProductionShiftCrewRules.Working(r.Attendance)))
        {
            throw new FieldValidationException("В смене нет ни одного работника на месте.");
        }

        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].Replaces is not { } r)
            {
                continue;
            }

            if (r < 0 || r >= result.Count || r == i || result[r].Attendance != ProductionCrewAttendance.Absent)
            {
                throw new FieldValidationException($"{result[i].Person.Name}: заменить можно только отсутствующего из состава.");
            }

            if (!ProductionShiftCrewRules.Working(result[i].Attendance))
            {
                throw new FieldValidationException($"{result[i].Person.Name}: заменяющий должен быть на месте.");
            }

            if (result.Where((x, j) => j != i && x.Replaces == r).Any())
            {
                throw new FieldValidationException($"{result[r].Person.Name}: у отсутствующего — одна замена.");
            }
        }

        return result;
    }

    /// <summary>Человек: сотрудник Verifix (работает, есть в выгрузке; связанный пользователь — тоже) или действующий пользователь (связанный сотрудник — тоже).</summary>
    private async Task<Person> PersonAsync(Guid? employeeId, Guid? userId, CancellationToken ct)
    {
        if (employeeId is { } eid)
        {
            var e = await db.HrEmployees.AsNoTracking().Where(x => x.Id == eid && x.Status == HrEmployeeStatus.Working && x.MissingSince == null)
                        .Select(x => new { x.Id, x.FullName, x.JobId, x.ScheduleId, x.UserId, x.DivisionId }).FirstOrDefaultAsync(ct)
                    ?? throw new FieldValidationException("Сотрудник не найден среди работающих в Verifix.");
            if (userId is { } other && e.UserId != other)
            {
                throw new FieldValidationException($"{e.FullName}: сотрудник Verifix связан с другим пользователем.");
            }

            var job = e.JobId is { } j
                ? await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Job && r.VerifixId == j).Select(r => r.Name).FirstOrDefaultAsync(ct)
                : null;
            var schedule = e.ScheduleId is { } sch
                ? await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Schedule && r.VerifixId == sch).Select(r => r.Name).FirstOrDefaultAsync(ct)
                : null;
            var position = job ?? (e.UserId is { } u ? await db.Users.AsNoTracking().Where(x => x.Id == u).Select(x => x.Position).FirstOrDefaultAsync(ct) : null);
            return new Person(e.Id, e.UserId, e.FullName, position, schedule, e.DivisionId);
        }

        if (userId is not { } uid)
        {
            throw new FieldValidationException("Выберите сотрудника.");
        }

        var user = await db.Users.AsNoTracking().Where(x => x.Id == uid && x.IsActive).Select(x => new { x.Id, x.FullName, x.Position }).FirstOrDefaultAsync(ct)
                   ?? throw new FieldValidationException("Пользователь не найден среди действующих.");
        var linked = await db.HrEmployees.AsNoTracking().Where(x => x.UserId == uid && x.Status == HrEmployeeStatus.Working && x.MissingSince == null)
            .Select(x => new { x.Id, x.DivisionId }).FirstOrDefaultAsync(ct);
        return new Person(linked?.Id, user.Id, user.FullName, user.Position, null, linked?.DivisionId);
    }

    private static List<long> PersonKeys(IEnumerable<Person> people) =>
        people.SelectMany(p => new[] { p.EmployeeId, p.UserId }).Where(x => x != null).Select(x => LockKey(x!.Value)).Distinct().ToList();

    /// <summary>Пересечение с другой сменой: без него — дальше; есть — только начальник производства и только с причиной.</summary>
    private static void RequireOverlap(ProductionPlanService.PlanAccess access, IReadOnlyList<Person> overlapping, IReadOnlyList<BusyRow> conflicts, string? reason)
    {
        if (overlapping.Count == 0)
        {
            return;
        }

        var list = string.Join(", ", overlapping.Select(p => $"{p.Name} — {conflicts.First(b => Same(p, b.EmployeeId, b.UserId)).Shift.Number}"));
        if (!access.Planner)
        {
            throw new FieldConflictException($"Уже в другой смене в это время: {list}. Поставить в пересекающиеся смены может только начальник производства.");
        }

        if (reason is null)
        {
            throw new FieldConflictException($"Уже в другой смене в это время: {list}. Укажите причину, чтобы разрешить пересечение смен.");
        }
    }

    // ---------- Состав открытой смены ----------

    /// <summary>Смена для изменения состава и простоев: открыта с составом, во вводе; состав — мастер смены или начальник производства.</summary>
    private async Task<ProductionShift> EditableAsync(ProcurementContext ctx, ProductionPlanService.PlanAccess access, Guid id, bool crew, CancellationToken ct)
    {
        var shift = await db.ProductionShifts.Include(x => x.Order).ThenInclude(o => o!.Department).Include(x => x.Crew).Include(x => x.Downtimes)
                        .FirstOrDefaultAsync(x => x.Id == id, ct)
                    ?? throw new FieldNotFoundException("Смена не найдена.");
        if (shift.OpenedAt is null || shift.StartsAt is null || shift.EndsAt is null)
        {
            throw new FieldConflictException("Состав и простои ведут у смены, открытой с составом.");
        }

        var master = shift.SupervisorId == ctx.UserId || access.Planner;
        if (crew ? !master : !(master || (ctx.Operates && ctx.InWorkshop(shift.Order!.DepartmentId))))
        {
            throw new FieldForbiddenException(crew ? "Состав смены ведёт её мастер или начальник производства." : "Простои вносит мастер смены, оператор или начальник производства.");
        }

        if (shift.Status != ProductionShiftStatus.Draft)
        {
            throw new FieldConflictException("Закрытую смену не правят — исправления вносит корректировка.");
        }

        return shift;
    }

    public async Task AddCrewAsync(ProcurementContext ctx, Guid id, ShiftCrewAddInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        var person = await PersonAsync(input.EmployeeId, input.UserId, ct);
        if (!Enum.IsDefined(input.Attendance))
        {
            throw new FieldValidationException("Неизвестная отметка явки.");
        }

        await using var tx = await db.LockedTransactionAsync(PersonKeys([person]).Append(ShiftLockKey(id)).ToList(), ct);
        var shift = await EditableAsync(ctx, access, id, true, ct);
        ProductionCrewScope.Require(person.Name, person.EmployeeId, person.DivisionId, await ProductionCrewScope.DivisionsAsync(db, ct));
        if (shift.Crew.Any(c => Same(person, c.EmployeeId, c.UserId)))
        {
            throw new FieldConflictException($"{person.Name} — уже в составе смены.");
        }

        if (shift.Crew.Count >= ProductionShiftCrewRules.MaxCrew)
        {
            throw new FieldValidationException($"В смене — до {ProductionShiftCrewRules.MaxCrew} человек.");
        }

        ProductionShiftCrewMember? replaced = null;
        if (input.ReplacesId is { } rid)
        {
            replaced = shift.Crew.FirstOrDefault(c => c.Id == rid) ?? throw new FieldValidationException("Заменяемого нет в составе смены.");
            if (replaced.Attendance != ProductionCrewAttendance.Absent)
            {
                throw new FieldValidationException("Заменить можно только отсутствующего.");
            }

            if (shift.Crew.Any(c => c.ReplacesId == rid))
            {
                throw new FieldConflictException($"У {replaced.Name} уже есть замена.");
            }

            if (!ProductionShiftCrewRules.Working(input.Attendance))
            {
                throw new FieldValidationException("Заменяющий должен быть на месте.");
            }
        }

        var reason = Clean(input.OverlapReason, 500);
        var conflicts = await BusyAsync([person], shift.StartsAt!.Value, shift.EndsAt!.Value, shift.Order!.DepartmentId, shift.ShiftDate, shift.ShiftNo, ct);
        var overlap = conflicts.Count > 0;
        RequireOverlap(access, overlap ? [person] : [], conflicts, reason);
        var days = await DaysAsync(ctx, [person], shift.ShiftDate, ct);
        var day = person.EmployeeId is { } e && days.GetValueOrDefault(e) is { } d ? HrDepartmentScope.DayCode(d) : null;
        var row = new ProductionShiftCrewMember
        {
            ShiftId = shift.Id, EmployeeId = person.EmployeeId, UserId = person.UserId, Name = Cut(person.Name, 200)!, Position = Cut(person.Position, 200), Attendance = input.Attendance,
            VerifixDay = day, ReplacesId = replaced?.Id, Comment = Clean(input.Comment, 500), AddedById = ctx.UserId, OverlapReason = overlap ? reason : null,
            OverlapApprovedById = overlap ? ctx.UserId : null,
        };
        shift.Crew.Add(row);
        db.ProductionShiftCrew.Add(row);
        Log(ctx, shift.Id, "crew", null, null, replaced is null ? $"В состав добавлен: {person.Name}" : $"{person.Name} заменяет: {replaced.Name}");
        if (overlap)
        {
            Log(ctx, shift.Id, "overlap", null, null, $"Пересечение смен разрешено: {person.Name}", reason);
        }

        await SaveAsync(ct, $"{person.Name} — уже в составе смены.");
        await tx.CommitAsync(ct);
    }

    public async Task UpdateCrewAsync(ProcurementContext ctx, Guid id, Guid memberId, ShiftCrewUpdateInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        if (!Enum.IsDefined(input.Attendance))
        {
            throw new FieldValidationException("Неизвестная отметка явки.");
        }

        await using var tx = await db.LockedTransactionAsync([ShiftLockKey(id)], ct);
        var shift = await EditableAsync(ctx, access, id, true, ct);
        var row = shift.Crew.FirstOrDefault(c => c.Id == memberId) ?? throw new FieldNotFoundException("Человека нет в составе смены.");
        if (row.ReplacesId is not null && !ProductionShiftCrewRules.Working(input.Attendance))
        {
            throw new FieldValidationException($"{row.Name} заменяет отсутствующего — уберите замену, а не отмечайте отсутствие.");
        }

        if (input.Attendance != ProductionCrewAttendance.Absent && shift.Crew.FirstOrDefault(c => c.ReplacesId == row.Id) is { } replacement)
        {
            throw new FieldConflictException($"{row.Name}: его уже заменяет {replacement.Name} — сначала уберите замену.");
        }

        var comment = Clean(input.Comment, 500);
        if (row.Attendance == input.Attendance && row.Comment == comment)
        {
            return;
        }

        if (row.Attendance != input.Attendance)
        {
            Log(ctx, shift.Id, "crew", null, null, $"Отметка явки: {row.Name} — {ProductionShiftCrewRules.Label(input.Attendance)}");
        }

        row.Attendance = input.Attendance;
        row.Comment = comment;
        await SaveAsync(ct, null);
        await tx.CommitAsync(ct);
    }

    public async Task RemoveCrewAsync(ProcurementContext ctx, Guid id, Guid memberId, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        await using var tx = await db.LockedTransactionAsync([ShiftLockKey(id)], ct);
        var shift = await EditableAsync(ctx, access, id, true, ct);
        var row = shift.Crew.FirstOrDefault(c => c.Id == memberId) ?? throw new FieldNotFoundException("Человека нет в составе смены.");
        if (shift.Crew.FirstOrDefault(c => c.ReplacesId == row.Id) is { } replacement)
        {
            throw new FieldConflictException($"{row.Name}: сначала уберите замену — {replacement.Name}.");
        }

        shift.Crew.Remove(row);
        db.ProductionShiftCrew.Remove(row);
        Log(ctx, shift.Id, "crew", null, null, $"Из состава убран: {row.Name}");
        await SaveAsync(ct, null);
        await tx.CommitAsync(ct);
    }

    // ---------- Простои ----------

    public async Task AddDowntimeAsync(ProcurementContext ctx, Guid id, ShiftDowntimeInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        if (!Enum.IsDefined(input.Reason))
        {
            throw new FieldValidationException("Выберите причину простоя.");
        }

        if (input.Minutes is < 1 or > 1440)
        {
            throw new FieldValidationException("Простой — от 1 до 1440 минут.");
        }

        var comment = Clean(input.Comment, 1000);
        if (input.Reason == ProductionDowntimeReason.Other && comment is null)
        {
            throw new FieldValidationException("Опишите причину простоя.");
        }

        await using var tx = await db.LockedTransactionAsync([ShiftLockKey(id)], ct);
        var shift = await EditableAsync(ctx, access, id, false, ct);
        var started = input.StartedAt?.ToUniversalTime() ?? throw new FieldValidationException("Укажите, когда начался простой.");
        if (started < shift.StartsAt || started >= shift.EndsAt)
        {
            throw new FieldValidationException("Начало простоя — во время смены.");
        }

        if (shift.Downtimes.Count >= ProductionShiftCrewRules.MaxDowntimes)
        {
            throw new FieldValidationException($"Простоев в смене — до {ProductionShiftCrewRules.MaxDowntimes}.");
        }

        var row = new ProductionShiftDowntime { ShiftId = shift.Id, StartedAt = started, Minutes = input.Minutes, Reason = input.Reason, Comment = comment, CreatedById = ctx.UserId };
        shift.Downtimes.Add(row);
        db.ProductionShiftDowntimes.Add(row);
        Log(ctx, shift.Id, "downtime", null, null, $"Простой {input.Minutes} мин с {Time(started)}: {ProductionShiftCrewRules.Label(input.Reason)}", comment);
        await SaveAsync(ct, null);
        await tx.CommitAsync(ct);
    }

    public async Task RemoveDowntimeAsync(ProcurementContext ctx, Guid id, Guid downtimeId, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        await using var tx = await db.LockedTransactionAsync([ShiftLockKey(id)], ct);
        var shift = await EditableAsync(ctx, access, id, false, ct);
        var row = shift.Downtimes.FirstOrDefault(d => d.Id == downtimeId) ?? throw new FieldNotFoundException("Простой не найден.");
        shift.Downtimes.Remove(row);
        db.ProductionShiftDowntimes.Remove(row);
        Log(ctx, shift.Id, "downtime", null, null, $"Удалён простой {row.Minutes} мин с {Time(row.StartedAt)}: {ProductionShiftCrewRules.Label(row.Reason)}");
        await SaveAsync(ct, null);
        await tx.CommitAsync(ct);
    }

    // ---------- Мастер смены ----------

    /// <summary>Назначить другого мастера открытой смены (например, основной отсутствует) — начальник производства, с причиной; обоим — уведомление.</summary>
    public async Task SetMasterAsync(ProcurementContext ctx, Guid id, ShiftMasterInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        if (!access.Planner)
        {
            throw new FieldForbiddenException("Мастера смены меняет начальник производства.");
        }

        var reason = Clean(input.Reason, 500) ?? throw new FieldValidationException("Напишите, почему меняется мастер смены.");
        var masterId = input.MasterId ?? throw new FieldValidationException("Выберите мастера смены.");
        var master = await db.Users.AsNoTracking().Where(u => u.Id == masterId && u.IsActive).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                     ?? throw new FieldValidationException("Мастер смены — действующий пользователь OneBase.");
        await using var tx = await db.LockedTransactionAsync([ShiftLockKey(id)], ct);
        var shift = await EditableAsync(ctx, access, id, true, ct);
        if (shift.SupervisorId == masterId)
        {
            throw new FieldValidationException("Этот мастер уже ведёт смену.");
        }

        var previous = shift.SupervisorId;
        var previousName = previous is { } p ? await db.Users.AsNoTracking().Where(u => u.Id == p).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        if (shift.OperatorId == previous)
        {
            shift.OperatorId = masterId;
        }

        shift.SupervisorId = masterId;
        shift.UpdatedAt = clock.GetUtcNow();
        Log(ctx, shift.Id, "master", null, null, previousName is null ? $"Мастер смены: {master}" : $"Мастер смены: {previousName} → {master}", reason);
        notifier.Notify(masterId, UserNotificationKind.ProductionShift, $"Вы назначены мастером смены {shift.Number}",
            $"{shift.Order!.Department!.Name}, {shift.ShiftDate:dd.MM.yyyy}, смена {shift.ShiftNo}. {reason}", Link(shift.Id));
        if (previous is { } old && old != ctx.UserId)
        {
            notifier.Notify(old, UserNotificationKind.ProductionShift, $"Смену {shift.Number} ведёт другой мастер", $"{master}. {reason}", Link(shift.Id));
        }

        await SaveAsync(ct, null);
        await tx.CommitAsync(ct);
    }

    // ---------- Общее ----------

    private static string Link(Guid id) => $"/production/shifts/{id}";

    private static string Time(DateTimeOffset t) => t.ToOffset(ProductionShiftCrewRules.CompanyOffset).ToString("HH:mm");

    private async Task SaveAsync(CancellationToken ct, string? duplicate)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Смену уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException e) when (e.InnerException is System.Data.Common.DbException { SqlState: "23505" })
        {
            throw new FieldConflictException(duplicate ?? "Смену уже изменили одновременно — обновите страницу.");
        }
    }

    private void Log(ProcurementContext ctx, Guid id, string action, ProductionShiftStatus? from, ProductionShiftStatus? to, string text, string? comment = null) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionShiftService.ShiftDoc, DocId = id, ActorId = ctx.UserId, Action = action, FromStatus = from?.ToString(), ToStatus = to?.ToString(),
            Text = text.Length <= 1000 ? text : text[..999] + "…", Comment = comment,
        });

    private static string? Cut(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];

    private static string? Clean(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : throw new FieldValidationException($"Текст — до {max} знаков.");
    }
}
