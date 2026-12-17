using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// Альтернативное сырьё: блок технологической карты (технолог добавляет, меняет, отключает) и замена сырья в задании на выпуск (мастер
/// предлагает, технолог или начальник производства подтверждает или отклоняет; автор отзывает). Права — в сервисе, по токену и базе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production")]
public sealed class ProductionAlternativesController(ProcurementRequestService requests, ProductionAlternativeService alternatives) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    [HttpGet("recipes/{id:guid}/alternatives")]
    public async Task<RecipeAlternativesView> Recipe(Guid id, CancellationToken ct) => await alternatives.RecipeAsync(await ContextAsync(ct), id, ct);

    [HttpPost("recipes/{id:guid}/alternatives")]
    public async Task<object> Add(Guid id, RecipeAlternativeInput input, CancellationToken ct) =>
        new { id = await alternatives.SaveAsync(await ContextAsync(ct), id, null, input, ct) };

    [HttpPut("recipes/{id:guid}/alternatives/{alternativeId:guid}")]
    public async Task<object> Update(Guid id, Guid alternativeId, RecipeAlternativeInput input, CancellationToken ct) =>
        new { id = await alternatives.SaveAsync(await ContextAsync(ct), id, alternativeId, input, ct) };

    [HttpGet("orders/{id:guid}/substitutions")]
    public async Task<OrderSubstitutionsView> Order(Guid id, CancellationToken ct) => await alternatives.OrderAsync(await ContextAsync(ct), id, ct);

    [HttpPost("orders/{id:guid}/substitutions")]
    public async Task<object> Propose(Guid id, SubstitutionInput input, CancellationToken ct) =>
        new { id = await alternatives.ProposeAsync(await ContextAsync(ct), id, input, ct) };

    [HttpPost("orders/{id:guid}/substitutions/{substitutionId:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, Guid substitutionId, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await alternatives.ApproveAsync(await ContextAsync(ct), id, substitutionId, input, ct);
        return NoContent();
    }

    [HttpPost("orders/{id:guid}/substitutions/{substitutionId:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, Guid substitutionId, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await alternatives.RejectAsync(await ContextAsync(ct), id, substitutionId, input, ct);
        return NoContent();
    }

    [HttpPost("orders/{id:guid}/substitutions/{substitutionId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, Guid substitutionId, SubstitutionDecisionInput input, CancellationToken ct)
    {
        await alternatives.CancelAsync(await ContextAsync(ct), id, substitutionId, input, ct);
        return NoContent();
    }
}
