using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OneBase.Application.Hr;
using OneBase.Domain.Sales;

namespace OneBase.Application.Sales.WorkTime;

/// <summary>Смена дня: начало, окончание и перерыв (необязательно) — время организации (Ташкент). Смены через полночь не бывает.</summary>
public sealed record WorkShift(TimeOnly Start, TimeOnly End, TimeOnly? BreakStart = null, TimeOnly? BreakEnd = null)
{
    /// <summary>Минут работы по плану — без перерыва.</summary>
    public int PlannedMinutes => WorkTimeMath.Worked(DateTime.MinValue.Date + Start.ToTimeSpan(), DateTime.MinValue.Date + End.ToTimeSpan(),
        BreakStart is { } bs ? DateTime.MinValue.Date + bs.ToTimeSpan() : null, BreakEnd is { } be ? DateTime.MinValue.Date + be.ToTimeSpan() : null) ?? 0;

    /// <summary>«09:00–18:00, перерыв 13:00–14:00».</summary>
    public string Title => $"{WorkTimeMath.Hm(Start)}–{WorkTimeMath.Hm(End)}"
                           + (BreakStart is { } b && BreakEnd is { } e ? $", перерыв {WorkTimeMath.Hm(b)}–{WorkTimeMath.Hm(e)}" : "");

    /// <summary>Ошибка ввода смены или null: окончание позже начала, перерыв — оба конца или ни одного, внутри смены.</summary>
    public string? Error()
    {
        if (End <= Start)
        {
            return "Окончание смены должно быть позже начала (смены через полночь не поддерживаются).";
        }

        if (BreakStart is null != BreakEnd is null)
        {
            return "Укажите и начало, и окончание перерыва — или ни одного.";
        }

        if (BreakStart is { } bs && BreakEnd is { } be && (be <= bs || bs < Start || be > End))
        {
            return "Перерыв должен быть внутри смены, и его окончание — позже начала.";
        }

        return null;
    }
}

/// <summary>Недельная сетка графика: 7 дней пн…вс, null — выходной. Хранится в SalesWorkSchedule.DaysJson.</summary>
public static class SalesWorkWeek
{
    private sealed record DayJson(
        [property: JsonPropertyName("start")] string Start,
        [property: JsonPropertyName("end")] string End,
        [property: JsonPropertyName("breakStart")] string? BreakStart,
        [property: JsonPropertyName("breakEnd")] string? BreakEnd);

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static IReadOnlyList<WorkShift?> Parse(string json)
    {
        var days = JsonSerializer.Deserialize<List<DayJson?>>(json, Json) ?? [];
        return Enumerable.Range(0, 7).Select(i => i < days.Count && days[i] is { } d
            ? new WorkShift(WorkTimeMath.ParseTime(d.Start)!.Value, WorkTimeMath.ParseTime(d.End)!.Value, WorkTimeMath.ParseTime(d.BreakStart), WorkTimeMath.ParseTime(d.BreakEnd))
            : null).ToList();
    }

    public static string Serialize(IReadOnlyList<WorkShift?> week) => JsonSerializer.Serialize(
        week.Select(s => s is null ? null : new DayJson(WorkTimeMath.Hm(s.Start), WorkTimeMath.Hm(s.End),
            s.BreakStart is { } b ? WorkTimeMath.Hm(b) : null, s.BreakEnd is { } e ? WorkTimeMath.Hm(e) : null)).ToList(), Json);

