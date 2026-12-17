using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Hr;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Мой отдел» — руководитель подразделения: люди, должности, руководители, смены, задания, задачи, статистика и кадровые заявки (вакансия,
/// замена, увольнение). Права проверяет MyDepartmentService: не руководитель — 403, чужой отдел — 404.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/my-department")]
public sealed class MyDepartmentController(MyDepartmentService service) : ControllerBase
{
    private Task<MyDepartmentContext> ContextAsync(CancellationToken ct) =>
        service.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>Отдел целиком (по умолчанию — первый из своих по названию).</summary>
    [HttpGet]
    public async Task<MyDepartmentView> View([FromQuery] Guid? department, CancellationToken ct) =>
        await service.ViewAsync(await ContextAsync(ct), department, ct);

    [HttpPost("{departmentId:guid}/dismissals")]
    public async Task<MyDepartmentRequest> Dismissal(Guid departmentId, DismissalInput input, CancellationToken ct) =>
        await service.CreateDismissalAsync(await ContextAsync(ct), departmentId, input, ct);

    [HttpPost("{departmentId:guid}/replacements")]
    public async Task<MyDepartmentRequest> Replacement(Guid departmentId, ReplacementInput input, CancellationToken ct) =>
        await service.CreateReplacementAsync(await ContextAsync(ct), departmentId, input, ct);

    [HttpPost("dismissals/{id:guid}/cancel")]
    public async Task<MyDepartmentRequest> CancelDismissal(Guid id, CancellationToken ct) =>
        await service.CancelDismissalAsync(await ContextAsync(ct), id, ct);

    [HttpPost("vacancies/{id:guid}/status")]
    public async Task<MyDepartmentVacancy> VacancyStatus(Guid id, HeadVacancyStatusInput input, CancellationToken ct) =>
        await service.SetVacancyStatusAsync(await ContextAsync(ct), id, input, ct);
}

/// <summary>HR → «Заявки на увольнение»: HR берёт в работу, согласует или отклоняет; руководители видят заявки своих отделов.</summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/hr/dismissals")]
public sealed class HrDismissalsController(MyDepartmentService service) : ControllerBase
{
    private Task<MyDepartmentContext> ContextAsync(CancellationToken ct) =>
        service.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    [HttpGet]
    public async Task<DismissalList> List([FromQuery] string? status, CancellationToken ct) =>
        await service.DismissalsAsync(await ContextAsync(ct), status, ct);

    [HttpPost("{id:guid}/review")]
    public async Task<DismissalRow> Review(Guid id, CancellationToken ct) => await service.ReviewDismissalAsync(await ContextAsync(ct), id, ct);

    [HttpPost("{id:guid}/approve")]
    public async Task<DismissalRow> Approve(Guid id, DismissalDecisionInput input, CancellationToken ct) =>
        await service.DecideDismissalAsync(await ContextAsync(ct), id, true, input, ct);

    [HttpPost("{id:guid}/reject")]
    public async Task<DismissalRow> Reject(Guid id, DismissalDecisionInput input, CancellationToken ct) =>
        await service.DecideDismissalAsync(await ContextAsync(ct), id, false, input, ct);
}
