using System.Text.RegularExpressions;

namespace OneBase.Application.Sales.Primary;

/// <summary>День документа в разборе товара: число месяца и возврат ли («10в» в «Полевом контроле»).</summary>
public sealed record PrimaryReconcileDay(int Day, bool Return);

/// <summary>
/// Товар с расхождением в разборе региона: код (без ведущих нулей — как его пишут обе стороны), название Linko (без кода в начале), название
/// в таблице ГП, кг и суммы обеих сторон, разницы (Linko − таблица) и дни документов.
/// </summary>
public sealed record PrimaryReconcileItem(
    string? Code,
    string Name,
    string? SheetName,
    decimal LinkoKg,
    decimal SheetKg,
    decimal DiffKg,
    decimal LinkoSum,
    decimal SheetSum,
    decimal DiffSum,
    IReadOnlyList<PrimaryReconcileDay> LinkoDays,
    IReadOnlyList<PrimaryReconcileDay> SheetDays);

/// <summary>
/// Строка сверки — регион: Linko (принятые перемещения завод → склад региона нетто возвратов склад → завод), таблица ГП (отгрузки дилеру региона
/// нетто возвратов), совпало ли по весу (|Linko − таблица| меньше KgTolerance), разницы, «в пути» (перемещения с завода, ещё не принятые в Linko),
/// суммы, возвраты обеих сторон (кг, положительные), принятых перемещений за месяц и товары с расхождением.
/// </summary>
public sealed record PrimaryReconcileRow(
    string Region,
    decimal LinkoKg,
    decimal SheetKg,
    bool Matched,
    decimal DiffKg,
    decimal InTransitKg,
    decimal LinkoSum,
    decimal SheetSum,
    decimal DiffSum,
    decimal LinkoReturnKg,
    decimal SheetReturnKg,
    int Transfers,
    IReadOnlyList<PrimaryReconcileItem> Items);

/// <summary>Итог сверки: суммы колонок и «совпало Matched из Regions».</summary>
public sealed record PrimaryReconcileTotal(
    decimal LinkoKg,
    decimal SheetKg,
    decimal DiffKg,
    decimal InTransitKg,
    decimal LinkoSum,
    decimal SheetSum,
    decimal DiffSum,
    decimal LinkoReturnKg,
    decimal SheetReturnKg,
    int Matched,
    int Regions);

/// <summary>Контрагент таблицы ГП, который не сводится ни к одному региону (базары, сети, магазины): в сверку не входит, кг нетто.</summary>
public sealed record PrimaryReconcileOther(string Name, decimal Kg);

/// <summary>Статусы сверки: всё есть; лист отгрузок ГП не привязан; привязан, но без столбца веса.</summary>
public static class PrimaryReconcileStatus
{
    public const string Ready = "ready";
    public const string NoSheet = "no-sheet";
    public const string NoWeight = "no-weight";
}

/// <summary>
/// «Сверка с Linko» за месяц (Первичка → Республика) — как в «Полевом контроле»: перемещения Linko «Завод → склад региона» против таблицы ГП
/// («Сотув маълумотлар Базаси»). Status — PrimaryReconcileStatus; LinkoSyncedAt — когда Linko отдал перемещения; SheetThrough — последний день
/// строк таблицы; NotRegions — контрагенты таблицы без региона; Months — месяцы, за которые в таблице есть строки с весом (выбор месяца).
/// </summary>
public sealed record PrimaryReconcileView(
    int Year,
    int Month,
    string Status,
    DateTimeOffset? LinkoSyncedAt,
    DateOnly? SheetThrough,
    IReadOnlyList<PrimaryReconcileRow> Rows,
    PrimaryReconcileTotal Total,
    IReadOnlyList<PrimaryReconcileOther> NotRegions,
    IReadOnlyList<string> Months,
    decimal KgTolerance = PrimaryReconcileMath.KgTolerance,
    decimal SumTolerance = PrimaryReconcileMath.SumTolerance);

/// <summary>Строка таблицы ГП для сверки: день, контрагент, кг и сумма дилера (возврат — со знаком минус), артикул и название товара.</summary>
public sealed record PrimaryReconcileSheetLine(DateOnly Date, string Dealer, string DealerKey, decimal Kg, decimal Sum, string? Code, string? Name, bool IsReturn);