    /// <summary>Индекс дня недели в сетке: пн = 0 … вс = 6.</summary>
    public static int Index(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    public static WorkShift? Of(IReadOnlyList<WorkShift?> week, DateOnly date) => week[Index(date)];

    /// <summary>«Пн–Пт 09:00–18:00, Сб 09:00–14:00» — коротко для таблицы.</summary>
    public static string Title(IReadOnlyList<WorkShift?> week)
    {
        string[] names = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"];
        var parts = new List<string>();
        var i = 0;
        while (i < 7)
        {
            if (week[i] is null)
            {
                i++;
                continue;
            }

            var j = i;
            while (j + 1 < 7 && week[j + 1] is { } next && next == week[i])
            {
                j++;
            }

            var days = i == j ? names[i] : $"{names[i]}–{names[j]}";
            parts.Add($"{days} {WorkTimeMath.Hm(week[i]!.Start)}–{WorkTimeMath.Hm(week[i]!.End)}");
            i = j + 1;
        }

        return parts.Count == 0 ? "Все дни выходные" : string.Join(", ", parts);
    }
}

/// <summary>Допуски: опоздание и ранний уход — больше допуска; переработка — не меньше порога.</summary>
public sealed record WorkRules(int LateGraceMinutes, int EarlyLeaveGraceMinutes, int OvertimeMinMinutes)
{
    public static WorkRules Of(SalesWorkSettings s) => new(s.LateGraceMinutes, s.EarlyLeaveGraceMinutes, s.OvertimeMinMinutes);
}

/// <summary>Откуда план дня: нет графика, график, разовое изменение, праздник справочника.</summary>
public enum WorkPlanBasis
{
    None,
    Schedule,
    Override,
    Holiday,
}

/// <summary>План дня ТП. Shift = null — не работает (выходной; при Basis = None — графика нет).</summary>
public sealed record WorkPlan(WorkPlanBasis Basis, WorkShift? Shift, string? Note = null)
{
    public static readonly WorkPlan NoSchedule = new(WorkPlanBasis.None, null);
    public bool Works => Shift is not null;
}

/// <summary>Отметка факта — время организации; Source: linko (визит) или correction (исправление руководителя).</summary>
public sealed record WorkMark(DateTime At, string Source);

/// <summary>Факт дня: начало и окончание (уже выбранные — WorkTimeMath.PickFact).</summary>
public sealed record WorkFact(WorkMark? Start, WorkMark? End)
{
    public static readonly WorkFact None = new(null, null);
}

/// <summary>
/// Данные Linko дошли до момента? Факт берётся из визитов, поэтому «не начал» и «отсутствовал» не решаются, пока визиты не загружены за это
/// время — как правило «отсутствует» HR. LinkoUntil — последняя успешная загрузка визитов (время организации).
/// </summary>
public sealed record WorkCoverage(DateTime? LinkoUntil)
{
    public bool Covers(DateTime moment) => LinkoUntil is { } until && until >= moment;
}

/// <summary>Статусы дня (коды API; подписи — на экране).</summary>
public static class WorkDayStatus
{
    /// <summary>Нет графика (факт, если есть, показывается, но не оценивается).</summary>
    public const string NoSchedule = "no_schedule";

    /// <summary>Выходной по графику, разовому изменению или празднику.</summary>
    public const string DayOff = "day_off";

    /// <summary>Работал в выходной — всё время работы считается переработкой.</summary>
    public const string DayOffWork = "day_off_work";

    /// <summary>День ещё не наступил.</summary>
    public const string Future = "future";

    /// <summary>Смена ещё не началась (или идёт допуск опоздания).</summary>
    public const string Upcoming = "upcoming";

    /// <summary>Смена идёт, а начала нет — опаздывает.</summary>
    public const string NotStarted = "not_started";

    /// <summary>Решить нельзя: визиты Linko ещё не загружены за это время.</summary>
    public const string WaitingData = "waiting_data";

    /// <summary>Начал, ещё не завершил.</summary>
    public const string Working = "working";

    /// <summary>Начал и завершил.</summary>
    public const string Finished = "finished";

    /// <summary>Прошедший день: начал, окончания нет.</summary>
    public const string NoEnd = "no_end";

