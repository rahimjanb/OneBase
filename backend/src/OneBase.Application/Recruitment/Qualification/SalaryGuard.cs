using System.Globalization;
using System.Text.RegularExpressions;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment.Qualification;

/// <summary>Что можно говорить о деньгах по вакансии: вилка (сум), текст вакансии (есть ли в нём бонусы, KPI), можно ли агенту называть суммы.</summary>
public sealed record SalaryCeiling(decimal? Min, decimal? Max, string VacancyText, bool CanDiscuss, string? VacancyTitle = null)
{
    public static SalaryCeiling Of(Vacancy v, bool canDiscuss) =>
        new(v.SalaryFrom, v.SalaryTo, $"{v.Title}\n{v.Description}\n{v.Requirements}\n{v.Conditions}", canDiscuss, v.Title);
}

/// <summary>Нарушение: above_max — сумма выше вакансии, no_salary — у вакансии нет зарплаты, foreign — валюта, bonus — выплата не из вакансии, not_allowed — суммы называть нельзя.</summary>
public sealed record SalaryViolation(string Kind, string Detail);

/// <summary>
/// Жёсткий контроль зарплаты в ответах AI-рекрутера — правилом, до отправки, независимо от промпта: сумма выше максимума вакансии (у вилки
/// «от X» без «до» — выше X), сумма при вакансии без зарплаты, другая валюта, бонусы, премии, KPI и «гарантированный доход», которых нет в
/// тексте вакансии, — ответ не уходит. Отрицание («бонусы не предусмотрены») и вопросы кандидату («какие KPI Вы использовали?») — не обещание.
/// </summary>
public static partial class SalaryGuard
{
    /// <summary>Меньше — не зарплата (стаж, количество точек, часы), если нет «млн» или «тыс».</summary>
    public const decimal MinSalaryAmount = 100_000;

    private static readonly string[] BonusStems =
    [
        "бонус", "преми", "kpi", "кпи", "надбав", "доплат", "процент от продаж", "% от продаж", "13-я зарплат", "тринадцат", "гарантир",
        "bonus", "mukofot", "мукофот", "premiya", "премия", "foiz", "фоиз", "kafolat", "кафолат",
    ];

    private static readonly string[] Negations =
    [
        "не ", "нет", "без ", "отсутств", "emas", "эмас", "yo'q", "йўқ", "yoq", "mavjud emas",
    ];

    /// <summary>Суммы в тексте (сум): «5 000 000», «5.000.000», «5 млн», «5,5 млн», «6–7 миллионов», «500 тыс», «500k». Мелкие числа без множителя — нет.</summary>
    public static IReadOnlyList<decimal> Amounts(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var result = new List<decimal>();
        var t = text.Replace(' ', ' ').Replace(' ', ' ');
        foreach (Match m in AmountPattern().Matches(t))
        {
            var multiplier = Multiplier(m.Groups["unit"].Value);
            foreach (var part in new[] { m.Groups["a"].Value, m.Groups["b"].Value }.Where(p => p.Length > 0))
            {
                if (Number(part, multiplier > 1) is not { } n)
                {
                    continue;
                }

                var value = n * multiplier;
                if (value >= MinSalaryAmount)
                {
                    result.Add(value);
                }
            }
        }

        return result;
    }

    private static decimal Multiplier(string unit)
    {
        var u = unit.ToLowerInvariant();
        return u.Length == 0 ? 1
            : u.StartsWith("млр", StringComparison.Ordinal) || u.StartsWith("mlrd", StringComparison.Ordinal) ? 1_000_000_000
            : u.StartsWith('м') || u.StartsWith('m') ? 1_000_000
            : 1_000; // тыс, ming, минг, k, к
    }

