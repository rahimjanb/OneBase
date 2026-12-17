using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// Отходы по цехам: справочник категорий и нормативов с историей изменений и журнал факта смен. Факт смены вносится вместе со сменой
/// (PUT /api/production/shifts/{id}, поле wastes). Права — в сервисе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production/waste")]
public sealed class ProductionWasteController(ProcurementRequestService requests, ProductionWasteService waste) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>Цеха с категориями и историей, кого назначить ответственным, журнал смен за период (по умолчанию — 31 день); exceeded — только превышения.</summary>
    [HttpGet]
    public async Task<WasteDirectory> Directory([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] bool exceeded = false, CancellationToken ct = default) =>
        await waste.DirectoryAsync(await ContextAsync(ct), from, to, exceeded, ct);

    [HttpPost("categories")]
    public async Task<IActionResult> Create(WasteCategoryInput input, CancellationToken ct) =>
        Ok(new { id = await waste.SaveCategoryAsync(await ContextAsync(ct), null, input, ct) });

    [HttpPut("categories/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, WasteCategoryInput input, CancellationToken ct) =>
        Ok(new { id = await waste.SaveCategoryAsync(await ContextAsync(ct), id, input, ct) });
}
