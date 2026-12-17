using Microsoft.EntityFrameworkCore;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

/// <summary>
/// Предложение мастера: объём дня (LineKey или DayKey, дата, количество), перенос (откуда Date, куда ToDate, сколько), дополнительное
/// задание (техкарта, дата, количество), изменение недельного плана (словами). Text — что и почему, обязательно.
/// </summary>
public sealed record PlanProposalInput(ProductionPlanProposalKind Kind, Guid? LineKey, Guid? DayKey, DateOnly? Date, DateOnly? ToDate, decimal? Quantity, Guid? RecipeId,
    string? Text);

public sealed record PlanDecisionInput(string? Comment);

public sealed partial class ProductionPlanService
{
    /// <summary>Мастер смены цеха предлагает изменение к утверждённому плану; начальникам производства — уведомление.</summary>
    public async Task<PlanView> ProposeAsync(ProcurementContext ctx, Guid planId, PlanProposalInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        var plan = await PlanAsync(planId, false, ct) ?? throw new FieldNotFoundException("План не найден.");
        if (!access.Sees(plan.DepartmentId))
        {
            throw new FieldNotFoundException("План не найден.");
        }

        if (!access.Master(plan.DepartmentId))
        {
            throw new FieldForbiddenException("Изменения к плану цеха предлагает мастер смены этого цеха; начальник производства меняет план сам.");
        }

        if (plan.Status != ProductionPlanStatus.Approved)
        {
            throw new FieldConflictException("Изменения предлагают к утверждённому плану.");
        }

        var text = Clean(input.Text, 1000) ?? throw new FieldValidationException("Напишите, что и почему изменить.");
        var proposal = new ProductionPlanProposal
        {
            DepartmentId = plan.DepartmentId, WeekStart = plan.WeekStart, PlanId = plan.Id, Kind = input.Kind, Text = text, AuthorId = ctx.UserId,
        };
        string summary;
        switch (input.Kind)
        {
            case ProductionPlanProposalKind.DayQuantity:
            case ProductionPlanProposalKind.Move:
            {
                var (product, unit, date) = Target(plan, input.LineKey, input.DayKey, input.Date);
                var qty = input.Quantity ?? throw new FieldValidationException("Укажите количество.");
                var move = input.Kind == ProductionPlanProposalKind.Move;
                if (!ProductionPlanRules.ValidQuantity(qty, unit, allowZero: !move))
                {
                    throw new FieldValidationException(QuantityError(unit, product));
                }

                proposal.LineKey = input.LineKey;
                proposal.DayKey = input.LineKey is null ? input.DayKey : null;
                proposal.Date = date;
                proposal.Quantity = qty;
                if (move)
                {
                    var to = input.ToDate ?? throw new FieldValidationException("Укажите, на какой день перенести.");
                    RequireInWeek(plan, to);
                    if (to == date)
                    {
                        throw new FieldValidationException("Выберите другой день.");
                    }

                    proposal.ToDate = to;
                    summary = $"перенести «{product}» {Qty(qty)} {unit} с {date:dd.MM} на {to:dd.MM}";
                }
                else
                {
                    proposal.PreviousQuantity = DayQuantity(plan, input.LineKey, input.DayKey, date);
                    summary = $"«{product}» {date:dd.MM}: {Qty(qty)} {unit}";
                }

                break;
            }

            case ProductionPlanProposalKind.Extra:
            {
                var recipe = await ActiveRecipeAsync(input.RecipeId, ct);
                var date = input.Date ?? throw new FieldValidationException("Укажите день.");
                RequireInWeek(plan, date);
                var qty = input.Quantity ?? 0;
                if (!ProductionPlanRules.ValidQuantity(qty, recipe.OutputUnit))
                {
                    throw new FieldValidationException(QuantityError(recipe.OutputUnit, recipe.Name));
                }

                proposal.RecipeId = recipe.Id;
                proposal.Date = date;
                proposal.Quantity = qty;
                summary = $"дополнительное задание «{recipe.Name}» {date:dd.MM} — {Qty(qty)} {recipe.OutputUnit}";
                break;
            }

            case ProductionPlanProposalKind.WeekChange:
                summary = "изменить недельный план";
                break;

            default:
                throw new FieldValidationException("Выберите, что предлагаете.");
        }

        db.ProductionPlanProposals.Add(proposal);
        Log(ctx, plan.Id, "proposal", $"Предложение мастера: {summary}", text);
        foreach (var user in (await PlannersAsync(db, ct)).Where(u => u != ctx.UserId))
        {
            notifier.Notify(user, UserNotificationKind.ProductionPlan, $"Предложение к плану: {plan.Department!.Name}", $"{summary}. {text}", Link(plan));
        }

        await SaveAsync(ct);
        return await GetAsync(ctx, plan.Id, ct);
    }

