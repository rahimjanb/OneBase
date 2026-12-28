using System.Security.Cryptography;
using System.Text;
using OneBase.Application.Telegram.Reports;

namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// «Все РМ»: каждый региональный менеджер — пользователь OneBase с ролью «РМ» (охват «Продаж» в окне пользователя), регионы — из его
/// профиля (выбранные регионы и регионы его направлений) — одной строкой: итог его регионов (план, факт, прогноз, план на дату, АКБ,
/// страйк), статус и команда: регионы с супервайзерами и ТП с их прогрессом.
/// Total — итог всех РМ экрана (их регионы вместе, общий регион двух РМ — один раз), TotalTeam — команда всех РМ (тоже без повторов).
/// TotalStaff и TotalLates — кадры и опоздания всех РМ экрана (участки HR и ТП — без повторов); WorkFrom..WorkTo — окно опозданий (месяц по
/// сегодня; null — месяц ещё не начался). Кадры и опоздания добавляет RmsPeopleService поверх кэша аналитики: они меняются не с данными Linko.
/// </summary>
public sealed record RmsView(
    PeriodInfo Period,
    UnitRow Total,
    RmTeam TotalTeam,
    IReadOnlyList<RmRow> Managers,
    RmStaff? TotalStaff = null,
    RmLates? TotalLates = null,
    DateOnly? WorkFrom = null,
    DateOnly? WorkTo = null);

/// <summary>
/// РМ: Id — пользователь OneBase, Name — его ФИО. RegionIds — его регионы на экране (из профиля, в охвате зрителя; пусто — регионы в профиле
/// не указаны), Regions — те из них, где есть данные месяца. Status — по выполнению на дату (в начале месяца, пока его нет, — по прогнозу):
/// Good — в графике, Warning — отстаёт, Bad — сильно отстаёт, null — плана нет. Staff — кадры по HR (null — его регионы не сопоставлены ни
/// с одним участком HR), Lates — опоздания команды за месяц (null — «Рабочее время» недоступно), Work — опоздания по каждому ТП команды.
/// </summary>
public sealed record RmRow(
    string Id,
    string Name,
    UnitRow Unit,
    TargetLevel? Status,
    RmTeam Team,
    IReadOnlyList<Guid> RegionIds,
    IReadOnlyList<RmRegionRow> Regions,
    IReadOnlyList<AgentCardRow> Agents,
    RmStaff? Staff = null,
    RmLates? Lates = null,
    IReadOnlyList<RmAgentWork>? Work = null);

/// <summary>Регион РМ: его строка (план, факт, на дату, прогноз) и супервайзер с дилером из «Настроек продаж».</summary>
public sealed record RmRegionRow(UnitRow Row, string? Supervisor, string? Dealer);

/// <summary>
/// Команда: Agents — ТП (без вакансий); OnTrack / Behind / Lagging — ТП по прогнозу выполнения своего плана (по весу, у ТП с планом только в
/// сумах — по выручке): в графике, отстаёт, сильно отстаёт; NoPlan — ТП без плана; Vacancies — вакансии; Supervisors — супервайзеры регионов;
/// Critical / Risk — замечания ТП (как в карточках).
/// </summary>
public sealed record RmTeam(int Agents, int OnTrack, int Behind, int Lagging, int NoPlan, int Vacancies, int Supervisors, int Critical, int Risk);

/// <summary>
/// Участок HR («Численность по регионам»), с которым совпали регионы продаж РМ (по названию, как в HR): SalesRegions — эти регионы продаж;
/// план ТП — норматив ТП кондитерки + Twizos, факт — сколько работает (вводят РМ и HR), нехватка = max(0, план − факт); вакансии ТП — открытые;
/// то же по СВР. FactUpdatedAt — когда факт вводили последний раз.
/// </summary>
public sealed record RmStaffRegion(
    Guid NodeId,
    string Title,
    IReadOnlyList<string> SalesRegions,
    int TpPlan,
    int TpFact,
    int TpShortage,
    int TpVacancies,
    int SvrPlan,
    int SvrFact,
    int SvrShortage,
    DateTimeOffset? FactUpdatedAt);

/// <summary>Кадры РМ — сумма его участков HR (нехватка — сумма нехваток участков: лишние люди одного участка не закрывают другой).</summary>
public sealed record RmStaff(
    int TpPlan,
    int TpFact,
    int TpShortage,
    int TpVacancies,
    int SvrPlan,
    int SvrFact,
    int SvrShortage,
    IReadOnlyList<RmStaffRegion> Regions);

/// <summary>
/// Опоздания команды за месяц по сегодня («Рабочее время»): Agents — ТП с графиком, LateAgents — из них опаздывали; LateCount / LateMinutes —
/// опозданий и минут; Absences — прогулов; EarlyLeaves — ранних уходов.
/// </summary>
public sealed record RmLates(int Agents, int LateAgents, int LateCount, int LateMinutes, int Absences, int EarlyLeaves);

/// <summary>ТП команды в «Рабочем времени» за месяц: Schedule — есть график (без него опоздание не считается), опоздания, минуты, прогулы.</summary>
public sealed record RmAgentWork(long AgentId, bool Schedule, int LateCount, int LateMinutes, int Absences, int EarlyLeaves);

