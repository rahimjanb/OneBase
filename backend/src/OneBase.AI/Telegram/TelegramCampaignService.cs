using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OneBase.AI.Reports;
using OneBase.Application.Abstractions;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Audit;
using OneBase.Domain.Telegram;

namespace OneBase.AI.Telegram;

/// <summary>
/// Рассылка из формы. AccountId — основной аккаунт (из его диалогов выбираются получатели); ExtraAccountIds — дополнительные аккаунты,
/// с которых тем же получателям уходит ещё по сообщению; null — не менять (прежние клиенты не стирают выбор).
/// </summary>
public sealed record CampaignInput(Guid AccountId, string Name, string? Description, string? Text, bool Formatted, DateTimeOffset? ScheduledAt, int DelaySeconds,
    IReadOnlyList<Guid>? ExtraAccountIds = null);

/// <summary>Аккаунт рассылки: основной (Primary — из него чаты и тест) или дополнительный.</summary>
public sealed record CampaignAccountRef(Guid Id, string Name, string? Username, string Status, bool Primary);

public sealed record CampaignCounts(int Total, int Pending, int Sending, int Sent, int Failed, int Cancelled);

public sealed record CampaignListItem(
    Guid Id,
    string Name,
    Guid AccountId,
    string AccountName,
    string Status,
    DateTimeOffset? ScheduledAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? CreatedBy,
    CampaignCounts Counts,
    string? TextPreview = null,
    int Files = 0,
    IReadOnlyList<CampaignAccountRef>? Accounts = null,
    int Chats = 0);

public sealed record CampaignRecipientView(
    Guid Id,
    Guid ChatId,
    long PeerId,
    string Title,
    string? Username,
    string Type,
    string Status,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? SentAt,
    string? Error,
    Guid AccountId);

public sealed record CampaignAttachmentView(Guid Id, string Kind, string FileName, string ContentType, long SizeBytes, Guid? ReportId);

public sealed record CampaignView(
    Guid Id,
    Guid AccountId,
    string AccountName,
    string AccountStatus,
    string Name,
    string? Description,
    string Status,
    string? Text,
    bool Formatted,
    DateTimeOffset? ScheduledAt,
    string TimeZone,
    int DelaySeconds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? LastError,
    string? CreatedBy,
    CampaignCounts Counts,
    IReadOnlyList<CampaignAttachmentView> Attachments,
    IReadOnlyList<CampaignRecipientView> Recipients,
    IReadOnlyList<Guid> ExtraAccountIds,
    IReadOnlyList<CampaignAccountRef> Accounts,
    int Chats);

public sealed record CampaignAccount(Guid Id, string Name, string? Username, string Status);

/// <summary>
/// Чат основного аккаунта для выбора получателей; CanSend=false — Reason объясняет, почему писать нельзя. MissingFrom — дополнительные
/// аккаунты, которые этот чат не видят или не могут в него писать (с них сюда не отправится).
/// </summary>
public sealed record CampaignChat(Guid Id, long PeerId, string Title, string? Username, string Type, bool CanSend, bool Added, string? Reason = null,
    IReadOnlyList<string>? MissingFrom = null);

public sealed record CampaignFile(string FileName, string ContentType, byte[] Content);

/// <summary>Итог добавления получателей: сколько добавлено и почему остальные — нет (чат недоступен, уже в списке).</summary>
public sealed record RecipientsResult(int Added, IReadOnlyList<SkippedRecipient> Skipped);

public sealed record SkippedRecipient(string Title, string Reason);

/// <summary>Recipients — выбранные чаты; Unavailable — куда основной аккаунт больше не может писать; Accounts — охват по каждому аккаунту.</summary>
public sealed record CampaignPreview(string? Html, int Parts, bool CaptionWithFile, IReadOnlyList<string> Warnings, int Recipients, int Unavailable,
    IReadOnlyList<CampaignAccountReach>? Accounts = null);

/// <summary>Охват аккаунта: Sends — скольким получателям уйдёт с него, Missing — скольких он не видит или не может им писать.</summary>
public sealed record CampaignAccountReach(Guid Id, string Name, string Status, bool Primary, int Sends, int Missing);

public sealed record UserReport(Guid Id, string Title, DateTimeOffset CreatedAt);

