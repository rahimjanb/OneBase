using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Field;
using OneBase.Application.Reports;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.WorkTime;
using OneBase.Application.Security;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Продажи → Рабочее время»: графики работы ТП, начало и окончание дня по визитам Linko, исправления, опоздания, ранний уход, переработка, отчёт
/// и Excel. Смотреть — sales.read в пределах охвата продаж (РМ — ТП своих регионов, СВР — своих ТП, ТП — только себя; чужой ТП — 404). Графики,
/// разовые изменения, исправления и Excel — право sales.worktime (тоже в пределах охвата); настройки — sales.worktime с охватом «вся организация».
/// Кнопок у ТП нет: начало и окончание дня — первый и последний визит Linko. Все расчёты — на сервере (SalesWorkTimeService).
/// </summary>
[ApiController]
[Route("api/sales/worktime")]
[HasPermission(Permissions.SalesRead)]
[FieldErrors]
public sealed class SalesWorkTimeController(SalesWorkTimeService service, SalesAccess access) : ControllerBase
{
    public sealed record FilterQuery(Guid? Region, Guid? Direction, string? Supervisor, long? Agent, string? Status)
    {
        public WorkFilter ToFilter() => new(Region, Direction, Supervisor, Agent, Status);
    }

    public sealed record CancelInput(string? Reason);

    private SalesScope? _scope;

    private async Task<SalesScope> ScopeAsync(CancellationToken ct) => _scope ??= await access.ScopeAsync(User.GetUserId(), ct);

    private bool Has(string permission) => User.HasClaim(OneBaseClaims.Permission, permission);

    /// <summary>Таблица дня: ТП охвата, график, факт, опоздание, окончание, статус. date — YYYY-MM-DD (по умолчанию сегодня).</summary>
    [SalesScoped]
    [HttpGet("day")]
    public async Task<ActionResult<WorkDayTable>> Day([FromQuery] DateOnly? date, [FromQuery] FilterQuery q, CancellationToken ct)
    {
        var day = date ?? service.Today;
        if (day > service.Today.AddDays(62) || day < service.Today.AddYears(-2))
        {
            return BadRequest(new { error = "Дата — не дальше двух месяцев вперёд и двух лет назад." });
        }

        return await service.DayAsync(await ScopeAsync(ct), day, q.ToFilter(), ct);
    }

    /// <summary>Отчёт за период (from/to, не больше 93 дней, по умолчанию — месяц по сегодня): итоги по ТП и дни.</summary>
    [SalesScoped]
    [HttpGet("report")]
    public async Task<ActionResult<WorkReport>> Report([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] FilterQuery q, CancellationToken ct)
    {
        var (start, end) = service.Period(from, to);
        return await service.ReportAsync(await ScopeAsync(ct), start, end, q.ToFilter(), ct);
    }

