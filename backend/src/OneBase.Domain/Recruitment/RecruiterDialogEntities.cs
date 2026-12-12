using OneBase.Domain.Common;

namespace OneBase.Domain.Recruitment;

/// <summary>
/// Факт о кандидате из первичного отбора (ответ в переписке, резюме, HH, правка HR): ключ из списка квалификации (city, work_history,
/// agent_outlets…), значение словами кандидата. ApplicationId = null — факт о человеке (город, прошлые места работы, когда готов выйти),
/// он общий для всех вакансий; с ApplicationId — факт по конкретной вакансии (опыт по этой специальности, готовность работать в её регионе,
/// ожидания по зарплате на эту должность): квалификация одной вакансии не переносится на другую.
/// </summary>
public class CandidateFact : Entity
{
    public Guid CandidateId { get; set; }
    public Guid? ApplicationId { get; set; }
    public required string Key { get; set; }
    public required string Value { get; set; }

    /// <summary>Откуда: candidate (ответ в переписке), resume (разбор резюме), hh, hr (правка сотрудника).</summary>
    public required string Source { get; set; }

    /// <summary>Сообщение Telegram, в ответ на которое записан факт (для истории).</summary>
    public int? MessageId { get; set; }
}

/// <summary>
/// Состояние текущего разговора AI-рекрутера в диалоге HR — отдельно от истории сообщений (она не удаляется) и от профиля кандидата:
/// когда начался нынешний разговор, какую вакансию обсуждаем сейчас, здоровались ли сегодня, спрашивали ли удобное время собеседования.
/// </summary>
public class RecruiterDialogState : Entity
{
    public Guid ConversationId { get; set; }
    public Guid CandidateId { get; set; }

    /// <summary>Вакансия, о которой сейчас разговор (кандидат спросил о ней или выбрал её); заявки по ней может ещё не быть.</summary>
    public Guid? FocusVacancyId { get; set; }

    /// <summary>Заявка по обсуждаемой вакансии — на неё идут квалификация и приглашение.</summary>
    public Guid? FocusApplicationId { get; set; }

    /// <summary>Начало нынешнего разговора (после перерыва — новый разговор, старая история остаётся).</summary>
    public DateTimeOffset SessionStartedAt { get; set; }

    /// <summary>Каким был перерыв перед этим разговором: continue, new_day, returning (несколько дней), first.</summary>
    public string SessionKind { get; set; } = "first";

    /// <summary>Сколько дней прошло с прошлого разговора (для «вернулся через 5 дней»).</summary>
    public int GapDays { get; set; }

    public DateTimeOffset? LastInboundAt { get; set; }

    /// <summary>День (по Ташкенту), когда AI в этом диалоге уже поздоровался.</summary>
    public DateOnly? GreetedOn { get; set; }

    /// <summary>AI пригласил и спросил кандидата, когда ему удобно (ждём день и время) — по какой заявке и когда.</summary>
    public Guid? AskedTimeApplicationId { get; set; }

    public DateTimeOffset? AskedTimeAt { get; set; }
}

public enum VoiceMessageStatus
{
    /// <summary>Получено, ждёт скачивания и распознавания.</summary>
    Pending,

    /// <summary>Расшифровано — текст в Transcript и в сообщении диалога.</summary>
    Done,

    /// <summary>В записи нет речи.</summary>
    Empty,

    /// <summary>Не удалось скачать или распознать (Error); кандидата попросили написать текстом.</summary>
    Failed,
}

/// <summary>
/// Голосовое сообщение кандидата в диалоге HR: запись (в хранилище, для прослушивания HR), расшифровка (её получает AI-рекрутер как обычный
/// ответ кандидата), статус и ошибка распознавания.
/// </summary>
public class CandidateVoiceMessage : Entity
{
    public Guid CandidateId { get; set; }
    public Guid ConversationId { get; set; }

    /// <summary>Строка переписки (telegram.ConversationMessages), в которую записывается расшифровка.</summary>
    public long? ConversationMessageId { get; set; }

    public Guid AccountId { get; set; }
    public long PeerId { get; set; }
    public int TelegramMessageId { get; set; }
    public int? DurationSeconds { get; set; }
    public string? MimeType { get; set; }
    public long SizeBytes { get; set; }

    /// <summary>Запись в хранилище (null — ещё не скачана или не удалось).</summary>
    public string? ObjectKey { get; set; }

    public VoiceMessageStatus Status { get; set; } = VoiceMessageStatus.Pending;
    public string? Transcript { get; set; }
    public string? Error { get; set; }

    /// <summary>Ответит ли AI-рекрутер после расшифровки (диалог вёл AI в момент получения).</summary>
    public bool AutoReply { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }
}
