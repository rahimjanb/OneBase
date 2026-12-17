using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Work;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

/// <summary>Единица альтернативы для коэффициента и лимита: 1 Code = Factor единиц склада альтернативы.</summary>
public sealed record AlternativeUnitOption(string Code, decimal Factor);

/// <summary>
/// Альтернатива в карте: основное и альтернативное сырьё, коэффициент (в выбранной единице и в единицах склада), допустимое количество
/// (доля потребности и лимит на задание), ограничения, условия; есть ли основное в этой версии; свободный остаток альтернативы на всех складах;
/// единицы для формы; сколько подтверждённых замен уже было.
/// </summary>
public sealed record RecipeAlternativeView(Guid Id, Guid MainItemId, string MainName, string MainSku, string MainUnit, Guid AltItemId, string AltName, string AltSku,
    string AltUnit, decimal Factor, string UnitCode, decimal UnitFactor, decimal WarehouseFactor, decimal MaxPercent, decimal? MaxQty, string? Limits, string? Conditions,
    bool IsActive, bool InVersion, bool AltActive, decimal AltStock, IReadOnlyList<AlternativeUnitOption> Units, uint Version, DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt, int Used);

/// <summary>Основное сырьё, к которому можно добавить альтернативу: позиции состава этой версии карты.</summary>
public sealed record AlternativeMainOption(Guid ItemId, string Name, string Sku, string UnitCode);

public sealed record AlternativeEventView(Guid Id, Guid AlternativeId, string Text, string ActorName, string? Comment, DateTimeOffset CreatedAt);

/// <summary>Блок «Альтернативное сырьё» карты: альтернативы кода карты, основное сырьё версии, может ли править (технолог), история.</summary>
public sealed record RecipeAlternativesView(string Code, IReadOnlyList<RecipeAlternativeView> Items, IReadOnlyList<AlternativeMainOption> Mains, bool CanEdit,
    IReadOnlyList<AlternativeEventView> History);

/// <summary>
/// Альтернатива из формы технолога: основное и альтернативное сырьё (у существующей не меняются), коэффициент — единиц UnitCode на единицу
/// склада основного, допустимая доля потребности (до 100 %), лимит на задание в UnitCode, ограничения, условия, действует ли; Version — xmin.
/// </summary>
public sealed record RecipeAlternativeInput(Guid? MainItemId, Guid? AltItemId, decimal Factor, string? UnitCode, decimal MaxPercent = 100, decimal? MaxQty = null,
    string? Limits = null, string? Conditions = null, bool IsActive = true, uint? Version = null);

/// <summary>
/// Вариант замены в задании: альтернатива, коэффициент (единицы склада) и как задал технолог, допустимое количество, ограничения и условия;
/// остаток альтернативы на складе задания и свободно (за вычетом её потребности в задании и предложенных замен); сколько основного можно
/// заменить и предложение при нехватке (основное и альтернатива).
/// </summary>
public sealed record SubstitutionOption(Guid AlternativeId, Guid AltItemId, string AltName, string AltUnit, decimal Factor, string UnitCode, decimal FactorInUnit,
    decimal MaxPercent, decimal? MaxQty, string? Limits, string? Conditions, decimal AltAvailable, decimal AltFree, decimal AllowedMain, decimal SuggestedMain,
    decimal SuggestedAlt, bool AltActive);

/// <summary>Основное сырьё задания с альтернативами: потребность сейчас и исходная, осталось выдать, годного на складе, нехватка, на подтверждении.</summary>
public sealed record SubstitutionMain(Guid ItemId, string Name, string UnitCode, decimal Required, decimal Original, decimal LeftToIssue, decimal Available,
    decimal Shortage, decimal Pending, IReadOnlyList<SubstitutionOption> Alternatives);

public sealed record SubstitutionView(Guid Id, Guid AlternativeId, Guid MainItemId, string MainName, string MainUnit, Guid AltItemId, string AltName, string AltUnit,
    decimal Factor, decimal MainQty, decimal AltQty, decimal MainAvailable, decimal AltAvailable, ProductionSubstitutionStatus Status, string? Reason,
    string RequestedByName, DateTimeOffset CreatedAt, string? DecidedByName, DateTimeOffset? DecidedAt, string? DecisionComment, bool CanDecide, bool CanCancel,
    uint Version);

/// <summary>Предложить замену — мастер цеха задания, ответственный, производство; подтвердить — технолог или начальник производства.</summary>
public sealed record SubstitutionAbilities(bool Propose, bool Decide);

public sealed record OrderSubstitutionsView(IReadOnlyList<SubstitutionMain> Mains, IReadOnlyList<SubstitutionView> Items, SubstitutionAbilities Can,
    IReadOnlyList<string> Approvers);

/// <summary>Предложение замены: альтернатива карты, сколько основного заменить (его единица склада), причина; ClientKey — от повтора.</summary>
public sealed record SubstitutionInput(Guid? AlternativeId, decimal MainQty, string? Reason = null, Guid? ClientKey = null);

public sealed record SubstitutionDecisionInput(string? Comment = null, uint? Version = null);

