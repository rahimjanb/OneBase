using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Sales.Access;
using OneBase.Application.Work;
using OneBase.Domain.Sales;
using OneBase.Domain.Work;

namespace OneBase.Application.Sales.WorkTime;

/// <summary>Итог прохода уведомлений: сколько отправлено каждого вида.</summary>
public sealed record WorkNoticeResult(int StartReminders, int EndReminders, int NotStarted, int EarlyLeave);

/// <summary>
/// Уведомления рабочего времени ТП (колокольчик и push): ТП — за N минут до начала и до окончания смены (его пользователь — охват «ТП»);
/// руководителям — РМ и СВР, чей охват продаж включает регион ТП: «не начал день» (смена идёт, допуск прошёл, визитов нет, а данные Linko за
/// это время есть) и «ранний уход» (последний визит Linko раньше окончания смены больше допуска — приходит, когда смена кончилась и визиты за
/// её окончание загружены). Что присылать — «Настройки» рабочего времени. Каждое уведомление — один раз
/// на ТП, дату и вид (sales.WorkNotices): перезапуск и частые проверки не дублируют.
/// </summary>
public sealed class SalesWorkTimeNotifier(IAppDbContext db, SalesWorkTimeService service, UserNotifier notifier, TimeProvider clock)
{
    public const string StartReminder = "start_reminder";
    public const string EndReminder = "end_reminder";
    public const string NotStarted = "not_started";
    public const string EarlyLeave = "early_leave";

    public async Task<WorkNoticeResult> RunAsync(CancellationToken ct)
    {
        var settings = await service.SettingsAsync(ct);
        if (!settings.NotifyManagersLate && !settings.NotifyManagersEarlyLeave && settings.RemindBeforeStartMinutes <= 0 && settings.RemindBeforeEndMinutes <= 0)
        {
            return new WorkNoticeResult(0, 0, 0, 0);
        }

        var today = service.Today;
        var now = SalesWorkTimeService.Local(clock.GetUtcNow());

        // Только ТП с графиком или разовым изменением на сегодня: без плана уведомлять не о чем.
        var planned = await db.SalesWorkSchedules.AsNoTracking().Where(s => s.ValidFrom <= today).Select(s => s.LinkoUserId)
            .Union(db.SalesWorkOverrides.AsNoTracking().Where(o => o.Date == today && o.RemovedAt == null).Select(o => o.LinkoUserId))
            .ToListAsync(ct);
        if (planned.Count == 0)
        {
            return new WorkNoticeResult(0, 0, 0, 0);
        }

        var roster = await service.RosterAsync(SalesScope.Organization, today, today, ct);
        var agents = planned.Distinct().Where(roster.ContainsKey).ToDictionary(id => id, id => roster[id]);
        if (agents.Count == 0)
        {
            return new WorkNoticeResult(0, 0, 0, 0);
        }

        var (rows, _) = await service.TodayAsync(agents, today, ct);
        var sent = (await db.SalesWorkNotices.AsNoTracking().Where(n => n.Date == today).Select(n => new { n.LinkoUserId, n.Kind }).ToListAsync(ct))
            .Select(n => (n.LinkoUserId, n.Kind)).ToHashSet();

        var agentUsers = (await db.SalesUserScopes.AsNoTracking()
                .Where(s => s.Level == SalesScopeLevel.Agent && s.AgentId != null)
                .Join(db.Users.Where(u => u.IsActive), s => s.UserId, u => u.Id, (s, u) => new { Agent = s.AgentId!.Value, u.Id })
                .ToListAsync(ct))
            .GroupBy(x => x.Agent).ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());
        var managers = await ManagersAsync(ct);

