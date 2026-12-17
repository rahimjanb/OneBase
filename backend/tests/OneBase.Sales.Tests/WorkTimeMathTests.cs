using OneBase.Application.Sales.WorkTime;

namespace OneBase.Sales.Tests;

/// <summary>
/// Расчёт рабочего дня ТП (WorkTimeMath): опоздание с допуском, ранний уход и переработка, отработанное время без перерыва, выходные и
/// праздники, «нет графика», не начал / отсутствовал только при данных Linko, индивидуальная недельная сетка, факт дня (исправление или визиты
/// Linko) и часовой пояс (время организации — Ташкент).
/// </summary>
public class WorkTimeMathTests
{
    private static readonly DateOnly Day = new(2026, 12, 15); // вторник
    private static readonly WorkRules Rules = new(5, 5, 15);
    private static readonly WorkShift NineToSix = new(new TimeOnly(9, 0), new TimeOnly(18, 0), new TimeOnly(13, 0), new TimeOnly(14, 0));
    private static readonly WorkPlan Plan = new(WorkPlanBasis.Schedule, NineToSix);
    private static readonly DateTime Evening = Day.ToDateTime(new TimeOnly(23, 0));

    private static DateTime At(int h, int m, int s = 0) => Day.ToDateTime(new TimeOnly(h, m, s));

    private static WorkFact Fact(DateTime? start, DateTime? end) =>
        new(start is { } a ? new WorkMark(a, "linko") : null, end is { } b ? new WorkMark(b, "linko") : null);

    /// <summary>По умолчанию визиты Linko загружены по «сейчас».</summary>
    private static WorkDayResult Eval(WorkFact fact, DateTime? now = null, WorkPlan? plan = null, WorkCoverage? coverage = null) =>
        WorkTimeMath.Evaluate(Day, plan ?? Plan, fact, Rules, now ?? Evening, coverage ?? new WorkCoverage(now ?? Evening));

    [Fact]
    public void Lateness_counts_full_minutes_from_shift_start_only_beyond_the_grace()
    {
        Assert.Equal(0, Eval(Fact(At(8, 50), At(18, 0))).LateMinutes);
        Assert.Equal(0, Eval(Fact(At(9, 5), At(18, 0))).LateMinutes); // ровно допуск — не опоздание
        Assert.Equal(6, Eval(Fact(At(9, 5, 30), At(18, 0))).LateMinutes); // за допуском — минуты от начала смены, вверх
        Assert.Equal(20, Eval(Fact(At(9, 20), At(18, 0))).LateMinutes);
        Assert.False(Eval(Fact(At(9, 20), At(18, 0))).FullDay);
        Assert.True(Eval(Fact(At(9, 0), At(18, 0))).FullDay);
    }

    [Fact]
    public void Early_leave_and_overtime_use_their_own_thresholds()
    {
        var onTime = Eval(Fact(At(9, 0), At(17, 56)));
        Assert.Equal((0, 0), (onTime.EarlyLeaveMinutes, onTime.OvertimeMinutes));

        var early = Eval(Fact(At(9, 0), At(17, 40)));
        Assert.Equal(20, early.EarlyLeaveMinutes);
        Assert.False(early.FullDay);

        Assert.Equal(0, Eval(Fact(At(9, 0), At(18, 14))).OvertimeMinutes); // меньше порога 15 мин
        Assert.Equal(30, Eval(Fact(At(9, 0), At(18, 30))).OvertimeMinutes);
        Assert.Equal(WorkDayStatus.Finished, Eval(Fact(At(9, 0), At(18, 30))).Status);
    }

    [Fact]
    public void Worked_time_excludes_the_break()
    {
        Assert.Equal(480, NineToSix.PlannedMinutes);
        Assert.Equal(480, Eval(Fact(At(9, 0), At(18, 0))).WorkedMinutes);
        Assert.Equal(490, Eval(Fact(At(9, 20), At(18, 30))).WorkedMinutes);
        Assert.Equal(180, Eval(Fact(At(13, 30), At(17, 0))).WorkedMinutes); // пришёл в перерыв: перерыв считается с 13:30
    }

