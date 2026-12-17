using OneBase.Domain.Common;
using OneBase.Domain.Identity;

namespace OneBase.Domain.Production;

/// <summary>Как задан норматив отходов категории: процент от годного выпуска смены или количество на смену.</summary>
public enum ProductionWasteBasis
{
    Percent,
    PerShift,
}

/// <summary>
/// Категория отходов цеха (этап 8): своё название, единица, норматив (процент от выпуска или на смену), ответственный. У каждого цеха — свои
/// категории и нормы, единого процента нет. Не удаляется — выключается (факт смен ссылается на неё); изменения — в журнале цеха.
/// </summary>
public class ProductionWasteCategory : Entity
{
    public Guid WorkshopId { get; set; }
    public ProductionWorkshop? Workshop { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = "кг";
    public ProductionWasteBasis Basis { get; set; }
    public decimal Norm { get; set; }
    public Guid? ResponsibleId { get; set; }
    public User? Responsible { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Comment { get; set; }
    public uint Version { get; set; }
}

/// <summary>
/// Фактические отходы смены по категории: количество, норматив на момент ввода (пересчитывается при закрытии), допустимое количество (пусто —
/// не сравнить: выпуск в других единицах или ещё не внесён), превышение, объяснение, ответственный (мастер смены).
/// </summary>
public class ProductionShiftWaste : Entity
{
    public Guid ShiftId { get; set; }
    public ProductionShift? Shift { get; set; }
    public Guid CategoryId { get; set; }
    public ProductionWasteCategory? Category { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string Unit { get; set; } = "кг";
    public ProductionWasteBasis Basis { get; set; }
    public decimal Norm { get; set; }
    public decimal Quantity { get; set; }
    public decimal? AllowedQty { get; set; }
    public bool Exceeded { get; set; }
    public string? Reason { get; set; }
    public Guid? ResponsibleId { get; set; }
    public User? Responsible { get; set; }
    public Guid? RecordedById { get; set; }
    public User? RecordedBy { get; set; }
}