    /// <summary>
    /// Отчёт в Excel: лист «Итоги» (опоздания, ранний уход, отработано, полные дни, отсутствия, переработка) и «По дням». Только ТП своего охвата;
    /// нужно право «Графики работы ТП» или «Выгрузки Excel».
    /// </summary>
    [SalesScoped]
    [HttpGet("report/xlsx")]
    public async Task<IActionResult> ReportXlsx([FromServices] IReportWorkbookWriter writer, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] FilterQuery q, CancellationToken ct)
    {
        if (!Has(Permissions.SalesWorkTime) && !Has(Permissions.SalesExport))
        {
            return Forbid();
        }

        var (start, end) = service.Period(from, to);
        var report = await service.ReportAsync(await ScopeAsync(ct), start, end, q.ToFilter(), ct);
        var content = WorkTimeWorkbook.Build(report);
        return File(writer.Write(content, DateTimeOffset.UtcNow), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"rabochee-vremya-tp-{start:yyyy-MM-dd}-{end:yyyy-MM-dd}.xlsx");
    }

    /// <summary>Рабочее время ТП за период (по умолчанию — месяц по сегодня): график и история, разовые изменения, дни, отметки, итоги.</summary>
    [SalesScoped]
    [HttpGet("agents/{id:long}")]
    public async Task<ActionResult<WorkAgentView>> Agent(long id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var (start, end) = service.Period(from, to);
        var scope = await ScopeAsync(ct);
        var agent = await service.VisibleAgentAsync(scope, id, end, ct);
        if (agent is null)
        {
            return NotFound();
        }

        var isMe = scope.IsAgent && scope.AgentId == id;
        return await service.AgentAsync(agent, start, end, isMe, !scope.IsAgent && Has(Permissions.SalesWorkTime), ct);
    }

    /// <summary>«Мой рабочий график» — пользователь с охватом «ТП». Не ТП — 404 с объяснением.</summary>
    [SalesScoped]
    [HttpGet("me")]
    public async Task<ActionResult<WorkAgentView>> Me([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!scope.IsAgent || scope.AgentId is not { } id || id < 0)
        {
            return NotFound(new { error = "Вы не закреплены за торговым представителем Linko — «Мой рабочий график» только у ТП." });
        }

        var (start, end) = service.Period(from, to);
        var agent = await service.VisibleAgentAsync(scope, id, end, ct);
        return agent is null ? NotFound() : await service.AgentAsync(agent, start, end, true, false, ct);
    }

    /// <summary>Назначить график одному или нескольким ТП (массово — одна сетка всем) с даты; clear — «без графика».</summary>
    [SalesScoped]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpPost("schedules")]
    public async Task<IActionResult> Schedules(WorkScheduleInput input, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope.IsAgent)
        {
            return Forbid();
        }

        return Ok(new { agents = await service.SetScheduleAsync(User.GetUserId(), scope, input, ct) });
    }

    /// <summary>Разовое изменение на дату (рабочий день с другим временем или выходной) — одному или нескольким ТП.</summary>
    [SalesScoped]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpPost("overrides")]
    public async Task<IActionResult> Overrides(WorkOverrideInput input, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope.IsAgent)
        {
            return Forbid();
        }

        return Ok(new { agents = await service.SetOverrideAsync(User.GetUserId(), scope, input, ct) });
    }

    /// <summary>Снять разовое изменение (остаётся в истории).</summary>
    [SalesScoped]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpDelete("overrides/{id:guid}")]
    public async Task<IActionResult> RemoveOverride(Guid id, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope.IsAgent)
        {
            return Forbid();
        }

        await service.RemoveOverrideAsync(User.GetUserId(), scope, id, ct);
        return NoContent();
    }

    /// <summary>Исправить начало или окончание дня ТП (с причиной; сильнее визита Linko; прежнее исправление отменяется и остаётся в истории).</summary>
    [SalesScoped]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpPost("agents/{id:long}/corrections")]
    public async Task<ActionResult<WorkEventView>> Correct(long id, WorkCorrectionInput input, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope.IsAgent)
        {
            return Forbid();
        }

        SalesWorkTimeService.NotSelf(scope, [id]);
        if (await service.VisibleAgentAsync(scope, id, input.Date < service.Today ? service.Today : input.Date, ct) is null
            && await service.VisibleAgentAsync(scope, id, input.Date, ct) is null)
        {
            return NotFound();
        }

        return await service.CorrectAsync(User.GetUserId(), id, input, ct);
    }

    /// <summary>Отменить исправление — с причиной (факт дня вернётся к Linko).</summary>
    [SalesScoped]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpPost("events/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelInput input, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope.IsAgent)
        {
            return Forbid();
        }

        await service.CancelEventAsync(User.GetUserId(), id, input.Reason, async (agent, date) =>
        {
            SalesWorkTimeService.NotSelf(scope, [agent]);
            return await service.VisibleAgentAsync(scope, agent, service.Today, ct) is not null || await service.VisibleAgentAsync(scope, agent, date, ct) is not null;
        }, ct);
        return NoContent();
    }

    [SalesNoData]
    [HttpGet("settings")]
    public Task<WorkTimeSettingsView> Settings(CancellationToken ct) => service.SettingsViewAsync(ct);

    /// <summary>Допуски и уведомления — для всей организации: право «Графики работы ТП» и охват «вся организация».</summary>
    [SalesOrganizationOnly]
    [HasPermission(Permissions.SalesWorkTime)]
    [HttpPut("settings")]
    public Task<WorkTimeSettingsView> SaveSettings(WorkSettingsInput input, CancellationToken ct) => service.SaveSettingsAsync(User.GetUserId(), input, ct);
}
