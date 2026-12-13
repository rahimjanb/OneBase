using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment.Jobs;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;

namespace OneBase.Application.Recruitment.Telegram;

/// <summary>Распознавание речи кандидата (реализация — OneBase.AI, платный вызов «hr.recruiter.voice»). Не настроено — <see cref="SpeechUnavailableException"/>.</summary>
public interface ICandidateSpeech
{
    /// <summary>Текст записи; тишина — пустая строка. Сеть или сбой провайдера — исключение (задание повторится).</summary>
    Task<string> TranscribeAsync(byte[] audio, string mimeType, CandidateLang? language, Guid conversationId, CancellationToken ct);
}

/// <summary>Распознавание речи недоступно (нет ключа OpenAI, AI выключен, блокировка платных вызовов) — повтор не поможет.</summary>
public sealed class SpeechUnavailableException(string message) : Exception(message);

/// <summary>
/// hr.telegram.voice — голосовое сообщение кандидата: скачать запись из Telegram (в хранилище — HR может прослушать), расшифровать, записать
/// расшифровку в переписку (её видит HR и AI-рекрутер как обычный ответ кандидата) и, если диалог ведёт AI, ответить по смыслу — без нового
/// приветствия и без «начала заново». Не скачалось или не распозналось — кандидата просят написать текстом, HR видит причину.
/// </summary>
public sealed class CandidateVoiceJob(
    IAppDbContext db,
    ITelegramGateway gateway,
    IFileStorage storage,
    IEnumerable<ICandidateSpeech> speech,
    IEnumerable<IRecruiterAgent> agents,
    RecruitmentService recruitment,
    RecruitmentExceptions exceptions,
    TimeProvider clock,
    ILogger<CandidateVoiceJob> logger,
    RecruiterTurnQueue turns,
    IConversationLocks locks) : IRecruitmentJobHandler
{
    public string Queue => RecruitmentQueues.Voice;

    /// <summary>Длиннее — не расшифровывается (резюме голосом на полчаса — это к HR).</summary>
    public const int MaxSeconds = 600;

    public const long MaxBytes = 10 * 1024 * 1024;

    public static string ObjectKey(Guid candidateId, Guid voiceId) => $"recruitment/voice/{candidateId:N}/{voiceId:N}.ogg";

    public async Task RunAsync(RecruitmentJob job, CancellationToken ct)
    {
        var voice = await db.CandidateVoiceMessages.FirstOrDefaultAsync(v => v.Id == job.RelatedId, ct);
        if (voice is not { Status: VoiceMessageStatus.Pending })
        {
            return;
        }

        if (voice.DurationSeconds > MaxSeconds || voice.SizeBytes > MaxBytes)
        {
            await FailAsync(voice, $"Голосовое длиннее {MaxSeconds / 60} минут — не расшифровывается, прослушайте его в Telegram.", "VoiceFailed", ct);
            return;
        }

        byte[] audio;
        if (voice.ObjectKey is { } stored)
        {
            using var buffer = new MemoryStream();
            await storage.DownloadAsync(stored, buffer, ct);
            audio = buffer.ToArray();
        }
        else
        {
            // Сбой связи с Telegram — исключение: задание повторится. Ссылки на файл уже нет (сервер перезапускался) — повтор не поможет.
            var downloaded = await gateway.DownloadAsync(voice.AccountId, voice.PeerId, voice.TelegramMessageId, ct);
            if (downloaded is null)
            {
                await FailAsync(voice, "Запись голосового недоступна для скачивания (сервер перезапускался после получения).", "VoiceFailed", ct);
                return;
            }

            audio = downloaded;
            var key = ObjectKey(voice.CandidateId, voice.Id);
            using (var content = new MemoryStream(audio, writable: false))
            {
                await storage.PutAsync(key, content, audio.Length, voice.MimeType ?? "audio/ogg", ct);
            }

            voice.ObjectKey = key;
            voice.SizeBytes = audio.Length;
            await db.SaveChangesAsync(ct);
        }

        var candidate = await db.Candidates.AsNoTracking().Where(c => c.Id == voice.CandidateId).Select(c => new { c.Language, c.PreferredScript }).FirstOrDefaultAsync(ct);
        if (speech.FirstOrDefault() is not { } transcriber)
        {
            await FailAsync(voice, "Распознавание речи не подключено.", "VoiceFailed", ct, notifyHr: true);
            return;
        }

        string text;
        try
        {
            text = await transcriber.TranscribeAsync(audio, voice.MimeType ?? "audio/ogg", CandidateLanguages.Of(candidate?.Language, candidate?.PreferredScript),
                voice.ConversationId, ct);
        }
        catch (SpeechUnavailableException ex)
        {
            await FailAsync(voice, ex.Message, "VoiceFailed", ct, notifyHr: true);
            return;
        }

        text = SafeText.Clean(text.Trim());
        if (text.Length == 0)
        {
            voice.Status = VoiceMessageStatus.Empty;
            voice.ProcessedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            await ReplyAsync(voice, string.Empty, "VoiceEmpty", ct);
            return;
        }

        voice.Status = VoiceMessageStatus.Done;
        voice.Transcript = SafeText.Cut(text, 8000);
        voice.Error = null;
        voice.ProcessedAt = clock.GetUtcNow();
        if (voice.ConversationMessageId is { } messageId)
        {
            await db.TelegramConversationMessages.Where(m => m.Id == messageId).ExecuteUpdateAsync(u => u.SetProperty(m => m.Text, voice.Transcript), ct);
        }

        await db.SaveChangesAsync(ct);
        await recruitment.NoteLanguageAsync(voice.CandidateId, voice.Transcript, ct);
        await ReplyAsync(voice, voice.Transcript, null, ct);
    }

    public async Task OnFailedAsync(RecruitmentJob job, string error, CancellationToken ct)
    {
        if (await db.CandidateVoiceMessages.FirstOrDefaultAsync(v => v.Id == job.RelatedId, ct) is { Status: VoiceMessageStatus.Pending } voice)
        {
            await FailAsync(voice, $"Голосовое не расшифровано: {SafeText.Cut(error, 400)}", "VoiceFailed", ct);
        }
    }

    private async Task FailAsync(CandidateVoiceMessage voice, string error, string outcome, CancellationToken ct, bool notifyHr = false)
    {
        voice.Status = VoiceMessageStatus.Failed;
        voice.Error = SafeText.Cut(error, 1000);
        voice.ProcessedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Подбор: голосовое {Voice} не расшифровано — {Error}", voice.Id, error);
        await ReplyAsync(voice, string.Empty, outcome, ct);
        if (notifyHr)
        {
            // HR узнаёт причину (настройка распознавания), но диалог остаётся у AI: кандидата уже попросили написать текстом.
            await exceptions.RaiseAsync("technical", $"Голосовое кандидата не расшифровано: {error}", voice.CandidateId, null, null,
                $"voice:{voice.ConversationId:N}:{clock.GetUtcNow():yyyyMMdd}", ct);
        }
    }

    /// <summary>
    /// Ответ AI-рекрутера — только если диалог по-прежнему ведёт AI (HR мог взять его, пока шла расшифровка): голосовое — в ход диалога вместе с
    /// тем, что кандидат успел дописать (один ответ на всё).
    /// </summary>
    private async Task ReplyAsync(CandidateVoiceMessage voice, string text, string? outcome, CancellationToken ct)
    {
        if (!voice.AutoReply || agents.FirstOrDefault() is not { } agent)
        {
            return;
        }

        var conversation = await db.TelegramConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == voice.ConversationId, ct);
        if (conversation is not { Mode: TelegramConversationMode.Ai })
        {
            return;
        }

        if (voice.ConversationMessageId is { } messageId)
        {
            await turns.AddAsync(voice.ConversationId, new RecruiterTurnItem(messageId, outcome), text, false, ct);
            return;
        }

        // Голосовое без строки переписки (так не бывает при обычном приёме) — ответ сразу, но не во время другого хода в диалоге.
        await using var held = await locks.AcquireAsync(voice.ConversationId, TimeSpan.FromSeconds(90), ct)
                               ?? throw new InvalidOperationException("В диалоге идёт другой ход AI — ответ на голосовое позже.");

        var at = voice.ConversationMessageId is { } id
            ? await db.TelegramConversationMessages.AsNoTracking().Where(m => m.Id == id).Select(m => (DateTimeOffset?)m.SentAt).FirstOrDefaultAsync(ct) ?? voice.CreatedAt
            : voice.CreatedAt;
        await agent.ReplyAsync(new RecruiterTurn(voice.AccountId, voice.PeerId, voice.ConversationId, voice.CandidateId, voice.TelegramMessageId, text, at,
            FileOutcome: outcome, Voice: true), ct);
    }
}

