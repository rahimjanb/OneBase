using Microsoft.EntityFrameworkCore;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

/// <summary>Ячейка дневного плана: строка недели (LineKey) и дата или дополнительное задание (DayKey); количество (0 — убрать день).</summary>
public sealed record PlanDayCellInput(Guid? LineKey, Guid? DayKey, DateOnly Date, decimal Quantity);

public sealed record PlanDaysInput(IReadOnlyList<PlanDayCellInput>? Cells, string? Reason, uint? Version);

/// <summary>Автораспределение: какие продукты (пусто — все) и по каким дням (пусто — рабочие дни цеха).</summary>
public sealed record PlanDistributeInput(IReadOnlyList<Guid>? LineKeys, IReadOnlyList<DateOnly>? Dates, string? Reason, uint? Version);

public sealed record PlanMoveInput(Guid? LineKey, Guid? DayKey, DateOnly From, DateOnly To, decimal Quantity, string? Reason, uint? Version);

public sealed record PlanExtraInput(Guid? RecipeId, DateOnly Date, decimal Quantity, string? Comment, string? Reason, uint? Version);

public sealed record PlanShiftInput(int ShiftNo, decimal Quantity);

public sealed record PlanShiftsInput(IReadOnlyList<PlanShiftInput>? Shifts, uint? Version);

public sealed record PlanOrderInput(Guid? WarehouseId, Guid? ResponsibleId);

public sealed partial class ProductionPlanService
{
    /// <summary>Изменение дня: продукт, единица, дата, было и стало, есть ли по дню задание на выпуск.</summary>
    private sealed record DayChange(string Product, string Unit, DateOnly Date, decimal Before, decimal After, bool HasOrder, Guid? ResponsibleId = null);

    /// <summary>Поменять количество по дням (начальник производства): строки недели и дополнительные задания.</summary>
    public async Task<PlanView> SaveDaysAsync(ProcurementContext ctx, Guid id, PlanDaysInput input, CancellationToken ct)
    {
        var (plan, orders) = await LoadDaysAsync(ctx, id, input.Version, ct);
        var cells = input.Cells ?? [];
        if (cells.Count == 0 || cells.Count > 7 * (ProductionPlanRules.MaxLines + ProductionPlanRules.MaxExtras))
        {
            throw new FieldValidationException("Укажите, какие дни изменить.");
        }

        var reason = Clean(input.Reason, 1000);
        var changes = new List<DayChange>();
        var seen = new HashSet<(Guid, DateOnly)>();
        foreach (var cell in cells)
        {
            if (cell.LineKey is { } key)
            {
                var line = plan.Lines.FirstOrDefault(l => l.Key == key) ?? throw new FieldNotFoundException("Строка плана не найдена — обновите страницу.");
                RequireInWeek(plan, cell.Date);
                if (!seen.Add((key, cell.Date)))
                {
                    throw new FieldValidationException("День повторяется — обновите страницу.");
                }

                RequireDayQuantity(cell.Quantity, line.Unit, line.ProductName);
                SetLineDay(plan, line, cell.Date, cell.Quantity, orders, changes);
            }
            else if (cell.DayKey is { } dayKey)
            {
                var day = plan.Days.FirstOrDefault(d => d.Key == dayKey && d.LineId == null)
                          ?? throw new FieldNotFoundException("Дополнительное задание не найдено — обновите страницу.");
                if (!seen.Add((dayKey, day.Date)))
                {
                    throw new FieldValidationException("День повторяется — обновите страницу.");
                }

                RequireDayQuantity(cell.Quantity, day.Unit!, day.ProductName!);
                SetExtra(plan, day, cell.Quantity, orders, changes);
            }
            else
            {
                throw new FieldValidationException("Укажите строку плана или дополнительное задание.");
            }
        }

        if (changes.Count > 0)
        {
            RequireReason(plan, reason, changes);
            plan.UpdatedAt = DateTimeOffset.UtcNow;
            LogDays(ctx, plan, "days", "Дневные планы", reason, changes);
            await NotifyDaysAsync(ctx, plan, changes, null, ct);
            await SaveAsync(ct);
        }

        return await ChangedAsync(ctx, id, ct);
    }

