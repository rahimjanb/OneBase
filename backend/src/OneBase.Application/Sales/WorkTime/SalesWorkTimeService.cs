using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Sales.Access;
using OneBase.Domain.Sales;

namespace OneBase.Application.Sales.WorkTime;

/// <summary>ТП в рабочем времени: имя, регион (подразделение), РМ (направление) и супервайзер — как в «Агентах» этого месяца.</summary>
public sealed record WorkAgentRef(long Id, string Name, string? RegionId, string RegionName, string? DirectionId, string? DirectionName, string? Supervisor);

/// <summary>Отметка факта: время «ЧЧ:ММ» и источник — linko (визит) или correction (исправление руководителя).</summary>
public sealed record WorkMarkView(string Time, string Source);

/// <summary>
/// Строка дня ТП: план (PlanBasis — none / schedule / override / holiday, PlanTitle — «09:00–18:00, перерыв 13:00–14:00», «Выходной»,
/// «Праздник: …»), факт, итог расчёта (WorkTimeMath) и LastLinkoMark — последняя отметка визита Linko идущего дня (для сведения, не окончание).
/// </summary>
public sealed record WorkDayRow(
    long AgentId,
    string Name,
    string? RegionId,
    string RegionName,
    string? DirectionName,
    string? Supervisor,
    DateOnly Date,
    string PlanBasis,
    string? PlanTitle,
    string? PlanStart,
    string? PlanEnd,
    WorkMarkView? Start,
    WorkMarkView? End,
    string? LastLinkoMark,
    string Status,
    int? LateMinutes,
    int? EarlyLeaveMinutes,
    int? OvertimeMinutes,
    int? WorkedMinutes,
    int? PlannedMinutes,
    bool FullDay,
    int? LateNowMinutes,
    int? RemainingMinutes);

public sealed record WorkOption(string Id, string Name);

/// <summary>Справочники фильтров: подразделения (регионы), РМ (направления), супервайзеры, ТП — только видимые в охвате.</summary>
public sealed record WorkFilterOptions(IReadOnlyList<WorkOption> Regions, IReadOnlyList<WorkOption> Directions, IReadOnlyList<string> Supervisors, IReadOnlyList<WorkOption> Agents);

/// <summary>Фильтр: подразделение, РМ, супервайзер, ТП, статус (код WorkDayStatus или late — опоздание, early — ранний уход).</summary>
public sealed record WorkFilter(Guid? RegionId = null, Guid? DirectionId = null, string? Supervisor = null, long? AgentId = null, string? Status = null);

public sealed record WorkTimeSettingsView(
    int LateGraceMinutes,
    int EarlyLeaveGraceMinutes,
    int OvertimeMinMinutes,
    bool HolidaysOff,
    bool NotifyManagersLate,
    bool NotifyManagersEarlyLeave,
    int RemindBeforeStartMinutes,
    int RemindBeforeEndMinutes,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);

/// <summary>Счётчики дня для плашек над таблицей.</summary>
public sealed record WorkDayCounts(int Agents, int Planned, int Working, int Finished, int NotStarted, int Late, int EarlyLeave, int Absent, int DayOff, int NoSchedule);

/// <summary>Таблица дня руководителя. Now — «ЧЧ:ММ», если день сегодняшний. LinkoSyncedAt — когда последний раз загружены визиты Linko.</summary>
public sealed record WorkDayTable(
    DateOnly Date,
    string? Now,
    IReadOnlyList<WorkDayRow> Rows,
    WorkDayCounts Counts,
    WorkFilterOptions Options,
    WorkTimeSettingsView Settings,
    DateTimeOffset? LinkoSyncedAt);

/// <summary>
/// Итоги ТП за период (по прошедшим дням и сегодняшнему): рабочих дней по плану, начатых, полных; опоздания и ранние уходы — сколько раз и
/// минут; отработано и по плану, минут; прогулы (отсутствовал), переработка (минут), работа в выходной (дней), без окончания, без графика.
/// </summary>
public sealed record WorkReportRow(
    long AgentId,
    string Name,
    string RegionName,
    string? DirectionName,
    string? Supervisor,
    int PlannedDays,
    int StartedDays,
    int FullDays,
    int LateCount,
    int LateMinutes,
    int EarlyLeaveCount,
    int EarlyLeaveMinutes,
    int WorkedMinutes,
    int PlannedMinutes,
    int Absences,
    int OvertimeMinutes,
    int DayOffWorkDays,
    int NoEndDays,
    int NoScheduleDays);

