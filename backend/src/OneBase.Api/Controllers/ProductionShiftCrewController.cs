using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Производство → Смены»: смены цехов за день, открытие смены (цех, задание дня, мастер, работники вручную или автоподбором, явка, замена
/// отсутствующих, подтверждение), состав и простои открытой смены, смена мастера. Ввод результатов, закрытие, утверждение и корректировка —
/// прежние маршруты смен (ProductionController). Права — в сервисе (начальник производства, мастер цеха, мастер смены), по токену и базе.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production/shifts")]
public sealed class ProductionShiftCrewController(ProcurementRequestService requests, ProductionShiftCrewService crew) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    /// <summary>Смены цехов за день (по умолчанию — сегодня): открытые смены, явка, простои, задания дня без смены.</summary>
    [HttpGet("board")]
    public async Task<ShiftBoard> Board([FromQuery] DateOnly? date, CancellationToken ct) => await crew.BoardAsync(await ContextAsync(ct), date, ct);

    /// <summary>Форма открытия смены цеха: задания, время смен, кого назначить мастером, уже открытые смены дня.</summary>
    [HttpGet("open-form")]
    public async Task<ShiftOpenForm> OpenForm([FromQuery] Guid? departmentId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        await crew.OpenFormAsync(await ContextAsync(ct), departmentId, date, ct);

    /// <summary>Кандидаты в состав (цех, дата, номер и время смены или открытая смена) с табелем Verifix, опытом, занятостью; count — сколько подобрать.</summary>
    [HttpGet("candidates")]
    public async Task<ShiftCandidates> Candidates([FromQuery] Guid? departmentId, [FromQuery] DateOnly? date, [FromQuery] int? shiftNo, [FromQuery] DateTimeOffset? startsAt,
        [FromQuery] DateTimeOffset? endsAt, [FromQuery] Guid? orderId, [FromQuery] Guid? shiftId, [FromQuery] string? q, [FromQuery] int? count, CancellationToken ct) =>
        await crew.CandidatesAsync(await ContextAsync(ct), new ShiftCandidateQuery(departmentId, date, shiftNo ?? 1, startsAt, endsAt, orderId, shiftId, q, count), ct);

    [HttpPost("open")]
    public async Task<IActionResult> Open(ShiftOpenInput input, CancellationToken ct) => Ok(new { id = await crew.OpenAsync(await ContextAsync(ct), input, ct) });

    [HttpPost("{id:guid}/crew")]
    public async Task<IActionResult> AddCrew(Guid id, ShiftCrewAddInput input, CancellationToken ct)
    {
        await crew.AddCrewAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/crew/{memberId:guid}")]
    public async Task<IActionResult> UpdateCrew(Guid id, Guid memberId, ShiftCrewUpdateInput input, CancellationToken ct)
    {
        await crew.UpdateCrewAsync(await ContextAsync(ct), id, memberId, input, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/crew/{memberId:guid}")]
    public async Task<IActionResult> RemoveCrew(Guid id, Guid memberId, CancellationToken ct)
    {
        await crew.RemoveCrewAsync(await ContextAsync(ct), id, memberId, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/downtimes")]
    public async Task<IActionResult> AddDowntime(Guid id, ShiftDowntimeInput input, CancellationToken ct)
    {
        await crew.AddDowntimeAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/downtimes/{downtimeId:guid}")]
    public async Task<IActionResult> RemoveDowntime(Guid id, Guid downtimeId, CancellationToken ct)
    {
        await crew.RemoveDowntimeAsync(await ContextAsync(ct), id, downtimeId, ct);
        return NoContent();
    }

    /// <summary>Сменить мастера открытой смены — начальник производства, с причиной.</summary>
    [HttpPut("{id:guid}/master")]
    public async Task<IActionResult> SetMaster(Guid id, ShiftMasterInput input, CancellationToken ct)
    {
        await crew.SetMasterAsync(await ContextAsync(ct), id, input, ct);
        return NoContent();
    }
}
