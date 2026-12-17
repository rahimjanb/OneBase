using Microsoft.EntityFrameworkCore;
using OneBase.Application.Field;
using OneBase.Application.Sales.Access;
using OneBase.Domain.Audit;
using OneBase.Domain.Sales;

namespace OneBase.Application.Sales.WorkTime;

/// <summary>День недели во вводе графика: Works = false — выходной; время «ЧЧ:ММ», перерыв необязателен.</summary>
public sealed record WorkDayInput(bool Works, string? Start, string? End, string? BreakStart = null, string? BreakEnd = null);

/// <summary>
/// График одному или нескольким ТП (массовое назначение — одна сетка всем): с даты ValidFrom; Days — 7 дней пн…вс; Clear = true — «без графика»
/// с этой даты (Days не нужны).
/// </summary>
public sealed record WorkScheduleInput(IReadOnlyList<long> AgentIds, DateOnly ValidFrom, IReadOnlyList<WorkDayInput>? Days, bool Clear = false, string? Note = null);

/// <summary>Разовое изменение на дату одному или нескольким ТП: рабочий день с этим временем или выходной.</summary>
public sealed record WorkOverrideInput(IReadOnlyList<long> AgentIds, DateOnly Date, WorkDayInput Day, string? Reason = null);

/// <summary>Исправление руководителя: дата, вид (start / end), время «ЧЧ:ММ» и причина (обязательно).</summary>
public sealed record WorkCorrectionInput(DateOnly Date, string Kind, string Time, string Reason);

public sealed record WorkSettingsInput(
    int LateGraceMinutes,
    int EarlyLeaveGraceMinutes,
    int OvertimeMinMinutes,
    bool HolidaysOff,
    bool NotifyManagersLate,
    bool NotifyManagersEarlyLeave,
    int RemindBeforeStartMinutes,
    int RemindBeforeEndMinutes);

public sealed partial class SalesWorkTimeService
{
    private static WorkShift? ShiftOf(WorkDayInput day)
    {
        if (!day.Works)
        {
            return null;
        }

        WorkShift shift;
        try
        {
            if (WorkTimeMath.ParseTime(day.Start) is not { } start || WorkTimeMath.ParseTime(day.End) is not { } end)
            {
                throw new FieldValidationException("Укажите начало и окончание смены.");
            }

            shift = new WorkShift(start, end, WorkTimeMath.ParseTime(day.BreakStart), WorkTimeMath.ParseTime(day.BreakEnd));
        }
        catch (FormatException e)
        {
            throw new FieldValidationException(e.Message);
        }

        return shift.Error() is { } error ? throw new FieldValidationException(error) : shift;
    }

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();

    /// <summary>ТП из списка, видимые охвату на дату; хоть один не виден — 404 (как будто его нет).</summary>
    private async Task<List<WorkAgentRef>> VisibleAgentsAsync(SalesScope scope, IReadOnlyList<long>? ids, DateOnly date, CancellationToken ct)
    {
        var list = (ids ?? []).Distinct().ToList();
        if (list.Count == 0)
        {
            throw new FieldValidationException("Выберите ТП.");
        }

        if (list.Count > 500)
        {
            throw new FieldValidationException("Не больше 500 ТП за раз.");
        }

        NotSelf(scope, list);
        // Список ТП охвата — один раз на всех (до 500 ТП); вся организация видит и ТП Linko вне списка месяца.
        var roster = await RosterAsync(scope, date, date, ct);
        var result = new List<WorkAgentRef>();
        foreach (var id in list)
        {
            result.Add(roster.GetValueOrDefault(id)
                       ?? (scope.IsOrganization ? await VisibleAgentAsync(scope, id, date, ct) : null)
                       ?? throw new FieldNotFoundException($"ТП {id} не найден."));
        }

        return result;
    }

    /// <summary>
    /// Свои график и отметки руководитель не меняет (СВР со своим сотрудником Linko — тоже ТП в списке): их меняет вышестоящий, как и у ТП.
    /// </summary>
    public static void NotSelf(SalesScope scope, IEnumerable<long> agents)
    {
        if (scope.SelfId is { } self && agents.Contains(self))
        {
            throw new FieldForbiddenException("Свой график и свои отметки меняет вышестоящий руководитель.");
        }
    }

