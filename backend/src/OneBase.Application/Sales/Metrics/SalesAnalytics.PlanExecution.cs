namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// «Выполнение плана» (ТЗ «Аналитика отставания от плана в профиле РМ»): план, план на дату по рабочим дням, факт, отставание, сколько
/// нужно в день и прогноз — по регионам охвата, внутри региона — по его ТП. Данные — те же, что у «Вторички»: план региона — план РОП или
/// «Завод» (PlanScope; без планов регионов на месяц — сумма планов ТП из Linko), план ТП — его план из Linko; планы не меняются.
/// </summary>
public sealed partial class SalesAnalytics
{
    /// <summary>
    /// regions — регионы охвата (null — вся организация); metric — kg | sum; holidays — праздники справочника, thresholds — пороги цвета:
    /// оба читаются на запрос, поэтому в ключе кэша (правка в настройках видна сразу, без пересчёта месяца).
    /// </summary>
    public PlanExecutionView CachedPlanExecution(IReadOnlySet<Guid>? regions, string metric, IReadOnlyDictionary<DateOnly, string> holidays,
        PlanThresholds thresholds)
    {
        var scope = regions?.Order().ToList();
        var monthEnd = _d.MonthStart.AddMonths(1).AddDays(-1);
        var days = string.Join(",", holidays.Keys.Where(d => d >= _d.MonthStart && d <= monthEnd).Order());
        var key = $"plan-execution:{(scope is null ? "all" : string.Join(",", scope))}:{metric}:{days}:{thresholds.Good}:{thresholds.Bad}";
        return View(key, () => PlanExecution(scope, metric, holidays, thresholds));
    }

    public PlanExecutionView PlanExecution(IReadOnlyCollection<Guid>? regions, string metric, IReadOnlyDictionary<DateOnly, string> holidays,
        PlanThresholds thresholds)
    {
        var sum = metric == "sum";
        // Доля неполного сегодняшнего — та же, что у темпа «Вторички» (продано сегодня к среднему дню, не больше 1).
        var days = PlanExecutionMath.Days(_d.MonthStart, _d.WorkedDays, _d.FullDays, _d.Closed, _elapsed - _d.FullDays, holidays);
        PlanExecutionRow Row(decimal? plan, decimal fact) => PlanExecutionMath.Row(plan, fact, days, _d.Closed, thresholds);

        // Вся организация — регионы страницы страны без пустых («Без региона» — и когда у ТП без региона есть только план в сумах: его план
        // есть в итоге, значит, и в строках); РМ — все свои регионы месяца, даже без продаж и плана.
        var ids = regions is null
            ? RegionIds(null).Append(NoRegionId).Distinct().Where(r => _regions.ContainsKey(r)).ToList()
            : regions.Where(r => r != NoRegionId && _regions.ContainsKey(r)).ToList();

        var rows = ids.Select(region => RegionExecution(region, sum, Row))
            .Where(r => regions is not null || r.Row.Plan is > 0 || r.Row.Fact != 0 || r.Agents.Count > 0)
            .OrderBy(r => r.Id == NoRegionId.ToString() ? 1 : 0)
            .ThenBy(r => r.Name)
            .ToList();

        // Итог — не сумма строк, а то же, что плитки «Вторички» для этого охвата (вся организация — «Республика»).
        var (plan, fact) = PlanExecutionTotal(regions is null ? null : ids.ToHashSet(), sum);
        return new PlanExecutionView(
            Period,
            sum ? "sum" : "kg",
            sum ? PlanSources.Linko : _d.PlanSource,
            days,
            thresholds,
            Row(plan, fact),
            rows);
    }

