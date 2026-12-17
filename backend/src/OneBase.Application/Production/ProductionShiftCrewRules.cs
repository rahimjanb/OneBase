using System.Text.Json;
using OneBase.Application.Procurement;
using OneBase.Domain.Production;

namespace OneBase.Application.Production;

/// <summary>Время смены: номер и интервал (время компании, +05:00).</summary>
public sealed record ShiftWindow(int ShiftNo, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>Сырьё задания для мастера: нужно на задание, выдано и возвращено складом, взвешено в сменах (всего и в этой), осталось в цехе.</summary>
public sealed record ShiftRawView(Guid ItemId, string Name, string Unit, decimal Required, decimal Issued, decimal Returned, decimal Used, decimal ThisShift, decimal Remains);

/// <summary>
/// Сводка смены: план смены (деление дня по сменам; нет — план задания), факт и процент, брак, отходы, испарение на выпечке (масса до − после),
/// простои, состав (на месте, опоздали, отсутствуют, не проверены), сырьё. При закрытии сохраняется в смене (Report) и дальше не пересчитывается.
/// </summary>
public sealed record ShiftSummary(decimal? PlanQty, decimal OrderQty, string Unit, decimal? GoodOutput, decimal? PlanPercent, decimal DefectKg, decimal? WasteKg,
    decimal? EvaporationKg, decimal? EvaporationPercent, int DowntimeMinutes, int Crew, int Present, int Late, int Absent, int Unchecked, IReadOnlyList<ShiftRawView> Raw,
    DateTimeOffset? At = null);

/// <summary>
/// Правила смен с составом (чистые функции — проверяются тестами): время смены по настройкам цеха, пересечение интервалов, явка по табелю
/// Verifix, полнота перед закрытием, испарение и сводка.
/// </summary>
public static class ProductionShiftCrewRules
{
    public static readonly TimeSpan CompanyOffset = TimeSpan.FromHours(5);
    public static readonly TimeOnly DefaultStart = new(8, 0);
    public const int MaxCrew = 200;
    public const int ExperienceDays = 90;
    public const int MaxDowntimes = 100;

    /// <summary>Нет общего веса отходов у смены с составом; у цеха с категориями отходов вместо него — проверки по категориям.</summary>
    public const string WasteMissing = "Внесите отходы смены, кг (0 — если не было).";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Часов в смене: настройка цеха; не задано — 12 при одной-двух сменах, иначе 24 ÷ смен.</summary>
    public static int Hours(int shiftsPerDay, int? hours) => hours ?? (shiftsPerDay <= 2 ? 12 : Math.Max(1, 24 / Math.Max(1, shiftsPerDay)));

    /// <summary>Время смены по умолчанию: начало первой смены цеха (08:00) + (номер − 1) × часов в смене.</summary>
    public static ShiftWindow Window(DateOnly date, int shiftNo, TimeOnly? first, int? hours, int shiftsPerDay)
    {
        var h = Hours(shiftsPerDay, hours);
        var start = new DateTimeOffset(date.ToDateTime(first ?? DefaultStart), CompanyOffset).AddHours(h * (shiftNo - 1));
        return new ShiftWindow(shiftNo, start, start.AddHours(h));
    }

    public static IReadOnlyList<ShiftWindow> Windows(DateOnly date, int shiftsPerDay, TimeOnly? first, int? hours) =>
        Enumerable.Range(1, Math.Max(1, shiftsPerDay)).Select(n => Window(date, n, first, hours, shiftsPerDay)).ToList();

    /// <summary>Интервалы [a, b) и [c, d) пересекаются (смена, закончившаяся в 20:00, не пересекается со сменой с 20:00).</summary>
    public static bool Overlaps(DateTimeOffset aStart, DateTimeOffset aEnd, DateTimeOffset bStart, DateTimeOffset bEnd) => aStart < bEnd && bStart < aEnd;

    public static DateOnly LocalDate(DateTimeOffset t) => DateOnly.FromDateTime(t.ToOffset(CompanyOffset).DateTime);

    /// <summary>Время смены: конец позже начала, не дольше суток, начало — в день смены.</summary>
    public static string? WindowProblem(DateOnly date, DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            return "Конец смены — позже начала.";
        }

        if (end - start > TimeSpan.FromHours(24))
        {
            return "Смена — не дольше 24 часов.";
        }

        return LocalDate(start) != date ? "Начало смены — в день смены." : null;
    }

    /// <summary>Явка по коду дня табеля Verifix: пришёл — на месте, опоздал — опоздал, отсутствует или в отпуске — отсутствует, иначе — проверяет мастер.</summary>
    public static ProductionCrewAttendance FromDay(string? code) => code switch
    {
        "present" => ProductionCrewAttendance.Present,
        "late" => ProductionCrewAttendance.Late,
        "absent" or "leave" => ProductionCrewAttendance.Absent,
        _ => ProductionCrewAttendance.Unchecked,
    };

    /// <summary>По табелю человек не работает в этот день (отпуск, больничный, выходной по графику, отсутствует) — автоподбор его не берёт.</summary>
    public static bool Away(string? code) => code is "leave" or "dayoff" or "absent";

    public static bool Working(ProductionCrewAttendance a) => a is ProductionCrewAttendance.Present or ProductionCrewAttendance.Late;

    /// <summary>
    /// Чего не хватает смене, открытой с составом, кроме общих проверок: кто-то на месте, явка проверена у всех, простои внесены или отмечено
    /// «простоев не было» (не одновременно), отходы, использованное сырьё, комментарий мастера.
    /// </summary>
    public static IReadOnlyList<string> OpenedProblems(ProductionShift s)
    {
        var problems = new List<string>();
        if (s.OpenedAt is null)
        {
            return problems;
        }

        if (!s.Crew.Any(c => Working(c.Attendance)))
        {
            problems.Add("Состав смены: нет ни одного работника на месте.");
        }

        if (s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Unchecked) is > 0 and var n)
        {
            problems.Add($"Состав смены: не проверена явка — {n}.");
        }

        if (s.Downtimes.Count == 0 && !s.NoDowntime)
        {
            problems.Add("Простои: внесите простои или отметьте, что их не было.");
        }
        else if (s.Downtimes.Count > 0 && s.NoDowntime)
        {
            problems.Add("Простои: отмечено «простоев не было», но простои внесены.");
        }

        if (s.WasteKg is null)
        {
            problems.Add(WasteMissing);
        }

        if (!s.Materials.Any(m => m.Kind == ProductionShiftMaterialKind.Weighed))
        {
            problems.Add("Внесите использованное сырьё (взвешено).");
        }

        if (string.IsNullOrWhiteSpace(s.Comment))
        {
            problems.Add("Напишите комментарий мастера к смене.");
        }

        return problems;
    }

    /// <summary>Испарение на выпечке: масса до − масса после по этапам выпечки с обеими массами; процент — от массы до. Нет выпечки — пусто.</summary>
    public static (decimal? Kg, decimal? Percent) Evaporation(IReadOnlyList<ShiftStageInfo> template, ProductionShift s)
    {
        var baking = template.Where(t => t.Kind == ProductionStageKind.Baking).Select(t => t.No).ToHashSet();
        var rows = s.Stages.Where(x => baking.Contains(x.StageNo) && x.InputKg > 0 && x.OutputKg is not null).ToList();
        if (rows.Count == 0)
        {
            return (null, null);
        }

        var input = rows.Sum(x => x.InputKg!.Value);
        var kg = input - rows.Sum(x => x.OutputKg!.Value);
        return (kg, input > 0 ? decimal.Round(kg / input * 100, 2) : null);
    }

    /// <summary>
    /// Уведомление о закрытой смене: «Смена SHF-… закрыта — ждёт утверждения» или, если годный выход меньше плана смены, «Не выполнен план смены:
    /// SHF-… — 85 %». В тексте — цех, дата, смена, продукт, факт из плана, задание.
    /// </summary>
    public static (string Title, string Body) ClosedNotice(string number, string workshop, DateOnly date, int shiftNo, string product, string unit, decimal fact,
        decimal? plan, string order)
    {
        var missed = plan is > 0 && fact < plan;
        var title = missed
            ? $"Не выполнен план смены: {number} — {ProcurementRules.Quantity(decimal.Round(fact / plan!.Value * 100, 1))} %"
            : $"Смена {number} закрыта — ждёт утверждения";
        var body = $"{workshop}, {date:dd.MM.yyyy}, смена {shiftNo}; {product}: годный выход {ProcurementRules.Quantity(fact)}"
                   + (plan is > 0 ? $" из {ProcurementRules.Quantity(plan.Value)}" : "") + $" {unit}; задание {order}" + (missed ? "; смена ждёт утверждения" : "");
        return (title, body);
    }

    /// <summary>Сводка смены из её данных, плана смены и сырья задания.</summary>
    public static ShiftSummary Summary(ProductionShift s, IReadOnlyList<ShiftStageInfo> template, decimal? planQty, decimal orderQty, string unit,
        IReadOnlyList<ShiftRawView> raw)
    {
        var (evaporation, evaporationPercent) = Evaporation(template, s);
        var basis = planQty ?? orderQty;
        return new ShiftSummary(planQty, orderQty, unit, s.GoodOutput, s.GoodOutput is { } fact && basis > 0 ? decimal.Round(fact / basis * 100, 1) : null,
            s.Defects.Sum(d => d.QuantityKg), s.WasteKg, evaporation, evaporationPercent, s.Downtimes.Sum(d => d.Minutes), s.Crew.Count,
            s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Present), s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Late),
            s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Absent), s.Crew.Count(c => c.Attendance == ProductionCrewAttendance.Unchecked), raw);
    }

    public static string Serialize(ShiftSummary summary) => JsonSerializer.Serialize(summary, Json);

    public static ShiftSummary? Deserialize(string? report)
    {
        if (string.IsNullOrWhiteSpace(report))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ShiftSummary>(report, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Label(ProductionCrewAttendance a) => a switch
    {
        ProductionCrewAttendance.Present => "на месте",
        ProductionCrewAttendance.Late => "опоздал",
        ProductionCrewAttendance.Absent => "отсутствует",
        _ => "явка не проверена",
    };

    public static string Label(ProductionDowntimeReason r) => r switch
    {
        ProductionDowntimeReason.Equipment => "оборудование",
        ProductionDowntimeReason.RawMaterial => "нет сырья",
        ProductionDowntimeReason.Power => "электричество",
        ProductionDowntimeReason.Staff => "нехватка людей",
        ProductionDowntimeReason.Organization => "организация",
        ProductionDowntimeReason.Quality => "качество",
        _ => "другое",
    };
}
