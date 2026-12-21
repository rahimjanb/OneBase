using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Telegram.Outbox;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Audit;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;

namespace OneBase.Application.Recruitment.Kanban;

/// <summary>Отправка обучающих материалов по заявке: статус, ссылка, когда, ошибка; NoLink — ссылки нет ни у вакансии, ни в настройках.</summary>
public sealed record TrainingDeliveryView(string Status, string? Url, DateTimeOffset? At, DateTimeOffset? SentAt, string? Error, int Attempts, bool NoLink);

/// <summary>
/// Обучающие материалы стажёрам: заявка стала «Стажёром» — кандидату в Telegram уходит ссылка (у вакансии своя или общая из настроек подбора).
/// Одна запись на заявку: повторно при обновлении карточки, перезапуске или повторном переходе не уходит — только кнопкой «Отправить ещё раз».
/// Нет Telegram-диалога — запись «нет канала» (HR видит в карточке и отправит сам), кандидат просил не писать — «запрещено». Круг автоматики
/// (раз в 5 минут) подбирает стажёров, ставших стажёрами после включения (<see cref="RecruitmentSettings.TrainingSince"/>), и обновляет статусы
/// по очереди исходящих; перевод на доске отправляет сразу.
/// </summary>
public sealed class TrainingMaterials(IAppDbContext db, TelegramOutbox outbox, IAuditLogger audit, TimeProvider clock, ILogger<TrainingMaterials> logger)
{
    /// <summary>Ссылка для заявки: у вакансии своя, иначе общая; null — не настроена.</summary>
    public async Task<string?> UrlAsync(Guid vacancyId, CancellationToken ct)
    {
        var own = await db.Vacancies.AsNoTracking().Where(v => v.Id == vacancyId).Select(v => v.TrainingUrl).FirstOrDefaultAsync(ct);
        return !string.IsNullOrWhiteSpace(own) ? own : await db.RecruitmentSettings.AsNoTracking().Select(s => s.TrainingUrl).FirstOrDefaultAsync(ct) is { Length: > 0 } url ? url : null;
    }

    public async Task<TrainingDeliveryView> ViewAsync(Guid applicationId, Guid vacancyId, CancellationToken ct)
    {
        var row = await db.CandidateTrainingDeliveries.AsNoTracking().FirstOrDefaultAsync(d => d.ApplicationId == applicationId, ct);
        var url = row?.Url ?? await UrlAsync(vacancyId, ct);
        return row is null
            ? new TrainingDeliveryView("none", url, null, null, null, 0, url is null)
            : new TrainingDeliveryView(row.Status, row.Url, row.UpdatedAt ?? row.CreatedAt, row.SentAt, row.Error, row.Attempts, false);
    }

    /// <summary>
    /// Отправить по заявке. Автоматически (actorId null, resend false) — только стажёру и только один раз; вручную (resend) — ещё раз, тоже в
    /// стажировке или после неё. Возвращает итог (не отправлено — со статусом и причиной).
    /// </summary>
    public async Task<TrainingDeliveryView> SendAsync(Guid applicationId, Guid? actorId, bool resend, CancellationToken ct)
    {
        var app = await db.CandidateApplications.AsNoTracking().Include(a => a.Vacancy).Include(a => a.Candidate).FirstOrDefaultAsync(a => a.Id == applicationId, ct)
                  ?? throw new Field.FieldNotFoundException("Заявка не найдена.");
        var row = await db.CandidateTrainingDeliveries.FirstOrDefaultAsync(d => d.ApplicationId == applicationId, ct);
        if (row is not null && !resend || app.Stage != ApplicationStage.Internship && !(resend && app.Stage == ApplicationStage.Hired))
        {
            return await ViewAsync(applicationId, app.VacancyId, ct); // уже отправляли или не стажёр — ничего не делаем
        }

        if (await UrlAsync(app.VacancyId, ct) is not { } url)
        {
            return new TrainingDeliveryView("none", null, null, null, null, row?.Attempts ?? 0, true);
        }

        var now = clock.GetUtcNow();
        var candidate = app.Candidate!;
        var conversation = await db.TelegramConversations.AsNoTracking()
            .Where(c => c.Department == TelegramDepartments.Hr && c.ChatType == TelegramChatType.Private && c.RelatedType == RecruitmentService.CandidateRelation
                        && c.RelatedId == candidate.Id && c.Status == TelegramConversationStatus.Active)
            .OrderByDescending(c => c.LastMessageAt).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            row = new CandidateTrainingDelivery { ApplicationId = app.Id, CandidateId = candidate.Id, Url = url, Status = TrainingDeliveryStatuses.Queued, CreatedAt = now };
            db.CandidateTrainingDeliveries.Add(row);
        }
        else
        {
            row.Attempts++;
            row.Url = url;
            row.UpdatedAt = now;
        }