    [Fact]
    public void Days_off_and_holidays_are_not_late_and_work_on_them_is_overtime()
    {
        var off = new WorkPlan(WorkPlanBasis.Schedule, null);
        Assert.Equal(WorkDayStatus.DayOff, Eval(WorkFact.None, plan: off).Status);
        Assert.False(Eval(WorkFact.None, plan: off).Absent);

        var worked = Eval(Fact(At(10, 0), At(14, 0)), plan: off);
        Assert.Equal(WorkDayStatus.DayOffWork, worked.Status);
        Assert.Equal(240, worked.OvertimeMinutes);
        Assert.Equal(0, worked.LateMinutes);

        var holiday = new WorkPlan(WorkPlanBasis.Holiday, null, "День Конституции");
        Assert.Equal(WorkDayStatus.DayOff, Eval(WorkFact.None, plan: holiday).Status);
    }

    [Fact]
    public void Without_a_schedule_nothing_is_judged()
    {
        var r = Eval(Fact(At(11, 0), At(15, 0)), plan: WorkPlan.NoSchedule);
        Assert.Equal(WorkDayStatus.NoSchedule, r.Status);
        Assert.Null(r.LateMinutes);
        Assert.Null(r.EarlyLeaveMinutes);
        Assert.Equal(240, r.WorkedMinutes);
        Assert.Equal(WorkDayStatus.NoSchedule, Eval(WorkFact.None, plan: WorkPlan.NoSchedule).Status);
    }

    [Fact]
    public void A_running_day_goes_upcoming_then_not_started_then_absent()
    {
        Assert.Equal(WorkDayStatus.Upcoming, Eval(WorkFact.None, At(8, 30)).Status);
        Assert.Equal(WorkDayStatus.Upcoming, Eval(WorkFact.None, At(9, 4)).Status); // ещё допуск

        var late = Eval(WorkFact.None, At(9, 30));
        Assert.Equal(WorkDayStatus.NotStarted, late.Status);
        Assert.Equal(30, late.LateNowMinutes);
        Assert.Equal(510, late.RemainingMinutes);

        Assert.Equal(WorkDayStatus.Absent, Eval(WorkFact.None, At(18, 0)).Status);
        Assert.True(Eval(WorkFact.None, At(18, 0)).Absent);

        var working = Eval(Fact(At(9, 0), null), At(12, 0));
        Assert.Equal(WorkDayStatus.Working, working.Status);
        Assert.Equal(360, working.RemainingMinutes);

        // Сегодня смена кончилась и визиты загружены за её конец, а окончания нет (один визит за день) — «Нет окончания», а не «Работает»;
        // визиты за конец смены ещё не загружены — пока «Работает».
        Assert.Equal(WorkDayStatus.NoEnd, Eval(Fact(At(9, 0), null), At(19, 0)).Status);
        Assert.Equal(WorkDayStatus.Working, Eval(Fact(At(9, 0), null), At(19, 0), coverage: new WorkCoverage(At(17, 0))).Status);

        // Прошедший день: начал, окончания нет; не начал вовсе — отсутствовал.
        var tomorrow = Day.AddDays(1).ToDateTime(new TimeOnly(10, 0));
        Assert.Equal(WorkDayStatus.NoEnd, Eval(Fact(At(9, 0), null), tomorrow).Status);
        Assert.Equal(WorkDayStatus.Absent, Eval(WorkFact.None, tomorrow).Status);

        // Будущий день — только план.
        Assert.Equal(WorkDayStatus.Future, WorkTimeMath.Evaluate(Day, Plan, WorkFact.None, Rules, At(8, 0).AddDays(-1), new WorkCoverage(null)).Status);
    }

    [Fact]
    public void Linko_based_statuses_wait_for_the_data()
    {
        var notLoaded = new WorkCoverage(At(9, 0));
        Assert.Equal(WorkDayStatus.WaitingData, Eval(WorkFact.None, At(9, 30), coverage: notLoaded).Status);
        Assert.Equal(WorkDayStatus.WaitingData, Eval(WorkFact.None, At(9, 30), coverage: new WorkCoverage(null)).Status); // визиты ещё не загружались
        Assert.Equal(WorkDayStatus.WaitingData, Eval(WorkFact.None, Evening, coverage: notLoaded).Status); // не «отсутствовал», пока нет визитов за день

        var loaded = new WorkCoverage(At(9, 25));
        Assert.Equal(WorkDayStatus.NotStarted, Eval(WorkFact.None, At(9, 30), coverage: loaded).Status);
        Assert.Equal(WorkDayStatus.Absent, Eval(WorkFact.None, Evening, coverage: new WorkCoverage(Evening)).Status);
    }

