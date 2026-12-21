using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Outbox;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;

namespace OneBase.Application.Recruitment.Telegram;

/// <summary>
/// Ход AI-рекрутера: новые сообщения кандидата в диалоге HR (агент — OneBase.AI). Text — текст серии по порядку (кандидат написал мысль
/// несколькими сообщениями подряд — Messages больше 1, MessageId и At — последнего). FileOutcome — что с вложением: Accepted (принято,
/// обрабатывается), Unsupported, TooBig, Limit, VoiceFailed и VoiceEmpty (голосовое не расшифровано); null — вложения нет или оно не документ.
/// Voice — в тексте хода есть расшифровка голосового сообщения (полноценный ответ кандидата).
/// </summary>
public sealed record RecruiterTurn(Guid AccountId, long PeerId, Guid ConversationId, Guid CandidateId, int MessageId, string Text, DateTimeOffset At,
    string? FileName = null, Guid? ResumeId = null, string? FileOutcome = null, bool Voice = false, int Messages = 1);

/// <summary>AI-рекрутер: отвечает кандидату через очередь исходящих или передаёт диалог человеку. Без регистрации — HR отвечает сам.</summary>
public interface IRecruiterAgent
{
    Task ReplyAsync(RecruiterTurn turn, CancellationToken ct);

    /// <summary>Резюме кандидата разобрано — продолжить разговор с учётом резюме (в диалоге, который ведёт AI).</summary>
    Task DocumentReadyAsync(Guid resumeId, CancellationToken ct);

    /// <summary>«Черновик AI» для HR: текст следующего сообщения кандидату — не отправляется.</summary>
    Task<string> DraftAsync(Guid conversationId, CancellationToken ct);

    /// <summary>
    /// Диалог вернулся к AI (HR не ответил за час): ответить на сообщения, которые кандидат написал, пока ждал HR, — с учётом всей переписки.
    /// Последнее сообщение диалога не от кандидата или диалог снова у человека — ничего.
    /// </summary>
    Task ResumeAsync(Guid conversationId, CancellationToken ct);
}

/// <summary>Правила Telegram для подбора: код вакансии, слова поиска работы, ссылка на сообщение.</summary>
public static partial class RecruitmentTelegramRules
{
    /// <summary>Фразы поиска работы и резюме (ru, uz латиница и кириллица) — пост в группе-источнике становится лидом для HR.</summary>
    public static readonly string[] LeadPhrases =
    [
        "ищу работу", "в поиске работы", "ищу вакансию", "рассмотрю предложения", "резюме", "ищу подработку",
        "ish qidiryapman", "ish izlayapman", "ish kerak", "ishga kiraman", "rezyume", "ish qidiraman",
        "иш қидиряпман", "иш излаяпман", "иш керак", "резюме",
    ];

    /// <summary>Коды вакансий в тексте: #V12, V12 (и кириллическая «В»).</summary>
    public static IReadOnlyList<int> VacancyCodes(string? text) =>
        string.IsNullOrEmpty(text) ? [] : CodePattern().Matches(text).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToList();

    public static IReadOnlyList<string> LeadMatches(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var lower = text.ToLowerInvariant();
        return LeadPhrases.Where(p => lower.Contains(p, StringComparison.Ordinal)).Distinct().ToList();
    }

    /// <summary>Ссылка на сообщение: публичный чат — t.me/имя/номер, супергруппа или канал без имени — t.me/c/ID/номер; обычная группа — нет.</summary>
    public static string? MessageLink(TelegramChat chat, int messageId) =>
        !string.IsNullOrEmpty(chat.Username) ? $"https://t.me/{chat.Username}/{messageId}"
        : chat.IsChannelPeer ? $"https://t.me/c/{chat.PeerId}/{messageId}"
        : null;

    public static string Excerpt(string text, int max = 500)
    {
        var t = text.Trim();
        return t.Length <= max ? t : t[..max] + "…";
    }

    [GeneratedRegex(@"(?<![\p{L}\d])#?[VvВв]-?(\d{1,6})(?![\p{L}\d])")]
    private static partial Regex CodePattern();
}

