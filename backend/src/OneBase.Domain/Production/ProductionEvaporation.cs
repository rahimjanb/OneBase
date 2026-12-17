using OneBase.Domain.Common;
using OneBase.Domain.Identity;

namespace OneBase.Domain.Production;

/// <summary>Испарение смены: ждёт подтверждения, подтверждено, возвращено на уточнение.</summary>
public enum ProductionEvaporationStatus
{
    Pending,
    Confirmed,
    Returned,
}

/// <summary>
/// Испарение на этапе выпечки в смене (этап 7 модуля производства) — снимок при закрытии смены: масса до и после выпечки, фактическое
/// испарение (кг и % от массы до), норматив по техкарте (100 % − нормативный выход этапа; допуск — из допуска выхода), отклонение (факт −
/// норма, п.п.), вне допуска ли, причина и комментарий из смены, ответственный (мастер смены). Подтверждает начальник производства или
/// уполномоченный технолог, может вернуть на уточнение; каждое решение — в истории смены. Повторное закрытие смены с другими данными
/// возвращает испарение в «ждёт подтверждения».
/// </summary>
public class ProductionEvaporation : Entity
{
    public Guid ShiftId { get; set; }
    public ProductionShift? Shift { get; set; }
    public int StageNo { get; set; }
    public required string StageName { get; set; }
    public decimal InputKg { get; set; }
    public decimal OutputKg { get; set; }
    public decimal ActualKg { get; set; }
    public decimal ActualPercent { get; set; }
    public decimal NormPercent { get; set; }
    public decimal? MinPercent { get; set; }
    public decimal? MaxPercent { get; set; }
    public decimal DeviationPercent { get; set; }
    public bool OutOfRange { get; set; }
    public string? Reason { get; set; }
    public string? Comment { get; set; }
    public Guid? ResponsibleId { get; set; }
    public User? Responsible { get; set; }
    public ProductionEvaporationStatus Status { get; set; } = ProductionEvaporationStatus.Pending;
    public Guid? RecordedById { get; set; }
    public User? RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public uint Version { get; set; }
}
