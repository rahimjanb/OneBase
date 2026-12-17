using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

public sealed record WasteCategoryView(Guid Id, string Name, string Unit, ProductionWasteBasis Basis, decimal Norm, Guid? ResponsibleId, string? ResponsibleName,
    bool IsActive, string? Comment, uint Version);

/// <summary>Цех в справочнике отходов: категории (действующие первыми) и история изменений нормативов (новые сверху).</summary>
public sealed record WasteWorkshopView(Guid WorkshopId, Guid DepartmentId, string Name, IReadOnlyList<WasteCategoryView> Categories,
    IReadOnlyList<ProcurementEventView> History);

/// <summary>Факт смены по категории для журнала: закрытые и утверждённые смены видимых цехов.</summary>
public sealed record WasteJournalRow(Guid ShiftId, string ShiftNumber, DateOnly ShiftDate, int ShiftNo, Guid DepartmentId, string DepartmentName, string Product,
    string Category, string Unit, decimal Quantity, decimal? AllowedQty, ProductionWasteBasis Basis, decimal Norm, bool Exceeded, string? Reason, string? ResponsibleName,
    ProductionShiftStatus ShiftStatus);

public sealed record WasteDirectory(IReadOnlyList<WasteWorkshopView> Workshops, IReadOnlyList<PlanPerson> People, bool CanEdit, IReadOnlyList<string> Units,
    IReadOnlyList<WasteJournalRow> Journal, DateOnly From, DateOnly To);

/// <summary>Категория из формы: цех (отдел), название, единица, как задана норма, норматив, ответственный, действует, почему меняется, версия.</summary>
public sealed record WasteCategoryInput(Guid? DepartmentId, string? Name, string? Unit, ProductionWasteBasis Basis, decimal Norm, Guid? ResponsibleId, bool IsActive = true,
    string? Comment = null, uint? Version = null);

/// <summary>Отходы смены из формы: категория, количество (пусто — не внесено), причина или объяснение превышения.</summary>
public sealed record ProductionShiftWasteInput(Guid CategoryId, decimal? Quantity, string? Reason);

/// <summary>Строка отходов в смене: категория и норматив цеха, внесённое количество, допустимое (пусто — не сравнить), превышение, причина.</summary>
public sealed record ShiftWasteRow(Guid CategoryId, string Name, string Unit, ProductionWasteBasis Basis, decimal Norm, string? ResponsibleName, bool IsActive,
    decimal? Quantity, decimal? AllowedQty, bool Exceeded, string? Reason);

/// <summary>Отходы смены: строки по категориям цеха, единица выпуска и масса штуки (для расчёта нормы в процентах на клиенте).</summary>
public sealed record ShiftWasteView(IReadOnlyList<ShiftWasteRow> Rows, string OutputUnit, decimal? PieceKg);

/// <summary>Правила отходов (чистые функции — проверяются тестами, повторены на клиенте): перевод выпуска в единицу категории, допустимое, превышение.</summary>
public static class ProductionWasteRules
{
    public static readonly IReadOnlyList<string> Units = ["кг", "г", "т", "л", "шт", "м"];

