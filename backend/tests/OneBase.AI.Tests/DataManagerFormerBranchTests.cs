using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.DataManager;
using OneBase.Domain.AI;
using OneBase.Domain.Sales;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Переименованный филиал Linko: в Linko филиал 25 до октября 2026 назывался «Олмалик», потом «AAA», и в плане РОП за октябрь его дилер
/// подписан «Улугбек Олмалик» — весь октябрь не записывался («регион не найден», план либо целиком, либо никак). Прежнее название филиала
/// берётся из заказов Linko — строка плана находит регион.
/// </summary>
public class DataManagerFormerBranchTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    [PostgresFact]
    public async Task PlanRowSignedWithTheFormerBranchNameFindsTheRegion()
    {
        await fixture.ResetAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        // Старый заказ филиала 7 («Бухоро») — под прежним названием; без строк и веса, в продажи не входит. Удаляет ResetAsync.
        db.LinkoOrders.Add(new LinkoOrder
        {
            Id = DataManagerDb.FakeLinkoIds + 25, CreatedAt = new DateTime(2026, 6, 1, 8, 0, 0), CreatedDate = new DateOnly(2026, 6, 1),
            Status = "delivered", BranchId = 7, BranchName = "Олмалик ", TotalWeight = 0, TotalPrice = 0,
        });
        await db.SaveChangesAsync();

        var changes = sp.GetRequiredService<DataChangeService>();
        var regions = await changes.RegionsAsync();
        Assert.Equal(["Олмалик"], regions.Single(r => r.Id == fixture.BukharaId).FormerNames);
        Assert.Null(regions.Single(r => r.Id == fixture.KhorazmId).FormerNames); // заказы только под нынешним названием

        var set = await changes.PrepareRegionPlansAsync(new DataActor(fixture.AdminId, null), new RegionPlanRequest(PlanKind.Rop, true, null, null,
            [
                new PlanValue("Улугбек Олмалик", "Кекс", 2026, 10, 1_200, "A5"),
                new PlanValue("Азизбек Хоразм", "Кекс", 2026, 10, 3_000, "A6"),
            ], null));

        Assert.DoesNotContain(set.Items, i => i.Action == DataChangeAction.Conflict);
        Assert.True(set.CanApply);
        Assert.Contains(set.Items, i => i.Label.StartsWith("Бухоро", StringComparison.Ordinal) && i.Action == DataChangeAction.Create);

        await fixture.ResetAsync();
        Assert.False(await sp.GetRequiredService<OneBaseDbContext>().LinkoOrders.AnyAsync(o => o.Id == DataManagerDb.FakeLinkoIds + 25));
    }
}
