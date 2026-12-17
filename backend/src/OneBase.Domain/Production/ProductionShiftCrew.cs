using OneBase.Domain.Common;

namespace OneBase.Domain.Production;

/// <summary>Явка человека в смене: не проверена, на месте, опоздал, отсутствует.</summary>
public enum ProductionCrewAttendance
{
    Unchecked,
    Present,
    Late,
    Absent,
}

/// <summary>Причина простоя смены.</summary>
public enum ProductionDowntimeReason
{
    Equipment,
    RawMaterial,
    Power,
    Staff,
    Organization,
    Quality,
    Other,
}

/// <summary>
/// Человек в составе смены: сотрудник Verifix (EmployeeId) и / или пользователь OneBase (UserId); имя и должность — снимок на момент
/// назначения. Явка — проверка мастера (с подсказкой по табелю Verifix: VerifixDay). Отсутствующий остаётся в составе для отчёта; кто его
/// заменил — строка с ReplacesId. Auto — выбран автоподбором. Пересечение с другой сменой разрешено только с причиной от начальника
/// производства (OverlapReason, OverlapApprovedById).
/// </summary>
public class ProductionShiftCrewMember : Entity
{
    public Guid ShiftId { get; set; }
    public ProductionShift? Shift { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? UserId { get; set; }
    public required string Name { get; set; }
    public string? Position { get; set; }
    public ProductionCrewAttendance Attendance { get; set; } = ProductionCrewAttendance.Unchecked;
    public string? VerifixDay { get; set; }
    public Guid? ReplacesId { get; set; }
    public bool Auto { get; set; }
    public string? Comment { get; set; }
    public string? OverlapReason { get; set; }
    public Guid? OverlapApprovedById { get; set; }
    public Guid AddedById { get; set; }
}

/// <summary>Простой смены: когда начался, сколько минут, причина и комментарий, кто внёс.</summary>
public class ProductionShiftDowntime : Entity
{
    public Guid ShiftId { get; set; }
    public ProductionShift? Shift { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public int Minutes { get; set; }
    public ProductionDowntimeReason Reason { get; set; }
    public string? Comment { get; set; }
    public Guid CreatedById { get; set; }
}
