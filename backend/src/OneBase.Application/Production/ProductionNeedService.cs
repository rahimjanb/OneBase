using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

public sealed record NeedDay(DateOnly Date, decimal Quantity);

/// <summary>Заявка на закупку с этой позицией, ещё не заказанная у поставщика: номер, статус, сколько к закупке.</summary>
public sealed record NeedRequestRef(Guid Id, string Number, ProcurementRequestStatus Status, decimal Quantity);

/// <summary>Ожидаемая поставка позиции (тендер или «Куплено»): осталось привезти и на приёмке — в единице склада, срок, отгружена, просрочена.</summary>
public sealed record NeedDeliveryRef(string Kind, Guid Id, string Number, string Supplier, DateOnly? Date, decimal Quantity, decimal OnSite, bool Shipped, bool Overdue);

public sealed record NeedRow(
    Guid Id,
    Guid ItemId,
    string Sku,
    string Name,
    string Unit,
    bool IsActive,
    decimal Planned,
    decimal Issued,
    decimal Remaining,
    decimal Available,
    decimal Reserved,
    decimal OnSite,
    decimal InTransit,
    decimal Ordered,
    decimal InRequests,
    decimal Shortage,
    decimal Uncovered,
    decimal ToRequest,
    IReadOnlyList<NeedDay> Days,
    string Workshops,
    DateOnly? NeededBy,
    DateOnly? ExpectedDate,
    bool Late,
    ProductionNeedStatus Status,
    ProductionNeedPriority Priority,
    DateTimeOffset StatusChangedAt,
    IReadOnlyList<NeedRequestRef> Requests,
    IReadOnlyList<NeedDeliveryRef> Deliveries);

public sealed record NeedTotals(int Items, int PurchaseRequired, int Ordered, int InTransit, int Arrived, int Ready, int Urgent, int ToRequest);

public sealed record NeedPlanRef(Guid Id, string Number, string Workshop, int VersionNo);

/// <summary>Что можно: создать заявку на закупку сырья (снабжение), отметить поставку «в пути» (снабжение), пересчитать.</summary>
public sealed record NeedsAbilities(bool Request, bool Ship, bool Recalculate);

public sealed record NeedsView(DateOnly WeekStart, IReadOnlyList<DateOnly> Days, DateOnly Today, DateTimeOffset? CalculatedAt, IReadOnlyList<NeedRow> Items,
    NeedTotals Totals, IReadOnlyList<string> Problems, IReadOnlyList<NeedPlanRef> Plans, NeedsAbilities Can);

/// <summary>Заявка из реестра: неделя, какие строки (пусто — все, где есть что заявить), ключ повтора формы.</summary>
public sealed record NeedRequestInput(DateOnly? WeekStart, IReadOnlyList<Guid>? NeedIds, Guid? ClientKey);

public sealed record NeedRequestResult(Guid RequestId, string Number, int Items);

public sealed record NeedShipInput(bool Shipped);

public sealed record NeedEventView(Guid Id, string Action, string Text, string ActorName, DateTimeOffset CreatedAt);

/// <summary>Статус сырья позиции для экрана плана: статус, к какому дню, приоритет, не покрыто.</summary>
public sealed record NeedBrief(ProductionNeedStatus Status, DateOnly? NeededBy, ProductionNeedPriority Priority, decimal Uncovered);

