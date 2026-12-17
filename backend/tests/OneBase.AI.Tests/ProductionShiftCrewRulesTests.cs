using OneBase.Application.Production;
using OneBase.Domain.Production;

namespace OneBase.AI.Tests;

/// <summary>Правила смен с составом: время смены по настройкам цеха, пересечения, явка по табелю Verifix, полнота закрытия, испарение и сводка.</summary>
public class ProductionShiftCrewRulesTests
{
    private static readonly DateOnly Day = new(2026, 12, 16);

    private static DateTimeOffset At(int day, int hour) => new(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(5));

    [Fact]
    public void Default_windows_follow_the_workshop_settings()
    {
        // Две смены по умолчанию: 08:00–20:00 и ночная 20:00–08:00 следующего дня.
        var two = ProductionShiftCrewRules.Windows(Day, 2, null, null);
        Assert.Equal((At(16, 8), At(16, 20)), (two[0].StartsAt, two[0].EndsAt));
        Assert.Equal((At(16, 20), At(17, 8)), (two[1].StartsAt, two[1].EndsAt));

        // Три смены — по 8 часов; своё начало и длина смены цеха.
        var three = ProductionShiftCrewRules.Windows(Day, 3, null, null);
        Assert.Equal([8, 16, 0], three.Select(w => w.StartsAt.Hour));
        Assert.All(three, w => Assert.Equal(TimeSpan.FromHours(8), w.EndsAt - w.StartsAt));
        var custom = ProductionShiftCrewRules.Window(Day, 2, new TimeOnly(7, 0), 10, 2);
        Assert.Equal((At(16, 17), At(17, 3)), (custom.StartsAt, custom.EndsAt));
        Assert.Equal(12, ProductionShiftCrewRules.Hours(1, null));
        Assert.Equal(6, ProductionShiftCrewRules.Hours(4, null));
    }

    [Fact]
    public void Overlaps_and_window_checks()
    {
        // Смена до 20:00 не пересекается со сменой с 20:00; час общего времени — пересечение.
        Assert.False(ProductionShiftCrewRules.Overlaps(At(16, 8), At(16, 20), At(16, 20), At(17, 8)));
        Assert.True(ProductionShiftCrewRules.Overlaps(At(16, 8), At(16, 20), At(16, 19), At(17, 7)));
        Assert.True(ProductionShiftCrewRules.Overlaps(At(16, 10), At(16, 12), At(16, 8), At(16, 20)));

        Assert.Null(ProductionShiftCrewRules.WindowProblem(Day, At(16, 20), At(17, 8)));
        Assert.NotNull(ProductionShiftCrewRules.WindowProblem(Day, At(16, 20), At(16, 20)));
        Assert.NotNull(ProductionShiftCrewRules.WindowProblem(Day, At(16, 8), At(17, 9)));
        Assert.NotNull(ProductionShiftCrewRules.WindowProblem(Day, At(17, 8), At(17, 20)));
    }

    [Fact]
    public void Attendance_from_the_verifix_day()
    {
        Assert.Equal(ProductionCrewAttendance.Present, ProductionShiftCrewRules.FromDay("present"));
        Assert.Equal(ProductionCrewAttendance.Late, ProductionShiftCrewRules.FromDay("late"));
        Assert.Equal(ProductionCrewAttendance.Absent, ProductionShiftCrewRules.FromDay("leave"));
        Assert.Equal(ProductionCrewAttendance.Absent, ProductionShiftCrewRules.FromDay("absent"));
        Assert.Equal(ProductionCrewAttendance.Unchecked, ProductionShiftCrewRules.FromDay("expected"));
        Assert.Equal(ProductionCrewAttendance.Unchecked, ProductionShiftCrewRules.FromDay(null));

        // Автоподбор не берёт тех, кто по табелю не работает в этот день.
        Assert.True(ProductionShiftCrewRules.Away("leave"));
        Assert.True(ProductionShiftCrewRules.Away("dayoff"));
        Assert.True(ProductionShiftCrewRules.Away("absent"));
        Assert.False(ProductionShiftCrewRules.Away("expected"));
        Assert.False(ProductionShiftCrewRules.Away(null));
    }

