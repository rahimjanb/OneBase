using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Hr;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Sales.WorkTime;
using OneBase.Domain.Hr;

namespace OneBase.Application.Sales.Rms;

/// <summary>
/// Люди РМ на экране «Все РМ» поверх кэша аналитики (меняются не с данными Linko, поэтому считаются на каждый запрос):
/// кадры — «Численность по регионам» HR: регионы продаж РМ сопоставляются с участками HR по названию (как в «Численности» и «Агентах на
/// замену»), у участка — план ТП и СВР (норматив «Штата и норматива»), факт (вводят РМ и HR), нехватка и вакансии;
/// опоздания — отчёт «Рабочего времени» за месяц экрана по сегодня: опоздания, минуты, прогулы и ранние уходы ТП команды (у ТП с графиком).
/// Ошибка одного источника не ломает экран: этот блок просто не показывается.
/// </summary>
public sealed class RmsPeopleService(IAppDbContext db, SalesWorkTimeService worktime, ILogger<RmsPeopleService> log)
{
    /// <summary>Регион продаж РМ: направление (Id РМ на экране), название региона.</summary>
    public sealed record SalesRegionRef(string Rm, string Name);

    public async Task<RmsView> AttachAsync(RmsView view, SalesScope scope, CancellationToken ct)
    {
        if (view.Managers.Count == 0)
        {
            return view;
        }

        var staff = await StaffAsync(view, scope, ct);
        var window = Window(view.Period, worktime.Today);
        var work = window is { } w ? await WorkAsync(scope, w.From, w.To, ct) : null;
        var lates = work is null ? null : LatesOf(view.Managers, work.Rows);
        var managers = view.Managers.Select(m => m with
        {
            Staff = staff?.ByRm.GetValueOrDefault(m.Id),
            Lates = lates?.ByRm.GetValueOrDefault(m.Id),
            Work = lates?.Work.GetValueOrDefault(m.Id),
        }).ToList();
        return view with
        {
            Managers = managers,
            TotalStaff = staff?.Total,
            TotalLates = lates?.Total,
            WorkFrom = work is null ? null : window?.From,
            WorkTo = work is null ? null : window?.To,
        };
    }

    /// <summary>Окно опозданий: месяц экрана с 1-го числа по сегодня (закрытый — целиком); месяц ещё не начался — null.</summary>
    public static (DateOnly From, DateOnly To)? Window(PeriodInfo period, DateOnly today)
    {
        var from = new DateOnly(period.Year, period.Month, 1);
        var end = from.AddMonths(1).AddDays(-1);
        return from > today ? null : (from, end < today ? end : today);
    }

    private async Task<StaffResult?> StaffAsync(RmsView view, SalesScope scope, CancellationToken ct)
    {
        try
        {
            var ids = view.Managers.Select(m => Guid.TryParse(m.Id, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).ToList();
            var visible = scope.IsOrganization ? null : scope.RegionIds.ToList();
            var regions = await db.SalesRegions.AsNoTracking()
                .Where(r => r.DirectionId != null && ids.Contains(r.DirectionId.Value) && (visible == null || visible.Contains(r.Id)))
                .Select(r => new { Direction = r.DirectionId!.Value, r.Name })
                .ToListAsync(ct);
            var nodes = await db.HrOrgNodes.AsNoTracking().Where(n => n.Kind == HrOrgKinds.Region).ToListAsync(ct);
            return StaffOf(regions.Select(r => new SalesRegionRef(r.Direction.ToString(), r.Name)).ToList(), nodes);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "«Все РМ»: кадры HR не посчитаны");
            return null;
        }
    }

    private async Task<WorkReport?> WorkAsync(SalesScope scope, DateOnly from, DateOnly to, CancellationToken ct)
    {
        try
        {
            return await worktime.ReportAsync(scope, from, to, new WorkFilter(), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "«Все РМ»: опоздания не посчитаны");
            return null;
        }
    }

    public sealed record StaffResult(IReadOnlyDictionary<string, RmStaff> ByRm, RmStaff? Total);

