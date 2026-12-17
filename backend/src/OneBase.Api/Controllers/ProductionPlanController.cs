using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Procurement;
using OneBase.Application.Production;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Производство → План»: справочник цехов, недельный план цеха по версиям (черновик → утверждён → корректировка → заменён), дневные планы,
/// дополнительные задания, распределение по сменам, предложения мастеров, задания на выпуск из дня плана. Права — в сервисе (начальник
/// производства, мастер цеха), по токену и базе, никогда по параметрам запроса.
/// </summary>
[ApiController]
[Authorize]
[FieldErrors]
[Route("api/production")]
public sealed class ProductionPlanController(ProcurementRequestService requests, ProductionPlanService plans) : ControllerBase
{
    private Task<ProcurementContext> ContextAsync(CancellationToken ct) =>
        requests.ContextAsync(User.GetUserId(), User.FindAll(OneBaseClaims.Permission).Select(c => c.Value).ToHashSet(), ct);

    // ---------- Справочник цехов ----------

    [HttpGet("workshops")]
    public async Task<WorkshopDirectory> Workshops(CancellationToken ct) => await plans.WorkshopsAsync(await ContextAsync(ct), ct);

    /// <summary>Новый цех («Настройки → Отделы → Производство → Цехи»): новый отдел OneBase и цех в нём — начальник производства.</summary>
    [HttpPost("workshops")]
    public async Task<WorkshopCreated> CreateWorkshop(WorkshopCreateInput input, CancellationToken ct) =>
        await plans.CreateWorkshopAsync(await ContextAsync(ct), input, ct);

    /// <summary>Подразделения Verifix всего отдела «Производство»: вместе с подразделениями цехов — из них мастер набирает смену.</summary>
    [HttpPut("workshops/verifix")]
    public async Task<WorkshopDirectory> SaveProductionDivisions(ProductionDivisionsInput input, CancellationToken ct) =>
        await plans.SaveProductionDivisionsAsync(await ContextAsync(ct), input, ct);

    [HttpPut("workshops/{departmentId:guid}")]
    public async Task<WorkshopDirectory> SaveWorkshop(Guid departmentId, WorkshopInput input, CancellationToken ct) =>
        await plans.SaveWorkshopAsync(await ContextAsync(ct), departmentId, input, ct);

    // ---------- Недельный план ----------

    /// <summary>Обзор недели (week — любая дата недели; по умолчанию текущая): цеха, версии плана, итоги, расхождения, предложения.</summary>
    [HttpGet("plans")]
    public async Task<PlanWeekOverview> Week([FromQuery] DateOnly? week, CancellationToken ct) => await plans.WeekAsync(await ContextAsync(ct), week, ct);

    /// <summary>Продукты для плана — действующие техкарты.</summary>
    [HttpGet("plans/products")]
    public async Task<IReadOnlyList<PlanProduct>> Products(CancellationToken ct) => await plans.ProductsAsync(await ContextAsync(ct), ct);

    [HttpPost("plans")]
    public async Task<IActionResult> Create(PlanCreateInput input, CancellationToken ct) => Ok(new { id = await plans.CreateAsync(await ContextAsync(ct), input, ct) });

    [HttpGet("plans/{id:guid}")]
    public async Task<PlanView> Plan(Guid id, CancellationToken ct) => await plans.GetAsync(await ContextAsync(ct), id, ct);

    /// <summary>Строки черновика целиком и общий комментарий.</summary>
    [HttpPut("plans/{id:guid}")]
    public async Task<PlanView> SaveLines(Guid id, PlanLinesInput input, CancellationToken ct) => await plans.SaveLinesAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("plans/{id:guid}/approve")]
    public async Task<PlanView> Approve(Guid id, PlanReasonInput input, CancellationToken ct) => await plans.ApproveAsync(await ContextAsync(ct), id, input, ct);

    /// <summary>Корректировка утверждённого плана — новая версия-черновик с причиной.</summary>
    [HttpPost("plans/{id:guid}/revise")]
    public async Task<IActionResult> Revise(Guid id, PlanReasonInput input, CancellationToken ct) =>
        Ok(new { id = await plans.ReviseAsync(await ContextAsync(ct), id, input, ct) });

    [HttpPost("plans/{id:guid}/cancel")]
    public async Task<PlanView> Cancel(Guid id, PlanReasonInput input, CancellationToken ct) => await plans.CancelAsync(await ContextAsync(ct), id, input, ct);

    // ---------- Дневные планы ----------

    [HttpPut("plans/{id:guid}/days")]
    public async Task<PlanView> SaveDays(Guid id, PlanDaysInput input, CancellationToken ct) => await plans.SaveDaysAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("plans/{id:guid}/days/distribute")]
    public async Task<PlanView> Distribute(Guid id, PlanDistributeInput input, CancellationToken ct) => await plans.DistributeAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("plans/{id:guid}/days/move")]
    public async Task<PlanView> Move(Guid id, PlanMoveInput input, CancellationToken ct) => await plans.MoveAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("plans/{id:guid}/extras")]
    public async Task<PlanView> AddExtra(Guid id, PlanExtraInput input, CancellationToken ct) => await plans.AddExtraAsync(await ContextAsync(ct), id, input, ct);

    [HttpPut("plans/days/{dayId:guid}/shifts")]
    public async Task<PlanView> SaveShifts(Guid dayId, PlanShiftsInput input, CancellationToken ct) => await plans.SaveShiftsAsync(await ContextAsync(ct), dayId, input, ct);

    /// <summary>Задание на выпуск по дню утверждённого плана (черновик PRD-, связан с днём).</summary>
    [HttpPost("plans/days/{dayId:guid}/order")]
    public async Task<IActionResult> CreateOrder(Guid dayId, PlanOrderInput input, CancellationToken ct) =>
        Ok(new { id = await plans.CreateOrderAsync(await ContextAsync(ct), dayId, input, ct) });

    // ---------- Предложения мастеров ----------

    [HttpPost("plans/{id:guid}/proposals")]
    public async Task<PlanView> Propose(Guid id, PlanProposalInput input, CancellationToken ct) => await plans.ProposeAsync(await ContextAsync(ct), id, input, ct);

    [HttpPost("plans/proposals/{id:guid}/accept")]
    public async Task<PlanView> Accept(Guid id, PlanDecisionInput input, CancellationToken ct) => await plans.DecideAsync(await ContextAsync(ct), id, true, input, ct);

    [HttpPost("plans/proposals/{id:guid}/reject")]
    public async Task<PlanView> Reject(Guid id, PlanDecisionInput input, CancellationToken ct) => await plans.DecideAsync(await ContextAsync(ct), id, false, input, ct);

    [HttpPost("plans/proposals/{id:guid}/withdraw")]
    public async Task<PlanView> Withdraw(Guid id, CancellationToken ct) => await plans.WithdrawAsync(await ContextAsync(ct), id, ct);
}