    /// <summary>
    /// Автоматически разложить недельный объём продуктов поровну по выбранным дням. Дни с заданием на выпуск и (в утверждённом плане) прошедшие
    /// дни не трогаются: по остальным дням раскладывается остаток; дни вне выбранных обнуляются.
    /// </summary>
    public async Task<PlanView> DistributeAsync(ProcurementContext ctx, Guid id, PlanDistributeInput input, CancellationToken ct)
    {
        var (plan, orders) = await LoadDaysAsync(ctx, id, input.Version, ct);
        var dates = input.Dates?.Distinct().ToList() ?? [];
        if (dates.Count == 0)
        {
            var shop = await db.ProductionWorkshops.AsNoTracking().FirstOrDefaultAsync(w => w.DepartmentId == plan.DepartmentId, ct);
            dates = ProductionPlanRules.WorkDates(plan.WeekStart, shop?.WorkDays ?? ProductionPlanRules.DefaultWorkDays).ToList();
        }

        foreach (var date in dates)
        {
            RequireInWeek(plan, date);
        }

        var lines = input.LineKeys is { Count: > 0 } keys ? plan.Lines.Where(l => keys.Contains(l.Key)).ToList() : plan.Lines.ToList();
        if (lines.Count == 0)
        {
            throw new FieldValidationException("Выберите продукты для распределения.");
        }

        var approved = plan.Status == ProductionPlanStatus.Approved;
        var today = Today;
        var changes = new List<DayChange>();
        foreach (var line in lines.OrderBy(l => l.LineNo))
        {
            var own = plan.Days.Where(d => d.LineId == line.Id).ToList();
            var fixedDays = own.Where(d => orders.ContainsKey(d.Id) || (approved && d.Date < today)).ToList();
            var targets = dates.Where(d => fixedDays.All(f => f.Date != d) && !(approved && d < today)).Order().ToList();
            if (targets.Count == 0)
            {
                throw new FieldValidationException($"«{line.ProductName}»: нет свободных дней — в выбранные дни уже есть задания или они прошли.");
            }

            var rest = Math.Max(0, line.Quantity - fixedDays.Sum(d => d.Quantity));
            var split = ProductionPlanRules.Distribute(rest, targets, line.Unit);
            foreach (var date in ProductionPlanRules.Week(plan.WeekStart))
            {
                if (fixedDays.Any(f => f.Date == date) || (approved && date < today))
                {
                    continue;
                }

                SetLineDay(plan, line, date, split.GetValueOrDefault(date), orders, changes);
            }
        }

        var reason = Clean(input.Reason, 1000);
        if (changes.Count > 0)
        {
            RequireReason(plan, reason, changes);
            plan.UpdatedAt = DateTimeOffset.UtcNow;
            LogDays(ctx, plan, "distributed", "Распределено по дням автоматически", reason, changes);
            await NotifyDaysAsync(ctx, plan, changes, null, ct);
            await SaveAsync(ct);
        }

        return await ChangedAsync(ctx, id, ct);
    }

    /// <summary>Перенести объём между днями: продукт недели (LineKey) или дополнительное задание (DayKey); день с заданием в работе не трогают.</summary>
    public async Task<PlanView> MoveAsync(ProcurementContext ctx, Guid id, PlanMoveInput input, CancellationToken ct)
    {
        var (plan, orders) = await LoadDaysAsync(ctx, id, input.Version, ct);
        var changes = new List<DayChange>();
        ApplyMove(plan, orders, input.LineKey, input.DayKey, input.From, input.To, input.Quantity, changes);
        var reason = Clean(input.Reason, 1000);
        RequireReason(plan, reason, changes);
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        var first = changes[0];
        LogDays(ctx, plan, "moved", $"Перенос «{first.Product}»: {Qty(input.Quantity)} {first.Unit} с {input.From:dd.MM} на {input.To:dd.MM}", reason, changes);
        await NotifyDaysAsync(ctx, plan, changes, null, ct);
        await SaveAsync(ct);
        return await ChangedAsync(ctx, id, ct);
    }