/// <summary>
/// hr.telegram.avatar — фото профиля Telegram кандидата: скачать маленький вариант, если фото сменилось (по ID фото), положить в хранилище;
/// фото убрали или скрыли — аватар убирается (показываются инициалы). Проверка — не чаще раза в сутки на кандидата.
/// </summary>
public sealed class CandidateAvatarJob(IAppDbContext db, ITelegramGateway gateway, IFileStorage storage, TimeProvider clock) : IRecruitmentJobHandler
{
    public string Queue => RecruitmentQueues.Avatar;

    public static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);

    public static string ObjectKey(Guid candidateId, long photoId) => $"recruitment/avatars/{candidateId:N}/{photoId}.jpg";

    /// <summary>Поставить проверку фото, если давно не проверяли (входящее сообщение кандидата).</summary>
    public static async Task EnqueueIfStaleAsync(IAppDbContext db, RecruitmentJobQueue jobs, Guid candidateId, DateTimeOffset now, CancellationToken ct)
    {
        var checkedAt = await db.Candidates.AsNoTracking().Where(c => c.Id == candidateId).Select(c => c.AvatarCheckedAt).FirstOrDefaultAsync(ct);
        if (checkedAt is null || now - checkedAt > CheckEvery)
        {
            await jobs.EnqueueAsync(RecruitmentQueues.Avatar, $"avatar:{candidateId:N}", candidateId, maxAttempts: 2, ct: ct);
        }
    }

    public async Task RunAsync(RecruitmentJob job, CancellationToken ct)
    {
        var candidate = await db.Candidates.FirstOrDefaultAsync(c => c.Id == job.RelatedId, ct);
        if (candidate is null)
        {
            return;
        }

        var conversation = await db.TelegramConversations.AsNoTracking()
            .Where(c => c.Department == TelegramDepartments.Hr && c.ChatType == TelegramChatType.Private && c.RelatedType == RecruitmentService.CandidateRelation
                        && c.RelatedId == candidate.Id)
            .OrderByDescending(c => c.LastMessageAt).FirstOrDefaultAsync(ct);
        var chat = conversation is null ? null
            : await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.AccountId == conversation.AccountId && c.PeerId == conversation.PeerId, ct);
        candidate.AvatarCheckedAt = clock.GetUtcNow();
        if (chat is null)
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        var photo = await gateway.ProfilePhotoAsync(chat.AccountId, new TelegramPeerRef(chat.PeerId, chat.Type, chat.IsChannelPeer, chat.AccessHash), candidate.AvatarPhotoId, ct);
        if (photo is null)
        {
            // Фото убрали или скрыли — инициалы.
            if (candidate.AvatarKey is { } old)
            {
                await storage.DeleteAsync(old, ct);
            }

            candidate.AvatarKey = null;
            candidate.AvatarPhotoId = null;
            candidate.AvatarUpdatedAt = candidate.AvatarUpdatedAt is null ? null : clock.GetUtcNow();
        }
        else if (photo.PhotoId != candidate.AvatarPhotoId && photo.Jpeg.Length > 0)
        {
            var key = ObjectKey(candidate.Id, photo.PhotoId);
            using (var content = new MemoryStream(photo.Jpeg, writable: false))
            {
                await storage.PutAsync(key, content, photo.Jpeg.Length, "image/jpeg", ct);
            }

            if (candidate.AvatarKey is { } previous && previous != key)
            {
                await storage.DeleteAsync(previous, ct);
            }

            candidate.AvatarKey = key;
            candidate.AvatarPhotoId = photo.PhotoId;
            candidate.AvatarUpdatedAt = clock.GetUtcNow();
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task OnFailedAsync(RecruitmentJob job, string error, CancellationToken ct)
    {
        // Не получилось (Telegram недоступен) — следующая попытка через сутки, при новом сообщении.
        await db.Candidates.Where(c => c.Id == job.RelatedId).ExecuteUpdateAsync(u => u.SetProperty(c => c.AvatarCheckedAt, clock.GetUtcNow()), ct);
    }
}

