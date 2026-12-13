using OneBase.Application.Abstractions;
using OneBase.Application.DataSources;
using OneBase.Application.Sales;
using OneBase.Application.Sales.Pnl;
using OneBase.Application.Sales.Primary;
using OneBase.Infrastructure.DataSources;

namespace OneBase.Sales.Tests;

/// <summary>
/// «Сверка с Linko» (Первичка → Республика) — правила «Полевого контроля»: перемещения Linko «Завод → склад региона» против таблицы ГП, совпало
/// по весу с допуском 0,5 кг, «в пути», возвраты обеих сторон, контрагенты без региона, разбор по товарам и коды товаров; чтение веса и артикула
/// из листа «Сотув маълумотлар Базаси».
/// </summary>
public class PrimaryReconcileTests
{
    private const long Factory = 5;
    private const long Export = 23;
    private const long Samarkand = 25;
    private const long Shahrisabz = 12;
    private const long Main = 1;

    private static readonly Dictionary<long, string> Stocks = new()
    {
        [Factory] = "Завод",
        [Export] = "Экспорт",
        [Samarkand] = "Самарканд",
        [Shahrisabz] = "Шахрисабз",
        [Main] = "Основной",
    };

    private static readonly Dictionary<long, PrimaryReconcileProduct> Products = new()
    {
        [1] = new("002", "002 Кукурузные палочки ROHAT BAMBUK, 3-кг"),
        [2] = new("187-1", "187-1 Вафельные трубочки MIS NAT MAX фиолетовая этикетка, 1-кг"),
        [3] = new("118", "118 Печенье"),
        [4] = new("118-3", "118-3 Печенье 3"),
    };

    private static DateOnly D(int day, int month = 12) => new(2026, month, day);

    private static PrimaryTransferLine Line(long id, long from, long to, long product, decimal kg, decimal sum, DateOnly delivery) =>
        new(id, from, to, delivery, null, null, null, product, kg, kg, sum);

    private static List<PrimaryShipment> Rows(params PrimaryTransferLine[] lines) =>
        PrimaryMath.Transfers(lines, new HashSet<long> { Factory }, new HashSet<long> { Export }, id => Stocks[id], new SalesOptions(),
            r => r is "Самарканд" or "Шахрисабз", r => r, PrimaryPricing.WeightOnly).Rows;

    private static PrimaryReconcileSheetLine Sheet(DateOnly date, string dealer, string code, decimal kg, decimal sum, string? name = null) =>
        new(date, dealer, PnlMath.DealerKey(dealer), kg, sum, code, name ?? $"Товар {code}", kg < 0);

    private static string? RegionOf(string key) => key switch
    {
        _ when key == PnlMath.DealerKey("Бобур Самарканд") => "Самарканд",
        _ when key == PnlMath.DealerKey("Актам Шахрисабз") => "Шахрисабз",
        _ => null,
    };

    [Fact]
    public void A_region_matches_by_weight_within_half_a_kilo_and_sums_do_not_decide()
    {
        var accepted = Rows(
            Line(1, Factory, Samarkand, 1, 1000m, 30_000_000m, D(5)),
            Line(2, Factory, Shahrisabz, 1, 500m, 15_000_000m, D(6)));
        var sheet = new[]
        {
            Sheet(D(5), "Бобур Самарканд", "2", 1000.4m, 31_000_000m), // вес в пределах 0,5 кг, сумма другая — всё равно «да»
            Sheet(D(6), "Актам Шахрисабз", "2", 499m, 15_000_000m), // разница 1 кг — «нет»
        };

        var (rows, total, _) = PrimaryReconcileMath.Build(2026, 12, accepted, [], sheet, RegionOf, Products);

        var sam = rows.Single(r => r.Region == "Самарканд");
        Assert.True(sam.Matched);
        Assert.Equal(-0.4m, sam.DiffKg);
        Assert.Equal(-1_000_000m, sam.DiffSum);
        var sha = rows.Single(r => r.Region == "Шахрисабз");
        Assert.False(sha.Matched);
        Assert.Equal(1m, sha.DiffKg);
        Assert.Equal((1, 2), (total.Matched, total.Regions));
        Assert.Equal(["Самарканд", "Шахрисабз"], rows.Select(r => r.Region)); // по весу Linko по убыванию
    }

    [Fact]
    public void Returns_are_netted_on_both_sides_and_shown_separately()
    {
        var accepted = Rows(
            Line(1, Factory, Shahrisabz, 1, 12872m, 416_144_210m, D(2)),
            Line(2, Shahrisabz, Factory, 1, 100m, 3_000_000m, D(9))); // возврат Linko склад → Завод
        var sheet = new[]
        {
            Sheet(D(2), "Актам Шахрисабз", "2", 12872m, 416_144_210m),
            Sheet(D(10), "Актам Шахрисабз", "2", -221.42m, -8_005_922m), // возврат в таблице — со знаком минус
        };

        var (rows, _, _) = PrimaryReconcileMath.Build(2026, 12, accepted, [], sheet, RegionOf, Products);

        var r = Assert.Single(rows);
        Assert.Equal(12772m, r.LinkoKg);
        Assert.Equal(12650.58m, r.SheetKg);
        Assert.Equal((100m, 221.42m), (r.LinkoReturnKg, r.SheetReturnKg));
        var item = Assert.Single(r.Items);
        Assert.Equal([new PrimaryReconcileDay(2, false), new PrimaryReconcileDay(9, true)], item.LinkoDays);
        Assert.Equal([new PrimaryReconcileDay(2, false), new PrimaryReconcileDay(10, true)], item.SheetDays);
    }

