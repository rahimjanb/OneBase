namespace OneBase.Application.Production;

/// <summary>Подтверждённая замена для пересчёта норм: доля потребности основного (0–1), сколько альтернативы на единицу основного (единицы склада).</summary>
public sealed record SubstitutionShare(Guid MainItemId, Guid AltItemId, decimal Share, decimal Factor);

/// <summary>
/// Сколько основного можно заменить по альтернативе: осталось выдать по основному (за вычетом других предложенных замен), доля от
/// исходной потребности (MaxPercent) за вычетом уже заменённого по этой альтернативе, лимит альтернативы на задание (в её единицах склада).
/// </summary>
public sealed record SubstitutionLimitInput(decimal LeftToIssue, decimal PendingOther, decimal OriginalRequired, decimal MaxPercent, decimal UsedMain,
    decimal? MaxAltQty, decimal UsedAlt, decimal Factor);

/// <summary>
/// Расчёты замены сырья: допустимое количество, сколько альтернативы выдать, предложение при нехватке и перенос нормы основного на
/// альтернативу в сверке (норма на факт и расход по результатам смен — пропорционально заменённой доле).
/// </summary>
public static class ProductionSubstitutionMath
{
    private static decimal Round3(decimal value) => decimal.Round(value, 3, MidpointRounding.AwayFromZero);

    private static decimal Floor3(decimal value) => Math.Floor(value * 1000m) / 1000m;

    /// <summary>Коэффициент в единицах склада: единиц склада альтернативы на единицу склада основного.</summary>
    public static decimal WarehouseFactor(decimal factor, decimal unitFactor) => decimal.Round(factor * unitFactor, 6, MidpointRounding.AwayFromZero);

    /// <summary>Сколько альтернативы (её единица склада) вместо mainQty основного: штучное — вверх до целого, остальное — до трёх знаков.</summary>
    public static decimal AltQty(decimal mainQty, decimal factor, bool counted) =>
        counted ? Math.Ceiling(mainQty * factor) : Round3(mainQty * factor);

    /// <summary>Сколько основного (его единица склада) можно заменить сейчас — не меньше нуля, вниз до трёх знаков.</summary>
    public static decimal AllowedMain(SubstitutionLimitInput x)
    {
        var allowed = Math.Max(0, x.LeftToIssue - x.PendingOther);
        allowed = Math.Min(allowed, Math.Max(0, x.OriginalRequired * x.MaxPercent / 100m - x.UsedMain));
        if (x.MaxAltQty is { } max && x.Factor > 0)
        {
            allowed = Math.Min(allowed, Math.Max(0, (max - x.UsedAlt) / x.Factor));
        }

        return Floor3(allowed);
    }

    /// <summary>
    /// Предложение при нехватке: заменить нехватку основного, но не больше допустимого и не больше, чем закрывает свободная альтернатива.
    /// Нехватки нет или альтернативы нет — ноль.
    /// </summary>
    public static decimal Suggested(decimal shortage, decimal allowedMain, decimal altFree, decimal factor) =>
        shortage <= 0 || factor <= 0 ? 0 : Floor3(Math.Max(0, Math.Min(Math.Min(shortage, allowedMain), altFree / factor)));

    /// <summary>
    /// Норма с заменами: у основного остаётся незаменённая доля, альтернатива получает заменённую долю нормы основного × коэффициент (к своей
    /// норме, если она тоже в рецептуре). Доли одной позиции больше 1 не бывают — сумма ограничивается единицей.
    /// </summary>
    public static Dictionary<Guid, decimal> Apply(IReadOnlyDictionary<Guid, decimal> norms, IReadOnlyList<SubstitutionShare> shares)
    {
        var result = norms.ToDictionary(x => x.Key, x => x.Value);
        foreach (var group in shares.Where(s => s.Share > 0).GroupBy(s => s.MainItemId))
        {
            if (!norms.TryGetValue(group.Key, out var main))
            {
                continue;
            }

            var total = group.Sum(s => s.Share);
            var scale = total > 1 ? 1 / total : 1;
            foreach (var s in group)
            {
                result[s.AltItemId] = Round3(result.GetValueOrDefault(s.AltItemId) + main * s.Share * scale * s.Factor);
            }

            result[group.Key] = Round3(main * (1 - Math.Min(1, total)));
        }

        return result;
    }

    /// <summary>Доля подтверждённой замены: заменённое основное к исходной потребности основного (потребность сейчас + всё заменённое).</summary>
    public static decimal Share(decimal mainQty, decimal originalRequired) => originalRequired <= 0 ? 0 : Math.Min(1, mainQty / originalRequired);

    public static string Label(OneBase.Domain.Production.ProductionSubstitutionStatus status) => status switch
    {
        OneBase.Domain.Production.ProductionSubstitutionStatus.Pending => "Ждёт подтверждения",
        OneBase.Domain.Production.ProductionSubstitutionStatus.Approved => "Подтверждена",
        OneBase.Domain.Production.ProductionSubstitutionStatus.Rejected => "Отклонена",
        _ => "Отозвана",
    };
}
