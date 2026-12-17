using OneBase.Application.Production;
using OneBase.Domain.Procurement;

namespace OneBase.AI.Tests;

/// <summary>Расчёты замены сырья: допустимое количество, предложение при нехватке, количество альтернативы, перенос нормы в сверке, единицы.</summary>
public class ProductionSubstitutionMathTests
{
    private static readonly Guid Sugar = Guid.NewGuid();
    private static readonly Guid Syrup = Guid.NewGuid();
    private static readonly Guid Honey = Guid.NewGuid();
    private static readonly Guid Flour = Guid.NewGuid();

    [Fact]
    public void Allowed_main_is_limited_by_left_pending_share_and_alternative_limit()
    {
        // Осталось 40, доля 50 % от 40 = 20, лимит альтернативы 30 кг при 1,1 — 27,27: допустимо 20.
        Assert.Equal(20m, ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(40, 0, 40, 50, 0, 30, 0, 1.1m)));
        // Уже заменено по этой альтернативе 15 — остаётся 5 по доле.
        Assert.Equal(5m, ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(25, 0, 40, 50, 15, null, 0, 1.1m)));
        // Другие предложенные замены того же сырья съедают «осталось выдать».
        Assert.Equal(4m, ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(10, 6, 40, 100, 0, null, 0, 1)));
        // Лимит альтернативы: 30 − 23 = 7 кг при 1,1 — 6,363… → вниз до 6,363.
        Assert.Equal(6.363m, ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(40, 0, 40, 100, 0, 30, 23, 1.1m)));
        // Ничего не осталось — ноль, не меньше.
        Assert.Equal(0m, ProductionSubstitutionMath.AllowedMain(new SubstitutionLimitInput(0, 5, 40, 100, 0, null, 0, 1)));
    }

    [Fact]
    public void Suggestion_covers_the_shortage_within_limits_and_free_alternative()
    {
        Assert.Equal(20m, ProductionSubstitutionMath.Suggested(30, 20, 25, 1.1m));
        Assert.Equal(9.090m, ProductionSubstitutionMath.Suggested(30, 20, 10, 1.1m)); // свободно 10 кг сиропа → 9,09 кг сахара
        Assert.Equal(0m, ProductionSubstitutionMath.Suggested(0, 20, 25, 1.1m)); // нехватки нет — предложения нет
        Assert.Equal(0m, ProductionSubstitutionMath.Suggested(5, 20, 0, 1.1m)); // альтернативы нет на складе
    }

    [Fact]
    public void Alternative_quantity_rounds_counted_units_up()
    {
        Assert.Equal(22m, ProductionSubstitutionMath.AltQty(20, 1.1m, false));
        Assert.Equal(7.333m, ProductionSubstitutionMath.AltQty(11, 0.666666m, false));
        Assert.Equal(3m, ProductionSubstitutionMath.AltQty(2.1m, 1, true)); // штуки — вверх до целого
        Assert.Equal(1.1m, ProductionSubstitutionMath.WarehouseFactor(1100, 0.001m)); // 1 100 г на кг сахара = 1,1 кг
    }

    [Fact]
    public void Norm_moves_from_main_to_alternative_by_the_replaced_share()
    {
        var norms = new Dictionary<Guid, decimal> { [Sugar] = 40, [Flour] = 100, [Honey] = 2 };
        var result = ProductionSubstitutionMath.Apply(norms, [new SubstitutionShare(Sugar, Syrup, 0.5m, 1.1m), new SubstitutionShare(Sugar, Honey, 0.25m, 0.8m)]);
        Assert.Equal(10m, result[Sugar]); // 25 % осталось
        Assert.Equal(22m, result[Syrup]); // 40 × 0,5 × 1,1
        Assert.Equal(10m, result[Honey]); // своя норма 2 + 40 × 0,25 × 0,8
        Assert.Equal(100m, result[Flour]);
        Assert.Equal(norms, ProductionSubstitutionMath.Apply(norms, []));
    }

    [Fact]
    public void Shares_above_one_are_capped_and_missing_main_is_ignored()
    {
        var norms = new Dictionary<Guid, decimal> { [Sugar] = 10 };
        var result = ProductionSubstitutionMath.Apply(norms, [new SubstitutionShare(Sugar, Syrup, 0.8m, 1), new SubstitutionShare(Sugar, Honey, 0.8m, 1)]);
        Assert.Equal((0m, 5m, 5m), (result[Sugar], result[Syrup], result[Honey]));
        Assert.Single(ProductionSubstitutionMath.Apply(norms, [new SubstitutionShare(Flour, Syrup, 0.5m, 1)]));
        Assert.Equal(0.5m, ProductionSubstitutionMath.Share(20, 40));
        Assert.Equal(1m, ProductionSubstitutionMath.Share(50, 40));
        Assert.Equal(0m, ProductionSubstitutionMath.Share(5, 0));
    }

    [Fact]
    public void Unit_options_are_the_stock_unit_purchase_units_and_masses()
    {
        var item = new ProcurementItem { Sku = "S", Name = "Сироп", UnitCode = "кг" };
        item.Units.Add(new ProcurementItemUnit { UnitCode = "бочка", Factor = 200 });
        var units = ProductionAlternativeService.UnitOptions(item);
        Assert.Equal([("кг", 1m), ("бочка", 200m), ("г", 0.001m), ("т", 1000m)], units.Select(u => (u.Code, u.Factor)));
        var pieces = new ProcurementItem { Sku = "P", Name = "Яйцо", UnitCode = "шт" };
        Assert.Equal(["шт"], ProductionAlternativeService.UnitOptions(pieces).Select(u => u.Code));
    }
}
