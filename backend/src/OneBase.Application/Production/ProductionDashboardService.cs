using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Domain.Production;

namespace OneBase.Application.Production;

/// <summary>План и факт в одной единице выпуска (кг, шт…); процент — факт ÷ план.</summary>
public sealed record DashUnit(string Unit, decimal Plan, decimal Fact, decimal? Percent);

/// <summary>
/// Показатели за период (неделя, день, цех): план и факт по единицам, брак (кг и % от годного с браком), отходы и превышения, испарение
/// на выпечке, простои, смены (из них ждут утверждения), явка состава.
/// </summary>
public sealed record DashTotals(IReadOnlyList<DashUnit> Units, decimal DefectKg, decimal? DefectPercent, decimal WasteKg, int WasteExceeded, decimal EvaporationKg,
    decimal? EvaporationPercent, int EvaporationOut, int DowntimeMinutes, int Shifts, int Pending, int Crew, int Present, int Late, int Absent);

public sealed record DashDay(DateOnly Date, DashTotals Totals);

public sealed record DashWorkshop(Guid DepartmentId, string Name, DashTotals Week, DashTotals Previous);

public sealed record DashShift(Guid Id, string Number, DateOnly Date, int ShiftNo, Guid DepartmentId, string Workshop, string Product, string Unit, string? MasterName,
    ProductionShiftStatus Status, decimal? Plan, decimal? Fact, decimal? Percent, decimal DefectKg, decimal? WasteKg, bool WasteExceeded, decimal? EvaporationPercent,
    bool EvaporationOut, int DowntimeMinutes, int Crew, int Present);

public sealed record DashRaw(Guid ItemId, string Name, string Unit, decimal Used, decimal Previous);

public sealed record DashShortage(Guid ItemId, string Name, string Unit, decimal Shortage, decimal Uncovered, DateOnly? NeededBy, bool Late, string Workshops,
    ProductionNeedStatus Status);

public sealed record DashDowntime(ProductionDowntimeReason Reason, string Label, int Minutes, int Count);

public sealed record DashWorker(string Name, string? Position, string Workshop, int Shifts, int Late, int Absent, decimal? PlanPercent, decimal? OutputPerShift, string? Unit);

public sealed record DashWorkshopRef(Guid DepartmentId, string Name);

/// <summary>
/// Показатели производства за неделю. Scope: all — все цеха (начальник производства, руководство и все с доступом к «Производству»),
/// workshops — цеха, где пользователь мастер, shifts — только смены, где он мастер смены (план — из планов этих смен).
/// </summary>
public sealed record ProductionWeekDashboard(DateOnly WeekStart, IReadOnlyList<DateOnly> Days, DateOnly Today, string Scope, Guid? DepartmentId,
    IReadOnlyList<DashWorkshopRef> Workshops, DashTotals Week, DashTotals Previous, IReadOnlyList<DashDay> ByDay, IReadOnlyList<DashWorkshop> ByWorkshop,
    IReadOnlyList<DashShift> Shifts, IReadOnlyList<DashRaw> Raw, IReadOnlyList<DashShortage> Shortages, IReadOnlyList<DashDowntime> Downtime,
    IReadOnlyList<DashWorker> Workers);

/// <summary>Факт закрытой или утверждённой смены для показателей (чистые данные — правила проверяются тестами).</summary>
public sealed record DashFact(Guid ShiftId, Guid DepartmentId, DateOnly Date, string Unit, decimal? PlanQty, decimal? Fact, decimal DefectKg, decimal? WasteKg,
    bool WasteExceeded, decimal EvaporationInputKg, decimal EvaporationKg, bool EvaporationOut, int DowntimeMinutes, bool Pending, int Crew, int Present, int Late,
    int Absent, decimal? PieceKg = null);

/// <summary>План дня цеха в единице продукта (из утверждённого недельного плана).</summary>
public sealed record DashPlan(Guid DepartmentId, DateOnly Date, string Unit, decimal Quantity);

/// <summary>Человек в составе смены: ключ — сотрудник HR, иначе пользователь, иначе имя.</summary>
public sealed record DashCrew(Guid ShiftId, string Key, string Name, string? Position, ProductionCrewAttendance Attendance);

/// <summary>Правила показателей: проценты, итоги периода, эффективность работников. Чистые функции.</summary>
public static class ProductionDashboardRules
{
    public static decimal? Percent(decimal plan, decimal fact) => plan > 0 ? decimal.Round(fact / plan * 100, 1) : null;

