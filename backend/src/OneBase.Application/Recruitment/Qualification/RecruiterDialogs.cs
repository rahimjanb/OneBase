using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment.Qualification;

/// <summary>
/// Какой это разговор для AI-рекрутера: first — первое сообщение в диалоге; continue — разговор идёт (тот же день); new_day — кандидат пишет
/// впервые за новый календарный день (по Ташкенту) — поздороваться и продолжить с учётом истории; returning — вернулся через несколько дней —
/// поздороваться, не продолжать старый вопрос, как будто перерыва не было, уточнить, актуально ли и о какой вакансии речь.
/// </summary>
public static class DialogSessionRules
{
    public const string First = "first";
    public const string Continue = "continue";
    public const string NewDay = "new_day";
    public const string Returning = "returning";

    /// <summary>Перерыв от стольких календарных дней — «вернулся через несколько дней».</summary>
    public const int ReturningDays = 3;

    public static readonly TimeSpan Tashkent = TimeSpan.FromHours(5);

    public static DateOnly LocalDay(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Tashkent).DateTime);

    /// <summary>Вид разговора по последней активности диалога до этого сообщения (входящей или исходящей) и дни перерыва.</summary>
    public static (string Kind, int GapDays) Kind(DateTimeOffset? previous, DateTimeOffset now)
    {
        if (previous is not { } p)
        {
            return (First, 0);
        }

        var gap = LocalDay(now).DayNumber - LocalDay(p).DayNumber;
        return gap switch
        {
            <= 0 => (Continue, 0),
            >= ReturningDays => (Returning, gap),
            _ => (NewDay, gap),
        };
    }

    private static readonly string[] Greetings =
    [
        "здравствуй", "добрый день", "доброе утро", "добрый вечер", "привет", "приветствую", "салам", "ассалому", "ассалом", "рад снова", "рада снова",
        "assalomu", "assalom", "salom", "xayrli kun", "xayrli tong", "xayrli kech", "хайрли кун", "хайрли тонг", "хайрли кеч", "салом",
    ];

    /// <summary>Сообщение начинается с приветствия.</summary>
    public static bool Greets(string? text)
    {
        var t = (text ?? string.Empty).TrimStart().ToLowerInvariant().Replace('ʻ', '\'').Replace('’', '\'');
        return Greetings.Any(g => t.StartsWith(g, StringComparison.Ordinal));
    }
}

/// <summary>Состояние хода: вид разговора, перерыв в днях, начало разговора, нужно ли поздороваться, обсуждаемая вакансия и заявка, ждём ли время.</summary>
public sealed record DialogTurnState(Guid StateId, string Kind, int GapDays, DateTimeOffset SessionStartedAt, bool NeedsGreeting, Guid? FocusVacancyId,
    Guid? FocusApplicationId, Guid? AskedTimeApplicationId, DateTimeOffset? PreviousActivityAt);

/// <summary>
/// Состояние разговора AI-рекрутера (<see cref="RecruiterDialogState"/>): ход начинается с определения, новый ли это разговор (история не
/// удаляется — меняется только отметка начала разговора), и какую вакансию обсуждаем; приветствие — не чаще раза в день.
/// </summary>
public sealed class RecruiterDialogStates(IAppDbContext db)
{
    /// <summary>
    /// Начало хода: последняя активность диалога до этого сообщения → вид разговора. Новый день или возвращение — новый разговор (отметка
    /// начала), иначе прежний. Состояния ещё нет — создаётся.
    /// </summary>
    public async Task<DialogTurnState> BeginAsync(Guid conversationId, Guid candidateId, DateTimeOffset messageAt, CancellationToken ct)
    {
        var previous = await db.TelegramConversationMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.SentAt < messageAt.AddSeconds(-1)).MaxAsync(m => (DateTimeOffset?)m.SentAt, ct);
        var (kind, gap) = DialogSessionRules.Kind(previous, messageAt);
        var state = await db.RecruiterDialogStates.FirstOrDefaultAsync(s => s.ConversationId == conversationId, ct);
        if (state is null)
        {
            state = new RecruiterDialogState { ConversationId = conversationId, CandidateId = candidateId, SessionStartedAt = messageAt, SessionKind = kind, GapDays = gap };
            db.RecruiterDialogStates.Add(state);
        }
        else if (kind is DialogSessionRules.NewDay or DialogSessionRules.Returning)
        {
            state.SessionStartedAt = messageAt;
            state.SessionKind = kind;
            state.GapDays = gap;
            if (kind == DialogSessionRules.Returning)
            {
                // Через несколько дней старое «когда Вам удобно?» уже не ждём — время спросим заново, если дойдёт до приглашения.
                state.AskedTimeApplicationId = null;
                state.AskedTimeAt = null;
            }
        }