/// <summary>
/// Альтернативное сырьё технологических карт и замена сырья в заданиях на выпуск. Технолог (право «Производство: рецептуры») ведёт в карте
/// альтернативы основного сырья: коэффициент, допустимое количество, единица, ограничения и условия — на код карты, для всех версий; не
/// удаляются, а отключаются; каждое изменение — в истории. При нехватке основного в задании: остатки основного и альтернатив, сколько можно
/// заменить и сколько альтернативы выдать — предложение мастеру; мастер предлагает замену, технолог или начальник производства (не автор)
/// подтверждает или отклоняет. Автоматической замены нет: без подтверждения задание не меняется. Подтверждённая под блокировкой задания
/// уменьшает потребность основного и добавляет (или увеличивает) строку альтернативы — выдача со склада, сверка «норма — факт» (норма
/// основного переносится на альтернативу пропорционально) и потребности снабжения идут уже по ним; всё — в истории задания.
/// </summary>
public sealed class ProductionAlternativeService(IAppDbContext db, TimeProvider clock, UserNotifier notifier, ProductionNeedService needs)
{
    public const string AlternativeDoc = "recipe-alternative";
    public const int MaxAlternatives = 200;
    public const decimal MaxFactor = 1000m;

    private DateOnly Today => ProcurementBatchRules.Today(clock);

    private static long OrderKey(Guid orderId) => 0x5355_4253_0000_0000L ^ BitConverter.ToInt64(orderId.ToByteArray(), 8);

    private static string Q(decimal value) => ProcurementRules.Quantity(value);

    private static void RequireView(ProcurementContext ctx)
    {
        if (!ctx.SeesProduction)
        {
            throw new FieldForbiddenException("Альтернативное сырьё видят производство, технолог, кладовщик, снабжение и директор.");
        }
    }

    // ── Альтернативы в карте ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Единицы альтернативы: единица склада, единицы закупки карточки, единицы массы (если единица склада — масса).</summary>
    public static IReadOnlyList<AlternativeUnitOption> UnitOptions(ProcurementItem item)
    {
        var list = new List<AlternativeUnitOption> { new(item.UnitCode, 1) };
        list.AddRange(item.Units.Where(u => u.Factor > 0).Select(u => new AlternativeUnitOption(u.UnitCode, u.Factor)));
        if (ProductionCalc.MassFactor(item.UnitCode) is { } own)
        {
            list.AddRange(new[] { "кг", "г", "т" }.Select(u => new AlternativeUnitOption(u, ProductionCalc.MassFactor(u)!.Value / own)));
        }

        return list.DistinctBy(u => u.Code).ToList();
    }

    public async Task<RecipeAlternativesView> RecipeAsync(ProcurementContext ctx, Guid recipeId, CancellationToken ct)
    {
        RequireView(ctx);
        var recipe = await db.ProductionRecipes.AsNoTracking().Include(r => r.Lines).ThenInclude(l => l.Item).FirstOrDefaultAsync(r => r.Id == recipeId, ct)
                     ?? throw new FieldNotFoundException("Рецептура не найдена.");
        var alternatives = await db.ProductionRecipeAlternatives.AsNoTracking().Include(a => a.MainItem).Include(a => a.AltItem).ThenInclude(i => i!.Units)
            .Where(a => a.RecipeCode == recipe.Code).ToListAsync(ct);
        var ids = alternatives.Select(a => a.Id).ToList();
        var stock = await ProductionStock.AvailableAsync(db, alternatives.Select(a => a.AltItemId).Distinct(), null, Today, ct);
        var used = await db.ProductionSubstitutions.AsNoTracking().Where(s => ids.Contains(s.AlternativeId) && s.Status == ProductionSubstitutionStatus.Approved)
            .GroupBy(s => s.AlternativeId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var order = recipe.Lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Min(l => l.LineNo));
        var items = alternatives
            .OrderBy(a => order.TryGetValue(a.MainItemId, out var n) ? n : int.MaxValue).ThenBy(a => a.MainItem!.Name, StringComparer.CurrentCulture)
            .ThenByDescending(a => a.IsActive).ThenBy(a => a.AltItem!.Name, StringComparer.CurrentCulture)
            .Select(a => new RecipeAlternativeView(a.Id, a.MainItemId, a.MainItem!.Name, a.MainItem.Sku, a.MainItem.UnitCode, a.AltItemId, a.AltItem!.Name, a.AltItem.Sku,
                a.AltItem.UnitCode, a.Factor, a.UnitCode, a.UnitFactor, ProductionSubstitutionMath.WarehouseFactor(a.Factor, a.UnitFactor), a.MaxPercent, a.MaxQty, a.Limits,
                a.Conditions, a.IsActive, order.ContainsKey(a.MainItemId), a.AltItem.IsActive, stock.GetValueOrDefault(a.AltItemId), UnitOptions(a.AltItem), a.Version,
                a.CreatedAt, a.UpdatedAt, used.GetValueOrDefault(a.Id)))
            .ToList();
        var mains = recipe.Lines.Where(l => l.Item is not null).GroupBy(l => l.ItemId).OrderBy(g => g.Min(l => l.LineNo))
            .Select(g => g.First().Item!).Select(i => new AlternativeMainOption(i.Id, i.Name, i.Sku, i.UnitCode)).ToList();
        var history = await db.ProcurementAuditLogs.AsNoTracking().Where(e => e.DocType == AlternativeDoc && ids.Contains(e.DocId)).OrderByDescending(e => e.CreatedAt).Take(100)
            .Select(e => new AlternativeEventView(e.Id, e.DocId, e.Text, e.Actor == null ? "Система" : e.Actor.FullName, e.Comment, e.CreatedAt)).ToListAsync(ct);
        return new RecipeAlternativesView(recipe.Code, items, mains, ctx.Recipes, history);
    }