/// <summary>
/// Потребность в сырье под план производства — один механизм пересчёта. Источник — утверждённые недельные планы всех цехов недели: по каждой
/// позиции сырья — сколько нужно по нормам техкарт, сколько выдано по заданиям, сколько осталось обеспечить и по дням; покрытие — годный
/// остаток (как при выдаче: действующие склады, одобренные партии в сроке, за вычетом резерва), на приёмке (поставка привезена, партия ждёт
/// качества), в пути и заказано (тендеры с договором и покупки «Куплено», которые ещё не привезли), в заявках на закупку. Пересчёт — после
/// утверждения, корректировки, отмены плана и изменения дней, при открытии реестра и по кнопке. Снабжению — уведомление, когда непокрытое
/// выросло; начальнику производства и мастерам — когда сырьё стало готово к производству. Заявка на закупку создаётся из реестра только на
/// непокрытое сверх уже заявленного — второй заявки на то же количество не будет.
/// </summary>
public sealed class ProductionNeedService(IAppDbContext db, ProcurementArrivalService arrivals, ProcurementRequestService requests, UserNotifier notifier,
    TimeProvider clock, ILogger<ProductionNeedService> log)
{
    public const string NeedDoc = "material-need";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateOnly Today => ProcurementBatchRules.Today(clock);

    private static long WeekKey(DateOnly week) => 0x4E45_4544_0000_0000L ^ week.DayNumber;

    /// <summary>Реестр видят снабжение, кладовщик, директор и начальник производства.</summary>
    public static bool Sees(ProcurementContext ctx, bool planner) => planner || ctx.ReadsAll || ctx.Warehouse || ctx.IsDirector;

    private async Task RequireSeesAsync(ProcurementContext ctx, CancellationToken ct)
    {
        if (!Sees(ctx, (await ProductionPlanService.ResolveAccessAsync(db, ctx, ct)).Planner))
        {
            throw new FieldForbiddenException("Потребность в сырье видят снабжение, кладовщик, директор и начальник производства.");
        }
    }

    /// <summary>Системный доступ к ожидаемым поставкам (тот же расчёт «ждут поставки», что в «Снабжении»).</summary>
    private static readonly ProcurementContext System = new(Guid.Empty, new HashSet<string> { Permissions.ProcurementRead }, null, new HashSet<Guid>());

    // ---------- Пересчёт ----------

    /// <summary>Пересчёт после изменения плана: ошибка пересчёта не отменяет уже сохранённое изменение плана — реестр пересчитается при открытии.</summary>
    public async Task RecalculateSafeAsync(DateOnly week, Guid? actorId, CancellationToken ct)
    {
        try
        {
            db.ChangeTracker.Clear();
            await RecalculateAsync(week, actorId, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            log.LogWarning(e, "Потребность в сырье на неделю {Week} не пересчитана", week);
        }
    }

    /// <summary>Пересчитывает реестр недели под блокировкой недели; возвращает проблемы расчёта техкарт.</summary>
    public async Task<IReadOnlyList<string>> RecalculateAsync(DateOnly week, Guid? actorId, CancellationToken ct) =>
        (await RecalculateWithCoverageAsync(week, actorId, ct)).Problems;

    private async Task<Recalc> RecalculateWithCoverageAsync(DateOnly week, Guid? actorId, CancellationToken ct)
    {
        week = ProductionPlanRules.WeekStart(week);
        await using var tx = await db.LockedTransactionAsync([WeekKey(week)], ct);
        var result = await RecalculateLockedAsync(week, actorId, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private sealed record Recalc(IReadOnlyList<string> Problems, Dictionary<Guid, Coverage> Coverage, IReadOnlyList<NeedPlanRef> Plans);

    private sealed record Demand(Dictionary<Guid, decimal> Planned, Dictionary<Guid, decimal> Issued, Dictionary<Guid, Dictionary<DateOnly, decimal>> Days,
        Dictionary<Guid, SortedSet<string>> Workshops, List<string> Problems, List<NeedPlanRef> Plans);

    /// <summary>Потребность недели из утверждённых планов: по плану, выдано, осталось по дням.</summary>
    private async Task<Demand> DemandAsync(DateOnly week, CancellationToken ct)
    {
        var today = Today;
        var plans = await db.ProductionWeekPlans.AsNoTracking().Include(p => p.Lines).Include(p => p.Days).Include(p => p.Department)
            .Where(p => p.WeekStart == week && p.Status == ProductionPlanStatus.Approved).ToListAsync(ct);
        var demand = new Demand([], [], [], [], [], plans.OrderBy(p => p.Department!.Name).Select(p => new NeedPlanRef(p.Id, p.Number, p.Department!.Name, p.VersionNo)).ToList());
        if (plans.Count == 0)
        {
            return demand;
        }

        var recipeIds = plans.SelectMany(p => p.Lines.Select(l => l.RecipeId).Concat(p.Days.Where(d => d.RecipeId != null).Select(d => d.RecipeId!.Value))).Distinct().ToList();
        var recipes = (await ProductionRecipeService.LoadAsync(db, r => recipeIds.Contains(r.Id), false, ct)).ToDictionary(r => r.Id);
        var dayIds = plans.SelectMany(p => p.Days.Select(d => d.Id)).ToList();
        var orders = (await db.ProductionOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => o.DayPlanId != null && dayIds.Contains(o.DayPlanId.Value) && o.Status != ProductionOrderStatus.Cancelled).ToListAsync(ct))
            .GroupBy(o => o.DayPlanId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var cache = new Dictionary<(Guid, decimal), IReadOnlyList<(Guid ItemId, decimal Qty)>?>();

        IReadOnlyList<(Guid ItemId, decimal Qty)>? Calc(Guid recipeId, string code, decimal quantity)
        {
            if (cache.TryGetValue((recipeId, quantity), out var hit))
            {
                return hit;
            }

            IReadOnlyList<(Guid, decimal)>? result = null;
            if (recipes.TryGetValue(recipeId, out var recipe))
            {
                var calc = ProductionCalc.Plan(ProductionRecipeCalc.From(recipe), quantity);
                if (calc.Problems.Count > 0)
                {
                    demand.Problems.Add($"Техкарта {code}: {calc.Problems[0]}");
                }
                else
                {
                    result = ProductionRecipeCalc.OrderLines(recipe, calc).GroupBy(l => l.ItemId).Select(g => (g.Key, g.Sum(l => l.Required))).ToList();
                }
            }

            cache[(recipeId, quantity)] = result;
            return result;
        }

        void Add(Dictionary<Guid, decimal> target, Guid item, decimal qty) => target[item] = target.GetValueOrDefault(item) + qty;

        void AddDay(Guid item, DateOnly date, decimal qty, string workshop)
        {
            if (qty <= 0)
            {
                return;
            }

            var days = demand.Days.TryGetValue(item, out var d) ? d : demand.Days[item] = [];
            days[date] = days.GetValueOrDefault(date) + qty;
            (demand.Workshops.TryGetValue(item, out var w) ? w : demand.Workshops[item] = new SortedSet<string>(StringComparer.CurrentCulture)).Add(workshop);
        }

        var first = today > week ? today : week;
        foreach (var plan in plans)
        {
            var workshop = plan.Department!.Name;
            foreach (var line in plan.Lines)
            {
                foreach (var (item, qty) in Calc(line.RecipeId, line.RecipeCode, line.Quantity) ?? [])
                {
                    Add(demand.Planned, item, qty);
                    (demand.Workshops.TryGetValue(item, out var w) ? w : demand.Workshops[item] = new SortedSet<string>(StringComparer.CurrentCulture)).Add(workshop);
                }

                // Сырьё строки считается один раз (на дни, а не разложенный остаток — тоже) и делится по дням пропорционально объёму: сумма по
                // дням совпадает с расчётом без хвостов округления. Остаток недели, не разложенный по дням, нужен с первого дня с сегодняшнего.
                var lineDays = plan.Days.Where(d => d.LineId == line.Id && d.Quantity > 0).OrderBy(d => d.Date).ToList();
                var rest = Math.Max(0, line.Quantity - lineDays.Sum(d => d.Quantity));
                var basis = lineDays.Sum(d => d.Quantity) + rest;
                if (basis <= 0 || Calc(line.RecipeId, line.RecipeCode, basis) is not { } total)
                {
                    continue;
                }

                var slots = lineDays.Select(d => ((ProductionDayPlan?)d, d.Quantity)).ToList();
                if (rest > 0)
                {
                    slots.Add((null, rest));
                }

                foreach (var (item, itemTotal) in total)
                {
                    var left = itemTotal;
                    for (var i = 0; i < slots.Count; i++)
                    {
                        var (day, qty) = slots[i];
                        var share = i == slots.Count - 1 ? left : Math.Round(itemTotal * qty / basis, 3, MidpointRounding.AwayFromZero);
                        left -= share;
                        if (day is null)
                        {
                            if (week.AddDays(6) >= today)
                            {
                                AddDay(item, first, share, workshop);
                            }
                        }
                        else if (!orders.ContainsKey(day.Id) && day.Date >= today)
                        {
                            AddDay(item, day.Date, share, workshop);
                        }
                    }
                }
            }

            foreach (var day in plan.Days.Where(d => d.Quantity > 0))
            {
                var extra = day.LineId is null && day.RecipeId is not null ? Calc(day.RecipeId.Value, day.RecipeCode ?? "", day.Quantity) : null;
                foreach (var (item, qty) in extra ?? [])
                {
                    Add(demand.Planned, item, qty);
                    (demand.Workshops.TryGetValue(item, out var w) ? w : demand.Workshops[item] = new SortedSet<string>(StringComparer.CurrentCulture)).Add(workshop);
                }

                if (orders.TryGetValue(day.Id, out var dayOrders))
                {
                    // По заданию сырьё выдают со склада: выданное уже ушло с остатка, нужно только невыданное.
                    foreach (var order in dayOrders)
                    {
                        foreach (var l in order.Lines)
                        {
                            Add(demand.Issued, l.ItemId, l.IssuedQty - l.ReturnedQty);
                            if (order.Status != ProductionOrderStatus.Completed)
                            {
                                AddDay(l.ItemId, day.Date > today ? day.Date : today, ProductionRules.LeftToIssue(l.RequiredQty, l.IssuedQty, l.ReturnedQty), workshop);
                            }
                        }
                    }
                }
                else if (day.Date >= today)
                {
                    foreach (var (item, qty) in extra ?? [])
                    {
                        AddDay(item, day.Date, qty, workshop);
                    }
                }
            }
        }

        return demand;
    }

    private async Task<Recalc> RecalculateLockedAsync(DateOnly week, Guid? actorId, CancellationToken ct)
    {
        var today = Today;
        var demand = await DemandAsync(week, ct);
        var rows = await db.ProductionMaterialNeeds.Where(n => n.WeekStart == week).ToListAsync(ct);
        var itemIds = demand.Planned.Keys.Concat(demand.Days.Keys).Concat(demand.Issued.Keys).Distinct().ToList();
        var items = await db.ProcurementItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var coverage = await CoverageAsync(itemIds, rows.Where(r => r.RequestId != null).Select(r => r.RequestId!.Value).ToHashSet(), items, ct);
        var now = DateTimeOffset.UtcNow;
        var grew = new List<ProductionMaterialNeed>();
        var ready = new List<ProductionMaterialNeed>();

        foreach (var itemId in itemIds)
        {
            if (!items.TryGetValue(itemId, out var item))
            {
                continue;
            }

            var days = demand.Days.GetValueOrDefault(itemId)?.Select(d => (d.Key, d.Value)).OrderBy(d => d.Key).ToList() ?? [];
            var cover = coverage.GetValueOrDefault(itemId) ?? Coverage.Empty;
            var result = ProductionNeedMath.Evaluate(new NeedInput(days, cover.Available, cover.OnSite, cover.Incoming, cover.InRequests), today);
            var row = rows.FirstOrDefault(r => r.ItemId == itemId);
            var fresh = row is null;
            if (row is null)
            {
                row = new ProductionMaterialNeed { WeekStart = week, ItemId = itemId, Unit = item.UnitCode, Days = "[]", Workshops = "", Status = result.Status };
                db.ProductionMaterialNeeds.Add(row);
                rows.Add(row);
            }

            var before = (row.Status, row.IsActive);
            row.Unit = item.UnitCode;
            row.IsActive = true;
            row.PlannedQty = Round(demand.Planned.GetValueOrDefault(itemId));
            row.IssuedQty = Round(Math.Max(0, demand.Issued.GetValueOrDefault(itemId)));
            row.RemainingQty = Round(result.Remaining);
            row.AvailableQty = Round(cover.Available);
            row.ReservedQty = Round(cover.Reserved);
            row.OnSiteQty = Round(cover.OnSite);
            row.InTransitQty = Round(result.InTransit);
            row.OrderedQty = Round(result.Ordered);
            row.InRequestsQty = Round(cover.InRequests);
            row.ShortageQty = Round(result.Shortage);
            row.UncoveredQty = Round(result.Uncovered);
            row.Days = JsonSerializer.Serialize(days.Select(d => new NeedDay(d.Key, Round(d.Value))), Json);
            row.Workshops = string.Join(", ", demand.Workshops.GetValueOrDefault(itemId) ?? []);
            row.NeededBy = result.NeededBy;
            row.ExpectedDate = result.ExpectedDate;
            row.Late = result.Late;
            row.Priority = result.Priority;
            row.Status = result.Status;
            row.CalculatedAt = now;

            if (fresh)
            {
                row.StatusChangedAt = now;
                Log(row, actorId, "created", null, row.Status,
                    $"Потребность по плану: {Qty(row.PlannedQty)} {row.Unit}, осталось обеспечить {Qty(row.RemainingQty)} — {ProductionNeedMath.Label(row.Status)}");
            }
            else if (before.Status != row.Status || !before.IsActive)
            {
                row.StatusChangedAt = now;
                row.UpdatedAt = now;
                Log(row, actorId, "status", before.IsActive ? before.Status : null, row.Status,
                    $"Статус сырья: {(before.IsActive ? ProductionNeedMath.Label(before.Status) : "не нужна")} → {ProductionNeedMath.Label(row.Status)}");
                if (row.Status == ProductionNeedStatus.Ready && before.IsActive && row.RemainingQty > 0)
                {
                    ready.Add(row);
                }
            }

            // Снабжению — только когда непокрытое выросло; уменьшилось — запоминаем меньшее, чтобы следующий рост снова дошёл.
            if (row.Status == ProductionNeedStatus.PurchaseRequired && row.UncoveredQty > row.NotifiedUncoveredQty)
            {
                grew.Add(row);
            }
            else if (row.UncoveredQty < row.NotifiedUncoveredQty)
            {
                row.NotifiedUncoveredQty = row.UncoveredQty;
            }
        }

        foreach (var row in rows.Where(r => r.IsActive && !itemIds.Contains(r.ItemId)))
        {
            Log(row, actorId, "removed", row.Status, null, "Потребность снята: сырьё больше не нужно по утверждённым планам недели");
            row.IsActive = false;
            row.PlannedQty = row.IssuedQty = row.RemainingQty = row.ShortageQty = row.UncoveredQty = row.NotifiedUncoveredQty = 0;
            row.Days = "[]";
            row.NeededBy = row.ExpectedDate = null;
            row.Late = false;
            row.Priority = ProductionNeedPriority.None;
            row.Status = ProductionNeedStatus.Ready;
            row.StatusChangedAt = row.CalculatedAt = now;
            row.UpdatedAt = now;
        }

        await NotifyAsync(week, grew, ready, items, demand, ct);
        return new Recalc(demand.Problems.Distinct().ToList(), coverage, demand.Plans);
    }

    private async Task NotifyAsync(DateOnly week, List<ProductionMaterialNeed> grew, List<ProductionMaterialNeed> ready, Dictionary<Guid, ProcurementItem> items,
        Demand demand, CancellationToken ct)
    {
        var link = $"/procurement/needs?week={week:yyyy-MM-dd}";
        // «Мука: не покрыто 330 кг, нужно к 21.12» — с постоянным куском, чтобы текст переводился шаблоном.
        string Line(ProductionMaterialNeed r) => $"{items[r.ItemId].Name}: не покрыто {Qty(r.UncoveredQty)} {r.Unit}{(r.NeededBy is { } d ? $", нужно к {d:dd.MM}" : "")}";
        if (grew.Count > 0)
        {
            var top = grew.OrderByDescending(r => r.Priority).ThenBy(r => r.NeededBy).ToList();
            var body = string.Join("; ", top.Take(3).Select(Line)) + (top.Count > 3 ? $"; ещё позиций: {top.Count - 3}" : "");
            var supply = await ProcurementPeople.WithPermissionAsync(db, Permissions.ProcurementManage, ct);
            foreach (var user in supply)
            {
                notifier.Notify(user, UserNotificationKind.MaterialNeed, $"Нужна закупка сырья под план: неделя {ProductionPlanRules.WeekLabel(week)}", body, link);
            }

            // Начальнику производства — что план под угрозой (закупает снабжение; тому, кто и снабжает, хватит одного уведомления).
            foreach (var user in (await ProductionPlanService.PlannersAsync(db, ct)).Where(u => !supply.Contains(u)))
            {
                notifier.Notify(user, UserNotificationKind.MaterialNeed, $"Нехватка сырья под план: неделя {ProductionPlanRules.WeekLabel(week)}", body, link);
            }

            foreach (var row in grew)
            {
                row.NotifiedUncoveredQty = row.UncoveredQty;
            }
        }

        if (ready.Count > 0)
        {
            var departments = await db.ProductionWeekPlans.AsNoTracking().Where(p => demand.Plans.Select(x => x.Id).Contains(p.Id)).Select(p => p.DepartmentId).ToListAsync(ct);
            var masters = await db.ProductionWorkshopMembers.AsNoTracking()
                .Where(m => departments.Contains(m.Workshop!.DepartmentId) && m.Role == ProductionWorkshopRoles.Master).Select(m => m.UserId).ToListAsync(ct);
            var people = (await ProcurementPeople.WithPermissionAsync(db, Permissions.ProductionPlan, ct)).Concat(masters).Distinct().ToList();
            var body = string.Join(", ", ready.Take(5).Select(r => items[r.ItemId].Name)) + (ready.Count > 5 ? $" и ещё {ready.Count - 5}" : "");
            foreach (var user in people)
            {
                notifier.Notify(user, UserNotificationKind.MaterialNeed, $"Сырьё поступило и готово к производству: неделя {ProductionPlanRules.WeekLabel(week)}", body, link);
            }
        }
    }

    /// <summary>
    /// Сырьё забраковано (контроль качества партии или поставки): если оно нужно по утверждённым планам текущей или следующих недель (потребность
    /// не обеспечена) — начальникам производства, кроме решившего. Кладовщикам и снабжению сообщает сам контроль качества. Причина брака — в
    /// проверке (слова людей в уведомление не попадают: оно переводится шаблонами).
    /// </summary>
    public static async Task RejectedAsync(IAppDbContext db, UserNotifier notifier, Guid itemId, string itemName, string what, Guid actor,
        DateOnly today, CancellationToken ct)
    {
        var from = ProductionPlanRules.WeekStart(today);
        var need = await db.ProductionMaterialNeeds.AsNoTracking()
            .Where(n => n.ItemId == itemId && n.IsActive && n.WeekStart >= from && n.RemainingQty > 0)
            .OrderBy(n => n.WeekStart).Select(n => new { n.WeekStart, n.RemainingQty, n.Unit, n.NeededBy, n.Workshops }).FirstOrDefaultAsync(ct);
        if (need is null)
        {
            return;
        }

        var body = $"{what}; осталось обеспечить под план: {Qty(need.RemainingQty)} {need.Unit}" + (need.NeededBy is { } d ? $"; нужно к {d:dd.MM}" : "")
                   + (string.IsNullOrEmpty(need.Workshops) ? "" : $"; цеха: {need.Workshops}");
        foreach (var user in (await ProductionPlanService.PlannersAsync(db, ct)).Where(u => u != actor))
        {
            notifier.Notify(user, UserNotificationKind.MaterialNeed, $"Сырьё под план отклонено: {itemName}", ProcurementArrivalService.Cut(body, 500),
                $"/procurement/needs?week={need.WeekStart:yyyy-MM-dd}");
        }
    }

    private sealed record Coverage(decimal Available, decimal Reserved, decimal OnSite, IReadOnlyList<NeedIncoming> Incoming, decimal InRequests,
        IReadOnlyList<NeedRequestRef> Requests, IReadOnlyList<NeedDeliveryRef> Deliveries)
    {
        public static readonly Coverage Empty = new(0, 0, 0, [], 0, [], []);
    }

    /// <summary>Чем покрыто сырьё: годный остаток, резерв, на приёмке, ожидаемые поставки, открытые заявки на закупку (не заказанное у поставщика).</summary>
    private async Task<Dictionary<Guid, Coverage>> CoverageAsync(IReadOnlyList<Guid> itemIds, IReadOnlySet<Guid> ownDrafts, Dictionary<Guid, ProcurementItem> items,
        CancellationToken ct)
    {
        var result = new Dictionary<Guid, Coverage>();
        if (itemIds.Count == 0)
        {
            return result;
        }

        var today = Today;
        var available = await ProductionStock.AvailableAsync(db, itemIds, null, today, ct);
        var active = db.ProcurementWarehouses.Where(w => w.IsActive).Select(w => w.Id);
        var reserved = await db.ProcurementStockBalances.AsNoTracking().Where(b => itemIds.Contains(b.ItemId) && active.Contains(b.WarehouseId))
            .GroupBy(b => b.ItemId).Select(g => new { g.Key, Qty = g.Sum(b => b.Reserved) }).ToDictionaryAsync(x => x.Key, x => x.Qty, ct);
        // Партия принята на склад, но ждёт решения качества — тоже «поступило».
        var pendingBatches = await db.ProcurementBatchBalances.AsNoTracking()
            .Where(b => itemIds.Contains(b.ItemId) && b.OnHand > 0 && active.Contains(b.WarehouseId) && b.Batch!.QualityStatus == ProcurementBatchQuality.Pending)
            .GroupBy(b => b.ItemId).Select(g => new { g.Key, Qty = g.Sum(b => b.OnHand) }).ToDictionaryAsync(x => x.Key, x => x.Qty, ct);

        var deliveries = new Dictionary<Guid, List<NeedDeliveryRef>>();
        foreach (var delivery in await arrivals.ExpectedAsync(System, null, 200, ct))
        {
            foreach (var line in delivery.Items.Where(i => i.ItemId is { } id && itemIds.Contains(id) && i.Factor is not null))
            {
                var factor = line.Factor!.Value;
                var left = Round(line.Left * factor);
                var onSite = Round(line.OnArrival * factor);
                if (left <= 0 && onSite <= 0)
                {
                    continue;
                }

                (deliveries.TryGetValue(line.ItemId!.Value, out var list) ? list : deliveries[line.ItemId!.Value] = []).Add(new NeedDeliveryRef(delivery.Kind,
                    delivery.SourceId, delivery.Number, delivery.SupplierName, delivery.DeliveryDate, left, onSite, delivery.ShippedAt is not null, delivery.Overdue));
            }
        }

        // В заявках: отправленные и в работе, плюс черновики, созданные из реестра; к закупке — сверх уже заказанного у поставщика.
        var open = ProcurementRules.Open;
        var requestLines = await db.ProcurementRequestItems.AsNoTracking()
            .Where(i => i.ItemId != null && itemIds.Contains(i.ItemId.Value) && i.Status != ProcurementItemStatus.Cancelled
                        && (open.Contains(i.Request!.Status) || (i.Request.Status == ProcurementRequestStatus.Draft && ownDrafts.Contains(i.RequestId)))
                        && i.Quantity - i.FromStock > i.OrderedQty)
            .Select(i => new { ItemId = i.ItemId!.Value, i.UnitCode, i.RequestId, i.Request!.Number, i.Request.Status, Left = i.Quantity - i.FromStock - i.OrderedQty })
            .ToListAsync(ct);

        foreach (var id in itemIds)
        {
            var unit = items.TryGetValue(id, out var item) ? item.UnitCode : null;
            var refs = requestLines.Where(r => r.ItemId == id && r.UnitCode == unit).GroupBy(r => new { r.RequestId, r.Number, r.Status })
                .Select(g => new NeedRequestRef(g.Key.RequestId, g.Key.Number, g.Key.Status, Round(g.Sum(x => x.Left)))).OrderBy(r => r.Number).ToList();
            var dels = deliveries.GetValueOrDefault(id) ?? [];
            result[id] = new Coverage(available.GetValueOrDefault(id), reserved.GetValueOrDefault(id),
                dels.Sum(d => d.OnSite) + pendingBatches.GetValueOrDefault(id),
                dels.Where(d => d.Quantity > 0).Select(d => new NeedIncoming(d.Quantity, d.Date, d.Shipped, d.Overdue)).ToList(), refs.Sum(r => r.Quantity), refs,
                dels.OrderBy(d => d.Date is null).ThenBy(d => d.Date).ToList());
        }

        return result;
    }

    // ---------- Просмотр ----------

    /// <summary>Реестр недели: пересчитывается при открытии (свежие остатки и поставки), затем читается со ссылками на заявки и поставки.</summary>
    public async Task<NeedsView> GetAsync(ProcurementContext ctx, DateOnly? week, bool all, CancellationToken ct)
    {
        await RequireSeesAsync(ctx, ct);
        var start = ProductionPlanRules.WeekStart(week ?? Today);
        var (problems, coverage, plans) = await RecalculateWithCoverageAsync(start, null, ct);
        db.ChangeTracker.Clear();
        var rows = await db.ProductionMaterialNeeds.AsNoTracking().Include(n => n.Item).Where(n => n.WeekStart == start && (all || n.IsActive)).ToListAsync(ct);
        var list = rows.Select(r => Row(r, coverage.GetValueOrDefault(r.ItemId) ?? Coverage.Empty))
            .OrderByDescending(r => r.IsActive).ThenBy(r => r.Status).ThenByDescending(r => r.Priority).ThenBy(r => r.NeededBy ?? DateOnly.MaxValue)
            .ThenBy(r => r.Name, StringComparer.CurrentCulture).ToList();
        var activeRows = list.Where(r => r.IsActive).ToList();
        var totals = new NeedTotals(activeRows.Count, activeRows.Count(r => r.Status == ProductionNeedStatus.PurchaseRequired),
            activeRows.Count(r => r.Status == ProductionNeedStatus.Ordered), activeRows.Count(r => r.Status == ProductionNeedStatus.InTransit),
            activeRows.Count(r => r.Status == ProductionNeedStatus.Arrived), activeRows.Count(r => r.Status == ProductionNeedStatus.Ready),
            activeRows.Count(r => r.Priority >= ProductionNeedPriority.High), activeRows.Count(r => r.ToRequest > 0));
        return new NeedsView(start, ProductionPlanRules.Week(start), Today, rows.Count == 0 ? null : rows.Max(r => r.CalculatedAt), list, totals, problems, plans,
            new NeedsAbilities(ctx.CanCreateRaw, ctx.Manages, true));
    }

    private static NeedRow Row(ProductionMaterialNeed r, Coverage cover) => new(r.Id, r.ItemId, r.Item!.Sku, r.Item.Name, r.Unit, r.IsActive, r.PlannedQty, r.IssuedQty,
        r.RemainingQty, r.AvailableQty, r.ReservedQty, r.OnSiteQty, r.InTransitQty, r.OrderedQty, r.InRequestsQty, r.ShortageQty, r.UncoveredQty,
        Math.Max(0, r.UncoveredQty - r.InRequestsQty), JsonSerializer.Deserialize<List<NeedDay>>(r.Days, Json) ?? [], r.Workshops, r.NeededBy, r.ExpectedDate, r.Late,
        r.Status, r.Priority, r.StatusChangedAt, cover.Requests, cover.Deliveries);

    /// <summary>Статусы сырья недели для экрана плана (по позициям); без пересчёта — реестр уже пересчитан после изменения плана.</summary>
    public async Task<IReadOnlyDictionary<Guid, NeedBrief>> BriefAsync(DateOnly week, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) =>
        await db.ProductionMaterialNeeds.AsNoTracking().Where(n => n.WeekStart == week && n.IsActive && itemIds.Contains(n.ItemId))
            .ToDictionaryAsync(n => n.ItemId, n => new NeedBrief(n.Status, n.NeededBy, n.Priority, n.UncoveredQty), ct);

    public async Task<IReadOnlyList<NeedEventView>> HistoryAsync(ProcurementContext ctx, Guid id, CancellationToken ct)
    {
        await RequireSeesAsync(ctx, ct);
        if (!await db.ProductionMaterialNeeds.AnyAsync(n => n.Id == id, ct))
        {
            throw new FieldNotFoundException("Строка потребности не найдена.");
        }

        return await db.ProcurementAuditLogs.AsNoTracking().Where(e => e.DocType == NeedDoc && e.DocId == id).OrderByDescending(e => e.CreatedAt).Take(200)
            .Select(e => new NeedEventView(e.Id, e.Action, e.Text, e.Actor == null ? "Система" : e.Actor.FullName, e.CreatedAt)).ToListAsync(ct);
    }

    // ---------- Заявка на закупку ----------

    /// <summary>
    /// Заявка на закупку сырья (черновик, тип «Закупка сырья») на непокрытое сверх уже заявленного по выбранным строкам: снабженец проверяет и
    /// отправляет её обычным путём согласования. Под блокировкой недели и после свежего пересчёта: повторное нажатие (или второй снабженец)
    /// не создаст вторую заявку на то же количество.
    /// </summary>
    public async Task<NeedRequestResult> CreateRequestAsync(ProcurementContext ctx, NeedRequestInput input, CancellationToken ct)
    {
        await RequireSeesAsync(ctx, ct);
        if (!ctx.CanCreateRaw)
        {
            throw new FieldForbiddenException("Заявку на закупку сырья создаёт снабжение (право «Снабжение: обработка заявок»), финансист или аналитик.");
        }

        var week = ProductionPlanRules.WeekStart(input.WeekStart ?? Today);
        await using var tx = await db.LockedTransactionAsync([WeekKey(week)], ct);
        await RecalculateLockedAsync(week, ctx.UserId, ct);
        await db.SaveChangesAsync(ct);
        var rows = await db.ProductionMaterialNeeds.Include(n => n.Item).Where(n => n.WeekStart == week && n.IsActive).ToListAsync(ct);
        if (input.NeedIds is { Count: > 0 } ids)
        {
            rows = rows.Where(r => ids.Contains(r.Id)).ToList();
        }

        var take = rows.Select(r => (Row: r, Qty: Math.Max(0, r.UncoveredQty - r.InRequestsQty))).Where(x => x.Qty > 0)
            .OrderByDescending(x => x.Row.Priority).ThenBy(x => x.Row.NeededBy ?? DateOnly.MaxValue).ThenBy(x => x.Row.Item!.Name, StringComparer.CurrentCulture)
            .Take(ProcurementRules.MaxItems).ToList();
        if (take.Count == 0)
        {
            throw new FieldConflictException("Новая заявка не нужна: всё недостающее уже заказано, в пути или есть в заявках на закупку.");
        }

        var neededBy = take.Where(x => x.Row.NeededBy is not null).Select(x => x.Row.NeededBy!.Value).DefaultIfEmpty(week).Min();
        var top = take.Max(x => x.Row.Priority);
        var priority = top switch
        {
            ProductionNeedPriority.Critical => ProcurementPriority.Urgent,
            ProductionNeedPriority.High => ProcurementPriority.High,
            _ => ProcurementPriority.Normal,
        };
        var lines = take.Select(x => new ProcurementItemInput(null, x.Row.Item!.Name, null, null, ProductionCalc.Counted(x.Row.Unit) ? Math.Ceiling(x.Qty) : Round(x.Qty), null,
            x.Row.NeededBy is { } d ? $"нужно к {d:dd.MM}" : null, x.Row.ItemId)).ToList();
        var requestId = await requests.CreateAsync(ctx, new ProcurementRequestInput($"Сырьё под план производства {ProductionPlanRules.WeekLabel(week)}", null, priority,
            neededBy < Today ? Today : neededBy, "Не хватает сырья под утверждённые планы производства: не покрыто остатком, поставками и другими заявками.", null,
            lines, false, input.ClientKey, null, ProcurementRequestKind.Raw), ct);
        var number = await db.ProcurementRequests.Where(r => r.Id == requestId).Select(r => r.Number).SingleAsync(ct);
        foreach (var (row, qty) in take)
        {
            row.RequestId = requestId;
            row.InRequestsQty = Round(row.InRequestsQty + qty);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            Log(row, ctx.UserId, "request", row.Status, row.Status, $"Создана заявка на закупку {number}: {Qty(qty)} {row.Unit}");
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Потребность уже пересчитали — обновите страницу.");
        }

        await tx.CommitAsync(ct);
        return new NeedRequestResult(requestId, number, take.Count);
    }

    // ---------- Отметка «в пути» ----------

    /// <summary>Поставщик отгрузил (или отметку сняли): тендер с договором или покупка «Куплено», ещё не привезённые. Пересчёт недели — сразу.</summary>
    public async Task ShipAsync(ProcurementContext ctx, string kind, Guid id, NeedShipInput input, DateOnly? week, CancellationToken ct)
    {
        if (!ctx.Manages)
        {
            throw new FieldForbiddenException("Отметить поставку «в пути» может снабжение.");
        }

        string number;
        if (kind == "tender")
        {
            var tender = await db.ProcurementTenders.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new FieldNotFoundException("Тендер не найден.");
            if (tender.Status != ProcurementTenderStatus.Contracted)
            {
                throw new FieldConflictException("Тендер уже поставлен или отменён.");
            }

            tender.ShippedAt = input.Shipped ? tender.ShippedAt ?? DateTimeOffset.UtcNow : null;
            number = tender.Number;
        }
        else if (kind == "order")
        {
            var order = await db.ProcurementPurchaseOrders.FirstOrDefaultAsync(o => o.Id == id && o.Direct, ct) ?? throw new FieldNotFoundException("Покупка не найдена.");
            if (order.Status is not (ProcurementOrderStatus.Ordered or ProcurementOrderStatus.PartiallyDelivered))
            {
                throw new FieldConflictException("Покупка уже поставлена или отменена.");
            }

            order.ShippedAt = input.Shipped ? order.ShippedAt ?? DateTimeOffset.UtcNow : null;
            number = order.Number;
        }
        else
        {
            throw new FieldValidationException("Неизвестный тип поставки.");
        }

        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = kind, DocId = id, ActorId = ctx.UserId, Action = input.Shipped ? "shipped" : "unshipped",
            Text = input.Shipped ? $"Поставщик отгрузил: {number} в пути" : $"Снята отметка «в пути»: {number}",
        });
        await db.SaveChangesAsync(ct);
        await RecalculateSafeAsync(ProductionPlanRules.WeekStart(week ?? Today), ctx.UserId, ct);
    }

    // ---------- Общее ----------

    private void Log(ProductionMaterialNeed row, Guid? actorId, string action, ProductionNeedStatus? from, ProductionNeedStatus? to, string text) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = NeedDoc, DocId = row.Id, ActorId = actorId, Action = action, FromStatus = from?.ToString(), ToStatus = to?.ToString(), Text = text,
        });

    private static decimal Round(decimal value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

    private static string Qty(decimal value) => ProcurementRules.Quantity(value);
}
