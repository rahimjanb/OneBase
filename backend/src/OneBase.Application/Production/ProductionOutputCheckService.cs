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

public sealed record OutputCheckAbilities(bool Record, bool Recheck);

public sealed record OutputCheckView(
    Guid Id,
    string Number,
    int Round,
    ProductionOutputCheckStatus Status,
    decimal Quantity,
    string Unit,
    bool? AppearanceOk,
    string? AppearanceNote,
    bool? WeightOk,
    decimal? WeightValue,
    string? WeightNote,
    bool? QualityOk,
    string? QualityNote,
    bool? RecipeOk,
    string? RecipeNote,
    bool? VolumeOk,
    decimal? VolumeQty,
    string? VolumeNote,
    string? Remarks,
    string? CheckedByName,
    DateTimeOffset? CheckedAt,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionComment,
    string? RequestedByName,
    string? RequestComment,
    DateTimeOffset CreatedAt,
    uint Version,
    IReadOnlyList<ProcurementDocumentView> Documents);

/// <summary>Проверка готовой продукции задания: круги (последний — первым), права, можно ли приходовать выход как готовую продукцию.</summary>
public sealed record OrderOutputCheckView(Guid OrderId, string OrderNumber, string Product, IReadOnlyList<OutputCheckView> Rounds, OutputCheckAbilities Can, bool Receivable);

/// <summary>Результаты проверки (форма целиком) и, если нужно, решение: approve, rework, reject; на доработку и отклонение — с комментарием.</summary>
public sealed record OutputCheckInput(
    bool? AppearanceOk = null,
    string? AppearanceNote = null,
    bool? WeightOk = null,
    decimal? WeightValue = null,
    string? WeightNote = null,
    bool? QualityOk = null,
    string? QualityNote = null,
    bool? RecipeOk = null,
    string? RecipeNote = null,
    bool? VolumeOk = null,
    decimal? VolumeQty = null,
    string? VolumeNote = null,
    string? Remarks = null,
    string? Decision = null,
    string? Comment = null,
    uint? Version = null);

public sealed record OutputRecheckInput(string? Comment, uint? Version = null);

public sealed record OutputCheckRow(Guid Id, string Number, int Round, ProductionOutputCheckStatus Status, Guid OrderId, string OrderNumber, string Product, string DepartmentName,
    decimal Quantity, string Unit, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? DecidedByName);

public sealed record OutputCheckSearch(string? Status = "open", string? Search = null, int Page = 1, int PageSize = 50);

/// <summary>Счётчики проверок готовой продукции: ждут проверки (и проверяются), на доработке.</summary>
public sealed record OutputCheckCounts(int Open, int Rework);

/// <summary>
/// Проверка готовой продукции (этап 6Б): заводится закрытием задания на выпуск с выходом больше нуля. Контролёр качества (право «Качество:
/// проверки») или назначенный решать по качеству записывает результаты — внешний вид, вес, качество, соответствие карте, объём, фото,
/// замечания — и решает: одобрено (все пять пунктов соответствуют), на доработку или отклонено (с комментарием). Решение неизменяемо.
/// Выход приходуется на склад как готовая продукция только после одобрения; отклонённая продукция готовой не считается. После доработки
/// производство (мастер цеха, ответственный, «задания на выпуск») отправляет продукцию на повторную проверку — новый круг. Всё — в истории
/// задания; фото — документы снабжения с владельцем output-check.
/// </summary>
public sealed class ProductionOutputCheckService(IAppDbContext db, IProcurementNumbers numbers, UserNotifier notifier)
{
    public const string Doc = "output-check";
    public const string Prefix = "OQC";

    private static readonly ProductionOutputCheckStatus[] OpenStatuses = [ProductionOutputCheckStatus.Pending, ProductionOutputCheckStatus.InProgress];

    /// <summary>Проверяют и решают: контролёр качества (право «Качество: проверки») и назначенные решать по качеству.</summary>
    internal static bool Checks(ProcurementContext ctx) => ctx.Quality || ctx.DecidesQuality;

