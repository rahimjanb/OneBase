using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Kanban;
using OneBase.Infrastructure.Recruitment;

namespace OneBase.Api.Controllers;

/// <summary>
/// HR → «Подбор» → «Открытые резюме»: поиск по нашей базе кандидатов (резюме, должности, стаж, город и район, навыки, сохранённые, источник) и
/// ручной поиск в базе резюме HH (только поиск — без полных резюме и контактов); «Комментарий» к кандидату и «Сохранённые»; «Первичный звонок
/// пройден» у найденного в HH. Смотреть — «Подбор: просмотр»; искать в HH, сохранять, писать комментарий, отмечать звонок — «Подбор: управление».
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/hr/recruitment")]
public sealed class RecruitmentResumesController(RecruitmentService recruitment, OpenResumesService resumes, KanbanService kanban) : ControllerBase
{
    private Task<RecruitmentContext> ContextAsync(CancellationToken ct) =>
        recruitment.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>«Наша база»: фильтры — слова (q), должность, стаж в месяцах (от, до), город, район, навыки (все), сохранённые, источник; по 30 на странице.</summary>
    [HttpGet("resumes")]
    public async Task<OpenResumePage> Search([FromQuery] string? q, [FromQuery] string? position, [FromQuery] int? minExperience, [FromQuery] int? maxExperience,
        [FromQuery] string? region, [FromQuery] string? district, [FromQuery] string[]? skills, [FromQuery] bool onlySaved = false, [FromQuery] string? source = null,
        [FromQuery] string? sort = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 30, [FromQuery] bool contacts = false, CancellationToken ct = default) =>
        await resumes.SearchAsync(await ContextAsync(ct), new OpenResumeQuery(q, position, minExperience, maxExperience, region, district, skills, onlySaved, source,
            sort ?? "activity", page, pageSize, contacts), ct);

    /// <summary>Подсказки фильтров (города, районы Ташкента, частые навыки, источники, открытые вакансии) и состояние HH.</summary>
    [HttpGet("resumes/options")]
    public async Task<OpenResumeOptions> Options(CancellationToken ct) => await resumes.OptionsAsync(await ContextAsync(ct), ct);

    /// <summary>
    /// «HeadHunter»: ручной поиск в базе резюме HH — одна страница выдачи (один запрос поиска по разрешению и суточному числу OneBase). HH не
    /// подключён, нет услуги, лимит — понятный статус, а не ошибка.
    /// </summary>
    [HttpPost("resumes/hh-search")]
    public async Task<HhManualSearchResult> SearchHh(HhManualSearchInput input, CancellationToken ct) => await resumes.SearchHhAsync(await ContextAsync(ct), input, ct);

    /// <summary>«Сохранить» найденного в HH: в базу OneBase (и к вакансии, если выбрана) и в «Сохранённые». Кандидату ничего не отправляется.</summary>
    [HttpPost("resumes/hh/{prospectId:guid}/save")]
    public async Task<CandidateSavedView> SaveHh(Guid prospectId, HhAddToBaseInput input, CancellationToken ct) =>
        await resumes.SaveHhAsync(await ContextAsync(ct), prospectId, input, ct);

    /// <summary>«Первичный звонок пройден»: в базу (если ещё нет) и заявка на вакансию с источником hh на этапе «Новый» — Kanban «Кандидаты → HeadHunter».</summary>
    [HttpPost("hh-search/prospects/{prospectId:guid}/primary-call")]
    public async Task<HhPrimaryCallResult> PrimaryCall(Guid prospectId, HhPrimaryCallInput input, CancellationToken ct) =>
        await resumes.PrimaryCallAsync(await ContextAsync(ct), prospectId, input, ct);

    [HttpGet("candidates/{id:guid}/comment")]
    public async Task<CandidateCommentView> Comment(Guid id, CancellationToken ct) => await recruitment.CommentAsync(await ContextAsync(ct), id, ct);

    /// <summary>«Комментарий» рекрутеров к кандидату: до 4000 символов, пустой — удалить; кто и когда изменил — в карточке, было и стало — в аудите.</summary>
    [HttpPut("candidates/{id:guid}/comment")]
    public async Task<CandidateCommentView> SaveComment(Guid id, CandidateCommentInput input, CancellationToken ct) =>
        await recruitment.SaveCommentAsync(await ContextAsync(ct), id, input.Text, ct);

    /// <summary>
    /// Лента комментариев сотрудников о кандидате: все — и с доски подбора (с вакансией), и без заявки. Кандидату и AI не уходят. Править и
    /// удалять — PUT/DELETE kanban/comments/{id} (автор или HR с правом «управление»).
    /// </summary>
    [HttpGet("candidates/{id:guid}/comments")]
    public async Task<IReadOnlyList<KanbanCommentView>> Comments(Guid id, CancellationToken ct) => await kanban.CandidateCommentsAsync(await ContextAsync(ct), id, ct);

    /// <summary>Комментарий к кандидату без заявки («Открытые резюме», карточка кандидата): до 4000 символов; пишет любой, кто видит подбор.</summary>
    [HttpPost("candidates/{id:guid}/comments")]
    public async Task<IReadOnlyList<KanbanCommentView>> AddComment(Guid id, KanbanCommentInput input, CancellationToken ct) =>
        await kanban.AddCandidateCommentAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("candidates/{id:guid}/saved")]
    public async Task<CandidateSavedView> Save(Guid id, CancellationToken ct) => await recruitment.SetSavedAsync(await ContextAsync(ct), id, true, ct);

    [HttpDelete("candidates/{id:guid}/saved")]
    public async Task<CandidateSavedView> Unsave(Guid id, CancellationToken ct) => await recruitment.SetSavedAsync(await ContextAsync(ct), id, false, ct);
}
