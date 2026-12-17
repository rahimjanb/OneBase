using OneBase.Application.Telegram.Reports;
using OneBase.Domain.Sales;

namespace OneBase.Application.Sales.Metrics;

/// <summary>Праздник месяца из справочника OneBase (sales."Holidays") — нерабочий день помимо воскресений.</summary>
public sealed record PlanHoliday(DateOnly Date, string Name);

/// <summary>
/// Рабочие дни месяца для «Выполнения плана»: пн–сб без праздников справочника OneBase — то же правило, что у дневного плана ТП
/// автоотчётов (DailyPlanMath.IsWorkingDay). Total — рабочих дней в месяце; Passed — рабочих дней, прошедших целиком до отчётного дня;
/// TodayInProgress — отчётный день сегодняшний, рабочий и ещё идёт; TodayShare — его доля (продано сегодня к среднему дню, как темп
/// «Вторички», SalesMath.ElapsedDays), чтобы утром план на сегодня не считался целым; Elapsed = Passed + TodayShare — база «По плану»;
/// Remaining — рабочие дни с отчётного (если он идёт) или со следующего дня по конец месяца — делитель «В день по плану».
/// ReportDay — последний день с данными; Holidays — праздники месяца (воскресенья в справочник не вносятся).
/// </summary>
public sealed record PlanWorkDays(
    int Total,
    int Passed,
    bool TodayInProgress,
    decimal TodayShare,
    decimal Elapsed,
    int Remaining,
    DateOnly ReportDay,
    IReadOnlyList<PlanHoliday> Holidays);

/// <summary>
/// Пороги цвета «Выполнения плана» по прогнозу (факт ÷ план на дату): от Good — зелёный (план выполняется или опережается), ниже Bad —
/// красный (существенное отставание), между ними — жёлтый (небольшое отставание). Настраиваются в «Настройки продаж → Цели»
/// (SalesTargetKeys.PlanPaceGood / PlanPaceBad); Bad выше Good не бывает — тогда жёлтого нет.
/// </summary>
public sealed record PlanThresholds(decimal Good, decimal Bad)
{
    public static PlanThresholds Default { get; } =
        new(SalesTargetKeys.Defaults[SalesTargetKeys.PlanPaceGood], SalesTargetKeys.Defaults[SalesTargetKeys.PlanPaceBad]);

    /// <summary>Пороги из таблицы целей (ключ → значение); незаданный — по умолчанию.</summary>
    public static PlanThresholds From(IReadOnlyDictionary<string, decimal> targets)
    {
        var good = targets.TryGetValue(SalesTargetKeys.PlanPaceGood, out var g) && g > 0 ? g : Default.Good;
        var bad = targets.TryGetValue(SalesTargetKeys.PlanPaceBad, out var b) && b > 0 ? b : Default.Bad;
        return new PlanThresholds(good, Math.Min(bad, good));
    }
}

/// <summary>
/// Строка «Выполнения плана» (ТЗ «Аналитика отставания от плана»), в единицах метрики (кг или сум):
/// Plan — план месяца; DailyPlan = план ÷ рабочих дней месяца; PlanToDate — накопительный план на отчётный день (DailyPlan × прошедшие
/// рабочие дни, у закрытого месяца — весь план); Fact — продажи; FactShare = факт ÷ план; Lag = факт − план на дату (минус — отстаём,
/// плюс — опережаем); LagShare = Lag ÷ план (тот же знак); RequiredDaily = (план − факт) ÷ оставшиеся рабочие дни (0 — план уже
/// выполнен; у закрытого месяца и без оставшихся дней — null); Forecast = факт ÷ план на дату — какая доля плана выйдет к концу месяца при
/// нынешнем темпе; ForecastAmount = Forecast × план; Level — цвет по Forecast и порогам (PlanThresholds).
/// Без плана (нет или 0) — только факт, остальное null: деления на ноль нет.
/// </summary>
public sealed record PlanExecutionRow(
    decimal? Plan,
    decimal? DailyPlan,
    decimal? PlanToDate,
    decimal Fact,
    decimal? FactShare,
    decimal? Lag,
    decimal? LagShare,
    decimal? RequiredDaily,
    decimal? Forecast,
    decimal? ForecastAmount,
    TargetLevel? Level);

/// <summary>
/// ТП в регионе: Home — регион ТП в этом месяце — этот (план ТП считается только в своём регионе: продавший и в соседнем регионе не
/// получает там план второй раз). Row — его план из Linko и продажи в этом регионе.
/// </summary>
public sealed record PlanExecutionAgent(long AgentId, string Name, string? Job, bool IsVacancy, bool Home, PlanExecutionRow Row);

