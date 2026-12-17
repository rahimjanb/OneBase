using OneBase.Application.Field;
using OneBase.Application.Procurement;
using OneBase.Domain.Production;

namespace OneBase.Application.Production;

/// <summary>
/// Правила плана производства (чистые функции — проверяются тестами): неделя с понедельника, рабочие дни цеха (маска), раскладка недельного
/// объёма по дням без потерь (сумма дней равна недельному объёму до последнего знака), точность количества по единице, переходы версий.
/// </summary>
public static class ProductionPlanRules
{
    public const string PlanPrefix = "PLN";
    public const string PlanDoc = "production_plan";
    public const string WorkshopDoc = "production_workshop";
    public const int MaxLines = 100;
    public const int MaxExtras = 200;
    public const int MaxShifts = 4;

    /// <summary>Закреплённых сотрудников в цехе — не больше.</summary>
    public const int MaxWorkshopMembers = 200;

    /// <summary>Рабочие дни по умолчанию: понедельник — суббота.</summary>
    public const int DefaultWorkDays = 0b0111111;

    /// <summary>Подразделений Verifix у цеха — не больше.</summary>
    public const int MaxWorkshopDivisions = 100;

    /// <summary>Название цеха (отдела) — от 2 до 100 знаков.</summary>
    public const int MaxWorkshopName = 100;

    /// <summary>Название нового или переименованного цеха: пробелы по краям и двойные убираются; от 2 до 100 знаков.</summary>
    public static string WorkshopName(string? name)
    {
        var clean = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length switch
        {
            0 => throw new FieldValidationException("Назовите цех."),
            < 2 or > MaxWorkshopName => throw new FieldValidationException($"Название цеха — от 2 до {MaxWorkshopName} знаков."),
            _ => clean,
        };
    }