    /// <summary>Назначить график (каждому — новая версия с даты; прежние версии остаются историей). Возвращает число ТП.</summary>
    public async Task<int> SetScheduleAsync(Guid actorId, SalesScope scope, WorkScheduleInput input, CancellationToken ct)
    {
        var today = Today;
        if (input.ValidFrom < today.AddYears(-1) || input.ValidFrom > today.AddYears(1))
        {
            throw new FieldValidationException("Дата начала графика — не дальше года от сегодня.");
        }

        string days;
        if (input.Clear)
        {
            days = SalesWorkWeek.Serialize(new WorkShift?[7]);
        }
        else
        {
            if (input.Days is not { Count: 7 } week)
            {
                throw new FieldValidationException("Укажите все 7 дней недели.");
            }

            var shifts = week.Select(ShiftOf).ToList();
            if (shifts.All(s => s is null))
            {
                throw new FieldValidationException("В графике нет ни одного рабочего дня — для «без графика» снимите график.");
            }

            days = SalesWorkWeek.Serialize(shifts);
        }

        var agents = await VisibleAgentsAsync(scope, input.AgentIds, input.ValidFrom < today ? today : input.ValidFrom, ct);
        var batch = agents.Count > 1 ? Guid.CreateVersion7() : (Guid?)null;
        var now = UtcNow();
        var note = Clean(input.Note, 500);
        foreach (var agent in agents)
        {
            db.SalesWorkSchedules.Add(new SalesWorkSchedule
            {
                LinkoUserId = agent.Id,
                ValidFrom = input.ValidFrom,
                DaysJson = days,
                Cleared = input.Clear,
                Note = note,
                BatchId = batch,
                CreatedById = actorId,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), input.Clear ? "sales.worktime.schedule_cleared" : "sales.worktime.schedule", "SalesWorkSchedule",
            batch?.ToString() ?? agents[0].Id.ToString(), new { agents = agents.Select(a => a.Id), input.ValidFrom, days, note }, ct);
        return agents.Count;
    }

    /// <summary>Разовое изменение на дату: прежнее изменение той же даты снимается (остаётся в истории). Возвращает число ТП.</summary>
    public async Task<int> SetOverrideAsync(Guid actorId, SalesScope scope, WorkOverrideInput input, CancellationToken ct)
    {
        var today = Today;
        if (input.Date < today.AddYears(-1) || input.Date > today.AddYears(1))
        {
            throw new FieldValidationException("Дата — не дальше года от сегодня.");
        }

        var shift = ShiftOf(input.Day);
        var reason = Clean(input.Reason, 500);
        var agents = await VisibleAgentsAsync(scope, input.AgentIds, input.Date < today ? today : input.Date, ct);
        var ids = agents.Select(a => a.Id).ToList();
        var now = UtcNow();
        var old = await db.SalesWorkOverrides.Where(o => ids.Contains(o.LinkoUserId) && o.Date == input.Date && o.RemovedAt == null).ToListAsync(ct);
        foreach (var o in old)
        {
            o.RemovedAt = now;
            o.RemovedById = actorId;
        }

        // Сначала снять прежние: частичный уникальный индекс (ТП, дата) без снятых не пропустит второе действующее изменение.
        await db.SaveChangesAsync(ct);
        foreach (var agent in agents)
        {
            db.SalesWorkOverrides.Add(new SalesWorkOverride
            {
                LinkoUserId = agent.Id,
                Date = input.Date,
                Works = shift is not null,
                Start = shift?.Start,
                End = shift?.End,
                BreakStart = shift?.BreakStart,
                BreakEnd = shift?.BreakEnd,
                Reason = reason,
                CreatedById = actorId,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), "sales.worktime.override", "SalesWorkOverride", input.Date.ToString("yyyy-MM-dd"),
            new { agents = ids, input.Date, works = shift is not null, shift = shift?.Title, reason, replaced = old.Select(o => o.Id) }, ct);
        return agents.Count;
    }

    /// <summary>Снять разовое изменение (запись остаётся в истории со снятием).</summary>
    public async Task RemoveOverrideAsync(Guid actorId, SalesScope scope, Guid id, CancellationToken ct)
    {
        var row = await db.SalesWorkOverrides.FirstOrDefaultAsync(o => o.Id == id && o.RemovedAt == null, ct) ?? throw new FieldNotFoundException("Изменение не найдено.");
        NotSelf(scope, [row.LinkoUserId]);
        _ = await VisibleAgentAsync(scope, row.LinkoUserId, row.Date < Today ? Today : row.Date, ct)
            ?? throw new FieldNotFoundException("Изменение не найдено.");
        row.RemovedAt = UtcNow();
        row.RemovedById = actorId;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), "sales.worktime.override_removed", "SalesWorkOverride", id.ToString(),
            new { row.LinkoUserId, row.Date }, ct);
    }

