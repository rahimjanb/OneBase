using Microsoft.AspNetCore.Mvc;
using OneBase.Api.Auth;
using OneBase.Application.Sales.Primary;
using OneBase.Application.Security;

namespace OneBase.Api.Controllers;

/// <summary>
/// «Первичка → Республика → Сверка с Linko» — как в «Полевом контроле»: перемещения Linko «Завод → склад региона» (принятые, месяц по дате
/// доставки, нетто возвратов) против таблицы ГП «Сотув маълумотлар Базаси» (привязка «Отгрузки дилерам (ГП)» с весом и артикулом) по регионам,
/// «в пути» и разбор по товарам. Только чтение; охват — вся организация, как у первички.
/// </summary>
[ApiController]
[Route("api/sales/primary/reconcile")]
[HasPermission(Permissions.SalesRead)]
public sealed class SalesPrimaryReconcileController(PrimaryService primary) : ControllerBase
{
    /// <summary>Сверка за месяц (year, month; по умолчанию — последний месяц таблицы ГП с весом).</summary>
    [SalesOrganizationOnly]
    [HttpGet]
    public Task<PrimaryReconcileView> Get([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct) =>
        primary.ReconcileAsync(year, month, ct);
}
