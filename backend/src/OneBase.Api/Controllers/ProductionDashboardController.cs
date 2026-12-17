using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// Показатели производства за неделю: план и факт, цеха, смены, брак, отходы, испарение, сырьё, простои, работники; сравнение с прошлой неделей
/// и по дням. Кто что видит — в сервисе (как у «Смен»).
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production/dashboard")]
public sealed class ProductionDashboardController(ProcurementRequestService requests, ProductionDashboardService dashboard) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>week — любая дата недели (по умолчанию — текущая), workshop — один цех (отдел-цех).</summary>
    [HttpGet]
    public async Task<ProductionWeekDashboard> Get([FromQuery] DateOnly? week, [FromQuery] Guid? workshop, CancellationToken ct) =>
        await dashboard.DashboardAsync(await ContextAsync(ct), week, workshop, ct);
}
