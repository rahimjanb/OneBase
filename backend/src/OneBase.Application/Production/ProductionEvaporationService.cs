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

/// <summary>Норматив испарения этапа выпечки: норма, % от массы до, и допуск (мин. и макс.; пусто — не задан).</summary>
public sealed record EvaporationNorm(decimal Percent, decimal? MinPercent, decimal? MaxPercent);

/// <summary>
/// Испарение этапа выпечки в смене: масса до и после, факт (кг и %), норматив и допуск, отклонение (факт − норма, п.п.), вне допуска ли,
/// причина и комментарий, ответственный, статус подтверждения (пусто — смена во вводе, ещё не записано) и решение.
/// </summary>
public sealed record EvaporationRow(Guid? Id, int StageNo, string StageName, decimal? InputKg, decimal? OutputKg, decimal? ActualKg, decimal? ActualPercent,
    decimal NormPercent, decimal? MinPercent, decimal? MaxPercent, decimal? DeviationPercent, bool OutOfRange, string? Reason, string? Comment, string? ResponsibleName,
    ProductionEvaporationStatus? Status, string? RecordedByName, DateTimeOffset? RecordedAt, string? DecidedByName, DateTimeOffset? DecidedAt, string? DecisionComment,
    uint Version);

/// <summary>Вносит ли пользователь массы выпечки в этой смене и подтверждает ли испарение.</summary>
public sealed record EvaporationAbilities(bool Enter, bool Confirm);

public sealed record ShiftEvaporationView(Guid ShiftId, string ShiftNumber, ProductionShiftStatus ShiftStatus, IReadOnlyList<EvaporationRow> Rows, EvaporationAbilities Can,
    IReadOnlyList<string> Confirmers, IReadOnlyList<ProcurementEventView> History);

public sealed record EvaporationDecisionInput(string? Comment = null, uint? Version = null);

/// <summary>Строка списка «Испарение» для подтверждающих: смена, цех, продукт, этап, факт, норма, отклонение, статус.</summary>
public sealed record EvaporationListRow(Guid Id, Guid ShiftId, string ShiftNumber, DateOnly ShiftDate, int ShiftNo, string DepartmentName, string Product, string StageName,
    decimal ActualPercent, decimal ActualKg, decimal NormPercent, decimal? MinPercent, decimal? MaxPercent, decimal DeviationPercent, bool OutOfRange, string? Reason,
    string? ResponsibleName, ProductionEvaporationStatus Status, DateTimeOffset RecordedAt);

public sealed record EvaporationList(IReadOnlyList<EvaporationListRow> Items, int Pending, bool Confirms);

/// <summary>
/// Учёт испарения (этап 7 модуля производства). Норматив — в техкарте: на этапе выпечки испарение = 100 % − нормативный выход этапа, допуск —
/// из допуска выхода (отдельного поля нет — иначе две нормы одного и того же). Факт — масса до и после выпечки в смене; вносят оператор,
/// начальник производства или мастер смены с правом «Производство: ввод испарения». При закрытии смены испарение записывается снимком
/// (ответственный — мастер смены) и ждёт подтверждения начальника производства или уполномоченного технолога (право «Производство:
/// подтверждение испарения»); вне допуска — уведомление подтверждающим. Подтвердить или вернуть на уточнение (с причиной) — в истории смены.
/// </summary>
public sealed class ProductionEvaporationService(IAppDbContext db, UserNotifier notifier)
{
    public const string EnterDenied =
        "Массу до и после выпечки и причину отклонения испарения вносят оператор, начальник производства или мастер смены с правом «Производство: ввод испарения».";

    private const string ConfirmDenied = "Испарение подтверждает начальник производства или уполномоченный технолог (право «Производство: подтверждение испарения»).";

    public static EvaporationNorm Norm(ShiftStageInfo stage) => Norm(stage.YieldPercent, stage.YieldMinPercent, stage.YieldMaxPercent);

    /// <summary>Норматив испарения из выхода этапа выпечки: норма = 100 − выход; минимум испарения — от максимального выхода, максимум — от минимального.</summary>
    public static EvaporationNorm Norm(decimal yieldPercent, decimal? yieldMin, decimal? yieldMax) =>
        new(100 - yieldPercent, yieldMax is { } max ? 100 - max : null, yieldMin is { } min ? 100 - min : null);

