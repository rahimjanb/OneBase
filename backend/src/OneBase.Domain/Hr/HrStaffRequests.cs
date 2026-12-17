using OneBase.Domain.Common;

namespace OneBase.Domain.Hr;

/// <summary>
/// Заявка на увольнение: подана руководителем → HR взял в работу → HR согласовал или отклонил с причиной; отозвана автором до решения.
/// Согласование — решение HR, а не увольнение: сотрудника увольняют в кадровой системе (Verifix), OneBase ни сотрудника, ни пользователя не меняет.
/// </summary>
public enum HrDismissalStatus
{
    Submitted,
    InReview,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>Причина увольнения (код): по собственному желанию, по соглашению сторон, не справляется, нарушение дисциплины, сокращение, другое.</summary>
public static class HrDismissalReasons
{
    public const string Own = "own";
    public const string Agreement = "agreement";
    public const string Performance = "performance";
    public const string Discipline = "discipline";
    public const string Reduction = "reduction";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [Own, Agreement, Performance, Discipline, Reduction, Other];
}

/// <summary>
/// Заявка на увольнение сотрудника отдела (№ — по порядку, выдаёт база). Кого — сотрудник Verifix (EmployeeId) или пользователь OneBase
/// (UserId); ФИО и должность — снимок на момент заявки. Причина — код и текст, комментарий руководителя, желаемая дата. Нужна замена —
/// вместе с заявкой подана заявка на замену (ReplacementRequestId, HiringRequest вида «замена»). Действующая заявка (подана или на
/// рассмотрении) на человека — одна (уникальный индекс). История — <see cref="HrStaffRequestEvent"/>. Version — xmin.
/// </summary>
public class HrDismissalRequest : Entity
{
    public int Number { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? UserId { get; set; }
    public required string EmployeeName { get; set; }
    public string? Position { get; set; }

    /// <summary><see cref="HrDismissalReasons"/>.</summary>
    public required string ReasonKind { get; set; }

    public required string Reason { get; set; }
    public string? ManagerComment { get; set; }
    public DateOnly? DesiredDate { get; set; }
    public bool NeedReplacement { get; set; }
    public Guid? ReplacementRequestId { get; set; }
    public HrDismissalStatus Status { get; set; } = HrDismissalStatus.Submitted;
    public Guid CreatedById { get; set; }
    public Guid? ReviewerId { get; set; }
    public DateTimeOffset? ReviewStartedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public uint Version { get; set; }
}

/// <summary>Вид кадровой заявки в истории: увольнение, заявка на сотрудника (новый или замена), вакансия отдела.</summary>
public static class HrStaffRequestTypes
{
    public const string Dismissal = "dismissal";
    public const string Hiring = "hiring";
    public const string Vacancy = "vacancy";

    public static readonly IReadOnlyList<string> All = [Dismissal, Hiring, Vacancy];
}

/// <summary>
/// История кадровых заявок отдела — видна руководителю в «Моём отделе» и HR: подана, взята в работу, согласована, отклонена, отозвана;
/// у вакансии — открыта, приостановлена, возобновлена, закрыта (кем: руководитель или HR). Пишется в той же записи, что и само изменение;
/// не правится и не удаляется.
/// </summary>
public class HrStaffRequestEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><see cref="HrStaffRequestTypes"/>.</summary>
    public required string Type { get; set; }

    public Guid RequestId { get; set; }
    public Guid DepartmentId { get; set; }

    /// <summary>created, review, approved, rejected, cancelled; у вакансии — status.</summary>
    public required string Action { get; set; }

    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? Comment { get; set; }
    public Guid? ActorId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
