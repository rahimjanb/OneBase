using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Sales.Access;
using OneBase.Application.Security;

namespace OneBase.Api.Controllers;

/// <summary>
/// Охват продаж текущего пользователя (что ему открыто в разделе «Продажи») и назначение охвата пользователям. Охват считает сервер из
/// назначения и оргструктуры — меню и кнопки строятся по нему, но проверяет каждый запрос всё равно API.
/// </summary>
[ApiController]
[FieldErrors]
public sealed class SalesAccessController(SalesAccess access, SalesScopeAdmin admin) : ControllerBase
{
    /// <summary>
    /// Мой охват: уровень, направления, регионы, ТП, подпись; что можно (выгрузки, настройки, финансы). Team — СВР со своей командой (видит
    /// только её ТП, регионы целиком — нет).
    /// </summary>
    public sealed record AccessView(string Level, string Title, IReadOnlyList<Guid> DirectionIds, IReadOnlyList<Guid> RegionIds, long? AgentId, bool CanExport,
        bool CanManage, bool CanSeeFinance, string Home, bool Team = false);

    /// <summary>Регион месяца для команды СВР в окне пользователя: его супервайзеры и ТП Linko (как команды автоотчётов).</summary>
    public sealed record TeamOption(string Id, string Name, IReadOnlyList<SalesScopeOption> Supervisors, IReadOnlyList<SalesScopeOption> Agents);

    [HttpGet("api/sales/access")]
    [HasPermission(Permissions.SalesRead)]
    public async Task<AccessView> Mine(CancellationToken ct)
    {
        var scope = await access.ScopeAsync(User.GetUserId(), ct);
        var title = await admin.TitleAsync(scope.Level, scope.DirectionIds, scope.RegionIds, scope.AgentId, ct, scope.Team?.Count ?? 0);
        bool Has(string p) => User.HasClaim(OneBaseClaims.Permission, p);
        return new AccessView(scope.Level?.ToString() ?? "Organization", title, scope.DirectionIds.Order().ToList(), scope.RegionIds.Order().ToList(),
            scope.AgentId, Has(Permissions.SalesExport), Has(Permissions.SalesManage), Has(Permissions.FinanceRead), await admin.HomeAsync(scope, ct),
            scope.HasTeam);
    }

    [HttpGet("api/users/sales-scope/options")]
    [HasPermission(Permissions.UsersManage)]
    public Task<SalesScopeOptions> Options(CancellationToken ct) => admin.OptionsAsync(ct);

    /// <summary>
    /// Для команды СВР в окне пользователя: регионы текущего месяца с их супервайзерами и ТП Linko (продажи, визиты, план или профиль; без
    /// вакансий) — как команды автоотчётов. ТП, переведённый в другой регион, окажется в списке того региона.
    /// </summary>
    [HttpGet("api/users/sales-scope/teams")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<IReadOnlyList<TeamOption>> Teams([FromServices] OneBase.Application.Sales.SalesDataLoader loader, CancellationToken ct)
    {
        var today = OneBase.Application.Field.FieldClock.Today;
        var teams = (await loader.LoadAsync(today.Year, today.Month, ct)).CachedReportTeams();
        return teams.Select(t => new TeamOption(t.Id.ToString(), t.Name,
                t.Supervisors.Select(p => new SalesScopeOption(p.Id.ToString(), p.Name, null)).ToList(),
                t.Agents.Select(p => new SalesScopeOption(p.Id.ToString(), p.Name, null)).ToList()))
            .ToList();
    }

    [HttpGet("api/users/{id:guid}/sales-scope")]
    [HasPermission(Permissions.UsersManage)]
    public Task<SalesScopeView> Get(Guid id, CancellationToken ct) => admin.GetAsync(id, ct);

    /// <summary>
    /// Назначить охват: level = null — вся организация; Rm — directionIds; Supervisor — regionIds, agentId (он сам в Linko) и teamIds (ТП команды:
    /// [] — снять, null — прежние команда и, без agentId, он сам); Agent — agentId. В журнал аудита.
    /// </summary>
    [HttpPut("api/users/{id:guid}/sales-scope")]
    [HasPermission(Permissions.UsersManage)]
    public Task<SalesScopeView> Put(Guid id, SalesScopeInput input, CancellationToken ct) => admin.SetAsync(User.GetUserId(), id, input, ct);
}