    /// <summary>Вносит массы выпечки: оператор, начальник производства или мастер с правом «ввод испарения».</summary>
    public static bool Enters(ProcurementContext ctx, bool planner) => ctx.Operates || planner || ctx.Permissions.Contains(Permissions.ProductionEvaporation);

    /// <summary>Подтверждает испарение: начальник производства или уполномоченный технолог.</summary>
    public static bool Confirms(ProcurementContext ctx, bool planner) => planner || ctx.Permissions.Contains(Permissions.ProductionEvaporationConfirm);

    /// <summary>Этапы выпечки смены: этап техкарты, строка смены, расчёт (есть обе массы — иначе пусто).</summary>
    internal static IEnumerable<(ShiftStageInfo Stage, ProductionShiftStage? Row, BakeResult? Bake)> Baking(IReadOnlyList<ShiftStageInfo> template, ProductionShift s) =>
        template.Where(t => t.Kind == ProductionStageKind.Baking).Select(t =>
        {
            var row = s.Stages.FirstOrDefault(x => x.StageNo == t.No);
            var bake = row is { InputKg: > 0, OutputKg: >= 0 }
                ? ProductionCalc.Bake(row.InputKg.Value, row.OutputKg.Value, t.YieldPercent, t.YieldMinPercent, t.YieldMaxPercent)
                : null;
            return (t, row, bake);
        });

    /// <summary>Текст для истории: «11,8 % (23,6 кг) при норме 12 % (допуск 10–13 %), отклонение −0,2 п.п.» (вне допуска — с пометкой).</summary>
    public static string Describe(decimal actualPercent, decimal actualKg, EvaporationNorm norm, decimal deviation) =>
        $"{P(actualPercent)} % ({ProcurementRules.Quantity(actualKg)} кг) при норме {P(norm.Percent)} %{Range(norm)}, отклонение {Signed(deviation)} п.п.";

    private static string Range(EvaporationNorm n) => (n.MinPercent, n.MaxPercent) switch
    {
        ({ } min, { } max) => $" (допуск {P(min)}–{P(max)} %)",
        ({ } min, null) => $" (не меньше {P(min)} %)",
        (null, { } max) => $" (не больше {P(max)} %)",
        _ => "",
    };

    private static string P(decimal value) => ProcurementRules.Quantity(decimal.Round(value, 2));

    private static string Signed(decimal value) => value > 0 ? $"+{P(value)}" : value < 0 ? $"−{P(-value)}" : "0";

    internal static void Log(IAppDbContext db, Guid? actor, Guid shiftId, string action, string text, string? comment = null) =>
        db.ProcurementAuditLogs.Add(new ProcurementAuditLog
        {
            DocType = ProductionShiftService.ShiftDoc, DocId = shiftId, ActorId = actor, Action = action,
            Text = text.Length <= 1000 ? text : text[..999] + "…", Comment = comment,
        });

    /// <summary>Подтверждающие: начальники производства и уполномоченные технологи (по роли в базе, без администратора).</summary>
    internal static async Task<List<Guid>> ConfirmersAsync(IAppDbContext db, bool withPlanners, CancellationToken ct)
    {
        var technologists = await db.ActiveUsersWithAsync(Permissions.ProductionEvaporationConfirm, ct, withoutAdmin: true);
        return (withPlanners ? technologists.Concat(await ProductionPlanService.PlannersAsync(db, ct)) : technologists).Distinct().ToList();
    }

