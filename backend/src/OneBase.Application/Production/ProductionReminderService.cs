using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Procurement;
using OneBase.Application.Work;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;
using OneBase.Domain.Work;

namespace OneBase.Application.Production;

public sealed record ProductionReminderResult(int Weeks, int Missed);

/// <summary>
/// Напоминания производства — тем же проходом, что напоминания задач и снабжения (раз в 15 минут):
/// 1) пересчёт потребности в сырье текущей и следующей недели: так доходят «Сырьё поступило и готово к производству» (после приёмки и допуска
///    партии) и «Нужна закупка» / «Нехватка сырья под план» (после брака, отмены поставки, роста плана) — без открытия реестра;
/// 2) «Не выполнен план» по прошедшим дням утверждённых планов цехов — один раз на цех и день (отметка в истории плана), когда смены дня
///    закрыты (не раньше 06:00 следующего дня) или наступил полдень следующего дня.
/// </summary>
public sealed class ProductionReminderService(IAppDbContext db, UserNotifier notifier, ProductionNeedService needs)
{
    /// <summary>Действие в истории плана: не выполнен план дня (оно же — отметка «уже уведомили»).</summary>
    public const string MissedAction = "day_missed";

    private static readonly TimeOnly ClosedAfter = new(6, 0);
    private static readonly TimeOnly Deadline = new(12, 0);

    /// <summary>Сколько прошедших дней проверять (перезапуск службы или перерыв не теряют день).</summary>
    private const int LookBackDays = 2;

    public async Task<ProductionReminderResult> RemindAsync(DateOnly today, TimeOnly now, CancellationToken ct)
    {
        var start = ProductionPlanRules.WeekStart(today);
        var weeks = 0;
        foreach (var week in new[] { start, start.AddDays(7) })
        {
            // Пересчитывается неделя с действующим планом или с потребностями, которые надо снять (план отменили).
            if (await db.ProductionWeekPlans.AnyAsync(p => p.WeekStart == week && p.Status == ProductionPlanStatus.Approved, ct)
                || await db.ProductionMaterialNeeds.AnyAsync(n => n.WeekStart == week && n.IsActive, ct))
            {
                await needs.RecalculateSafeAsync(week, null, ct);
                weeks++;
            }
        }

        var missed = 0;
        for (var day = today.AddDays(-LookBackDays); day < today; day = day.AddDays(1))
        {
            missed += await MissedAsync(day, today, now, ct);
        }

        return new ProductionReminderResult(weeks, missed);
    }

    /// <summary>Не выполнен план дня — начальникам производства, мастерам цеха, ответственным за продукты и задания дня.</summary>
    private async Task<int> MissedAsync(DateOnly day, DateOnly today, TimeOnly now, CancellationToken ct)
    {
        var next = day.AddDays(1);
        if (today == next && now < ClosedAfter)
        {
            return 0;
        }

        var late = today > next || now >= Deadline;
        db.ChangeTracker.Clear();
        // Две копии службы не отправят одно и то же: проверка отметки и запись — под блокировкой дня.
        await using var tx = await db.LockedTransactionAsync([MissKey(day)], ct);
        var days = await db.ProductionDayPlans.AsNoTracking()
            .Where(d => d.Date == day && d.Quantity > 0 && d.Plan!.Status == ProductionPlanStatus.Approved)
            .Select(d => new
            {
                d.Id, d.PlanId, d.Plan!.DepartmentId, d.Plan.WeekStart, Workshop = d.Plan.Department!.Name, d.Quantity,
                Product = d.Line != null ? d.Line.ProductName : d.ProductName, Unit = d.Line != null ? d.Line.Unit : d.Unit,
                Responsible = d.Line != null ? d.Line.ResponsibleId : null,
            })
            .ToListAsync(ct);
        if (days.Count == 0)
        {
            return 0;
        }

        var dayIds = days.Select(d => d.Id).ToList();
        var orders = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.DayPlanId != null && dayIds.Contains(o.DayPlanId.Value) && o.Status != ProductionOrderStatus.Cancelled)
            .Select(o => new { o.Id, Day = o.DayPlanId!.Value, o.Status, o.OutputQty, o.ResponsibleId, o.CreatedById }).ToListAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToList();
        var shifts = await db.ProductionShifts.AsNoTracking()
            .Where(s => orderIds.Contains(s.OrderId) && (s.Status == ProductionShiftStatus.Closed || s.Status == ProductionShiftStatus.Approved))
            .Select(s => new { s.Id, s.OrderId, s.GoodOutput, s.CorrectsId }).ToListAsync(ct);
        // Закрытая корректировка заменяет исправляемую смену — считается одна из них.
        var corrected = shifts.Where(s => s.CorrectsId != null).Select(s => s.CorrectsId!.Value).ToHashSet();
        var good = shifts.Where(s => !corrected.Contains(s.Id)).GroupBy(s => s.OrderId).ToDictionary(g => g.Key, g => g.Sum(s => s.GoodOutput ?? 0));
        decimal Fact(Guid dayId) => orders.Where(o => o.Day == dayId)
            .Sum(o => o.Status == ProductionOrderStatus.Completed ? o.OutputQty ?? good.GetValueOrDefault(o.Id) : good.GetValueOrDefault(o.Id));