    private static string Unit(string? unit) => (unit ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Количество в килограммах для единиц массы (кг, г, т); другие единицы в массу не переводятся.</summary>
    public static decimal? Kg(decimal quantity, string unit) => Unit(unit) switch
    {
        "кг" => quantity,
        "г" => quantity / 1000,
        "т" => quantity * 1000,
        _ => null,
    };

    /// <summary>Годный выпуск в единице категории: та же единица — как есть; масса — через кг; штуки — через массу штуки техкарты.</summary>
    public static decimal? OutputIn(string unit, decimal? goodOutput, string outputUnit, decimal? pieceKg)
    {
        if (goodOutput is not { } output)
        {
            return null;
        }

        if (Unit(unit) == Unit(outputUnit))
        {
            return output;
        }

        var kg = Unit(outputUnit) == "шт" ? pieceKg is > 0 ? output * pieceKg : null : Kg(output, outputUnit);
        return kg is not { } k ? null : Unit(unit) switch
        {
            "кг" => k,
            "г" => k * 1000,
            "т" => k / 1000,
            _ => null,
        };
    }

    /// <summary>Допустимое количество: на смену — норматив; процент — от выпуска в единице категории (до 0,001). Пусто — не сравнить.</summary>
    public static decimal? Allowed(ProductionWasteBasis basis, decimal norm, string unit, decimal? goodOutput, string outputUnit, decimal? pieceKg) =>
        basis == ProductionWasteBasis.PerShift ? norm
        : OutputIn(unit, goodOutput, outputUnit, pieceKg) is { } output ? decimal.Round(output * norm / 100, 3) : null;

    public static bool Exceeded(decimal quantity, decimal? allowed) => allowed is { } a && quantity > a;

    /// <summary>Норматив словами: «2 % от годного выпуска», «15 кг на смену».</summary>
    public static string NormText(ProductionWasteBasis basis, decimal norm, string unit) =>
        basis == ProductionWasteBasis.Percent ? $"{ProcurementRules.Quantity(norm)} % от годного выпуска" : $"{ProcurementRules.Quantity(norm)} {unit} на смену";
}

/// <summary>
/// Отходы по цехам (этап 8): у каждого цеха свои категории, единицы, нормативы и ответственные; мастер вносит факт в смене (вместе с её
/// автосохранением), при превышении — предупреждение, обязательное объяснение и уведомление начальнику производства. Нормативы меняют
/// начальник производства и пользователь с правом «Производство: нормативы отходов»; история изменений — в журнале цеха.
/// </summary>
public sealed class ProductionWasteService(IAppDbContext db, TimeProvider clock)
{
    public const string WasteDoc = "production_waste";
    private const int JournalDays = 31;
    internal const string EditDenied = "Нормативы отходов меняет начальник производства или пользователь с правом «Производство: нормативы отходов».";

    private static bool Edits(ProcurementContext ctx, ProductionPlanService.PlanAccess access) =>
        access.Planner || ctx.Permissions.Contains(Permissions.ProductionWasteNorms);

    private static string? Clean(string? text, int max)
    {
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
    }

    // ---------- Справочник: категории, нормативы, история, журнал ----------