    [Fact]
    public void Opened_shift_needs_crew_downtime_waste_raw_and_master_comment_before_closing()
    {
        // Смена без состава (введена раньше) — без дополнительных проверок.
        Assert.Empty(ProductionShiftCrewRules.OpenedProblems(new ProductionShift { Number = "SHF-1" }));

        var shift = new ProductionShift { Number = "SHF-2", OpenedAt = At(16, 8) };
        shift.Crew.Add(new ProductionShiftCrewMember { Name = "А", Attendance = ProductionCrewAttendance.Absent });
        shift.Crew.Add(new ProductionShiftCrewMember { Name = "Б", Attendance = ProductionCrewAttendance.Unchecked });
        var problems = ProductionShiftCrewRules.OpenedProblems(shift);
        Assert.Equal(6, problems.Count);
        Assert.Contains("Состав смены: нет ни одного работника на месте.", problems);
        Assert.Contains("Состав смены: не проверена явка — 1.", problems);

        shift.Crew.Last().Attendance = ProductionCrewAttendance.Late;
        shift.NoDowntime = true;
        shift.WasteKg = 0;
        shift.Comment = "Без замечаний";
        shift.Materials.Add(new ProductionShiftMaterial { Kind = ProductionShiftMaterialKind.Weighed, Quantity = 10 });
        Assert.Empty(ProductionShiftCrewRules.OpenedProblems(shift));

        // «Простоев не было» и строки простоев одновременно — противоречие.
        shift.Downtimes.Add(new ProductionShiftDowntime { Minutes = 15, Reason = ProductionDowntimeReason.Power });
        Assert.Equal(["Простои: отмечено «простоев не было», но простои внесены."], ProductionShiftCrewRules.OpenedProblems(shift));
        shift.NoDowntime = false;
        Assert.Empty(ProductionShiftCrewRules.OpenedProblems(shift));
    }

    [Fact]
    public void Evaporation_and_summary()
    {
        var template = new List<ShiftStageInfo>
        {
            new(1, "Замес", ProductionStageKind.Mixing, 100, null, null, 0, null, null, null, false, [], []),
            new(2, "Выпечка", ProductionStageKind.Baking, 87.5m, 86, 89, 0, null, null, null, false, [], []),
        };
        var shift = new ProductionShift { Number = "SHF-3", OpenedAt = At(16, 8), GoodOutput = 450, WasteKg = 2 };
        shift.Stages.Add(new ProductionShiftStage { StageNo = 2, Done = true, InputKg = 500, OutputKg = 440 });
        shift.Defects.Add(new ProductionShiftDefect { StageNo = 2, Name = "Подгорело", QuantityKg = 5 });
        shift.Downtimes.Add(new ProductionShiftDowntime { Minutes = 20 });
        shift.Downtimes.Add(new ProductionShiftDowntime { Minutes = 10 });
        shift.Crew.Add(new ProductionShiftCrewMember { Name = "А", Attendance = ProductionCrewAttendance.Present });
        shift.Crew.Add(new ProductionShiftCrewMember { Name = "Б", Attendance = ProductionCrewAttendance.Absent });
        Assert.Equal((60m, 12m), ProductionShiftCrewRules.Evaporation(template, shift));

        var summary = ProductionShiftCrewRules.Summary(shift, template, 500, 1000, "кг", []);
        Assert.Equal((500m, 90m, 5m, 2m, 30), (summary.PlanQty!.Value, summary.PlanPercent!.Value, summary.DefectKg, summary.WasteKg!.Value, summary.DowntimeMinutes));
        Assert.Equal((2, 1, 1), (summary.Crew, summary.Present, summary.Absent));

        // Без плана смены процент — от плана задания; отчёт переживает сохранение.
        var byOrder = ProductionShiftCrewRules.Summary(shift, template, null, 1000, "кг", []);
        Assert.Equal(45m, byOrder.PlanPercent);
        var restored = ProductionShiftCrewRules.Deserialize(ProductionShiftCrewRules.Serialize(summary));
        Assert.Equal(summary.EvaporationKg, restored!.EvaporationKg);
        Assert.Null(ProductionShiftCrewRules.Deserialize("{не json"));
    }
}
