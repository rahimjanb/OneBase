using OneBase.Domain.Common;
using OneBase.Domain.Identity;

namespace OneBase.Domain.Production;

/// <summary>
/// Роль человека в цехе: мастер смены (видит план цеха, предлагает изменения, делит дневной объём по сменам, открывает и ведёт свои смены)
/// и сотрудник цеха (оператор, работник, технолог или контролёр, работающий только в этом цехе). Кто закреплён за цехами любой ролью и не
/// начальник производства, тот видит и меняет данные производства только своих цехов — сколько бы прав ни дала роль.
/// </summary>
public static class ProductionWorkshopRoles
{
    public const string Master = "master";
    public const string Staff = "staff";
}

/// <summary>
/// Цех производства — отдел, отмеченный цехом (признак не по коду отдела: коды заводят люди). Рабочие дни — маска по дням недели (бит 0 —
/// понедельник … бит 6 — воскресенье): по ним план автоматически раскладывается по дням. Смен в день — сколько смен делят дневной объём.
/// Выключенный цех остаётся в истории планов, новых планов на него нет. Version — xmin.
/// </summary>
public class ProductionWorkshop : Entity
{
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public bool IsActive { get; set; } = true;
    public int WorkDays { get; set; } = 0b0111111;
    public int ShiftsPerDay { get; set; } = 2;

    /// <summary>Начало первой смены (пусто — 08:00) и часов в смене (пусто — 12 при 1–2 сменах, иначе 24 ÷ смен): время смены по умолчанию.</summary>
    public TimeOnly? FirstShiftStart { get; set; }

    public int? ShiftHours { get; set; }

    public uint Version { get; set; }
    public ICollection<ProductionWorkshopMember> Members { get; set; } = [];
}

/// <summary>Человек цеха: пользователь OneBase и роль в цехе (мастер смены).</summary>
public class ProductionWorkshopMember : Entity
{
    public Guid WorkshopId { get; set; }
    public ProductionWorkshop? Workshop { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string Role { get; set; } = ProductionWorkshopRoles.Master;
}

/// <summary>
/// Версия недельного плана: черновик (правится) → утверждён (действует; меняется только корректировкой) → заменён (утверждена следующая
/// версия) или отменён (с причиной). Ни одна версия не удаляется.
/// </summary>
public enum ProductionPlanStatus
{
    Draft,
    Approved,
    Superseded,
    Cancelled,
}

/// <summary>
/// Недельный план цеха PLN- (одна версия): неделя (понедельник), цех, номер версии — номер плана общий у всех версий. Корректировка
/// утверждённого плана — новая версия-черновик с причиной (RevisesId — какую версию исправляет); после её утверждения прежняя версия —
/// «заменена» и остаётся в истории вместе со своими дневными планами. Утверждает начальник производства; директор не обязателен. Сырьё
/// считается по версиям техкарт строк (утверждённая версия не меняется — расчёт воспроизводим). Version — xmin.
/// </summary>
public class ProductionWeekPlan : Entity
{
    public required string Number { get; set; }
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public DateOnly WeekStart { get; set; }
    public int VersionNo { get; set; } = 1;
    public ProductionPlanStatus Status { get; set; } = ProductionPlanStatus.Draft;
    public Guid? RevisesId { get; set; }
    public string? Reason { get; set; }
    public string? Comment { get; set; }
    public Guid CreatedById { get; set; }
    public User? CreatedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid? ApprovedById { get; set; }
    public User? ApprovedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public string? CancelReason { get; set; }
    public uint Version { get; set; }
    public ICollection<ProductionWeekPlanLine> Lines { get; set; } = [];
    public ICollection<ProductionDayPlan> Days { get; set; } = [];
}

/// <summary>
/// Строка недельного плана: продукт — техкарта (код; RecipeId — версия, действовавшая при вводе строки), название и единица выхода (снимок),
/// количество на неделю, ответственный, комментарий. Key — один и тот же у строки во всех версиях плана (по нему сравниваются версии).
/// </summary>
public class ProductionWeekPlanLine : Entity
{
    public Guid PlanId { get; set; }
    public ProductionWeekPlan? Plan { get; set; }
    public Guid Key { get; set; } = Guid.CreateVersion7();
    public int LineNo { get; set; }
    public required string RecipeCode { get; set; }
    public Guid RecipeId { get; set; }
    public ProductionRecipe? Recipe { get; set; }
    public required string ProductName { get; set; }
    public required string Unit { get; set; }
    public decimal Quantity { get; set; }
    public Guid? ResponsibleId { get; set; }
    public User? Responsible { get; set; }
    public string? Comment { get; set; }
}

/// <summary>
/// Дневной план (дневное задание) версии недельного плана: дата и количество. LineId — строка недельного плана; пусто — дополнительное
/// задание сверх недели (тогда продукт — свой: код, версия, название, единица). Key — один у дня во всех версиях: по нему задание на выпуск
/// переходит к новой версии плана. Распределение по сменам — строки смен.
/// </summary>
public class ProductionDayPlan : Entity
{
    public Guid PlanId { get; set; }
    public ProductionWeekPlan? Plan { get; set; }
    public Guid Key { get; set; } = Guid.CreateVersion7();
    public Guid? LineId { get; set; }
    public ProductionWeekPlanLine? Line { get; set; }
    public DateOnly Date { get; set; }
    public decimal Quantity { get; set; }
    public string? RecipeCode { get; set; }
    public Guid? RecipeId { get; set; }
    public ProductionRecipe? Recipe { get; set; }
    public string? ProductName { get; set; }
    public string? Unit { get; set; }
    public string? Comment { get; set; }
    public ICollection<ProductionDayPlanShift> Shifts { get; set; } = [];
}

/// <summary>Дневной объём смены: номер смены и количество (делит мастер смены или начальник производства).</summary>
public class ProductionDayPlanShift : Entity
{
    public Guid DayPlanId { get; set; }
    public ProductionDayPlan? DayPlan { get; set; }
    public int ShiftNo { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>Что предлагает мастер: объём дня, перенос между днями, дополнительное задание или изменение недельного плана (словами).</summary>
public enum ProductionPlanProposalKind
{
    DayQuantity,
    Move,
    Extra,
    WeekChange,
}

public enum ProductionPlanProposalStatus
{
    Pending,
    Accepted,
    Rejected,
    Withdrawn,
}

/// <summary>
/// Предложение мастера смены к утверждённому плану цеха на неделю: что изменить и почему. Начальник производства принимает (изменение
/// вносится в план с этой причиной) или отклоняет (с причиной). Привязано к цеху и неделе — переживает корректировки плана. Version — xmin.
/// </summary>
public class ProductionPlanProposal : Entity
{
    public Guid DepartmentId { get; set; }
    public DateOnly WeekStart { get; set; }
    public Guid PlanId { get; set; }
    public ProductionPlanProposalKind Kind { get; set; }
    public ProductionPlanProposalStatus Status { get; set; } = ProductionPlanProposalStatus.Pending;
    public Guid? LineKey { get; set; }
    public Guid? DayKey { get; set; }
    public DateOnly? Date { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? Quantity { get; set; }

    /// <summary>Объём дня на момент предложения (количество за день) — у решённого предложения «было → стало» не зависит от последующих правок.</summary>
    public decimal? PreviousQuantity { get; set; }

    public Guid? RecipeId { get; set; }
    public required string Text { get; set; }
    public Guid AuthorId { get; set; }
    public User? Author { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public Guid? DeciderId { get; set; }
    public User? Decider { get; set; }
    public string? DecisionComment { get; set; }
    public uint Version { get; set; }
}
