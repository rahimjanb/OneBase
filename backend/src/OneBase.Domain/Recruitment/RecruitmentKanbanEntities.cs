using OneBase.Domain.Common;

namespace OneBase.Domain.Recruitment;

/// <summary>
/// Внутренний комментарий сотрудников о кандидате (кандидату и AI не отправляется). Лента — у человека (CandidateId): комментарий с доски
/// подбора привязан и к заявке (ApplicationId), из «Открытых резюме» и карточки кандидата — только к кандидату. Правка сохраняет прежний текст
/// в Edits (JSON-массив {text, at, by}), удаление — мягкое (DeletedAt): история не теряется.
/// </summary>
public class ApplicationComment : Entity
{
    public Guid CandidateId { get; set; }

    /// <summary>Заявка (вакансия), если комментарий написан на доске подбора; null — комментарий к кандидату без заявки.</summary>
    public Guid? ApplicationId { get; set; }
    public Guid AuthorId { get; set; }
    public required string Text { get; set; }
    public string? Edits { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedById { get; set; }
}

public enum OfferStatus
{
    /// <summary>Отправлен, ждём ответа.</summary>
    Pending,
    Accepted,
    Declined,

    /// <summary>Кандидат хочет обсудить условия.</summary>
    Negotiation,

    /// <summary>Отозван компанией (заявка ушла в отказ или оффер заменён новым).</summary>
    Withdrawn,
}

/// <summary>
/// Оффер по заявке: должность, зарплата, срок ответа. Утверждает и отправляет человек с правом «Подбор: офферы» (AI финансовые условия не
/// утверждает). Новый оффер заменяет действующий (прежний — Withdrawn).
/// </summary>
public class CandidateOffer : Entity
{
    public Guid ApplicationId { get; set; }
    public required string Position { get; set; }
    public decimal? Salary { get; set; }
    public string Currency { get; set; } = "UZS";
    public string? Conditions { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    public OfferStatus Status { get; set; } = OfferStatus.Pending;
    public Guid ApprovedById { get; set; }

    /// <summary>Текст оффера ушёл кандидату сообщением в Telegram (иначе HR передал его сам).</summary>
    public bool MessageSent { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }
    public string? ResponseNote { get; set; }
    public Guid? RespondedById { get; set; }
}

public enum InternshipStatus
{
    Active,
    Passed,
    Failed,
}

/// <summary>
/// Ссылка на обучающие материалы стажёру — одна запись на заявку (повторно при обновлении карточки не уходит): куда, по какой ссылке, статус
/// (queued — в очереди Telegram, sent, failed, no_channel — нет Telegram-диалога, blocked — кандидат просил не писать), когда и кто отправил
/// повторно.
/// </summary>
public class CandidateTrainingDelivery : Entity
{
    public Guid ApplicationId { get; set; }
    public Guid CandidateId { get; set; }
    public required string Url { get; set; }
    public required string Status { get; set; }
    public string Channel { get; set; } = "telegram";
    public Guid? ConversationId { get; set; }
    public Guid? OutgoingMessageId { get; set; }
    public string? Error { get; set; }
    public int Attempts { get; set; } = 1;
    public DateTimeOffset? SentAt { get; set; }

    /// <summary>Кто отправил вручную («Отправить ещё раз»); null — автоматически.</summary>
    public Guid? ActorId { get; set; }
}

/// <summary>Статусы отправки обучающих материалов.</summary>
public static class TrainingDeliveryStatuses
{
    public const string Queued = "queued";
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string NoChannel = "no_channel";
    public const string Blocked = "blocked";
}

/// <summary>Стажировка по заявке после принятого оффера: сроки, руководитель, отдел, итог и оценка 1–5.</summary>
public class CandidateInternship : Entity
{
    public Guid ApplicationId { get; set; }
    public DateOnly StartOn { get; set; }
    public DateOnly? EndOn { get; set; }
    public Guid? SupervisorId { get; set; }
    public Guid? DepartmentId { get; set; }
    public InternshipStatus Status { get; set; } = InternshipStatus.Active;
    public int? Score { get; set; }
    public string? Result { get; set; }
    public string? SupervisorComment { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CompletedById { get; set; }
}