    [Fact]
    public void Fact_is_the_correction_or_else_the_first_and_last_linko_visit()
    {
        var first = new WorkMark(At(10, 8), "linko");
        var last = new WorkMark(At(15, 25), "linko");
        var fixedStart = new WorkMark(At(8, 58), "correction");
        var fixedEnd = new WorkMark(At(18, 2), "correction");

        Assert.Equal(new WorkFact(first, last), WorkTimeMath.PickFact(null, null, first, last, true));
        Assert.Equal(new WorkFact(first, null), WorkTimeMath.PickFact(null, null, first, last, false)); // смена идёт: визиты ещё будут
        Assert.Equal(new WorkFact(fixedStart, fixedEnd), WorkTimeMath.PickFact(fixedStart, fixedEnd, first, last, false)); // исправление сильнее Linko
        Assert.Equal(new WorkFact(fixedStart, last), WorkTimeMath.PickFact(fixedStart, null, first, last, true));
        Assert.Equal(new WorkFact(first, fixedEnd), WorkTimeMath.PickFact(null, fixedEnd, first, last, true));
        Assert.Equal(WorkFact.None, WorkTimeMath.PickFact(null, null, null, null, true)); // визитов нет

        // Один визит за день — начало есть, окончания нет (последний визит не позже начала).
        Assert.Equal(new WorkFact(first, null), WorkTimeMath.PickFact(null, null, first, first, true));
    }

    [Fact]
    public void Individual_week_grid_maps_weekdays_and_round_trips()
    {
        var saturday = new WorkShift(new TimeOnly(9, 0), new TimeOnly(14, 0));
        WorkShift?[] week = [NineToSix, NineToSix, NineToSix, NineToSix, NineToSix, saturday, null];
        var json = SalesWorkWeek.Serialize(week);
        var back = SalesWorkWeek.Parse(json);
        Assert.Equal(week, back);
        Assert.Equal(NineToSix, SalesWorkWeek.Of(back, new DateOnly(2026, 12, 14))); // понедельник
        Assert.Equal(saturday, SalesWorkWeek.Of(back, new DateOnly(2026, 12, 19))); // суббота
        Assert.Null(SalesWorkWeek.Of(back, new DateOnly(2026, 12, 20))); // воскресенье
        Assert.Equal("Пн–Пт 09:00–18:00, Сб 09:00–14:00", SalesWorkWeek.Title(back));
        Assert.Equal(300, saturday.PlannedMinutes);
    }

    [Fact]
    public void Shift_input_is_validated()
    {
        Assert.NotNull(new WorkShift(new TimeOnly(18, 0), new TimeOnly(9, 0)).Error()); // через полночь
        Assert.NotNull(new WorkShift(new TimeOnly(9, 0), new TimeOnly(18, 0), new TimeOnly(13, 0)).Error()); // перерыв без конца
        Assert.NotNull(new WorkShift(new TimeOnly(9, 0), new TimeOnly(18, 0), new TimeOnly(8, 0), new TimeOnly(8, 30)).Error()); // перерыв вне смены
        Assert.Null(NineToSix.Error());
        Assert.Throws<FormatException>(() => WorkTimeMath.ParseTime("9 часов"));
        Assert.Equal(new TimeOnly(9, 5), WorkTimeMath.ParseTime("9:05"));
    }

    [Fact]
    public void Times_are_organisation_time_whatever_the_device_time_zone()
    {
        // 08:58 по Ташкенту, записанное с часами Москвы (+03:00) — 06:58; сервер хранит UTC и считает по Ташкенту.
        var moscow = new DateTimeOffset(2026, 12, 15, 6, 58, 0, TimeSpan.FromHours(3));
        Assert.Equal(At(8, 58), SalesWorkTimeService.Local(moscow));
        Assert.Equal(At(8, 58), SalesWorkTimeService.Local(moscow.ToUniversalTime()));
        Assert.Equal(0, Eval(Fact(SalesWorkTimeService.Local(moscow), At(18, 0))).LateMinutes);

        // 19:30 UTC — уже следующий день в Ташкенте (00:30): отметка попадает в рабочую дату организации, не в дату UTC.
        var lateNight = new DateTimeOffset(2026, 12, 15, 19, 30, 0, TimeSpan.Zero);
        Assert.Equal(Day.AddDays(1), OneBase.Application.Field.FieldClock.LocalDate(lateNight));
    }
}