    /// <summary>
    /// Добавить (alternativeId = null) или изменить альтернативу карты. Основное — позиция состава этой версии; альтернатива — действующая
    /// позиция склада, не та же; пара в карте одна. У существующей меняются коэффициент, единица, допустимое количество, тексты и «действует».
    /// </summary>
    public async Task<Guid> SaveAsync(ProcurementContext ctx, Guid recipeId, Guid? alternativeId, RecipeAlternativeInput input, CancellationToken ct)
    {
        if (!ctx.Recipes)
        {
            throw new FieldForbiddenException("Альтернативное сырьё ведёт технолог — нужно право «Производство: рецептуры».");
        }

        var recipe = await db.ProductionRecipes.AsNoTracking().Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == recipeId, ct)
                     ?? throw new FieldNotFoundException("Рецептура не найдена.");
        if (input.Factor <= 0 || input.Factor > 1_000_000 || decimal.Round(input.Factor, 6) != input.Factor)
        {
            throw new FieldValidationException("Коэффициент замены — больше нуля, не больше шести знаков после запятой.");
        }

        if (input.MaxPercent <= 0 || input.MaxPercent > 100 || decimal.Round(input.MaxPercent, 2) != input.MaxPercent)
        {
            throw new FieldValidationException("Допустимая доля замены — больше нуля и не больше 100 %, до двух знаков после запятой.");
        }

        if (input.MaxQty is { } maxQty && !ProductionRules.ValidQuantity(maxQty, 3))
        {
            throw new FieldValidationException("Лимит на задание — больше нуля, не больше трёх знаков после запятой (или пусто — без лимита).");
        }