    /// <summary>Годный выход в кг: масса — через кг, штуки — через массу штуки техкарты; иначе — не сравнить.</summary>
    public static decimal? GoodKg(DashFact f) =>
        f.Fact is not { } q ? null : ProductionWasteRules.Kg(q, f.Unit) ?? (f.Unit.Trim().ToLowerInvariant() == "шт" && f.PieceKg is > 0 ? q * f.PieceKg.Value : null);

    /// <summary>
    /// Итоги периода: план и факт по единицам (сначала с большим планом), брак — кг и процент от «годное + брак» по сменам, где годное переводится
    /// в кг; отходы и превышения; испарение — потеря ÷ масса до выпечки; простои; смены и сколько ждут утверждения; явка.
    /// </summary>
    public static DashTotals Totals(IReadOnlyCollection<DashFact> facts, IReadOnlyCollection<DashPlan> plans)
    {
        var units = plans.Select(p => p.Unit).Concat(facts.Where(f => f.Fact is not null).Select(f => f.Unit)).Distinct()
            .Select(u =>
            {
                var plan = plans.Where(p => p.Unit == u).Sum(p => p.Quantity);
                var fact = facts.Where(f => f.Unit == u).Sum(f => f.Fact ?? 0);
                return new DashUnit(u, plan, fact, Percent(plan, fact));
            })
            .OrderByDescending(u => u.Plan).ThenByDescending(u => u.Fact).ThenBy(u => u.Unit, StringComparer.Ordinal).ToList();
        var weighed = facts.Select(f => (f, kg: GoodKg(f))).Where(x => x.kg is not null).ToList();
        var defectBase = weighed.Sum(x => x.kg!.Value + x.f.DefectKg);
        var input = facts.Sum(f => f.EvaporationInputKg);
        var evaporation = facts.Sum(f => f.EvaporationKg);
        return new DashTotals(units, facts.Sum(f => f.DefectKg), defectBase > 0 ? decimal.Round(weighed.Sum(x => x.f.DefectKg) / defectBase * 100, 2) : null,
            facts.Sum(f => f.WasteKg ?? 0), facts.Count(f => f.WasteExceeded), evaporation, input > 0 ? decimal.Round(evaporation / input * 100, 2) : null,
            facts.Count(f => f.EvaporationOut), facts.Sum(f => f.DowntimeMinutes), facts.Count, facts.Count(f => f.Pending), facts.Sum(f => f.Crew),
            facts.Sum(f => f.Present), facts.Sum(f => f.Late), facts.Sum(f => f.Absent));
    }

    /// <summary>
    /// Эффективность работников по сменам периода: отработано смен (на месте или опоздал), опоздания, пропуски, средний % плана своих смен,
    /// выработка за смену — годный выход смены ÷ число работавших, в основной единице человека (единица большинства его смен).
    /// </summary>
    public static IReadOnlyList<DashWorker> Workers(IReadOnlyCollection<DashCrew> crew, IReadOnlyDictionary<Guid, DashFact> facts,
        IReadOnlyDictionary<Guid, string> workshops, int take = 100)
    {
        return crew.Where(c => facts.ContainsKey(c.ShiftId)).GroupBy(c => c.Key).Select(g =>
            {
                var worked = g.Where(c => ProductionShiftCrewRules.Working(c.Attendance)).Select(c => facts[c.ShiftId]).ToList();
                var percents = worked.Where(f => f.PlanQty is > 0 && f.Fact is not null).Select(f => f.Fact!.Value / f.PlanQty!.Value * 100).ToList();
                var unit = worked.Where(f => f.Fact is not null).GroupBy(f => f.Unit).OrderByDescending(u => u.Count()).ThenBy(u => u.Key, StringComparer.Ordinal)
                    .Select(u => u.Key).FirstOrDefault();
                var shares = worked.Where(f => f.Unit == unit && f.Fact is not null && f.Present + f.Late > 0).Select(f => f.Fact!.Value / (f.Present + f.Late)).ToList();
                var shop = g.Select(c => facts[c.ShiftId].DepartmentId).GroupBy(d => d).OrderByDescending(d => d.Count()).First().Key;
                var last = g.Last();
                return new DashWorker(last.Name, last.Position, workshops.GetValueOrDefault(shop) ?? "", worked.Count, g.Count(c => c.Attendance == ProductionCrewAttendance.Late),
                    g.Count(c => c.Attendance == ProductionCrewAttendance.Absent), percents.Count > 0 ? decimal.Round(percents.Average(), 1) : null,
                    shares.Count > 0 ? decimal.Round(shares.Average(), 2) : null, shares.Count > 0 ? unit : null);
            })
            .OrderByDescending(w => w.Shifts).ThenByDescending(w => w.OutputPerShift ?? -1).ThenBy(w => w.Name, StringComparer.CurrentCulture)
            .Take(take).ToList();
    }
}