    /// <summary>
    /// Записать испарение закрываемой смены (в той же транзакции): по каждому этапу выпечки с массами — снимок. Неизменённое подтверждённое
    /// или ждущее остаётся как было; новое, изменённое или возвращённое на уточнение — снова «ждёт подтверждения». Вне допуска — уведомление
    /// начальникам производства и уполномоченным технологам, в допуске — только технологам.
    /// </summary>
    internal static async Task RecordAsync(IAppDbContext db, UserNotifier notifier, ProductionShift shift, IReadOnlyList<ShiftStageInfo> template, Guid userId,
        DateTimeOffset now, CancellationToken ct)
    {
        var existing = await db.ProductionEvaporations.Where(e => e.ShiftId == shift.Id).ToListAsync(ct);
        var recorded = new List<ProductionEvaporation>();
        foreach (var (stage, row, bake) in Baking(template, shift))
        {
            if (bake is null || row is null)
            {
                continue;
            }

            var norm = Norm(stage);
            var deviation = bake.LossPercent - norm.Percent;
            var e = existing.FirstOrDefault(x => x.StageNo == stage.No);
            var same = e is not null && e.InputKg == bake.InputKg && e.OutputKg == bake.OutputKg && e.NormPercent == norm.Percent && e.MinPercent == norm.MinPercent
                       && e.MaxPercent == norm.MaxPercent && e.Reason == row.Reason && e.Comment == row.Comment;
            if (same && e!.Status != ProductionEvaporationStatus.Returned)
            {
                continue;
            }

            if (e is null)
            {
                e = new ProductionEvaporation { ShiftId = shift.Id, StageNo = stage.No, StageName = stage.Name };
                db.ProductionEvaporations.Add(e);
            }

            var was = e.Status;
            e.StageName = stage.Name;
            e.InputKg = bake.InputKg;
            e.OutputKg = bake.OutputKg;
            e.ActualKg = bake.LossKg;
            e.ActualPercent = bake.LossPercent;
            e.NormPercent = norm.Percent;
            e.MinPercent = norm.MinPercent;
            e.MaxPercent = norm.MaxPercent;
            e.DeviationPercent = deviation;
            e.OutOfRange = bake.OutOfRange;
            e.Reason = row.Reason;
            e.Comment = row.Comment;
            e.ResponsibleId = shift.SupervisorId ?? userId;
            e.Status = ProductionEvaporationStatus.Pending;
            e.RecordedById = userId;
            e.RecordedAt = now;
            e.DecidedById = null;
            e.DecidedAt = null;
            e.DecisionComment = null;
            e.UpdatedAt = now;
            recorded.Add(e);
            var what = $"{Describe(e.ActualPercent, e.ActualKg, norm, deviation)}{(e.OutOfRange ? " — вне допуска" : "")}";
            Log(db, userId, shift.Id, was == ProductionEvaporationStatus.Confirmed ? "evaporation-changed" : "evaporation-recorded",
                was == ProductionEvaporationStatus.Confirmed
                    ? $"Испарение на этапе «{stage.Name}» изменилось после подтверждения — нужно подтвердить снова: {what}"
                    : $"Испарение на этапе «{stage.Name}»: {what}", e.Reason);
        }

        if (recorded.Count == 0)
        {
            return;
        }

        var outside = recorded.Where(e => e.OutOfRange).ToList();
        var title = outside.Count > 0 ? $"Испарение вне нормы: смена {shift.Number}" : $"Испарение ждёт подтверждения: смена {shift.Number}";
        // Без причины: это слова людей, а заголовок и текст уведомления переводятся шаблонами (причина видна в смене).
        var body = string.Join("; ", (outside.Count > 0 ? outside : recorded).Select(e => $"«{e.StageName}»: {P(e.ActualPercent)} % при норме {P(e.NormPercent)} %"));
        foreach (var user in (await ConfirmersAsync(db, outside.Count > 0, ct)).Where(u => u != userId))
        {
            notifier.Notify(user, UserNotificationKind.ProductionEvaporation, title, body, $"/production/shifts/{shift.Id}#evaporation");
        }
    }