    /// <summary>
    /// План и факт «Итого» (и плиток при «Все регионы») по охвату scope (null — вся организация), как во «Вторичке». Сумма строк регионов
    /// не годится: строка региона без плана — все его продажи, а в кг без планов регионов факт региона с планом — все продажи его ТП с планом,
    /// и в других регионах тоже; сложив строки, продажу ТП в соседнем регионе считали бы дважды, а продажи без плана «выполняли» бы чужой план.
    /// кг — PlanScope: с планами регионов — их план и весь факт охвата (регион без плана добавляет факт, но не план), без планов регионов —
    /// планы ТП из Linko и все продажи этих ТП. Сумы — плитка «Выручка / план» (RevenuePlanOf): планы ТП в сумах и выручка этих же ТП; регионы
    /// и ТП без плана в сумах в итог не входят. Плана в охвате нет совсем — только факт: все продажи охвата.
    /// </summary>
    private (decimal? Plan, decimal Fact) PlanExecutionTotal(IReadOnlySet<Guid>? scope, bool sum)
    {
        var lines = Lines(scope).ToList();
        if (sum)
        {
            return RevenuePlanOf(scope, lines) is { } revenue ? (revenue.Plan, revenue.Fact) : (null, lines.Sum(l => l.Revenue));
        }

        var coverage = PlanScope(scope);
        return coverage.Plan is null ? (null, lines.Sum(l => l.Kg)) : (coverage.Plan, coverage.Fact);
    }

    private PlanExecutionRegion RegionExecution(Guid region, bool sum, Func<decimal?, decimal, PlanExecutionRow> row)
    {
        var lines = _currentByRegion[region].ToList();
        decimal Value(SaleLine l) => sum ? l.Revenue : l.Kg;

        // Команда региона — ТП из справочника и вакансии, как «Команда ТП» и календарь региона, и продающие с планом Linko в этом регионе
        // (без должности «Агент»): иначе их план в сумах не вошёл бы в план региона, а «Выручка / план» во «Вторичке» его считает.
        // План ТП — только в его регионе месяца.
        var planned = _d.Plans.Select(p => p.AgentId).Concat(_d.RevenuePlans.Select(p => p.AgentId)).OfType<long>()
            .Where(a => _agentRegion.GetValueOrDefault(a, NoRegionId) == region);
        var team = TeamOf(region).Concat(planned).Distinct();
        var agents = team
            .Select(agent =>
            {
                var home = _agentRegion.GetValueOrDefault(agent, NoRegionId) == region;
                var plan = !home ? null : sum ? AgentRevenuePlan(agent) : SalesMath.PlanTotal(_d.Plans.Where(p => p.AgentId == agent));
                var fact = lines.Where(l => l.AgentId == agent).Sum(Value);
                var job = _d.Agents.TryGetValue(agent, out var info) ? info.Job : null;
                return new PlanExecutionAgent(agent, AgentName(agent), job, IsVacancy(agent), home, row(plan, fact));
            })
            .Where(a => a.Row.Plan is > 0 || a.Row.Fact != 0)
            .OrderBy(a => a.Name)
            .ToList();

        var agentPlans = agents.Where(a => a.Row.Plan is > 0).ToList();
        decimal? agentsPlan = agentPlans.Count == 0 ? null : agentPlans.Sum(a => a.Row.Plan!.Value);
        var other = lines.Sum(Value) - agents.Sum(a => a.Row.Fact);

        // План и факт региона. В кг — как «Вторичка» (PlanScope): план региона, без него при планах регионов — только факт; без планов
        // регионов на месяц — планы ТП из Linko и их продажи. В сумах планов регионов нет — сумма планов ТП в сумах и их же выручка
        // (RevenuePlanOf): продажи ТП без плана в сумах чужой план не «выполняют».
        decimal? plan;
        decimal fact;
        string? from;
        if (sum)
        {
            var withPlan = agents.Where(a => a.Home && a.Row.Plan is > 0).Select(a => a.AgentId).ToHashSet();
            plan = agentsPlan;
            fact = lines.Where(l => l.AgentId is { } a && withPlan.Contains(a)).Sum(l => l.Revenue);
            from = plan is null ? null : "agents";
        }
        else
        {
            var coverage = PlanScope(new HashSet<Guid> { region });
            plan = coverage.Plan;
            fact = coverage.Fact;
            from = plan is null ? null : SalesMath.PlanTotal(_d.Plans.Where(p => p.RegionId == region)) is not null ? "region" : "agents";
        }

        // Регион без плана — все его продажи, а не «0» при продажах. Итог строки не складывает (PlanExecutionTotal): в кг с планами регионов
        // такой регион входит в итог фактом, как во «Вторичке», без планов регионов и в сумах — не входит.
        if (plan is null)
        {
            fact = lines.Sum(Value);
        }

        var regionInfo = _regions[region];
        return new PlanExecutionRegion(region.ToString(), regionInfo.Name, regionInfo.Supervisor, DirectionName(region), from, row(plan, fact),
            agentsPlan, other, agents);
    }
}