    /// <summary>
    /// Решение начальника производства: принять — изменение вносится в действующий план (причина — предложение мастера; день с заданием в работе
    /// не меняют); «изменить недельный план» — принимается к корректировке, сам план меняет начальник. Отклонить — с причиной. Автору — уведомление.
    /// </summary>
    public async Task<PlanView> DecideAsync(ProcurementContext ctx, Guid proposalId, bool accept, PlanDecisionInput input, CancellationToken ct)
    {
        var access = await AccessAsync(ctx, ct);
        RequirePlanner(access, "По предложениям мастеров решает");
        var proposal = await db.ProductionPlanProposals.Include(p => p.Author).FirstOrDefaultAsync(p => p.Id == proposalId, ct)
                       ?? throw new FieldNotFoundException("Предложение не найдено.");
        if (proposal.Status != ProductionPlanProposalStatus.Pending)
        {
            throw new FieldConflictException("По предложению уже решили.");
        }

        var comment = Clean(input.Comment, 1000);
        var current = await db.ProductionWeekPlans.AsNoTracking()
            .Where(p => p.DepartmentId == proposal.DepartmentId && p.WeekStart == proposal.WeekStart && p.Status == ProductionPlanStatus.Approved)
            .Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
        var planId = current ?? proposal.PlanId;
        if (accept)
        {
            if (current is null)
            {
                throw new FieldConflictException("У цеха на эту неделю нет действующего плана — принять нечего.");
            }

            // Кто предложил — в тексте события, в причине — слова мастера (и комментарий начальника).
            var author = proposal.Author!.FullName;
            var reason = proposal.Text + (comment is null ? "" : $" — {comment}");
            if (proposal.Kind == ProductionPlanProposalKind.WeekChange)
            {
                Log(ctx, planId, "proposal_accepted", $"Принято предложение мастера ({author}) изменить недельный план — начальник производства вносит корректировку", reason);
            }
            else
            {
                var (plan, orders) = await LoadDaysAsync(ctx, planId, null, ct);
                var changes = new List<DayChange>();
                switch (proposal.Kind)
                {
                    case ProductionPlanProposalKind.DayQuantity when proposal.LineKey is { } key:
                    {
                        var line = plan.Lines.FirstOrDefault(l => l.Key == key) ?? throw new FieldConflictException("Продукта уже нет в плане — отклоните предложение.");
                        SetLineDay(plan, line, proposal.Date!.Value, proposal.Quantity!.Value, orders, changes);
                        break;
                    }

                    case ProductionPlanProposalKind.DayQuantity:
                    {
                        var day = plan.Days.FirstOrDefault(d => d.Key == proposal.DayKey && d.LineId == null)
                                  ?? throw new FieldConflictException("Дополнительного задания уже нет в плане — отклоните предложение.");
                        SetExtra(plan, day, proposal.Quantity!.Value, orders, changes);
                        break;
                    }

                    case ProductionPlanProposalKind.Move:
                        ApplyMove(plan, orders, proposal.LineKey, proposal.DayKey, proposal.Date!.Value, proposal.ToDate!.Value, proposal.Quantity!.Value, changes);
                        break;

                    case ProductionPlanProposalKind.Extra:
                        var recipe = await db.ProductionRecipes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == proposal.RecipeId, ct);
                        var active = recipe is null ? null : await db.ProductionRecipes.AsNoTracking()
                            .FirstOrDefaultAsync(r => r.Code == recipe.Code && r.Status == ProductionRecipeStatus.Active, ct);
                        ApplyExtra(plan, active ?? throw new FieldConflictException("У продукта больше нет действующей техкарты — отклоните предложение."),
                            proposal.Date!.Value, proposal.Quantity!.Value, null, changes);
                        break;
                }

                plan.UpdatedAt = DateTimeOffset.UtcNow;
                if (changes.Count > 0)
                {
                    LogDays(ctx, plan, "proposal_accepted", $"Принято предложение мастера ({author})", reason, changes);
                    await NotifyDaysAsync(ctx, plan, changes, proposal.AuthorId, ct);
                }
                else
                {
                    Log(ctx, plan.Id, "proposal_accepted", $"Принято предложение мастера ({author}): план уже такой", reason);
                }
            }

            proposal.Status = ProductionPlanProposalStatus.Accepted;
        }
        else
        {
            if (comment is null)
            {
                throw new FieldValidationException("Напишите, почему предложение отклонено.");
            }

            proposal.Status = ProductionPlanProposalStatus.Rejected;
            Log(ctx, planId, "proposal_rejected", $"Отклонено предложение мастера ({proposal.Author!.FullName}): {ProductionPlanRules.Label(proposal.Kind)}", comment);
        }

