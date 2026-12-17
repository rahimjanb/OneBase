using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// Проверка готовой продукции: блок задания на выпуск (контролёр качества записывает результаты и решает; производство после доработки
/// отправляет на повторную проверку) и очередь для «Качества». Фото — общие документы снабжения (owner=output-check). Права — в сервисе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production")]
public sealed class ProductionOutputChecksController(ProcurementRequestService requests, ProductionOutputCheckService checks) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    [HttpGet("orders/{id:guid}/output-check")]
    public async Task<OrderOutputCheckView> Order(Guid id, CancellationToken ct) => await checks.OrderAsync(await ContextAsync(ct), id, ct);

    [HttpGet("output-checks")]
    public async Task<PageResult<OutputCheckRow>> List([FromQuery] string? status, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default) =>
        await checks.ListAsync(await ContextAsync(ct), new OutputCheckSearch(status ?? "open", q, page, pageSize), ct);

    [HttpGet("output-checks/counts")]
    public async Task<OutputCheckCounts> Counts(CancellationToken ct) => await checks.CountsAsync(await ContextAsync(ct), ct);

    [HttpPut("output-checks/{id:guid}")]
    public async Task<IActionResult> Save(Guid id, OutputCheckInput input, CancellationToken ct)
    {
        await checks.SaveAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }

    [HttpPost("output-checks/{id:guid}/recheck")]
    public async Task<IActionResult> Recheck(Guid id, OutputRecheckInput input, CancellationToken ct)
    {
        await checks.RecheckAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }
}