    /// <summary>
    /// Испарение смены: во вводе — расчёт по текущим массам (ещё не записано); после закрытия — записанные снимки (у смен, закрытых до учёта
    /// испарения, — расчёт без статуса). Права, кто подтверждает, история решений.
    /// </summary>
    public async Task<ShiftEvaporationView> ShiftAsync(ProcurementContext ctx, Guid shiftId, CancellationToken ct)
    {
        var access = await ProductionPlanService.ResolveAccessAsync(db, ctx, ct);
        var s = await db.ProductionShifts.AsNoTracking().Include(x => x.Stages).Include(x => x.Order).Include(x => x.Supervisor)
                    .FirstOrDefaultAsync(x => x.Id == shiftId, ct)
                ?? throw new FieldNotFoundException("Смена не найдена.");
        if (!ProductionShiftService.Sees(ctx, access, s))
        {
            throw new FieldForbiddenException(ProductionShiftService.ViewDenied);
        }

        var recipe = (await ProductionRecipeService.LoadAsync(db, r => r.Id == s.Order!.RecipeId, false, ct)).Single();
        var template = ProductionShiftService.Template(recipe);
        var records = s.Status == ProductionShiftStatus.Draft
            ? []
            : await db.ProductionEvaporations.AsNoTracking().Include(e => e.Responsible).Include(e => e.RecordedBy).Include(e => e.DecidedBy)
                .Where(e => e.ShiftId == shiftId).ToListAsync(ct);
        var rows = Baking(template, s).Select(x =>
        {
            var norm = Norm(x.Stage);
            if (records.FirstOrDefault(e => e.StageNo == x.Stage.No) is { } e)
            {
                return new EvaporationRow(e.Id, e.StageNo, e.StageName, e.InputKg, e.OutputKg, e.ActualKg, e.ActualPercent, e.NormPercent, e.MinPercent, e.MaxPercent,
                    e.DeviationPercent, e.OutOfRange, e.Reason, e.Comment, e.Responsible?.FullName, e.Status, e.RecordedBy?.FullName, e.RecordedAt, e.DecidedBy?.FullName,
                    e.DecidedAt, e.DecisionComment, e.Version);
            }

            return new EvaporationRow(null, x.Stage.No, x.Stage.Name, x.Row?.InputKg, x.Row?.OutputKg, x.Bake?.LossKg, x.Bake?.LossPercent, norm.Percent, norm.MinPercent,
                norm.MaxPercent, x.Bake is { } b ? b.LossPercent - norm.Percent : null, x.Bake?.OutOfRange ?? false, x.Row?.Reason, x.Row?.Comment, s.Supervisor?.FullName, null,
                null, null, null, null, null, 0);
        }).ToList();
        var confirms = Confirms(ctx, access.Planner) && s.Status is ProductionShiftStatus.Closed or ProductionShiftStatus.Approved;
        var enter = s.Status == ProductionShiftStatus.Draft && ProductionShiftService.Edits(ctx, access, s) && Enters(ctx, access.Planner);
        IReadOnlyList<string> confirmers = [];
        if (records.Any(e => e.Status == ProductionEvaporationStatus.Pending))
        {
            var ids = await ConfirmersAsync(db, true, ct);
            confirmers = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => u.FullName).Take(20).ToListAsync(ct);
        }