        proposal.DecidedAt = DateTimeOffset.UtcNow;
        proposal.DeciderId = ctx.UserId;
        proposal.DecisionComment = comment;
        proposal.UpdatedAt = proposal.DecidedAt;
        if (proposal.AuthorId != ctx.UserId)
        {
            notifier.Notify(proposal.AuthorId, UserNotificationKind.ProductionPlan, accept ? "Предложение к плану принято" : "Предложение к плану отклонено",
                proposal.Text + (comment is null ? "" : $" — {comment}"), $"/production/plan?week={proposal.WeekStart:yyyy-MM-dd}&workshop={proposal.DepartmentId}");
        }

        await SaveAsync(ct);
        return accept ? await ChangedAsync(ctx, planId, ct) : await GetAsync(ctx, planId, ct);
    }

    /// <summary>Отозвать своё предложение, пока по нему не решили.</summary>
    public async Task<PlanView> WithdrawAsync(ProcurementContext ctx, Guid proposalId, CancellationToken ct)
    {
        var proposal = await db.ProductionPlanProposals.FirstOrDefaultAsync(p => p.Id == proposalId && p.AuthorId == ctx.UserId, ct)
                       ?? throw new FieldNotFoundException("Предложение не найдено.");
        if (proposal.Status != ProductionPlanProposalStatus.Pending)
        {
            throw new FieldConflictException("По предложению уже решили.");
        }

        proposal.Status = ProductionPlanProposalStatus.Withdrawn;
        proposal.DecidedAt = DateTimeOffset.UtcNow;
        proposal.UpdatedAt = proposal.DecidedAt;
        Log(ctx, proposal.PlanId, "proposal_withdrawn", $"Мастер отозвал предложение: {ProductionPlanRules.Label(proposal.Kind)}", proposal.Text);
        await SaveAsync(ct);
        return await GetAsync(ctx, proposal.PlanId, ct);
    }

    /// <summary>Предложения цеха на неделю для карточки плана: продукт и количество сейчас (в показанной версии), кто и как решил.</summary>
    private async Task<IReadOnlyList<PlanProposalView>> ProposalsAsync(ProcurementContext ctx, ProductionWeekPlan plan, CancellationToken ct)
    {
        var rows = await db.ProductionPlanProposals.AsNoTracking().Where(p => p.DepartmentId == plan.DepartmentId && p.WeekStart == plan.WeekStart)
            .OrderByDescending(p => p.CreatedAt).Take(200)
            .Select(p => new { P = p, Author = p.Author!.FullName, Decider = p.Decider == null ? null : p.Decider.FullName }).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var lineKeys = rows.Where(r => r.P.LineKey is not null).Select(r => r.P.LineKey!.Value).Distinct().ToList();
        var lineNames = await db.ProductionWeekPlanLines.AsNoTracking().Where(l => lineKeys.Contains(l.Key)).Select(l => new { l.Key, l.ProductName, l.Unit }).ToListAsync(ct);
        var dayKeys = rows.Where(r => r.P.DayKey is not null).Select(r => r.P.DayKey!.Value).Distinct().ToList();
        var dayNames = await db.ProductionDayPlans.AsNoTracking().Where(d => dayKeys.Contains(d.Key)).Select(d => new { d.Key, d.ProductName, d.Unit }).ToListAsync(ct);
        var recipeIds = rows.Where(r => r.P.RecipeId is not null).Select(r => r.P.RecipeId!.Value).Distinct().ToList();
        var recipes = await db.ProductionRecipes.AsNoTracking().Where(r => recipeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => (r.Name, r.OutputUnit), ct);
        return rows.Select(r =>
        {
            var p = r.P;
            string? product = null, unit = null;
            decimal? current = null;
            if (p.LineKey is { } lk && lineNames.FirstOrDefault(l => l.Key == lk) is { } ln)
            {
                (product, unit) = (ln.ProductName, ln.Unit);
                current = p.Date is { } d ? DayQuantity(plan, lk, null, d) : null;
            }
            else if (p.DayKey is { } dk && dayNames.FirstOrDefault(x => x.Key == dk) is { } dn)
            {
                (product, unit) = (dn.ProductName, dn.Unit);
                current = DayQuantity(plan, null, dk, null);
            }

            // Ждёт решения — объём дня сейчас (план могли поправить); решённое — как было, когда мастер предлагал.
            if (p.Status != ProductionPlanProposalStatus.Pending && p.PreviousQuantity is { } was)
            {
                current = was;
            }
            else if (p.RecipeId is { } rid && recipes.TryGetValue(rid, out var rc))
            {
                (product, unit) = rc;
            }

            return new PlanProposalView(p.Id, p.Kind, p.Status, product, unit, p.Date, p.ToDate, p.Quantity, current, p.Text, r.Author, p.CreatedAt, r.Decider, p.DecidedAt,
                p.DecisionComment, p.Status == ProductionPlanProposalStatus.Pending && p.AuthorId == ctx.UserId);
        }).ToList();
    }

    /// <summary>Объём дня в этой версии плана: продукта недели (LineKey и день; нет дня — 0) или дополнительного задания (DayKey).</summary>
    private static decimal? DayQuantity(ProductionWeekPlan plan, Guid? lineKey, Guid? dayKey, DateOnly? date)
    {
        if (lineKey is { } key)
        {
            var line = plan.Lines.FirstOrDefault(l => l.Key == key);
            return line is null || date is not { } d ? null : plan.Days.FirstOrDefault(x => x.LineId == line.Id && x.Date == d)?.Quantity ?? 0;
        }

        return plan.Days.FirstOrDefault(x => x.Key == dayKey && x.LineId == null)?.Quantity;
    }

    /// <summary>Что меняет мастер: продукт недели (LineKey и день) или дополнительное задание (DayKey — его день).</summary>
    private static (string Product, string Unit, DateOnly Date) Target(ProductionWeekPlan plan, Guid? lineKey, Guid? dayKey, DateOnly? date)
    {
        if (lineKey is { } key)
        {
            var line = plan.Lines.FirstOrDefault(l => l.Key == key) ?? throw new FieldNotFoundException("Строка плана не найдена — обновите страницу.");
            var day = date ?? throw new FieldValidationException("Укажите день.");
            RequireInWeek(plan, day);
            return (line.ProductName, line.Unit, day);
        }

        var extra = plan.Days.FirstOrDefault(d => d.Key == dayKey && d.LineId == null)
                    ?? throw new FieldValidationException("Выберите продукт плана или дополнительное задание.");
        return (extra.ProductName!, extra.Unit!, extra.Date);
    }
}