    private static long OrderKey(Guid orderId) => 0x4F51_4348_0000_0000L ^ BitConverter.ToInt64(orderId.ToByteArray(), 8);

    public static string Label(ProductionOutputCheckStatus status) => status switch
    {
        ProductionOutputCheckStatus.Pending => "Ожидает проверки",
        ProductionOutputCheckStatus.InProgress => "Проверяется",
        ProductionOutputCheckStatus.Approved => "Одобрено",
        ProductionOutputCheckStatus.Rework => "На доработку",
        _ => "Отклонено",
    };

    /// <summary>
    /// Новая проверка задания (в той же записи, что и закрытие или «на повторную проверку»): круг, выход и его единица; контролёрам и
    /// назначенным — уведомление. Номер OQC- — из общего счётчика документов.
    /// </summary>
    internal static async Task<ProductionOutputCheck> OpenAsync(IAppDbContext db, IProcurementNumbers numbers, UserNotifier notifier, ProductionOrder order, string product,
        string unit, int round, Guid? requestedById, string? comment, CancellationToken ct)
    {
        var check = new ProductionOutputCheck
        {
            Number = await numbers.NextAsync(Prefix, ct), OrderId = order.Id, Round = round, Quantity = order.OutputQty ?? 0, Unit = unit, RequestedById = requestedById,
            RequestComment = comment,
        };
        db.ProductionOutputChecks.Add(check);
        var people = (await ProcurementPeople.WithPermissionAsync(db, Permissions.QualityCheck, ct)).Concat(await ProcurementQualityNotices.DecidersAsync(db, ct)).Distinct();
        var title = round == 1 ? $"Готовая продукция ждёт проверки: задание {order.Number}" : $"Продукция после доработки ждёт проверки: задание {order.Number}";
        foreach (var user in people)
        {
            notifier.Notify(user, UserNotificationKind.ProductQuality, title, $"{product} — {ProcurementRules.Quantity(check.Quantity)} {unit}",
                $"/production/orders/{order.Id}#output-check");
        }

        return check;
    }

    /// <summary>Последний круг проверки задания: нет проверки (задание закрыто до этапа 6 или без выхода) — null.</summary>
    internal static Task<ProductionOutputCheckStatus?> LastStatusAsync(IAppDbContext db, Guid orderId, CancellationToken ct) =>
        db.ProductionOutputChecks.AsNoTracking().Where(c => c.OrderId == orderId).OrderByDescending(c => c.Round).Select(c => (ProductionOutputCheckStatus?)c.Status)
            .FirstOrDefaultAsync(ct);

    /// <summary>Можно ли приходовать выход как готовую продукцию: проверки нет (старое задание) или последний круг одобрен.</summary>
    internal static bool Receivable(ProductionOutputCheckStatus? last) => last is null or ProductionOutputCheckStatus.Approved;

    /// <summary>Почему выход нельзя приходовать (для кладовщика).</summary>
    internal static string NotReceivable(ProductionOutputCheckStatus status) => status switch
    {
        ProductionOutputCheckStatus.Rework => "Продукция на доработке — после доработки её отправляют на повторную проверку, приходуют после одобрения.",
        ProductionOutputCheckStatus.Rejected => "Продукция отклонена контролем качества — как готовая на склад не приходуется.",
        _ => "Выход ждёт проверки готовой продукции — приходуется после одобрения контролёром качества.",
    };

