using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment.Kanban;

/// <summary>Колонка доски: ключ, название, этапы заявки в ней.</summary>
public sealed record KanbanColumn(string Key, string Title, IReadOnlyList<ApplicationStage> Stages);

/// <summary>Причина отказа: код (CandidateApplication.CloseReason) и подпись.</summary>
public sealed record RejectReasonOption(string Code, string Label);

/// <summary>Раздел колонки «Кандидаты»: ключ, название (источник привлечения или «Ожидание ответа»).</summary>
public sealed record KanbanSection(string Key, string Title);

/// <summary>
/// Правила доски подбора без базы: шесть колонок (Кандидаты → Собеседование 1 → Собеседование 2 → Стажер → Принят; Отказ), разделы
/// «Кандидатов» по источнику (Telegram, HeadHunter, другие) и «Ожидание ответа», допустимые ручные переходы, что требует формы (причина отказа,
/// собеседование, стажировка, итог стажировки), причины отказа и быстрые представления. «Ожидают решения» и «Оффер» — не колонки, а отметки
/// на карточке: решение — в колонке своего собеседования, оффер — в «Стажере».
/// </summary>
public static class KanbanRules
{
    public const string Candidates = "candidates";
    public const string Interview = "interview1";
    public const string Interview2 = "interview2";
    public const string Internship = "internship";
    public const string Hired = "hired";
    public const string Rejected = "rejected";

    /// <summary>Разделы «Кандидатов»: all — все; telegram, hh, other — по источнику; waiting — «Ожидание ответа» (последнее сообщение наше).</summary>
    public const string SectionAll = "all";
    public const string SectionTelegram = "telegram";
    public const string SectionHh = "hh";
    public const string SectionOther = "other";
    public const string SectionWaiting = "waiting";

    public static readonly IReadOnlyList<KanbanSection> Sections =
    [
        new(SectionAll, "Все"),
        new(SectionTelegram, "Telegram"),
        new(SectionHh, "HeadHunter"),
        new(SectionOther, "Другие"),
        new(SectionWaiting, "Ожидание ответа"),
    ];

    /// <summary>
    /// Колонки в порядке воронки. «Собеседование 1» — ещё и заявки «ждут решения» после первого собеседования, «Собеседование 2» — после второго
    /// (этап Decision хранится один, колонку решает история: было ли второе собеседование).
    /// </summary>
    public static readonly IReadOnlyList<KanbanColumn> Columns =
    [
        new(Candidates, "Кандидаты", [ApplicationStage.New, ApplicationStage.Screening]),
        new(Interview, "Собеседование 1", [ApplicationStage.Interview, ApplicationStage.Decision]),
        new(Interview2, "Собеседование 2", [ApplicationStage.Interview2]),
        new(Internship, "Стажер", [ApplicationStage.Offer, ApplicationStage.Internship]),
        new(Hired, "Принят", [ApplicationStage.Hired]),
        new(Rejected, "Отказ", [ApplicationStage.Rejected, ApplicationStage.Withdrawn]),
    ];

    /// <summary>Колонки активной воронки (без «Принят» и «Отказ»).</summary>
    public static readonly IReadOnlyList<string> Active = [Candidates, Interview, Interview2, Internship];

    public static KanbanColumn? Column(string? key) => Columns.FirstOrDefault(c => c.Key == key);

    /// <summary>Колонка этапа; «ждёт решения» после второго собеседования — «Собеседование 2».</summary>
    public static string ColumnOf(ApplicationStage stage, bool secondRound = false) =>
        stage == ApplicationStage.Decision && secondRound ? Interview2 : Columns.First(c => c.Stages.Contains(stage)).Key;

    /// <summary>Раздел «Кандидатов» по источнику заявки.</summary>
    public static string SectionOf(string source) => source switch
    {
        "telegram" => SectionTelegram,
        "hh" => SectionHh,
        _ => SectionOther,
    };

    /// <summary>
    /// Куда HR может перенести заявку вручную: открытую — в любую другую колонку (назад — с комментарием в истории), в «Отказ» — с причиной;
    /// закрытую («Принят», «Отказ») — только вернуть в работу («Кандидаты»).
    /// </summary>
    public static IReadOnlyList<ApplicationStage> Targets(ApplicationStage from) => from switch
    {
        ApplicationStage.New => [ApplicationStage.Screening, ApplicationStage.Interview, ApplicationStage.Interview2, ApplicationStage.Internship, ApplicationStage.Rejected],
        ApplicationStage.Screening => [ApplicationStage.Interview, ApplicationStage.Interview2, ApplicationStage.Internship, ApplicationStage.Rejected],
        ApplicationStage.Interview or ApplicationStage.Decision =>
            [ApplicationStage.Screening, ApplicationStage.Interview, ApplicationStage.Interview2, ApplicationStage.Internship, ApplicationStage.Hired, ApplicationStage.Rejected],
        ApplicationStage.Interview2 => [ApplicationStage.Screening, ApplicationStage.Interview, ApplicationStage.Internship, ApplicationStage.Hired, ApplicationStage.Rejected],
        ApplicationStage.Offer => [ApplicationStage.Interview2, ApplicationStage.Internship, ApplicationStage.Hired, ApplicationStage.Rejected],
        ApplicationStage.Internship => [ApplicationStage.Hired, ApplicationStage.Rejected],
        _ => [ApplicationStage.Screening], // Hired, Rejected, Withdrawn — повторно открыть
    };

