using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Hr;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

public sealed record PlanPerson(Guid Id, string Name);

/// <summary>
/// Отдел в справочнике цехов: цех ли он, действует ли, рабочие дни (1 — понедельник … 7 — воскресенье), смен в день, мастера и руководители отдела;
/// сотрудники отдела (только начальнику производства) — мастером смены обычно назначают сотрудника самого цеха; время смен: начало первой
/// («08:00») и часов в смене — по ним считается время смены при открытии. Members — сотрудники цеха (закреплены за ним: видят и работают
/// только в своих цехах). DivisionIds — подразделения Verifix, привязанные к отделу цеха (по ним явка и подбор работников в сменах),
/// VerifixEmployees — работающих сотрудников Verifix в них с дочерними (только начальнику производства).
/// </summary>
public sealed record WorkshopView(Guid DepartmentId, string Code, string Name, bool IsWorkshop, bool IsActive, IReadOnlyList<int> WorkDays, int ShiftsPerDay,
    IReadOnlyList<PlanPerson> Masters, IReadOnlyList<PlanPerson> Heads, IReadOnlyList<PlanPerson> Staff, string FirstShiftStart = "08:00", int ShiftHours = 12,
    IReadOnlyList<PlanPerson>? Members = null, IReadOnlyList<long>? DivisionIds = null, int? VerifixEmployees = null);

/// <summary>Подразделение Verifix для привязки к цеху: к какому отделу OneBase привязано сейчас, работающих сотрудников (без дочерних).</summary>
public sealed record PlanDivision(long Id, string Name, long? ParentId, string? DepartmentCode, string? DepartmentName, int Employees);

/// <summary>
/// Справочник цехов: отделы (начальнику производства — все, чтобы отметить новый цех; остальным — действующие цеха), кого можно назначить мастером;
/// подразделения Verifix для привязки — только начальнику производства. ProductionDivisionIds — подразделения Verifix всего отдела «Производство»,
/// ProductionEmployees — работающих сотрудников Verifix в производстве (отдел и цехи, с дочерними): из них мастер набирает смену.
/// </summary>
public sealed record WorkshopDirectory(IReadOnlyList<WorkshopView> Items, IReadOnlyList<PlanPerson> People, bool CanEdit, IReadOnlyList<PlanDivision>? Divisions = null,
    IReadOnlyList<long>? ProductionDivisionIds = null, int? ProductionEmployees = null);

/// <summary>Подразделения Verifix всего отдела «Производство» (вместе с подразделениями цехов — круг, из которого набирают смены).</summary>
public sealed record ProductionDivisionsInput(IReadOnlyList<long>? DivisionIds);

/// <summary>
/// MemberIds — сотрудники цеха (null — не менять): закреплённые за цехом видят и работают только в своих цехах. Name — новое название цеха (null — не менять;
/// основные отделы компании здесь не переименовываются). DivisionIds — подразделения Verifix цеха (null — не менять).
/// </summary>
public sealed record WorkshopInput(bool IsActive, IReadOnlyList<int>? WorkDays, int ShiftsPerDay, IReadOnlyList<Guid>? MasterIds, string? FirstShiftStart = null,
    int? ShiftHours = null, IReadOnlyList<Guid>? MemberIds = null, string? Name = null, IReadOnlyList<long>? DivisionIds = null);

/// <summary>Новый цех: название — новый отдел OneBase и цех в нём.</summary>
public sealed record WorkshopCreateInput(string? Name);

/// <summary>Созданный цех и справочник после создания.</summary>
public sealed record WorkshopCreated(Guid DepartmentId, WorkshopDirectory Directory);

/// <summary>Итог цеха за неделю по единице: план недели, разложено по дням (без дополнительных), дополнительные задания, факт выпуска.</summary>
public sealed record PlanUnitTotal(string Unit, decimal Planned, decimal Days, decimal Extra, decimal Fact);

/// <summary>Цех в обзоре недели: действующая и черновая версии плана, строк, итоги по единицам, строк с расхождением дней и недели, предложений ждут.</summary>
public sealed record PlanWeekRow(Guid DepartmentId, string Name, Guid? ApprovedId, string? Number, int? ApprovedVersion, Guid? DraftId, int? DraftVersion, int Lines,
    IReadOnlyList<PlanUnitTotal> Totals, int Mismatches, int PendingProposals, bool IsMaster);

/// <summary>Продукт для плана: действующая версия техкарты (код, название, единица выхода, версия).</summary>
public sealed record PlanProduct(Guid Id, string Code, string Name, string Unit, int VersionNo);

public sealed record PlanWeekOverview(DateOnly WeekStart, IReadOnlyList<DateOnly> Days, IReadOnlyList<PlanWeekRow> Workshops, bool CanPlan, DateOnly Today);

public sealed record PlanShiftView(int ShiftNo, decimal Quantity);

/// <summary>Задание на выпуск дня: номер, статус, план задания, факт (закрыто — выход; иначе — годный выход утверждённых смен).</summary>
public sealed record PlanOrderRef(Guid Id, string Number, ProductionOrderStatus Status, decimal PlannedQty, decimal? Fact);

/// <summary>
/// День плана: количество, смены (сумма), задание и факт; дополнительное задание — со своим продуктом. Locked — задание уже исполняется
/// (объём не меняют).
/// </summary>
public sealed record PlanDayView(Guid Id, Guid Key, Guid? LineKey, DateOnly Date, decimal Quantity, string? RecipeCode, string? ProductName, string? Unit, string? Comment,
    IReadOnlyList<PlanShiftView> Shifts, decimal ShiftsTotal, PlanOrderRef? Order, bool Locked);

/// <summary>
/// Строка недельного плана: продукт и версия техкарты, количество, ответственный; разложено по дням и расхождение (дни − неделя), факт;
/// в корректировке — прежнее количество (null — строка новая или без изменений не сравнивается).
/// </summary>
public sealed record PlanLineView(Guid Id, Guid Key, int LineNo, string RecipeCode, Guid RecipeId, int RecipeVersion, string ProductName, string Unit, decimal Quantity,
    Guid? ResponsibleId, string? ResponsibleName, string? Comment, decimal DaysTotal, decimal Gap, decimal Fact, IReadOnlyList<PlanDayView> Days, string? Change,
    decimal? PreviousQuantity);

/// <summary>Сырьё на план: позиция склада, нужно на недельный объём и дополнительные задания, годного на складах, не хватает.</summary>
/// <summary>Сырьё плана: нужно, годного на складах, не хватает; Need — статус в реестре потребностей снабжения (у утверждённого плана).</summary>
public sealed record PlanMaterialView(Guid ItemId, string Sku, string Name, string Unit, decimal Required, decimal Available, decimal Shortage, NeedBrief? Need = null);

public sealed record PlanVersionRef(Guid Id, int VersionNo, ProductionPlanStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? ApprovedAt, string? Reason);

/// <summary>Предложение мастера: что (продукт, дни, количество — сейчас и предложено), почему, кто и когда решил.</summary>
public sealed record PlanProposalView(Guid Id, ProductionPlanProposalKind Kind, ProductionPlanProposalStatus Status, string? ProductName, string? Unit, DateOnly? Date,
    DateOnly? ToDate, decimal? Quantity, decimal? Current, string Text, string AuthorName, DateTimeOffset CreatedAt, string? DeciderName, DateTimeOffset? DecidedAt,
    string? DecisionComment, bool CanWithdraw);

public sealed record PlanEventView(Guid Id, string Action, string Text, string ActorName, string? Comment, DateTimeOffset CreatedAt, int VersionNo);

/// <summary>
/// Что можно: править строки, утвердить, корректировать, отменить (начальник производства); менять дни и дополнительные задания (начальник
/// производства, пока нет корректировки); делить день по сменам (и мастер цеха по утверждённому плану); предложить изменение (мастер цеха);
/// решать по предложениям; создавать задания на выпуск по дням (с правом заданий — начальник производства или мастер цеха).
/// </summary>
public sealed record PlanAbilities(bool Edit, bool Approve, bool Revise, bool Cancel, bool Days, bool Shifts, bool Propose, bool Decide, bool CreateOrders);

public sealed record PlanView(
    Guid Id,
    string Number,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly WeekStart,
    int VersionNo,
    ProductionPlanStatus Status,
    Guid? RevisesId,
    int? RevisesVersion,
    string? Reason,
    string? Comment,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    string? CancelReason,
    uint Version,
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<int> WorkDays,
    int ShiftsPerDay,
    IReadOnlyList<PlanLineView> Lines,
    IReadOnlyList<PlanDayView> Extras,
    IReadOnlyList<PlanUnitTotal> Totals,
    IReadOnlyList<PlanMaterialView> Materials,
    IReadOnlyList<string> MaterialProblems,
    IReadOnlyList<PlanVersionRef> Versions,
    Guid? ApprovedId,
    Guid? DraftId,
    IReadOnlyList<PlanProposalView> Proposals,
    IReadOnlyList<PlanEventView> History,
    PlanAbilities Can,
    IReadOnlyList<PlanPerson> People,
    bool IsMaster,
    DateOnly Today);

public sealed record PlanCreateInput(Guid? DepartmentId, DateOnly? WeekStart, bool CopyPrevious = false);

public sealed record PlanLineInput(Guid? Key, Guid? RecipeId, decimal Quantity, Guid? ResponsibleId, string? Comment);

public sealed record PlanLinesInput(IReadOnlyList<PlanLineInput>? Lines, string? Comment, uint? Version);

public sealed record PlanReasonInput(string? Reason, uint? Version);