/// <summary>
/// Признак HR в первом сообщении нового диалога (для номера, который работает и на продажи): код открытой вакансии (#V12) в личном
/// сообщении или ответ на публикацию вакансии.
/// </summary>
public sealed class RecruitmentRouteClaim(IAppDbContext db) : ITelegramRouteClaim
{
    public string Department => TelegramDepartments.Hr;

    public async ValueTask<bool> ClaimsAsync(TelegramIncoming message, CancellationToken ct)
    {
        if (message.ReplyToMessageId is { } reply
            && await db.VacancyPublications.AnyAsync(p => p.AccountId == message.AccountId && p.PeerId == message.Chat.PeerId && p.MessageId == reply, ct))
        {
            return true;
        }

        var codes = RecruitmentTelegramRules.VacancyCodes(message.Text);
        return message.Chat.Type == TelegramChatType.Private && codes.Count > 0
               && await db.Vacancies.AnyAsync(v => codes.Contains(v.Number) && (v.Status == VacancyStatus.Open || v.Status == VacancyStatus.Paused), ct);
    }
}

/// <summary>
/// Обработчик подразделения HR: личный чат — диалог с кандидатом (кандидат заводится или находится по подтверждённому Telegram ID, сообщение
/// и вложение-резюме сохраняются сразу, код вакансии — отклик на неё), затем сообщение — в ход AI-рекрутера (<see cref="RecruiterTurnQueue"/>:
/// пауза до конца серии сообщений), если в диалоге отвечает AI. Группа и
/// канал — только лиды: пост «ищу работу» в группе-источнике или ответ на публикацию вакансии; там AI не отвечает никогда (незнакомым
/// OneBase сам не пишет). Боты и служебный чат Telegram — пропускаются целиком.
/// </summary>
public sealed class RecruitmentTelegramHandler(
    IAppDbContext db,
    RecruitmentService recruitment,
    Documents.ResumeDocumentProcessor documents,
    IEnumerable<IRecruiterAgent> agents,
    ContactBlocks blocks,
    RecruitmentExceptions exceptions,
    LanguageDetectionService languages,
    TimeProvider clock,
    ILogger<RecruitmentTelegramHandler> logger,
    Jobs.RecruitmentJobQueue jobs,
    RecruiterTurnQueue turns) : ITelegramDepartmentHandler
{
    public string Department => TelegramDepartments.Hr;

    public async Task HandleAsync(TelegramIncoming m, TelegramRoute route, CancellationToken ct)
    {
        // Рекрутер говорит только с людьми: боты и служебный чат Telegram (коды входа) — ни кандидата, ни диалога, ни ответа.
        if (m.FromBot || m.FromUserId is null && !m.Outgoing || TelegramRules.IsServiceChat(m.Chat))
        {
            return;
        }

        if (m.Chat.Type != TelegramChatType.Private)
        {
            if (!m.Outgoing)
            {
                await GroupAsync(m, ct);
            }

            return;
        }

        if (route.ConversationId is not { } conversationId)
        {
            return; // свои исходящие в ещё не открытом диалоге — нечего сохранять
        }

        // Точка на карте (кандидат прислал геопозицию; наша локация офиса вернулась эхом) — строкой «📍 … · на карте», как пишет очередь исходящих.
        if (string.IsNullOrEmpty(m.Text) && m.Location is { } location)
        {
            m = m with { Text = MapPoints.Describe(location), Styles = null };
        }

        await EnsureChatAsync(m, ct);
        if (m.Outgoing)
        {
            var (author, userId) = await OutgoingAuthorAsync(conversationId, m, ct);
            var saved = await SaveMessageAsync(conversationId, m, TelegramMessageDirection.Out, author, (m.File ?? m.Photo)?.FileName, null, ct, userId);
            if (author == "phone" && saved is not null)
            {
                await PhoneReplyAsync(conversationId, ct);
            }

            return;
        }

        if (!await RegisterAsync(m, ct))
        {
            return; // повторная доставка
        }

        var candidateId = await CandidateAsync(conversationId, m, ct);
        if (!m.Forwarded)
        {
            await recruitment.NoteLanguageAsync(candidateId, m.Text, ct); // язык и графика переписки — до ответа; пересланный чужой текст — не язык кандидата
        }
        foreach (var number in RecruitmentTelegramRules.VacancyCodes(m.Text))
        {
            var vacancyId = await db.Vacancies.AsNoTracking().Where(v => v.Number == number).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);
            if (vacancyId is { } vid)
            {
                await recruitment.AttachVacancyAsync(candidateId, vid, "telegram", null, ct);
            }
        }

        // Фото профиля — для аватара в HR (не чаще раза в сутки).
        await CandidateAvatarJob.EnqueueIfStaleAsync(db, jobs, candidateId, clock.GetUtcNow(), ct);

        // Голосовое: не резюме — расшифровка в фоне; ответит AI-рекрутер по расшифровке (задание hr.telegram.voice).
        if (m.File is { Voice: true } voiceFile)
        {
            var messageId = await SaveMessageAsync(conversationId, m, TelegramMessageDirection.In, "candidate", voiceFile.FileName, null, ct);
            await recruitment.TouchCandidateAsync(candidateId, ct);
            await db.TelegramIncomingMessages.Where(x => x.AccountId == m.AccountId && x.PeerId == m.Chat.PeerId && x.MessageId == m.MessageId)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, "processed").SetProperty(x => x.Reason, "hr"), ct);
            var blocked = await ContactControlAsync(conversationId, candidateId, m, route.AutoReply, ct);
            var voice = new CandidateVoiceMessage
            {
                CandidateId = candidateId,
                ConversationId = conversationId,
                ConversationMessageId = messageId,
                AccountId = m.AccountId,
                PeerId = m.Chat.PeerId,
                TelegramMessageId = m.MessageId,
                DurationSeconds = voiceFile.DurationSeconds,
                MimeType = voiceFile.MimeType ?? "audio/ogg",
                SizeBytes = voiceFile.Size,
                AutoReply = route.AutoReply && !blocked,
            };
            db.CandidateVoiceMessages.Add(voice);
            try
            {
                await db.SaveChangesAsync(ct);
                await jobs.EnqueueAsync(Jobs.RecruitmentQueues.Voice, $"voice:{voice.Id:N}", voice.Id, ct: ct);
            }
            catch (DbUpdateException)
            {
                db.CandidateVoiceMessages.Remove(voice); // повторная доставка того же голосового
            }

            return;
        }

        // Вложение — только запись «получен» и задание скачать: ответ кандидату не ждёт ни скачивания, ни распознавания.
        Guid? resumeId = null;
        string? fileOutcome = null;
        var attachment = m.File ?? m.Photo; // документ или фото (фото резюме читает AI)
        if (attachment is { } file)
        {
            try
            {
                var received = await documents.ReceiveTelegramAsync(candidateId, new Documents.TelegramDocument(m.AccountId, m.Chat.PeerId, m.MessageId, file.FileName,
                    file.MimeType, file.Size), ct);
                resumeId = received.ResumeId;
                fileOutcome = received.Outcome == Documents.ReceiveOutcome.Ignored ? null : received.Outcome.ToString();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Подбор: вложение из Telegram {Message} не записано", m.MessageId);
            }
        }

        var savedId = await SaveMessageAsync(conversationId, m, TelegramMessageDirection.In, "candidate", attachment?.FileName, resumeId, ct);
        await recruitment.TouchCandidateAsync(candidateId, ct);
        await db.TelegramIncomingMessages.Where(x => x.AccountId == m.AccountId && x.PeerId == m.Chat.PeerId && x.MessageId == m.MessageId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, "processed").SetProperty(x => x.Reason, "hr"), ct);

        // Запрет связи — до любого ответа и при любом режиме диалога (ведёт AI или HR): «не пишите мне» — больше ни одного сообщения.
        if (await ContactControlAsync(conversationId, candidateId, m, route.AutoReply, ct))
        {
            return;
        }

        // Ответ AI — не сразу: сообщение дописывается в ход диалога, ход ждёт конца серии (кандидат часто пишет мысль несколькими
        // сообщениями) и отвечает один раз на всё (RecruiterTurnJob).
        if (route.AutoReply && agents.Any() && savedId is { } id)
        {
            await turns.AddAsync(conversationId, new RecruiterTurnItem(id, fileOutcome), m.Text, attachment is not null, ct);
        }
    }

    /// <summary>
    /// Входящее и запрет связи. Запрет уже стоит — сообщение сохранено, никто не отвечает, HR получает исключение (снять запрет — только по явной
    /// просьбе кандидата). Кандидат прямо просит больше не писать — запрет сразу, без уточняющих вопросов и без ответа. Иначе пауза («напишите
    /// позже») снимается — он сам вернулся к разговору. Диалог ведёт HR — распознанный отказ только в журнал (решает HR). true — отвечать нельзя.
    /// </summary>
    private async Task<bool> ContactControlAsync(Guid conversationId, Guid candidateId, TelegramIncoming m, bool aiLeads, CancellationToken ct)
    {
        var state = await db.Candidates.AsNoTracking().Where(c => c.Id == candidateId).Select(c => new { c.DoNotContact, c.ContactPausedUntil }).FirstOrDefaultAsync(ct);
        if (state is null)
        {
            return true;
        }

        if (state.DoNotContact)
        {
            await exceptions.RaiseAsync("review",
                "Кандидат с запретом связи написал снова. Автоматически ему не отвечаем. Если он сам просит возобновить общение — снимите запрет в карточке " +
                "(с основанием) и ответьте.", candidateId, null, conversationId, $"dnc-wrote:{conversationId:N}:{clock.GetUtcNow():yyyyMMdd}", ct);
            return true;
        }

        var detection = CandidateIntents.Detect(m.Text, await recruitment.IntentContextAsync(conversationId, candidateId, ct));
        var language = languages.Detect(m.Text).Code;
        if (detection.Intent == CandidateIntent.DoNotContact && detection.Explicit)
        {
            await blocks.BlockAsync(candidateId, "candidate", $"Кандидат написал: «{RecruitmentTelegramRules.Excerpt(m.Text, 300)}»",
                new IntentSource(m.Text, language, detection.Confidence, "rules", conversationId, m.MessageId), null, ct);
            return true;
        }

        if (state.ContactPausedUntil is not null)
        {
            await blocks.EndPauseOnMessageAsync(candidateId, ct);
        }

        if (!aiLeads && detection.Intent != CandidateIntent.None && detection.Confidence >= CandidateIntents.ClarifyThreshold)
        {
            IntentJournal.Add(db, candidateId, CandidateIntents.Code(detection.Intent), "rules", "noted", "skipped", clock.GetUtcNow(), m.Text, language,
                detection.Confidence, conversationId: conversationId, messageId: m.MessageId,
                reason: "Диалог ведёт HR — статусы не меняются, решение за сотрудником." + (detection.NeedsContext ? " Ответ неоднозначный." : string.Empty));
            await db.SaveChangesAsync(ct);
        }

        return false;
    }

    /// <summary>Повторная доставка — по уникальному ключу аккаунт × чат × сообщение (та же таблица, что у агента продаж).</summary>
    private async Task<bool> RegisterAsync(TelegramIncoming m, CancellationToken ct)
    {
        if (await db.TelegramIncomingMessages.AnyAsync(x => x.AccountId == m.AccountId && x.PeerId == m.Chat.PeerId && x.MessageId == m.MessageId, ct))
        {
            return false;
        }

        var row = new TelegramIncomingMessage { AccountId = m.AccountId, PeerId = m.Chat.PeerId, MessageId = m.MessageId, FromUserId = m.FromUserId, SentAt = m.Date };
        db.TelegramIncomingMessages.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            db.TelegramIncomingMessages.Remove(row);
            return false;
        }
    }

    /// <summary>Чат — в список чатов аккаунта (access_hash нужен для ответа; синхронизация чатов раз в час могла его ещё не взять).</summary>
    private async Task EnsureChatAsync(TelegramIncoming m, CancellationToken ct)
    {
        if (await db.TelegramChats.AnyAsync(c => c.AccountId == m.AccountId && c.PeerId == m.Chat.PeerId, ct))
        {
            return;
        }

        var chat = new TelegramChat
        {
            AccountId = m.AccountId,
            PeerId = m.Chat.PeerId,
            Type = m.Chat.Type,
            IsChannelPeer = m.Chat.IsChannelPeer,
            AccessHash = m.Chat.AccessHash,
            Title = string.IsNullOrWhiteSpace(m.ChatTitle) ? m.Chat.PeerId.ToString(System.Globalization.CultureInfo.InvariantCulture) : m.ChatTitle,
            Username = m.FromUsername,
            SyncedAt = clock.GetUtcNow(),
        };
        db.TelegramChats.Add(chat);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.TelegramChats.Remove(chat);
        }
    }

    /// <summary>Кандидат диалога: уже связан — он; иначе приём из Telegram (Telegram ID и username — подтверждены самим сообщением).</summary>
    private async Task<Guid> CandidateAsync(Guid conversationId, TelegramIncoming m, CancellationToken ct)
    {
        var linked = await db.TelegramConversations.AsNoTracking().Where(c => c.Id == conversationId && c.RelatedType == RecruitmentService.CandidateRelation)
            .Select(c => c.RelatedId).FirstOrDefaultAsync(ct);
        if (linked is { } id && await db.Candidates.AnyAsync(c => c.Id == id, ct))
        {
            return id;
        }

        var from = m.FromUserId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var contacts = new List<IntakeContact> { new(Domain.Recruitment.CandidateContactKind.Telegram, from, true) };
        if (RecruitmentRules.Normalize(Domain.Recruitment.CandidateContactKind.TelegramUsername, m.FromUsername) is not null)
        {
            contacts.Add(new IntakeContact(Domain.Recruitment.CandidateContactKind.TelegramUsername, m.FromUsername!, true));
        }

        var name = !string.IsNullOrWhiteSpace(m.FromName) ? m.FromName! : !string.IsNullOrWhiteSpace(m.FromUsername) ? "@" + m.FromUsername : $"Telegram {from}";
        var result = await recruitment.IntakeAsync(new CandidateIntake(name, null, null, null, contacts, "telegram", from, "Написал в Telegram", null, null), null, ct);
        await db.TelegramConversations.Where(c => c.Id == conversationId).ExecuteUpdateAsync(u => u
            .SetProperty(c => c.RelatedType, RecruitmentService.CandidateRelation)
            .SetProperty(c => c.RelatedId, result.CandidateId)
            .SetProperty(c => c.Kind, "candidate")
            .SetProperty(c => c.TelegramUserId, m.FromUserId), ct);
        return result.CandidateId;
    }

    /// <summary>
    /// Рекрутер написал кандидату с телефона (из приложения Telegram того же аккаунта): AI-рекрутер замолкает в этом диалоге до «Передать AI», как
    /// при ответе из OneBase, а то, что ждало HR по диалогу, решено. Осторожность: эхо нашей же отправки, не узнанное по тексту, не должно
    /// останавливать AI — если из очереди по диалогу что-то уходит прямо сейчас или ушло за последние 30 секунд, сообщение только сохраняется.
    /// </summary>
    private async Task PhoneReplyAsync(Guid conversationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var recent = now.AddSeconds(-30);
        if (await db.TelegramOutgoingMessages.AsNoTracking().AnyAsync(o => o.ConversationId == conversationId
                && (o.Status == TelegramOutboxStatus.Sending || o.Status == TelegramOutboxStatus.Sent && o.SentAt > recent), ct))
        {
            return;
        }

        if (await ConversationModes.SetAsync(db, conversationId, TelegramConversationMode.Manual, TelegramConversationModeReasons.PhoneMessage, null, now, ct,
                note: "Рекрутер написал с телефона"))
        {
            await exceptions.ResolveConversationAsync(conversationId, null, "HR ответил кандидату с телефона", ct);
            logger.LogInformation("Подбор: рекрутер написал кандидату с телефона — AI-рекрутер в диалоге {Conversation} на паузе до «Передать AI»", conversationId);
        }
    }

    /// <summary>
    /// Кто написал исходящее: сообщение из очереди OneBase (ответ AI, HR из OneBase, автосообщение) может прийти обратно как исходящее раньше,
    /// чем очередь запишет его в историю, — тогда автор из очереди; иначе — сотрудник с телефона аккаунта (phone). AI-рекрутер видит сообщения
    /// HR в переписке как сообщения сотрудника — свой ответ за чужой он принимать не должен.
    /// </summary>
    private async Task<(string Author, Guid? UserId)> OutgoingAuthorAsync(Guid conversationId, TelegramIncoming m, CancellationToken ct)
    {
        var recent = await db.TelegramOutgoingMessages.AsNoTracking()
            .Where(o => o.ConversationId == conversationId && o.Status != TelegramOutboxStatus.Pending && o.Status != TelegramOutboxStatus.Cancelled)
            .OrderByDescending(o => o.CreatedAt).Take(20)
            .Select(o => new { o.Author, o.CreatedById, o.Text, o.FileName, o.MessageIds }).ToListAsync(ct);
        var id = m.MessageId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var file = (m.File ?? m.Photo)?.FileName;
        var match = recent.FirstOrDefault(o => o.MessageIds is { } ids && ids.Split(',').Contains(id))
                    ?? recent.FirstOrDefault(o => !string.IsNullOrEmpty(m.Text) && o.Text is { } text
                                                  && (text.Trim() == m.Text.Trim() || m.Text.Length >= 500 && text.Contains(m.Text, StringComparison.Ordinal))) // длинное — частями
                    ?? recent.FirstOrDefault(o => string.IsNullOrEmpty(m.Text) && file is not null && o.FileName == file);
        return match is null ? ("phone", null) : (match.Author, match.CreatedById);
    }

    /// <summary>
    /// Сообщение в переписку: текст с форматированием Telegram в виде разметки (**жирный**, __курсив__…), emoji и переносы — как есть, длинное —
    /// обрезается, не разрывая emoji. Возвращает ID строки (null — то же сообщение уже сохранено).
    /// </summary>
    private async Task<long?> SaveMessageAsync(Guid conversationId, TelegramIncoming m, TelegramMessageDirection direction, string author, string? fileName, Guid? resumeId,
        CancellationToken ct, Guid? authorUserId = null)
    {
        var text = m.Styles is { Count: > 0 } styles ? TelegramMarkup.FromStyles(m.Text, styles) : m.Text;
        var row = new TelegramConversationMessage
        {
            ConversationId = conversationId,
            AccountId = m.AccountId,
            PeerId = m.Chat.PeerId,
            MessageId = m.MessageId,
            Direction = direction,
            Text = string.IsNullOrEmpty(text) ? null : SafeText.Cut(SafeText.Clean(text), 8000),
            FileName = fileName,
            ResumeId = resumeId,
            Author = author,
            AuthorUserId = authorUserId,
            SentAt = m.Date,
        };
        db.TelegramConversationMessages.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return row.Id;
        }
        catch (DbUpdateException)
        {
            db.TelegramConversationMessages.Remove(row); // то же сообщение уже сохранено
            return null;
        }
    }

    /// <summary>Группа: ответ на публикацию вакансии или пост «ищу работу» в группе-источнике — лид для HR (без автоматического сообщения человеку).</summary>
    private async Task GroupAsync(TelegramIncoming m, CancellationToken ct)
    {
        var keywords = new List<string>();
        if (m.ReplyToMessageId is { } reply)
        {
            var vacancy = await db.VacancyPublications.AsNoTracking().Where(p => p.AccountId == m.AccountId && p.PeerId == m.Chat.PeerId && p.MessageId == reply)
                .Join(db.Vacancies, p => p.VacancyId, v => v.Id, (p, v) => (int?)v.Number).FirstOrDefaultAsync(ct);
            if (vacancy is { } number)
            {
                keywords.Add($"ответ на вакансию V{number}");
            }
        }

        if (keywords.Count == 0)
        {
            var source = await db.RecruitmentSources.AsNoTracking().AnyAsync(s => s.AccountId == m.AccountId && s.PeerId == m.Chat.PeerId && s.CollectLeads, ct);
            if (!source)
            {
                return;
            }

            keywords.AddRange(RecruitmentTelegramRules.LeadMatches(m.Text));
            if (keywords.Count == 0)
            {
                return;
            }
        }

        var lead = new TelegramLead
        {
            AccountId = m.AccountId,
            ChatPeerId = m.Chat.PeerId,
            ChatTitle = m.ChatTitle.Length <= 200 ? m.ChatTitle : m.ChatTitle[..200],
            MessageId = m.MessageId,
            FromUserId = m.FromUserId,
            FromUsername = m.FromUsername,
            FromName = m.FromName,
            Excerpt = RecruitmentTelegramRules.Excerpt(m.Text),
            Keywords = string.Join(", ", keywords),
        };
        db.TelegramLeads.Add(lead);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.TelegramLeads.Remove(lead);
        }
    }
}