/// <summary>
/// Показатели производства (этап 9): неделя к неделе, день к дню, цех к цеху, план к факту; смены, брак, отходы, испарение, расход и недостаток
/// сырья, простои, эффективность работников. Видимость — как у «Смен» (ProductionShiftService.ScopeAsync): начальник производства, руководство
/// и все с доступом к «Производству» видят всё, мастер цеха — свои цеха, мастер смены — свои смены. Факт — закрытые и утверждённые смены
/// (сколько ждут утверждения — отдельно), план — утверждённые недельные планы цехов по дням.
/// </summary>
public sealed class ProductionDashboardService(IAppDbContext db, TimeProvider clock)
{
    public const string Denied = "Показатели производства видят начальник производства, руководство, мастера цехов и мастера смен.";

    public async Task<ProductionWeekDashboard> DashboardAsync(ProcurementContext ctx, DateOnly? week, Guid? departmentId, CancellationToken ct)
    {
        var access = await ProductionPlanService.ResolveAccessAsync(db, ctx, ct);
        IQueryable<ProductionShift> visible;
        try
        {
            visible = await ProductionShiftService.ScopeAsync(db, ctx, access, ct);
        }
        catch (FieldForbiddenException)
        {
            throw new FieldForbiddenException(Denied);
        }

        var all = access.SeesAll;
        var own = access.Own;
        var scope = all ? "all" : own.Count > 0 ? "workshops" : "shifts";
        var today = ProcurementBatchRules.Today(clock);
        var start = ProductionPlanRules.WeekStart(week ?? today);
        var prev = start.AddDays(-7);
        var end = start.AddDays(6);

        var shiftRows = await visible
            .Where(s => (s.Status == ProductionShiftStatus.Closed || s.Status == ProductionShiftStatus.Approved) && s.ShiftDate >= prev && s.ShiftDate <= end)
            .Select(s => new
            {
                s.Id, s.Number, s.ShiftDate, s.ShiftNo, s.Status, s.GoodOutput, s.WasteKg, s.Report, s.Order!.DepartmentId, Workshop = s.Order.Department!.Name,
                Product = s.Order.Recipe!.Name, Unit = s.Order.Recipe.OutputUnit, s.Order.Recipe.PieceKg, Master = s.Supervisor != null ? s.Supervisor.FullName : null,
            })
            .ToListAsync(ct);

        // Цеха для выбора: все действующие (и с планом) — тем, кто видит всё; свои — мастеру и сотруднику цеха; цеха своих смен — мастеру смены.
        var shopRows = await db.ProductionWorkshops.AsNoTracking().Where(w => w.IsActive).Select(w => new { w.DepartmentId, w.Department!.Name }).ToListAsync(ct);
        var shops = shopRows.Select(w => new DashWorkshopRef(w.DepartmentId, w.Name))
            .Concat(shiftRows.Select(s => new DashWorkshopRef(s.DepartmentId, s.Workshop)))
            .DistinctBy(w => w.DepartmentId)
            .Where(w => all || own.Contains(w.DepartmentId) || shiftRows.Any(s => s.DepartmentId == w.DepartmentId))
            .OrderBy(w => w.Name, StringComparer.CurrentCulture).ToList();
        if (departmentId is { } only && shops.All(w => w.DepartmentId != only))
        {
            throw new FieldForbiddenException("Этот цех вам не виден — выберите свой цех.");
        }

        bool InShop(Guid dep) => departmentId is null || dep == departmentId;
        shiftRows = shiftRows.Where(s => InShop(s.DepartmentId)).ToList();
        var ids = shiftRows.Select(s => s.Id).ToList();

        var defects = await db.ProductionShiftDefects.AsNoTracking().Where(d => ids.Contains(d.ShiftId)).GroupBy(d => d.ShiftId)
            .Select(g => new { g.Key, Kg = g.Sum(d => d.QuantityKg) }).ToDictionaryAsync(x => x.Key, x => x.Kg, ct);
        var downtimes = await db.ProductionShiftDowntimes.AsNoTracking().Where(d => ids.Contains(d.ShiftId))
            .Select(d => new { d.ShiftId, d.Minutes, d.Reason }).ToListAsync(ct);
        var evaporations = await db.ProductionEvaporations.AsNoTracking().Where(e => ids.Contains(e.ShiftId))
            .Select(e => new { e.ShiftId, e.InputKg, e.ActualKg, e.OutOfRange }).ToListAsync(ct);
        var exceeded = (await db.ProductionShiftWastes.AsNoTracking().Where(w => ids.Contains(w.ShiftId) && w.Exceeded).Select(w => w.ShiftId).Distinct()
            .ToListAsync(ct)).ToHashSet();
        var crew = await db.ProductionShiftCrew.AsNoTracking().Where(c => ids.Contains(c.ShiftId))
            .Select(c => new { c.ShiftId, c.EmployeeId, c.UserId, c.Name, c.Position, c.Attendance }).ToListAsync(ct);
        var materials = await db.ProductionShiftMaterials.AsNoTracking().Where(m => ids.Contains(m.ShiftId) && m.Kind == ProductionShiftMaterialKind.Weighed)
            .Select(m => new { m.ShiftId, m.ItemId, m.Quantity, m.Item!.Name, m.Item.UnitCode }).ToListAsync(ct);

        var facts = shiftRows.Select(s =>
        {
            var people = crew.Where(c => c.ShiftId == s.Id).ToList();
            var ev = evaporations.Where(e => e.ShiftId == s.Id).ToList();
            return new DashFact(s.Id, s.DepartmentId, s.ShiftDate, s.Unit, ProductionShiftCrewRules.Deserialize(s.Report)?.PlanQty, s.GoodOutput,
                defects.GetValueOrDefault(s.Id), s.WasteKg, exceeded.Contains(s.Id), ev.Sum(e => e.InputKg), ev.Sum(e => e.ActualKg), ev.Any(e => e.OutOfRange),
                downtimes.Where(d => d.ShiftId == s.Id).Sum(d => d.Minutes), s.Status == ProductionShiftStatus.Closed, people.Count,
                people.Count(c => c.Attendance == ProductionCrewAttendance.Present), people.Count(c => c.Attendance == ProductionCrewAttendance.Late),
                people.Count(c => c.Attendance == ProductionCrewAttendance.Absent), s.PieceKg);
        }).ToDictionary(f => f.ShiftId);

        // План: утверждённые недельные планы видимых цехов по дням; мастеру смены — планы его смен.
        var planShops = all ? shops.Select(w => w.DepartmentId).ToList() : own.ToList();
        var dayRows = await db.ProductionDayPlans.AsNoTracking()
            .Where(d => d.Plan!.Status == ProductionPlanStatus.Approved && planShops.Contains(d.Plan.DepartmentId) && d.Date >= prev && d.Date <= end)
            .Select(d => new { d.Plan!.DepartmentId, d.Date, Unit = d.Line != null ? d.Line.Unit : d.Unit, d.Quantity }).ToListAsync(ct);
        var plans = dayRows.Where(d => InShop(d.DepartmentId) && d.Unit != null).Select(d => new DashPlan(d.DepartmentId, d.Date, d.Unit!, d.Quantity)).ToList();
        var planned = plans.Select(p => p.DepartmentId).ToHashSet();
        plans.AddRange(facts.Values.Where(f => !planned.Contains(f.DepartmentId) && f.PlanQty is > 0).Select(f => new DashPlan(f.DepartmentId, f.Date, f.Unit, f.PlanQty!.Value)));

        List<DashFact> FactsIn(DateOnly from, DateOnly to, Guid? dep = null) =>
            facts.Values.Where(f => f.Date >= from && f.Date <= to && (dep is null || f.DepartmentId == dep)).ToList();
        List<DashPlan> PlansIn(DateOnly from, DateOnly to, Guid? dep = null) =>
            plans.Where(p => p.Date >= from && p.Date <= to && (dep is null || p.DepartmentId == dep)).ToList();

        var weekTotals = ProductionDashboardRules.Totals(FactsIn(start, end), PlansIn(start, end));
        var prevTotals = ProductionDashboardRules.Totals(FactsIn(prev, start.AddDays(-1)), PlansIn(prev, start.AddDays(-1)));
        var days = ProductionPlanRules.Week(start);
        var byDay = days.Select(d => new DashDay(d, ProductionDashboardRules.Totals(FactsIn(d, d), PlansIn(d, d)))).ToList();
        var byShop = shops.Where(w => InShop(w.DepartmentId))
            .Select(w => new DashWorkshop(w.DepartmentId, w.Name, ProductionDashboardRules.Totals(FactsIn(start, end, w.DepartmentId), PlansIn(start, end, w.DepartmentId)),
                ProductionDashboardRules.Totals(FactsIn(prev, start.AddDays(-1), w.DepartmentId), PlansIn(prev, start.AddDays(-1), w.DepartmentId))))
            .Where(w => w.Week.Shifts > 0 || w.Week.Units.Count > 0 || w.Previous.Shifts > 0 || w.Previous.Units.Count > 0).ToList();

        var shifts = shiftRows.Where(s => s.ShiftDate >= start).OrderByDescending(s => s.ShiftDate).ThenByDescending(s => s.ShiftNo).ThenBy(s => s.Number)
            .Select(s =>
            {
                var f = facts[s.Id];
                return new DashShift(s.Id, s.Number, s.ShiftDate, s.ShiftNo, s.DepartmentId, s.Workshop, s.Product, s.Unit, s.Master, s.Status, f.PlanQty, f.Fact,
                    f.PlanQty is { } p && f.Fact is { } q ? ProductionDashboardRules.Percent(p, q) : null, f.DefectKg, f.WasteKg, f.WasteExceeded,
                    f.EvaporationInputKg > 0 ? decimal.Round(f.EvaporationKg / f.EvaporationInputKg * 100, 2) : null, f.EvaporationOut, f.DowntimeMinutes, f.Crew,
                    f.Present + f.Late);
            }).ToList();

        var weekIds = shiftRows.Where(s => s.ShiftDate >= start).Select(s => s.Id).ToHashSet();
        var raw = materials.GroupBy(m => m.ItemId).Select(g => new DashRaw(g.Key, g.First().Name, g.First().UnitCode,
                g.Where(m => weekIds.Contains(m.ShiftId)).Sum(m => m.Quantity), g.Where(m => !weekIds.Contains(m.ShiftId)).Sum(m => m.Quantity)))
            .Where(r => r.Used > 0 || r.Previous > 0)
            .OrderByDescending(r => r.Used).ThenByDescending(r => r.Previous).ThenBy(r => r.Name, StringComparer.CurrentCulture).Take(20).ToList();

        var downtime = downtimes.Where(d => weekIds.Contains(d.ShiftId)).GroupBy(d => d.Reason)
            .Select(g => new DashDowntime(g.Key, ProductionShiftCrewRules.Label(g.Key), g.Sum(d => d.Minutes), g.Count()))
            .OrderByDescending(d => d.Minutes).ToList();

        // Недостаток сырья: потребности недели (этап 4) с нехваткой; мастеру — только позиции, нужные его цехам.
        var names = shops.Where(w => InShop(w.DepartmentId)).Select(w => w.Name).ToList();
        var needs = await db.ProductionMaterialNeeds.AsNoTracking().Where(n => n.WeekStart == start && n.IsActive && n.ShortageQty > 0)
            .Select(n => new { n.ItemId, n.Item!.Name, n.Unit, n.ShortageQty, n.UncoveredQty, n.NeededBy, n.Late, n.Workshops, n.Status }).ToListAsync(ct);
        var shortages = needs
            .Where(n => (all && departmentId is null) || names.Any(name => n.Workshops.Split(", ").Contains(name)))
            .OrderByDescending(n => n.UncoveredQty > 0).ThenBy(n => n.NeededBy ?? DateOnly.MaxValue).ThenBy(n => n.Name, StringComparer.CurrentCulture)
            .Select(n => new DashShortage(n.ItemId, n.Name, n.Unit, n.ShortageQty, n.UncoveredQty, n.NeededBy, n.Late, n.Workshops, n.Status)).Take(30).ToList();

        var weekFacts = facts.Values.Where(f => weekIds.Contains(f.ShiftId)).ToDictionary(f => f.ShiftId);
        var workers = ProductionDashboardRules.Workers(
            crew.Where(c => weekIds.Contains(c.ShiftId))
                .Select(c => new DashCrew(c.ShiftId, c.EmployeeId?.ToString() ?? c.UserId?.ToString() ?? c.Name.Trim().ToLowerInvariant(), c.Name, c.Position, c.Attendance))
                .ToList(),
            weekFacts, shops.ToDictionary(w => w.DepartmentId, w => w.Name));

        return new ProductionWeekDashboard(start, days, today, scope, departmentId, shops, weekTotals, prevTotals, byDay, byShop, shifts, raw, shortages, downtime, workers);
    }
}