        row.ActorId = actorId;
        row.Error = null;
        row.SentAt = null;
        row.ConversationId = conversation?.Id;
        row.OutgoingMessageId = null;
        if (candidate.DoNotContact)
        {
            (row.Status, row.Error) = (TrainingDeliveryStatuses.Blocked, "Кандидат попросил больше не писать.");
        }
        else if (conversation is null)
        {
            (row.Status, row.Error) = (TrainingDeliveryStatuses.NoChannel, "У кандидата нет диалога в Telegram HR — отправьте ссылку сами.");
        }
        else
        {
            var settings = await db.RecruitmentSettings.AsNoTracking().FirstOrDefaultAsync(ct);
            var text = RecruiterTexts.Training(CandidateLanguages.Of(candidate.Language, candidate.PreferredScript) ?? CandidateLang.Ru,
                CandidateNames.FirstName(candidate.FullName), app.Vacancy?.Title ?? "вакансия", url, settings?.TrainingMessage);
            var outgoing = await outbox.EnqueueAsync(new OutboxRequest(conversation.AccountId, conversation.PeerId, conversation.Id, TelegramDepartments.Hr, "training",
                text, $"training:{app.Id:N}:{row.Attempts}", actorId is null ? "system" : "user", actorId, RelatedType: "application", RelatedId: app.Id), ct);
            row.OutgoingMessageId = outgoing.Id;
            (row.Status, row.Error) = outgoing.Status switch
            {
                TelegramOutboxStatus.Sent => (TrainingDeliveryStatuses.Sent, (string?)null),
                TelegramOutboxStatus.Cancelled or TelegramOutboxStatus.Failed => (TrainingDeliveryStatuses.Failed, outgoing.Error ?? "Сообщение не отправлено."),
                _ => (TrainingDeliveryStatuses.Queued, (string?)null),
            };
            row.SentAt = outgoing.Status == TelegramOutboxStatus.Sent ? outgoing.SentAt ?? now : null;
        }

        var trainingEvent = new ApplicationEvent
        {
            ApplicationId = app.Id, FromStage = app.Stage, ToStage = app.Stage, ActorId = actorId, At = now,
            Source = actorId is null ? StageSources.System : StageSources.Hr,
            Comment = row.Status is TrainingDeliveryStatuses.Queued or TrainingDeliveryStatuses.Sent
                ? $"Стажёру отправлена ссылка на обучающие материалы: {url}"
                : $"Ссылка на обучающие материалы не отправлена: {row.Error}",
        };
        db.ApplicationEvents.Add(trainingEvent);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (row.Attempts == 1)
        {
            // Одновременно отправил круг автоматики (одна запись на заявку, сообщение — по тому же ключу очереди): второй раз не пишем.
            db.CandidateTrainingDeliveries.Entry(row).State = EntityState.Detached;
            db.ApplicationEvents.Entry(trainingEvent).State = EntityState.Detached;
            return await ViewAsync(app.Id, app.VacancyId, ct);
        }

        await audit.LogAsync(actorId is null ? ActorType.System : ActorType.User, actorId?.ToString() ?? "recruitment", "recruitment.training.sent",
            nameof(CandidateApplication), app.Id.ToString(), new { url, row.Status, row.Attempts }, ct);
        if (row.Status is TrainingDeliveryStatuses.NoChannel or TrainingDeliveryStatuses.Failed)
        {
            await KanbanAutomation.NotifyOwnerAsync(db, app.Id, $"Стажёру {candidate.FullName} не отправлены обучающие материалы", row.Error, now, ct);
            await db.SaveChangesAsync(ct);
        }

        return await ViewAsync(app.Id, app.VacancyId, ct);
    }

    /// <summary>Круг автоматики: новым стажёрам — ссылка; статусы «в очереди» — по очереди исходящих. Возвращает, скольким отправлено.</summary>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var settings = await db.RecruitmentSettings.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            return 0;
        }

        if (settings.TrainingSince is null)
        {
            settings.TrainingSince = now; // включили — с этой минуты; тем, кто стажируется давно, задним числом не пишем
            await db.SaveChangesAsync(ct);
        }

        foreach (var queued in await db.CandidateTrainingDeliveries.Where(d => d.Status == TrainingDeliveryStatuses.Queued && d.OutgoingMessageId != null).Take(100).ToListAsync(ct))
        {
            var outgoing = await db.TelegramOutgoingMessages.AsNoTracking().Where(m => m.Id == queued.OutgoingMessageId)
                .Select(m => new { m.Status, m.SentAt, m.Error }).FirstOrDefaultAsync(ct);
            if (outgoing is null || outgoing.Status is TelegramOutboxStatus.Pending or TelegramOutboxStatus.Sending)
            {
                continue;
            }

            if (outgoing.Status == TelegramOutboxStatus.Sent)
            {
                (queued.Status, queued.Error, queued.SentAt) = (TrainingDeliveryStatuses.Sent, null, outgoing.SentAt ?? now);
            }
            else
            {
                (queued.Status, queued.Error, queued.SentAt) = (TrainingDeliveryStatuses.Failed,
                    outgoing.Error ?? (outgoing.Status == TelegramOutboxStatus.Unknown ? "Telegram не подтвердил отправку." : "Сообщение не отправлено."), null);
            }

            queued.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);

        var since = settings.TrainingSince.Value;
        var due = await db.CandidateApplications.AsNoTracking()
            .Where(a => a.Stage == ApplicationStage.Internship && a.StageChangedAt >= since && !db.CandidateTrainingDeliveries.Any(d => d.ApplicationId == a.Id))
            .OrderBy(a => a.StageChangedAt).Select(a => a.Id).Take(50).ToListAsync(ct);
        var sent = 0;
        foreach (var id in due)
        {
            try
            {
                var result = await SendAsync(id, null, false, ct);
                sent += result.Status is TrainingDeliveryStatuses.Queued or TrainingDeliveryStatuses.Sent ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Подбор: обучающие материалы стажёру по заявке {Application} не отправлены", id);
            }
        }

        return sent;
    }
}