/// <summary>
/// Регион: Row — план и факт региона, как во «Вторичке» (план региона РОП или «Завод»; в месяц без планов регионов или в сумах — сумма
/// планов его ТП из Linko и их продажи). PlanFrom — откуда план: region — план региона, agents — сумма планов ТП, null — плана нет.
/// AgentsPlan — сумма планов ТП региона (сравнить с планом региона); Other — продажи не ТП команды (офис, каналы, операторы): ТП + Other =
/// все продажи региона.
/// </summary>
public sealed record PlanExecutionRegion(
    string Id,
    string Name,
    string? Supervisor,
    string? Direction,
    string? PlanFrom,
    PlanExecutionRow Row,
    decimal? AgentsPlan,
    decimal Other,
    IReadOnlyList<PlanExecutionAgent> Agents);

/// <summary>
/// «Выполнение плана» — отставание от плана по регионам и ТП охвата (вся организация — все регионы, РМ — свои). Metric — kg | sum;
/// PlanSource — откуда план регионов (PlanSources: rop, factory, linko); Total — итог охвата с теми же планом и фактом, что плитки «Вторички»
/// (кг — план и «факт в плане» PlanScope, сумы — «Выручка / план»), а не сумма строк; проценты — из итоговых плана и факта, а не среднее.
/// </summary>
public sealed record PlanExecutionView(
    PeriodInfo Period,
    string Metric,
    string PlanSource,
    PlanWorkDays Days,
    PlanThresholds Thresholds,
    PlanExecutionRow Total,
    IReadOnlyList<PlanExecutionRegion> Regions);

/// <summary>Расчёт «Выполнения плана»: рабочие дни месяца и показатели строки. Чистые функции — без базы и времени.</summary>
public static class PlanExecutionMath
{
    /// <summary>Рабочих дней с from по to включительно.</summary>
    public static int WorkingDays(DateOnly from, DateOnly to, IReadOnlyDictionary<DateOnly, string> holidays)
    {
        var count = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (DailyPlanMath.IsWorkingDay(d, holidays))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Рабочие дни месяца на отчётный день. workedDays — дней с данными (с 1-го по отчётный), fullDays — из них полных (сегодняшний
    /// отчётный день неполный); todayShare — доля неполного сегодняшнего (0..1). Закрытый месяц — прошли все.
    /// </summary>
    public static PlanWorkDays Days(DateOnly monthStart, int workedDays, int fullDays, bool closed, decimal todayShare,
        IReadOnlyDictionary<DateOnly, string> holidays)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var list = holidays
            .Where(h => h.Key >= monthStart && h.Key <= monthEnd && h.Key.DayOfWeek != DayOfWeek.Sunday)
            .OrderBy(h => h.Key)
            .Select(h => new PlanHoliday(h.Key, h.Value))
            .ToList();
        var total = WorkingDays(monthStart, monthEnd, holidays);
        if (closed)
        {
            return new PlanWorkDays(total, total, false, 0, total, 0, monthEnd, list);
        }

        var reportDay = workedDays <= 0 ? monthStart : monthStart.AddDays(workedDays - 1);
        var passed = fullDays <= 0 ? 0 : WorkingDays(monthStart, monthStart.AddDays(Math.Min(fullDays, workedDays) - 1), holidays);
        var inProgress = workedDays > fullDays && DailyPlanMath.IsWorkingDay(reportDay, holidays);
        var share = inProgress ? Math.Clamp(todayShare, 0m, 1m) : 0m;
        return new PlanWorkDays(total, passed, inProgress, share, passed + share, Math.Max(0, total - passed), reportDay, list);
    }

    /// <summary>Показатели строки по плану и факту (формулы — PlanExecutionRow). closed — месяц закрыт: план на дату — весь план.</summary>
    public static PlanExecutionRow Row(decimal? plan, decimal fact, PlanWorkDays days, bool closed, PlanThresholds thresholds)
    {
        if (plan is not > 0)
        {
            return new PlanExecutionRow(plan, null, null, fact, null, null, null, null, null, null, null);
        }

        var p = plan.Value;
        decimal? daily = days.Total > 0 ? p / days.Total : null;
        var toDate = closed ? p : daily * days.Elapsed;
        var lag = fact - toDate;
        decimal? required = closed ? null : fact >= p ? 0m : days.Remaining > 0 ? (p - fact) / days.Remaining : null;
        decimal? forecast = toDate is > 0 ? fact / toDate.Value : null;
        return new PlanExecutionRow(p, daily, toDate, fact, fact / p, lag, lag / p, required, forecast, forecast * p, Level(forecast, thresholds));
    }

    /// <summary>Цвет по прогнозу: от Good — зелёный, от Bad — жёлтый, ниже — красный; прогноза нет (план на дату ещё 0) — без цвета.</summary>
    public static TargetLevel? Level(decimal? forecast, PlanThresholds thresholds) =>
        forecast is not { } v ? null
        : v >= thresholds.Good ? TargetLevel.Good
        : v >= Math.Min(thresholds.Bad, thresholds.Good) ? TargetLevel.Warning
        : TargetLevel.Bad;
}