/// <summary>
/// План производства (этап 2 модуля): справочник цехов, недельный план цеха по версиям, дневные планы, распределение по сменам, предложения
/// мастеров и задания на выпуск из дня плана. Начальник производства — право «План производства» или руководитель отдела «Производство»
/// (как при утверждении техкарт и смен): составляет, утверждает (директор не обязателен), корректирует утверждённый план новой версией с
/// причиной, распределяет объём по дням. Мастер смены — назначенный в цехе или руководитель отдела-цеха: видит план своего цеха, делит дневной
/// объём по сменам, предлагает изменения; утверждённый недельный план сам не меняет. Каждое изменение — строка истории (автор, дата, причина,
/// было/стало); утверждённые версии не удаляются. Параллельные правки — по версии плана (xmin), дубли — уникальными индексами.
/// </summary>
public sealed partial class ProductionPlanService(IAppDbContext db, IProcurementNumbers numbers, ProductionOrderService orders, UserNotifier notifier, TimeProvider clock,
    ProductionNeedService needs)
{
    /// <summary>
    /// Кто в плане: начальник производства; цеха, где он мастер (назначен в цехе или руководит отделом-цехом); видит ли планы всех цехов
    /// (начальник производства и все, кому открыто «Производство», если они не закреплены за цехами); Only — цеха, за которыми человек
    /// закреплён в «Цехах» (мастер или сотрудник цеха): видит только их.
    /// </summary>
    public sealed record PlanAccess(bool Planner, IReadOnlySet<Guid> Masters, bool SeesAll, IReadOnlySet<Guid>? Only = null)
    {
        public bool Sees(Guid departmentId) => SeesAll || Masters.Contains(departmentId) || (Only?.Contains(departmentId) ?? false);

        public bool Master(Guid departmentId) => Masters.Contains(departmentId);

        /// <summary>Свои цеха (не все): где мастер или к которым закреплён.</summary>
        public IReadOnlySet<Guid> Own => Only is null ? Masters : Masters.Union(Only).ToHashSet();

        /// <summary>Видит ли хоть один цех.</summary>
        public bool SeesAny => SeesAll || Masters.Count > 0 || Only is { Count: > 0 };
    }

    private DateOnly Today => ProcurementBatchRules.Today(clock);

    public Task<PlanAccess> AccessAsync(ProcurementContext ctx, CancellationToken ct) => ResolveAccessAsync(db, ctx, ct);

    /// <summary>Доступ к плану и сменам цехов — общий расчёт (смены не зависят от сервиса плана: задания на выпуск уже зависят от смен).</summary>
    public static async Task<PlanAccess> ResolveAccessAsync(IAppDbContext db, ProcurementContext ctx, CancellationToken ct)
    {
        var heads = ctx.HeadOf.ToList();
        var planner = await IsPlannerAsync(db, ctx, ct);
        var masters = await db.ProductionWorkshops.AsNoTracking()
            .Where(w => w.IsActive && (heads.Contains(w.DepartmentId) || w.Members.Any(m => m.UserId == ctx.UserId && m.Role == ProductionWorkshopRoles.Master)))
            .Select(w => w.DepartmentId).ToListAsync(ct);
        return new PlanAccess(planner, masters.ToHashSet(), planner || (ctx.SeesProduction && ctx.Workshops is null), planner ? null : ctx.Workshops);
    }

    /// <summary>
    /// Начальник производства — одно определение для всего модуля: право «План производства» или руководитель отдела «Производство».
    /// Составляет и утверждает план, утверждает смены, версии карт, замену сырья, подтверждает испарение.
    /// </summary>
    internal static async Task<bool> IsPlannerAsync(IAppDbContext db, ProcurementContext ctx, CancellationToken ct) =>
        ctx.Permissions.Contains(Permissions.ProductionPlan)
        || (ctx.HeadOf.Count > 0 && await db.Departments.AnyAsync(d => d.Code == ProductionOrderService.ProductionDepartment && ctx.HeadOf.Contains(d.Id), ct));

    /// <summary>
    /// Открыты ли «Настройки производства» («Настройки → Отделы → Производство», признак для /api/auth/me): начальник производства (ведёт цехи),
    /// право «Производство: нормативы отходов» (нормативы цехов) и администратор пользователей (руководители отдела).
    /// </summary>
    public async Task<bool> SettingsOpensAsync(ProcurementContext ctx, CancellationToken ct) =>
        ctx.Permissions.Contains(Permissions.UsersManage) || ctx.Permissions.Contains(Permissions.ProductionWasteNorms) || await IsPlannerAsync(db, ctx, ct);

    /// <summary>Открыт ли «План производства» (признак для меню в /api/auth/me): начальник производства, мастер цеха или доступ к «Производству».</summary>
    public async Task<bool> OpensAsync(ProcurementContext ctx, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        return access.SeesAny;
    }

    private static void RequireSee(PlanAccess access)
    {
        if (!access.SeesAny)
        {
            throw new FieldForbiddenException("План производства видят начальник производства, мастера и сотрудники цехов и сотрудники с доступом к «Производству».");
        }
    }

    private static void RequirePlanner(PlanAccess access, string what)
    {
        if (!access.Planner)
        {
            throw new FieldForbiddenException($"{what} — начальник производства (право «План производства»).");
        }
    }

    /// <summary>Продукты для строк, дополнительных заданий и предложений: действующие техкарты по названию.</summary>
    public async Task<IReadOnlyList<PlanProduct>> ProductsAsync(ProcurementContext ctx, CancellationToken ct)
    {
        RequireSee(await AccessAsync(ctx, ct));
        return await db.ProductionRecipes.AsNoTracking().Where(r => r.Status == ProductionRecipeStatus.Active)
            .OrderBy(r => r.Name).ThenBy(r => r.Code)
            .Select(r => new PlanProduct(r.Id, r.Code, r.Name, r.OutputUnit, r.VersionNo)).ToListAsync(ct);
    }

    // ---------- Справочник цехов ----------

    public async Task<WorkshopDirectory> WorkshopsAsync(ProcurementContext ctx, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequireSee(access);
        var shops = await db.ProductionWorkshops.AsNoTracking().Include(w => w.Members).ThenInclude(m => m.User).ToListAsync(ct);
        var departments = await db.Departments.AsNoTracking().Select(d => new { d.Id, d.Code, d.Name }).ToListAsync(ct);
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.User!.IsActive).Select(h => new { h.DepartmentId, h.UserId, h.User!.FullName }).ToListAsync(ct);
        var planner = access.Planner;
        var staff = await db.Users.AsNoTracking().Where(u => planner && u.IsActive && u.DepartmentId != null)
            .Select(u => new { DepartmentId = u.DepartmentId!.Value, u.Id, u.FullName }).ToListAsync(ct);
        // Подразделения Verifix и работающие в них — только начальнику производства (привязка цеха к Verifix — в его настройках).
        var divisions = planner ? await DivisionsAsync(departments.ToDictionary(d => d.Code, d => d.Name), ct) : null;
        var items = departments.Select(d =>
            {
                var shop = shops.FirstOrDefault(w => w.DepartmentId == d.Id);
                var masters = shop?.Members.Where(m => m.Role == ProductionWorkshopRoles.Master && m.User is { IsActive: true }).OrderBy(m => m.User!.FullName)
                    .Select(m => new PlanPerson(m.UserId, m.User!.FullName)).ToList() ?? [];
                var members = shop?.Members.Where(m => m.Role == ProductionWorkshopRoles.Staff && m.User is { IsActive: true }).OrderBy(m => m.User!.FullName)
                    .Select(m => new PlanPerson(m.UserId, m.User!.FullName)).ToList() ?? [];
                var own = divisions?.Where(v => v.DepartmentCode == d.Code).Select(v => v.Id).ToList();
                return new WorkshopView(d.Id, d.Code, d.Name, shop is not null, shop?.IsActive ?? false, ProductionPlanRules.Days(shop?.WorkDays ?? ProductionPlanRules.DefaultWorkDays),
                    shop?.ShiftsPerDay ?? 2, masters,
                    heads.Where(h => h.DepartmentId == d.Id).OrderBy(h => h.FullName).Select(h => new PlanPerson(h.UserId, h.FullName)).ToList(),
                    staff.Where(u => u.DepartmentId == d.Id).OrderBy(u => u.FullName).Select(u => new PlanPerson(u.Id, u.FullName)).ToList(),
                    (shop?.FirstShiftStart ?? ProductionShiftCrewRules.DefaultStart).ToString("HH:mm"),
                    ProductionShiftCrewRules.Hours(shop?.ShiftsPerDay ?? 2, shop?.ShiftHours), members,
                    own, divisions is null ? null : ProductionPlanRules.VerifixEmployees(divisions, own!));
            })
            .Where(w => access.Planner || (w.IsWorkshop && w.IsActive && access.Sees(w.DepartmentId)))
            .OrderBy(w => !w.IsWorkshop).ThenBy(w => !w.IsActive).ThenBy(w => w.Name, StringComparer.CurrentCulture).ToList();
        List<long>? productionIds = null;
        int? productionEmployees = null;
        if (divisions is not null)
        {
            productionIds = divisions.Where(v => v.DepartmentCode == ProductionOrderService.ProductionDepartment).Select(v => v.Id).ToList();
            var pool = (await ProductionCrewScope.DivisionsAsync(db, ct)).ToList();
            productionEmployees = pool.Count == 0
                ? 0
                : await db.HrEmployees.AsNoTracking().CountAsync(e => e.Status == HrEmployeeStatus.Working && e.MissingSince == null && e.DivisionId != null
                                                                      && pool.Contains(e.DivisionId.Value), ct);
        }

        return new WorkshopDirectory(items, access.Planner ? await WorkshopPeopleAsync(ct) : [], access.Planner, divisions, productionIds, productionEmployees);
    }

    /// <summary>
    /// Подразделения Verifix всего отдела «Производство» (например, корневое «Производство» со всеми участками): выбранные привязываются к отделу,
    /// снятые — отвязываются. Подразделение цеха здесь не берут (оно и так в производстве), привязанное к отделу не из производства — перепривязывают
    /// в настройках Verifix. Начальник производства; изменение — в журнале справочника цехов.
    /// </summary>
    public async Task<WorkshopDirectory> SaveProductionDivisionsAsync(ProcurementContext ctx, ProductionDivisionsInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Подразделения Verifix производства привязывает");
        const string code = ProductionOrderService.ProductionDepartment;
        var ids = (input.DivisionIds ?? []).Distinct().ToList();
        if (ids.Count > ProductionPlanRules.MaxWorkshopDivisions)
        {
            throw new FieldValidationException($"У производства — до {ProductionPlanRules.MaxWorkshopDivisions} подразделений Verifix.");
        }

        var rows = await db.HrReferences.Where(r => r.Kind == HrReferenceKinds.Division && (ids.Contains(r.VerifixId) || r.DepartmentCode == code)).ToListAsync(ct);
        var picked = rows.Where(r => ids.Contains(r.VerifixId)).ToList();
        if (picked.Count != ids.Count)
        {
            throw new FieldValidationException("Подразделение Verifix не найдено — синхронизируйте справочники Verifix.");
        }

        if (picked.FirstOrDefault(r => r.DepartmentCode is { } c && c != code) is { } foreign)
        {
            var owner = await db.Departments.AsNoTracking().Where(d => d.Code == foreign.DepartmentCode).Select(d => new { d.Id, d.Name }).FirstOrDefaultAsync(ct);
            var isShop = owner is not null && await db.ProductionWorkshops.AsNoTracking().AnyAsync(w => w.DepartmentId == owner.Id, ct);
            throw new FieldValidationException(isShop
                ? $"Подразделение «{foreign.Name}» привязано к цеху «{owner!.Name}» — оно и так в производстве."
                : $"Подразделение «{foreign.Name}» привязано к отделу «{owner?.Name ?? foreign.DepartmentCode}» — перепривязать его можно в настройках Verifix.");
        }

        if (rows.Where(r => r.DepartmentCode == code).Select(r => r.VerifixId).ToHashSet().SetEquals(ids))
        {
            return await WorkshopsAsync(ctx, ct);
        }

        foreach (var row in rows)
        {
            row.DepartmentCode = ids.Contains(row.VerifixId) ? code : null;
        }

        var names = picked.Select(r => r.Name).Order(StringComparer.CurrentCulture).ToList();
        var departmentId = await db.Departments.AsNoTracking().Where(d => d.Code == code).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct) ?? Guid.Empty;
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionPlanRules.WorkshopDoc, DocId = departmentId, ActorId = ctx.UserId, Action = "updated",
            Text = Cut($"Работники производства в Verifix: подразделения отдела «Производство» — {(names.Count == 0 ? "не привязаны" : string.Join(", ", names))}"),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Подразделения уже изменили в другом окне — обновите страницу.");
        }

        return await WorkshopsAsync(ctx, ct);
    }

    /// <summary>
    /// Подразделения Verifix для привязки: действующие и уже привязанные к отделу; к какому отделу привязаны и сколько в каждом работающих (без дочерних).
    /// </summary>
    private async Task<List<PlanDivision>> DivisionsAsync(IReadOnlyDictionary<string, string> departmentNames, CancellationToken ct)
    {
        var rows = await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Division)
            .Select(r => new { r.VerifixId, r.Name, r.ParentId, r.DepartmentCode, r.State, r.ClosedDate }).ToListAsync(ct);
        var employees = await db.HrEmployees.AsNoTracking().Where(e => e.Status == HrEmployeeStatus.Working && e.DivisionId != null)
            .GroupBy(e => e.DivisionId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return rows.Where(r => r.DepartmentCode != null || (r.State != "P" && r.ClosedDate == null))
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .Select(r => new PlanDivision(r.VerifixId, r.Name, r.ParentId, r.DepartmentCode,
                r.DepartmentCode is { } code && departmentNames.TryGetValue(code, out var name) ? name : null, employees.GetValueOrDefault(r.VerifixId)))
            .ToList();
    }

    /// <summary>
    /// Новый цех из «Настроек производства»: отдел OneBase с этим названием (код — латиницей, как у отделов из импорта склада) и цех в нём —
    /// действует, рабочие дни пн–сб, две смены с 08:00. Начальник производства; отдел с таким названием уже есть — отметьте его цехом.
    /// </summary>
    public async Task<WorkshopCreated> CreateWorkshopAsync(ProcurementContext ctx, WorkshopCreateInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Новый цех создаёт");
        var name = ProductionPlanRules.WorkshopName(input.Name);
        var existing = await db.Departments.AsNoTracking().Select(d => new { d.Code, d.Name }).ToListAsync(ct);
        if (existing.FirstOrDefault(d => ProductionPlanRules.NameKey(d.Name) == ProductionPlanRules.NameKey(name)) is { } same)
        {
            throw new FieldConflictException($"Отдел «{same.Name}» уже есть — отметьте его цехом в списке «Другие отделы».");
        }

        var slug = ProcurementStockImportService.Slug(name);
        var code = slug;
        for (var n = 2; existing.Any(d => d.Code == code); n++)
        {
            code = $"{slug}-{n}";
        }

        var department = new Department { Code = code, Name = name };
        var shop = new ProductionWorkshop
        {
            DepartmentId = department.Id, IsActive = true, WorkDays = ProductionPlanRules.DefaultWorkDays, ShiftsPerDay = 2, UpdatedAt = DateTimeOffset.UtcNow,
        };
        db.Departments.Add(department);
        db.ProductionWorkshops.Add(shop);
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionPlanRules.WorkshopDoc, DocId = shop.Id, ActorId = ctx.UserId, Action = "created",
            Text = Cut($"Создан цех «{name}» (новый отдел {code}): действует, рабочие дни — {DaysLabel(shop.WorkDays)}, смен в день — 2 (с {ProductionShiftCrewRules.DefaultStart:HH:mm}, по 12 ч)"),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("Отдел с таким кодом уже добавили в другом окне — обновите страницу.");
        }

        return new WorkshopCreated(department.Id, await WorkshopsAsync(ctx, ct));
    }

    /// <summary>
    /// Отметить отдел цехом (или выключить), название, рабочие дни, смены, мастера, сотрудники и подразделения Verifix цеха — начальник производства
    /// («Настройки → Отделы → Производство → Цехи»).
    /// </summary>
    public async Task<WorkshopDirectory> SaveWorkshopAsync(ProcurementContext ctx, Guid departmentId, WorkshopInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Справочник цехов ведёт");
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == departmentId, ct) ?? throw new FieldNotFoundException("Отдел не найден.");
        var mask = ProductionPlanRules.Mask(input.WorkDays) ?? throw new FieldValidationException("Отметьте рабочие дни цеха.");
        if (input.ShiftsPerDay is < 1 or > ProductionPlanRules.MaxShifts)
        {
            throw new FieldValidationException($"Смен в день — от 1 до {ProductionPlanRules.MaxShifts}.");
        }

        TimeOnly? firstShift = null;
        if (!string.IsNullOrWhiteSpace(input.FirstShiftStart))
        {
            firstShift = TimeOnly.TryParseExact(input.FirstShiftStart.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
                ? t
                : throw new FieldValidationException("Начало первой смены — время «ЧЧ:ММ».");
        }

        if (input.ShiftHours is { } hours && (hours < 1 || hours > 24 || hours * input.ShiftsPerDay > 24))
        {
            throw new FieldValidationException("Часов в смене — от 1 до 24, все смены дня — не больше 24 часов.");
        }

        var masterIds = input.MasterIds?.Distinct().ToList() ?? [];
        if (masterIds.Count > 50)
        {
            throw new FieldValidationException("В цехе — до 50 мастеров.");
        }

        var masterNames = await db.Users.AsNoTracking().Where(u => masterIds.Contains(u.Id) && u.IsActive).Select(u => new { u.Id, u.FullName }).ToListAsync(ct);
        if (masterNames.Count != masterIds.Count)
        {
            throw new FieldValidationException("Мастер — действующий пользователь OneBase.");
        }

        var memberIds = input.MemberIds?.Distinct().ToList();
        List<string>? memberNames = null;
        if (memberIds is not null)
        {
            if (memberIds.Count > ProductionPlanRules.MaxWorkshopMembers)
            {
                throw new FieldValidationException($"В цехе — до {ProductionPlanRules.MaxWorkshopMembers} закреплённых сотрудников.");
            }

            if (memberIds.Intersect(masterIds).Any())
            {
                throw new FieldValidationException("Человек уже мастер этого цеха — сотрудником цеха его не добавляют.");
            }

            memberNames = await db.Users.AsNoTracking().Where(u => memberIds.Contains(u.Id) && u.IsActive).Select(u => u.FullName).ToListAsync(ct);
            if (memberNames.Count != memberIds.Count)
            {
                throw new FieldValidationException("Сотрудник цеха — действующий пользователь OneBase.");
            }
        }

        // Название цеха — название его отдела; основные отделы компании («Продажи», «Производство»…) здесь не переименовываются.
        string? renamedFrom = null;
        if (input.Name is not null && ProductionPlanRules.WorkshopName(input.Name) is var name && name != department.Name)
        {
            if (WorkTaskService.Order.Contains(department.Code))
            {
                throw new FieldValidationException("Основные отделы компании здесь не переименовываются.");
            }

            var others = await db.Departments.AsNoTracking().Where(d => d.Id != department.Id).Select(d => d.Name).ToListAsync(ct);
            if (others.FirstOrDefault(n => ProductionPlanRules.NameKey(n) == ProductionPlanRules.NameKey(name)) is { } taken)
            {
                throw new FieldConflictException($"Отдел «{taken}» уже есть.");
            }

            renamedFrom = department.Name;
            department.Name = name;
            department.UpdatedAt = DateTimeOffset.UtcNow;
        }

        // Подразделения Verifix цеха: выбранные привязываются к отделу цеха, снятые — отвязываются. Чужое подразделение можно забрать только у другого цеха;
        // привязанное к отделу не из производства перепривязывают в настройках Verifix.
        List<string>? divisionNames = null;
        if (input.DivisionIds is not null)
        {
            var ids = input.DivisionIds.Distinct().ToList();
            if (ids.Count > ProductionPlanRules.MaxWorkshopDivisions)
            {
                throw new FieldValidationException($"У цеха — до {ProductionPlanRules.MaxWorkshopDivisions} подразделений Verifix.");
            }

            var rows = await db.HrReferences.Where(r => r.Kind == HrReferenceKinds.Division && (ids.Contains(r.VerifixId) || r.DepartmentCode == department.Code))
                .ToListAsync(ct);
            var picked = rows.Where(r => ids.Contains(r.VerifixId)).ToList();
            if (picked.Count != ids.Count)
            {
                throw new FieldValidationException("Подразделение Verifix не найдено — синхронизируйте справочники Verifix.");
            }

            if (picked.Any(r => r.DepartmentCode is { } c && c != department.Code))
            {
                var workshops = await db.ProductionWorkshops.AsNoTracking().Select(w => w.Department!.Code).ToListAsync(ct);
                if (picked.FirstOrDefault(r => r.DepartmentCode is { } c && c != department.Code && !workshops.Contains(c)) is { } foreign)
                {
                    if (foreign.DepartmentCode == ProductionOrderService.ProductionDepartment)
                    {
                        throw new FieldValidationException(
                            $"Подразделение «{foreign.Name}» привязано ко всему отделу «Производство» — снимите его в блоке «Работники производства в Verifix».");
                    }

                    var owner = await db.Departments.AsNoTracking().Where(d => d.Code == foreign.DepartmentCode).Select(d => d.Name).FirstOrDefaultAsync(ct);
                    throw new FieldValidationException($"Подразделение «{foreign.Name}» привязано к отделу «{owner ?? foreign.DepartmentCode}» — перепривязать его можно в настройках Verifix.");
                }
            }

            foreach (var row in rows)
            {
                row.DepartmentCode = ids.Contains(row.VerifixId) ? department.Code : null;
            }

            divisionNames = picked.Select(r => r.Name).Order(StringComparer.CurrentCulture).ToList();
        }

        var shop = await db.ProductionWorkshops.Include(w => w.Members).FirstOrDefaultAsync(w => w.DepartmentId == departmentId, ct);
        var created = shop is null;
        if (shop is null)
        {
            shop = new ProductionWorkshop { DepartmentId = departmentId };
            db.ProductionWorkshops.Add(shop);
        }

        shop.IsActive = input.IsActive;
        shop.WorkDays = mask;
        shop.ShiftsPerDay = input.ShiftsPerDay;
        shop.FirstShiftStart = firstShift;
        shop.ShiftHours = input.ShiftHours;
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        foreach (var member in shop.Members.Where(m => m.Role == ProductionWorkshopRoles.Master && !masterIds.Contains(m.UserId)).ToList())
        {
            shop.Members.Remove(member);
            db.ProductionWorkshopMembers.Remove(member);
        }

        foreach (var id in masterIds.Where(id => shop.Members.All(m => m.UserId != id || m.Role != ProductionWorkshopRoles.Master)))
        {
            var member = new ProductionWorkshopMember { WorkshopId = shop.Id, UserId = id, Role = ProductionWorkshopRoles.Master };
            shop.Members.Add(member);
            db.ProductionWorkshopMembers.Add(member);
        }

        if (memberIds is not null)
        {
            foreach (var member in shop.Members.Where(m => m.Role == ProductionWorkshopRoles.Staff && !memberIds.Contains(m.UserId)).ToList())
            {
                shop.Members.Remove(member);
                db.ProductionWorkshopMembers.Remove(member);
            }

            foreach (var id in memberIds.Where(id => shop.Members.All(m => m.UserId != id || m.Role != ProductionWorkshopRoles.Staff)))
            {
                var member = new ProductionWorkshopMember { WorkshopId = shop.Id, UserId = id, Role = ProductionWorkshopRoles.Staff };
                shop.Members.Add(member);
                db.ProductionWorkshopMembers.Add(member);
            }
        }

        var names = masterNames.Select(m => m.FullName).Order(StringComparer.CurrentCulture).ToList();
        var staffText = memberNames is null ? null
            : $", сотрудники цеха — {(memberNames.Count == 0 ? "не закреплены" : string.Join(", ", memberNames.Order(StringComparer.CurrentCulture)))}";
        var divisionText = divisionNames is null ? null
            : $", подразделения Verifix — {(divisionNames.Count == 0 ? "не привязаны" : string.Join(", ", divisionNames))}";
        var renameText = renamedFrom is null ? null : $"Цех «{renamedFrom}» переименован в «{department.Name}»; ";
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionPlanRules.WorkshopDoc, DocId = shop.Id, ActorId = ctx.UserId, Action = created ? "created" : "updated",
            Text = Cut($"{renameText}Цех «{department.Name}»: {(input.IsActive ? "действует" : "выключен")}, рабочие дни — {DaysLabel(mask)}, смен в день — {input.ShiftsPerDay} "
                       + $"(с {(firstShift ?? ProductionShiftCrewRules.DefaultStart):HH:mm}, по {ProductionShiftCrewRules.Hours(input.ShiftsPerDay, input.ShiftHours)} ч), мастера — {(names.Count == 0 ? "не назначены" : string.Join(", ", names))}{staffText}{divisionText}"),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Цех уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("Цех уже добавили в другом окне — обновите страницу.");
        }

        return await WorkshopsAsync(ctx, ct);
    }

    // ---------- Обзор недели ----------

    /// <summary>Недельный обзор: цеха (действующие и те, у кого на неделе есть план), версии плана, итоги по единицам, расхождения, факт.</summary>
    public async Task<PlanWeekOverview> WeekAsync(ProcurementContext ctx, DateOnly? week, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequireSee(access);
        var start = ProductionPlanRules.WeekStart(week ?? Today);
        var shops = await db.ProductionWorkshops.AsNoTracking().Where(w => w.IsActive).Select(w => new { w.DepartmentId, w.Department!.Name }).ToListAsync(ct);
        var plans = await db.ProductionWeekPlans.AsNoTracking()
            .Where(p => p.WeekStart == start && (p.Status == ProductionPlanStatus.Draft || p.Status == ProductionPlanStatus.Approved))
            .Select(p => new { p.Id, p.Number, p.DepartmentId, p.VersionNo, p.Status, p.Department!.Name }).ToListAsync(ct);
        var departments = shops.Select(s => (s.DepartmentId, s.Name)).Concat(plans.Select(p => (p.DepartmentId, p.Name))).DistinctBy(d => d.DepartmentId)
            .Where(d => access.Sees(d.DepartmentId)).OrderBy(d => d.Name, StringComparer.CurrentCulture).ToList();
        var approvedIds = plans.Where(p => p.Status == ProductionPlanStatus.Approved).Select(p => p.Id).ToList();
        var lines = await db.ProductionWeekPlanLines.AsNoTracking().Where(l => approvedIds.Contains(l.PlanId))
            .Select(l => new { l.Id, l.PlanId, l.Unit, l.Quantity }).ToListAsync(ct);
        var days = await db.ProductionDayPlans.AsNoTracking().Where(d => approvedIds.Contains(d.PlanId))
            .Select(d => new { d.Id, d.PlanId, d.LineId, d.Quantity, d.Unit }).ToListAsync(ct);
        var dayOrders = await OrdersByDayAsync(days.Select(d => d.Id).ToList(), ct);
        var pending = await db.ProductionPlanProposals.AsNoTracking().Where(p => p.WeekStart == start && p.Status == ProductionPlanProposalStatus.Pending)
            .GroupBy(p => p.DepartmentId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var rows = departments.Select(d =>
        {
            var approved = plans.FirstOrDefault(p => p.DepartmentId == d.DepartmentId && p.Status == ProductionPlanStatus.Approved);
            var draft = plans.FirstOrDefault(p => p.DepartmentId == d.DepartmentId && p.Status == ProductionPlanStatus.Draft);
            var planLines = approved is null ? [] : lines.Where(l => l.PlanId == approved.Id).ToList();
            var planDays = approved is null ? [] : days.Where(x => x.PlanId == approved.Id).ToList();
            var unitOf = planLines.ToDictionary(l => l.Id, l => l.Unit);
            var totals = planLines.Select(l => l.Unit).Concat(planDays.Where(x => x.LineId is null).Select(x => x.Unit!)).Distinct().Order().Select(unit =>
            {
                var regular = planDays.Where(x => x.LineId is { } lid && unitOf[lid] == unit).ToList();
                var extra = planDays.Where(x => x.LineId is null && x.Unit == unit).ToList();
                var fact = regular.Concat(extra).Sum(x => dayOrders.TryGetValue(x.Id, out var o) ? o.Fact ?? 0 : 0);
                return new PlanUnitTotal(unit, planLines.Where(l => l.Unit == unit).Sum(l => l.Quantity), regular.Sum(x => x.Quantity), extra.Sum(x => x.Quantity), fact);
            }).ToList();
            var mismatches = planLines.Count(l => ProductionPlanRules.Gap(l.Quantity, planDays.Where(x => x.LineId == l.Id).Select(x => x.Quantity)) != 0);
            return new PlanWeekRow(d.DepartmentId, d.Name, approved?.Id, approved?.Number ?? draft?.Number, approved?.VersionNo, draft?.Id, draft?.VersionNo, planLines.Count,
                totals, mismatches, pending.GetValueOrDefault(d.DepartmentId), access.Master(d.DepartmentId));
        }).ToList();
        return new PlanWeekOverview(start, ProductionPlanRules.Week(start), rows, access.Planner, Today);
    }

    // ---------- Карточка плана ----------

    public async Task<PlanView> GetAsync(ProcurementContext ctx, Guid id, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequireSee(access);
        var plan = await PlanAsync(id, false, ct) ?? throw new FieldNotFoundException("План не найден.");
        if (!access.Sees(plan.DepartmentId))
        {
            throw new FieldNotFoundException("План не найден.");
        }

        var versions = await db.ProductionWeekPlans.AsNoTracking().Where(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart).OrderBy(p => p.VersionNo)
            .Select(p => new PlanVersionRef(p.Id, p.VersionNo, p.Status, p.CreatedAt, p.ApprovedAt, p.Reason)).ToListAsync(ct);
        var approvedId = versions.FirstOrDefault(v => v.Status == ProductionPlanStatus.Approved)?.Id;
        var draftId = versions.FirstOrDefault(v => v.Status == ProductionPlanStatus.Draft)?.Id;
        var shop = await db.ProductionWorkshops.AsNoTracking().FirstOrDefaultAsync(w => w.DepartmentId == plan.DepartmentId, ct);
        var recipeIds = plan.Lines.Select(l => l.RecipeId).Concat(plan.Days.Where(d => d.RecipeId is not null).Select(d => d.RecipeId!.Value)).Distinct().ToList();
        var recipeVersions = await db.ProductionRecipes.AsNoTracking().Where(r => recipeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.VersionNo, ct);
        var previous = plan.RevisesId is { } prevId
            ? await db.ProductionWeekPlanLines.AsNoTracking().Where(l => l.PlanId == prevId).ToDictionaryAsync(l => l.Key, l => l.Quantity, ct)
            : null;
        var revisesVersion = plan.RevisesId is { } rid ? versions.FirstOrDefault(v => v.Id == rid)?.VersionNo : null;
        var orderMap = await OrdersByDayAsync(plan.Days.Select(d => d.Id).ToList(), ct);
        var lineKeys = plan.Lines.ToDictionary(l => l.Id, l => l.Key);

        PlanDayView Day(ProductionDayPlan d)
        {
            var order = orderMap.GetValueOrDefault(d.Id);
            return new PlanDayView(d.Id, d.Key, d.LineId is { } lid ? lineKeys[lid] : null, d.Date, d.Quantity, d.RecipeCode, d.ProductName, d.Unit, d.Comment,
                d.Shifts.OrderBy(s => s.ShiftNo).Select(s => new PlanShiftView(s.ShiftNo, s.Quantity)).ToList(), d.Shifts.Sum(s => s.Quantity), order,
                ProductionPlanRules.Locked(order?.Status));
        }

        var lines = plan.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var days = plan.Days.Where(d => d.LineId == l.Id).OrderBy(d => d.Date).Select(Day).ToList();
            var total = days.Sum(d => d.Quantity);
            decimal? before = previous is not null && previous.TryGetValue(l.Key, out var q) ? q : null;
            var change = previous is null ? null : before is null ? "added" : before != l.Quantity ? "changed" : null;
            return new PlanLineView(l.Id, l.Key, l.LineNo, l.RecipeCode, l.RecipeId, recipeVersions.GetValueOrDefault(l.RecipeId), l.ProductName, l.Unit, l.Quantity,
                l.ResponsibleId, l.Responsible?.FullName, l.Comment, total, total - l.Quantity, days.Sum(d => d.Order?.Fact ?? 0), days, change, before);
        }).ToList();
        var extras = plan.Days.Where(d => d.LineId is null).OrderBy(d => d.Date).ThenBy(d => d.ProductName).Select(Day).ToList();
        var totals = lines.Select(l => l.Unit).Concat(extras.Select(e => e.Unit!)).Distinct().Order().Select(unit => new PlanUnitTotal(unit,
            lines.Where(l => l.Unit == unit).Sum(l => l.Quantity), lines.Where(l => l.Unit == unit).Sum(l => l.DaysTotal), extras.Where(e => e.Unit == unit).Sum(e => e.Quantity),
            lines.Where(l => l.Unit == unit).Sum(l => l.Fact) + extras.Where(e => e.Unit == unit).Sum(e => e.Order?.Fact ?? 0))).ToList();
        var (materials, problems) = await MaterialsAsync(plan, ct);
        var proposals = await ProposalsAsync(ctx, plan, ct);
        var history = await HistoryAsync(versions, ct);

        var current = plan.Status is ProductionPlanStatus.Draft or ProductionPlanStatus.Approved;
        var correcting = plan.Status == ProductionPlanStatus.Approved && draftId is not null;
        var daysOpen = plan.Status == ProductionPlanStatus.Draft || (plan.Status == ProductionPlanStatus.Approved && !correcting);
        var master = access.Master(plan.DepartmentId);
        var can = new PlanAbilities(
            access.Planner && plan.Status == ProductionPlanStatus.Draft,
            access.Planner && plan.Status == ProductionPlanStatus.Draft,
            access.Planner && plan.Status == ProductionPlanStatus.Approved && !correcting,
            access.Planner && current && !correcting,
            access.Planner && daysOpen,
            (access.Planner && daysOpen) || (master && plan.Status == ProductionPlanStatus.Approved && !correcting),
            master && plan.Status == ProductionPlanStatus.Approved,
            access.Planner,
            ctx.Produces && (access.Planner || master) && plan.Status == ProductionPlanStatus.Approved);
        var people = can.Edit ? await PeopleAsync(ct, plan.DepartmentId) : [];
        return new PlanView(plan.Id, plan.Number, plan.DepartmentId, plan.Department!.Name, plan.WeekStart, plan.VersionNo, plan.Status, plan.RevisesId, revisesVersion, plan.Reason,
            plan.Comment, plan.CreatedBy?.FullName ?? "—", plan.CreatedAt, plan.ApprovedBy?.FullName, plan.ApprovedAt, plan.CancelReason, plan.Version,
            ProductionPlanRules.Week(plan.WeekStart), ProductionPlanRules.Days(shop?.WorkDays ?? ProductionPlanRules.DefaultWorkDays), shop?.ShiftsPerDay ?? 2, lines, extras,
            totals, materials, problems, versions, approvedId, draftId, proposals, history, can, people, master, Today);
    }

    /// <summary>
    /// Сырьё на план: расчёт цепочки техкарты строки (версия строки — утверждённая, не меняется) на недельный объём и на дополнительные задания,
    /// по позициям склада; годного — на всех складах. Карта не считается — строка в «проблемах», а не нули.
    /// </summary>
    private async Task<(IReadOnlyList<PlanMaterialView>, IReadOnlyList<string>)> MaterialsAsync(ProductionWeekPlan plan, CancellationToken ct)
    {
        var work = plan.Lines.Select(l => (l.RecipeId, l.RecipeCode, l.Quantity))
            .Concat(plan.Days.Where(d => d.LineId is null && d.RecipeId is not null && d.Quantity > 0).Select(d => (d.RecipeId!.Value, d.RecipeCode!, d.Quantity))).ToList();
        if (work.Count == 0)
        {
            return (Array.Empty<PlanMaterialView>(), Array.Empty<string>());
        }

        var ids = work.Select(w => w.Item1).Distinct().ToList();
        var recipes = (await ProductionRecipeService.LoadAsync(db, r => ids.Contains(r.Id), false, ct)).ToDictionary(r => r.Id);
        var need = new Dictionary<Guid, decimal>();
        var info = new Dictionary<Guid, (string Sku, string Name, string Unit)>();
        var problems = new List<string>();
        foreach (var (recipeId, code, quantity) in work)
        {
            if (!recipes.TryGetValue(recipeId, out var recipe))
            {
                continue;
            }

            var calc = ProductionCalc.Plan(ProductionRecipeCalc.From(recipe), quantity);
            if (calc.Problems.Count > 0)
            {
                problems.Add($"Техкарта {code}: {calc.Problems[0]}");
                continue;
            }

            foreach (var line in ProductionRecipeCalc.OrderLines(recipe, calc))
            {
                need[line.ItemId] = need.GetValueOrDefault(line.ItemId) + line.Required;
                var item = recipe.Lines.First(x => x.ItemId == line.ItemId).Item!;
                info[line.ItemId] = (item.Sku, item.Name, item.UnitCode);
            }
        }

        var available = await ProductionStock.AvailableAsync(db, need.Keys, null, Today, ct);
        var briefs = plan.Status == ProductionPlanStatus.Approved ? await needs.BriefAsync(plan.WeekStart, need.Keys, ct) : new Dictionary<Guid, NeedBrief>();
        var rows = need.Select(n =>
        {
            var (sku, name, unit) = info[n.Key];
            var free = available.GetValueOrDefault(n.Key);
            return new PlanMaterialView(n.Key, sku, name, unit, n.Value, free, Math.Max(0, n.Value - free), briefs.GetValueOrDefault(n.Key));
        }).OrderByDescending(m => m.Shortage > 0).ThenBy(m => m.Name, StringComparer.CurrentCulture).ToList();
        return (rows, problems.Distinct().ToList());
    }

    private async Task<IReadOnlyList<PlanEventView>> HistoryAsync(IReadOnlyList<PlanVersionRef> versions, CancellationToken ct)
    {
        var ids = versions.Select(v => v.Id).ToList();
        var numbers = versions.ToDictionary(v => v.Id, v => v.VersionNo);
        var rows = await db.ProcurementAuditLogs.AsNoTracking().Where(e => e.DocType == ProductionPlanRules.PlanDoc && ids.Contains(e.DocId))
            .OrderByDescending(e => e.CreatedAt).Take(300)
            .Select(e => new { e.Id, e.Action, e.Text, Actor = e.Actor == null ? "Система" : e.Actor.FullName, e.Comment, e.CreatedAt, e.DocId }).ToListAsync(ct);
        return rows.Select(e => new PlanEventView(e.Id, e.Action, e.Text, e.Actor, e.Comment, e.CreatedAt, numbers.GetValueOrDefault(e.DocId))).ToList();
    }

    // ---------- Создание, строки, утверждение, корректировка, отмена ----------

    /// <summary>Новый план цеха на неделю — черновик; можно скопировать строки утверждённого плана прошлой недели (продукты с действующей техкартой).</summary>
    public async Task<Guid> CreateAsync(ProcurementContext ctx, PlanCreateInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Недельный план составляет");
        if (input.DepartmentId is not { } departmentId
            || !await db.ProductionWorkshops.AnyAsync(w => w.DepartmentId == departmentId && w.IsActive, ct))
        {
            throw new FieldValidationException("Выберите действующий цех — цехи настраивают в «Настройки → Отделы → Производство → Цехи».");
        }

        if (input.WeekStart is not { } start || start != ProductionPlanRules.WeekStart(start))
        {
            throw new FieldValidationException("Неделя плана начинается с понедельника.");
        }

        if (start.AddDays(6) < Today.AddDays(-28) || start > Today.AddDays(366))
        {
            throw new FieldValidationException("План составляют на неделю не раньше месяца назад и не дальше года вперёд.");
        }

        var existing = await db.ProductionWeekPlans.AsNoTracking().Where(p => p.DepartmentId == departmentId && p.WeekStart == start)
            .Select(p => new { p.Number, p.VersionNo, p.Status }).ToListAsync(ct);
        if (existing.FirstOrDefault(p => ProductionPlanRules.Open(p.Status)) is { } open)
        {
            throw new FieldConflictException($"На эту неделю у цеха уже есть план {open.Number} — откройте его.");
        }

        var plan = new ProductionWeekPlan
        {
            Number = existing.FirstOrDefault()?.Number ?? await numbers.NextAsync(ProductionPlanRules.PlanPrefix, ct), DepartmentId = departmentId, WeekStart = start,
            VersionNo = existing.Count == 0 ? 1 : existing.Max(p => p.VersionNo) + 1, CreatedById = ctx.UserId,
        };
        var copied = new List<string>();
        var skipped = new List<string>();
        if (input.CopyPrevious)
        {
            var source = await db.ProductionWeekPlans.AsNoTracking().Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.DepartmentId == departmentId && p.WeekStart == start.AddDays(-7) && p.Status == ProductionPlanStatus.Approved, ct)
                ?? throw new FieldConflictException("На прошлой неделе у цеха нет утверждённого плана — копировать нечего.");
            var codes = source.Lines.Select(l => l.RecipeCode).ToList();
            var active = await db.ProductionRecipes.AsNoTracking().Where(r => codes.Contains(r.Code) && r.Status == ProductionRecipeStatus.Active)
                .ToDictionaryAsync(r => r.Code, ct);
            foreach (var line in source.Lines.OrderBy(l => l.LineNo))
            {
                if (!active.TryGetValue(line.RecipeCode, out var recipe) || recipe.OutputUnit != line.Unit)
                {
                    skipped.Add(line.ProductName);
                    continue;
                }

                plan.Lines.Add(new ProductionWeekPlanLine
                {
                    PlanId = plan.Id, LineNo = plan.Lines.Count + 1, RecipeCode = recipe.Code, RecipeId = recipe.Id, ProductName = recipe.Name, Unit = recipe.OutputUnit,
                    Quantity = line.Quantity, ResponsibleId = line.ResponsibleId, Comment = line.Comment,
                });
                copied.Add(recipe.Name);
            }
        }

        db.ProductionWeekPlans.Add(plan);
        var text = $"Создан план на неделю {ProductionPlanRules.WeekLabel(start)}, версия {plan.VersionNo}"
                   + (input.CopyPrevious ? $"; скопировано с прошлой недели: {copied.Count}" + (skipped.Count > 0 ? $", без действующей техкарты: {string.Join(", ", skipped)}" : "") : "");
        Log(ctx, plan.Id, "created", text, null, null, null, ProductionPlanStatus.Draft);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("План на эту неделю уже создали в другом окне — обновите страницу.");
        }

        return plan.Id;
    }

    /// <summary>Строки черновика целиком: продукт (действующая техкарта), количество в единице выхода, ответственный, комментарий; общий комментарий.</summary>
    public async Task<PlanView> SaveLinesAsync(ProcurementContext ctx, Guid id, PlanLinesInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Недельный план правит");
        var plan = await PlanAsync(id, true, ct) ?? throw new FieldNotFoundException("План не найден.");
        if (plan.Status != ProductionPlanStatus.Draft)
        {
            throw new FieldConflictException("Утверждённый план не правят — сделайте корректировку (новую версию с причиной).");
        }

        CheckVersion(plan, input.Version);
        var rows = input.Lines ?? [];
        if (rows.Count > ProductionPlanRules.MaxLines)
        {
            throw new FieldValidationException($"В недельном плане — до {ProductionPlanRules.MaxLines} продуктов.");
        }

        var recipeIds = rows.Select(r => r.RecipeId ?? Guid.Empty).Distinct().ToList();
        var recipes = await db.ProductionRecipes.AsNoTracking().Where(r => recipeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var responsibleIds = rows.Where(r => r.ResponsibleId is not null).Select(r => r.ResponsibleId!.Value).Distinct().ToList();
        var activeUsers = await db.Users.AsNoTracking().Where(u => responsibleIds.Contains(u.Id) && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        if (rows.Where(r => r.Key is not null).GroupBy(r => r.Key).Any(g => g.Count() > 1))
        {
            throw new FieldValidationException("Строка плана повторяется — обновите страницу.");
        }

        var keep = new List<(ProductionWeekPlanLine Line, PlanLineInput Input, ProductionRecipe Recipe)>();
        foreach (var row in rows)
        {
            if (row.RecipeId is not { } rid || !recipes.TryGetValue(rid, out var recipe))
            {
                throw new FieldValidationException("Выберите продукт — действующую техкарту.");
            }

            // Другой продукт в той же строке — новая строка (у прежней свои дни и задания).
            var existing = row.Key is { } key ? plan.Lines.FirstOrDefault(l => l.Key == key && l.RecipeCode == recipe.Code) : null;
            if (recipe.Status != ProductionRecipeStatus.Active && existing?.RecipeId != recipe.Id)
            {
                throw new FieldValidationException($"Техкарта {recipe.Code} (версия {recipe.VersionNo}) не действующая — в план ставят продукт с действующей техкартой.");
            }

            if (!ProductionPlanRules.ValidQuantity(row.Quantity, recipe.OutputUnit))
            {
                throw new FieldValidationException(ProductionPlanRules.Digits(recipe.OutputUnit) == 0
                    ? $"«{recipe.Name}»: количество в «{recipe.OutputUnit}» — целое больше нуля."
                    : $"«{recipe.Name}»: количество — больше нуля, не больше трёх знаков после запятой.");
            }

            if (row.ResponsibleId is { } rp && !activeUsers.Contains(rp))
            {
                throw new FieldValidationException("Ответственный — действующий пользователь OneBase.");
            }

            if (keep.Any(k => k.Recipe.Code == recipe.Code))
            {
                throw new FieldValidationException($"«{recipe.Name}» уже есть в плане — один продукт — одна строка.");
            }

            keep.Add((existing ?? new ProductionWeekPlanLine { PlanId = plan.Id, RecipeCode = recipe.Code, ProductName = recipe.Name, Unit = recipe.OutputUnit }, row, recipe));
        }

        var removed = plan.Lines.Where(l => keep.All(k => k.Line != l)).ToList();
        if (removed.Count > 0 && plan.RevisesId is { } revises)
        {
            // Строку с заданием на выпуск в действующей версии не убирают: задание потеряло бы свой день плана.
            var keys = removed.Select(l => l.Key).ToList();
            var busy = await db.ProductionOrders.AsNoTracking()
                .Where(o => o.Status != ProductionOrderStatus.Cancelled && o.DayPlanId != null
                            && db.ProductionDayPlans.Any(d => d.Id == o.DayPlanId && d.PlanId == revises && d.Line != null && keys.Contains(d.Line.Key)))
                .Select(o => o.Number).ToListAsync(ct);
            if (busy.Count > 0)
            {
                throw new FieldConflictException($"По убираемому продукту уже есть задания на выпуск ({string.Join(", ", busy)}) — строку не убрать, уменьшите количество.");
            }
        }

        var changes = new List<string>();
        foreach (var line in removed)
        {
            changes.Add($"убрано «{line.ProductName}» {Qty(line.Quantity)} {line.Unit}");
            plan.Lines.Remove(line);
            db.ProductionWeekPlanLines.Remove(line);
            foreach (var day in plan.Days.Where(d => d.LineId == line.Id).ToList())
            {
                plan.Days.Remove(day);
                db.ProductionDayPlans.Remove(day);
            }
        }

        var no = 0;
        foreach (var (line, row, recipe) in keep)
        {
            no++;
            var isNew = !plan.Lines.Contains(line);
            if (isNew)
            {
                changes.Add($"добавлено «{recipe.Name}» {Qty(row.Quantity)} {recipe.OutputUnit}");
                plan.Lines.Add(line);
                db.ProductionWeekPlanLines.Add(line);
            }
            else if (line.RecipeId != recipe.Id || line.Quantity != row.Quantity || line.ResponsibleId != row.ResponsibleId)
            {
                changes.Add(line.Quantity != row.Quantity
                    ? $"«{line.ProductName}» {Qty(line.Quantity)} → {Qty(row.Quantity)} {line.Unit}"
                    : $"«{line.ProductName}»: ответственный или техкарта");
            }

            line.LineNo = no;
            line.RecipeCode = recipe.Code;
            line.RecipeId = recipe.Id;
            line.ProductName = recipe.Name;
            line.Unit = recipe.OutputUnit;
            line.Quantity = row.Quantity;
            line.ResponsibleId = row.ResponsibleId;
            line.Comment = Clean(row.Comment, 1000);
        }

        var comment = Clean(input.Comment, 2000);
        if (comment != plan.Comment)
        {
            changes.Add("комментарий");
            plan.Comment = comment;
        }

        plan.UpdatedAt = DateTimeOffset.UtcNow;
        if (changes.Count > 0)
        {
            Log(ctx, plan.Id, "lines", $"Изменено: {string.Join("; ", changes)}");
        }

        await SaveAsync(ct);
        return await GetAsync(ctx, plan.Id, ct);
    }

    /// <summary>
    /// Утвердить черновик (начальник производства): строки — на действующие версии техкарт; продукты без дней раскладываются по рабочим дням
    /// цеха (с сегодняшнего, если неделя идёт). Корректировка: прежняя версия — «заменена», задания на выпуск переходят к дням новой версии.
    /// Мастерам цеха и ответственным — уведомление.
    /// </summary>
    public async Task<PlanView> ApproveAsync(ProcurementContext ctx, Guid id, PlanReasonInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Недельный план утверждает");
        var plan = await PlanAsync(id, true, ct) ?? throw new FieldNotFoundException("План не найден.");
        if (plan.Status != ProductionPlanStatus.Draft)
        {
            throw new FieldConflictException("План уже утверждён или закрыт.");
        }

        CheckVersion(plan, input.Version);
        if (plan.Lines.Count == 0)
        {
            throw new FieldValidationException("Добавьте в план хотя бы один продукт.");
        }

        // Продукты — на действующие версии техкарт (по ним считаются сырьё и задания).
        var codes = plan.Lines.Select(l => l.RecipeCode).Concat(plan.Days.Where(d => d.LineId is null).Select(d => d.RecipeCode!)).Distinct().ToList();
        var active = await db.ProductionRecipes.AsNoTracking().Where(r => codes.Contains(r.Code) && r.Status == ProductionRecipeStatus.Active).ToDictionaryAsync(r => r.Code, ct);
        var missing = codes.Where(c => !active.ContainsKey(c)).ToList();
        if (missing.Count > 0)
        {
            throw new FieldConflictException($"Нет действующей техкарты: {string.Join(", ", missing)} — утвердите техкарту или уберите продукт из плана.");
        }

        var unitChanged = plan.Lines.Where(l => active[l.RecipeCode].OutputUnit != l.Unit).Select(l => l.ProductName).ToList();
        if (unitChanged.Count > 0)
        {
            throw new FieldConflictException($"У техкарты сменилась единица выхода: {string.Join(", ", unitChanged)} — откройте строку и сохраните количество заново.");
        }

        foreach (var line in plan.Lines)
        {
            line.RecipeId = active[line.RecipeCode].Id;
        }

        foreach (var extra in plan.Days.Where(d => d.LineId is null))
        {
            extra.RecipeId = active[extra.RecipeCode!].Id;
        }

        // Продукты без дней — поровну по рабочим дням цеха; идущая неделя — с сегодняшнего дня.
        var shop = await db.ProductionWorkshops.AsNoTracking().FirstOrDefaultAsync(w => w.DepartmentId == plan.DepartmentId, ct);
        var work = ProductionPlanRules.WorkDates(plan.WeekStart, shop?.WorkDays ?? ProductionPlanRules.DefaultWorkDays);
        var ahead = work.Where(d => d >= Today).ToList();
        var targets = ahead.Count > 0 ? ahead : work;
        var spread = new List<string>();
        foreach (var line in plan.Lines.Where(l => plan.Days.All(d => d.LineId != l.Id)).OrderBy(l => l.LineNo))
        {
            foreach (var (date, qty) in ProductionPlanRules.Distribute(line.Quantity, targets, line.Unit).Where(x => x.Value > 0))
            {
                AddDay(plan, new ProductionDayPlan { PlanId = plan.Id, LineId = line.Id, Date = date, Quantity = qty });
            }

            spread.Add(line.ProductName);
        }

        var text = $"Утверждён план на неделю {ProductionPlanRules.WeekLabel(plan.WeekStart)}, версия {plan.VersionNo}: продуктов — {plan.Lines.Count}";
        if (spread.Count > 0)
        {
            text += $"; по дням ({string.Join(", ", targets.Select(d => d.ToString("dd.MM", CultureInfo.InvariantCulture)))}) разложено автоматически: {string.Join(", ", spread)}";
        }

        if (plan.RevisesId is { } prevId)
        {
            var prev = await PlanAsync(prevId, true, ct) ?? throw new FieldNotFoundException("Исправляемая версия плана не найдена.");
            if (prev.Status != ProductionPlanStatus.Approved)
            {
                throw new FieldConflictException("Исправляемая версия уже не действует — обновите страницу.");
            }

            // Задания на выпуск переходят к тем же дням новой версии; день с заданием убрать нельзя.
            var prevDayIds = prev.Days.Select(d => d.Id).ToList();
            var linked = await db.ProductionOrders.Where(o => o.DayPlanId != null && prevDayIds.Contains(o.DayPlanId.Value)).ToListAsync(ct);
            var lost = new List<string>();
            foreach (var order in linked)
            {
                var key = prev.Days.First(d => d.Id == order.DayPlanId).Key;
                var day = plan.Days.FirstOrDefault(d => d.Key == key);
                if (day is null)
                {
                    if (order.Status != ProductionOrderStatus.Cancelled)
                    {
                        lost.Add(order.Number);
                    }

                    continue;
                }

                order.DayPlanId = day.Id;
            }

            if (lost.Count > 0)
            {
                throw new FieldConflictException($"В новой версии убраны дни с заданиями на выпуск ({string.Join(", ", lost)}) — верните эти дни или отмените задания.");
            }

            prev.Status = ProductionPlanStatus.Superseded;
            prev.ClosedAt = DateTimeOffset.UtcNow;
            prev.ClosedById = ctx.UserId;
            prev.UpdatedAt = prev.ClosedAt;
            text += $"; заменяет версию {prev.VersionNo}" + Diff(prev, plan);
            Log(ctx, prev.Id, "superseded", $"Заменена версией {plan.VersionNo}", plan.Reason, null, ProductionPlanStatus.Approved,
                ProductionPlanStatus.Superseded);
        }

        plan.Status = ProductionPlanStatus.Approved;
        plan.ApprovedAt = DateTimeOffset.UtcNow;
        plan.ApprovedById = ctx.UserId;
        plan.UpdatedAt = plan.ApprovedAt;
        Log(ctx, plan.Id, "approved", text, plan.Reason, null, ProductionPlanStatus.Draft, ProductionPlanStatus.Approved);

        var people = (await MastersAsync(plan.DepartmentId, ct)).Concat(plan.Lines.Where(l => l.ResponsibleId is not null).Select(l => l.ResponsibleId!.Value))
            .Where(u => u != ctx.UserId).Distinct().ToList();
        foreach (var user in people)
        {
            notifier.Notify(user, UserNotificationKind.ProductionPlan,
                plan.RevisesId is null ? $"Утверждён план производства на неделю {ProductionPlanRules.WeekLabel(plan.WeekStart)}"
                    : $"Скорректирован план производства на неделю {ProductionPlanRules.WeekLabel(plan.WeekStart)}",
                $"{plan.Department!.Name}: продуктов — {plan.Lines.Count}, версия {plan.VersionNo}" + (plan.Reason is { } r ? $". Причина: {r}" : ""), Link(plan));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("План уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("На эту неделю у цеха уже есть утверждённый план — обновите страницу.");
        }

        return await ChangedAsync(ctx, plan.Id, ct);
    }

    /// <summary>После изменения действующего плана — пересчёт потребности в сырье недели (единый механизм для снабжения), затем карточка плана.</summary>
    private async Task<PlanView> ChangedAsync(ProcurementContext ctx, Guid id, CancellationToken ct)
    {
        var week = await db.ProductionWeekPlans.AsNoTracking().Where(p => p.Id == id).Select(p => (DateOnly?)p.WeekStart).FirstOrDefaultAsync(ct);
        if (week is { } start)
        {
            await needs.RecalculateSafeAsync(start, ctx.UserId, ct);
        }

        return await GetAsync(ctx, id, ct);
    }

    /// <summary>
    /// Корректировка утверждённого плана: новая версия-черновик с причиной — копия строк, дней и смен (те же ключи); действующая версия работает,
    /// пока новую не утвердят. Одна корректировка за раз.
    /// </summary>
    public async Task<Guid> ReviseAsync(ProcurementContext ctx, Guid id, PlanReasonInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Утверждённый план корректирует");
        var reason = Clean(input.Reason, 1000) ?? throw new FieldValidationException("Напишите причину корректировки.");
        var plan = await PlanAsync(id, false, ct) ?? throw new FieldNotFoundException("План не найден.");
        if (plan.Status != ProductionPlanStatus.Approved)
        {
            throw new FieldConflictException("Корректируют действующий (утверждённый) план.");
        }

        CheckVersion(plan, input.Version);
        if (await db.ProductionWeekPlans.AnyAsync(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart && p.Status == ProductionPlanStatus.Draft, ct))
        {
            throw new FieldConflictException("Корректировка этого плана уже начата — продолжите её или отмените черновик.");
        }

        var max = await db.ProductionWeekPlans.Where(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart).MaxAsync(p => p.VersionNo, ct);
        var copy = new ProductionWeekPlan
        {
            Number = plan.Number, DepartmentId = plan.DepartmentId, WeekStart = plan.WeekStart, VersionNo = max + 1, RevisesId = plan.Id, Reason = reason, Comment = plan.Comment,
            CreatedById = ctx.UserId,
        };
        var lineMap = new Dictionary<Guid, Guid>();
        foreach (var line in plan.Lines.OrderBy(l => l.LineNo))
        {
            var clone = new ProductionWeekPlanLine
            {
                PlanId = copy.Id, Key = line.Key, LineNo = line.LineNo, RecipeCode = line.RecipeCode, RecipeId = line.RecipeId, ProductName = line.ProductName, Unit = line.Unit,
                Quantity = line.Quantity, ResponsibleId = line.ResponsibleId, Comment = line.Comment,
            };
            lineMap[line.Id] = clone.Id;
            copy.Lines.Add(clone);
        }

        foreach (var day in plan.Days)
        {
            var clone = new ProductionDayPlan
            {
                PlanId = copy.Id, Key = day.Key, LineId = day.LineId is { } lid ? lineMap[lid] : null, Date = day.Date, Quantity = day.Quantity, RecipeCode = day.RecipeCode,
                RecipeId = day.RecipeId, ProductName = day.ProductName, Unit = day.Unit, Comment = day.Comment,
            };
            foreach (var shift in day.Shifts)
            {
                clone.Shifts.Add(new ProductionDayPlanShift { DayPlanId = clone.Id, ShiftNo = shift.ShiftNo, Quantity = shift.Quantity });
            }

            copy.Days.Add(clone);
        }

        db.ProductionWeekPlans.Add(copy);
        Log(ctx, copy.Id, "revision", $"Корректировка версии {plan.VersionNo} — новая версия {copy.VersionNo}", reason, null, null, ProductionPlanStatus.Draft);
        Log(ctx, plan.Id, "revision_started", $"Начата корректировка: версия {copy.VersionNo}", reason);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("Корректировку этого плана уже начали в другом окне — обновите страницу.");
        }

        return copy.Id;
    }

    /// <summary>
    /// Отменить: черновик (корректировку — действующая версия остаётся) или утверждённый план — с причиной, без действующих заданий на выпуск
    /// по его дням и без начатой корректировки. Ничего не удаляется; ожидающие предложения мастеров по отменённому плану отклоняются.
    /// </summary>
    public async Task<PlanView> CancelAsync(ProcurementContext ctx, Guid id, PlanReasonInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "План отменяет");
        var plan = await db.ProductionWeekPlans.Include(p => p.Days).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new FieldNotFoundException("План не найден.");
        CheckVersion(plan, input.Version);
        var reason = Clean(input.Reason, 1000);
        if (plan.Status == ProductionPlanStatus.Approved)
        {
            if (reason is null)
            {
                throw new FieldValidationException("Утверждённый план отменяют только с причиной.");
            }

            if (await db.ProductionWeekPlans.AnyAsync(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart && p.Status == ProductionPlanStatus.Draft, ct))
            {
                throw new FieldConflictException("Сначала отмените или утвердите начатую корректировку.");
            }

            var dayIds = plan.Days.Select(d => d.Id).ToList();
            var busy = await db.ProductionOrders.AsNoTracking()
                .Where(o => o.DayPlanId != null && dayIds.Contains(o.DayPlanId.Value) && o.Status != ProductionOrderStatus.Cancelled).Select(o => o.Number).ToListAsync(ct);
            if (busy.Count > 0)
            {
                throw new FieldConflictException($"По плану есть задания на выпуск ({string.Join(", ", busy)}) — отмените их или скорректируйте план.");
            }

            var pending = await db.ProductionPlanProposals
                .Where(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart && p.Status == ProductionPlanProposalStatus.Pending).ToListAsync(ct);
            foreach (var proposal in pending)
            {
                proposal.Status = ProductionPlanProposalStatus.Rejected;
                proposal.DecidedAt = DateTimeOffset.UtcNow;
                proposal.DeciderId = ctx.UserId;
                proposal.DecisionComment = "План отменён";
            }
        }
        else if (plan.Status != ProductionPlanStatus.Draft)
        {
            throw new FieldConflictException("План уже заменён или отменён.");
        }

        var from = plan.Status;
        plan.Status = ProductionPlanStatus.Cancelled;
        plan.CancelReason = reason;
        plan.ClosedAt = DateTimeOffset.UtcNow;
        plan.ClosedById = ctx.UserId;
        plan.UpdatedAt = plan.ClosedAt;
        Log(ctx, plan.Id, "cancelled", from == ProductionPlanStatus.Draft && plan.RevisesId is not null
            ? $"Корректировка (версия {plan.VersionNo}) отменена — действует прежняя версия"
            : $"Отменён план (версия {plan.VersionNo})", reason, null, from, ProductionPlanStatus.Cancelled);
        await SaveAsync(ct);
        return await ChangedAsync(ctx, plan.Id, ct);
    }

    // ---------- Общее ----------

    /// <summary>
    /// Версия плана со строками (и ответственными), цехом, авторами и днями со сменами. Строки и дни — отдельными запросами: одним запросом
    /// строки × дни × смены дали бы декартово произведение.
    /// </summary>
    private async Task<ProductionWeekPlan?> PlanAsync(Guid id, bool track, CancellationToken ct)
    {
        var plans = track ? db.ProductionWeekPlans : db.ProductionWeekPlans.AsNoTracking();
        var plan = await plans.Include(p => p.Department).Include(p => p.CreatedBy).Include(p => p.ApprovedBy).Include(p => p.Lines).ThenInclude(l => l.Responsible)
            .FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null)
        {
            return null;
        }

        var days = await (track ? db.ProductionDayPlans : db.ProductionDayPlans.AsNoTracking()).Include(d => d.Shifts).Where(d => d.PlanId == id).ToListAsync(ct);
        if (!track)
        {
            plan.Days = days;
        }

        return plan;
    }

    /// <summary>Чем отличается новая версия от прежней: строки добавлены, убраны, изменено количество.</summary>
    private static string Diff(ProductionWeekPlan before, ProductionWeekPlan after)
    {
        var parts = new List<string>();
        foreach (var line in after.Lines.OrderBy(l => l.LineNo))
        {
            var old = before.Lines.FirstOrDefault(l => l.Key == line.Key);
            if (old is null)
            {
                parts.Add($"добавлено «{line.ProductName}» {Qty(line.Quantity)} {line.Unit}");
            }
            else if (old.Quantity != line.Quantity)
            {
                parts.Add($"«{line.ProductName}» {Qty(old.Quantity)} → {Qty(line.Quantity)} {line.Unit}");
            }
        }

        parts.AddRange(before.Lines.Where(l => after.Lines.All(x => x.Key != l.Key)).Select(l => $"убрано «{l.ProductName}»"));
        return parts.Count == 0 ? "" : $"; изменения: {string.Join("; ", parts)}";
    }

    /// <summary>Задания на выпуск по дням плана (действующие, не отменённые) и факт: закрыто — выход, иначе — годный выход утверждённых смен.</summary>
    private async Task<Dictionary<Guid, PlanOrderRef>> OrdersByDayAsync(IReadOnlyCollection<Guid> dayIds, CancellationToken ct)
    {
        if (dayIds.Count == 0)
        {
            return [];
        }

        var rows = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.DayPlanId != null && dayIds.Contains(o.DayPlanId.Value) && o.Status != ProductionOrderStatus.Cancelled)
            .Select(o => new { o.Id, o.Number, o.Status, o.PlannedQty, o.OutputQty, Day = o.DayPlanId!.Value }).ToListAsync(ct);
        var open = rows.Where(r => r.Status != ProductionOrderStatus.Completed).Select(r => r.Id).ToList();
        var good = await db.ProductionShifts.AsNoTracking().Where(s => open.Contains(s.OrderId) && s.Status == ProductionShiftStatus.Approved && s.GoodOutput != null)
            .GroupBy(s => s.OrderId).Select(g => new { g.Key, Good = g.Sum(s => s.GoodOutput!.Value) }).ToDictionaryAsync(x => x.Key, x => x.Good, ct);
        return rows.GroupBy(r => r.Day).ToDictionary(g => g.Key, g =>
        {
            var r = g.First();
            return new PlanOrderRef(r.Id, r.Number, r.Status, r.PlannedQty,
                r.Status == ProductionOrderStatus.Completed ? r.OutputQty : good.TryGetValue(r.Id, out var v) ? v : null);
        });
    }

    /// <summary>
    /// Кого можно назначить мастером или закрепить за цехом: люди с доступом к производству, технологи, контролёры качества, мастера с правом
    /// ввода испарения и все с ролями «Мастер смены» и «Работник производства».
    /// </summary>
    private async Task<IReadOnlyList<PlanPerson>> WorkshopPeopleAsync(CancellationToken ct)
    {
        var ids = new HashSet<Guid>();
        foreach (var permission in new[]
                 {
                     Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionOperate, Permissions.ProductionPlan, Permissions.ProductionRecipes,
                     Permissions.ProductionEvaporation, Permissions.QualityCheck,
                 })
        {
            ids.UnionWith(await db.ActiveUsersWithAsync(permission, ct, withoutAdmin: true));
        }

        string[] roles = [SystemRoles.ShiftMasterRole, SystemRoles.ProductionWorkerRole];
        return await db.Users.AsNoTracking().Where(u => u.IsActive && (ids.Contains(u.Id) || u.Roles.Any(r => roles.Contains(r.Role.Name))))
            .OrderBy(u => u.FullName).Select(u => new PlanPerson(u.Id, u.FullName)).ToListAsync(ct);
    }

    private async Task<IReadOnlyList<PlanPerson>> PeopleAsync(CancellationToken ct, Guid? departmentId = null)
    {
        var ids = new HashSet<Guid>();
        foreach (var permission in new[] { Permissions.ProductionRead, Permissions.ProductionManage, Permissions.ProductionOperate, Permissions.ProductionPlan })
        {
            ids.UnionWith(await db.ActiveUsersWithAsync(permission, ct, withoutAdmin: true));
        }

        if (departmentId is { } department)
        {
            ids.UnionWith(await MastersAsync(department, ct));
        }

        return await db.Users.AsNoTracking().Where(u => u.IsActive && (ids.Contains(u.Id) || (departmentId != null && u.DepartmentId == departmentId)))
            .OrderBy(u => u.FullName).Select(u => new PlanPerson(u.Id, u.FullName)).ToListAsync(ct);
    }

    /// <summary>Мастера цеха: назначенные в справочнике и руководители отдела-цеха (действующие).</summary>
    private Task<List<Guid>> MastersAsync(Guid departmentId, CancellationToken ct) => WorkshopMastersAsync(db, departmentId, ct);

    /// <summary>Мастера цеха для уведомлений (общие для плана, смен и напоминаний): назначенные в справочнике и руководители отдела-цеха.</summary>
    internal static async Task<List<Guid>> WorkshopMastersAsync(IAppDbContext db, Guid departmentId, CancellationToken ct)
    {
        var members = await db.ProductionWorkshopMembers.AsNoTracking()
            .Where(m => m.Workshop!.DepartmentId == departmentId && m.Role == ProductionWorkshopRoles.Master && m.User!.IsActive).Select(m => m.UserId).ToListAsync(ct);
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.DepartmentId == departmentId && h.User!.IsActive).Select(h => h.UserId).ToListAsync(ct);
        return members.Concat(heads).Distinct().ToList();
    }

    /// <summary>Начальники производства для уведомлений: с правом «План производства» (без администратора) и руководители отдела «Производство».</summary>
    internal static async Task<List<Guid>> PlannersAsync(IAppDbContext db, CancellationToken ct)
    {
        var withRight = await db.ActiveUsersWithAsync(Permissions.ProductionPlan, ct, withoutAdmin: true);
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.Department!.Code == ProductionOrderService.ProductionDepartment && h.User!.IsActive)
            .Select(h => h.UserId).ToListAsync(ct);
        return withRight.Concat(heads).Distinct().ToList();
    }

    private static string Link(ProductionWeekPlan plan) => $"/production/plan?week={plan.WeekStart:yyyy-MM-dd}&workshop={plan.DepartmentId}";

    private void CheckVersion(ProductionWeekPlan plan, uint? version)
    {
        if (version is { } v && v != plan.Version)
        {
            throw new FieldConflictException("План уже изменили в другом окне — обновите страницу.");
        }
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("План уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("Такие данные плана уже сохранили в другом окне — обновите страницу.");
        }
    }

    private static bool IsUnique(DbUpdateException e) => e.InnerException is DbException { SqlState: "23505" };

    private void Log(ProcurementContext ctx, Guid planId, string action, string text, string? comment = null, object? changes = null, ProductionPlanStatus? from = null,
        ProductionPlanStatus? to = null) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionPlanRules.PlanDoc, DocId = planId, ActorId = ctx.UserId, Action = action, FromStatus = from?.ToString(), ToStatus = to?.ToString(),
            Text = Cut(text), Comment = comment, Changes = changes is null ? null : JsonSerializer.Serialize(changes, ProductionOrderService.SnapshotJson),
        });

    private static string Cut(string text) => text.Length <= 1000 ? text : text[..999] + "…";

    internal static string Qty(decimal value) => ProcurementRules.Quantity(value);

    private static string DaysLabel(int mask) =>
        string.Join(", ", ProductionPlanRules.Days(mask).Select(d => d switch { 1 => "пн", 2 => "вт", 3 => "ср", 4 => "чт", 5 => "пт", 6 => "сб", _ => "вс" }));

    private static string? Clean(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : throw new FieldValidationException($"Текст — до {max} знаков.");
    }
}
