namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// «План на дату» таблицы регионов («Все регионы»): сколько месячного плана должно быть набрано к дню плана — та же доля обычного хода
/// месяца (MonthCurve.Share, без истории — по дням), что у прогноза и плитки «должно быть к дате». Отклонение = факт в плане − план на дату,
/// «Вып. на дату» = факт в плане ÷ план на дату. По умолчанию день плана — отчётный (с долей неполного сегодняшнего дня), тогда «Вып. на дату»
/// совпадает с прогнозом выполнения: отстать от плана на дату на 7% и выйти на 93% плана к концу месяца — одно и то же. Пока данных за месяц
/// нет (DataThrough — последний день прошлого месяца), отчётного дня в месяце нет — по умолчанию 1-е число. Другой день (planDay в запросе)
/// пересчитывает только эти колонки готового ответа: факт остаётся на отчётный день. У закрытого месяца колонок нет.
/// </summary>
public sealed partial class SalesAnalytics
{
    /// <summary>
    /// Отчётный день этого месяца (1…дней в месяце) — последний день с данными; данных за месяц ещё нет — null. Не DataThrough.Day: в начале
    /// месяца DataThrough — день прошлого месяца (31.01 в феврале давал «План на 31.02»).
    /// </summary>
    private int? ReportDayOfMonth => _d.WorkedDays > 0 ? _d.WorkedDays : null;

    /// <summary>День месяца, на который считается «План на дату» по умолчанию, — отчётный, без данных за месяц — 1-е; у закрытого месяца — null.</summary>
    private int? PlanDayOf() => _d.Closed ? null : ReportDayOfMonth ?? 1;

    /// <summary>
    /// Доля обычного месяца к концу дня day (1…дней в месяце); null — день по умолчанию (PlanDayOf). Отчётный день — доля прогноза (_share,
    /// с неполным сегодняшним днём). У закрытого месяца — null.
    /// </summary>
    public decimal? PlanShareAt(int? day)
    {
        if (_d.Closed)
        {
            return null;
        }

        var d = day ?? PlanDayOf()!.Value;
        if (d == ReportDayOfMonth)
        {
            return _share;
        }

        return (_d.Curve ?? MonthCurve.Linear).Share(_d.Year, _d.Month, Math.Clamp(d, 1, _d.DaysInMonth));
    }

    /// <summary>
    /// Ответ «Республики», направления или «Моих регионов» с «Планом на дату» на день day: пересчитываются только колонки «на дату» строк
    /// регионов и «Итого» (ответ в кэше не меняется). День по умолчанию, закрытый месяц, день вне месяца — ответ как есть (день вне месяца —
    /// в пределах месяца).
    /// </summary>
    public GroupView WithPlanDay(GroupView view, int? day)
    {
        if (_d.Closed || day is not { } d || Math.Clamp(d, 1, _d.DaysInMonth) == PlanDayOf())
        {
            return view;
        }

        var planDay = Math.Clamp(d, 1, _d.DaysInMonth);
        var share = PlanShareAt(planDay)!.Value;
        return view with
        {
            Regions = view.Regions.Select(r => PlanToDate(r, share)).ToList(),
            RegionsTotal = view.RegionsTotal is { } total ? PlanToDate(total, share) : null,
            PlanDay = planDay,
        };
    }

    /// <summary>Колонки «на дату» строки при доле месяца share; закрытый месяц или нет плана — пусто.</summary>
    private UnitRow PlanToDate(UnitRow row, decimal share)
    {
        if (_d.Closed || row.PlanKg is not { } plan)
        {
            return row with { PlanToDateKg = null, DeviationKg = null, ExecutionToDate = null, ExecutionToDateLevel = null };
        }

        var toDate = Math.Round(plan * share, 3); // до грамма: доля месяца — дробь (20/30 = 0,666…)
        var fact = row.PlanFactKg ?? row.FactKg;
        var execution = SalesMath.Ratio(fact, toDate);
        return row with { PlanToDateKg = toDate, DeviationKg = fact - toDate, ExecutionToDate = execution, ExecutionToDateLevel = ForecastColor(execution) };
    }
}