    public async Task<WasteDirectory> DirectoryAsync(ProcurementContext ctx, DateOnly? from, DateOnly? to, bool exceededOnly, CancellationToken ct)
    {
        var access = await ProductionPlanService.ResolveAccessAsync(db, ctx, ct);
        var edits = Edits(ctx, access);
        if (!edits && !access.SeesAny)
        {
            throw new FieldForbiddenException("Отходы цехов видят производство, начальник производства, мастера и сотрудники цехов.");
        }

        var shops = await db.ProductionWorkshops.AsNoTracking().Where(w => w.IsActive).Select(w => new { w.Id, w.DepartmentId, w.Department!.Name }).ToListAsync(ct);
        shops = shops.Where(w => (edits && ctx.InWorkshop(w.DepartmentId)) || access.Sees(w.DepartmentId)).OrderBy(w => w.Name, StringComparer.CurrentCulture).ToList();
        var ids = shops.Select(w => w.Id).ToList();
        var categories = await db.ProductionWasteCategories.AsNoTracking().Where(c => ids.Contains(c.WorkshopId))
            .Select(c => new { c.WorkshopId, View = new WasteCategoryView(c.Id, c.Name, c.Unit, c.Basis, c.Norm, c.ResponsibleId, c.Responsible == null ? null : c.Responsible.FullName,
                c.IsActive, c.Comment, c.Version) })
            .ToListAsync(ct);
        var history = await db.ProcurementAuditLogs.AsNoTracking().Where(e => e.DocType == WasteDoc && ids.Contains(e.DocId)).OrderByDescending(e => e.CreatedAt).Take(300)
            .Select(e => new { e.DocId, View = new ProcurementEventView(e.Id, e.Action, e.Text, e.Actor == null ? "Система" : e.Actor.FullName, e.FromStatus, e.ToStatus, e.Comment,
                e.CreatedAt) })
            .ToListAsync(ct);
        var workshops = shops.Select(w => new WasteWorkshopView(w.Id, w.DepartmentId, w.Name,
            categories.Where(c => c.WorkshopId == w.Id).Select(c => c.View).OrderBy(c => !c.IsActive).ThenBy(c => c.Name, StringComparer.CurrentCulture).ToList(),
            history.Where(h => h.DocId == w.Id).Select(h => h.View).ToList())).ToList();

        var end = to ?? ProcurementBatchRules.Today(clock);
        var start = from ?? end.AddDays(-(JournalDays - 1));
        if (start > end || end.DayNumber - start.DayNumber > 366)
        {
            throw new FieldValidationException("Период журнала — не больше года, начало не позже конца.");
        }

        var departments = shops.Select(w => w.DepartmentId).ToList();
        var journal = await db.ProductionShiftWastes.AsNoTracking()
            .Where(x => departments.Contains(x.Shift!.Order!.DepartmentId) && x.Shift.ShiftDate >= start && x.Shift.ShiftDate <= end
                        && (x.Shift.Status == ProductionShiftStatus.Closed || x.Shift.Status == ProductionShiftStatus.Approved) && (!exceededOnly || x.Exceeded))
            .OrderByDescending(x => x.Shift!.ShiftDate).ThenByDescending(x => x.Shift!.ShiftNo).ThenBy(x => x.CategoryName).Take(300)
            .Select(x => new WasteJournalRow(x.ShiftId, x.Shift!.Number, x.Shift.ShiftDate, x.Shift.ShiftNo, x.Shift.Order!.DepartmentId, x.Shift.Order.Department!.Name,
                x.Shift.Order.Recipe!.Name, x.CategoryName, x.Unit, x.Quantity, x.AllowedQty, x.Basis, x.Norm, x.Exceeded, x.Reason,
                x.Responsible == null ? null : x.Responsible.FullName, x.Shift.Status))
            .ToListAsync(ct);
        return new WasteDirectory(workshops, edits ? await PeopleAsync(departments, ct) : [], edits, ProductionWasteRules.Units, journal, start, end);
    }

    /// <summary>Кого назначить ответственным: сотрудники цехов, мастера цехов и начальники производства (активные).</summary>
    private async Task<IReadOnlyList<PlanPerson>> PeopleAsync(IReadOnlyList<Guid> departments, CancellationToken ct)
    {
        var planners = await ProductionPlanService.PlannersAsync(db, ct);
        return await db.Users.AsNoTracking()
            .Where(u => u.IsActive && ((u.DepartmentId != null && departments.Contains(u.DepartmentId.Value)) || planners.Contains(u.Id)
                                       || db.ProductionWorkshopMembers.Any(m => m.UserId == u.Id)))
            .OrderBy(u => u.FullName).Select(u => new PlanPerson(u.Id, u.FullName)).ToListAsync(ct);
    }