    /// <summary>
    /// Кадры по РМ: его регионы продаж → участки HR (MatchRegion по названию; несовпавшие регионы не считаются), участок у РМ — один раз, даже
    /// если с ним совпали несколько регионов. Total — по всем участкам экрана без повторов (участок двух РМ — один раз). РМ без участков — нет в ByRm.
    /// </summary>
    public static StaffResult StaffOf(IReadOnlyList<SalesRegionRef> regions, IReadOnlyList<HrOrgNode> nodes)
    {
        var candidates = nodes.Select(n => (n.Id, n.Title)).ToList();
        var byId = nodes.ToDictionary(n => n.Id);
        var matched = regions
            .Select(r => (r.Rm, r.Name, Node: HrReplacementService.MatchRegion(r.Name, candidates)?.Id))
            .Where(r => r.Node is not null)
            .ToList();
        var byRm = new Dictionary<string, RmStaff>();
        foreach (var rm in matched.GroupBy(r => r.Rm))
        {
            var rows = rm.GroupBy(r => r.Node!.Value)
                .Select(g => Row(byId[g.Key], g.Select(r => r.Name).Distinct().Order(StringComparer.CurrentCulture).ToList()))
                .OrderByDescending(r => r.TpShortage + r.SvrShortage).ThenBy(r => r.Title, StringComparer.CurrentCulture)
                .ToList();
            byRm[rm.Key] = Sum(rows);
        }

        var all = matched.GroupBy(r => r.Node!.Value)
            .Select(g => Row(byId[g.Key], g.Select(r => r.Name).Distinct().Order(StringComparer.CurrentCulture).ToList()))
            .ToList();
        return new StaffResult(byRm, all.Count == 0 ? null : Sum(all));

        static RmStaffRegion Row(HrOrgNode n, IReadOnlyList<string> sales)
        {
            var tpPlan = HrOrgHeadcountService.TpPlanOf(n);
            return new RmStaffRegion(n.Id, n.Title, sales, tpPlan, n.Filled, HrOrgHeadcountService.Shortage(tpPlan, n.Filled), n.Vacancies,
                n.SvrPlan, n.SvrFilled, HrOrgHeadcountService.Shortage(n.SvrPlan, n.SvrFilled), n.FactUpdatedAt);
        }

        static RmStaff Sum(IReadOnlyList<RmStaffRegion> rows) => new(
            rows.Sum(r => r.TpPlan), rows.Sum(r => r.TpFact), rows.Sum(r => r.TpShortage), rows.Sum(r => r.TpVacancies),
            rows.Sum(r => r.SvrPlan), rows.Sum(r => r.SvrFact), rows.Sum(r => r.SvrShortage), rows);
    }

    public sealed record LatesResult(IReadOnlyDictionary<string, RmLates> ByRm, IReadOnlyDictionary<string, IReadOnlyList<RmAgentWork>> Work, RmLates Total);

    /// <summary>
    /// Опоздания по РМ: ТП команды (без вакансий) → строка отчёта «Рабочего времени» (нет строки — у ТП в месяце ни графика, ни отметок: не
    /// считается). Total — по ТП всех РМ без повторов.
    /// </summary>
    public static LatesResult LatesOf(IReadOnlyList<RmRow> managers, IEnumerable<WorkReportRow> report)
    {
        var rows = report.GroupBy(r => r.AgentId).ToDictionary(g => g.Key, g => g.First());
        var byRm = new Dictionary<string, RmLates>();
        var work = new Dictionary<string, IReadOnlyList<RmAgentWork>>();
        var all = new Dictionary<long, RmAgentWork>();
        foreach (var m in managers)
        {
            var list = m.Agents.Where(a => !a.IsVacancy && rows.ContainsKey(a.AgentId))
                .Select(a => rows[a.AgentId])
                .Select(r => new RmAgentWork(r.AgentId, r.PlannedDays > 0, r.LateCount, r.LateMinutes, r.Absences, r.EarlyLeaveCount))
                .ToList();
            work[m.Id] = list;
            byRm[m.Id] = Sum(list);
            foreach (var a in list)
            {
                all.TryAdd(a.AgentId, a);
            }
        }

        return new LatesResult(byRm, work, Sum(all.Values.ToList()));

        static RmLates Sum(IReadOnlyList<RmAgentWork> list) => new(
            list.Count(a => a.Schedule), list.Count(a => a.LateCount > 0), list.Sum(a => a.LateCount), list.Sum(a => a.LateMinutes),
            list.Sum(a => a.Absences), list.Sum(a => a.EarlyLeaves));
    }
}