public sealed record WorkReport(DateOnly From, DateOnly To, IReadOnlyList<WorkReportRow> Rows, WorkReportRow Total, IReadOnlyList<WorkDayRow> Days,
    WorkFilterOptions Options, WorkTimeSettingsView Settings, DateTimeOffset? LinkoSyncedAt);

public sealed record WorkShiftView(string Start, string End, string? BreakStart, string? BreakEnd);

/// <summary>Версия графика: с какой даты, сетка (7 дней, null — выходной), подпись, кто и когда. Current — действует сегодня.</summary>
public sealed record WorkScheduleView(Guid Id, DateOnly ValidFrom, bool Cleared, IReadOnlyList<WorkShiftView?> Days, string Title, string? Note, string? CreatedBy,
    DateTimeOffset CreatedAt, bool Current);

public sealed record WorkOverrideView(Guid Id, DateOnly Date, bool Works, WorkShiftView? Shift, string? Reason, string? CreatedBy, DateTimeOffset CreatedAt,
    DateTimeOffset? RemovedAt, string? RemovedBy);

/// <summary>Исправление руководителя: дата, вид (start / end), время, кто и когда записал, причина; отменённое — кем и почему.</summary>
public sealed record WorkEventView(Guid Id, DateOnly Date, string Kind, string Time, DateTimeOffset At, DateTimeOffset CreatedAt, string? By,
    string? Reason, DateTimeOffset? CancelledAt, string? CancelledBy, string? CancelReason);

/// <summary>
/// Рабочее время ТП: текущий график и история версий, разовые изменения, дни периода, исправления (с отменёнными), итоги. Today — сегодняшний
/// день (для «Мой рабочий график»), CanManage — руководитель с правом графиков.
/// </summary>
public sealed record WorkAgentView(
    WorkAgentRef Agent,
    WorkScheduleView? Current,
    IReadOnlyList<WorkScheduleView> History,
    IReadOnlyList<WorkOverrideView> Overrides,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<WorkDayRow> Days,
    WorkReportRow Totals,
    IReadOnlyList<WorkEventView> Events,
    WorkDayRow Today,
    string Now,
    bool IsMe,
    bool CanManage,
    WorkTimeSettingsView Settings,
    DateTimeOffset? LinkoSyncedAt);

/// <summary>
/// Рабочее время ТП: графики (версии с даты, массовое назначение, разовые изменения на дату), факт дня из Linko (первая и последняя выполненная
/// отметка визита — как «Маршрут и GPS»; кнопок у ТП нет), исправления руководителя (сильнее Linko), расчёт опозданий, раннего ухода,
/// переработки и отработанного времени — на сервере (WorkTimeMath). Охват — охват «Продаж»: РМ и СВР — ТП своих регионов, ТП — только себя.
/// </summary>
public sealed partial class SalesWorkTimeService(IAppDbContext db, SalesDataLoader loader, IAuditLogger audit, TimeProvider clock)
{
    /// <summary>Длиннейший период отчёта и карточки ТП, дней.</summary>
    public const int MaxDays = 93;

    private sealed class Context
    {
        public required SalesWorkSettings Settings { get; init; }
        public required Dictionary<long, List<SalesWorkSchedule>> Schedules { get; init; }
        public required Dictionary<(long, DateOnly), SalesWorkOverride> Overrides { get; init; }
        public required Dictionary<DateOnly, string> Holidays { get; init; }
        public required Dictionary<(long, DateOnly), SalesWorkEvent> Starts { get; init; }
        public required Dictionary<(long, DateOnly), SalesWorkEvent> Ends { get; init; }
        public required Dictionary<(long, DateOnly), (DateTime First, DateTime Last)> Linko { get; init; }
        public required DateTimeOffset? LinkoSyncedAt { get; init; }
        public required DateTime Now { get; init; }
        public Dictionary<Guid, IReadOnlyList<WorkShift?>> Weeks { get; } = [];