    /// <summary>Добавить категорию (id пусто) или изменить: проверки, уникальное название в цехе, запись в историю цеха — что было и что стало.</summary>
    public async Task<Guid> SaveCategoryAsync(ProcurementContext ctx, Guid? id, WasteCategoryInput input, CancellationToken ct)
    {
        var access = await ProductionPlanService.ResolveAccessAsync(db, ctx, ct);
        if (!Edits(ctx, access))
        {
            throw new FieldForbiddenException(EditDenied);
        }

        var name = Clean(input.Name, 120) ?? throw new FieldValidationException("Назовите категорию отходов.");
        var unit = Clean(input.Unit, 16)?.ToLowerInvariant() ?? string.Empty;
        if (!ProductionWasteRules.Units.Contains(unit))
        {
            throw new FieldValidationException($"Единица отходов — одна из: {string.Join(", ", ProductionWasteRules.Units)}.");
        }

        if (input.Norm < 0 || input.Norm > ProductionRules.MaxQuantity || decimal.Round(input.Norm, 3) != input.Norm
            || (input.Basis == ProductionWasteBasis.Percent && input.Norm > 100))
        {
            throw new FieldValidationException(input.Basis == ProductionWasteBasis.Percent
                ? "Норматив в процентах — от 0 до 100, до трёх знаков после запятой."
                : "Норматив на смену — не меньше нуля, до трёх знаков после запятой.");
        }

        string? responsibleName = null;
        if (input.ResponsibleId is { } rid)
        {
            responsibleName = await db.Users.AsNoTracking().Where(u => u.Id == rid && u.IsActive).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                              ?? throw new FieldValidationException("Ответственный не найден или отключён.");
        }

        var comment = Clean(input.Comment, 1000);
        ProductionWasteCategory category;
        if (id is null)
        {
            var shop = await db.ProductionWorkshops.AsNoTracking().FirstOrDefaultAsync(w => w.DepartmentId == input.DepartmentId && w.IsActive, ct)
                       ?? throw new FieldValidationException("Цех не найден — сначала добавьте его в «Настройки → Отделы → Производство → Цехи».");
            ProductionOrderService.RequireWorkshop(ctx, shop.DepartmentId);
            category = new ProductionWasteCategory { WorkshopId = shop.Id };
            db.ProductionWasteCategories.Add(category);
        }
        else
        {
            category = await db.ProductionWasteCategories.Include(c => c.Responsible).Include(c => c.Workshop).FirstOrDefaultAsync(c => c.Id == id, ct)
                       ?? throw new FieldNotFoundException("Категория отходов не найдена.");
            ProductionOrderService.RequireWorkshop(ctx, category.Workshop!.DepartmentId);
            if (input.Version is { } v && v != category.Version)
            {
                throw new FieldConflictException("Категорию уже изменили в другом окне — обновите страницу.");
            }
        }

        var lower = name.ToLower();
        if (await db.ProductionWasteCategories.AnyAsync(c => c.WorkshopId == category.WorkshopId && c.Id != category.Id && c.Name.ToLower() == lower, ct))
        {
            throw new FieldValidationException($"В цехе уже есть категория «{name}».");
        }

        var newNorm = ProductionWasteRules.NormText(input.Basis, input.Norm, unit);
        string text;
        string action;
        if (id is null)
        {
            action = "waste-category-added";
            text = $"Категория отходов «{name}»: норматив {newNorm}{(responsibleName is null ? "" : $", ответственный {responsibleName}")}";
        }
        else
        {
            var changes = new List<string>();
            if (category.Name != name)
            {
                changes.Add($"название «{category.Name}» → «{name}»");
            }

            var oldNorm = ProductionWasteRules.NormText(category.Basis, category.Norm, category.Unit);
            if (oldNorm != newNorm)
            {
                changes.Add($"норматив {oldNorm} → {newNorm}");
            }

            if (category.ResponsibleId != input.ResponsibleId)
            {
                changes.Add($"ответственный {category.Responsible?.FullName ?? "не назначен"} → {responsibleName ?? "не назначен"}");
            }

            if (category.IsActive != input.IsActive)
            {
                changes.Add(input.IsActive ? "снова действует" : "выключена");
            }

            if (changes.Count == 0 && Clean(category.Comment, 1000) == comment)
            {
                return category.Id;
            }

            action = "waste-category-changed";
            text = changes.Count == 0 ? $"Категория отходов «{name}»: изменён комментарий" : $"Категория отходов «{name}» изменена: {string.Join("; ", changes)}";
        }

        category.Name = name;
        category.Unit = unit;
        category.Basis = input.Basis;
        category.Norm = input.Norm;
        category.ResponsibleId = input.ResponsibleId;
        category.IsActive = input.IsActive;
        category.Comment = comment;
        category.UpdatedAt = DateTimeOffset.UtcNow;
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = WasteDoc, DocId = category.WorkshopId, ActorId = ctx.UserId, Action = action, Text = text.Length <= 1000 ? text : text[..999] + "…", Comment = comment,
        });
        await db.SaveChangesAsync(ct);
        return category.Id;
    }

    // ---------- Смена: ввод, проверки, запись при закрытии ----------

    /// <summary>Категории цеха смены (действующие и уже внесённые) с фактом смены; у цеха без категорий — пусто (вводится общий вес отходов).</summary>
    internal static async Task<ShiftWasteView?> ShiftAsync(IAppDbContext db, ProductionShift shift, ProductionRecipe recipe, CancellationToken ct)
    {
        var departmentId = shift.Order!.DepartmentId;
        var categories = await db.ProductionWasteCategories.AsNoTracking().Where(c => c.Workshop!.DepartmentId == departmentId && c.Workshop.IsActive)
            .Select(c => new { c.Id, c.Name, c.Unit, c.Basis, c.Norm, c.IsActive, Responsible = c.Responsible == null ? null : c.Responsible.FullName })
            .ToListAsync(ct);
        var rows = shift.Wastes.ToDictionary(w => w.CategoryId);
        var closed = shift.Status != ProductionShiftStatus.Draft;
        var result = categories.Where(c => c.IsActive || rows.ContainsKey(c.Id))
            .Select(c =>
            {
                rows.TryGetValue(c.Id, out var row);
                // Закрытая смена показывает норматив на момент закрытия; черновик — действующий норматив цеха.
                var (unit, basis, norm) = closed && row is not null ? (row.Unit, row.Basis, row.Norm) : (c.Unit, c.Basis, c.Norm);
                var allowed = closed && row is not null ? row.AllowedQty : ProductionWasteRules.Allowed(basis, norm, unit, shift.GoodOutput, recipe.OutputUnit, recipe.PieceKg);
                return new ShiftWasteRow(c.Id, closed && row is not null ? row.CategoryName : c.Name, unit, basis, norm, c.Responsible, c.IsActive, row?.Quantity, allowed,
                    row is not null && ProductionWasteRules.Exceeded(row.Quantity, allowed), row?.Reason);
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList();
        return result.Count == 0 ? null : new ShiftWasteView(result, recipe.OutputUnit, recipe.PieceKg);
    }

    /// <summary>Чего не хватает по отходам перед закрытием: факт по каждой действующей категории и объяснение превышения.</summary>
    internal static IReadOnlyList<string> Problems(ShiftWasteView? view)
    {
        var problems = new List<string>();
        foreach (var row in view?.Rows ?? [])
        {
            if (row.Quantity is null && row.IsActive)
            {
                problems.Add($"Отходы: внесите «{row.Name}», {row.Unit} (0 — если не было).");
            }
            else if (row.Exceeded && string.IsNullOrWhiteSpace(row.Reason))
            {
                problems.Add($"Отходы: «{row.Name}» выше нормы — объясните превышение.");
            }
        }

        return problems;
    }

    /// <summary>
    /// Ввод отходов смены (в её автосохранении): строки только по категориям цеха смены; пусто — строка убирается. Норматив и допустимое — по
    /// действующему нормативу и текущему годному выходу. Общий вес отходов смены — сумма категорий в единицах массы.
    /// </summary>
    internal static async Task ApplyAsync(IAppDbContext db, ProductionShift shift, ProductionRecipe recipe, IReadOnlyList<ProductionShiftWasteInput> input, Guid userId,
        CancellationToken ct)
    {
        if (input.Select(x => x.CategoryId).Distinct().Count() != input.Count)
        {
            throw new FieldValidationException("Отходы: одна строка на категорию.");
        }

        var departmentId = shift.Order!.DepartmentId;
        var categories = await db.ProductionWasteCategories.AsNoTracking().Where(c => c.Workshop!.DepartmentId == departmentId).ToDictionaryAsync(c => c.Id, ct);
        foreach (var x in input)
        {
            if (!categories.TryGetValue(x.CategoryId, out var c) || (!c.IsActive && shift.Wastes.All(w => w.CategoryId != c.Id)))
            {
                throw new FieldValidationException("Отходы: такой категории нет в цехе смены — обновите страницу.");
            }

            if (x.Quantity is { } q && (q < 0 || q > ProductionRules.MaxQuantity || decimal.Round(q, 3) != q))
            {
                throw new FieldValidationException($"Отходы «{c.Name}»: количество не меньше нуля, с точностью до трёх знаков после запятой.");
            }
        }

        foreach (var row in shift.Wastes.Where(w => input.All(x => x.CategoryId != w.CategoryId || x.Quantity is null)).ToList())
        {
            shift.Wastes.Remove(row);
            db.ProductionShiftWastes.Remove(row);
        }

        foreach (var x in input.Where(x => x.Quantity is not null))
        {
            var c = categories[x.CategoryId];
            var row = shift.Wastes.FirstOrDefault(w => w.CategoryId == c.Id);
            if (row is null)
            {
                row = new ProductionShiftWaste { ShiftId = shift.Id, CategoryId = c.Id };
                shift.Wastes.Add(row);
                db.ProductionShiftWastes.Add(row);
            }

            Snapshot(row, c, shift, recipe);
            row.Quantity = x.Quantity!.Value;
            row.Exceeded = ProductionWasteRules.Exceeded(row.Quantity, row.AllowedQty);
            row.Reason = Clean(x.Reason, 1000);
            row.RecordedById = userId;
            row.ResponsibleId = shift.SupervisorId ?? userId;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }

        if (categories.Values.Any(c => c.IsActive))
        {
            shift.WasteKg = shift.Wastes.Count == 0 ? null : shift.Wastes.Sum(w => ProductionWasteRules.Kg(w.Quantity, w.Unit) ?? 0);
        }
    }

    private static void Snapshot(ProductionShiftWaste row, ProductionWasteCategory c, ProductionShift shift, ProductionRecipe recipe)
    {
        row.CategoryName = c.Name;
        row.Unit = c.Unit;
        row.Basis = c.Basis;
        row.Norm = c.Norm;
        row.AllowedQty = ProductionWasteRules.Allowed(c.Basis, c.Norm, c.Unit, shift.GoodOutput, recipe.OutputUnit, recipe.PieceKg);
    }

    /// <summary>
    /// При закрытии (в той же транзакции): норматив и допустимое — по действующему нормативу и итоговому выходу; превышения — в историю смены с
    /// объяснением, начальнику производства и ответственному за категорию — уведомление.
    /// </summary>
    internal static async Task RecordAsync(IAppDbContext db, UserNotifier notifier, ProductionShift shift, ProductionRecipe recipe, Guid userId, CancellationToken ct)
    {
        if (shift.Wastes.Count == 0)
        {
            return;
        }

        var ids = shift.Wastes.Select(w => w.CategoryId).ToList();
        var categories = await db.ProductionWasteCategories.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var over = new List<(ProductionShiftWaste Row, Guid? Responsible)>();
        foreach (var row in shift.Wastes)
        {
            var c = categories[row.CategoryId];
            Snapshot(row, c, shift, recipe);
            row.Exceeded = ProductionWasteRules.Exceeded(row.Quantity, row.AllowedQty);
            row.ResponsibleId = shift.SupervisorId ?? userId;
            if (row.Exceeded)
            {
                over.Add((row, c.ResponsibleId));
                ProductionEvaporationService.Log(db, userId, shift.Id, "waste-exceeded",
                    $"Отходы выше нормы: «{row.CategoryName}» {ProcurementRules.Quantity(row.Quantity)} {row.Unit} при норме {ProcurementRules.Quantity(row.AllowedQty!.Value)} {row.Unit} "
                    + $"({ProductionWasteRules.NormText(row.Basis, row.Norm, row.Unit)})", row.Reason);
            }
        }

        if (over.Count == 0)
        {
            return;
        }

        var body = string.Join("; ", over.Select(o =>
            $"«{o.Row.CategoryName}»: {ProcurementRules.Quantity(o.Row.Quantity)} {o.Row.Unit} при норме {ProcurementRules.Quantity(o.Row.AllowedQty!.Value)} {o.Row.Unit}"));
        var recipients = (await ProductionPlanService.PlannersAsync(db, ct)).Concat(over.Select(o => o.Responsible).OfType<Guid>());
        foreach (var user in recipients.Where(u => u != userId).Distinct())
        {
            notifier.Notify(user, UserNotificationKind.ProductionWaste, $"Отходы выше нормы: смена {shift.Number}", body, $"/production/shifts/{shift.Id}#waste");
        }
    }
}