        state.CandidateId = candidateId;
        state.LastInboundAt = messageAt;
        state.UpdatedAt = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Параллельный ход создал состояние — берём его.
            db.RecruiterDialogStates.Remove(state);
            state = await db.RecruiterDialogStates.FirstAsync(s => s.ConversationId == conversationId, ct);
        }

        // Кандидат написал два сообщения подряд в начале нового дня, а AI ещё не ответил: второе — тот же «новый день» (поздороваться один раз).
        var today = DialogSessionRules.LocalDay(messageAt);
        var effective = kind == DialogSessionRules.Continue && state.SessionKind is DialogSessionRules.NewDay or DialogSessionRules.Returning && state.GreetedOn != today
            && DialogSessionRules.LocalDay(state.SessionStartedAt) == today
            ? state.SessionKind
            : kind;
        var greet = effective is DialogSessionRules.NewDay or DialogSessionRules.Returning && state.GreetedOn != today;
        return new DialogTurnState(state.Id, effective, effective == kind ? gap : state.GapDays, state.SessionStartedAt, greet, state.FocusVacancyId,
            state.FocusApplicationId, state.AskedTimeApplicationId, previous);
    }

    /// <summary>Состояние без начала хода (черновик для HR, продолжение после разбора резюме).</summary>
    public Task<RecruiterDialogState?> GetAsync(Guid conversationId, CancellationToken ct) =>
        db.RecruiterDialogStates.AsNoTracking().FirstOrDefaultAsync(s => s.ConversationId == conversationId, ct);

    public Task FocusAsync(Guid conversationId, Guid? vacancyId, Guid? applicationId, CancellationToken ct) =>
        db.RecruiterDialogStates.Where(s => s.ConversationId == conversationId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.FocusVacancyId, vacancyId).SetProperty(s => s.FocusApplicationId, applicationId).SetProperty(s => s.UpdatedAt, DateTimeOffset.UtcNow), ct);

    public Task GreetedAsync(Guid conversationId, DateOnly day, CancellationToken ct) =>
        db.RecruiterDialogStates.Where(s => s.ConversationId == conversationId).ExecuteUpdateAsync(u => u.SetProperty(s => s.GreetedOn, day), ct);

    public Task AskedTimeAsync(Guid conversationId, Guid? applicationId, DateTimeOffset? at, CancellationToken ct) =>
        db.RecruiterDialogStates.Where(s => s.ConversationId == conversationId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.AskedTimeApplicationId, applicationId).SetProperty(s => s.AskedTimeAt, at), ct);
}

/// <summary>
/// Пожелание ко времени собеседования без модели — только однозначное: «завтра в 14:00», «в 14:00», «14:30», «послезавтра в 10», «в понедельник
/// в 11», «12.12 в 15:00», «ertaga soat 14:00». Время без явного «чч:мм» понимается только рядом со словом-днём или «в/к/soat»; «в 2 компаниях»
/// временем не считается. Часы 1–7 без «утра» — дневные (13–19).
/// </summary>
public static partial class SlotWishParser
{
    private static readonly (string Word, int Offset)[] RelativeDays =
    [
        ("послезавтра", 2), ("индинга", 2), ("indinga", 2), ("завтра", 1), ("ertaga", 1), ("эртага", 1), ("сегодня", 0), ("bugun", 0), ("бугун", 0),
    ];