        int starts = 0, ends = 0, late = 0, early = 0;
        foreach (var (id, row) in rows)
        {
            var agent = agents[id];
            var link = $"/sales/worktime?date={today:yyyy-MM-dd}&agent={id}";
            if (row.PlanStart is not null && row.PlanEnd is not null)
            {
                var planStart = today.ToDateTime(TimeOnly.Parse(row.PlanStart));
                var planEnd = today.ToDateTime(TimeOnly.Parse(row.PlanEnd));
                if (settings.RemindBeforeStartMinutes > 0 && row.Start is null && now >= planStart.AddMinutes(-settings.RemindBeforeStartMinutes) && now < planStart
                    && !sent.Contains((id, StartReminder)) && agentUsers.GetValueOrDefault(id) is { Count: > 0 } toAgent)
                {
                    if (await SendAsync(id, today, StartReminder, toAgent, $"Смена начинается в {row.PlanStart}",
                            "Начало дня засчитается по первому визиту в Linko.", "/sales/worktime", ct))
                    {
                        starts++;
                    }
                }

                if (settings.RemindBeforeEndMinutes > 0 && row.Status == WorkDayStatus.Working && now >= planEnd.AddMinutes(-settings.RemindBeforeEndMinutes) && now < planEnd
                    && !sent.Contains((id, EndReminder)) && agentUsers.GetValueOrDefault(id) is { Count: > 0 } toAgentEnd)
                {
                    if (await SendAsync(id, today, EndReminder, toAgentEnd, $"Смена заканчивается в {row.PlanEnd}",
                            "Окончание дня засчитается по последнему визиту в Linko.", "/sales/worktime", ct))
                    {
                        ends++;
                    }
                }
            }

            var bosses = Recipients(managers, agent);
            if (bosses.Count == 0)
            {
                continue;
            }

            if (settings.NotifyManagersLate && row.Status == WorkDayStatus.NotStarted && !sent.Contains((id, NotStarted)))
            {
                if (await SendAsync(id, today, NotStarted, bosses, $"Не начал рабочий день: {agent.Name}",
                        $"{agent.RegionName}. Смена с {row.PlanStart}, опаздывает {row.LateNowMinutes} мин.", link, ct))
                {
                    late++;
                }
            }

            if (settings.NotifyManagersEarlyLeave && row.EarlyLeaveMinutes > 0 && row.End is { Source: "linko" } end && !sent.Contains((id, EarlyLeave)))
            {
                if (await SendAsync(id, today, EarlyLeave, bosses, $"Ранний уход: {agent.Name}",
                        $"{agent.RegionName}. Последний визит в {end.Time}, смена до {row.PlanEnd} — раньше на {row.EarlyLeaveMinutes} мин.", link, ct))
                {
                    early++;
                }
            }
        }

        return new WorkNoticeResult(starts, ends, late, early);
    }

    /// <summary>Team — ТП команды СВР (отмечены в окне пользователя): уведомления только о них, а не обо всех ТП его регионов.</summary>
    private sealed record Manager(Guid UserId, SalesScopeLevel Level, HashSet<Guid> Regions, HashSet<long>? Team = null);

    /// <summary>РМ и СВР с охватом продаж (активные): регионы — свои и регионы своих направлений (РМ); у СВР со своей командой — её ТП.</summary>
    private async Task<List<Manager>> ManagersAsync(CancellationToken ct)
    {
        var scopes = await db.SalesUserScopes.AsNoTracking()
            .Where(s => s.Level == SalesScopeLevel.Rm || s.Level == SalesScopeLevel.Supervisor)
            .Join(db.Users.Where(u => u.IsActive), s => s.UserId, u => u.Id, (s, u) => s)
            .ToListAsync(ct);
        if (scopes.Count == 0)
        {
            return [];
        }

        var byDirection = await db.SalesRegions.AsNoTracking().Where(r => r.DirectionId != null).Select(r => new { r.Id, Direction = r.DirectionId!.Value }).ToListAsync(ct);
        return scopes.Select(s => new Manager(s.UserId, s.Level,
            s.RegionIds.Concat(s.Level == SalesScopeLevel.Rm ? byDirection.Where(r => s.DirectionIds.Contains(r.Direction)).Select(r => r.Id) : []).ToHashSet(),
            s.Level == SalesScopeLevel.Supervisor && s.TeamAgentIds.Count > 0 ? s.TeamAgentIds.ToHashSet() : null)).ToList();
    }

    private static List<Guid> Recipients(List<Manager> managers, WorkAgentRef agent)
    {
        var region = Guid.TryParse(agent.RegionId, out var r) ? r : (Guid?)null;
        return managers.Where(m => m.Team is { } team ? team.Contains(agent.Id) : region is { } x && m.Regions.Contains(x))
            .Select(m => m.UserId).Distinct().ToList();
    }

    /// <summary>Отметка «отправлено» и уведомления — одним сохранением; отметка уже есть (другой экземпляр службы) — ничего не отправляется.</summary>
    private async Task<bool> SendAsync(long agent, DateOnly date, string kind, IReadOnlyCollection<Guid> to, string title, string body, string link, CancellationToken ct)
    {
        var notice = new SalesWorkNotice { LinkoUserId = agent, Date = date, Kind = kind, SentAt = clock.GetUtcNow().ToUniversalTime() };
        db.SalesWorkNotices.Add(notice);
        foreach (var user in to)
        {
            notifier.Notify(user, UserNotificationKind.WorkTime, title, body, link);
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is System.Data.Common.DbException { SqlState: "23505" })
        {
            foreach (var entry in db.ChangeTracker.Entries().Where(x => x.State == EntityState.Added).ToList())
            {
                entry.State = EntityState.Detached;
            }

            return false;
        }
    }
}
