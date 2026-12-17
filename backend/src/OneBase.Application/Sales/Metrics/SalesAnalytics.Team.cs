namespace OneBase.Application.Sales.Metrics;

/// <summary>Регион территории СВР: сколько ТП команды в нём работает в этом месяце; Open — страница региона ему открыта (СВР по регионам).</summary>
public sealed record TeamRegion(string Id, string Name, int Agents, bool Open);

/// <summary>
/// «Моя команда» супервайзера за месяц. Chosen — команда отмечена в окне пользователя (иначе — все ТП его регионов). Kpi — плитки, как у
/// региона, но только по ТП команды: факт — все их продажи месяца (в каком бы регионе ни продали), план — сумма планов ТП из Linko (факт к
/// плану — продажи ТП с планом), АКБ — точки с покупкой у ТП команды (точка, купившая у двух, — одна). Indicators — свой KPI СВР из Linko
/// (план, факт, выполнение; без денег). Silent — точки команды из прошлого месяца, которые в этом не купили ни у кого; NewMarkets — купили у ТП
/// команды впервые за два месяца.
/// </summary>
public sealed record TeamView(
    PeriodInfo Period,
    string? Supervisor,
    long? SupervisorId,
    bool Chosen,
    IReadOnlyList<TeamRegion> Regions,
    KpiTiles Kpi,
    IReadOnlyList<IndicatorPlan> Indicators,
    IReadOnlyList<TeamRow> Agents,
    IReadOnlyList<CategoryCard> Categories,
    int PrevMarkets,
    decimal SilentRevenue,
    IReadOnlyList<SilentMarket> Silent,
    IReadOnlyList<NewMarket> NewMarkets);

// «Моя команда» супервайзера: ТП команды, их продажи, точки и KPI — без чужих ТП его регионов.
public sealed partial class SalesAnalytics
{
    public TeamView CachedTeam(IReadOnlyCollection<long>? team, IReadOnlyCollection<Guid> regions, long? self) =>
        View($"team:{(team is null ? "" : string.Join(',', team.Order()))}:{string.Join(',', regions.Order())}:{self}", () => Team(team, regions, self));

    /// <summary>
    /// ТП команды СВР в этом месяце: отмеченные в окне пользователя (team) или ТП его регионов — ТП из справочника и вакансии, как таблица
    /// «Команда» на странице региона, но только свои (HomeTeamOf).
    /// </summary>
    public IReadOnlyList<long> TeamAgents(IReadOnlyCollection<long>? team, IReadOnlyCollection<Guid> regions) =>
        team is { Count: > 0 }
            ? team.Distinct().ToList()
            : regions.Where(r => r != NoRegionId && _regions.ContainsKey(r)).SelectMany(HomeTeamOf).Distinct().ToList();

    /// <summary>
    /// ТП региона для «Моей команды» СВР без отмеченных ТП: команда региона (TeamOf), кроме ТП другого региона — регион ТП тот, что считает раздел
    /// продаж в этом месяце (по нему же SalesScope.CanSeeAgent открывает карточку). В TeamOf и ТП, продавший в филиале региона хоть раз, а «Моя
    /// команда» берёт все продажи ТП, его план, точки, заказы и визиты: самаркандский ТП с одним заказом в Ташкенте показал бы ташкентскому СВР
    /// весь свой Самарканд, хотя его карточка СВР закрыта (404).
    /// </summary>
    private IEnumerable<long> HomeTeamOf(Guid region) => TeamOf(region).Where(a => _agentRegion.GetValueOrDefault(a, NoRegionId) == region);