    /// <summary>Этап колонки, куда переносят карточку («Кандидаты» — отбор, «Стажер» — стажировка, «Отказ» — Rejected).</summary>
    public static ApplicationStage? StageOf(string column) => column switch
    {
        Candidates => ApplicationStage.Screening,
        Interview => ApplicationStage.Interview,
        Interview2 => ApplicationStage.Interview2,
        Internship => ApplicationStage.Internship,
        Hired => ApplicationStage.Hired,
        Rejected => ApplicationStage.Rejected,
        _ => null,
    };

    /// <summary>
    /// Что нужно для переноса: reason — причина отказа; interview — назначить собеседование (если живого нет); internship — стажировка (форма);
    /// internship_result — итог стажировки (оценка, пройдена ли); offer_accepted — оффер не принят. null — переносится сразу.
    /// </summary>
    public static string? Requirement(ApplicationStage from, ApplicationStage to, bool hasInterview, bool offerAccepted) => to switch
    {
        ApplicationStage.Rejected => "reason",
        ApplicationStage.Interview when !hasInterview && from is ApplicationStage.New or ApplicationStage.Screening => "interview",
        ApplicationStage.Interview2 when !hasInterview => "interview",
        ApplicationStage.Internship => "internship",
        ApplicationStage.Hired when from == ApplicationStage.Offer && !offerAccepted => "offer_accepted",
        ApplicationStage.Hired when from == ApplicationStage.Internship => "internship_result",
        _ => null,
    };

    public const string Other = "OTHER";

    /// <summary>Причина закрытия: HR отказал по отклику на hh.uz (синхронизация HH перенесла заявку в «Отказ»). В список выбора HR не входит.</summary>
    public const string HhDiscard = "HH_DISCARD";

    public const string HhDiscardLabel = "Отказ на hh.uz";

    /// <summary>Причины отказа (CloseReason). Решение AI сохраняется с объяснением в истории; кандидату причина не показывается.</summary>
    public static readonly IReadOnlyList<RejectReasonOption> RejectReasons =
    [
        new("REQUIREMENTS_MISMATCH", "Не соответствует требованиям вакансии"),
        new("LOW_EXPERIENCE", "Недостаточный опыт"),
        new("LOW_SKILLS", "Недостаточные профессиональные навыки"),
        new("INTERVIEW_FAILED", "Не подходит по результатам собеседования"),
        new("SALARY_MISMATCH", "Не устроили зарплатные ожидания"),
        new("CANDIDATE_WITHDREW", "Кандидат самостоятельно отказался"),
        new("OFFER_DECLINED", "Кандидат отклонил оффер"),
        new("NO_RESPONSE", "Кандидат не вышел на связь"),
        new("INTERNSHIP_FAILED", "Не прошёл стажировку"),
        new(Other, "Другая причина"),
    ];

    /// <summary>Подпись причины закрытия: отказ доски или намерение кандидата (CandidateIntents).</summary>
    public static string? ReasonLabel(string? code) =>
        code is null ? null : code == HhDiscard ? HhDiscardLabel : RejectReasons.FirstOrDefault(r => r.Code == code)?.Label ?? CandidateIntents.Label(code);

    /// <summary>Кандидат отказался сам (этап «Отозвал»), а не компания.</summary>
    public static bool ByCandidate(string? code) => code is "CANDIDATE_WITHDREW" or "OFFER_DECLINED";

    public static readonly string[] QuickViews = ["all", "mine", "new", "ai", "attention", "waiting", "today", "hired", "rejected"];

    /// <summary>Подпись этапа для истории и отказа («с этапа …»).</summary>
    public static string StageTitle(ApplicationStage stage) => stage switch
    {
        ApplicationStage.New => "Кандидаты · новый",
        ApplicationStage.Screening => "Кандидаты · отбор",
        ApplicationStage.Interview => "Собеседование 1",
        ApplicationStage.Interview2 => "Собеседование 2",
        ApplicationStage.Decision => "Ждёт решения",
        ApplicationStage.Offer => "Стажер · оффер",
        ApplicationStage.Internship => "Стажер",
        ApplicationStage.Hired => "Принят",
        ApplicationStage.Rejected => "Отказ",
        ApplicationStage.Withdrawn => "Отказ кандидата",
        _ => stage.ToString(),
    };

    /// <summary>Длина колонки за один запрос (дальше — «Показать ещё»).</summary>
    public const int PageSize = 30;

    public const int MaxPageSize = 100;
}