    [Fact]
    public void In_transit_transfers_are_shown_but_do_not_change_the_match_and_a_region_with_only_transit_is_listed()
    {
        var accepted = Rows(Line(1, Factory, Samarkand, 1, 19460m, 618_833_400m, D(3)));
        var transit = Rows(
            Line(2, Factory, Samarkand, 1, 7684.4m, 284_703_240m, D(11)),
            Line(3, Factory, Shahrisabz, 1, 15089.2m, 500_000_000m, D(12)),
            Line(4, Samarkand, Factory, 1, 50m, 1m, D(12))); // возврат в пути — не «в пути»
        var sheet = new[] { Sheet(D(3), "Бобур Самарканд", "2", 19460m, 618_833_400m), Sheet(D(11), "Бобур Самарканд", "2", 7684.4m, 284_703_240m) };

        var (rows, total, _) = PrimaryReconcileMath.Build(2026, 12, accepted, transit, sheet, RegionOf, Products);

        var sam = rows.Single(r => r.Region == "Самарканд");
        Assert.False(sam.Matched);
        Assert.Equal(-7684.4m, sam.DiffKg);
        Assert.Equal(7684.4m, sam.InTransitKg);
        var sha = rows.Single(r => r.Region == "Шахрисабз");
        Assert.Equal((0m, 0m, 15089.2m), (sha.LinkoKg, sha.SheetKg, sha.InTransitKg));
        Assert.True(sha.Matched);
        Assert.Equal(22773.6m, total.InTransitKg);
    }

    [Fact]
    public void Counterparties_without_a_region_are_listed_apart_and_other_months_are_ignored()
    {
        var accepted = Rows(Line(1, Factory, Samarkand, 1, 100m, 1m, D(30, 11)), Line(2, Factory, Main, 1, 999m, 1m, D(5)));
        var sheet = new[]
        {
            Sheet(D(5), "Мурод бозор/Д63", "2", 5852.88m, 1m),
            Sheet(D(6), "Низомиддин", "2", 1875.6m, 1m),
            Sheet(D(7), "Хавас", "2", 0.2m, 1m), // меньше 0,5 кг — не показывается
            Sheet(D(30, 11), "Бобур Самарканд", "2", 100m, 1m),
        };

        var (rows, total, other) = PrimaryReconcileMath.Build(2026, 12, accepted, [], sheet, RegionOf, Products);

        Assert.Empty(rows); // ноябрь не в счёт, «Основной» — не регион
        Assert.Equal(0, total.Regions);
        Assert.Equal([new PrimaryReconcileOther("Мурод бозор/Д63", 5852.88m), new PrimaryReconcileOther("Низомиддин", 1875.6m)], other);
    }

    [Fact]
    public void Products_match_by_code_without_leading_zeros_and_a_variant_code_falls_back_to_its_base()
    {
        var accepted = Rows(
            Line(1, Factory, Samarkand, 1, 300m, 9_000_000m, D(5)), // «002» в Linko — «2» в таблице
            Line(2, Factory, Samarkand, 2, 40m, 1_400_000m, D(5)), // «187-1» в Linko — «187» в таблице
            Line(3, Factory, Samarkand, 4, 10m, 100_000m, D(5)), // «118-3» есть в таблице — остаётся «118-3»
            Line(4, Factory, Samarkand, 3, 5m, 50_000m, D(5)));
        var sheet = new[]
        {
            Sheet(D(5), "Бобур Самарканд", "2", 300m, 9_000_000m, "БАМБУК МОЛОЧ"),
            Sheet(D(5), "Бобур Самарканд", "187", 30m, 1_050_000m, "МИС НАТ МАХ СИЁХ"),
            Sheet(D(5), "Бобур Самарканд", "118-3", 10m, 100_000m),
            Sheet(D(5), "Бобур Самарканд", "118", 5m, 50_000m),
        };

        var (rows, _, _) = PrimaryReconcileMath.Build(2026, 12, accepted, [], sheet, RegionOf, Products);

        var item = Assert.Single(Assert.Single(rows).Items); // в разборе только товар с разницей
        Assert.Equal("187", item.Code);
        Assert.Equal("Вафельные трубочки MIS NAT MAX фиолетовая этикетка, 1-кг", item.Name);
        Assert.Equal("МИС НАТ МАХ СИЁХ", item.SheetName);
        Assert.Equal((40m, 30m, 10m, 350_000m), (item.LinkoKg, item.SheetKg, item.DiffKg, item.DiffSum));
    }