    public TeamView Team(IReadOnlyCollection<long>? team, IReadOnlyCollection<Guid> regions, long? self)
    {
        var chosen = team is { Count: > 0 };
        var agents = TeamAgents(team, regions).Where(a => a != self).ToList();
        var set = agents.ToHashSet();
        var lines = agents.SelectMany(a => _currentByAgent[a]).ToList();
        var prevLines = agents.SelectMany(a => _previousByAgent[a]).ToList();

        // Территория: у команды — регионы, где её ТП работают в этом месяце; у СВР по регионам — его регионы (их страницы ему открыты).
        var territory = chosen
            ? agents.GroupBy(a => _agentRegion.GetValueOrDefault(a, NoRegionId)).Where(g => g.Key != NoRegionId && _regions.ContainsKey(g.Key))
                .Select(g => new TeamRegion(g.Key.ToString(), _regions[g.Key].Name, g.Count(), false))
            : regions.Where(r => r != NoRegionId && _regions.ContainsKey(r))
                .Select(r => new TeamRegion(r.ToString(), _regions[r].Name, HomeTeamOf(r).Count(a => a != self), true));

        // «Ещё не купили» и «Новые точки» — как в карточке ТП, по строкам всей команды.
        var boughtNow = SalesMath.ActiveMarkets(_d.Current);
        var prevMarkets = SalesMath.ActiveMarkets(prevLines);
        var silent = prevMarkets.Except(boughtNow).Select(m => SilentOf(m, prevLines)).OrderByDescending(x => x.PrevRevenue).ToList();
        var boughtBefore = SalesMath.ActiveMarkets(_d.Previous);
        var newMarkets = SalesMath.ActiveMarkets(lines).Except(boughtBefore)
            .Select(m =>
            {
                var ml = lines.Where(l => l.MarketId == m).ToList();
                return new NewMarket(m, MarketName(m), ml.Sum(l => l.Kg), ml.Sum(l => l.Revenue));
            })
            .OrderByDescending(n => n.Revenue)
            .ToList();

        var indicators = self is { } me
            ? _d.Indicators.Where(i => i.AgentId == me).OrderBy(i => i.PlanType == "product_sales_weight" ? 0 : 1).ThenByDescending(i => i.Plan).Select(Indicator).ToList()
            : [];

        return new TeamView(
            Period,
            self is { } id ? AgentName(id) : null,
            self,
            chosen,
            territory.OrderBy(r => r.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"), true)).ToList(),
            TeamKpi(agents, set, lines, prevLines),
            indicators,
            agents.Select(a => TeamRowFrom(a, _currentByAgent[a].ToList())).OrderBy(t => t.IsVacancy).ThenByDescending(t => t.FactKg).ToList(),
            CategoryCardsFor(lines, prevLines, republic: false),
            prevMarkets.Count,
            silent.Sum(x => x.PrevRevenue),
            silent,
            newMarkets);
    }

    /// <summary>
    /// Плитки команды — те же, что у региона (Kpi), по ТП команды: план — планы ТП из Linko (у команды нет плана РОП), факт к плану — продажи
    /// ТП с планом; визиты и заказы — по ТП и вакансиям команды, «без заказа» — по регионам их работы, как у РМ; АКБ на агента — на ТП без вакансий.
    /// </summary>
    private KpiTiles TeamKpi(IReadOnlyList<long> agents, IReadOnlySet<long> set, List<SaleLine> lines, List<SaleLine> prevLines)
    {
        var fact = lines.Sum(l => l.Kg);
        var revenue = lines.Sum(l => l.Revenue);
        var akb = SalesMath.Akb(lines);
        var planned = agents.Select(a => (Agent: a, Plan: SalesMath.PlanTotal(_d.Plans.Where(p => p.AgentId == a)))).Where(x => x.Plan is not null).ToList();
        decimal? plan = planned.Count == 0 ? null : planned.Sum(x => x.Plan!.Value);
        var planFact = planned.Sum(x => _currentByAgent[x.Agent].Sum(l => l.Kg));
        var forecast = ForecastOf(fact);
        var planForecast = ForecastOf(planFact);

        var teamAgents = agents.Where(InTeam).ToList();
        var stats = teamAgents.Select(a => StatsOf(a).Visits).ToList();
        var visits = new VisitSummary(stats.Sum(v => v.Done), stats.Sum(v => v.WithOrder), stats.Sum(v => v.Orders));
        var withoutOrder = teamAgents
            .GroupBy(a => _agentRegion.GetValueOrDefault(a, NoRegionId))
            .Sum(g => Math.Max(0, g.Sum(a => StatsOf(a).Visits.Done) - g.Sum(a => StatsOf(a).Visits.Orders)));
        var outsideTeam = agents.Where(a => !InTeam(a)).Sum(a => StatsOf(a).Visits.Done);
        var active = agents.Count(a => !IsVacancy(a) && IsSalesRep(a));
        var execution = plan is null ? null : SalesMath.Ratio(planFact, plan);
        var planForecastExecution = plan is null || planForecast is null ? null : SalesMath.Ratio(planForecast.Value, plan);
        var akbForecast = AkbForecast(akb, prevLines);
        var revenueForecast = ForecastOf(revenue);

        // План АКБ — сумма планов АКБ ТП команды; факт — АКБ по продажам этих ТП.
        AkbPlanTile? akbPlan = null;
        var akbPlanned = agents.Where(_akbPlanByAgent.ContainsKey).ToHashSet();
        if (akbPlanned.Count > 0)
        {
            bool Own(SaleLine l) => l.AgentId is { } a && akbPlanned.Contains(a);
            var akbFact = SalesMath.Akb(lines.Where(Own));
            akbPlan = AkbTile(akbPlanned.Sum(a => _akbPlanByAgent[a]), akbFact, AkbForecast(akbFact, prevLines.Where(Own).ToList()), akbPlanned.Count, active);
        }

        // План по выручке — ТП команды с планом sales_sum и их же выручка.
        RevenuePlanTile? revenuePlan = null;
        var revenuePlans = agents.Select(a => (Agent: a, Plan: AgentRevenuePlan(a))).Where(x => x.Plan is > 0).ToList();
        if (revenuePlans.Count > 0)
        {
            var withPlan = revenuePlans.Select(x => x.Agent).ToHashSet();
            var rp = revenuePlans.Sum(x => x.Plan!.Value);
            var rf = lines.Where(l => l.AgentId is { } a && withPlan.Contains(a)).Sum(l => l.Revenue);
            var rfForecast = ForecastOf(rf);
            var rx = SalesMath.Ratio(rf, rp);
            revenuePlan = new RevenuePlanTile(rp, rf, rx, rfForecast, rfForecast is null ? null : SalesMath.Ratio(rfForecast.Value, rp), revenuePlans.Count,
                SalesMath.ExecutionLevelOf(rx));
        }

        var sumInWeight = _d.SumInWeight.Where(p => set.Contains(p.AgentId)).ToList();
        var sumNote = sumInWeight.Count == 0
            ? null
            : new SumInWeightNote(sumInWeight.Select(r => r.AgentId).Distinct().Count(),
                sumInWeight.Select(r => r.Indicator).Distinct().OrderBy(n => KpiMath.IsTotalIndicator(n) ? 0 : 1).ThenBy(n => n, StringComparer.Ordinal).ToList(),
                sumInWeight.Max(r => r.Plan));

        return new KpiTiles(
            fact,
            plan,
            execution,
            forecast,
            planForecastExecution,
            revenue,
            akb,
            TargetValue.Of(visits.Conversion, _d.Targets.Conversion),
            TargetValue.Projected(SalesMath.Ratio(revenue, akb), revenueForecast is { } rf2 && akbForecast is { } af ? SalesMath.Ratio(rf2, af) : null,
                _d.Targets.RevenuePerOutlet, !_d.Closed),
            TargetValue.Projected(SalesMath.Ratio(akb, active), akbForecast is { } a2 ? SalesMath.Ratio(a2, active) : null, _d.Targets.AkbPerAgent, !_d.Closed),
            withoutOrder,
            visits.Done,
            active,
            revenuePlan,
            plan is null ? null : planFact,
            plan is null ? null : planForecast,
            planned.Count,
            outsideTeam,
            PlanSources.Linko,
            SalesMath.ExecutionLevelOf(execution),
            null,
            SalesMath.Pace(plan is null ? fact : planFact, plan, _elapsed, _d.DaysInMonth, _d.Closed, _d.Curve is null ? null : _share) with
            {
                Level = _d.Closed ? SalesMath.ExecutionLevelOf(execution) : ForecastLevel(planForecastExecution),
                Band = _band,
                Stage = _d.Closed ? null : MonthCurve.StageOf(Math.Max(1, _d.WorkedDays)),
                Early = !_d.Closed && _share < MonthCurve.EarlyShare,
                CurveMonths = _d.Curve?.Months ?? 0,
            },
            akbPlan,
            sumNote);
    }
}