        var sent = 0;
        foreach (var shop in days.GroupBy(d => (d.DepartmentId, d.WeekStart)))
        {
            var (department, week) = shop.Key;
            var missed = ProductionPlanRules.Missed(shop.Where(d => d.Product != null && d.Unit != null).Select(d => (d.Product!, d.Unit!, d.Quantity, Fact(d.Id))));
            if (missed.Count == 0)
            {
                continue;
            }

            // Смены дня ещё идут (открыта смена цеха) — ждём закрытия до полудня следующего дня.
            if (!late && await db.ProductionShifts.AnyAsync(s => s.ShiftDate == day && s.Status == ProductionShiftStatus.Draft && s.CorrectsId == null
                                                                 && s.Order!.DepartmentId == department, ct))
            {
                continue;
            }

            var versions = await db.ProductionWeekPlans.AsNoTracking().Where(p => p.DepartmentId == department && p.WeekStart == week).Select(p => p.Id).ToListAsync(ct);
            var marker = $"Не выполнен план дня {day:dd.MM.yyyy}";
            if (await db.ProcurementAuditLogs.AnyAsync(e => e.DocType == ProductionPlanRules.PlanDoc && versions.Contains(e.DocId) && e.Action == MissedAction
                                                            && e.Text.StartsWith(marker), ct))
            {
                continue;
            }

            var lines = missed.Select(ProductionPlanRules.MissedLine).ToList();
            var planId = shop.First().PlanId;
            db.ProcurementAuditLogs.Add(new ProcurementAuditLog
            {
                DocType = ProductionPlanRules.PlanDoc, DocId = planId, ActorId = null, Action = MissedAction,
                Text = ProcurementArrivalService.Cut($"{marker} — {string.Join("; ", lines)}", 1000),
            });

            var shopOrders = orders.Where(o => shop.Any(d => d.Id == o.Day)).ToList();
            var people = (await ProductionPlanService.PlannersAsync(db, ct))
                .Concat(await ProductionPlanService.WorkshopMastersAsync(db, department, ct))
                .Concat(shop.Select(d => d.Responsible).OfType<Guid>())
                .Concat(shopOrders.Select(o => o.ResponsibleId ?? o.CreatedById))
                .Distinct().ToList();
            var body = string.Join("; ", lines.Take(5)) + (lines.Count > 5 ? $"; ещё продуктов: {lines.Count - 5}" : "");
            foreach (var user in people)
            {
                notifier.Notify(user, UserNotificationKind.ProductionPlan, ProductionPlanRules.MissedTitle(shop.First().Workshop, day),
                    ProcurementArrivalService.Cut(body, 500), $"/production/plan?week={week:yyyy-MM-dd}&workshop={department}");
            }

            await db.SaveChangesAsync(ct);
            sent++;
        }

        await tx.CommitAsync(ct);
        return sent;
    }

    private static long MissKey(DateOnly day) => 0x4D49_5353_0000_0000L ^ day.DayNumber;
}