        public IReadOnlyList<WorkShift?> Week(SalesWorkSchedule s)
        {
            if (!Weeks.TryGetValue(s.Id, out var week))
            {
                week = SalesWorkWeek.Parse(s.DaysJson);
                Weeks[s.Id] = week;
            }

            return week;
        }

        public WorkCoverage Coverage => new(LinkoSyncedAt?.ToOffset(FieldClock.Offset).DateTime);
    }

    public static DateTime Local(DateTimeOffset at) => at.ToOffset(FieldClock.Offset).DateTime;

    private DateTime NowLocal() => Local(clock.GetUtcNow());

    /// <summary>Сейчас в UTC: PostgreSQL (timestamptz) принимает только нулевое смещение.</summary>
    private DateTimeOffset UtcNow() => clock.GetUtcNow().ToUniversalTime();

    /// <summary>Сегодня по часам организации (Ташкент) — по часам службы.</summary>
    public DateOnly Today => DateOnly.FromDateTime(NowLocal());

    public async Task<SalesWorkSettings> SettingsAsync(CancellationToken ct) =>
        await db.SalesWorkSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new SalesWorkSettings();

    public async Task<WorkTimeSettingsView> SettingsViewAsync(CancellationToken ct) => await ViewAsync(await SettingsAsync(ct), ct);

    private async Task<WorkTimeSettingsView> ViewAsync(SalesWorkSettings s, CancellationToken ct) => new(
        s.LateGraceMinutes, s.EarlyLeaveGraceMinutes, s.OvertimeMinMinutes, s.HolidaysOff, s.NotifyManagersLate, s.NotifyManagersEarlyLeave,
        s.RemindBeforeStartMinutes, s.RemindBeforeEndMinutes, s.UpdatedAt,
        s.UpdatedById is { } by ? await db.Users.AsNoTracking().Where(u => u.Id == by).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null);

    /// <summary>
    /// ТП охвата за месяцы периода (будущие месяцы — по текущему): как в «Агентах» (без вакансий); у ТП, сменившего регион, — последний месяц.
    /// ТП, которого в месяцах периода нет ни у кого (1-е число утром — ещё ни продаж, ни визитов, ни плана; весь месяц не выходил), — по
    /// предыдущему месяцу: иначе его нет в таблице дня, ему не приходит напоминание, руководителю — «не начал день», а прогулы — не в отчёте.
    /// ТП, перешедший в чужой регион, у прежнего руководителя не остаётся: он уже есть в месяце периода у другого охвата.
    /// </summary>
    public async Task<Dictionary<long, WorkAgentRef>> RosterAsync(SalesScope scope, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var today = Today;
        var last = to > today ? today : to;
        var first = from > last ? last : from;
        var result = new Dictionary<long, WorkAgentRef>();
        var present = new HashSet<long>();
        var firstMonth = new DateOnly(first.Year, first.Month, 1);
        for (var m = firstMonth; m <= last; m = m.AddMonths(1))
        {
            var analytics = await loader.LoadAsync(m.Year, m.Month, ct);
            present.UnionWith(analytics.CachedAgents(SalesScope.Organization.Visibility).Agents.Select(a => a.AgentId));
            foreach (var a in analytics.CachedAgents(scope.Visibility).Agents.Where(a => !a.IsVacancy))
            {
                result[a.AgentId] = Ref(a);
            }
        }

        var before = firstMonth.AddMonths(-1);
        foreach (var a in (await loader.LoadAsync(before.Year, before.Month, ct)).CachedAgents(scope.Visibility).Agents
                     .Where(a => !a.IsVacancy && !present.Contains(a.AgentId)))
        {
            result.TryAdd(a.AgentId, Ref(a));
        }

        return result;

        static WorkAgentRef Ref(Metrics.AgentCardRow a) => new(a.AgentId, a.Name, a.RegionId, a.RegionName, a.DirectionId, a.DirectionName, a.Supervisor);
    }