    /// <summary>Рабочий день прошёл (или смена кончилась), начала нет — отсутствовал.</summary>
    public const string Absent = "absent";
}

/// <summary>
/// Итог дня ТП. LateMinutes / EarlyLeaveMinutes / OvertimeMinutes — 0, если не было; null — нечего считать (нет плана или отметок).
/// LateNowMinutes — сколько минут уже опаздывает (смена идёт, начала нет). RemainingMinutes — сколько осталось до конца смены.
/// FullDay — рабочий день с началом и окончанием без опоздания и раннего ухода.
/// </summary>
public sealed record WorkDayResult(
    string Status,
    int? LateMinutes,
    int? EarlyLeaveMinutes,
    int? OvertimeMinutes,
    int? WorkedMinutes,
    int? PlannedMinutes,
    bool FullDay,
    bool Absent,
    int? LateNowMinutes,
    int? RemainingMinutes);

/// <summary>
/// Расчёт рабочего дня ТП — на сервере, чистыми функциями (те же правила, что у учёта времени HR, HrAttendance):
/// <list type="bullet">
/// <item>опоздание — начал позже начала смены больше чем на допуск; в отчёт идут полные минуты от начала смены (округление вверх);</item>
/// <item>ранний уход — окончание дня раньше окончания смены больше чем на допуск; минуты — от окончания дня до окончания смены;</item>
/// <item>переработка — окончание дня позже окончания смены не меньше чем на порог (минуты после окончания), работа в выходной — всё время;</item>
/// <item>отработано — от начала до окончания без пересечения с перерывом (HrAttendance.Worked);</item>
/// <item>отсутствовал — рабочий день прошёл (или смена кончилась), начала нет, и данные за это время есть.</item>
/// </list>
/// </summary>
public static class WorkTimeMath
{
    public static string Hm(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static TimeOnly? ParseTime(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null
        : TimeOnly.TryParseExact(s.Trim(), ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t
        : throw new FormatException($"Время «{s}» — в формате ЧЧ:ММ.");

    /// <summary>Минуты работы между отметками без перерыва (null — нет обеих отметок или окончание не позже начала).</summary>
    public static int? Worked(DateTime? start, DateTime? end, DateTime? breakStart, DateTime? breakEnd) =>
        HrAttendance.Worked(start, end, breakStart, breakEnd);

    private static int CeilMinutes(TimeSpan span) => (int)Math.Ceiling(span.TotalMinutes - 1e-9);

    private static int FloorMinutes(TimeSpan span) => (int)Math.Floor(span.TotalMinutes + 1e-9);

    /// <summary>
    /// Факт дня: начало — исправление руководителя, иначе первая выполненная отметка визита Linko; окончание — исправление, иначе последняя
    /// отметка визита, но только когда день для Linko закончился (dayOver) и она позже начала. Пока смена идёт, последний визит — не окончание:
    /// визиты ещё идут.
    /// </summary>
    public static WorkFact PickFact(WorkMark? correctedStart, WorkMark? correctedEnd, WorkMark? linkoFirst, WorkMark? linkoLast, bool dayOver)
    {
        var start = correctedStart ?? linkoFirst;
        var end = correctedEnd ?? (dayOver && linkoLast is { } last && (start is null || last.At > start.At) ? last : null);
        return new WorkFact(start, end);
    }

    /// <summary>Итог дня по плану, факту и допускам. now — сейчас по часам организации.</summary>
    public static WorkDayResult Evaluate(DateOnly date, WorkPlan plan, WorkFact fact, WorkRules rules, DateTime now, WorkCoverage coverage)
    {
        var today = DateOnly.FromDateTime(now);
        var start = fact.Start?.At;
        var end = fact.End is { } e && (start is null || e.At > start.Value) ? e.At : (DateTime?)null;

        if (date > today)
        {
            return new WorkDayResult(Status(plan), null, null, null, null, plan.Shift?.PlannedMinutes, false, false, null, null);
        }

        if (plan.Shift is not { } shift)
        {
            var worked = Worked(start, end, null, null);
            if (plan.Basis == WorkPlanBasis.None)
            {
                return new WorkDayResult(WorkDayStatus.NoSchedule, null, null, null, worked, null, false, false, null, null);
            }

            return start is null
                ? new WorkDayResult(WorkDayStatus.DayOff, null, null, null, null, 0, false, false, null, null)
                : new WorkDayResult(WorkDayStatus.DayOffWork, 0, 0, worked ?? 0, worked, 0, false, false, null, null);
        }

        var planStart = date.ToDateTime(shift.Start);
        var planEnd = date.ToDateTime(shift.End);
        DateTime? breakStart = shift.BreakStart is { } bs ? date.ToDateTime(bs) : null;
        DateTime? breakEnd = shift.BreakEnd is { } be ? date.ToDateTime(be) : null;
        var planned = shift.PlannedMinutes;
        var past = date < today;
        var lateFrom = planStart.AddMinutes(rules.LateGraceMinutes);

        if (start is null)
        {
            if (!past && now <= lateFrom)
            {
                return new WorkDayResult(WorkDayStatus.Upcoming, null, null, null, null, planned, false, false, null, null);
            }

            if (!past && now < planEnd)
            {
                return coverage.Covers(lateFrom)
                    ? new WorkDayResult(WorkDayStatus.NotStarted, null, null, null, null, planned, false, false, CeilMinutes(now - planStart), CeilMinutes(planEnd - now))
                    : new WorkDayResult(WorkDayStatus.WaitingData, null, null, null, null, planned, false, false, null, null);
            }

            return coverage.Covers(planEnd)
                ? new WorkDayResult(WorkDayStatus.Absent, null, null, null, null, planned, false, true, null, null)
                : new WorkDayResult(WorkDayStatus.WaitingData, null, null, null, null, planned, false, false, null, null);
        }

        var late = start.Value > lateFrom ? CeilMinutes(start.Value - planStart) : 0;
        if (end is null)
        {
            // Сегодня смена кончилась и визиты загружены за её конец, а окончания нет (один визит за день или исправленное начало позже
            // последнего визита) — как у прошедшего дня «Нет окончания», а не «Работает» до полуночи.
            var over = past || (now >= planEnd && coverage.Covers(planEnd));
            var remaining = !over && now < planEnd ? CeilMinutes(planEnd - now) : 0;
            return new WorkDayResult(over ? WorkDayStatus.NoEnd : WorkDayStatus.Working, late, null, null, null, planned, false, false, null, remaining);
        }

        var early = end.Value < planEnd.AddMinutes(-rules.EarlyLeaveGraceMinutes) ? CeilMinutes(planEnd - end.Value) : 0;
        var overtime = end.Value > planEnd && (end.Value - planEnd).TotalMinutes >= rules.OvertimeMinMinutes ? FloorMinutes(end.Value - planEnd) : 0;
        var workedMinutes = Worked(start, end, breakStart, breakEnd);
        return new WorkDayResult(WorkDayStatus.Finished, late, early, overtime, workedMinutes, planned, late == 0 && early == 0, false, null, 0);
    }

    private static string Status(WorkPlan plan) => plan.Basis == WorkPlanBasis.None ? WorkDayStatus.NoSchedule : plan.Works ? WorkDayStatus.Future : WorkDayStatus.DayOff;
}