    public async Task<OrderOutputCheckView> OrderAsync(ProcurementContext ctx, Guid orderId, CancellationToken ct)
    {
        var order = await db.ProductionOrders.AsNoTracking().Include(o => o.Recipe).FirstOrDefaultAsync(o => o.Id == orderId, ct)
                    ?? throw new FieldNotFoundException("Задание на выпуск не найдено.");
        await RequireSeeAsync(ctx, order, ct);
        var checks = await db.ProductionOutputChecks.AsNoTracking().Where(c => c.OrderId == orderId).OrderByDescending(c => c.Round)
            .Select(c => new
            {
                Check = c, Checked = c.CheckedBy == null ? null : c.CheckedBy.FullName, Decided = c.DecidedBy == null ? null : c.DecidedBy.FullName,
                Requested = c.RequestedBy == null ? null : c.RequestedBy.FullName,
            })
            .ToListAsync(ct);
        var ids = checks.Select(c => c.Check.Id).ToList();
        var docs = (await db.ProcurementDocuments.AsNoTracking().Where(d => d.OwnerType == Doc && ids.Contains(d.OwnerId)).OrderBy(d => d.CreatedAt)
                .Select(d => new { Doc = d, By = d.UploadedBy == null ? null : d.UploadedBy.FullName }).ToListAsync(ct))
            .ToLookup(x => x.Doc.OwnerId, x => new ProcurementDocumentView(x.Doc.Id, x.Doc.FileName, x.Doc.ContentType, x.Doc.SizeBytes, x.By, x.Doc.CreatedAt,
                x.Doc.UploadedById == ctx.UserId || ctx.Manages, x.Doc.Kind));
        var rounds = checks.Select(x =>
        {
            var c = x.Check;
            return new OutputCheckView(c.Id, c.Number, c.Round, c.Status, c.Quantity, c.Unit, c.AppearanceOk, c.AppearanceNote, c.WeightOk, c.WeightValue, c.WeightNote,
                c.QualityOk, c.QualityNote, c.RecipeOk, c.RecipeNote, c.VolumeOk, c.VolumeQty, c.VolumeNote, c.Remarks, x.Checked, c.CheckedAt, x.Decided, c.DecidedAt,
                c.DecisionComment, x.Requested, c.RequestComment, c.CreatedAt, c.Version, docs[c.Id].ToList());
        }).ToList();
        var last = rounds.FirstOrDefault()?.Status;
        var record = last is ProductionOutputCheckStatus.Pending or ProductionOutputCheckStatus.InProgress && Checks(ctx) && ctx.InWorkshop(order.DepartmentId);
        var recheck = last == ProductionOutputCheckStatus.Rework && await CanRecheckAsync(ctx, order, ct);
        return new OrderOutputCheckView(order.Id, order.Number, order.Recipe!.OutputName, rounds, new OutputCheckAbilities(record, recheck), Receivable(last));
    }

    /// <summary>
    /// Записать результаты (и, если указано, решение) под блокировкой задания: решённую проверку не изменить; одобрить — только когда все пять
    /// пунктов соответствуют; на доработку и отклонить — с комментарием. Решение — в историю задания и уведомления производству (одобрено —
    /// и кладовщикам склада задания: выход можно приходовать).
    /// </summary>
    public async Task SaveAsync(ProcurementContext ctx, Guid id, OutputCheckInput input, CancellationToken ct)
    {
        if (!Checks(ctx))
        {
            throw new FieldForbiddenException("Готовую продукцию проверяет контролёр качества или назначенный решать по качеству.");
        }

        var orderId = await db.ProductionOutputChecks.AsNoTracking().Where(c => c.Id == id).Select(c => (Guid?)c.OrderId).FirstOrDefaultAsync(ct)
                      ?? throw new FieldNotFoundException("Проверка готовой продукции не найдена.");
        ProductionOrderService.RequireWorkshop(ctx, await db.ProductionOrders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.DepartmentId).FirstAsync(ct));
        var decision = input.Decision?.Trim().ToLowerInvariant() switch
        {
            null or "" => (ProductionOutputCheckStatus?)null,
            "approve" => ProductionOutputCheckStatus.Approved,
            "rework" => ProductionOutputCheckStatus.Rework,
            "reject" => ProductionOutputCheckStatus.Rejected,
            _ => throw new FieldValidationException("Решение — одобрить, на доработку или отклонить."),
        };
        var comment = Clean(input.Comment, 1000);
        if (decision is ProductionOutputCheckStatus.Rework or ProductionOutputCheckStatus.Rejected && comment is null)
        {
            throw new FieldValidationException(decision == ProductionOutputCheckStatus.Rework ? "Напишите, что доработать." : "Напишите, почему продукция отклонена.");
        }