    /// <summary>Число: разделители тысяч (пробел, точка, запятая по 3 цифры); с множителем запятая и точка — дробная часть («5,5 млн»).</summary>
    private static decimal? Number(string raw, bool withUnit)
    {
        var s = raw.Trim();
        if (withUnit && DecimalPattern().IsMatch(s))
        {
            return decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
        }

        // 10 и больше цифр подряд без разделителей — телефон или номер документа, а не сумма зарплаты.
        var digits = new string(s.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length >= 10 && !s.Any(c => c is ' ' or '.' or ','))
        {
            return null;
        }

        return digits.Length is > 0 and <= 15 && decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>Есть ли в тексте суммы в другой валюте ($, USD, доллар, евро, рубль).</summary>
    public static bool Foreign(string text) => ForeignPattern().IsMatch(text);

    /// <summary>
    /// Нарушение в сообщениях AI (null — можно отправлять). Проверка по каждому предложению: вопросы кандидату не проверяются на бонусы
    /// (спросить «какие KPI Вы использовали?» — не обещать KPI), отрицание в предложении — не обещание.
    /// </summary>
    public static SalaryViolation? Check(IReadOnlyList<string> messages, SalaryCeiling ceiling)
    {
        var allowedText = Fold(ceiling.VacancyText);
        foreach (var message in messages)
        {
            foreach (var sentence in SentencePattern().Split(message.Replace(' ', ' ')).Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var amounts = Amounts(sentence);
                if (amounts.Count > 0 && !ceiling.CanDiscuss)
                {
                    return new SalaryViolation("not_allowed", "Агенту нельзя называть суммы зарплаты.");
                }

                if (Foreign(sentence) && sentence.Any(char.IsAsciiDigit))
                {
                    return new SalaryViolation("foreign", "Сумма в другой валюте — в вакансии зарплата в сумах.");
                }

                if (amounts.Count > 0 && ceiling.Max is null && ceiling.Min is null)
                {
                    return new SalaryViolation("no_salary", "В вакансии зарплата не указана — сумму назвать нельзя.");
                }

                var cap = ceiling.Max ?? ceiling.Min;
                if (amounts.FirstOrDefault(a => a > cap) is var over and > 0)
                {
                    return new SalaryViolation("above_max", $"Сумма {Format(over)} выше максимума вакансии {Format(cap!.Value)} сум.");
                }

                var question = sentence.TrimEnd().EndsWith('?');
                var folded = Fold(sentence);
                if (!question && BonusStems.FirstOrDefault(b => folded.Contains(b, StringComparison.Ordinal) && !allowedText.Contains(b, StringComparison.Ordinal)) is { } bonus
                    && !Negations.Any(n => folded.Contains(n, StringComparison.Ordinal)))
                {
                    return new SalaryViolation("bonus", $"«{bonus}» нет в условиях вакансии — обещать нельзя.");
                }
            }
        }

        return null;
    }

    /// <summary>Сумма для кандидата: «5 000 000».</summary>
    public static string Format(decimal amount) => amount.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

    /// <summary>Вилка вакансии словами: «от 4 000 000 до 5 000 000 сум».</summary>
    public static string? Range(CandidateLang lang, decimal? min, decimal? max)
    {
        if (min is null && max is null)
        {
            return null;
        }

        string P(string ru, string uzLatn, string uzCyrl) => CandidateLanguages.Pick(lang, ru, uzLatn, uzCyrl);
        return (min, max) switch
        {
            ({ } a, { } b) when a == b => P($"{Format(a)} сум", $"{Format(a)} so'm", $"{Format(a)} сўм"),
            ({ } a, { } b) => P($"от {Format(a)} до {Format(b)} сум", $"{Format(a)} so'mdan {Format(b)} so'mgacha", $"{Format(a)} сўмдан {Format(b)} сўмгача"),
            ({ } a, null) => P($"от {Format(a)} сум", $"{Format(a)} so'mdan", $"{Format(a)} сўмдан"),
            (null, { } b) => P($"до {Format(b)} сум", $"{Format(b)} so'mgacha", $"{Format(b)} сўмгача"),
            _ => null,
        };
    }

    /// <summary>
    /// Ответ вместо нарушения: условия вакансии без лишних обещаний. Ожидания кандидата выше — «готовы ли рассмотреть»; у вакансии нет суммы
    /// или называть нельзя — null (передать HR).
    /// </summary>
    public static string? SafeAnswer(CandidateLang lang, SalaryCeiling ceiling, bool askToConsider)
    {
        if (!ceiling.CanDiscuss || Range(lang, ceiling.Min, ceiling.Max) is not { } range)
        {
            return null;
        }

        string P(string ru, string uzLatn, string uzCyrl) => CandidateLanguages.Pick(lang, ru, uzLatn, uzCyrl);
        var head = P($"На данный момент в вакансии предусмотрена заработная плата {range}.", $"Hozircha vakansiyada ish haqi {range} qilib belgilangan.",
            $"Ҳозирча вакансияда иш ҳақи {range} қилиб белгиланган.");
        return askToConsider
            ? head + " " + P("Подскажите, готовы ли Вы рассмотреть такие условия?", "Ayting-chi, bunday shartlarni ko'rib chiqishga tayyormisiz?",
                "Айтинг-чи, бундай шартларни кўриб чиқишга тайёрмисиз?")
            : head + " " + P("Других выплат в условиях вакансии не указано.", "Vakansiya shartlarida boshqa to'lovlar ko'rsatilmagan.",
                "Вакансия шартларида бошқа тўловлар кўрсатилмаган.");
    }

    private static string Fold(string text) => text.ToLowerInvariant().Replace('ё', 'е').Replace('ʻ', '\'').Replace('’', '\'').Replace('‘', '\'');

    [GeneratedRegex(@"(?<![\d.,+])(?<a>\d{1,3}(?:[ .,]\d{3})+|\d+(?:[.,]\d{1,2})?)(?:\s*[-–—]\s*(?<b>\d{1,3}(?:[ .,]\d{3})+|\d+(?:[.,]\d{1,2})?))?(?![\d])\s*(?<unit>млрд|mlrd|млн|миллион\w*|mln|million\w*|милл\w*|тыс\w*|ming|минг|k(?![a-zа-я])|к(?![a-zа-я]))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"^\d+[.,]\d{1,2}$")]
    private static partial Regex DecimalPattern();

    [GeneratedRegex(@"\$|usd|долл|dollar|евро|eur|€|руб|rubl", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForeignPattern();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n+")]
    private static partial Regex SentencePattern();
}
