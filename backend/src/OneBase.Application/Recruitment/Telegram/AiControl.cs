using OneBase.Domain.Telegram;

namespace OneBase.Application.Recruitment.Telegram;

/// <summary>
/// Кто ведёт диалог с кандидатом — для индикатора: <c>ai</c> «AI активен», <c>recruiter</c> «Рекрутер ведёт диалог» (сотрудник написал или
/// взял диалог — AI молчит до «Передать AI»), <c>paused</c> «AI на паузе» (AI сам передал вопрос, запрет связи, сбой отправки, старый режим).
/// Detail — почему, Since — с какого времени, By — кто переключил.
/// </summary>
public sealed record AiControlView(string State, string Title, string? Detail, DateTimeOffset? Since, string? By, bool ReturnsByItself);

/// <summary>Переключение режима в истории: когда, куда, почему и кто.</summary>
public sealed record AiModeChangeView(DateTimeOffset At, string From, string To, string Reason, string Title, string? By, string? Note);

public static class AiControls
{
    public const string Ai = "ai";
    public const string Recruiter = "recruiter";
    public const string Paused = "paused";

    public static AiControlView Of(TelegramConversationMode mode, string? reason, DateTimeOffset? since, string? by)
    {
        if (mode == TelegramConversationMode.Ai)
        {
            return new AiControlView(Ai, "AI активен", reason == TelegramConversationModeReasons.HrTimeout ? "вернулся сам: HR не ответил за час" : null, since, by, false);
        }

        if (TelegramConversationModeReasons.ByHuman(reason))
        {
            return new AiControlView(Recruiter, "Рекрутер ведёт диалог", Detail(reason), since, by, false);
        }

        return new AiControlView(Paused, "AI на паузе", Detail(reason), since, by, reason == TelegramConversationModeReasons.Handoff);
    }

    /// <summary>Почему такой режим — для подписи индикатора и истории.</summary>
    public static string? Detail(string? reason) => reason switch
    {
        TelegramConversationModeReasons.HrMessage => "рекрутер написал кандидату из OneBase",
        TelegramConversationModeReasons.PhoneMessage => "рекрутер написал кандидату с телефона",
        TelegramConversationModeReasons.Takeover => "рекрутер взял диалог",
        TelegramConversationModeReasons.Handoff => "AI передал вопрос рекрутеру; если никто не ответит за час — AI продолжит сам",
        TelegramConversationModeReasons.DoNotContact => "кандидат попросил больше не писать",
        TelegramConversationModeReasons.Failed => "сообщение не ушло — нужен человек",
        TelegramConversationModeReasons.HandBack => "передан AI",
        TelegramConversationModeReasons.HrTimeout => "HR не ответил за час — диалог вернулся к AI",
        _ => "AI остановлен вручную",
    };

    /// <summary>Строка истории переключений (и события ленты диалога).</summary>
    public static string Title(TelegramConversationMode to, string reason) => (to, reason) switch
    {
        (TelegramConversationMode.Ai, TelegramConversationModeReasons.HrTimeout) => "Диалог вернулся к AI — HR не ответил за час",
        (TelegramConversationMode.Ai, _) => "Диалог возвращён AI",
        (_, TelegramConversationModeReasons.HrMessage) => "Рекрутер написал — AI на паузе до «Передать AI»",
        (_, TelegramConversationModeReasons.PhoneMessage) => "Рекрутер написал с телефона — AI на паузе до «Передать AI»",
        (_, TelegramConversationModeReasons.Takeover) => "Рекрутер взял диалог — AI на паузе",
        (_, TelegramConversationModeReasons.Handoff) => "AI передал диалог рекрутеру",
        (_, TelegramConversationModeReasons.DoNotContact) => "Кандидат попросил не писать — AI остановлен",
        (_, TelegramConversationModeReasons.Failed) => "Сообщение не ушло — диалог у человека",
        _ => "AI остановлен",
    };

    public static AiModeChangeView View(TelegramConversationModeChange change, string? by) =>
        new(change.At, change.FromMode.ToString(), change.ToMode.ToString(), change.Reason, Title(change.ToMode, change.Reason), by, change.Note);
}
