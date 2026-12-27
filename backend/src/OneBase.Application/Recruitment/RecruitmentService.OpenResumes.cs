using Microsoft.EntityFrameworkCore;
using OneBase.Application.Field;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment;

/// <summary>
/// «Открытые резюме» в карточке кандидата: «Комментарий» рекрутеров (поле Notes — кто и когда изменил, в аудите — было и стало), «Сохранённые»
/// кандидаты (звёздочка) и заявка после первичного звонка кандидату из HH.
/// </summary>
public sealed partial class RecruitmentService
{
    // ---------- Комментарий ----------

    public async Task<CandidateCommentView> CommentAsync(RecruitmentContext ctx, Guid id, CancellationToken ct)
    {
        RequireRead(ctx);
        var c = await db.Candidates.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Notes, x.NotesUpdatedAt, x.NotesUpdatedById }).FirstOrDefaultAsync(ct)
                ?? throw new FieldNotFoundException("Кандидат не найден (возможно, его данные уже удалены).");
        var names = await NamesAsync([c.NotesUpdatedById], ct);
        return new CandidateCommentView(id, c.Notes, c.NotesUpdatedAt, c.NotesUpdatedById is { } by ? names.GetValueOrDefault(by) : null, ctx.CanManage);
    }

    /// <summary>Комментарий рекрутера: пустой — удалить; длиннее 4000 символов — ошибка (не обрезается молча). В аудите — было и стало.</summary>
    public async Task<CandidateCommentView> SaveCommentAsync(RecruitmentContext ctx, Guid id, string? text, CancellationToken ct)
    {
        if (!ctx.CanManage)
        {
            throw new FieldForbiddenException("Комментарий к кандидату пишет HR (право «Подбор персонала: управление»).");
        }

        var after = text?.Trim();
        if (after is { Length: > OpenResumeRules.CommentMax })
        {
            throw new FieldValidationException($"Комментарий — не длиннее {OpenResumeRules.CommentMax} символов.");
        }

        after = string.IsNullOrEmpty(after) ? null : after;
        var candidate = await CandidateRowAsync(id, ct);
        if (after != candidate.Notes)
        {
            var before = candidate.Notes;
            var now = clock.GetUtcNow();
            (candidate.Notes, candidate.NotesUpdatedAt, candidate.NotesUpdatedById, candidate.UpdatedAt) = (after, now, ctx.UserId, now);
            await db.SaveChangesAsync(ct);
            await RefreshRetentionAsync(id, touch: true, ct);
            await AuditAsync(ctx, "recruitment.candidate.comment", nameof(Candidate), id, new { before, after }, ct);
        }

        return await CommentAsync(ctx, id, ct);
    }

    /// <summary>Сотрудник что-то сделал с кандидатом (комментарий в ленте): последняя активность — сейчас, срок хранения пересчитывается.</summary>
    public Task TouchActivityAsync(Guid candidateId, CancellationToken ct) => RefreshRetentionAsync(candidateId, touch: true, ct);

    // ---------- Сохранённые ----------

    /// <summary>«Сохранить» / «Убрать из сохранённых». Повтор ничего не меняет (дата и автор первого сохранения остаются).</summary>
    public async Task<CandidateSavedView> SetSavedAsync(RecruitmentContext ctx, Guid id, bool saved, CancellationToken ct)
    {
        if (!ctx.CanManage)
        {
            throw new FieldForbiddenException("Сохранять кандидатов может HR (право «Подбор персонала: управление»).");
        }

        var candidate = await CandidateRowAsync(id, ct);
        if (saved != (candidate.SavedAt is not null))
        {
            (candidate.SavedAt, candidate.SavedById) = saved ? (clock.GetUtcNow(), ctx.UserId) : ((DateTimeOffset?)null, (Guid?)null);
            await db.SaveChangesAsync(ct);
            await AuditAsync(ctx, saved ? "recruitment.candidate.saved" : "recruitment.candidate.unsaved", nameof(Candidate), id, null, ct);
        }

        var names = await NamesAsync([candidate.SavedById], ct);
        return new CandidateSavedView(id, candidate.SavedAt is not null, candidate.SavedAt, candidate.SavedById is { } by ? names.GetValueOrDefault(by) : null);
    }

    // ---------- Первичный звонок (кандидат из HH) ----------

    /// <summary>
    /// Первичный звонок пройден: заявки на вакансию нет — создаётся (источник hh, этап «Новый», в истории — «Первичный звонок пройден», источник
    /// hr); закрыта отказом или самоотводом — возвращается в «Новый» с тем же комментарием; открыта — не дублируется, в историю добавляется
    /// комментарий (один раз: повтор ничего не меняет). Кандидат уже принят — ошибка.
    /// </summary>
    public async Task<PrimaryCallApplication> PrimaryCallApplicationAsync(RecruitmentContext ctx, Guid candidateId, Guid vacancyId, CancellationToken ct)
    {
        RequireManage(ctx);
        await CandidateRowAsync(candidateId, ct);
        var vacancy = await OpenVacancyAsync(vacancyId, ct);
        var now = clock.GetUtcNow();
        var application = await db.CandidateApplications.FirstOrDefaultAsync(a => a.CandidateId == candidateId && a.VacancyId == vacancyId, ct);
        bool created = false, reopened = false, already = false;
        if (application is null)
        {
            application = new CandidateApplication { CandidateId = candidateId, VacancyId = vacancyId, Source = "hh", StageChangedAt = now, CreatedById = ctx.UserId };
            db.CandidateApplications.Add(application);
            db.ApplicationEvents.Add(new ApplicationEvent
            {
                ApplicationId = application.Id, ToStage = ApplicationStage.New, Comment = OpenResumeRules.PrimaryCallComment, ActorId = ctx.UserId, At = now,
                Source = Kanban.StageSources.Hr,
            });
            created = true;
        }
        else if (application.Stage == ApplicationStage.Hired)
        {
            throw new FieldValidationException($"Кандидат уже принят на вакансию «{vacancy.Title}».");
        }
        else if (RecruitmentRules.IsClosed(application.Stage))
        {
            Stage(application, ApplicationStage.New, OpenResumeRules.PrimaryCallComment, null, ctx.UserId, now, Kanban.StageSources.Hr);
            reopened = true;
        }
        else if (await db.ApplicationEvents.AnyAsync(e => e.ApplicationId == application.Id && e.Comment == OpenResumeRules.PrimaryCallComment, ct))
        {
            already = true;
        }
        else
        {
            db.ApplicationEvents.Add(new ApplicationEvent
            {
                ApplicationId = application.Id, FromStage = application.Stage, ToStage = application.Stage, Comment = OpenResumeRules.PrimaryCallComment,
                ActorId = ctx.UserId, At = now, Source = Kanban.StageSources.Hr,
            });
        }

        if (!already)
        {
            await db.SaveChangesAsync(ct);
            await RefreshRetentionAsync(candidateId, touch: true, ct);
            await AuditAsync(ctx, "recruitment.application.primary_call", nameof(Candidate), candidateId,
                new { application = application.Id, vacancy = vacancy.Code, created, reopened }, ct);
        }

        return new PrimaryCallApplication(application.Id, created, reopened, already, application.Stage.ToString(), application.Source, vacancy.Title);
    }
}