    /// <summary>Ключ сравнения названий отделов: без регистра, лишних пробелов и с «ё» как «е» — «Цех  кекс» и «цех Кекс» совпадают.</summary>
    public static string NameKey(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant().Replace('ё', 'е');

    /// <summary>Работающих сотрудников Verifix цеха: в его подразделениях с дочерними (каждое подразделение — один раз).</summary>
    public static int VerifixEmployees(IReadOnlyList<PlanDivision> divisions, IEnumerable<long> roots)
    {
        var children = divisions.Where(d => d.ParentId != null).ToLookup(d => d.ParentId!.Value);
        var seen = new HashSet<long>();
        var queue = new Queue<long>(roots);
        var total = 0;
        while (queue.TryDequeue(out var id))
        {
            if (!seen.Add(id))
            {
                continue;
            }

            total += divisions.FirstOrDefault(d => d.Id == id)?.Employees ?? 0;
            foreach (var child in children[id])
            {
                queue.Enqueue(child.Id);
            }
        }

        return total;
    }

    /// <summary>Понедельник недели, в которую входит дата.</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>Семь дат недели с понедельника.</summary>
    public static IReadOnlyList<DateOnly> Week(DateOnly weekStart) => Enumerable.Range(0, 7).Select(weekStart.AddDays).ToList();

    public static bool InWeek(DateOnly weekStart, DateOnly date) => date >= weekStart && date <= weekStart.AddDays(6);

    /// <summary>Номер дня недели в маске: понедельник — 0 … воскресенье — 6.</summary>
    public static int DayIndex(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    /// <summary>Рабочие дни недели по маске цеха.</summary>
    public static IReadOnlyList<DateOnly> WorkDates(DateOnly weekStart, int mask) => Week(weekStart).Where(d => (mask & (1 << DayIndex(d))) != 0).ToList();

    /// <summary>Маска из номеров дней 1 (понедельник) … 7 (воскресенье); пусто или вне диапазона — null.</summary>
    public static int? Mask(IEnumerable<int>? days)
    {
        var list = days?.Distinct().ToList() ?? [];
        if (list.Count == 0 || list.Any(d => d is < 1 or > 7))
        {
            return null;
        }

        return list.Aggregate(0, (m, d) => m | (1 << (d - 1)));
    }

    /// <summary>Номера дней 1 … 7 из маски.</summary>
    public static IReadOnlyList<int> Days(int mask) => Enumerable.Range(1, 7).Where(d => (mask & (1 << (d - 1))) != 0).ToList();

    /// <summary>Знаков после запятой: штучное — целые, остальное — до 0,001.</summary>
    public static int Digits(string unit) => ProductionCalc.Counted(unit) ? 0 : 3;

    /// <summary>Количество в единице: не меньше нуля (или больше нуля), не больше предела, с точностью единицы.</summary>
    public static bool ValidQuantity(decimal value, string unit, bool allowZero = false) =>
        (allowZero ? value >= 0 : value > 0) && value <= ProductionRules.MaxQuantity && decimal.Round(value, Digits(unit)) == value;

    /// <summary>
    /// Раскладка объёма по дням поровну с точностью единицы: каждому дню — целое число шагов (0,001 или 1), остаток — по шагу первым дням.
    /// Сумма результата всегда равна total. Дней нет — пусто.
    /// </summary>
    public static IReadOnlyDictionary<DateOnly, decimal> Distribute(decimal total, IReadOnlyList<DateOnly> days, string unit)
    {
        var result = new Dictionary<DateOnly, decimal>();
        if (days.Count == 0 || total <= 0)
        {
            return result;
        }

        var step = Digits(unit) == 0 ? 1m : 0.001m;
        var steps = decimal.Floor(total / step);
        var each = decimal.Floor(steps / days.Count);
        var extra = steps - each * days.Count;
        var ordered = days.Distinct().Order().ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            result[ordered[i]] = (each + (i < extra ? 1 : 0)) * step;
        }

        // Остаток мельче шага (не бывает при проверенном количестве) — первому дню, чтобы сумма не терялась.
        var rest = total - result.Values.Sum();
        if (rest != 0)
        {
            result[ordered[0]] += rest;
        }

        return result;
    }

    /// <summary>Расхождение дней с неделей: сумма дней − недельный объём (плюс — дней больше недели).</summary>
    public static decimal Gap(decimal week, IEnumerable<decimal> days) => days.Sum() - week;

    public static bool Open(ProductionPlanStatus status) => status is ProductionPlanStatus.Draft or ProductionPlanStatus.Approved;

    public static string Label(ProductionPlanStatus status) => status switch
    {
        ProductionPlanStatus.Draft => "Черновик",
        ProductionPlanStatus.Approved => "Утверждён",
        ProductionPlanStatus.Superseded => "Заменён",
        _ => "Отменён",
    };

    public static string Label(ProductionPlanProposalKind kind) => kind switch
    {
        ProductionPlanProposalKind.DayQuantity => "объём дня",
        ProductionPlanProposalKind.Move => "перенос между днями",
        ProductionPlanProposalKind.Extra => "дополнительное задание",
        _ => "изменение недельного плана",
    };

    /// <summary>День с заданием в работе (выпущено, в работе, закрыто) — его объём не меняют и не переносят: задание уже исполняется.</summary>
    public static bool Locked(ProductionOrderStatus? order) =>
        order is ProductionOrderStatus.Released or ProductionOrderStatus.InProgress or ProductionOrderStatus.Completed;

    /// <summary>Неделя «08.12 — 14.12.2026».</summary>
    public static string WeekLabel(DateOnly weekStart) => $"{weekStart:dd.MM} — {weekStart.AddDays(6):dd.MM.yyyy}";

    /// <summary>Даты через запятую по порядку: «15.12, 16.12».</summary>
    public static string DatesLabel(IEnumerable<DateOnly> dates) => string.Join(", ", dates.Distinct().Order().Select(d => $"{d:dd.MM}"));

    /// <summary>Заголовок уведомления «Изменился дневной план: Цех кексов, 15.12, 16.12».</summary>
    public static string DayChangedTitle(string workshop, IEnumerable<DateOnly> dates) => $"Изменился дневной план: {workshop}, {DatesLabel(dates)}";

    /// <summary>Заголовок уведомления «Не выполнен план: Цех кексов, 15.12» (не с «План …» — короткие шаблоны «План {…}» перехватили бы перевод).</summary>
    public static string MissedTitle(string workshop, DateOnly date) => $"Не выполнен план: {workshop}, {date:dd.MM}";

    /// <summary>
    /// План дня не выполнен: продукты дня, где факт меньше плана. Факт продукта — годный выход закрытых и утверждённых смен его заданий
    /// (без отменённых заданий); продукт без задания — факт 0.
    /// </summary>
    public static IReadOnlyList<MissedProduct> Missed(IEnumerable<(string Product, string Unit, decimal Plan, decimal Fact)> rows) =>
        rows.Where(r => r.Plan > 0 && r.Fact < r.Plan)
            .GroupBy(r => (r.Product, r.Unit))
            .Select(g => new MissedProduct(g.Key.Product, g.Key.Unit, g.Sum(r => r.Plan), g.Sum(r => r.Fact)))
            .OrderBy(m => m.Fact / m.Plan).ThenBy(m => m.Product, StringComparer.CurrentCulture).ToList();

    /// <summary>«Кекс шоколадный»: выпущено 240 из 1 000 кг (24 %).</summary>
    public static string MissedLine(MissedProduct m) =>
        $"«{m.Product}»: выпущено {ProcurementRules.Quantity(m.Fact)} из {ProcurementRules.Quantity(m.Plan)} {m.Unit} ({ProcurementRules.Quantity(decimal.Round(m.Fact / m.Plan * 100, 1))} %)";
}

/// <summary>Невыполненный продукт дня: план и факт в единице продукта.</summary>
public sealed record MissedProduct(string Product, string Unit, decimal Plan, decimal Fact);