public sealed partial class SalesAnalytics
{
    /// <summary>
    /// «Все РМ» в охвате: rms — пользователи с ролью «РМ» и регионы их профиля (ReportScopes.RmUsersAsync, читаются на каждый запрос);
    /// regions = null — вся организация, иначе только эти регионы (РМ видит РМ своих регионов и только свои регионы). Ключ кэша — и по РМ:
    /// поменяли роль или регионы в окне пользователя — следующий запрос считает заново.
    /// </summary>
    public RmsView CachedRms(IReadOnlyList<ReportRmUser> rms, IReadOnlySet<Guid>? regions = null) =>
        View($"rms:{(regions is null ? "all" : string.Join(',', regions.Order()))}:{RmsKey(rms)}", () => Rms(rms, regions));

    private static string RmsKey(IReadOnlyList<ReportRmUser> rms)
    {
        var text = string.Join('|', rms.Select(r => $"{r.Id:N}:{r.Name}:{string.Join(',', r.RegionIds.Order())}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private RmsView Rms(IReadOnlyList<ReportRmUser> rms, IReadOnlySet<Guid>? visible)
    {
        var cards = Agents(SalesVisibility.All).Agents;
        var managers = new List<RmRow>();
        var union = new HashSet<Guid>();
        foreach (var rm in rms)
        {
            // Регионы профиля, которые есть в «Продажах» и видны зрителю. РМ без регионов: всей организации — строкой (видно, кому их
            // указать в окне пользователя), РМ-зрителю — нет (не его регионы).
            var regions = rm.RegionIds.Where(r => r != NoRegionId && _regions.ContainsKey(r) && (visible is null || visible.Contains(r))).Distinct().ToList();
            if (regions.Count == 0 && visible is not null)
            {
                continue;
            }

            union.UnionWith(regions);
            var agents = AgentsOfRegions(cards, regions);
            var unit = Unit(rm.Id.ToString(), rm.Name, null, regions, UnitKinds.Direction);
            var regionRows = regions
                .Select(r => new RmRegionRow(Unit(r.ToString(), _regions[r].Name, _regions[r].Supervisor, [r]), _regions[r].Supervisor, _regions[r].Dealer))
                .Where(r => r.Row.HasData)
                .OrderBy(r => r.Row.Name, StringComparer.CurrentCulture)
                .ToList();
            managers.Add(new RmRow(rm.Id.ToString(), rm.Name, unit, StatusOf(unit), TeamOf(agents, regions, unit.Flags), regions, regionRows, agents));
        }

        var all = union.ToList();
        var total = Unit("all", "Все РМ", null, all, UnitKinds.Total);
        return new RmsView(Period, total, TeamOf(AgentsOfRegions(cards, all), all, total.Flags), managers);
    }

    /// <summary>ТП и вакансии регионов: сначала сильнее отстающие от своего плана, без плана — в конце.</summary>
    private static List<AgentCardRow> AgentsOfRegions(IReadOnlyList<AgentCardRow> cards, IReadOnlyList<Guid> regions)
    {
        var set = regions.Select(r => r.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return cards.Where(a => a.RegionId is not null && set.Contains(a.RegionId))
            .OrderBy(a => a.IsVacancy)
            .ThenBy(a => ProgressOf(a) ?? decimal.MaxValue)
            .ThenBy(a => a.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>Статус подразделения: выполнение на дату, а пока его нет (начало месяца, закрытый месяц) — прогноз; без плана — null.</summary>
    public static TargetLevel? StatusOf(UnitRow unit) =>
        unit.PlanKg is not > 0 ? null : unit.ExecutionToDateLevel ?? unit.ForecastExecutionLevel ?? unit.ExecutionLevel;

    /// <summary>Прогресс ТП для порядка и статуса: прогноз выполнения по весу, у ТП без плана в кг — по выручке; без плана — null.</summary>
    private static decimal? ProgressOf(AgentCardRow a) =>
        a.PlanKg is > 0 ? a.ForecastExecution ?? a.Execution : a.RevenuePlan is > 0 ? a.RevenueForecastExecution ?? a.RevenueExecution : null;

    private static TargetLevel? AgentStatus(AgentCardRow a) =>
        a.PlanKg is > 0 ? a.ForecastExecutionLevel ?? a.ExecutionLevel : a.RevenuePlan is > 0 ? a.RevenueLevel : null;

    private RmTeam TeamOf(IReadOnlyList<AgentCardRow> agents, IReadOnlyList<Guid> regions, FlagCounts flags)
    {
        var reps = agents.Where(a => !a.IsVacancy).ToList();
        var supervisors = regions.Select(r => _regions[r].Supervisor?.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Count();
        return new RmTeam(
            reps.Count,
            reps.Count(a => AgentStatus(a) == TargetLevel.Good),
            reps.Count(a => AgentStatus(a) == TargetLevel.Warning),
            reps.Count(a => AgentStatus(a) == TargetLevel.Bad),
            reps.Count(a => a.PlanKg is not > 0 && a.RevenuePlan is not > 0),
            agents.Count(a => a.IsVacancy),
            supervisors,
            flags.Critical,
            flags.Risk);
    }
}