        var limits = Clean(input.Limits, 1000);
        var conditions = Clean(input.Conditions, 1000);
        ProductionRecipeAlternative entity;
        string text;
        // Подробности — частями через «; »: каждая часть переводится в интерфейсе своим шаблоном.
        var details = new List<string>();
        if (alternativeId is { } id)
        {
            entity = await db.ProductionRecipeAlternatives.Include(a => a.MainItem).Include(a => a.AltItem).ThenInclude(i => i!.Units)
                         .FirstOrDefaultAsync(a => a.Id == id && a.RecipeCode == recipe.Code, ct)
                     ?? throw new FieldNotFoundException("Альтернатива не найдена в этой карте.");
            if ((input.MainItemId is { } m && m != entity.MainItemId) || (input.AltItemId is { } a && a != entity.AltItemId))
            {
                throw new FieldValidationException("Основное и альтернативное сырьё у записи не меняются — отключите её и добавьте новую.");
            }

            if (input.Version is { } version && version != entity.Version)
            {
                throw new FieldConflictException("Альтернативу уже изменили в другом окне — обновите страницу.");
            }

            var (unit, unitFactor) = Unit(entity.AltItem!, input.UnitCode, input.Factor);
            void Change(string field, string before, string after)
            {
                if (before != after)
                {
                    details.Add($"{field}: {before} → {after}");
                }
            }

            Change("коэффициент", $"{Q(entity.Factor)} {entity.UnitCode}", $"{Q(input.Factor)} {unit}");
            Change("доля", $"{Q(entity.MaxPercent)} %", $"{Q(input.MaxPercent)} %");
            Change("лимит на задание", entity.MaxQty is { } bq ? $"{Q(bq)} {entity.UnitCode}" : "нет", input.MaxQty is { } aq ? $"{Q(aq)} {unit}" : "нет");
            Change("ограничения", entity.Limits ?? "—", limits ?? "—");
            Change("условия", entity.Conditions ?? "—", conditions ?? "—");
            var toggled = entity.IsActive != input.IsActive;
            if (details.Count == 0 && !toggled)
            {
                return entity.Id;
            }

            entity.Factor = input.Factor;
            entity.UnitCode = unit;
            entity.UnitFactor = unitFactor;
            entity.MaxPercent = input.MaxPercent;
            entity.MaxQty = input.MaxQty;
            entity.Limits = limits;
            entity.Conditions = conditions;
            entity.IsActive = input.IsActive;
            entity.UpdatedById = ctx.UserId;
            entity.UpdatedAt = DateTimeOffset.UtcNow;
            var pair = $"{entity.MainItem!.Name} → {entity.AltItem!.Name}";
            text = toggled ? (input.IsActive ? $"Альтернатива снова действует: {pair}" : $"Альтернатива отключена: {pair}") : $"Альтернатива изменена: {pair}";
        }
        else
        {
            var mainId = input.MainItemId ?? throw new FieldValidationException("Выберите основное сырьё из состава карты.");
            if (recipe.Lines.All(l => l.ItemId != mainId))
            {
                throw new FieldValidationException("Основное сырьё — позиция из состава этой версии карты.");
            }

            var altId = input.AltItemId ?? throw new FieldValidationException("Выберите альтернативное сырьё из каталога склада.");
            if (altId == mainId)
            {
                throw new FieldValidationException("Альтернатива должна отличаться от основного сырья.");
            }

            var main = await db.ProcurementItems.AsNoTracking().FirstAsync(i => i.Id == mainId, ct);
            var alt = await db.ProcurementItems.AsNoTracking().Include(i => i.Units).FirstOrDefaultAsync(i => i.Id == altId, ct)
                      ?? throw new FieldValidationException("Альтернативное сырьё не найдено в каталоге склада.");
            if (!alt.IsActive)
            {
                throw new FieldValidationException($"«{alt.Name}» отключена в каталоге — выберите действующую позицию.");
            }

            if (await db.ProductionRecipeAlternatives.AsNoTracking().FirstOrDefaultAsync(a => a.RecipeCode == recipe.Code && a.MainItemId == mainId && a.AltItemId == altId, ct)
                is { } existing)
            {
                throw new FieldConflictException(existing.IsActive
                    ? $"Замена «{main.Name}» на «{alt.Name}» уже есть в карте — измените её."
                    : $"Замена «{main.Name}» на «{alt.Name}» уже есть в карте, отключена — включите её.");
            }

            if (await db.ProductionRecipeAlternatives.CountAsync(a => a.RecipeCode == recipe.Code, ct) >= MaxAlternatives)
            {
                throw new FieldValidationException($"Альтернатив в карте — до {MaxAlternatives}.");
            }

            var (unit, unitFactor) = Unit(alt, input.UnitCode, input.Factor);
            entity = new ProductionRecipeAlternative
            {
                RecipeCode = recipe.Code, MainItemId = mainId, AltItemId = altId, Factor = input.Factor, UnitCode = unit, UnitFactor = unitFactor,
                MaxPercent = input.MaxPercent, MaxQty = input.MaxQty, Limits = limits, Conditions = conditions, IsActive = input.IsActive, CreatedById = ctx.UserId,
            };
            db.ProductionRecipeAlternatives.Add(entity);
            text = $"Добавлена альтернатива: {main.Name} → {alt.Name}";
            details.Add($"коэффициент 1 {main.UnitCode} = {Q(input.Factor)} {unit}");
            details.Add($"до {Q(input.MaxPercent)} % потребности");
            if (input.MaxQty is { } mq)
            {
                details.Add($"не больше {Q(mq)} {unit} на задание");
            }

            if (!input.IsActive)
            {
                details.Add("не действует");
            }
        }

        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = AlternativeDoc, DocId = entity.Id, ActorId = ctx.UserId, Action = alternativeId is null ? "created" : "updated",
            Text = text.Length <= 1000 ? text : text[..999] + "…", Comment = details.Count == 0 ? null : string.Join("; ", details),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Альтернативу уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException) when (alternativeId is null)
        {
            throw new FieldConflictException("Такая замена уже есть в карте — обновите страницу.");
        }

        return entity.Id;
    }

    /// <summary>Единица коэффициента — из единиц альтернативы; коэффициент в единицах склада — больше нуля и не больше MaxFactor.</summary>
    private static (string Unit, decimal Factor) Unit(ProcurementItem alt, string? code, decimal factor)
    {
        var options = UnitOptions(alt);
        var unit = string.IsNullOrWhiteSpace(code) ? alt.UnitCode : code.Trim();
        var option = options.FirstOrDefault(o => o.Code == unit)
                     ?? throw new FieldValidationException($"Единица «{unit}» не подходит для «{alt.Name}» — выберите из: {string.Join(", ", options.Select(o => o.Code))}.");
        var unitFactor = decimal.Round(option.Factor, 6, MidpointRounding.AwayFromZero);
        var stock = ProductionSubstitutionMath.WarehouseFactor(factor, unitFactor);
        if (stock <= 0 || stock > MaxFactor)
        {
            throw new FieldValidationException(
                $"Коэффициент в единице склада «{alt.UnitCode}» — {Q(stock)}: должен быть больше нуля и не больше {Q(MaxFactor)} на единицу основного сырья.");
        }

        return (option.Code, unitFactor);
    }

    // ── Замена сырья в задании ───────────────────────────────────────────────────────────────────────────────────────────

    private sealed record OrderState(List<ProductionRecipeAlternative> Alternatives, List<ProductionSubstitution> Subs, Dictionary<Guid, decimal> Available);

    private async Task<OrderState> StateAsync(ProductionOrder order, bool track, CancellationToken ct)
    {
        var mains = order.Lines.Where(l => l.SubstituteForItemId == null).Select(l => l.ItemId).ToList();
        var code = order.Recipe!.Code;
        var alternatives = await db.ProductionRecipeAlternatives.AsNoTracking().Include(a => a.AltItem).Include(a => a.MainItem)
            .Where(a => a.RecipeCode == code && mains.Contains(a.MainItemId)).ToListAsync(ct);
        var subs = await (track ? db.ProductionSubstitutions : db.ProductionSubstitutions.AsNoTracking())
            .Include(s => s.MainItem).Include(s => s.AltItem).Include(s => s.RequestedBy).Include(s => s.DecidedBy)
            .Where(s => s.OrderId == order.Id).OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
        var ids = mains.Concat(alternatives.Select(a => a.AltItemId)).Concat(subs.Select(s => s.AltItemId)).Distinct().ToList();
        var available = await ProductionStock.AvailableAsync(db, ids, order.WarehouseId, Today, ct);
        return new OrderState(alternatives, subs, available);
    }

    private static bool Live(ProductionSubstitution s) => s.Status is ProductionSubstitutionStatus.Pending or ProductionSubstitutionStatus.Approved;

    /// <summary>Исходная потребность основного: сейчас + всё уже заменённое подтверждёнными заменами.</summary>
    private static decimal Original(ProductionOrderLine main, OrderState state) =>
        main.RequiredQty + state.Subs.Where(s => s.Status == ProductionSubstitutionStatus.Approved && s.MainItemId == main.ItemId).Sum(s => s.MainQty);

    private static SubstitutionOption Option(ProductionOrder order, OrderState state, ProductionOrderLine main, ProductionRecipeAlternative a, Guid? excluding)
    {
        var factor = ProductionSubstitutionMath.WarehouseFactor(a.Factor, a.UnitFactor);
        var live = state.Subs.Where(s => s.Id != excluding && Live(s)).ToList();
        var pendingOther = live.Where(s => s.Status == ProductionSubstitutionStatus.Pending && s.MainItemId == main.ItemId).Sum(s => s.MainQty);
        var mine = live.Where(s => s.AlternativeId == a.Id).ToList();
        var left = ProductionRules.LeftToIssue(main.RequiredQty, main.IssuedQty, main.ReturnedQty);
        var allowed = ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(left, pendingOther, Original(main, state), a.MaxPercent, mine.Sum(s => s.MainQty),
            a.MaxQty is { } max ? max * a.UnitFactor : null, mine.Sum(s => s.AltQty), factor));
        var altLine = order.Lines.FirstOrDefault(l => l.ItemId == a.AltItemId);
        var altAvailable = state.Available.GetValueOrDefault(a.AltItemId);
        var altPending = live.Where(s => s.Status == ProductionSubstitutionStatus.Pending && s.AltItemId == a.AltItemId).Sum(s => s.AltQty);
        var altFree = Math.Max(0, altAvailable - (altLine is null ? 0 : ProductionRules.LeftToIssue(altLine.RequiredQty, altLine.IssuedQty, altLine.ReturnedQty)) - altPending);
        var shortage = Math.Max(0, left - pendingOther - state.Available.GetValueOrDefault(main.ItemId));
        var suggested = ProductionSubstitutionMath.Suggested(shortage, allowed, altFree, factor);
        return new SubstitutionOption(a.Id, a.AltItemId, a.AltItem!.Name, a.AltItem.UnitCode, factor, a.UnitCode, a.Factor, a.MaxPercent, a.MaxQty, a.Limits, a.Conditions,
            altAvailable, altFree, allowed, suggested, suggested > 0 ? ProductionSubstitutionMath.AltQty(suggested, factor, ProductionCalc.Counted(a.AltItem.UnitCode)) : 0,
            a.AltItem.IsActive);
    }

    private async Task<bool> CanProposeAsync(ProcurementContext ctx, ProductionOrder order, CancellationToken ct) =>
        (ctx.Produces && ctx.InWorkshop(order.DepartmentId)) || order.ResponsibleId == ctx.UserId || (await ProductionPlanService.ResolveAccessAsync(db, ctx, ct)).Master(order.DepartmentId);

    /// <summary>Замены задания: основное сырьё с альтернативами карты и предложением при нехватке, все замены (с решениями), права.</summary>
    public async Task<OrderSubstitutionsView> OrderAsync(ProcurementContext ctx, Guid orderId, CancellationToken ct)
    {
        var order = await db.ProductionOrders.AsNoTracking().Include(o => o.Recipe).Include(o => o.Lines).ThenInclude(l => l.Item)
                        .FirstOrDefaultAsync(o => o.Id == orderId, ct)
                    ?? throw new FieldNotFoundException("Задание на выпуск не найдено.");
        await ProductionOrderService.RequireOrderViewAsync(db, ctx, order, ct);
        var state = await StateAsync(order, false, ct);
        var open = ProductionRules.Issuable(order.Status);
        var approver = ctx.InWorkshop(order.DepartmentId) && await ProductionRecipeService.IsApproverAsync(db, ctx, ct);
        var produces = ctx.Produces && ctx.InWorkshop(order.DepartmentId);
        var propose = open && await CanProposeAsync(ctx, order, ct);
        var mains = order.Lines.Where(l => l.SubstituteForItemId == null).OrderBy(l => l.LineNo)
            .Select(l => (Line: l, Alternatives: state.Alternatives.Where(a => a.MainItemId == l.ItemId && a.IsActive).ToList()))
            .Where(x => x.Alternatives.Count > 0)
            .Select(x =>
            {
                var l = x.Line;
                var left = ProductionRules.LeftToIssue(l.RequiredQty, l.IssuedQty, l.ReturnedQty);
                var pending = state.Subs.Where(s => s.Status == ProductionSubstitutionStatus.Pending && s.MainItemId == l.ItemId).Sum(s => s.MainQty);
                var available = state.Available.GetValueOrDefault(l.ItemId);
                return new SubstitutionMain(l.ItemId, l.Item!.Name, l.Item.UnitCode, l.RequiredQty, Original(l, state), left, available,
                    Math.Max(0, left - pending - available), pending,
                    x.Alternatives.Select(a => Option(order, state, l, a, null)).OrderByDescending(o => o.SuggestedMain).ThenBy(o => o.AltName, StringComparer.CurrentCulture)
                        .ToList());
            }).ToList();
        var items = state.Subs.Select(s => new SubstitutionView(s.Id, s.AlternativeId, s.MainItemId, s.MainItem!.Name, s.MainItem.UnitCode, s.AltItemId, s.AltItem!.Name,
            s.AltItem.UnitCode, s.Factor, s.MainQty, s.AltQty, s.MainAvailable, s.AltAvailable, s.Status, s.Reason, s.RequestedBy?.FullName ?? "—", s.CreatedAt,
            s.DecidedBy?.FullName, s.DecidedAt, s.DecisionComment,
            open && approver && s.Status == ProductionSubstitutionStatus.Pending && s.RequestedById != ctx.UserId,
            s.Status == ProductionSubstitutionStatus.Pending && (s.RequestedById == ctx.UserId || produces), s.Version)).ToList();
        IReadOnlyList<string> approvers = [];
        if (state.Subs.Any(s => s.Status == ProductionSubstitutionStatus.Pending))
        {
            var ids = await ProductionRecipeService.ApproverIdsAsync(db, null, ct);
            approvers = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => u.FullName).Take(20).ToListAsync(ct);
        }

        return new OrderSubstitutionsView(mains, items, new SubstitutionAbilities(propose, open && approver), approvers);
    }

    /// <summary>
    /// Предложить замену: под блокировкой задания — допустимое количество (доля, лимит, осталось выдать без других предложений), свободная
    /// альтернатива на складе задания; без нехватки основного — только с причиной. Технологам и начальнику производства — уведомление.
    /// </summary>
    public async Task<Guid> ProposeAsync(ProcurementContext ctx, Guid orderId, SubstitutionInput input, CancellationToken ct)
    {
        // Повтор с тем же ключом (двойной клик, повтор сети) — проверка под блокировкой задания: второе предложение не создаётся.
        await using var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct);
        if (input.ClientKey is { } key && await db.ProductionSubstitutions.AsNoTracking().Where(s => s.RequestedById == ctx.UserId && s.ClientKey == key)
                .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct) is { } done)
        {
            return done;
        }

        var order = await LoadOrderAsync(orderId, ct);
        if (!await CanProposeAsync(ctx, order, ct))
        {
            throw new FieldForbiddenException("Замену предлагает мастер цеха задания, ответственный за задание или производство.");
        }

        RequireOpen(order);
        var alternative = input.AlternativeId is { } altId
            ? await db.ProductionRecipeAlternatives.AsNoTracking().Include(a => a.AltItem).Include(a => a.MainItem).FirstOrDefaultAsync(a => a.Id == altId, ct)
            : null;
        if (alternative is null || alternative.RecipeCode != order.Recipe!.Code)
        {
            throw new FieldValidationException("Выберите альтернативу из технологической карты задания.");
        }

        RequireUsable(alternative);
        var main = order.Lines.FirstOrDefault(l => l.ItemId == alternative.MainItemId && l.SubstituteForItemId == null)
                   ?? throw new FieldValidationException($"«{alternative.MainItem!.Name}» нет в задании — заменять нечего.");
        if (!ProductionRules.ValidQuantity(input.MainQty, 3))
        {
            throw new FieldValidationException("Сколько заменить — больше нуля, не больше трёх знаков после запятой.");
        }

        var state = await StateAsync(order, false, ct);
        var option = Option(order, state, main, alternative, null);
        RequireAllowed(main, option, input.MainQty, false);
        var altQty = ProductionSubstitutionMath.AltQty(input.MainQty, option.Factor, ProductionCalc.Counted(alternative.AltItem!.UnitCode));
        RequireFree(alternative, option, altQty, false);
        var reason = Clean(input.Reason, 1000);
        var left = ProductionRules.LeftToIssue(main.RequiredQty, main.IssuedQty, main.ReturnedQty);
        var pending = state.Subs.Where(s => s.Status == ProductionSubstitutionStatus.Pending && s.MainItemId == main.ItemId).Sum(s => s.MainQty);
        var available = state.Available.GetValueOrDefault(main.ItemId);
        if (left - pending - available <= 0 && reason is null)
        {
            throw new FieldValidationException($"«{main.Item!.Name}» на складе хватает — напишите, почему нужна замена.");
        }

        var sub = new ProductionSubstitution
        {
            OrderId = order.Id, AlternativeId = alternative.Id, MainItemId = main.ItemId, AltItemId = alternative.AltItemId, Factor = option.Factor, MainQty = input.MainQty,
            AltQty = altQty, MainAvailable = available, AltAvailable = option.AltAvailable, Reason = reason, RequestedById = ctx.UserId, ClientKey = input.ClientKey,
        };
        db.ProductionSubstitutions.Add(sub);
        var what = Describe(main.Item!.Name, main.Item.UnitCode, input.MainQty, alternative.AltItem.Name, alternative.AltItem.UnitCode, altQty);
        LogOrder(ctx, order.Id, "substitution-requested", $"Предложена замена сырья: {what}", reason);
        foreach (var user in (await ProductionRecipeService.ApproverIdsAsync(db, ctx.UserId, ct)).Take(50))
        {
            notifier.Notify(user, UserNotificationKind.MaterialSubstitution, $"Нужно подтвердить замену сырья: задание {order.Number}", what,
                $"/production/orders/{order.Id}#substitutions");
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return sub.Id;
    }

    /// <summary>
    /// Подтвердить (технолог или начальник производства, не автор): под блокировкой задания заново — альтернатива действует, допустимое
    /// количество и свободная альтернатива; потребность основного уменьшается, альтернативы — добавляется (новая строка «вместо …» или к
    /// своей строке). Автору и мастеру — уведомление; потребности снабжения недели пересчитываются.
    /// </summary>
    public async Task ApproveAsync(ProcurementContext ctx, Guid orderId, Guid id, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await RequireApproverAsync(ctx, ct);
        ProductionOrder order;
        await using (var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct))
        {
            order = await LoadOrderAsync(orderId, ct);
            ProductionOrderService.RequireWorkshop(ctx, order.DepartmentId);
            var sub = await PendingAsync(ctx, order.Id, id, input.Version, ct);
            if (sub.RequestedById == ctx.UserId)
            {
                throw new FieldForbiddenException("Свою замену не подтверждают — её подтверждает другой технолог или начальник производства.");
            }

            RequireOpen(order);
            var alternative = await db.ProductionRecipeAlternatives.AsNoTracking().Include(a => a.AltItem).Include(a => a.MainItem)
                .FirstAsync(a => a.Id == sub.AlternativeId, ct);
            RequireUsable(alternative);
            var main = order.Lines.FirstOrDefault(l => l.ItemId == sub.MainItemId && l.SubstituteForItemId == null)
                       ?? throw new FieldConflictException("Основного сырья замены уже нет в задании.");
            var state = await StateAsync(order, false, ct);
            var option = Option(order, state, main, alternative, sub.Id);
            RequireAllowed(main, option, sub.MainQty, true);
            RequireFree(alternative, option, sub.AltQty, true);
            var share = ProductionSubstitutionMath.Share(sub.MainQty, Original(main, state));
            var norm = decimal.Round(main.NormQty * share * sub.Factor, 6, MidpointRounding.AwayFromZero);
            main.RequiredQty -= sub.MainQty;
            var altLine = order.Lines.FirstOrDefault(l => l.ItemId == sub.AltItemId);
            if (altLine is null)
            {
                // Новая строка — явно в набор: через навигацию отслеживаемого задания EF принял бы её (ключ уже задан) за существующую.
                db.ProductionOrderLines.Add(new ProductionOrderLine
                {
                    OrderId = order.Id, LineNo = order.Lines.Max(l => l.LineNo) + 1, ItemId = sub.AltItemId, NormQty = norm, RequiredQty = sub.AltQty,
                    SubstituteForItemId = sub.MainItemId,
                });
            }
            else
            {
                altLine.RequiredQty += sub.AltQty;
                altLine.NormQty += norm;
            }

            sub.Status = ProductionSubstitutionStatus.Approved;
            sub.DecidedById = ctx.UserId;
            sub.DecidedAt = DateTimeOffset.UtcNow;
            sub.DecisionComment = Clean(input.Comment, 1000);
            order.UpdatedAt = sub.DecidedAt;
            var what = Describe(main.Item!.Name, main.Item.UnitCode, sub.MainQty, alternative.AltItem!.Name, alternative.AltItem.UnitCode, sub.AltQty);
            LogOrder(ctx, order.Id, "substitution-approved",
                $"Замена сырья подтверждена: {what}; потребность «{main.Item.Name}» — {Q(main.RequiredQty)} {main.Item.UnitCode}", sub.DecisionComment);
            foreach (var user in new[] { sub.RequestedById, order.ResponsibleId ?? sub.RequestedById }.Distinct().Where(u => u != ctx.UserId))
            {
                notifier.Notify(user, UserNotificationKind.MaterialSubstitution, $"Замена сырья подтверждена: задание {order.Number}", what,
                    $"/production/orders/{order.Id}#substitutions");
            }

            await SaveAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (order.DayPlanId is not null)
        {
            await needs.RecalculateSafeAsync(ProductionPlanRules.WeekStart(order.PlannedDate), ctx.UserId, ct);
        }
    }

    /// <summary>Отклонить (технолог или начальник производства, не автор) — с причиной; задание не меняется, автору — уведомление.</summary>
    public async Task RejectAsync(ProcurementContext ctx, Guid orderId, Guid id, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await RequireApproverAsync(ctx, ct);
        var comment = Clean(input.Comment, 1000) ?? throw new FieldValidationException("Напишите, почему замена не подходит.");
        await using var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct);
        var order = await LoadOrderAsync(orderId, ct);
        ProductionOrderService.RequireWorkshop(ctx, order.DepartmentId);
        var sub = await PendingAsync(ctx, order.Id, id, input.Version, ct);
        if (sub.RequestedById == ctx.UserId)
        {
            throw new FieldForbiddenException("Свою замену не отклоняют — её можно отозвать.");
        }

        sub.Status = ProductionSubstitutionStatus.Rejected;
        sub.DecidedById = ctx.UserId;
        sub.DecidedAt = DateTimeOffset.UtcNow;
        sub.DecisionComment = comment;
        var what = Describe(sub.MainItem!.Name, sub.MainItem.UnitCode, sub.MainQty, sub.AltItem!.Name, sub.AltItem.UnitCode, sub.AltQty);
        LogOrder(ctx, order.Id, "substitution-rejected", $"Замена сырья отклонена: {what}", comment);
        notifier.Notify(sub.RequestedById, UserNotificationKind.MaterialSubstitution, $"Замена сырья отклонена: задание {order.Number}", $"{what}. {comment}",
            $"/production/orders/{order.Id}#substitutions");
        await SaveAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Отозвать своё предложение (или производство — любое) до решения; задание не меняется.</summary>
    public async Task CancelAsync(ProcurementContext ctx, Guid orderId, Guid id, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await using var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct);
        var order = await LoadOrderAsync(orderId, ct);
        var sub = await PendingAsync(ctx, order.Id, id, input.Version, ct);
        if (sub.RequestedById != ctx.UserId && !(ctx.Produces && ctx.InWorkshop(order.DepartmentId)))
        {
            throw new FieldForbiddenException("Отозвать замену может тот, кто её предложил, или производство.");
        }

        sub.Status = ProductionSubstitutionStatus.Cancelled;
        sub.DecidedById = ctx.UserId;
        sub.DecidedAt = DateTimeOffset.UtcNow;
        sub.DecisionComment = Clean(input.Comment, 1000);
        LogOrder(ctx, order.Id, "substitution-cancelled",
            $"Замена сырья отозвана: {Describe(sub.MainItem!.Name, sub.MainItem.UnitCode, sub.MainQty, sub.AltItem!.Name, sub.AltItem.UnitCode, sub.AltQty)}", sub.DecisionComment);
        await SaveAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Задание закрыли или отменили — неподтверждённые замены снимаются (решать по ним уже нечего). Сохраняет вызывающий.</summary>
    internal static async Task ClosePendingAsync(IAppDbContext db, Guid orderId, string why, CancellationToken ct)
    {
        var pending = await db.ProductionSubstitutions.Where(s => s.OrderId == orderId && s.Status == ProductionSubstitutionStatus.Pending).ToListAsync(ct);
        foreach (var s in pending)
        {
            s.Status = ProductionSubstitutionStatus.Cancelled;
            s.DecidedAt = DateTimeOffset.UtcNow;
            s.DecisionComment = why;
        }
    }

    /// <summary>Подтверждённые замены задания для сверки: доля исходной потребности основного и коэффициент (единицы склада).</summary>
    internal static async Task<IReadOnlyList<SubstitutionShare>> SharesAsync(IAppDbContext db, ProductionOrder order, CancellationToken ct)
    {
        var subs = await db.ProductionSubstitutions.AsNoTracking().Where(s => s.OrderId == order.Id && s.Status == ProductionSubstitutionStatus.Approved)
            .Select(s => new { s.MainItemId, s.AltItemId, s.MainQty, s.Factor }).ToListAsync(ct);
        if (subs.Count == 0)
        {
            return [];
        }

        var required = order.Lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.RequiredQty));
        return subs.GroupBy(s => s.MainItemId).SelectMany(g =>
        {
            var original = required.GetValueOrDefault(g.Key) + g.Sum(s => s.MainQty);
            return g.Select(s => new SubstitutionShare(s.MainItemId, s.AltItemId, ProductionSubstitutionMath.Share(s.MainQty, original), s.Factor));
        }).ToList();
    }

    private async Task<ProductionOrder> LoadOrderAsync(Guid orderId, CancellationToken ct) =>
        await db.ProductionOrders.Include(o => o.Recipe).Include(o => o.Lines).ThenInclude(l => l.Item).FirstOrDefaultAsync(o => o.Id == orderId, ct)
        ?? throw new FieldNotFoundException("Задание на выпуск не найдено.");

    private async Task<ProductionSubstitution> PendingAsync(ProcurementContext ctx, Guid orderId, Guid id, uint? version, CancellationToken ct)
    {
        var sub = await db.ProductionSubstitutions.Include(s => s.MainItem).Include(s => s.AltItem).FirstOrDefaultAsync(s => s.Id == id && s.OrderId == orderId, ct)
                  ?? throw new FieldNotFoundException("Замена не найдена в этом задании.");
        if (sub.Status != ProductionSubstitutionStatus.Pending)
        {
            throw new FieldConflictException($"По замене уже решено: {ProductionSubstitutionMath.Label(sub.Status)}.");
        }

        if (version is { } v && v != sub.Version)
        {
            throw new FieldConflictException("Замену уже изменили в другом окне — обновите страницу.");
        }

        return sub;
    }

    private async Task RequireApproverAsync(ProcurementContext ctx, CancellationToken ct)
    {
        if (!await ProductionRecipeService.IsApproverAsync(db, ctx, ct))
        {
            throw new FieldForbiddenException("Замену сырья подтверждает технолог или начальник производства.");
        }
    }

    private static void RequireOpen(ProductionOrder order)
    {
        if (!ProductionRules.Issuable(order.Status))
        {
            throw new FieldConflictException(order.Status == ProductionOrderStatus.Draft
                ? "Задание ещё не выпущено — замену предлагают по выпущенному заданию."
                : "Задание закрыто или отменено — замены по нему не проводятся.");
        }
    }

    private static void RequireUsable(ProductionRecipeAlternative a)
    {
        if (!a.IsActive)
        {
            throw new FieldConflictException($"Альтернатива «{a.AltItem!.Name}» отключена технологом — замену можно только отклонить.");
        }

        if (!a.AltItem!.IsActive)
        {
            throw new FieldConflictException($"«{a.AltItem.Name}» отключена в каталоге склада.");
        }
    }

    private static void RequireAllowed(ProductionOrderLine main, SubstitutionOption option, decimal mainQty, bool approving)
    {
        if (mainQty > option.AllowedMain)
        {
            var text = option.AllowedMain <= 0
                ? $"«{main.Item!.Name}» сейчас заменить нельзя: допустимое количество по этой альтернативе исчерпано или всё основное уже выдано."
                : $"«{main.Item!.Name}» можно заменить не больше {Q(option.AllowedMain)} {main.Item.UnitCode} — с учётом допустимой доли, лимита на задание, уже выданного и других предложенных замен.";
            throw approving ? new FieldConflictException(text + " Отклоните замену и предложите заново.") : new FieldValidationException(text);
        }
    }

    private static void RequireFree(ProductionRecipeAlternative a, SubstitutionOption option, decimal altQty, bool approving)
    {
        if (altQty > option.AltFree)
        {
            var text = $"«{a.AltItem!.Name}» на складе задания свободно {Q(option.AltFree)} {a.AltItem.UnitCode}, а нужно {Q(altQty)} {a.AltItem.UnitCode}.";
            throw new FieldConflictException(approving ? text + " Подтвердить замену сейчас нельзя." : text);
        }
    }

    private static string Describe(string main, string mainUnit, decimal mainQty, string alt, string altUnit, decimal altQty) =>
        $"{main} {Q(mainQty)} {mainUnit} → {alt} {Q(altQty)} {altUnit}";

    private void LogOrder(ProcurementContext ctx, Guid orderId, string action, string text, string? comment) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionRules.OrderDoc, DocId = orderId, ActorId = ctx.UserId, Action = action, Text = text.Length <= 1000 ? text : text[..999] + "…",
            Comment = comment,
        });

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Задание или замену уже изменили в другом окне — обновите страницу.");
        }
    }

    private static string? Clean(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : throw new FieldValidationException($"Текст — до {max} знаков.");
    }
}