/// <summary>Товар Linko для разбора: код (может быть пустым) и название.</summary>
public sealed record PrimaryReconcileProduct(string? Code, string Name);

/// <summary>
/// Сверка первички с Linko — чистые функции. Правила «Полевого контроля» (карточка «Сверка с Linko», 12.12.2026):
/// <list type="bullet">
/// <item>Linko — перемещения со статусом «принят» (SalesOptions.ReconcileAcceptedStatuses), месяц — по дате доставки; возврат — перемещение
/// склад региона → Завод (минус); между складами дилеров разных регионов — возврат у одного и отгрузка другому, как в таблице ГП
/// (PrimaryMath.Transfers). Сумма — сумма строки перемещения (по цене дилера).</item>
/// <item>Таблица ГП — строки дилеров регионов нетто возвратов, сумма дилера; экспорт (тип продажи «Экс») не входит.</item>
/// <item>«Совпало» — только по весу: |Linko − таблица| &lt; 0,5 кг. Разница меньше 0,5 кг или 1 000 сум — «·».</item>
/// <item>«В пути» — перемещения с завода в статусах ReconcileInTransitStatuses («отдан», «подтверждён»): в таблице они уже есть, поэтому регион
/// расходится до приёмки; на «совпало» не влияют.</item>
/// <item>Регионы — где есть хоть что-то из Linko, таблицы, «в пути» или возвратов; порядок — по весу Linko по убыванию.</item>
/// <item>Разбор — товары, у которых разница по весу не меньше 0,5 кг или по сумме не меньше 1 000 сум; товар — по коду без ведущих нулей
/// (вариант «187-1» Linko — как «187» таблицы, LinkoCode).</item>
/// </list>
/// </summary>
public static partial class PrimaryReconcileMath
{
    /// <summary>Допуск «совпало» и «·» в разнице, кг.</summary>
    public const decimal KgTolerance = 0.5m;

    /// <summary>Допуск «·» в разнице сумм, сум.</summary>
    public const decimal SumTolerance = 1000m;

    [GeneratedRegex(@"^\s*(\S+)\s+")]
    private static partial Regex LeadingToken();

    [GeneratedRegex(@"^(\d+)-\d+$")]
    private static partial Regex VariantCode();

    /// <summary>
    /// Код товара для сопоставления: число — без ведущих нулей («002» → «2»: в Linko код с нулями, в таблице ГП без); другой вид — как есть,
    /// верхним регистром («118-3», «A001», «T130»); пусто — null.
    /// </summary>
    public static string? Code(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var t = code.Trim();
        return t.All(char.IsAsciiDigit) ? (t.TrimStart('0') is { Length: > 0 } digits ? digits : "0") : t.ToUpperInvariant();
    }

    /// <summary>
    /// Код товара Linko для сопоставления с таблицей ГП: поле «Код», без него — число в начале названия («618 Cripzel Tuzli sneklar»). Код
    /// варианта «187-1» сводится к «187», если в таблице есть «187», а «187-1» нет (МИС НАТ МАХ: в Linko «184-1», «187-1», в таблице «184»,
    /// «187»); «118-3» есть в обеих — остаётся.
    /// </summary>
    public static string? LinkoCode(PrimaryReconcileProduct product, IReadOnlySet<string> sheetCodes)
    {
        var code = Code(product.Code) ?? (LeadingToken().Match(product.Name) is { Success: true } m && m.Groups[1].Value.All(char.IsAsciiDigit)
            ? Code(m.Groups[1].Value)
            : null);
        return code is not null && !sheetCodes.Contains(code) && VariantCode().Match(code) is { Success: true } v && sheetCodes.Contains(v.Groups[1].Value)
            ? v.Groups[1].Value
            : code;
    }

    /// <summary>Название Linko без кода в начале («186 Вафельные трубочки…» → «Вафельные трубочки…», «187-1 Вафельные…» → «Вафельные…»).</summary>
    public static string NameWithoutCode(string name, string? rawCode)
    {
        var m = LeadingToken().Match(name);
        return m.Success && Code(rawCode) is { } code && Code(m.Groups[1].Value) == code ? name[m.Length..].Trim() : name.Trim();
    }

