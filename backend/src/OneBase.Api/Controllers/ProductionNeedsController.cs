using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Снабжение → Потребности»: сырьё под утверждённые планы производства на неделю — сколько нужно, по дням, остаток, на приёмке, в пути,
/// заказано, в заявках, недостаток, к какой дате и статус; заявка на закупку из реестра (без повторов), отметка «поставщик отгрузил», журнал
/// строки. Права — в сервисе (снабжение, кладовщик, директор, начальник производства), по токену и базе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production/needs")]
public sealed class ProductionNeedsController(ProcurementRequestService requests, ProductionNeedService needs) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>Реестр недели (по умолчанию — текущей): пересчитывается при открытии; all — и снятые потребности.</summary>
    [HttpGet]
    public async Task<NeedsView> Get([FromQuery] DateOnly? week, [FromQuery] bool all, CancellationToken ct) => await needs.GetAsync(await ContextAsync(ct), week, all, ct);

    [HttpPost("recalculate")]
    public async Task<NeedsView> Recalculate([FromQuery] DateOnly? week, CancellationToken ct) => await needs.GetAsync(await ContextAsync(ct), week, false, ct);

    [HttpGet("{id:guid}/history")]
    public async Task<IReadOnlyList<NeedEventView>> History(Guid id, CancellationToken ct) => await needs.HistoryAsync(await ContextAsync(ct), id, ct);

    /// <summary>Заявка на закупку сырья (черновик) на непокрытое сверх уже заявленного: выбранные строки или все.</summary>
    [HttpPost("request")]
    public async Task<NeedRequestResult> CreateRequest(NeedRequestInput input, CancellationToken ct) => await needs.CreateRequestAsync(await ContextAsync(ct), input, ct);

    /// <summary>Поставщик отгрузил (kind = tender или order) — поставка «в пути»; shipped = false снимает отметку.</summary>
    [HttpPost("deliveries/{kind}/{id:guid}/shipped")]
    public async Task<IActionResult> Shipped(string kind, Guid id, NeedShipInput input, [FromQuery] DateOnly? week, CancellationToken ct)
    {
        await needs.ShipAsync(await ContextAsync(ct), kind, id, input, week, ct);
        return NoContent();
    }
}