        var weight = Amount(input.WeightValue, "Вес образца", positive: true);
        var volume = Amount(input.VolumeQty, "Проверенный объём", positive: false);
        await using var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct);
        var check = await db.ProductionOutputChecks.Include(c => c.Order).FirstAsync(c => c.Id == id, ct);
        if (check.Status is not (ProductionOutputCheckStatus.Pending or ProductionOutputCheckStatus.InProgress))
        {
            throw new FieldConflictException($"По проверке уже решено: {Label(check.Status)}.");
        }

        if (input.Version is { } v && v != check.Version)
        {
            throw new FieldConflictException("Проверку уже изменили в другом окне — обновите страницу.");
        }

        check.AppearanceOk = input.AppearanceOk;
        check.AppearanceNote = Clean(input.AppearanceNote, 1000);
        check.WeightOk = input.WeightOk;
        check.WeightValue = weight;
        check.WeightNote = Clean(input.WeightNote, 1000);
        check.QualityOk = input.QualityOk;
        check.QualityNote = Clean(input.QualityNote, 1000);
        check.RecipeOk = input.RecipeOk;
        check.RecipeNote = Clean(input.RecipeNote, 1000);
        check.VolumeOk = input.VolumeOk;
        check.VolumeQty = volume;
        check.VolumeNote = Clean(input.VolumeNote, 1000);
        check.Remarks = Clean(input.Remarks, 2000);
        var marks = new[] { check.AppearanceOk, check.WeightOk, check.QualityOk, check.RecipeOk, check.VolumeOk };
        if (decision == ProductionOutputCheckStatus.Approved && marks.Any(m => m != true))
        {
            throw new FieldValidationException("Одобрить можно, когда внешний вид, вес, качество, соответствие карте и объём отмечены «соответствует».");
        }

        var now = DateTimeOffset.UtcNow;
        check.CheckedById = ctx.UserId;
        check.CheckedAt = now;
        check.UpdatedAt = now;
        var order = check.Order!;
        if (decision is null)
        {
            check.Status = ProductionOutputCheckStatus.InProgress;
            Log(ctx, order.Id, "output-check-results",
                $"Результаты проверки записаны ({check.Number}): соответствует {marks.Count(m => m == true)} из {marks.Length}", check.Remarks);
        }
        else
        {
            check.Status = decision.Value;
            check.DecidedById = ctx.UserId;
            check.DecidedAt = now;
            check.DecisionComment = comment;
            var (text, title) = decision switch
            {
                ProductionOutputCheckStatus.Approved => ($"Готовая продукция одобрена ({check.Number})", $"Продукция одобрена: задание {order.Number}"),
                ProductionOutputCheckStatus.Rework => ($"Готовая продукция отправлена на доработку ({check.Number})", $"Продукция на доработку: задание {order.Number}"),
                _ => ($"Готовая продукция отклонена ({check.Number})", $"Продукция отклонена: задание {order.Number}"),
            };
            Log(ctx, order.Id, "output-check-decided", text, comment);
            // Начальники производства (право «План производства» и руководители отдела) и мастер задания; при одобрении — кладовщики склада.
            var people = (await ProductionPlanService.PlannersAsync(db, ct)).Append(order.ResponsibleId ?? order.CreatedById).ToList();
            if (decision == ProductionOutputCheckStatus.Approved)
            {
                people.AddRange(await KeepersAsync(order.WarehouseId, ct));
            }

            var body = decision == ProductionOutputCheckStatus.Approved
                ? $"Выход {ProcurementRules.Quantity(check.Quantity)} {check.Unit} можно оприходовать на склад." + (comment is null ? "" : $" {comment}")
                : comment;
            foreach (var user in people.Where(u => u != ctx.UserId).Distinct())
            {
                notifier.Notify(user, UserNotificationKind.ProductQuality, title, body, $"/production/orders/{order.Id}#output-check");
            }
        }

        await SaveAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>После доработки — на повторную проверку: новый круг под блокировкой задания (повтор не заведёт второй); комментарий обязателен.</summary>
    public async Task RecheckAsync(ProcurementContext ctx, Guid id, OutputRecheckInput input, CancellationToken ct)
    {
        var comment = Clean(input.Comment, 1000) ?? throw new FieldValidationException("Напишите, что доработали.");
        var orderId = await db.ProductionOutputChecks.AsNoTracking().Where(c => c.Id == id).Select(c => (Guid?)c.OrderId).FirstOrDefaultAsync(ct)
                      ?? throw new FieldNotFoundException("Проверка готовой продукции не найдена.");
        await using var tx = await db.LockedTransactionAsync([OrderKey(orderId)], ct);
        var check = await db.ProductionOutputChecks.AsNoTracking().FirstAsync(c => c.Id == id, ct);
        var order = await db.ProductionOrders.Include(o => o.Recipe).FirstAsync(o => o.Id == orderId, ct);
        if (!await CanRecheckAsync(ctx, order, ct))
        {
            throw new FieldForbiddenException("На повторную проверку отправляет мастер цеха задания, ответственный за задание или производство.");
        }

        var last = await db.ProductionOutputChecks.AsNoTracking().Where(c => c.OrderId == orderId).MaxAsync(c => c.Round, ct);
        if (check.Status != ProductionOutputCheckStatus.Rework || check.Round != last)
        {
            throw new FieldConflictException("На повторную проверку отправляют продукцию, которую последней проверкой вернули на доработку.");
        }

        if (input.Version is { } v && v != check.Version)
        {
            throw new FieldConflictException("Проверку уже изменили в другом окне — обновите страницу.");
        }

        var next = await OpenAsync(db, numbers, notifier, order, order.Recipe!.OutputName, check.Unit, check.Round + 1, ctx.UserId, comment, ct);
        Log(ctx, order.Id, "output-check-recheck", $"Продукция после доработки отправлена на повторную проверку ({next.Number}, круг {next.Round})", comment);
        await SaveAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Очередь для «Качества»: открытые (ждут и проверяются — сначала давние), на доработке (последний круг), решённые, все; поиск по номеру
    /// проверки или задания и продукту.
    /// </summary>
    public async Task<PageResult<OutputCheckRow>> ListAsync(ProcurementContext ctx, OutputCheckSearch s, CancellationToken ct)
    {
        RequireList(ctx);

        var q = Within(db.ProductionOutputChecks.AsNoTracking(), ctx);
        q = s.Status switch
        {
            // На доработке — только последний круг: после «повторной проверки» задание уже в открытых.
            "rework" => q.Where(c => c.Status == ProductionOutputCheckStatus.Rework && !db.ProductionOutputChecks.Any(n => n.OrderId == c.OrderId && n.Round > c.Round)),
            "decided" => q.Where(c => c.Status == ProductionOutputCheckStatus.Approved || c.Status == ProductionOutputCheckStatus.Rejected),
            "all" => q,
            _ => q.Where(c => OpenStatuses.Contains(c.Status)),
        };
        if (s.Search?.Trim().ToLower() is { Length: > 0 } text)
        {
            q = q.Where(c => c.Number.ToLower().Contains(text) || c.Order!.Number.ToLower().Contains(text) || c.Order.Recipe!.OutputName.ToLower().Contains(text));
        }

        var open = s.Status is null or "open";
        var total = await q.CountAsync(ct);
        var size = Math.Clamp(s.PageSize, 1, 200);
        var page = Math.Max(1, s.Page);
        var rows = await (open ? q.OrderBy(c => c.CreatedAt) : q.OrderByDescending(c => c.CreatedAt)).Skip((page - 1) * size).Take(size)
            .Select(c => new OutputCheckRow(c.Id, c.Number, c.Round, c.Status, c.OrderId, c.Order!.Number, c.Order.Recipe!.OutputName, c.Order.Department!.Name, c.Quantity,
                c.Unit, c.CreatedAt, c.DecidedAt, c.DecidedBy == null ? null : c.DecidedBy.FullName))
            .ToListAsync(ct);
        return new PageResult<OutputCheckRow>(rows, total, page, size);
    }

    public async Task<OutputCheckCounts> CountsAsync(ProcurementContext ctx, CancellationToken ct)
    {
        RequireList(ctx);
        var q = Within(db.ProductionOutputChecks, ctx);
        return new OutputCheckCounts(await q.CountAsync(c => OpenStatuses.Contains(c.Status), ct),
            await q.CountAsync(c => c.Status == ProductionOutputCheckStatus.Rework
                                    && !db.ProductionOutputChecks.Any(n => n.OrderId == c.OrderId && n.Round > c.Round), ct));
    }

    /// <summary>Проверки заданий своих цехов (закреплённый за цехами видит только их).</summary>
    private static IQueryable<ProductionOutputCheck> Within(IQueryable<ProductionOutputCheck> q, ProcurementContext ctx)
    {
        if (ctx.Workshops is null)
        {
            return q;
        }

        var shops = ctx.Workshops.ToList();
        return q.Where(c => shops.Contains(c.Order!.DepartmentId));
    }

    private static void RequireList(ProcurementContext ctx)
    {
        if (!ctx.SeesQuality && !ctx.SeesProduction)
        {
            throw new FieldForbiddenException("Проверки готовой продукции видят контроль качества, производство, кладовщик, снабжение и директор.");
        }
    }

    private async Task RequireSeeAsync(ProcurementContext ctx, ProductionOrder order, CancellationToken ct)
    {
        if (!Checks(ctx) || !ctx.InWorkshop(order.DepartmentId))
        {
            await ProductionOrderService.RequireOrderViewAsync(db, ctx, order, ct);
        }
    }

    private async Task<bool> CanRecheckAsync(ProcurementContext ctx, ProductionOrder order, CancellationToken ct) =>
        (ctx.Produces && ctx.InWorkshop(order.DepartmentId)) || order.ResponsibleId == ctx.UserId
        || (await ProductionPlanService.ResolveAccessAsync(db, ctx, ct)).Master(order.DepartmentId);

    /// <summary>Кладовщики склада задания; за складом никто не закреплён — все с правом склада.</summary>
    private async Task<List<Guid>> KeepersAsync(Guid warehouseId, CancellationToken ct)
    {
        var keepers = await db.ProcurementWarehouseKeepers.AsNoTracking().Where(k => k.WarehouseId == warehouseId && k.User!.IsActive).Select(k => k.UserId).ToListAsync(ct);
        return keepers.Count > 0 ? keepers : await ProcurementPeople.WithPermissionAsync(db, Permissions.ProcurementWarehouse, ct);
    }

    private static decimal? Amount(decimal? value, string what, bool positive)
    {
        if (value is not { } x)
        {
            return null;
        }

        if ((positive ? x <= 0 : x < 0) || x > ProductionRules.MaxQuantity || decimal.Round(x, 3) != x)
        {
            throw new FieldValidationException($"{what} — {(positive ? "больше нуля" : "не меньше нуля")}, не больше трёх знаков после запятой.");
        }

        return x;
    }

    private void Log(ProcurementContext ctx, Guid orderId, string action, string text, string? comment) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionRules.OrderDoc, DocId = orderId, ActorId = ctx.UserId, Action = action, Text = text.Length <= 1000 ? text : text[..999] + "…", Comment = comment,
        });

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Проверку уже изменили в другом окне — обновите страницу.");
        }
        catch (DbUpdateException e) when (e.InnerException?.Message.Contains("IX_ProductionOutputChecks_OrderId_Round") == true)
        {
            throw new FieldConflictException("Повторная проверка уже заведена — обновите страницу.");
        }
    }

    private static string? Clean(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : throw new FieldValidationException($"Текст — до {max} знаков.");
    }
}