    /// <summary>Экспортная строка таблицы — тип продажи начинается с одного из exportTypes («Экс»).</summary>
    public static bool IsExport(string? saleType, IReadOnlyCollection<string> exportTypes) =>
        saleType is { Length: > 0 } t && exportTypes.Any(e => e.Length > 0 && t.Trim().StartsWith(e.Trim(), StringComparison.OrdinalIgnoreCase));

    private sealed class Side
    {
        public decimal Kg;
        public decimal Sum;
        public decimal ReturnKg;
        public readonly SortedSet<(int Day, bool Return)> Days = [];
    }

    private sealed class ItemAcc
    {
        public string? Code;
        public string? LinkoName;
        public string? SheetName;
        public readonly Side Linko = new();
        public readonly Side Sheet = new();
    }

    private sealed class RegionAcc
    {
        public readonly Side Linko = new();
        public readonly Side Sheet = new();
        public decimal InTransit;
        public readonly HashSet<string> Docs = [];
        public readonly Dictionary<string, ItemAcc> Items = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Сверка месяца. accepted — строки первички из принятых перемещений (PrimaryMath.Transfers; контрагент — регион), inTransit — из ещё не
    /// принятых; sheet — строки таблицы ГП без экспорта; regionOfDealer — регион контрагента таблицы по ключу (дилер региона и его другие имена),
    /// null — не регион; products — товары Linko.
    /// </summary>
    public static (List<PrimaryReconcileRow> Rows, PrimaryReconcileTotal Total, List<PrimaryReconcileOther> NotRegions) Build(
        int year,
        int month,
        IEnumerable<PrimaryShipment> accepted,
        IEnumerable<PrimaryShipment> inTransit,
        IEnumerable<PrimaryReconcileSheetLine> sheet,
        Func<string, string?> regionOfDealer,
        IReadOnlyDictionary<long, PrimaryReconcileProduct> products)
    {
        var sheetLines = sheet.ToList();
        var sheetCodes = sheetLines.Select(l => Code(l.Code)).Where(c => c is not null).Select(c => c!).ToHashSet(StringComparer.Ordinal);
        var regions = new Dictionary<string, RegionAcc>(StringComparer.OrdinalIgnoreCase);
        RegionAcc Region(string name) => regions.TryGetValue(name, out var r) ? r : regions[name] = new RegionAcc();
        static bool InMonth(DateOnly d, int y, int m) => d.Year == y && d.Month == m;

        ItemAcc Item(RegionAcc r, string key)
        {
            if (!r.Items.TryGetValue(key, out var item))
            {
                r.Items[key] = item = new ItemAcc();
            }

            return item;
        }

        static void Add(Side side, decimal kg, decimal sum, int day, bool back)
        {
            side.Kg += kg;
            side.Sum += sum;
            if (back)
            {
                side.ReturnKg += Math.Abs(kg);
            }

            side.Days.Add((day, back));
        }

        foreach (var s in accepted.Where(s => InMonth(s.Date, year, month)))
        {
            var r = Region(s.Counterparty);
            r.Docs.Add(s.Doc);
            Add(r.Linko, s.Amounts.Kg, s.Amounts.SumFactory, s.Date.Day, s.IsReturn);
            var product = s.ProductId is { } id ? products.GetValueOrDefault(id) : null;
            var code = product is null ? null : LinkoCode(product, sheetCodes);
            var item = Item(r, code ?? (s.ProductId is { } pid ? $"id:{pid}" : "—"));
            item.Code ??= code;
            item.LinkoName ??= product is null ? (s.ProductId is { } p ? $"Товар {p}" : "Без товара") : NameWithoutCode(product.Name, product.Code);
            Add(item.Linko, s.Amounts.Kg, s.Amounts.SumFactory, s.Date.Day, s.IsReturn);
        }

        // «В пути» — только отгрузки с завода (возврат в пути ещё не возврат).
        foreach (var s in inTransit.Where(s => InMonth(s.Date, year, month) && !s.IsReturn))
        {
            Region(s.Counterparty).InTransit += s.Amounts.Kg;
        }

        var other = new Dictionary<string, (string Name, decimal Kg)>(StringComparer.Ordinal);
        foreach (var l in sheetLines.Where(l => InMonth(l.Date, year, month)))
        {
            if (regionOfDealer(l.DealerKey) is not { } regionName)
            {
                var known = other.GetValueOrDefault(l.DealerKey);
                other[l.DealerKey] = (known.Name ?? l.Dealer, known.Kg + l.Kg);
                continue;
            }

            var r = Region(regionName);
            Add(r.Sheet, l.Kg, l.Sum, l.Date.Day, l.IsReturn);
            var code = Code(l.Code);
            var item = Item(r, code ?? $"sheet:{(l.Name ?? "").Trim().ToUpperInvariant()}");
            item.Code ??= code;
            item.SheetName ??= l.Name?.Trim();
            Add(item.Sheet, l.Kg, l.Sum, l.Date.Day, l.IsReturn);
        }

        static IReadOnlyList<PrimaryReconcileDay> Days(Side s) => s.Days.Select(d => new PrimaryReconcileDay(d.Day, d.Return)).ToList();

        var rows = regions
            .Where(kv => kv.Value.Linko.Kg != 0 || kv.Value.Sheet.Kg != 0 || kv.Value.InTransit != 0 || kv.Value.Linko.ReturnKg != 0
                         || kv.Value.Sheet.ReturnKg != 0 || kv.Value.Linko.Sum != 0 || kv.Value.Sheet.Sum != 0)
            .Select(kv =>
            {
                var r = kv.Value;
                var items = r.Items.Values
                    .Select(i => new PrimaryReconcileItem(i.Code, i.LinkoName ?? i.SheetName ?? i.Code ?? "—", i.SheetName,
                        Round(i.Linko.Kg), Round(i.Sheet.Kg), Round(i.Linko.Kg - i.Sheet.Kg), Round(i.Linko.Sum), Round(i.Sheet.Sum), Round(i.Linko.Sum - i.Sheet.Sum),
                        Days(i.Linko), Days(i.Sheet)))
                    .Where(i => Math.Abs(i.DiffKg) >= KgTolerance || Math.Abs(i.DiffSum) >= SumTolerance)
                    .OrderBy(i => i.Code is { } c && long.TryParse(c, out var n) ? n : long.MaxValue)
                    .ThenBy(i => i.Code ?? i.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var diffKg = r.Linko.Kg - r.Sheet.Kg;
                return new PrimaryReconcileRow(kv.Key, Round(r.Linko.Kg), Round(r.Sheet.Kg), Math.Abs(diffKg) < KgTolerance, Round(diffKg), Round(r.InTransit),
                    Round(r.Linko.Sum), Round(r.Sheet.Sum), Round(r.Linko.Sum - r.Sheet.Sum), Round(r.Linko.ReturnKg), Round(r.Sheet.ReturnKg), r.Docs.Count, items);
            })
            .OrderByDescending(r => r.LinkoKg)
            .ThenByDescending(r => r.SheetKg)
            .ThenBy(r => r.Region, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var total = new PrimaryReconcileTotal(
            rows.Sum(r => r.LinkoKg), rows.Sum(r => r.SheetKg), rows.Sum(r => r.LinkoKg) - rows.Sum(r => r.SheetKg), rows.Sum(r => r.InTransitKg),
            rows.Sum(r => r.LinkoSum), rows.Sum(r => r.SheetSum), rows.Sum(r => r.LinkoSum) - rows.Sum(r => r.SheetSum),
            rows.Sum(r => r.LinkoReturnKg), rows.Sum(r => r.SheetReturnKg), rows.Count(r => r.Matched), rows.Count);

        var notRegions = other.Values
            .Where(o => Math.Abs(o.Kg) >= KgTolerance)
            .Select(o => new PrimaryReconcileOther(o.Name, Round(o.Kg)))
            .OrderByDescending(o => o.Kg)
            .ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (rows, total, notRegions);
    }

    /// <summary>Кг и суммы — до тысячных (в таблице ГП вес дробный: 2,28 кг × 5 коробок).</summary>
    private static decimal Round(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}
