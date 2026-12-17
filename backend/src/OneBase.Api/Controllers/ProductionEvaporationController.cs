using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// Учёт испарения: блок смены (норматив, факт, отклонение, причина, ответственный, подтверждение и история) и список для начальника
/// производства и технологов. Права — в сервисе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production")]
public sealed class ProductionEvaporationController(ProcurementRequestService requests, ProductionEvaporationService evaporation) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    [HttpGet("shifts/{id:guid}/evaporation")]
    public async Task<ShiftEvaporationView> Shift(Guid id, CancellationToken ct) => await evaporation.ShiftAsync(await ContextAsync(ct), id, ct);

    [HttpGet("evaporations")]
    public async Task<EvaporationList> List([FromQuery] string? status, CancellationToken ct) => await evaporation.ListAsync(await ContextAsync(ct), status, ct);

    [HttpPost("evaporations/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, EvaporationDecisionInput input, CancellationToken ct)
    {
        await evaporation.ConfirmAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }

    [HttpPost("evaporations/{id:guid}/return")]
    public async Task<IActionResult> Return(Guid id, EvaporationDecisionInput input, CancellationToken ct)
    {
        await evaporation.ReturnAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }
}