        var history = await db.ProcurementAuditLogs.AsNoTracking()
            .Where(e => e.DocType == ProductionShiftService.ShiftDoc && e.DocId == shiftId && e.Action.StartsWith("evaporation-")).OrderByDescending(e => e.CreatedAt)
            .Select(e => new ProcurementEventView(e.Id, e.Action, e.Text, e.Actor == null ? "Система" : e.Actor.FullName, e.FromStatus, e.ToStatus, e.Comment, e.CreatedAt))
            .ToListAsync(ct);
        return new ShiftEvaporationView(s.Id, s.Number, s.Status, rows, new EvaporationAbilities(enter, confirms), confirmers, history);
    }

    /// <summary>Подтвердить испарение (ждущее или возвращённое): начальник производства или уполномоченный технолог; смена закрыта или утверждена.</summary>
    public Task ConfirmAsync(ProcurementContext ctx, Guid id, EvaporationDecisionInput input, CancellationToken ct) => DecideAsync(ctx, id, input, true, ct);

    /// <summary>Вернуть на уточнение (только ждущее, причина обязательна): мастеру, ответственному и оператору смены — уведомление.</summary>
    public Task ReturnAsync(ProcurementContext ctx, Guid id, EvaporationDecisionInput input, CancellationToken ct) => DecideAsync(ctx, id, input, false, ct);

    private async Task DecideAsync(ProcurementContext ctx, Guid id, EvaporationDecisionInput input, bool confirm, CancellationToken ct)
    {
        var planner = await ProductionPlanService.IsPlannerAsync(db, ctx, ct);
        if (!Confirms(ctx, planner))
        {
            throw new FieldForbiddenException(ConfirmDenied);
        }

        var e = await db.ProductionEvaporations.Include(x => x.Shift).ThenInclude(x => x!.Order).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new FieldNotFoundException("Испарение не найдено.");
        var shift = e.Shift!;
        ProductionOrderService.RequireWorkshop(ctx, shift.Order!.DepartmentId);
        if (shift.Status is not (ProductionShiftStatus.Closed or ProductionShiftStatus.Approved))
        {
            throw new FieldConflictException("Испарение подтверждают у закрытой или утверждённой смены.");
        }

        if (input.Version is { } version && version != e.Version)
        {
            throw new FieldConflictException("Испарение уже изменили в другом окне — обновите страницу.");
        }

        var comment = input.Comment?.Trim() is { Length: > 0 } c ? (c.Length <= 1000 ? c : c[..1000]) : null;
        if (confirm ? e.Status == ProductionEvaporationStatus.Confirmed : e.Status != ProductionEvaporationStatus.Pending)
        {
            throw new FieldConflictException(e.Status == ProductionEvaporationStatus.Confirmed ? "Испарение уже подтверждено." : "Испарение уже возвращено на уточнение.");
        }

        if (!confirm && comment is null)
        {
            throw new FieldValidationException("Напишите, что уточнить по испарению.");
        }

        var now = DateTimeOffset.UtcNow;
        e.Status = confirm ? ProductionEvaporationStatus.Confirmed : ProductionEvaporationStatus.Returned;
        e.DecidedById = ctx.UserId;
        e.DecidedAt = now;
        e.DecisionComment = comment;
        e.UpdatedAt = now;
        var norm = new EvaporationNorm(e.NormPercent, e.MinPercent, e.MaxPercent);
        var what = $"{Describe(e.ActualPercent, e.ActualKg, norm, e.DeviationPercent)}{(e.OutOfRange ? " — вне допуска" : "")}";
        Log(db, ctx.UserId, shift.Id, confirm ? "evaporation-confirmed" : "evaporation-returned",
            confirm ? $"Испарение на этапе «{e.StageName}» подтверждено: {what}" : $"Испарение на этапе «{e.StageName}» возвращено на уточнение: {what}", comment);
        if (!confirm)
        {
            foreach (var user in new[] { e.ResponsibleId, shift.SupervisorId, shift.OperatorId }.OfType<Guid>().Where(u => u != ctx.UserId).Distinct())
            {
                notifier.Notify(user, UserNotificationKind.ProductionEvaporation, $"Испарение возвращено на уточнение: смена {shift.Number}", comment,
                    $"/production/shifts/{shift.Id}#evaporation");
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new FieldConflictException("Испарение уже изменили в другом окне — обновите страницу.");
        }
    }

    /// <summary>
    /// Список испарения для начальника производства и технологов: «ждут подтверждения» (по умолчанию), «вне нормы», «все» — последние записи
    /// действующих смен (корректировка заменила смену — считается корректировка).
    /// </summary>
    public async Task<EvaporationList> ListAsync(ProcurementContext ctx, string? status, CancellationToken ct)
    {
        var access = await ProductionPlanService.ResolveAccessAsync(db, ctx, ct);
        var confirms = Confirms(ctx, access.Planner);
        if (!confirms && !ctx.SeesProduction)
        {
            throw new FieldForbiddenException("Испарение смен видят производство, начальник производства и технологи.");
        }

        var live = db.ProductionEvaporations.AsNoTracking().Where(e => e.Shift!.Status == ProductionShiftStatus.Closed || e.Shift.Status == ProductionShiftStatus.Approved);
        if (ctx.Workshops?.ToList() is { } shops)
        {
            live = live.Where(e => shops.Contains(e.Shift!.Order!.DepartmentId));
        }

        var pending = await live.CountAsync(e => e.Status == ProductionEvaporationStatus.Pending, ct);
        var q = status switch
        {
            "all" => live,
            "outside" => live.Where(e => e.OutOfRange),
            "returned" => live.Where(e => e.Status == ProductionEvaporationStatus.Returned),
            _ => live.Where(e => e.Status == ProductionEvaporationStatus.Pending),
        };
        var items = await q.OrderByDescending(e => e.Shift!.ShiftDate).ThenByDescending(e => e.Shift!.ShiftNo).ThenBy(e => e.StageNo).Take(100)
            .Select(e => new EvaporationListRow(e.Id, e.ShiftId, e.Shift!.Number, e.Shift.ShiftDate, e.Shift.ShiftNo, e.Shift.Order!.Department!.Name, e.Shift.Order.Recipe!.Name,
                e.StageName, e.ActualPercent, e.ActualKg, e.NormPercent, e.MinPercent, e.MaxPercent, e.DeviationPercent, e.OutOfRange, e.Reason,
                e.Responsible == null ? null : e.Responsible.FullName, e.Status, e.RecordedAt))
            .ToListAsync(ct);
        return new EvaporationList(items, pending, confirms);
    }
}