/// <summary>После отправки из очереди: сообщение — в историю диалога, публикация — «опубликована» со ссылкой (или ошибка).</summary>
public sealed class RecruitmentOutboxObserver(IAppDbContext db, RecruitmentExceptions exceptions, TimeProvider clock) : ITelegramOutboxObserver
{
    public const string PublicationRelation = "publication";

    public async Task OnSentAsync(TelegramOutgoingMessage row, CancellationToken ct)
    {
        var first = row.MessageIds?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).FirstOrDefault();
        if (row.ConversationId is { } conversationId && await db.TelegramConversations.AnyAsync(c => c.Id == conversationId, ct))
        {
            db.TelegramConversationMessages.Add(new TelegramConversationMessage
            {
                ConversationId = conversationId,
                AccountId = row.AccountId,
                PeerId = row.PeerId,
                MessageId = first,
                Direction = TelegramMessageDirection.Out,
                Text = string.IsNullOrEmpty(row.Text) ? null : row.Text,
                FileName = row.FileName,
                Author = row.Author,
                AuthorUserId = row.CreatedById,
                SentAt = row.SentAt ?? clock.GetUtcNow(),
            });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear(); // то же сообщение уже пришло обратно как исходящее
            }
        }

        if (row.RelatedType == PublicationRelation && row.RelatedId is { } publicationId)
        {
            var chat = await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.AccountId == row.AccountId && c.PeerId == row.PeerId, ct);
            await db.VacancyPublications.Where(p => p.Id == publicationId).ExecuteUpdateAsync(u => u
                .SetProperty(p => p.Status, PublicationStatus.Sent)
                .SetProperty(p => p.MessageId, first)
                .SetProperty(p => p.Link, chat != null && first != null ? RecruitmentTelegramRules.MessageLink(chat, first.Value) : null)
                .SetProperty(p => p.UpdatedAt, clock.GetUtcNow()), ct);
        }
    }

    public async Task OnFailedAsync(TelegramOutgoingMessage row, CancellationToken ct)
    {
        if (row.RelatedType == PublicationRelation && row.RelatedId is { } publicationId)
        {
            await db.VacancyPublications.Where(p => p.Id == publicationId).ExecuteUpdateAsync(u => u
                .SetProperty(p => p.Status, PublicationStatus.Failed).SetProperty(p => p.Error, row.Error).SetProperty(p => p.UpdatedAt, clock.GetUtcNow()), ct);
            await exceptions.RaiseAsync("send_failed", $"Публикация вакансии не отправлена: {row.Error}", dedupKey: $"send:{row.Id:N}", ct: ct);
            return;
        }

        if (row.ConversationId is { } conversationId && row.Department == TelegramDepartments.Hr)
        {
            var candidate = await db.TelegramConversations.AsNoTracking().Where(c => c.Id == conversationId && c.RelatedType == RecruitmentService.CandidateRelation)
                .Select(c => c.RelatedId).FirstOrDefaultAsync(ct);
            await exceptions.RaiseAsync(row.Error?.Contains("PEER_FLOOD", StringComparison.Ordinal) == true ? "telegram" : "send_failed",
                $"Сообщение кандидату {(row.Status == TelegramOutboxStatus.Unknown ? "могло не дойти" : "не отправлено")}: {row.Error}",
                candidate, null, conversationId, $"send:{row.Id:N}", ct);
        }
    }
}