    /// <summary>Дополнительное задание сверх недельного плана: продукт с действующей техкартой, день недели плана, количество.</summary>
    public async Task<PlanView> AddExtraAsync(ProcurementContext ctx, Guid id, PlanExtraInput input, CancellationToken ct)
    {
        var (plan, _) = await LoadDaysAsync(ctx, id, input.Version, ct);
        var recipe = await ActiveRecipeAsync(input.RecipeId, ct);
        var changes = new List<DayChange>();
        ApplyExtra(plan, recipe, input.Date, input.Quantity, Clean(input.Comment, 1000), changes);
        var reason = Clean(input.Reason, 1000);
        RequireReason(plan, reason, changes);
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        Log(ctx, plan.Id, "extra", $"Дополнительное задание: «{recipe.Name}» {input.Date:dd.MM} — {Qty(input.Quantity)} {recipe.OutputUnit}", reason);
        await NotifyDaysAsync(ctx, plan, changes, null, ct);
        await SaveAsync(ct);
        return await ChangedAsync(ctx, id, ct);
    }

    /// <summary>
    /// Распределить дневной объём по сменам цеха: мастер смены этого цеха (по утверждённому плану) или начальник производства. Сумма смен может
    /// отличаться от дня — на экране предупреждение.
    /// </summary>
    public async Task<PlanView> SaveShiftsAsync(ProcurementContext ctx, Guid dayId, PlanShiftsInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        var day = await db.ProductionDayPlans.Include(d => d.Shifts).Include(d => d.Plan).Include(d => d.Line).FirstOrDefaultAsync(d => d.Id == dayId, ct)
                  ?? throw new FieldNotFoundException("День плана не найден.");
        var plan = day.Plan!;
        if (!access.Sees(plan.DepartmentId))
        {
            throw new FieldNotFoundException("День плана не найден.");
        }

        if (!access.Planner && !access.Master(plan.DepartmentId))
        {
            throw new FieldForbiddenException("Дневной объём по сменам распределяет мастер смены цеха или начальник производства.");
        }

        if (!access.Planner && plan.Status != ProductionPlanStatus.Approved)
        {
            throw new FieldConflictException("Мастер распределяет смены по утверждённому плану.");
        }

        CheckVersion(plan, input.Version);
        await RequireDaysOpenAsync(plan, ct);
        var shop = await db.ProductionWorkshops.AsNoTracking().FirstOrDefaultAsync(w => w.DepartmentId == plan.DepartmentId, ct);
        var max = shop?.ShiftsPerDay ?? ProductionPlanRules.MaxShifts;
        var rows = input.Shifts ?? [];
        var unit = day.Line?.Unit ?? day.Unit!;
        var product = day.Line?.ProductName ?? day.ProductName!;
        if (rows.Any(s => s.ShiftNo < 1 || s.ShiftNo > max))
        {
            throw new FieldValidationException($"Смена — от 1 до {max}: столько смен у цеха в день.");
        }

        if (rows.GroupBy(s => s.ShiftNo).Any(g => g.Count() > 1))
        {
            throw new FieldValidationException("Смена повторяется.");
        }

        foreach (var row in rows)
        {
            RequireDayQuantity(row.Quantity, unit, product);
        }

        var before = ShiftsLabel(day.Shifts.Select(s => (s.ShiftNo, s.Quantity)));
        foreach (var shift in day.Shifts.ToList())
        {
            var next = rows.FirstOrDefault(r => r.ShiftNo == shift.ShiftNo);
            if (next is null || next.Quantity == 0)
            {
                day.Shifts.Remove(shift);
                db.ProductionDayPlanShifts.Remove(shift);
            }
            else
            {
                shift.Quantity = next.Quantity;
            }
        }

        foreach (var row in rows.Where(r => r.Quantity > 0 && day.Shifts.All(s => s.ShiftNo != r.ShiftNo)))
        {
            var shift = new ProductionDayPlanShift { DayPlanId = day.Id, ShiftNo = row.ShiftNo, Quantity = row.Quantity };
            day.Shifts.Add(shift);
            db.ProductionDayPlanShifts.Add(shift);
        }

        var after = ShiftsLabel(day.Shifts.Select(s => (s.ShiftNo, s.Quantity)));
        if (before != after)
        {
            plan.UpdatedAt = DateTimeOffset.UtcNow;
            var total = day.Shifts.Sum(s => s.Quantity);
            var text = total == 0
                ? $"По сменам «{product}» {day.Date:dd.MM}: деление снято"
                : $"По сменам «{product}» {day.Date:dd.MM}: {after} {unit}" + (total != day.Quantity ? $" (сумма смен {Qty(total)}, план дня {Qty(day.Quantity)})" : "");
            Log(ctx, plan.Id, "shifts", text, null,
                new { Product = product, day.Date, Before = before, After = after });
            await SaveAsync(ct);
        }

        return await GetAsync(ctx, plan.Id, ct);
    }