    private static readonly (string Stem, DayOfWeek Day)[] WeekDays =
    [
        ("понедельник", DayOfWeek.Monday), ("вторник", DayOfWeek.Tuesday), ("сред", DayOfWeek.Wednesday), ("четверг", DayOfWeek.Thursday),
        ("пятниц", DayOfWeek.Friday), ("суббот", DayOfWeek.Saturday), ("воскресен", DayOfWeek.Sunday),
        ("dushanba", DayOfWeek.Monday), ("seshanba", DayOfWeek.Tuesday), ("chorshanba", DayOfWeek.Wednesday), ("payshanba", DayOfWeek.Thursday),
        ("juma", DayOfWeek.Friday), ("shanba", DayOfWeek.Saturday), ("yakshanba", DayOfWeek.Sunday),
        ("душанба", DayOfWeek.Monday), ("сешанба", DayOfWeek.Tuesday), ("чоршанба", DayOfWeek.Wednesday), ("пайшанба", DayOfWeek.Thursday),
        ("жума", DayOfWeek.Friday), ("шанба", DayOfWeek.Saturday), ("якшанба", DayOfWeek.Sunday),
    ];

    public static SlotWish? Parse(string? text, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 160)
        {
            return null;
        }

        var t = text.ToLowerInvariant().Replace('ʻ', '\'').Replace('’', '\'');
        DateOnly? day = null;
        foreach (var (word, offset) in RelativeDays)
        {
            if (t.Contains(word, StringComparison.Ordinal))
            {
                day = today.AddDays(offset);
                break;
            }
        }

        if (day is null)
        {
            foreach (var (stem, weekday) in WeekDays)
            {
                // «шанба» внутри «душанба», «чоршанба» — отдельные слова.
                if (Regex.IsMatch(t, $@"(?<!\p{{L}}){Regex.Escape(stem)}", RegexOptions.CultureInvariant))
                {
                    var add = ((int)weekday - (int)today.DayOfWeek + 7) % 7;
                    day = today.AddDays(add == 0 ? 7 : add);
                    break;
                }
            }
        }

        var date = DatePattern().Match(t);
        var dateUsed = false;
        if (day is null && date.Success && int.TryParse(date.Groups["d"].Value, out var dd) && int.TryParse(date.Groups["m"].Value, out var mm) && mm is >= 1 and <= 12
            && dd >= 1 && dd <= DateTime.DaysInMonth(today.Year, mm))
        {
            var candidate = new DateOnly(today.Year, mm, dd);
            day = candidate < today ? candidate.AddYears(1) : candidate;
            dateUsed = true;
        }

        TimeOnly? time = null;
        var exact = TimePattern().Match(dateUsed ? t.Remove(date.Index, date.Length).Insert(date.Index, " ") : t);
        if (exact.Success && int.TryParse(exact.Groups["h"].Value, out var h) && int.TryParse(exact.Groups["mi"].Value, out var mi) && h is >= 0 and <= 23 && mi is >= 0 and <= 59)
        {
            time = new TimeOnly(h, mi);
        }
        else if (HourPattern().Match(t) is { Success: true } hour && int.TryParse(hour.Groups["h"].Value, out var hh) && hh is >= 1 and <= 23
                 && (day is not null || hour.Groups["word"].Success))
        {
            if (hh <= 7 && !t.Contains("утр", StringComparison.Ordinal) && !t.Contains("ertalab", StringComparison.Ordinal) && !t.Contains("эрталаб", StringComparison.Ordinal))
            {
                hh += 12;
            }

            time = new TimeOnly(hh, 0);
        }

        if (time is null && day is null)
        {
            return null;
        }

        return new SlotWish(day, null, time);
    }

    [GeneratedRegex(@"(?<![\d:.])(?<h>[01]?\d|2[0-3])[:.](?<mi>[0-5]\d)(?![\d.:])", RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"(?:(?<word>(?<!\p{L})(?:в|к|на|soat|соат|с)\s+)(?<h>\d{1,2})(?!\d)(?!\s*(?:лет|год|компан|мес|дн|точ|агент|%))|(?<h>\d{1,2})\s*(?<word>час|ч\b|da\b|да\b|ga\b|га\b))",
        RegexOptions.CultureInvariant)]
    private static partial Regex HourPattern();

    [GeneratedRegex(@"(?<![\d.])(?<d>\d{1,2})\.(?<m>\d{1,2})(?:\.\d{2,4})?(?![\d:])", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();
}