/// <summary>
/// Рассылки Telegram: черновик (аккаунты, текст, файлы, получатели) → проверка и тест → запуск сразу или по расписанию → очередь
/// (TelegramCampaignRunner) с паузой, продолжением и отменой. Получатели — только чаты основного аккаунта, куда он может писать; один
/// чат — один раз с каждого аккаунта. Дополнительные аккаунты отправляют тем же чатам (тот же PeerId в их диалогах): строки получателей
/// дополнительных аккаунтов держатся в согласии с основными, пока рассылку можно менять, и сверяются ещё раз при запуске; чат, которого
/// дополнительный аккаунт не видит, — строка «Отменено» с причиной, остальные отправки идут. Файлы и отчёты фиксируются при добавлении
/// (отчёт — файлом Excel на момент добавления) и в ходе рассылки не меняются.
/// </summary>
public sealed class TelegramCampaignService(
    IAppDbContext db,
    ITelegramGateway telegram,
    IFileStorage storage,
    ReportService reports,
    TelegramMaterialService materials,
    IAuditLogger audit,
    TimeProvider clock)
{
    public const int MaxAttachments = 10;
    public const int MaxRecipients = 5000;

    /// <summary>Дополнительных аккаунтов у рассылки — не больше (строк получателей — не больше MaxRecipients × (1 + столько)).</summary>
    public const int MaxExtraAccounts = 4;

    private static readonly TelegramCampaignStatus[] Editable = [TelegramCampaignStatus.Draft, TelegramCampaignStatus.Scheduled];
    private static readonly TelegramCampaignStatus[] Final =
        [TelegramCampaignStatus.Completed, TelegramCampaignStatus.CompletedWithErrors, TelegramCampaignStatus.Cancelled, TelegramCampaignStatus.Failed];

    // ---------- Справочники мастера ----------

    /// <summary>Аккаунты для рассылок продаж: без аккаунтов, отданных другим подразделениям (номер HR в рассылках продаж не нужен).</summary>
    public async Task<IReadOnlyList<CampaignAccount>> AccountsAsync(CancellationToken ct = default) =>
        await db.AccountsServing(TelegramDepartments.Sales).AsNoTracking().OrderBy(a => a.CreatedAt)
            .Select(a => new CampaignAccount(a.Id, a.Name, a.Username, a.Status.ToString())).ToListAsync(ct);

    /// <summary>
    /// Чаты основного аккаунта для выбора получателей: поиск, тип; Added — уже в этой рассылке; MissingFrom — дополнительные аккаунты,
    /// с которых в этот чат не отправится.
    /// </summary>
    public async Task<IReadOnlyList<CampaignChat>> ChatsAsync(Guid campaignId, string? search, string? type, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(campaignId, ct);
        var added = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == campaignId && r.AccountId == campaign.AccountId)
            .Select(r => r.PeerId).ToListAsync(ct);
        var query = db.TelegramChats.AsNoTracking().Where(c => c.AccountId == campaign.AccountId && c.PeerId != TelegramRules.ServiceUserId);
        if (Enum.TryParse<TelegramChatType>(type, true, out var t))
        {
            query = query.Where(c => c.Type == t);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = "%" + search.Trim().TrimStart('@').ToLowerInvariant().Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(c => EF.Functions.Like(c.Title.ToLower(), s) || (c.Username != null && EF.Functions.Like(c.Username.ToLower(), s)));
        }

        var rows = await query.OrderByDescending(c => c.CanSend).ThenBy(c => c.Title).Take(2000).ToListAsync(ct);
        var set = added.ToHashSet();

        // Какие дополнительные аккаунты видят эти чаты и могут в них писать.
        var extras = campaign.ExtraAccountIds.ToList();
        var names = await AccountNamesAsync(extras, ct);
        var peers = rows.Select(c => c.PeerId).ToList();
        var reachable = extras.Count == 0
            ? []
            : (await db.TelegramChats.AsNoTracking().Where(c => extras.Contains(c.AccountId) && c.CanSend && peers.Contains(c.PeerId))
                .Select(c => new { c.AccountId, c.PeerId }).ToListAsync(ct)).Select(c => (c.AccountId, c.PeerId)).ToHashSet();
        return rows.Select(c => new CampaignChat(c.Id, c.PeerId, c.Title, c.Username, c.Type.ToString(), c.CanSend, set.Contains(c.PeerId),
            c.CanSend ? null : c.CannotSendReason ?? "аккаунт не может писать в этот чат",
            extras.Where(a => !reachable.Contains((a, c.PeerId))).Select(a => names.GetValueOrDefault(a) ?? "—").ToList())).ToList();
    }

    /// <summary>
    /// Обновить чаты из Telegram: основного аккаунта (для выбора получателей) и дополнительных (видят ли они выбранные чаты). Дополнительный
    /// аккаунт не подключён — его чаты остаются прежними (предпросмотр об этом предупредит). Возвращает число чатов основного аккаунта.
    /// </summary>
    public async Task<int> SyncChatsAsync(Guid campaignId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(campaignId, ct);
        var count = await TelegramChatSync.SyncAsync(db, telegram, campaign.AccountId, clock.GetUtcNow(), ct);
        foreach (var extra in campaign.ExtraAccountIds)
        {
            try
            {
                await TelegramChatSync.SyncAsync(db, telegram, extra, clock.GetUtcNow(), ct);
            }
            catch (TelegramException)
            {
                // аккаунт не подключён или Telegram недоступен — чаты основного уже обновлены
            }
        }

        if (Editable.Contains(campaign.Status))
        {
            await SyncExtraRecipientsAsync(campaign, ct);
        }

        return count;
    }

    /// <summary>Отчёты пользователя (сформированные консультантом) — можно приложить к рассылке файлом.</summary>
    public async Task<IReadOnlyList<UserReport>> ReportsAsync(Guid userId, CancellationToken ct = default) =>
        await db.AiReports.AsNoTracking().Where(r => r.UserId == userId).OrderByDescending(r => r.CreatedAt).Take(50)
            .Select(r => new UserReport(r.Id, r.Title, r.CreatedAt)).ToListAsync(ct);

    // ---------- Рассылки ----------

    public async Task<IReadOnlyList<CampaignListItem>> ListAsync(string? status, CancellationToken ct = default)
    {
        var query = db.TelegramCampaigns.AsNoTracking();
        if (Enum.TryParse<TelegramCampaignStatus>(status, true, out var s))
        {
            query = query.Where(c => c.Status == s);
        }

        var rows = await query.OrderByDescending(c => c.CreatedAt).Take(300)
            .Select(c => new
            {
                c.Id, c.Name, c.AccountId, Account = c.Account!.Name, c.Status, c.ScheduledAt, c.CreatedAt, c.StartedAt, c.FinishedAt, c.CreatedById,
                Preview = c.Text == null ? null : c.Text.Substring(0, Math.Min(c.Text.Length, 160)),
                Files = c.Attachments.Count,
                c.ExtraAccountIds,
            })
            .ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var counts = await CountsAsync(ids, ct);
        var users = await UserNamesAsync(rows.Select(r => r.CreatedById), ct);
        var accounts = await AccountRowsAsync(rows.SelectMany(r => r.ExtraAccountIds.Prepend(r.AccountId)), ct);
        // Выбранные чаты — строки основного аккаунта (counts — все отправки).
        var chats = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => ids.Contains(r.CampaignId) && r.AccountId == r.Campaign!.AccountId)
            .GroupBy(r => r.CampaignId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return rows.Select(r => new CampaignListItem(r.Id, r.Name, r.AccountId, r.Account, r.Status.ToString(), r.ScheduledAt, r.CreatedAt, r.StartedAt,
            r.FinishedAt, users.GetValueOrDefault(r.CreatedById), counts.GetValueOrDefault(r.Id) ?? new CampaignCounts(0, 0, 0, 0, 0, 0), r.Preview, r.Files,
            AccountRefs(r.AccountId, r.ExtraAccountIds, accounts), chats.GetValueOrDefault(r.Id))).ToList();
    }

    /// <summary>Файл рассылки (как он был отправлен) — скачать.</summary>
    public async Task<CampaignFile> AttachmentAsync(Guid id, Guid attachmentId, CancellationToken ct = default)
    {
        var a = await db.TelegramCampaignAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attachmentId && x.CampaignId == id, ct)
                ?? throw new KeyNotFoundException();
        using var buffer = new MemoryStream();
        await storage.DownloadAsync(a.ObjectKey, buffer, ct);
        return new CampaignFile(a.FileName, a.ContentType, buffer.ToArray());
    }

    /// <summary>
    /// Повторить как новую: черновик с тем же текстом, файлами (копии — у каждой рассылки свои) и получателями, которым ещё можно писать.
    /// Отправленную рассылку не изменить — Telegram не правит у получателей уже доставленное.
    /// </summary>
    public async Task<CampaignView> DuplicateAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var source = await db.TelegramCampaigns.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new KeyNotFoundException();
        // Дополнительные аккаунты — те, что ещё работают для продаж (номер могли отдать другому подразделению).
        var sourceExtras = source.ExtraAccountIds.ToList();
        var serving = await db.AccountsServing(TelegramDepartments.Sales).Where(a => sourceExtras.Contains(a.Id)).Select(a => a.Id).ToListAsync(ct);
        var copy = new TelegramCampaign
        {
            AccountId = source.AccountId,
            ExtraAccountIds = sourceExtras.Where(serving.Contains).ToList(),
            Name = (source.Name.Length > 190 ? source.Name[..190] : source.Name) + " (копия)",
            Description = source.Description,
            Text = source.Text,
            Formatted = source.Formatted,
            DelaySeconds = source.DelaySeconds,
            TimeZone = source.TimeZone,
            CreatedById = userId,
        };
        db.TelegramCampaigns.Add(copy);
        await db.SaveChangesAsync(ct);

        var attachments = await db.TelegramCampaignAttachments.AsNoTracking().Where(a => a.CampaignId == id).OrderBy(a => a.Position).ToListAsync(ct);
        foreach (var a in attachments)
        {
            using var buffer = new MemoryStream();
            await storage.DownloadAsync(a.ObjectKey, buffer, ct);
            await StoreAsync(copy, a.Kind, a.FileName, a.ContentType, buffer.ToArray(), a.ReportId, userId, ct);
        }

        // Получатели — чаты основного аккаунта; строки дополнительных аккаунтов создаются заново (по их нынешним чатам), без дублей.
        var chatIds = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == id && r.AccountId == source.AccountId)
            .OrderBy(r => r.CreatedAt).Select(r => r.ChatId).ToListAsync(ct);
        await AddRecipientsAsync(copy.Id, chatIds, ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.duplicated", nameof(TelegramCampaign), copy.Id.ToString(), new { from = id }, ct);
        return await GetAsync(copy.Id, ct);
    }

    public async Task<CampaignView> GetAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.TelegramCampaigns.AsNoTracking().Include(x => x.Account).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new KeyNotFoundException();
        var attachments = await db.TelegramCampaignAttachments.AsNoTracking().Where(a => a.CampaignId == id).OrderBy(a => a.Position)
            .Select(a => new CampaignAttachmentView(a.Id, a.Kind, a.FileName, a.ContentType, a.SizeBytes, a.ReportId)).ToListAsync(ct);
        var primary = c.AccountId;
        var rows = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == id).OrderBy(r => r.CreatedAt)
            .Take(MaxRecipients * (1 + MaxExtraAccounts))
            .Select(r => new CampaignRecipientView(r.Id, r.ChatId, r.PeerId, r.Title, r.Username, r.Type.ToString(), r.Status.ToString(), r.Attempts,
                r.NextAttemptAt, r.SentAt, r.Error, r.AccountId)).ToListAsync(ct);
        // Получатель за получателем в порядке выбора: строки одного чата с разных аккаунтов — рядом, основной аккаунт первым.
        var order = new Dictionary<long, int>();
        foreach (var r in rows.Where(r => r.AccountId == primary).Concat(rows))
        {
            order.TryAdd(r.PeerId, order.Count);
        }

        var recipients = rows.OrderBy(r => order[r.PeerId]).ThenBy(r => r.AccountId == primary ? 0 : 1).ToList();
        var users = await UserNamesAsync([c.CreatedById], ct);
        var accounts = await AccountRowsAsync(c.ExtraAccountIds.Prepend(c.AccountId), ct);
        return new CampaignView(c.Id, c.AccountId, c.Account?.Name ?? "—", c.Account?.Status.ToString() ?? "—", c.Name, c.Description, c.Status.ToString(), c.Text,
            c.Formatted, c.ScheduledAt, c.TimeZone, c.DelaySeconds, c.CreatedAt, c.StartedAt, c.FinishedAt, c.LastError, users.GetValueOrDefault(c.CreatedById),
            Count(recipients.Select(r => r.Status)), attachments, recipients, c.ExtraAccountIds, AccountRefs(c.AccountId, c.ExtraAccountIds, accounts),
            recipients.Count(r => r.AccountId == primary));
    }

    public async Task<CampaignView> CreateAsync(CampaignInput input, Guid userId, CancellationToken ct = default)
    {
        if (!await db.ServesAsync(input.AccountId, TelegramDepartments.Sales, ct))
        {
            throw new TelegramException("Выберите аккаунт Telegram продаж.", TelegramErrorKind.Config);
        }

        var campaign = new TelegramCampaign
        {
            AccountId = input.AccountId, Name = "—", CreatedById = userId,
            ExtraAccountIds = await ExtraAccountsAsync(input.AccountId, input.ExtraAccountIds ?? [], [], ct),
        };
        Apply(campaign, input);
        db.TelegramCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.created", nameof(TelegramCampaign), campaign.Id.ToString(),
            new { campaign.Name, campaign.AccountId, campaign.ExtraAccountIds }, ct);
        return await GetAsync(campaign.Id, ct);
    }

    /// <summary>
    /// Изменить черновик (или запланированную, пока не началась). Смена основного аккаунта: остаются получатели, которых новый основной
    /// видит и может им писать (тот же чат в его диалогах), остальные убираются — у другого аккаунта другие чаты. Смена дополнительных
    /// аккаунтов пересобирает их строки получателей.
    /// </summary>
    public async Task<CampaignView> UpdateAsync(Guid id, CampaignInput input, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        var primaryChanged = campaign.AccountId != input.AccountId;
        if (primaryChanged && !await db.ServesAsync(input.AccountId, TelegramDepartments.Sales, ct))
        {
            throw new TelegramException("Выберите аккаунт Telegram продаж.", TelegramErrorKind.Config);
        }

        // null — прежний выбор (без нового основного, если он был среди дополнительных).
        var extras = input.ExtraAccountIds is null
            ? campaign.ExtraAccountIds.Where(a => a != input.AccountId).ToList()
            : await ExtraAccountsAsync(input.AccountId, input.ExtraAccountIds, campaign.ExtraAccountIds, ct);
        var extrasChanged = !extras.SequenceEqual(campaign.ExtraAccountIds);

        Apply(campaign, input);
        if (primaryChanged)
        {
            await MovePrimaryAsync(campaign, input.AccountId, ct);
        }

        if (extrasChanged)
        {
            campaign.ExtraAccountIds = extras;
        }

        if (campaign.Status == TelegramCampaignStatus.Scheduled && campaign.ScheduledAt is null)
        {
            campaign.Status = TelegramCampaignStatus.Draft;
        }

        campaign.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        if (primaryChanged || extrasChanged)
        {
            await SyncExtraRecipientsAsync(campaign, ct);
        }

        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.updated", nameof(TelegramCampaign), id.ToString(),
            primaryChanged || extrasChanged ? new { campaign.Name, campaign.AccountId, campaign.ExtraAccountIds } : (object)new { campaign.Name }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Дополнительные аккаунты из формы: без основного, без повторов, не больше MaxExtraAccounts; каждый новый должен работать для продаж
    /// (уже выбранный, который отдали другому подразделению, правке текста не мешает — запуск попросит снять галочку). Порядок — как
    /// выбрал пользователь.
    /// </summary>
    private async Task<List<Guid>> ExtraAccountsAsync(Guid primary, IReadOnlyList<Guid> requested, IReadOnlyList<Guid> current, CancellationToken ct)
    {
        var list = requested.Where(a => a != primary && a != Guid.Empty).Distinct().ToList();
        if (list.Count > MaxExtraAccounts)
        {
            throw new TelegramException($"Не больше {MaxExtraAccounts + 1} аккаунтов в одной рассылке.", TelegramErrorKind.Config);
        }

        var added = list.Except(current).ToList();
        if (added.Count > 0
            && await db.AccountsServing(TelegramDepartments.Sales).CountAsync(a => added.Contains(a.Id), ct) != added.Count)
        {
            throw new TelegramException("Выберите аккаунты Telegram продаж.", TelegramErrorKind.Config);
        }

        return list;
    }

    /// <summary>
    /// Новый основной аккаунт: получатели переносятся на его чаты (тот же PeerId, куда он может писать); остальные убираются. Строки
    /// дополнительных аккаунтов пересоберёт SyncExtraRecipientsAsync.
    /// </summary>
    private async Task MovePrimaryAsync(TelegramCampaign campaign, Guid accountId, CancellationToken ct)
    {
        var peers = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == campaign.Id && r.AccountId == campaign.AccountId)
            .OrderBy(r => r.CreatedAt).Select(r => r.PeerId).ToListAsync(ct);
        await db.TelegramCampaignRecipients.Where(r => r.CampaignId == campaign.Id).ExecuteDeleteAsync(ct);
        campaign.AccountId = accountId;
        if (peers.Count == 0)
        {
            return;
        }

        var chats = await db.TelegramChats.AsNoTracking().Where(c => c.AccountId == accountId && c.CanSend && peers.Contains(c.PeerId))
            .ToDictionaryAsync(c => c.PeerId, ct);
        foreach (var peer in peers)
        {
            if (chats.TryGetValue(peer, out var chat))
            {
                db.TelegramCampaignRecipients.Add(RecipientOf(campaign.Id, chat));
            }
        }
    }

    private void Apply(TelegramCampaign campaign, CampaignInput input)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new TelegramException("Укажите название рассылки.", TelegramErrorKind.Config);
        }

        var text = input.Text?.Trim();
        if (text is { Length: > TelegramRules.MaxMessageLength })
        {
            throw new TelegramException($"Текст длиннее {TelegramRules.MaxMessageLength} символов — столько Telegram не примет одним сообщением.", TelegramErrorKind.Config);
        }

        if (input.ScheduledAt is { } at && at < clock.GetUtcNow().AddMinutes(-1))
        {
            throw new TelegramException("Время отправки уже прошло.", TelegramErrorKind.Config);
        }

        campaign.Name = name.Length > 200 ? name[..200] : name;
        campaign.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim()[..Math.Min(2000, input.Description.Trim().Length)];
        campaign.Text = string.IsNullOrEmpty(text) ? null : text;
        campaign.Formatted = input.Formatted;
        campaign.ScheduledAt = input.ScheduledAt;
        campaign.DelaySeconds = Math.Clamp(input.DelaySeconds, 2, 600);
    }

    public async Task DeleteAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        if (campaign.Status is TelegramCampaignStatus.Queued or TelegramCampaignStatus.Sending)
        {
            throw new TelegramException("Рассылка идёт — сначала отмените её.", TelegramErrorKind.Config);
        }

        if (await db.TelegramCampaignRecipients.AnyAsync(r => r.CampaignId == id && r.Status == TelegramRecipientStatus.Sent, ct))
        {
            throw new TelegramException("Рассылка уже отправлялась — её журнал сохраняется. Удалить можно только неотправленную.", TelegramErrorKind.Config);
        }

        var keys = await db.TelegramCampaignAttachments.AsNoTracking().Where(a => a.CampaignId == id).Select(a => a.ObjectKey).ToListAsync(ct);
        db.TelegramCampaigns.Remove(campaign);
        await db.SaveChangesAsync(ct);
        foreach (var key in keys)
        {
            await storage.DeleteAsync(key, ct);
        }

        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.deleted", nameof(TelegramCampaign), id.ToString(), new { campaign.Name }, ct);
    }

    // ---------- Получатели ----------

    /// <summary>
    /// Добавить чаты: только чаты основного аккаунта рассылки, куда он может писать; повторно один чат не добавляется. Дополнительным
    /// аккаунтам — строки тех же чатов (SyncExtraRecipientsAsync).
    /// </summary>
    public async Task<RecipientsResult> AddRecipientsAsync(Guid id, IReadOnlyList<Guid> chatIds, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        var ids = chatIds.Distinct().ToList();
        var chats = await db.TelegramChats.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        var existing = (await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == id && r.AccountId == campaign.AccountId)
            .Select(r => r.PeerId).ToListAsync(ct)).ToHashSet();
        var skipped = new List<SkippedRecipient>();
        var added = 0;
        foreach (var chatId in ids)
        {
            var chat = chats.FirstOrDefault(c => c.Id == chatId);
            if (chat is null || chat.AccountId != campaign.AccountId)
            {
                skipped.Add(new SkippedRecipient(chat?.Title ?? chatId.ToString(), "чат не принадлежит аккаунту рассылки"));
                continue;
            }

            if (!chat.CanSend)
            {
                skipped.Add(new SkippedRecipient(chat.Title, "аккаунт не может писать в этот чат"));
                continue;
            }

            if (!existing.Add(chat.PeerId))
            {
                skipped.Add(new SkippedRecipient(chat.Title, "уже в списке"));
                continue;
            }

            if (existing.Count > MaxRecipients)
            {
                skipped.Add(new SkippedRecipient(chat.Title, $"больше {MaxRecipients} получателей в одной рассылке"));
                continue;
            }

            db.TelegramCampaignRecipients.Add(RecipientOf(id, chat));
            added++;
        }

        await db.SaveChangesAsync(ct);
        if (added > 0)
        {
            await SyncExtraRecipientsAsync(campaign, ct);
        }

        return new RecipientsResult(added, skipped);
    }

    /// <summary>Убрать получателя — этот чат со всех аккаунтов рассылки.</summary>
    public async Task RemoveRecipientAsync(Guid id, Guid recipientId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        var peer = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.Id == recipientId && r.CampaignId == id)
            .Select(r => (long?)r.PeerId).FirstOrDefaultAsync(ct);
        if (peer is not null)
        {
            await db.TelegramCampaignRecipients.Where(r => r.CampaignId == id && r.PeerId == peer).ExecuteDeleteAsync(ct);
        }
    }

    private static TelegramCampaignRecipient RecipientOf(Guid campaignId, TelegramChat chat) => new()
    {
        CampaignId = campaignId,
        AccountId = chat.AccountId,
        ChatId = chat.Id,
        PeerId = chat.PeerId,
        Title = chat.Title,
        Username = chat.Username,
        Type = chat.Type,
    };

    /// <summary>Причина, по которой с дополнительного аккаунта в чат не отправится (видна у строки получателя).</summary>
    internal static string NotVisibleReason(string account) =>
        $"Аккаунт «{account}» не видит этот чат — добавьте аккаунт в группу или напишите человеку с этого аккаунта и обновите чаты.";

    internal static string CannotWriteReason(string account, string? reason) =>
        $"Аккаунт «{account}» не может писать в этот чат: {reason ?? "аккаунт не может писать в этот чат"}.";

    /// <summary>
    /// Строки дополнительных аккаунтов = чаты основного × дополнительные аккаунты (тот же PeerId в диалогах дополнительного аккаунта).
    /// Только пока рассылку можно менять — ничего ещё не отправлено: лишние строки (аккаунт сняли, чат убрали) удаляются, недостающие
    /// создаются, у остальных обновляется, видит ли аккаунт чат. Не видит или не может писать — «Отменено» с причиной: с него этому
    /// получателю не уйдёт, остальные отправки идут. Повторный вызов ничего не дублирует (ключ — рассылка × аккаунт × чат).
    /// </summary>
    private async Task SyncExtraRecipientsAsync(TelegramCampaign campaign, CancellationToken ct)
    {
        var primaryAccount = campaign.AccountId;
        var extras = campaign.ExtraAccountIds.ToList();
        var primary = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == campaign.Id && r.AccountId == primaryAccount)
            .OrderBy(r => r.CreatedAt).ToListAsync(ct);
        var peers = primary.Select(r => r.PeerId).ToList();
        await db.TelegramCampaignRecipients
            .Where(r => r.CampaignId == campaign.Id && r.AccountId != primaryAccount && (!extras.Contains(r.AccountId) || !peers.Contains(r.PeerId)))
            .ExecuteDeleteAsync(ct);
        if (extras.Count == 0 || primary.Count == 0)
        {
            return;
        }

        var names = await AccountNamesAsync(extras, ct);
        var chats = (await db.TelegramChats.AsNoTracking().Where(c => extras.Contains(c.AccountId) && peers.Contains(c.PeerId)).ToListAsync(ct))
            .ToDictionary(c => (c.AccountId, c.PeerId));
        var rows = (await db.TelegramCampaignRecipients.Where(r => r.CampaignId == campaign.Id && r.AccountId != primaryAccount).ToListAsync(ct))
            .ToDictionary(r => (r.AccountId, r.PeerId));
        foreach (var account in extras)
        {
            var name = names.GetValueOrDefault(account) ?? "—";
            foreach (var p in primary)
            {
                var chat = chats.GetValueOrDefault((account, p.PeerId));
                var reason = chat is null ? NotVisibleReason(name) : chat.CanSend ? null : CannotWriteReason(name, chat.CannotSendReason);
                if (!rows.TryGetValue((account, p.PeerId), out var row))
                {
                    row = new TelegramCampaignRecipient { CampaignId = campaign.Id, AccountId = account, PeerId = p.PeerId, Title = p.Title };
                    db.TelegramCampaignRecipients.Add(row);
                }

                row.ChatId = chat?.Id ?? p.ChatId;
                row.Title = chat?.Title ?? p.Title;
                row.Username = chat is null ? p.Username : chat.Username;
                row.Type = chat?.Type ?? p.Type;
                row.Status = reason is null ? TelegramRecipientStatus.Pending : TelegramRecipientStatus.Cancelled;
                row.Error = reason is { Length: > 1000 } ? reason[..1000] : reason;
                row.Attempts = 0;
                row.NextAttemptAt = null;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ClearRecipientsAsync(Guid id, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        await db.TelegramCampaignRecipients.Where(r => r.CampaignId == id).ExecuteDeleteAsync(ct);
    }

    // ---------- Файлы ----------

    public async Task<CampaignAttachmentView> AddFileAsync(Guid id, string fileName, string? contentType, Stream content, long size, Guid userId,
        CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        if (size <= 0 || size > TelegramRules.MaxAttachmentBytes)
        {
            throw new TelegramException($"Файл пустой или больше {TelegramRules.MaxAttachmentBytes / 1024 / 1024} МБ.", TelegramErrorKind.Config);
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        return await StoreAsync(campaign, "file", SafeName(fileName), string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            buffer.ToArray(), null, userId, ct);
    }

    /// <summary>Отчёт консультанта — файлом Excel на момент добавления: дальше рассылка отправляет именно этот снимок.</summary>
    public async Task<CampaignAttachmentView> AddReportAsync(Guid id, Guid reportId, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        var workbook = await reports.WorkbookAsync(userId, reportId, ct)
                       ?? throw new TelegramException("Отчёт не найден среди ваших отчётов.", TelegramErrorKind.Config);
        return await StoreAsync(campaign, "report", workbook.FileName, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            workbook.Content, reportId, userId, ct);
    }

    private async Task<CampaignAttachmentView> StoreAsync(TelegramCampaign campaign, string kind, string fileName, string contentType, byte[] bytes, Guid? reportId,
        Guid userId, CancellationToken ct)
    {
        var count = await db.TelegramCampaignAttachments.CountAsync(a => a.CampaignId == campaign.Id, ct);
        if (count >= MaxAttachments)
        {
            throw new TelegramException($"Не больше {MaxAttachments} файлов в рассылке.", TelegramErrorKind.Config);
        }

        var attachment = new TelegramCampaignAttachment
        {
            CampaignId = campaign.Id,
            Kind = kind,
            FileName = fileName,
            ContentType = contentType.Length > 200 ? "application/octet-stream" : contentType,
            SizeBytes = bytes.LongLength,
            ObjectKey = string.Empty,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            ReportId = reportId,
            Position = count,
        };
        attachment.ObjectKey = $"telegram/campaigns/{campaign.Id:N}/{attachment.Id:N}";
        using (var stream = new MemoryStream(bytes, writable: false))
        {
            await storage.PutAsync(attachment.ObjectKey, stream, bytes.LongLength, attachment.ContentType, ct);
        }

        db.TelegramCampaignAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.attachment_added", nameof(TelegramCampaign), campaign.Id.ToString(),
            new { kind, fileName, attachment.SizeBytes, attachment.Sha256 }, ct);
        return new CampaignAttachmentView(attachment.Id, kind, fileName, attachment.ContentType, attachment.SizeBytes, reportId);
    }

    public async Task RemoveAttachmentAsync(Guid id, Guid attachmentId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        EnsureEditable(campaign);
        var attachment = await db.TelegramCampaignAttachments.FirstOrDefaultAsync(a => a.Id == attachmentId && a.CampaignId == id, ct) ?? throw new KeyNotFoundException();
        db.TelegramCampaignAttachments.Remove(attachment);
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(attachment.ObjectKey, ct);
    }

    // ---------- Проверка, тест, запуск ----------

    public async Task<CampaignPreview> PreviewAsync(Guid id, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        var attachments = await db.TelegramCampaignAttachments.AsNoTracking().Where(a => a.CampaignId == id).ToListAsync(ct);
        var primaryRows = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => r.CampaignId == id && r.AccountId == campaign.AccountId)
            .Select(r => new { r.ChatId, r.PeerId }).ToListAsync(ct);
        var recipients = primaryRows.Select(r => r.ChatId).ToList();
        var peers = primaryRows.Select(r => r.PeerId).ToList();
        var unavailable = await db.TelegramChats.AsNoTracking().CountAsync(c => recipients.Contains(c.Id) && !c.CanSend, ct);
        var warnings = new List<string>();
        var html = campaign.Text is null ? null : campaign.Formatted ? TelegramRules.MarkdownToTelegramHtml(campaign.Text) : TelegramRules.Escape(campaign.Text);
        var caption = attachments.Count == 1 && campaign.Text is { Length: > 0 and <= TelegramRules.MaxCaptionLength };
        if (attachments.Count == 1 && campaign.Text is { Length: > TelegramRules.MaxCaptionLength })
        {
            warnings.Add($"Текст длиннее {TelegramRules.MaxCaptionLength} символов — уйдёт отдельным сообщением перед файлом.");
        }

        if (campaign.Text is null && attachments.Count == 0)
        {
            warnings.Add("Нет ни текста, ни файлов.");
        }

        if (recipients.Count == 0)
        {
            warnings.Add("Не выбраны получатели.");
        }

        if (unavailable > 0)
        {
            warnings.Add($"В {unavailable} чатов аккаунт больше не может писать — им отправка не удастся.");
        }

        // Охват каждого аккаунта: дополнительный отправляет только в чаты, которые он видит и куда может писать.
        var extras = campaign.ExtraAccountIds.ToList();
        var accountRows = await AccountRowsAsync(extras.Prepend(campaign.AccountId), ct);
        var reach = new List<CampaignAccountReach>();
        foreach (var accountId in extras.Prepend(campaign.AccountId))
        {
            var isPrimary = accountId == campaign.AccountId;
            var row = accountRows.GetValueOrDefault(accountId);
            var name = row?.Name ?? "—";
            var missing = isPrimary
                ? unavailable
                : recipients.Count - await db.TelegramChats.AsNoTracking().CountAsync(c => c.AccountId == accountId && c.CanSend && peers.Contains(c.PeerId), ct);
            reach.Add(new CampaignAccountReach(accountId, name, row?.Status.ToString() ?? "—", isPrimary, recipients.Count - missing, missing));
            if (!isPrimary && missing > 0)
            {
                warnings.Add($"Аккаунт «{name}» не видит {missing} из {recipients.Count} получателей — с него им не отправится. Добавьте аккаунт в группы или напишите людям с этого аккаунта и обновите чаты.");
            }

            if (extras.Count > 0 && row?.Status != TelegramAccountStatus.Connected)
            {
                warnings.Add($"Аккаунт «{name}» не подключён — подключите его до отправки или снимите галочку.");
            }
        }

        var minutes = Math.Ceiling(recipients.Count * campaign.DelaySeconds / 60.0);
        if (recipients.Count > 1)
        {
            warnings.Add($"Отправка займёт не меньше ~{minutes} мин (пауза {campaign.DelaySeconds} с между чатами).");
        }

        var parts = (campaign.Text is null ? 0 : caption ? 0 : 1) + attachments.Count;
        return new CampaignPreview(html, parts, caption, warnings, recipients.Count, unavailable, reach);
    }

    /// <summary>Тестовая отправка в один чат аккаунта (например, себе или коллеге) — статусы рассылки не меняются.</summary>
    public async Task<string> TestAsync(Guid id, Guid chatId, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        var chat = await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chatId && c.AccountId == campaign.AccountId, ct)
                   ?? throw new TelegramException("Выберите чат этого аккаунта.", TelegramErrorKind.Config);
        if (!chat.CanSend)
        {
            throw new TelegramException("Аккаунт не может писать в этот чат.", TelegramErrorKind.Permanent);
        }

        var attachments = await LoadAttachmentsAsync(id, ct);
        if (campaign.Text is null && attachments.Count == 0)
        {
            throw new TelegramException("Нечего отправлять: нет ни текста, ни файлов.", TelegramErrorKind.Config);
        }

        await telegram.SendAsync(campaign.AccountId, PeerOf(chat), MessageOf(campaign, attachments), ct);
        await RecordMaterialsAsync(materials, campaign, campaign.AccountId, chat.PeerId, attachments, await ExtractAllAsync(materials, attachments, ct), userId, ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.test_sent", nameof(TelegramCampaign), id.ToString(), new { chat.Title }, ct);
        return chat.Title;
    }

    /// <summary>Запустить: сразу (в очередь) или по расписанию. Проверяется всё, что можно проверить до отправки.</summary>
    public async Task<CampaignView> LaunchAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        if (campaign.Status != TelegramCampaignStatus.Draft && campaign.Status != TelegramCampaignStatus.Scheduled)
        {
            throw new TelegramException("Запустить можно черновик.", TelegramErrorKind.Config);
        }

        var account = await db.TelegramAccounts.AsNoTracking().FirstAsync(a => a.Id == campaign.AccountId, ct);
        if (account.Status != TelegramAccountStatus.Connected)
        {
            throw new TelegramException("Аккаунт Telegram не подключён.", TelegramErrorKind.Config);
        }

        // Дополнительные аккаунты: подключены и всё ещё работают для продаж.
        var extras = campaign.ExtraAccountIds.ToList();
        if (extras.Count > 0)
        {
            var serving = await db.AccountsServing(TelegramDepartments.Sales).AsNoTracking().Where(a => extras.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            var names = await AccountNamesAsync(extras, ct);
            foreach (var extra in extras)
            {
                if (!serving.TryGetValue(extra, out var a))
                {
                    throw new TelegramException($"Аккаунт «{names.GetValueOrDefault(extra) ?? "—"}» больше не работает для продаж — снимите галочку.", TelegramErrorKind.Config);
                }

                if (a.Status != TelegramAccountStatus.Connected)
                {
                    throw new TelegramException($"Аккаунт «{a.Name}» не подключён — подключите его или снимите галочку.", TelegramErrorKind.Config);
                }
            }
        }

        var hasFiles = await db.TelegramCampaignAttachments.AnyAsync(a => a.CampaignId == id, ct);
        if (campaign.Text is null && !hasFiles)
        {
            throw new TelegramException("Нечего отправлять: нет ни текста, ни файлов.", TelegramErrorKind.Config);
        }

        if (!await db.TelegramCampaignRecipients.AnyAsync(r => r.CampaignId == id && r.AccountId == campaign.AccountId, ct))
        {
            throw new TelegramException("Не выбраны получатели.", TelegramErrorKind.Config);
        }

        // Последняя сверка строк дополнительных аккаунтов: чаты могли обновиться после правки получателей. Ничего ещё не отправлено —
        // строки пересобираются без дублей.
        await SyncExtraRecipientsAsync(campaign, ct);

        var now = clock.GetUtcNow();
        campaign.Status = campaign.ScheduledAt is { } at && at > now ? TelegramCampaignStatus.Scheduled : TelegramCampaignStatus.Queued;
        campaign.LastError = null;
        campaign.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.launched", nameof(TelegramCampaign), id.ToString(),
            new { Status = campaign.Status.ToString(), campaign.ScheduledAt }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Пауза: текущая отправка (если идёт) завершается, следующие ждут «Продолжить».</summary>
    public Task<CampaignView> PauseAsync(Guid id, Guid userId, CancellationToken ct = default) =>
        ChangeAsync(id, userId, "paused", [TelegramCampaignStatus.Queued, TelegramCampaignStatus.Sending, TelegramCampaignStatus.Scheduled],
            c => c.Status = TelegramCampaignStatus.Paused, ct);

    public Task<CampaignView> ResumeAsync(Guid id, Guid userId, CancellationToken ct = default) =>
        ChangeAsync(id, userId, "resumed", [TelegramCampaignStatus.Paused], c =>
        {
            c.Status = c.ScheduledAt is { } at && at > clock.GetUtcNow() && c.StartedAt is null ? TelegramCampaignStatus.Scheduled : TelegramCampaignStatus.Queued;
            c.LastError = null;
        }, ct);

    /// <summary>Отменить: ещё не отправленные — «Отменено»; уже отправленные остаются (Telegram не даёт «отозвать» у всех).</summary>
    public async Task<CampaignView> CancelAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var view = await ChangeAsync(id, userId, "cancelled",
            [TelegramCampaignStatus.Draft, TelegramCampaignStatus.Scheduled, TelegramCampaignStatus.Queued, TelegramCampaignStatus.Sending, TelegramCampaignStatus.Paused],
            c =>
            {
                c.Status = TelegramCampaignStatus.Cancelled;
                c.FinishedAt = clock.GetUtcNow();
            }, ct);
        await db.TelegramCampaignRecipients.Where(r => r.CampaignId == id && r.Status == TelegramRecipientStatus.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, TelegramRecipientStatus.Cancelled), ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Повторить ошибки: только получатели с ошибкой — снова в очередь; отправленным повторно не уходит.</summary>
    public async Task<CampaignView> RetryFailedAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var campaign = await CampaignAsync(id, ct);
        if (campaign.Status is not (TelegramCampaignStatus.CompletedWithErrors or TelegramCampaignStatus.Failed or TelegramCampaignStatus.Paused))
        {
            throw new TelegramException("Повторить можно завершённую с ошибками или приостановленную рассылку.", TelegramErrorKind.Config);
        }

        var count = await db.TelegramCampaignRecipients.Where(r => r.CampaignId == id && r.Status == TelegramRecipientStatus.Failed)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, TelegramRecipientStatus.Pending).SetProperty(r => r.Attempts, 0)
                .SetProperty(r => r.NextAttemptAt, (DateTimeOffset?)null), ct);
        if (count == 0)
        {
            throw new TelegramException("Ошибочных получателей нет.", TelegramErrorKind.Config);
        }

        campaign.Status = TelegramCampaignStatus.Queued;
        campaign.FinishedAt = null;
        campaign.LastError = null;
        campaign.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign.retry", nameof(TelegramCampaign), id.ToString(), new { count }, ct);
        return await GetAsync(id, ct);
    }

    private async Task<CampaignView> ChangeAsync(Guid id, Guid userId, string action, TelegramCampaignStatus[] from, Action<TelegramCampaign> change,
        CancellationToken ct)
    {
        var campaign = await CampaignAsync(id, ct);
        if (!from.Contains(campaign.Status))
        {
            throw new TelegramException($"Сейчас это недоступно (статус рассылки — {campaign.Status}).", TelegramErrorKind.Config);
        }

        change(campaign);
        campaign.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.campaign." + action, nameof(TelegramCampaign), id.ToString(), null, ct);
        return await GetAsync(id, ct);
    }

    // ---------- Общее с очередью ----------

    internal sealed record LoadedAttachment(TelegramCampaignAttachment Row, byte[] Content);

    internal async Task<IReadOnlyList<LoadedAttachment>> LoadAttachmentsAsync(Guid campaignId, CancellationToken ct)
    {
        var rows = await db.TelegramCampaignAttachments.AsNoTracking().Where(a => a.CampaignId == campaignId).OrderBy(a => a.Position).ToListAsync(ct);
        var result = new List<LoadedAttachment>();
        foreach (var row in rows)
        {
            using var buffer = new MemoryStream();
            await storage.DownloadAsync(row.ObjectKey, buffer, ct);
            var bytes = buffer.ToArray();
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != row.Sha256)
            {
                throw new TelegramException($"Файл «{row.FileName}» в хранилище изменился или повреждён — рассылка его не отправит.", TelegramErrorKind.Permanent);
            }

            result.Add(new LoadedAttachment(row, bytes));
        }

        return result;
    }

    internal static TelegramOutgoing MessageOf(TelegramCampaign campaign, IReadOnlyList<LoadedAttachment> attachments)
    {
        var text = campaign.Text is null ? null : campaign.Formatted ? TelegramRules.MarkdownToTelegramHtml(campaign.Text) : campaign.Text;
        return new TelegramOutgoing(text, campaign.Formatted, attachments.Select(a => new TelegramFile(a.Row.FileName, a.Row.ContentType, a.Content)).ToList());
    }

    internal static TelegramPeerRef PeerOf(TelegramChat chat) => new(chat.PeerId, chat.Type, chat.IsChannelPeer, chat.AccessHash);

    internal static async Task<IReadOnlyDictionary<Guid, string?>> ExtractAllAsync(TelegramMaterialService materials, IReadOnlyList<LoadedAttachment> attachments,
        CancellationToken ct)
    {
        var texts = new Dictionary<Guid, string?>();
        foreach (var a in attachments)
        {
            texts[a.Row.Id] = await materials.ExtractAsync(a.Row.FileName, a.Content, ct);
        }

        return texts;
    }

    /// <summary>
    /// Отправленное в чат — материалы этого чата у аккаунта, который отправил (для ответов агента этого аккаунта в режиме «Только
    /// отправленные данные»).
    /// </summary>
    internal static async Task RecordMaterialsAsync(TelegramMaterialService materials, TelegramCampaign campaign, Guid accountId, long peerId,
        IReadOnlyList<LoadedAttachment> attachments, IReadOnlyDictionary<Guid, string?> texts, Guid? userId, CancellationToken ct)
    {
        if (campaign.Text is { Length: > 0 } text)
        {
            await materials.RecordTextAsync(accountId, peerId, "message", campaign.Name, text, campaign.Id, userId, ct);
        }

        foreach (var a in attachments)
        {
            await materials.RecordAsync(accountId, peerId, a.Row.Kind, a.Row.FileName, a.Row.FileName, a.Row.ObjectKey, a.Row.SizeBytes,
                texts.GetValueOrDefault(a.Row.Id), campaign.Id, userId, ct);
        }
    }

    internal static CampaignCounts Count(IEnumerable<string> statuses)
    {
        var list = statuses.ToList();
        return new CampaignCounts(list.Count, list.Count(s => s == nameof(TelegramRecipientStatus.Pending)), list.Count(s => s == nameof(TelegramRecipientStatus.Sending)),
            list.Count(s => s == nameof(TelegramRecipientStatus.Sent)), list.Count(s => s == nameof(TelegramRecipientStatus.Failed)),
            list.Count(s => s == nameof(TelegramRecipientStatus.Cancelled)));
    }

    private async Task<Dictionary<Guid, CampaignCounts>> CountsAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var rows = await db.TelegramCampaignRecipients.AsNoTracking().Where(r => ids.Contains(r.CampaignId))
            .GroupBy(r => new { r.CampaignId, r.Status }).Select(g => new { g.Key.CampaignId, g.Key.Status, Count = g.Count() }).ToListAsync(ct);
        return rows.GroupBy(r => r.CampaignId).ToDictionary(g => g.Key, g =>
        {
            int Of(TelegramRecipientStatus s) => g.Where(x => x.Status == s).Sum(x => x.Count);
            return new CampaignCounts(g.Sum(x => x.Count), Of(TelegramRecipientStatus.Pending), Of(TelegramRecipientStatus.Sending), Of(TelegramRecipientStatus.Sent),
                Of(TelegramRecipientStatus.Failed), Of(TelegramRecipientStatus.Cancelled));
        });
    }

    private async Task<Dictionary<Guid, string>> AccountNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0
            ? []
            : await db.TelegramAccounts.AsNoTracking().Where(a => list.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name, ct);
    }

    private async Task<Dictionary<Guid, TelegramAccount>> AccountRowsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0 ? [] : await db.TelegramAccounts.AsNoTracking().Where(a => list.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
    }

    /// <summary>Аккаунты рассылки по порядку: основной, затем дополнительные.</summary>
    private static List<CampaignAccountRef> AccountRefs(Guid primary, IEnumerable<Guid> extras, IReadOnlyDictionary<Guid, TelegramAccount> accounts) =>
        extras.Prepend(primary).Select(id => accounts.GetValueOrDefault(id) is { } a
            ? new CampaignAccountRef(id, a.Name, a.Username, a.Status.ToString(), id == primary)
            : new CampaignAccountRef(id, "—", null, "—", id == primary)).ToList();

    private async Task<Dictionary<Guid, string>> UserNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    private async Task<TelegramCampaign> CampaignAsync(Guid id, CancellationToken ct) =>
        await db.TelegramCampaigns.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new KeyNotFoundException();

    private static void EnsureEditable(TelegramCampaign campaign)
    {
        if (!Editable.Contains(campaign.Status))
        {
            throw new TelegramException(Final.Contains(campaign.Status)
                ? "Рассылка завершена — изменить её нельзя. Создайте новую."
                : "Рассылка уже идёт — сначала поставьте на паузу или отмените.", TelegramErrorKind.Config);
        }
    }

    private static string SafeName(string fileName)
    {
        var name = Path.GetFileName(fileName ?? "file").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        return name.Length == 0 ? "file" : name.Length > 200 ? name[^200..] : name;
    }
}