    private async Task<SalesWorkEvent?> ActiveAsync(long agent, DateOnly date, SalesWorkEventKind kind, CancellationToken ct) =>
        await db.SalesWorkEvents.FirstOrDefaultAsync(e => e.LinkoUserId == agent && e.Date == date && e.Kind == kind && e.CancelledAt == null, ct);

    private static WorkEventView EventView(SalesWorkEvent e, string? by, string? cancelledBy) => new(e.Id, e.Date,
        e.Kind == SalesWorkEventKind.Start ? "start" : "end", Local(e.At).ToString("HH:mm"), e.At, e.CreatedAt, by, e.Reason, e.CancelledAt, cancelledBy, e.CancelReason);

    /// <summary>
    /// Исправление руководителя: начало или окончание дня на дату с указанным временем и причиной — сильнее отметки визита Linko. Прежнее
    /// действующее исправление того же вида отменяется (остаётся в истории). Окончание позже начала: исправленного, а без него — первого визита
    /// Linko. В журнал аудита.
    /// </summary>
    public async Task<WorkEventView> CorrectAsync(Guid actorId, long agentId, WorkCorrectionInput input, CancellationToken ct)
    {
        var kind = input.Kind switch
        {
            "start" => SalesWorkEventKind.Start,
            "end" => SalesWorkEventKind.End,
            _ => throw new FieldValidationException("Вид отметки — start или end."),
        };
        var reason = Clean(input.Reason, 500) ?? throw new FieldValidationException("Укажите причину исправления.");
        if (input.Date > Today)
        {
            throw new FieldValidationException("Исправить можно только прошедший или сегодняшний день.");
        }

        if (input.Date < Today.AddYears(-1))
        {
            throw new FieldValidationException("Исправить можно день не раньше года назад.");
        }

        TimeOnly time;
        try
        {
            time = WorkTimeMath.ParseTime(input.Time) ?? throw new FieldValidationException("Укажите время.");
        }
        catch (FormatException e)
        {
            throw new FieldValidationException(e.Message);
        }

        var at = new DateTimeOffset(input.Date.ToDateTime(time), FieldClock.Offset).ToUniversalTime();
        var now = UtcNow();
        if (at > now.AddMinutes(1))
        {
            throw new FieldValidationException("Время отметки ещё не наступило.");
        }

        var other = await ActiveAsync(agentId, input.Date, kind == SalesWorkEventKind.Start ? SalesWorkEventKind.End : SalesWorkEventKind.Start, ct);
        if (other is not null && (kind == SalesWorkEventKind.Start ? at >= other.At : at <= other.At))
        {
            throw new FieldValidationException("Окончание должно быть позже начала рабочего дня.");
        }

        // Без исправления второй отметки — сверка с визитами Linko дня (до минуты, как на экране): окончание позже первого визита (без визитов
        // начала нет вовсе — окончание ни на что не повлияло бы), начало раньше последнего (иначе окончание по визиту отбросилось бы).
        if (other is null)
        {
            var visits = db.LinkoVisits.AsNoTracking().Where(v => v.UserId == agentId && v.Day == input.Date && v.Status == "done");
            var mark = ToMinute(Local(at));
            if (kind == SalesWorkEventKind.End)
            {
                var firstVisit = await visits.OrderBy(v => v.Date).Select(v => (DateTime?)v.Date).FirstOrDefaultAsync(ct)
                                 ?? throw new FieldValidationException("Визитов Linko за этот день нет — сначала исправьте начало рабочего дня.");
                if (mark <= ToMinute(firstVisit))
                {
                    throw new FieldValidationException($"Окончание должно быть позже начала рабочего дня — первого визита в Linko в {firstVisit:HH:mm}.");
                }
            }
            else if (await visits.OrderByDescending(v => v.Date).Select(v => (DateTime?)v.Date).FirstOrDefaultAsync(ct) is { } lastVisit
                     && mark >= ToMinute(lastVisit))
            {
                throw new FieldValidationException($"Начало должно быть раньше последнего визита в Linko в {lastVisit:HH:mm}.");
            }
        }

        var old = await ActiveAsync(agentId, input.Date, kind, ct);
        if (old is not null)
        {
            old.CancelledAt = now;
            old.CancelledById = actorId;
            old.CancelReason = Clean($"Исправлено: {reason}", 500);
            await db.SaveChangesAsync(ct);
        }

        var row = new SalesWorkEvent
        {
            LinkoUserId = agentId,
            Date = input.Date,
            Kind = kind,
            At = at,
            UserId = actorId,
            Reason = reason,
            CreatedAt = now,
        };
        db.SalesWorkEvents.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), "sales.worktime.correct", "SalesWorkEvent", row.Id.ToString(),
            new { agentId, input.Date, kind = input.Kind, time = WorkTimeMath.Hm(time), reason, replaced = old is null ? null : (object)new { old.Id, at = Local(old.At).ToString("HH:mm") } }, ct);
        return EventView(row, null, null);
    }

    /// <summary>Отменить исправление — с причиной: факт дня возвращается к Linko, запись остаётся в истории. Возвращает ТП исправления.</summary>
    public async Task<long> CancelEventAsync(Guid actorId, Guid eventId, string? reason, Func<long, DateOnly, Task<bool>> canSee, CancellationToken ct)
    {
        var why = Clean(reason, 500) ?? throw new FieldValidationException("Укажите причину отмены.");
        var row = await db.SalesWorkEvents.FirstOrDefaultAsync(e => e.Id == eventId && e.CancelledAt == null, ct) ?? throw new FieldNotFoundException("Исправление не найдено.");
        if (!await canSee(row.LinkoUserId, row.Date))
        {
            throw new FieldNotFoundException("Исправление не найдено.");
        }

        if (row.Kind == SalesWorkEventKind.Start && await ActiveAsync(row.LinkoUserId, row.Date, SalesWorkEventKind.End, ct) is not null)
        {
            throw new FieldConflictException("Сначала отмените или исправьте окончание дня.");
        }

        row.CancelledAt = UtcNow();
        row.CancelledById = actorId;
        row.CancelReason = why;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), "sales.worktime.cancel", "SalesWorkEvent", row.Id.ToString(),
            new { row.LinkoUserId, row.Date, kind = row.Kind.ToString(), at = Local(row.At).ToString("HH:mm"), reason = why }, ct);
        return row.LinkoUserId;
    }

    /// <summary>Настройки допусков и уведомлений — в журнал аудита (было → стало).</summary>
    public async Task<WorkTimeSettingsView> SaveSettingsAsync(Guid actorId, WorkSettingsInput input, CancellationToken ct)
    {
        static void Range(int value, int min, int max, string what)
        {
            if (value < min || value > max)
            {
                throw new FieldValidationException($"{what} — от {min} до {max} минут.");
            }
        }

        Range(input.LateGraceMinutes, 0, 120, "Допуск опоздания");
        Range(input.EarlyLeaveGraceMinutes, 0, 120, "Допуск раннего ухода");
        Range(input.OvertimeMinMinutes, 0, 240, "Порог переработки");
        Range(input.RemindBeforeStartMinutes, 0, 180, "Напоминание до начала смены");
        Range(input.RemindBeforeEndMinutes, 0, 180, "Напоминание до окончания смены");
        var row = await db.SalesWorkSettings.FirstOrDefaultAsync(ct);
        var before = row is null ? null : new
        {
            row.LateGraceMinutes, row.EarlyLeaveGraceMinutes, row.OvertimeMinMinutes, row.HolidaysOff, row.NotifyManagersLate,
            row.NotifyManagersEarlyLeave, row.RemindBeforeStartMinutes, row.RemindBeforeEndMinutes,
        };
        row ??= db.SalesWorkSettings.Add(new SalesWorkSettings()).Entity;
        row.LateGraceMinutes = input.LateGraceMinutes;
        row.EarlyLeaveGraceMinutes = input.EarlyLeaveGraceMinutes;
        row.OvertimeMinMinutes = input.OvertimeMinMinutes;
        row.HolidaysOff = input.HolidaysOff;
        row.NotifyManagersLate = input.NotifyManagersLate;
        row.NotifyManagersEarlyLeave = input.NotifyManagersEarlyLeave;
        row.RemindBeforeStartMinutes = input.RemindBeforeStartMinutes;
        row.RemindBeforeEndMinutes = input.RemindBeforeEndMinutes;
        row.UpdatedAt = UtcNow();
        row.UpdatedById = actorId;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, actorId.ToString(), "sales.worktime.settings", "SalesWorkSettings", "1", new { from = before, to = input }, ct);
        return await SettingsViewAsync(ct);
    }
}