    /// <summary>
    /// ТП, если он виден охвату на дату (месяц даты; ТП, которого в этом месяце ещё нигде нет, — по предыдущему, см. RosterAsync); вся
    /// организация видит любого ТП Linko. null — не виден (для API — 404, как будто его нет).
    /// </summary>
    public async Task<WorkAgentRef?> VisibleAgentAsync(SalesScope scope, long agentId, DateOnly date, CancellationToken ct)
    {
        if (scope.IsAgent && scope.AgentId != agentId)
        {
            return null;
        }

        var roster = await RosterAsync(scope, date, date, ct);
        if (roster.TryGetValue(agentId, out var agent))
        {
            return agent;
        }

        if (!scope.IsOrganization && !scope.IsAgent)
        {
            return null;
        }

        var user = await db.LinkoUsers.AsNoTracking().Where(u => u.Id == agentId).Select(u => new { u.FirstName, u.SecondName }).FirstOrDefaultAsync(ct);
        if (user is null)
        {
            return null;
        }

        var name = string.Join(' ', new[] { user.FirstName, user.SecondName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return new WorkAgentRef(agentId, name.Length > 0 ? name : $"ТП {agentId}", null, "—", null, null, null);
    }

    private async Task<Context> LoadAsync(IReadOnlyCollection<long> agentIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var ids = agentIds.Distinct().ToList();
        var settings = await SettingsAsync(ct);
        var schedules = await db.SalesWorkSchedules.AsNoTracking().Where(s => ids.Contains(s.LinkoUserId) && s.ValidFrom <= to)
            .OrderBy(s => s.ValidFrom).ThenBy(s => s.CreatedAt).ToListAsync(ct);
        var overrides = await db.SalesWorkOverrides.AsNoTracking()
            .Where(o => ids.Contains(o.LinkoUserId) && o.Date >= from && o.Date <= to && o.RemovedAt == null).ToListAsync(ct);
        var holidays = settings.HolidaysOff
            ? await db.SalesHolidays.AsNoTracking().Where(h => h.Date >= from && h.Date <= to).ToDictionaryAsync(h => h.Date, h => h.Name, ct)
            : [];
        var events = await db.SalesWorkEvents.AsNoTracking()
            .Where(e => ids.Contains(e.LinkoUserId) && e.Date >= from && e.Date <= to && e.CancelledAt == null).ToListAsync(ct);
        var linko = (await db.LinkoVisits.AsNoTracking()
                .Where(v => v.UserId != null && ids.Contains(v.UserId.Value) && v.Day >= from && v.Day <= to && v.Status == "done")
                .GroupBy(v => new { v.UserId, v.Day })
                .Select(g => new { Agent = g.Key.UserId!.Value, g.Key.Day, First = g.Min(v => v.Date), Last = g.Max(v => v.Date) })
                .ToListAsync(ct))
            .ToDictionary(m => (m.Agent, m.Day), m => (m.First, m.Last));
        var synced = await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "visits").Select(s => s.LastSuccessAt).FirstOrDefaultAsync(ct);

        return new Context
        {
            Settings = settings,
            Schedules = schedules.GroupBy(s => s.LinkoUserId).ToDictionary(g => g.Key, g => g.ToList()),
            Overrides = overrides.GroupBy(o => (o.LinkoUserId, o.Date)).ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.CreatedAt).First()),
            Holidays = holidays,
            Starts = events.Where(e => e.Kind == SalesWorkEventKind.Start).GroupBy(e => (e.LinkoUserId, e.Date)).ToDictionary(g => g.Key, g => g.First()),
            Ends = events.Where(e => e.Kind == SalesWorkEventKind.End).GroupBy(e => (e.LinkoUserId, e.Date)).ToDictionary(g => g.Key, g => g.First()),
            Linko = linko,
            LinkoSyncedAt = synced,
            Now = NowLocal(),
        };
    }

    /// <summary>Действующая на дату версия графика (последняя по дате начала, при равных — последняя созданная) или null.</summary>
    private static SalesWorkSchedule? VersionOn(List<SalesWorkSchedule>? versions, DateOnly date)
    {
        if (versions is null)
        {
            return null;
        }

        SalesWorkSchedule? found = null;
        foreach (var v in versions)
        {
            if (v.ValidFrom <= date)
            {
                found = v;
            }
        }

        return found;
    }

    private static WorkPlan PlanOf(Context ctx, long agent, DateOnly date)
    {
        if (ctx.Overrides.TryGetValue((agent, date), out var o))
        {
            return new WorkPlan(WorkPlanBasis.Override, o.Works && o.Start is { } s && o.End is { } e ? new WorkShift(s, e, o.BreakStart, o.BreakEnd) : null, o.Reason);
        }

        var version = VersionOn(ctx.Schedules.GetValueOrDefault(agent), date);
        if (version is null || version.Cleared)
        {
            return WorkPlan.NoSchedule;
        }

        if (ctx.Holidays.TryGetValue(date, out var holiday))
        {
            return new WorkPlan(WorkPlanBasis.Holiday, null, holiday);
        }

        return new WorkPlan(WorkPlanBasis.Schedule, SalesWorkWeek.Of(ctx.Week(version), date));
    }

    private static WorkMark? MarkOf(SalesWorkEvent? e) => e is null ? null : new WorkMark(Local(e.At), "correction");

    private static DateTime ToMinute(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute, t.Kind);

    private static WorkMarkView? ViewOf(WorkMark? mark) => mark is null ? null : new WorkMarkView(mark.At.ToString("HH:mm"), mark.Source);

    private static WorkDayRow Evaluate(Context ctx, WorkAgentRef agent, DateOnly date)
    {
        var plan = PlanOf(ctx, agent.Id, date);
        var today = DateOnly.FromDateTime(ctx.Now);
        var startEvent = ctx.Starts.GetValueOrDefault((agent.Id, date));
        var endEvent = ctx.Ends.GetValueOrDefault((agent.Id, date));
        WorkMark? linkoFirst = null, linkoLast = null;
        if (ctx.Linko.TryGetValue((agent.Id, date), out var l))
        {
            // Визит Linko — с секундами, а на экране и в исправлениях время до минуты: считаем от показанного (10:01:21 при смене с 09:00 — опоздание 1 ч 01 мин, а не 1 ч 02 мин).
            linkoFirst = new WorkMark(ToMinute(l.First), "linko");
            linkoLast = new WorkMark(ToMinute(l.Last), "linko");
        }

        // Последний визит Linko — окончание за прошедший день, а сегодня — когда смена по графику кончилась и визиты загружены за её окончание
        // (иначе вечером ТП, ушедший в 17:00, весь вечер «работает»).
        var dayOver = date < today || (date == today && plan.Shift is { } shiftToday && ctx.Coverage.Covers(date.ToDateTime(shiftToday.End)));
        var fact = WorkTimeMath.PickFact(MarkOf(startEvent), MarkOf(endEvent), linkoFirst, linkoLast, dayOver);
        var r = WorkTimeMath.Evaluate(date, plan, fact, WorkRules.Of(ctx.Settings), ctx.Now, ctx.Coverage);
        var title = plan.Basis switch
        {
            WorkPlanBasis.None => null,
            WorkPlanBasis.Holiday => $"Праздник: {plan.Note}",
            _ when plan.Shift is { } s => s.Title,
            WorkPlanBasis.Override => "Выходной (разово)",
            _ => "Выходной",
        };
        var lastLinko = date == today && fact.End is null && linkoLast is not null ? linkoLast.At.ToString("HH:mm") : null;
        return new WorkDayRow(agent.Id, agent.Name, agent.RegionId, agent.RegionName, agent.DirectionName, agent.Supervisor, date,
            plan.Basis.ToString().ToLowerInvariant(), title, plan.Shift is { } p ? WorkTimeMath.Hm(p.Start) : null, plan.Shift is { } q ? WorkTimeMath.Hm(q.End) : null,
            ViewOf(fact.Start), ViewOf(fact.End), lastLinko,
            r.Status, r.LateMinutes, r.EarlyLeaveMinutes, r.OvertimeMinutes, r.WorkedMinutes, r.PlannedMinutes, r.FullDay, r.LateNowMinutes, r.RemainingMinutes);
    }

    private static IEnumerable<WorkAgentRef> Filtered(IEnumerable<WorkAgentRef> agents, WorkFilter f) => agents
        .Where(a => f.RegionId is null || a.RegionId == f.RegionId.ToString())
        .Where(a => f.DirectionId is null || a.DirectionId == f.DirectionId.ToString())
        .Where(a => string.IsNullOrWhiteSpace(f.Supervisor) || string.Equals(a.Supervisor, f.Supervisor.Trim(), StringComparison.OrdinalIgnoreCase))
        .Where(a => f.AgentId is null || a.Id == f.AgentId);

    private static bool StatusMatches(WorkDayRow row, string? status) => string.IsNullOrWhiteSpace(status) || status switch
    {
        "late" => row.LateMinutes > 0 || row.Status == WorkDayStatus.NotStarted,
        "early" => row.EarlyLeaveMinutes > 0,
        "overtime" => row.OvertimeMinutes > 0,
        _ => row.Status == status,
    };

    private static WorkFilterOptions OptionsOf(IReadOnlyCollection<WorkAgentRef> agents) => new(
        agents.Where(a => a.RegionId is not null).GroupBy(a => a.RegionId!).Select(g => new WorkOption(g.Key, g.First().RegionName)).OrderBy(o => o.Name).ToList(),
        agents.Where(a => a.DirectionId is not null).GroupBy(a => a.DirectionId!).Select(g => new WorkOption(g.Key, g.First().DirectionName ?? "—")).OrderBy(o => o.Name).ToList(),
        agents.Select(a => a.Supervisor).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList(),
        agents.OrderBy(a => a.Name).Select(a => new WorkOption(a.Id.ToString(), a.Name)).ToList());

    /// <summary>Таблица дня руководителя: ТП охвата с планом, фактом и итогом.</summary>
    public async Task<WorkDayTable> DayAsync(SalesScope scope, DateOnly date, WorkFilter filter, CancellationToken ct)
    {
        var roster = await RosterAsync(scope, date, date, ct);
        var agents = Filtered(roster.Values, filter).ToList();
        var ctx = await LoadAsync(agents.Select(a => a.Id).ToList(), date, date, ct);
        var all = agents.Select(a => Evaluate(ctx, a, date)).ToList();
        var rows = all.Where(r => StatusMatches(r, filter.Status)).OrderBy(r => r.RegionName).ThenBy(r => r.Name).ToList();
        var counts = new WorkDayCounts(
            all.Count,
            all.Count(r => r.PlanStart is not null),
            all.Count(r => r.Status == WorkDayStatus.Working),
            all.Count(r => r.Status == WorkDayStatus.Finished),
            all.Count(r => r.Status == WorkDayStatus.NotStarted),
            all.Count(r => r.LateMinutes > 0 || r.Status == WorkDayStatus.NotStarted),
            all.Count(r => r.EarlyLeaveMinutes > 0),
            all.Count(r => r.Status == WorkDayStatus.Absent),
            all.Count(r => r.Status == WorkDayStatus.DayOff),
            all.Count(r => r.Status == WorkDayStatus.NoSchedule));
        return new WorkDayTable(date, date == DateOnly.FromDateTime(ctx.Now) ? ctx.Now.ToString("HH:mm") : null, rows, counts, OptionsOf(roster.Values),
            await ViewAsync(ctx.Settings, ct), ctx.LinkoSyncedAt);
    }

    private static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            yield return d;
        }
    }

    /// <summary>Итоги по дням ТП (будущие дни не считаются).</summary>
    public static WorkReportRow Totals(WorkAgentRef agent, IEnumerable<WorkDayRow> days)
    {
        var list = days.Where(d => d.Status != WorkDayStatus.Future).ToList();
        return new WorkReportRow(agent.Id, agent.Name, agent.RegionName, agent.DirectionName, agent.Supervisor,
            list.Count(d => d.PlanStart is not null),
            list.Count(d => d.Start is not null),
            list.Count(d => d.FullDay),
            list.Count(d => d.LateMinutes > 0),
            list.Sum(d => d.LateMinutes ?? 0),
            list.Count(d => d.EarlyLeaveMinutes > 0),
            list.Sum(d => d.EarlyLeaveMinutes ?? 0),
            list.Sum(d => d.WorkedMinutes ?? 0),
            list.Where(d => d.Status is WorkDayStatus.Finished or WorkDayStatus.Working or WorkDayStatus.NoEnd or WorkDayStatus.Absent or WorkDayStatus.NotStarted
                    or WorkDayStatus.Upcoming or WorkDayStatus.WaitingData)
                .Sum(d => d.PlannedMinutes ?? 0),
            list.Count(d => d.Status == WorkDayStatus.Absent),
            list.Sum(d => d.OvertimeMinutes ?? 0),
            list.Count(d => d.Status == WorkDayStatus.DayOffWork),
            list.Count(d => d.Status == WorkDayStatus.NoEnd),
            list.Count(d => d.Status == WorkDayStatus.NoSchedule));
    }

    private static WorkReportRow Sum(IReadOnlyCollection<WorkReportRow> rows) => new(0, "Итого", "", null, null,
        rows.Sum(r => r.PlannedDays), rows.Sum(r => r.StartedDays), rows.Sum(r => r.FullDays), rows.Sum(r => r.LateCount), rows.Sum(r => r.LateMinutes),
        rows.Sum(r => r.EarlyLeaveCount), rows.Sum(r => r.EarlyLeaveMinutes), rows.Sum(r => r.WorkedMinutes), rows.Sum(r => r.PlannedMinutes),
        rows.Sum(r => r.Absences), rows.Sum(r => r.OvertimeMinutes), rows.Sum(r => r.DayOffWorkDays), rows.Sum(r => r.NoEndDays), rows.Sum(r => r.NoScheduleDays));

    /// <summary>Период: по умолчанию — с 1-го числа месяца конца по сегодня; не длиннее MaxDays.</summary>
    public (DateOnly From, DateOnly To) Period(DateOnly? from, DateOnly? to)
    {
        var today = Today;
        var end = to ?? today;
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start < today.AddYears(-3) || end > today.AddYears(1))
        {
            throw new FieldValidationException("Период — не раньше трёх лет назад и не дальше года вперёд.");
        }

        if (start > end)
        {
            throw new FieldValidationException("Начало периода позже конца.");
        }

        if (end.DayNumber - start.DayNumber + 1 > MaxDays)
        {
            throw new FieldValidationException($"Период — не длиннее {MaxDays} дней.");
        }

        return (start, end);
    }

    /// <summary>Отчёт за период: итоги по ТП охвата (только ТП, у которых в периоде есть график или отметки) и все их дни.</summary>
    public async Task<WorkReport> ReportAsync(SalesScope scope, DateOnly from, DateOnly to, WorkFilter filter, CancellationToken ct)
    {
        var roster = await RosterAsync(scope, from, to, ct);
        var agents = Filtered(roster.Values, filter).ToList();
        var ctx = await LoadAsync(agents.Select(a => a.Id).ToList(), from, to, ct);
        var today = DateOnly.FromDateTime(ctx.Now);
        var last = to > today ? today : to;
        var rows = new List<WorkReportRow>();
        var days = new List<WorkDayRow>();
        foreach (var agent in agents.OrderBy(a => a.RegionName).ThenBy(a => a.Name))
        {
            var agentDays = Days(from, last).Select(d => Evaluate(ctx, agent, d)).ToList();
            if (agentDays.All(d => d.Status == WorkDayStatus.NoSchedule && d.Start is null))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(filter.Status) && !agentDays.Any(d => StatusMatches(d, filter.Status)))
            {
                continue;
            }

            rows.Add(Totals(agent, agentDays));
            days.AddRange(agentDays);
        }

        return new WorkReport(from, to, rows, Sum(rows), days, OptionsOf(roster.Values), await ViewAsync(ctx.Settings, ct), ctx.LinkoSyncedAt);
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var list = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return list.Count == 0 ? [] : await db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    private static WorkShiftView ShiftView(WorkShift s) =>
        new(WorkTimeMath.Hm(s.Start), WorkTimeMath.Hm(s.End), s.BreakStart is { } b ? WorkTimeMath.Hm(b) : null, s.BreakEnd is { } e ? WorkTimeMath.Hm(e) : null);

    /// <summary>Рабочее время ТП за период (уже проверенного охватом): график и история, разовые изменения, дни, отметки, итоги.</summary>
    public async Task<WorkAgentView> AgentAsync(WorkAgentRef agent, DateOnly from, DateOnly to, bool isMe, bool canManage, CancellationToken ct)
    {
        var today = Today;
        var ctx = await LoadAsync([agent.Id], from < today ? from : today, to > today ? to : today, ct);
        var days = Days(from, to).Select(d => Evaluate(ctx, agent, d)).OrderByDescending(d => d.Date).ToList();
        var todayRow = Evaluate(ctx, agent, DateOnly.FromDateTime(ctx.Now));
        var versions = await db.SalesWorkSchedules.AsNoTracking().Where(s => s.LinkoUserId == agent.Id).OrderBy(s => s.ValidFrom).ThenBy(s => s.CreatedAt).ToListAsync(ct);
        var overrides = await db.SalesWorkOverrides.AsNoTracking().Where(o => o.LinkoUserId == agent.Id && o.Date >= from.AddDays(-31))
            .OrderByDescending(o => o.Date).ThenByDescending(o => o.CreatedAt).Take(200).ToListAsync(ct);
        var events = await db.SalesWorkEvents.AsNoTracking().Where(e => e.LinkoUserId == agent.Id && e.Date >= from && e.Date <= to)
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.At).ToListAsync(ct);
        var names = await NamesAsync(versions.Select(v => v.CreatedById).Concat(overrides.SelectMany(o => new[] { o.CreatedById, o.RemovedById }))
            .Concat(events.SelectMany(e => new[] { e.UserId, e.CancelledById })), ct);
        string? Name(Guid? id) => id is { } x ? names.GetValueOrDefault(x) : null;

        var current = VersionOn(versions, today);
        var history = versions.Select(v =>
        {
            var week = SalesWorkWeek.Parse(v.DaysJson);
            return new WorkScheduleView(v.Id, v.ValidFrom, v.Cleared, week.Select(s => s is null ? null : ShiftView(s)).ToList(),
                v.Cleared ? "Без графика" : SalesWorkWeek.Title(week), v.Note, Name(v.CreatedById), v.CreatedAt, v.Id == current?.Id);
        }).Reverse().ToList();
        return new WorkAgentView(
            agent,
            history.FirstOrDefault(h => h.Current) is { Cleared: false } c ? c : null,
            history,
            overrides.Select(o => new WorkOverrideView(o.Id, o.Date, o.Works, o.Works && o.Start is { } s && o.End is { } e ? ShiftView(new WorkShift(s, e, o.BreakStart, o.BreakEnd)) : null,
                o.Reason, Name(o.CreatedById), o.CreatedAt, o.RemovedAt, Name(o.RemovedById))).ToList(),
            from,
            to,
            days,
            Totals(agent, days),
            events.Select(e => EventView(e, Name(e.UserId), Name(e.CancelledById))).ToList(),
            todayRow,
            ctx.Now.ToString("HH:mm"),
            isMe,
            canManage,
            await ViewAsync(ctx.Settings, ct),
            ctx.LinkoSyncedAt);
    }

    /// <summary>План и итог одного дня ТП — для уведомлений.</summary>
    internal async Task<(Dictionary<long, WorkDayRow> Rows, SalesWorkSettings Settings)> TodayAsync(IReadOnlyDictionary<long, WorkAgentRef> agents, DateOnly date, CancellationToken ct)
    {
        var ctx = await LoadAsync(agents.Keys.ToList(), date, date, ct);
        return (agents.Values.ToDictionary(a => a.Id, a => Evaluate(ctx, a, date)), ctx.Settings);
    }
}