    [Fact]
    public void A_product_with_the_same_weight_but_another_sum_is_in_the_breakdown()
    {
        var accepted = Rows(Line(1, Factory, Samarkand, 1, 30m, 1_000_000m, D(5)));
        var sheet = new[] { Sheet(D(5), "Бобур Самарканд", "2", 30m, 1_022_300m) };

        var (rows, _, _) = PrimaryReconcileMath.Build(2026, 12, accepted, [], sheet, RegionOf, Products);

        var r = Assert.Single(rows);
        Assert.True(r.Matched);
        Assert.Equal(-22_300m, Assert.Single(r.Items).DiffSum);
    }

    [Theory]
    [InlineData("002", "2")]
    [InlineData("186", "186")]
    [InlineData("0", "0")]
    [InlineData(" 118-3 ", "118-3")]
    [InlineData("A001", "A001")]
    [InlineData("t118", "T118")]
    [InlineData("", null)]
    public void Product_codes_are_compared_without_leading_zeros(string code, string? expected) =>
        Assert.Equal(expected, PrimaryReconcileMath.Code(code));

    [Fact]
    public void Export_rows_are_recognised_by_the_sale_type()
    {
        string[] export = ["Экс"];
        Assert.True(PrimaryReconcileMath.IsExport("Экспорт", export));
        Assert.True(PrimaryReconcileMath.IsExport(" экс", export));
        Assert.False(PrimaryReconcileMath.IsExport("Узб", export));
        Assert.False(PrimaryReconcileMath.IsExport(null, export));
    }

    private static ReportDocument Document(params string[][] rows) =>
        new([new ReportSheet("Сотув маълумотлар Базаси", rows.Select(r => (IReadOnlyList<string>)r).ToList(), rows.Length, rows.Max(r => r.Length), false)]);

    /// <summary>
    /// Привязка, сохранённая до сверки (без столбцов веса и артикула), получает их по заголовкам листа; возврат — со знаком минус и у веса;
    /// строка с весом без суммы остаётся.
    /// </summary>
    [Fact]
    public void Sheet_shipments_read_weight_code_name_and_sale_type_by_the_sheet_headers()
    {
        var document = Document(
            ["Дата", "П/В", "Артикул/Товар", "Наименование Товара", "Вес всего", "Сумма Диллера", "Контрагент", "Тип продаж"],
            ["2026-12-01", "Продажа", "186", "ВАФ РУЛ КОРА", "11.4", "439971.828", "Макро", "Узб"],
            ["2026-12-10", "Возврат", "2", "БАМБУК МОЛОЧ", "221.42", "8005922", "Актам Шахрисабз", "Узб"],
            ["2026-12-11", "Продажа", "599", "Cripzel", "30", "", "Бобур Самарканд", "Узб"]);

        var rows = DataSourceRegisters.Ledger(DataSourceCatalog.Field(DataSourceCatalog.DealerShipments)!, Guid.NewGuid(), 1,
            new LedgerFieldMapping("Дата", "Контрагент", "Сумма Диллера", "П/В"), document, ["Сотув маълумотлар Базаси"]);

        Assert.Equal(
            [
                (new DateOnly(2026, 12, 1), 439971.828m, (decimal?)11.4m, "186", "ВАФ РУЛ КОРА", "Узб"),
                (new DateOnly(2026, 12, 10), -8005922m, -221.42m, "2", "БАМБУК МОЛОЧ", "Узб"),
                (new DateOnly(2026, 12, 11), 0m, 30m, "599", "Cripzel", "Узб"),
            ],
            rows.Select(r => (r.Date, r.Amount, r.Kg, r.ProductCode, r.ProductName, r.SaleType)));
    }

    /// <summary>Столбцы из сопоставления главнее заголовков по умолчанию; у других реестров (оплаты) вес не читается.</summary>
    [Fact]
    public void Mapped_weight_columns_win_and_other_registers_do_not_read_weight()
    {
        var document = Document(
            ["Дата", "Контрагент", "Сумма Диллера", "Вес всего", "Кг факт", "Код"],
            ["2026-12-01", "Макро", "100", "11.4", "12", "186"]);

        var shipments = DataSourceRegisters.Ledger(DataSourceCatalog.Field(DataSourceCatalog.DealerShipments)!, Guid.NewGuid(), 1,
            new LedgerFieldMapping("Дата", "Контрагент", "Сумма Диллера", KgColumn: "Кг факт", ProductColumn: "Код"), document, ["Сотув маълумотлар Базаси"]);
        var payments = DataSourceRegisters.Ledger(DataSourceCatalog.Field(DataSourceCatalog.DealerPayments)!, Guid.NewGuid(), 1,
            new LedgerFieldMapping("Дата", "Контрагент", "Сумма Диллера"), document, ["Сотув маълумотлар Базаси"]);

        Assert.Equal((12m, "186"), (Assert.Single(shipments).Kg!.Value, shipments[0].ProductCode!));
        Assert.Null(Assert.Single(payments).Kg);
        Assert.Null(payments[0].ProductCode);
    }
}