    /// <summary>
    /// Задание на выпуск по дню утверждённого плана (с правом заданий — начальник производства или мастер цеха): действующая техкарта продукта,
    /// цех плана, количество и дата дня, ответственный строки. Одно действующее задание на день; история — и в плане, и в задании.
    /// </summary>
    public async Task<Guid> CreateOrderAsync(ProcurementContext ctx, Guid dayId, PlanOrderInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        var day = await db.ProductionDayPlans.Include(d => d.Plan).Include(d => d.Line).FirstOrDefaultAsync(d => d.Id == dayId, ct)
                  ?? throw new FieldNotFoundException("День плана не найден.");
        var plan = day.Plan!;
        if (!access.Sees(plan.DepartmentId))
        {
            throw new FieldNotFoundException("День плана не найден.");
        }

        if (!access.Planner && !access.Master(plan.DepartmentId))
        {
            throw new FieldForbiddenException("Задание по дню плана создают начальник производства или мастер цеха.");
        }

        if (!ctx.Produces)
        {
            throw new FieldForbiddenException("Задание на выпуск создаёт производство — нужно право «Производство: задания на выпуск».");
        }

        if (plan.Status != ProductionPlanStatus.Approved)
        {
            throw new FieldConflictException("Задания создают по действующему (утверждённому) плану.");
        }

        if (day.Quantity <= 0)
        {
            throw new FieldConflictException("В этот день по продукту нет объёма.");
        }

        if (await db.ProductionOrders.AnyAsync(o => o.DayPlanId == day.Id && o.Status != ProductionOrderStatus.Cancelled, ct))
        {
            throw new FieldConflictException("По этому дню уже есть задание на выпуск.");
        }

        var code = day.Line?.RecipeCode ?? day.RecipeCode!;
        var product = day.Line?.ProductName ?? day.ProductName!;
        var unit = day.Line?.Unit ?? day.Unit!;
        var recipe = await db.ProductionRecipes.AsNoTracking().Where(r => r.Code == code && r.Status == ProductionRecipeStatus.Active).Select(r => new { r.Id, r.OutputUnit })
                         .FirstOrDefaultAsync(ct)
                     ?? throw new FieldConflictException($"У продукта {code} нет действующей техкарты — задание не создать.");
        if (recipe.OutputUnit != unit)
        {
            throw new FieldConflictException($"У техкарты {code} сменилась единица выхода — скорректируйте план.");
        }

        var warehouse = input.WarehouseId
                        ?? await db.ProcurementWarehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Name).Select(w => (Guid?)w.Id)
                            .FirstOrDefaultAsync(ct)
                        ?? throw new FieldValidationException("Нет действующего склада для выдачи сырья.");
        // История плана пишется той же записью, что и задание (сохраняет сервис заданий).
        Log(ctx, plan.Id, "order", $"Создано задание на выпуск по дню {day.Date:dd.MM}: «{product}» {Qty(day.Quantity)} {unit}");
        try
        {
            return await orders.CreateAsync(ctx, new ProductionOrderInput(recipe.Id, plan.DepartmentId, warehouse, day.Quantity, day.Date,
                input.ResponsibleId ?? day.Line?.ResponsibleId, $"По плану {plan.Number} (версия {plan.VersionNo}), день {day.Date:dd.MM.yyyy}"), day.Id, ct);
        }
        catch (DbUpdateException e) when (IsUnique(e))
        {
            throw new FieldConflictException("По этому дню уже создали задание на выпуск — обновите страницу.");
        }
    }

    // ---------- Общие операции над днями (и для предложений мастеров) ----------

    private async Task<(ProductionWeekPlan Plan, Dictionary<Guid, PlanOrderRef> Orders)> LoadDaysAsync(ProcurementContext ctx, Guid id, uint? version, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "Дневные планы меняет");
        var plan = await PlanAsync(id, true, ct) ?? throw new FieldNotFoundException("План не найден.");
        CheckVersion(plan, version);
        await RequireDaysOpenAsync(plan, ct);
        return (plan, await OrdersByDayAsync(plan.Days.Select(d => d.Id).ToList(), ct));
    }

    /// <summary>Дни меняют в черновике или в утверждённом плане без начатой корректировки (иначе правки разошлись бы с новой версией).</summary>
    private async Task RequireDaysOpenAsync(ProductionWeekPlan plan, CancellationToken ct)
    {
        if (plan.Status == ProductionPlanStatus.Draft)
        {
            return;
        }

        if (plan.Status != ProductionPlanStatus.Approved)
        {
            throw new FieldConflictException("Эта версия плана заменена или отменена — дни меняют в действующей версии.");
        }

        if (await db.ProductionWeekPlans.AnyAsync(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart && p.Status == ProductionPlanStatus.Draft, ct))
        {
            throw new FieldConflictException("Идёт корректировка плана — дни меняют в новой версии или после её утверждения.");
        }
    }

    private void SetLineDay(ProductionWeekPlan plan, ProductionWeekPlanLine line, DateOnly date, decimal qty, IReadOnlyDictionary<Guid, PlanOrderRef> orders,
        List<DayChange> changes)
    {
        var day = plan.Days.FirstOrDefault(d => d.LineId == line.Id && d.Date == date);
        var before = day?.Quantity ?? 0;
        if (before == qty)
        {
            return;
        }

        var order = day is null ? null : orders.GetValueOrDefault(day.Id);
        if (ProductionPlanRules.Locked(order?.Status))
        {
            throw new FieldConflictException($"«{line.ProductName}» {date:dd.MM}: задание {order!.Number} уже в работе — объём дня не меняют.");
        }

        if (day is null)
        {
            AddDay(plan, new ProductionDayPlan { PlanId = plan.Id, LineId = line.Id, Date = date, Quantity = qty });
        }
        else if (qty == 0 && order is null)
        {
            RemoveDay(plan, day);
        }
        else
        {
            day.Quantity = qty;
        }

        changes.Add(new DayChange(line.ProductName, line.Unit, date, before, qty, order is not null, line.ResponsibleId));
    }

    private void SetExtra(ProductionWeekPlan plan, ProductionDayPlan day, decimal qty, IReadOnlyDictionary<Guid, PlanOrderRef> orders, List<DayChange> changes)
    {
        var before = day.Quantity;
        if (before == qty)
        {
            return;
        }

        var order = orders.GetValueOrDefault(day.Id);
        if (ProductionPlanRules.Locked(order?.Status))
        {
            throw new FieldConflictException($"«{day.ProductName}» {day.Date:dd.MM}: задание {order!.Number} уже в работе — объём не меняют.");
        }

        if (qty == 0 && order is null)
        {
            RemoveDay(plan, day);
        }
        else
        {
            day.Quantity = qty;
        }

        changes.Add(new DayChange(day.ProductName!, day.Unit!, day.Date, before, qty, order is not null));
    }

    private void ApplyMove(ProductionWeekPlan plan, IReadOnlyDictionary<Guid, PlanOrderRef> orders, Guid? lineKey, Guid? dayKey, DateOnly from, DateOnly to, decimal qty,
        List<DayChange> changes)
    {
        RequireInWeek(plan, to);
        if (lineKey is { } key)
        {
            var line = plan.Lines.FirstOrDefault(l => l.Key == key) ?? throw new FieldConflictException("Продукта уже нет в плане — обновите страницу.");
            RequireInWeek(plan, from);
            if (from == to)
            {
                throw new FieldValidationException("Выберите другой день.");
            }

            if (!ProductionPlanRules.ValidQuantity(qty, line.Unit))
            {
                throw new FieldValidationException(QuantityError(line.Unit, line.ProductName));
            }

            var source = plan.Days.FirstOrDefault(d => d.LineId == line.Id && d.Date == from);
            if (source is null || source.Quantity < qty)
            {
                throw new FieldValidationException($"«{line.ProductName}» {from:dd.MM}: в плане дня {Qty(source?.Quantity ?? 0)} {line.Unit} — больше не перенести.");
            }

            var target = plan.Days.FirstOrDefault(d => d.LineId == line.Id && d.Date == to)?.Quantity ?? 0;
            SetLineDay(plan, line, from, source.Quantity - qty, orders, changes);
            SetLineDay(plan, line, to, target + qty, orders, changes);
            return;
        }

        var extra = plan.Days.FirstOrDefault(d => d.Key == dayKey && d.LineId == null)
                    ?? throw new FieldConflictException("Дополнительного задания уже нет в плане — обновите страницу.");
        if (extra.Date == to)
        {
            throw new FieldValidationException("Выберите другой день.");
        }

        if (!ProductionPlanRules.ValidQuantity(qty, extra.Unit!) || qty > extra.Quantity)
        {
            throw new FieldValidationException($"«{extra.ProductName}»: перенести можно до {Qty(extra.Quantity)} {extra.Unit}.");
        }

        var recipe = new ProductionRecipe
        {
            Id = extra.RecipeId!.Value, Code = extra.RecipeCode!, Name = extra.ProductName!, OutputName = extra.ProductName!, OutputUnit = extra.Unit!,
        };
        SetExtra(plan, extra, extra.Quantity - qty, orders, changes);
        ApplyExtra(plan, recipe, to, qty, extra.Comment, changes);
    }

    private void ApplyExtra(ProductionWeekPlan plan, ProductionRecipe recipe, DateOnly date, decimal qty, string? comment, List<DayChange> changes)
    {
        RequireInWeek(plan, date);
        if (!ProductionPlanRules.ValidQuantity(qty, recipe.OutputUnit))
        {
            throw new FieldValidationException(QuantityError(recipe.OutputUnit, recipe.Name));
        }

        if (plan.Days.Count(d => d.LineId == null) >= ProductionPlanRules.MaxExtras)
        {
            throw new FieldValidationException($"Дополнительных заданий в плане — до {ProductionPlanRules.MaxExtras}.");
        }

        AddDay(plan, new ProductionDayPlan
        {
            PlanId = plan.Id, Date = date, Quantity = qty, RecipeCode = recipe.Code, RecipeId = recipe.Id, ProductName = recipe.Name, Unit = recipe.OutputUnit, Comment = comment,
        });
        changes.Add(new DayChange(recipe.Name, recipe.OutputUnit, date, 0, qty, false));
    }

    /// <summary>
    /// Новый день у загруженного плана: явно «добавлен» — ключ задан заранее, и найденную только по навигации запись EF сочёл бы
    /// существующей (UPDATE вместо INSERT).
    /// </summary>
    private void AddDay(ProductionWeekPlan plan, ProductionDayPlan day)
    {
        plan.Days.Add(day);
        db.ProductionDayPlans.Add(day);
    }

    private void RemoveDay(ProductionWeekPlan plan, ProductionDayPlan day)
    {
        foreach (var shift in day.Shifts.ToList())
        {
            db.ProductionDayPlanShifts.Remove(shift);
        }

        plan.Days.Remove(day);
        db.ProductionDayPlans.Remove(day);
    }

    private async Task<ProductionRecipe> ActiveRecipeAsync(Guid? id, CancellationToken ct) =>
        (id is { } rid ? await db.ProductionRecipes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid && r.Status == ProductionRecipeStatus.Active, ct) : null)
        ?? throw new FieldValidationException("Выберите продукт — действующую техкарту.");

    /// <summary>В утверждённом плане сегодняшний и прошедшие дни, а также дни с заданием на выпуск меняют только с причиной.</summary>
    private void RequireReason(ProductionWeekPlan plan, string? reason, IReadOnlyCollection<DayChange> changes)
    {
        if (plan.Status == ProductionPlanStatus.Approved && reason is null && changes.Any(c => c.Date <= Today || c.HasOrder))
        {
            throw new FieldValidationException("Сегодняшний и прошедшие дни, а также дни с заданием на выпуск меняют только с причиной.");
        }
    }

    private static void RequireInWeek(ProductionWeekPlan plan, DateOnly date)
    {
        if (!ProductionPlanRules.InWeek(plan.WeekStart, date))
        {
            throw new FieldValidationException("День — внутри недели плана.");
        }
    }

    private static void RequireDayQuantity(decimal qty, string unit, string product)
    {
        if (!ProductionPlanRules.ValidQuantity(qty, unit, allowZero: true))
        {
            throw new FieldValidationException(QuantityError(unit, product));
        }
    }

    private static string QuantityError(string unit, string product) =>
        ProductionPlanRules.Digits(unit) == 0
            ? $"«{product}»: количество в «{unit}» — целое число."
            : $"«{product}»: количество — не меньше нуля, не больше трёх знаков после запятой.";

    /// <summary>
    /// Изменился дневной план действующего (утверждённого) плана — мастерам цеха и ответственным за изменённые продукты, кроме того, кто изменил
    /// (и автора принятого предложения — ему приходит своё «Предложение принято»). Черновик никого не уведомляет: план ещё не действует.
    /// Причины в тексте нет: это слова людей, а уведомление переводится шаблонами (причина — в истории плана).
    /// </summary>
    private async Task NotifyDaysAsync(ProcurementContext ctx, ProductionWeekPlan plan, IReadOnlyCollection<DayChange> changes, Guid? except,
        CancellationToken ct)
    {
        if (plan.Status != ProductionPlanStatus.Approved || changes.Count == 0)
        {
            return;
        }

        var title = ProductionPlanRules.DayChangedTitle(plan.Department!.Name, changes.Select(c => c.Date));
        var body = string.Join("; ", changes.Take(6).Select(c => $"«{c.Product}» {c.Date:dd.MM}: было {Qty(c.Before)}, стало {Qty(c.After)} {c.Unit}"))
                   + (changes.Count > 6 ? $"; ещё изменений: {changes.Count - 6}" : "");
        var people = (await MastersAsync(plan.DepartmentId, ct)).Concat(changes.Select(c => c.ResponsibleId).OfType<Guid>())
            .Where(u => u != ctx.UserId && u != except).Distinct();
        foreach (var user in people)
        {
            notifier.Notify(user, UserNotificationKind.ProductionPlan, title, ProcurementArrivalService.Cut(body, 500), Link(plan));
        }
    }

    private void LogDays(ProcurementContext ctx, ProductionWeekPlan plan, string action, string title, string? reason, IReadOnlyCollection<DayChange> changes) =>
        Log(ctx, plan.Id, action,
            $"{title}: {string.Join("; ", changes.Select(c => $"«{c.Product}» {c.Date:dd.MM} {Qty(c.Before)} → {Qty(c.After)} {c.Unit}"))}", reason,
            changes.Select(c => new { c.Product, c.Unit, c.Date, c.Before, c.After }).ToList());

    private static string ShiftsLabel(IEnumerable<(int No, decimal Qty)> shifts)
    {
        // «№1 — 150, №2 — 100,125»: без слов в списке — история переводится шаблоном целиком.
        var list = shifts.Where(s => s.Qty > 0).OrderBy(s => s.No).Select(s => $"№{s.No} — {Qty(s.Qty)}").ToList();
        return list.Count == 0 ? "не распределено" : string.Join(", ", list);
    }
}
