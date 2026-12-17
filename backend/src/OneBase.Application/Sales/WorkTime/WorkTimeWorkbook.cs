using System.Text.Json;
using OneBase.Application.Reports;

namespace OneBase.Application.Sales.WorkTime;

/// <summary>Excel рабочего времени ТП (общий IReportWorkbookWriter): «Итоги» по ТП и «По дням».</summary>
public static class WorkTimeWorkbook
{
    /// <summary>Подписи статусов дня — те же, что на экране.</summary>
    public static string StatusTitle(string status) => status switch
    {
        WorkDayStatus.NoSchedule => "Нет графика",
        WorkDayStatus.DayOff => "Выходной",
        WorkDayStatus.DayOffWork => "Работа в выходной",
        WorkDayStatus.Future => "Впереди",
        WorkDayStatus.Upcoming => "Смена не началась",
        WorkDayStatus.NotStarted => "Не начал",
        WorkDayStatus.WaitingData => "Ждём данные Linko",
        WorkDayStatus.Working => "Работает",
        WorkDayStatus.Finished => "Завершил",
        WorkDayStatus.NoEnd => "Нет окончания",
        WorkDayStatus.Absent => "Отсутствовал",
        _ => status,
    };

    public static string SourceTitle(string? source) => source switch
    {
        "correction" => "исправление",
        "linko" => "визит Linko",
        _ => "",
    };

    private static JsonElement J(object? value) => JsonSerializer.SerializeToElement(value);

    private static decimal? Hours(int? minutes) => minutes is { } m ? Math.Round(m / 60m, 2) : null;

    public static AiReportContent Build(WorkReport report)
    {
        var period = $"{report.From:dd.MM.yyyy} — {report.To:dd.MM.yyyy}";
        var totals = new AiReportSheet("Итоги",
        [
            new("ТП", ReportFormats.Text), new("Подразделение", ReportFormats.Text), new("РМ", ReportFormats.Text), new("Супервайзер", ReportFormats.Text),
            new("Рабочих дней по графику", ReportFormats.Integer), new("Начато дней", ReportFormats.Integer), new("Полных дней", ReportFormats.Integer),
            new("Опозданий", ReportFormats.Integer), new("Опоздания, мин", ReportFormats.Integer),
            new("Ранних уходов", ReportFormats.Integer), new("Ранний уход, мин", ReportFormats.Integer),
            new("Отработано, ч", ReportFormats.Number), new("По графику, ч", ReportFormats.Number),
            new("Отсутствий", ReportFormats.Integer), new("Переработка, мин", ReportFormats.Integer), new("Работа в выходной, дн", ReportFormats.Integer),
            new("Без окончания, дн", ReportFormats.Integer),
        ],
        report.Rows.Select(r => (IReadOnlyList<JsonElement>)
        [
            J(r.Name), J(r.RegionName), J(r.DirectionName), J(r.Supervisor), J(r.PlannedDays), J(r.StartedDays), J(r.FullDays), J(r.LateCount), J(r.LateMinutes),
            J(r.EarlyLeaveCount), J(r.EarlyLeaveMinutes), J(Hours(r.WorkedMinutes)), J(Hours(r.PlannedMinutes)), J(r.Absences), J(r.OvertimeMinutes),
            J(r.DayOffWorkDays), J(r.NoEndDays),
        ]).ToList(),
        Total: true,
        Note: $"Период {period}. Опоздание — начало позже графика больше чем на {report.Settings.LateGraceMinutes} мин (минуты — от начала смены); ранний уход — "
              + $"окончание раньше больше чем на {report.Settings.EarlyLeaveGraceMinutes} мин; переработка — от {report.Settings.OvertimeMinMinutes} мин после смены и вся "
              + "работа в выходной; полный день — с началом и окончанием, без опоздания и раннего ухода; отработано — без перерыва.");

        var days = new AiReportSheet("По дням",
        [
            new("Дата", ReportFormats.Date), new("ТП", ReportFormats.Text), new("Подразделение", ReportFormats.Text), new("График", ReportFormats.Text),
            new("Факт. начало", ReportFormats.Text), new("Источник начала", ReportFormats.Text), new("Опоздание, мин", ReportFormats.Integer),
            new("Факт. окончание", ReportFormats.Text), new("Источник окончания", ReportFormats.Text), new("Ранний уход, мин", ReportFormats.Integer),
            new("Переработка, мин", ReportFormats.Integer), new("Отработано, ч", ReportFormats.Number), new("Статус", ReportFormats.Text),
        ],
        report.Days.OrderBy(d => d.Date).ThenBy(d => d.Name).Select(d => (IReadOnlyList<JsonElement>)
        [
            J(d.Date.ToString("yyyy-MM-dd")), J(d.Name), J(d.RegionName), J(d.PlanTitle ?? "Нет графика"), J(d.Start?.Time), J(SourceTitle(d.Start?.Source)),
            J(d.LateMinutes), J(d.End?.Time), J(SourceTitle(d.End?.Source)), J(d.EarlyLeaveMinutes), J(d.OvertimeMinutes), J(Hours(d.WorkedMinutes)),
            J(StatusTitle(d.Status)),
        ]).ToList(),
        Total: true);

        return new AiReportContent($"Рабочее время ТП — {period}", [totals, days], ["OneBase: Продажи → Рабочее время", "Linko: отметки визитов"]);
    }
}
