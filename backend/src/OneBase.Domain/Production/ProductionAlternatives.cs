using OneBase.Domain.Common;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;

namespace OneBase.Domain.Production;

/// <summary>
/// Альтернативное сырьё технологической карты (на код карты — действует для всех её версий): чем можно заменить основное сырьё. Коэффициент —
/// сколько единиц альтернативы (UnitCode) идёт вместо одной единицы склада основного; UnitFactor — сколько единиц склада альтернативы в одной
/// UnitCode (снимок на момент правки). Допустимое количество — доля потребности основного в задании (MaxPercent) и, если указано, не больше
/// MaxQty (в UnitCode) на задание. Ограничения и условия применения — текст технолога. Не удаляется — отключается (история остаётся).
/// </summary>
public class ProductionRecipeAlternative : Entity
{
    public required string RecipeCode { get; set; }
    public Guid MainItemId { get; set; }
    public ProcurementItem? MainItem { get; set; }
    public Guid AltItemId { get; set; }
    public ProcurementItem? AltItem { get; set; }
    public decimal Factor { get; set; }
    public required string UnitCode { get; set; }
    public decimal UnitFactor { get; set; } = 1;
    public decimal MaxPercent { get; set; } = 100;
    public decimal? MaxQty { get; set; }
    public string? Limits { get; set; }
    public string? Conditions { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedById { get; set; }
    public Guid? UpdatedById { get; set; }
    public uint Version { get; set; }
}

/// <summary>Замена сырья по заданию: предложена → подтверждена технологом (или начальником производства) / отклонена / отозвана.</summary>
public enum ProductionSubstitutionStatus
{
    Pending,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>
/// Замена сырья в задании на выпуск: сколько основного (в его единице склада) заменить и сколько альтернативы (в её единице склада) выдать
/// вместо; коэффициент — в единицах склада (снимок). Остатки основного и альтернативы — на момент предложения. Без подтверждения задание не
/// меняется; подтверждённая уменьшает потребность основного и добавляет потребность альтернативы — выдача и сверка идут уже по ним.
/// </summary>
public class ProductionSubstitution : Entity
{
    public Guid OrderId { get; set; }
    public ProductionOrder? Order { get; set; }
    public Guid AlternativeId { get; set; }
    public ProductionRecipeAlternative? Alternative { get; set; }
    public Guid MainItemId { get; set; }
    public ProcurementItem? MainItem { get; set; }
    public Guid AltItemId { get; set; }
    public ProcurementItem? AltItem { get; set; }
    public decimal Factor { get; set; }
    public decimal MainQty { get; set; }
    public decimal AltQty { get; set; }
    public decimal MainAvailable { get; set; }
    public decimal AltAvailable { get; set; }
    public ProductionSubstitutionStatus Status { get; set; } = ProductionSubstitutionStatus.Pending;
    public string? Reason { get; set; }
    public Guid RequestedById { get; set; }
    public User? RequestedBy { get; set; }
    public Guid? DecidedById { get; set; }
    public User? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public Guid? ClientKey { get; set; }
    public uint Version { get; set; }
}