/// <summary>Аватар и запись голосового для HR: файл из хранилища (право просмотра подбора).</summary>
public sealed class CandidateMediaService(IAppDbContext db, IFileStorage storage)
{
    public async Task<(byte[] Content, string ContentType)> AvatarAsync(RecruitmentContext ctx, Guid candidateId, CancellationToken ct)
    {
        Read(ctx);
        var key = await db.Candidates.AsNoTracking().Where(c => c.Id == candidateId).Select(c => c.AvatarKey).FirstOrDefaultAsync(ct)
                  ?? throw new FieldNotFoundException("Фото профиля нет.");
        using var buffer = new MemoryStream();
        await storage.DownloadAsync(key, buffer, ct);
        return (buffer.ToArray(), "image/jpeg");
    }

    public async Task<(byte[] Content, string ContentType)> VoiceAsync(RecruitmentContext ctx, Guid voiceId, CancellationToken ct)
    {
        Read(ctx);
        var voice = await db.CandidateVoiceMessages.AsNoTracking().FirstOrDefaultAsync(v => v.Id == voiceId, ct) ?? throw new FieldNotFoundException("Голосовое не найдено.");
        if (voice.ObjectKey is not { } key)
        {
            throw new FieldNotFoundException("Запись голосового ещё не скачана или недоступна.");
        }

        using var buffer = new MemoryStream();
        await storage.DownloadAsync(key, buffer, ct);
        return (buffer.ToArray(), voice.MimeType ?? "audio/ogg");
    }

    private static void Read(RecruitmentContext ctx)
    {
        if (!ctx.SeesCandidates)
        {
            throw new FieldForbiddenException("Нет доступа к подбору: нужно право «Подбор персонала: просмотр».");
        }
    }
}
