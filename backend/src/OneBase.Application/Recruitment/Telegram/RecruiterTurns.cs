using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Recruitment.Jobs;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;

namespace OneBase.Application.Recruitment.Telegram;

/// <summary>
/// Пауза перед ответом AI-рекрутера (настройки <c>Recruitment:Ai:BatchSeconds</c> и <c>Recruitment:Ai:BatchMaxSeconds</c>): кандидат часто
/// пишет одну мысль несколькими сообщениями подряд — AI ждёт конца серии и отвечает один раз на всё. 0 — без паузы (ответ на каждую серию,
/// которая успела накопиться, пока шёл прошлый ход).
/// </summary>
public sealed class RecruiterTurnOptions
{
    public const string BatchKey = "Recruitment:Ai:BatchSeconds";
    public const string BatchMaxKey = "Recruitment:Ai:BatchMaxSeconds";

    /// <summary>Пауза после сообщения, с. Каждое новое сообщение серии начинает её заново.</summary>
    public int BatchSeconds { get; set; } = 4;

    /// <summary>Дольше этого от первого сообщения серии не ждём, даже если кандидат всё пишет, с.</summary>
    public int BatchMaxSeconds { get; set; } = 12;
}

/// <summary>Сообщение серии в задании хода: строка переписки и что с вложением (Accepted, Unsupported, TooBig, VoiceFailed, VoiceEmpty).</summary>
public sealed record RecruiterTurnItem(
    [property: JsonPropertyName("m")] long MessageId,
    [property: JsonPropertyName("f"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FileOutcome = null);

/// <summary>Сколько ждать продолжения серии после сообщения кандидата — по тому, закончена ли мысль.</summary>
public static class RecruiterBatchRules
{
    /// <summary>Самая длинная пауза после одного сообщения, с (мысль явно не закончена).</summary>
    public const int LongestSeconds = 5;

    /// <summary>Законченный вопрос или фраза — не тянем: столько, с (но не дольше настройки).</summary>
    public const int FinishedSeconds = 2;

    private static readonly string[] Continuations =
    [
        "и", "а", "но", "или", "что", "чтобы", "потому", "так", "ещё", "еще", "вот",
        "va", "lekin", "yoki", "ham", "chunki", "yana", "ва", "лекин", "ёки", "ҳам", "чунки", "яна",
    ];

    private static readonly string[] Openers =
    [
        "хотел узнать", "хотела узнать", "хочу узнать", "хотел спросить", "хотела спросить", "хочу спросить", "подскажите", "вопрос",
        "so'ramoqchi edim", "soʻramoqchi edim", "bilmoqchi edim", "сўрамоқчи эдим", "билмоқчи эдим", "savol", "савол",
    ];

    private static readonly string[] Greetings =
    [
        "здравствуйте", "добрый день", "добрый вечер", "доброе утро", "привет", "салам", "салом", "ассалому алайкум", "ассаламу алейкум",
        "assalomu alaykum", "assalomu aleykum", "salom", "hayrli kun", "хайрли кун",
    ];

    /// <summary>
    /// Пауза после сообщения: базовая (настройка); мысль не закончена — приветствие без вопроса, «хотел узнать», запятая, двоеточие, тире, «и»
    /// в конце — на секунду дольше (не больше <see cref="LongestSeconds"/>); вопрос или законченная фраза от трёх слов — короче
    /// (<see cref="FinishedSeconds"/>): кандидат ждёт ответа. Вложение — базовая (подпись или вопрос часто следом).
    /// </summary>
    public static TimeSpan Delay(string? text, bool file, int baseSeconds)
    {
        if (baseSeconds <= 0)
        {
            return TimeSpan.Zero;
        }

        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0)
        {
            return TimeSpan.FromSeconds(baseSeconds);
        }

        if (Unfinished(t))
        {
            return TimeSpan.FromSeconds(Math.Max(baseSeconds, Math.Min(baseSeconds + 1, LongestSeconds)));
        }

        var words = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return !file && (t[^1] == '?' || t[^1] is '.' or '!' && words >= 3)
            ? TimeSpan.FromSeconds(Math.Min(baseSeconds, FinishedSeconds))
            : TimeSpan.FromSeconds(baseSeconds);
    }

    /// <summary>Мысль явно не закончена: приветствие без вопроса, «хотел узнать», знак продолжения или союз в конце.</summary>
    public static bool Unfinished(string text)
    {
        var t = text.Trim().ToLowerInvariant().Replace('ʻ', '\'').Replace('’', '\'');
        if (t.Length == 0)
        {
            return false;
        }

        if (t.EndsWith("...", StringComparison.Ordinal) || t[^1] is ',' or ':' or '-' or '—' or '–' or '…' or '(')
        {
            return true;
        }

        var bare = t.TrimEnd('.', '!', ' ');
        if (Greetings.Any(g => bare == g || bare.StartsWith(g + ",", StringComparison.Ordinal) && bare.Length <= g.Length + 20 && !bare.Contains('?')))
        {
            return true;
        }

        if (!t.Contains('?') && Openers.Any(o => bare.EndsWith(o, StringComparison.Ordinal)))
        {
            return true;
        }

        var last = bare.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return last is not null && Continuations.Contains(last);
    }
}

/// <summary>
/// Очередь ходов AI-рекрутера (задания hr.recruiter.turn в PostgreSQL): сообщение кандидата не вызывает модель сразу, а дописывается в
/// ждущее задание диалога и откладывает его (<see cref="RecruiterBatchRules"/>); пришла пауза — один ход на всю серию. Задание в базе —
/// после перезапуска сервера ход не теряется. Пока идёт ход, новые сообщения копятся в следующем задании.
/// </summary>
public sealed class RecruiterTurnQueue(IAppDbContext db, RecruiterTurnOptions options, TimeProvider clock)
{
    /// <summary>Сообщений в одном задании — не больше (остальные и так в переписке, которую видит модель).</summary>
    public const int MaxItems = 40;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Ключ короткой блокировки (pg_advisory_xact_lock) постановки хода диалога — отличается от блокировки самого хода.</summary>
    public static long LockKey(Guid conversationId) => 0x4852_5455L << 32 | (uint)conversationId.GetHashCode();

    public static List<RecruiterTurnItem> Items(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<RecruiterTurnItem>>(payload, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Payload(IReadOnlyList<RecruiterTurnItem> items) => JsonSerializer.Serialize(items.TakeLast(MaxItems).ToList(), Json);

    /// <summary>
    /// Сообщение кандидата — в ход диалога: есть ждущее задание — дописать и отложить заново (не дальше BatchMaxSeconds от его начала); нет —
    /// новое задание. Повтор того же сообщения ничего не меняет. immediate — без паузы (сверка потерянных ходов).
    /// </summary>
    public async Task AddAsync(Guid conversationId, RecruiterTurnItem item, string? text, bool file, CancellationToken ct, bool immediate = false)
    {
        var now = clock.GetUtcNow();
        var delay = immediate ? TimeSpan.Zero : RecruiterBatchRules.Delay(text, file, options.BatchSeconds);
        await using var tx = await db.LockedTransactionAsync([LockKey(conversationId)], ct);
        var pending = await db.RecruitmentJobs.AsNoTracking()
            .Where(j => j.Queue == RecruitmentQueues.Turn && j.RelatedId == conversationId && j.Status == RecruitmentJobStatus.Pending)
            .OrderBy(j => j.Id).Select(j => new { j.Id, j.Payload, j.CreatedAt }).FirstOrDefaultAsync(ct);
        if (pending is not null)
        {
            var items = Items(pending.Payload);
            if (items.Any(i => i.MessageId == item.MessageId) && !immediate)
            {
                return; // повтор того же сообщения
            }

            if (items.All(i => i.MessageId != item.MessageId))
            {
                items.Add(item);
            }

            var payload = Payload(items);
            var latest = pending.CreatedAt + TimeSpan.FromSeconds(Math.Max(options.BatchMaxSeconds, options.BatchSeconds));
            var runAfter = now + delay < latest ? now + delay : latest < now ? now : latest;

            // Только пока задание ждёт: его могли взять в работу между чтением и записью — тогда сообщение пойдёт следующим заданием
            // (дописанное в выполняемое задание потерялось бы).
            if (await db.RecruitmentJobs.Where(j => j.Id == pending.Id && j.Status == RecruitmentJobStatus.Pending)
                    .ExecuteUpdateAsync(u => u.SetProperty(j => j.Payload, payload).SetProperty(j => j.RunAfter, runAfter), ct) == 1)
            {
                await tx.CommitAsync(ct);
                return;
            }
        }

        var job = new RecruitmentJob
        {
            Queue = RecruitmentQueues.Turn,
            Key = $"turn:{conversationId:N}:{item.MessageId}",
            RelatedId = conversationId,
            Payload = Payload([item]),
            MaxAttempts = 2,
            RunAfter = now + delay,
            CreatedAt = now,
        };
        db.RecruitmentJobs.Add(job);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.RecruitmentJobs.Remove(job); // это сообщение уже в задании, которое сейчас выполняется
        }
    }

    /// <summary>
    /// Серия, на которую не ответили (кандидат написал ещё), — в следующий ход диалога: дописать в его ждущее задание, не сдвигая паузу.
    /// Ждущего нет (следующий ход как раз взяли в работу) — своё задание через пару секунд: оно перенесётся снова или ответит.
    /// </summary>
    public async Task CarryAsync(Guid conversationId, IReadOnlyList<RecruiterTurnItem> items, CancellationToken ct)
    {
        if (items.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        await using var tx = await db.LockedTransactionAsync([LockKey(conversationId)], ct);
        var pending = await db.RecruitmentJobs.AsNoTracking()
            .Where(j => j.Queue == RecruitmentQueues.Turn && j.RelatedId == conversationId && j.Status == RecruitmentJobStatus.Pending)
            .OrderBy(j => j.Id).Select(j => new { j.Id, j.Payload }).FirstOrDefaultAsync(ct);
        if (pending is not null)
        {
            var own = Items(pending.Payload);
            var payload = Payload(items.Where(i => own.All(o => o.MessageId != i.MessageId)).Concat(own).ToList());
            if (await db.RecruitmentJobs.Where(j => j.Id == pending.Id && j.Status == RecruitmentJobStatus.Pending)
                    .ExecuteUpdateAsync(u => u.SetProperty(j => j.Payload, payload), ct) == 1)
            {
                await tx.CommitAsync(ct);
                return;
            }
        }

        db.RecruitmentJobs.Add(new RecruitmentJob
        {
            Queue = RecruitmentQueues.Turn,
            Key = $"turn:{conversationId:N}:{items[0].MessageId}:carry:{now.ToUnixTimeMilliseconds()}",
            RelatedId = conversationId,
            Payload = Payload(items),
            MaxAttempts = 2,
            RunAfter = now + RecruiterTurnJob.Retry,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}

/// <summary>
/// hr.recruiter.turn — ход AI-рекрутера по серии сообщений кандидата. Диалог ведёт не AI (взял HR) — ничего. Голосовое серии ещё
/// расшифровывается или в диалоге идёт другой ход — задание откладывается на пару секунд (не попытка). Ответ на эту серию уже записан
/// (задание взяли снова после сбоя посреди хода) — не отвечаем. Кандидат после серии написал ещё — до хода или пока думала модель (ответ
/// устарел и не ушёл) — серия переносится в следующий ход. Иначе — один ход: сообщения серии по порядку, одним сообщением модели.
/// </summary>
public sealed class RecruiterTurnJob(
    IAppDbContext db,
    IConversationLocks locks,
    RecruiterTurnQueue turns,
    IEnumerable<IRecruiterAgent> agents,
    RecruitmentExceptions exceptions,
    TimeProvider clock,
    ILogger<RecruiterTurnJob> logger) : IRecruitmentJobHandler
{
    public string Queue => RecruitmentQueues.Turn;

    /// <summary>Через сколько повторить, если ход ждать нельзя (идёт другой ход, расшифровка голосового).</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromSeconds(3);

    /// <summary>Голосовое серии ждём не дольше — дальше отвечаем на остальное (расшифровка ответит сама).</summary>
    public static readonly TimeSpan VoiceWait = TimeSpan.FromMinutes(2);

    public async Task RunAsync(RecruitmentJob job, CancellationToken ct)
    {
        var items = RecruiterTurnQueue.Items(job.Payload);
        if (items.Count == 0 || agents.FirstOrDefault() is not { } agent)
        {
            return;
        }

        var conversation = await db.TelegramConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == job.RelatedId, ct);
        if (conversation is not { Mode: TelegramConversationMode.Ai, Department: TelegramDepartments.Hr, RelatedType: RecruitmentService.CandidateRelation, RelatedId: { } candidateId })
        {
            return; // диалог взял HR (ответит человек) или он уже не про кандидата
        }

        var now = clock.GetUtcNow();
        if (await db.CandidateVoiceMessages.AnyAsync(v => v.ConversationId == conversation.Id && v.Status == VoiceMessageStatus.Pending && v.AutoReply
                                                          && v.CreatedAt > now - VoiceWait, ct))
        {
            throw new RecruitmentJobPostponed(Retry, "голосовое кандидата ещё расшифровывается — ответ на всю серию после него");
        }

        await using var held = await locks.TryAcquireAsync(conversation.Id, ct)
                               ?? throw new RecruitmentJobPostponed(Retry, "в диалоге идёт другой ход AI");

        var ids = items.Select(i => i.MessageId).ToList();
        var rows = await db.TelegramConversationMessages.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.ConversationId == conversation.Id && m.Direction == TelegramMessageDirection.In)
            .OrderBy(m => m.SentAt).ThenBy(m => m.Id).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return;
        }

        var last = rows[^1];
        // Ответ на эту серию уже записан (задание взяли снова после сбоя посреди хода) или ответил ход по более позднему сообщению — его
        // модель видела и эти сообщения в переписке. Номера сообщений Telegram в личном чате растут.
        if (last.MessageId is { } lastId && await db.DialogAgentReplies.AnyAsync(r => r.ConversationId == conversation.Id && r.IncomingMessageId >= lastId, ct))
        {
            logger.LogInformation("AI-рекрутер: на серию до сообщения {Message} в диалоге {Conversation} уже ответили — повторно не отвечаем", lastId, conversation.Id);
            return;
        }

        // Кандидат уже написал ещё, и ход по новым сообщениям стоит — серия уходит в него: один ответ на всё, модель зря не зовём.
        if (await NewerAsync(conversation.Id, last, ct) && await NextTurnAsync(job, ct))
        {
            logger.LogInformation("AI-рекрутер: серия до сообщения {Message} в диалоге {Conversation} ответится следующим ходом — кандидат написал ещё",
                last.MessageId, conversation.Id);
            await turns.CarryAsync(conversation.Id, items, ct);
            return;
        }

        var voices = await db.CandidateVoiceMessages.AsNoTracking().Where(v => v.ConversationMessageId != null && ids.Contains(v.ConversationMessageId.Value))
            .Select(v => new { Id = v.ConversationMessageId!.Value, v.Status }).ToListAsync(ct);
        var texts = new List<string>();
        string? outcome = null, fileName = null;
        Guid? resumeId = null;
        var voice = false;
        foreach (var m in rows)
        {
            var item = items.First(i => i.MessageId == m.Id);
            if (voices.FirstOrDefault(v => v.Id == m.Id) is { } v)
            {
                if (v.Status == VoiceMessageStatus.Done && !string.IsNullOrWhiteSpace(m.Text))
                {
                    texts.Add(m.Text.Trim());
                    voice = true;
                }
                else if (v.Status is VoiceMessageStatus.Failed or VoiceMessageStatus.Empty)
                {
                    outcome = item.FileOutcome ?? (v.Status == VoiceMessageStatus.Empty ? "VoiceEmpty" : "VoiceFailed");
                }

                continue;
            }

            if (!string.IsNullOrWhiteSpace(m.Text))
            {
                texts.Add(m.Text.Trim());
            }

            if (m.FileName is not null)
            {
                fileName = m.FileName;
                resumeId = m.ResumeId ?? resumeId;
                outcome = item.FileOutcome ?? outcome;
            }
        }

        logger.LogInformation("AI-рекрутер: ход по {Count} сообщ. кандидата в диалоге {Conversation}", rows.Count, conversation.Id);
        await agent.ReplyAsync(new RecruiterTurn(conversation.AccountId, conversation.PeerId, conversation.Id, candidateId, last.MessageId ?? 0,
            string.Join("\n", texts), last.SentAt, fileName, resumeId, outcome, voice, rows.Count), ct);

        // Пока модель думала, кандидат написал ещё, и ответ устарел (не ушёл) — серия уходит в следующий ход.
        if (last.MessageId is { } answeredId && !await db.DialogAgentReplies.AnyAsync(r => r.ConversationId == conversation.Id && r.IncomingMessageId >= answeredId, ct)
            && await NewerAsync(conversation.Id, last, ct) && await NextTurnAsync(job, ct))
        {
            await turns.CarryAsync(conversation.Id, items, ct);
        }
    }

    /// <summary>По диалогу стоит или идёт другой ход (по более поздним сообщениям) — есть куда перенести серию.</summary>
    private Task<bool> NextTurnAsync(RecruitmentJob job, CancellationToken ct) =>
        db.RecruitmentJobs.AnyAsync(j => j.Queue == RecruitmentQueues.Turn && j.RelatedId == job.RelatedId && j.Id != job.Id
                                         && (j.Status == RecruitmentJobStatus.Pending || j.Status == RecruitmentJobStatus.Running), ct);

    /// <summary>После этого сообщения кандидат написал ещё.</summary>
    private Task<bool> NewerAsync(Guid conversationId, TelegramConversationMessage last, CancellationToken ct) =>
        db.TelegramConversationMessages.AnyAsync(m => m.ConversationId == conversationId && m.Direction == TelegramMessageDirection.In
                                                      && (m.SentAt > last.SentAt || m.SentAt == last.SentAt && m.Id > last.Id), ct);

    public async Task OnFailedAsync(RecruitmentJob job, string error, CancellationToken ct)
    {
        var candidateId = await db.TelegramConversations.AsNoTracking().Where(c => c.Id == job.RelatedId).Select(c => c.RelatedId).FirstOrDefaultAsync(ct);
        if (candidateId is { } id)
        {
            await exceptions.RaiseAsync("technical", $"AI-рекрутер не ответил на сообщения кандидата: {SafeText.Cut(error, 300)}", id, null, job.RelatedId,
                $"turn-failed:{job.RelatedId:N}:{clock.GetUtcNow():yyyyMMddHH}", ct);
        }
    }
}

/// <summary>
/// Сверка раз в минуту: диалог ведёт AI, последнее сообщение — кандидата (от 30 с до 30 мин назад), а хода по нему нет и ответа после него
/// нет — сообщения сохранили, но задание не поставилось (сервер остановился между записью и постановкой). Ставится ход без паузы.
/// </summary>
public sealed class RecruiterTurnSweeper(IAppDbContext db, RecruiterTurnQueue turns, IEnumerable<IRecruiterAgent> agents, TimeProvider clock) : IRecruitmentSweeper
{
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    public async Task<int> SweepAsync(CancellationToken ct)
    {
        if (!agents.Any())
        {
            return 0;
        }

        var now = clock.GetUtcNow();
        var from = now - Window;
        var to = now - Grace;
        var waiting = await db.TelegramConversations.AsNoTracking()
            .Where(c => c.Department == TelegramDepartments.Hr && c.Mode == TelegramConversationMode.Ai && c.Status == TelegramConversationStatus.Active
                        && c.ChatType == TelegramChatType.Private && c.RelatedType == RecruitmentService.CandidateRelation
                        && c.LastInboundAt >= from && c.LastInboundAt <= to && (c.LastMessageAt == null || c.LastMessageAt <= c.LastInboundAt)
                        && !db.Candidates.Any(x => x.Id == c.RelatedId && x.DoNotContact))
            .OrderBy(c => c.LastInboundAt).Select(c => new { c.Id, LastInboundAt = c.LastInboundAt!.Value }).Take(50).ToListAsync(ct);
        var added = 0;
        foreach (var c in waiting)
        {
            // Ход уже был или ждёт: задание диалога откладывается каждым сообщением, поэтому его RunAfter не раньше последнего сообщения.
            // Ответ на последнее сообщение уже записан (ждёт отправки или остановлен ограничением) — тоже не наше дело.
            var lastIn = await db.TelegramConversationMessages.Where(m => m.ConversationId == c.Id && m.Direction == TelegramMessageDirection.In)
                .OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Select(m => m.MessageId).FirstOrDefaultAsync(ct);
            if (await db.RecruitmentJobs.AnyAsync(j => j.Queue == RecruitmentQueues.Turn && j.RelatedId == c.Id && j.RunAfter >= c.LastInboundAt, ct)
                || lastIn is { } li && await db.DialogAgentReplies.AnyAsync(r => r.ConversationId == c.Id && r.IncomingMessageId == li, ct))
            {
                continue;
            }

            // Неотвеченные — после последнего исходящего и после последнего сообщения, на которое AI записал ответ (не старше окна сверки).
            var lastOut = await db.TelegramConversationMessages.Where(m => m.ConversationId == c.Id && m.Direction == TelegramMessageDirection.Out)
                .MaxAsync(m => (DateTimeOffset?)m.SentAt, ct);
            var replied = await db.DialogAgentReplies.Where(r => r.ConversationId == c.Id).MaxAsync(r => r.IncomingMessageId, ct);
            var unanswered = await db.TelegramConversationMessages.AsNoTracking()
                .Where(m => m.ConversationId == c.Id && m.Direction == TelegramMessageDirection.In && m.SentAt >= from && (lastOut == null || m.SentAt > lastOut)
                            && (replied == null || m.MessageId > replied))
                .OrderBy(m => m.SentAt).ThenBy(m => m.Id).Select(m => new { m.Id, m.Text, m.FileName }).ToListAsync(ct);
            foreach (var m in unanswered.TakeLast(RecruiterTurnQueue.MaxItems))
            {
                await turns.AddAsync(c.Id, new RecruiterTurnItem(m.Id), m.Text, m.FileName is not null, ct, immediate: true);
            }

            added += unanswered.Count > 0 ? 1 : 0;
        }

        return added;
    }
}
