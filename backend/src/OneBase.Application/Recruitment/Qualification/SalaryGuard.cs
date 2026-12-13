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

/// <summary>
/// Нарушение: above_max — сумма выше вакансии, no_salary — у вакансии нет зарплаты, foreign — валюта, bonus — выплата не из вакансии,
/// not_allowed — суммы называть нельзя, promise_max — максимум вилки обещан сразу или как гарантированный, raise — обещано повышение или
/// пересмотр зарплаты, agree_above — согласие на ожидания кандидата выше вакансии.
/// </summary>
public sealed record SalaryViolation(string Kind, string Detail);

/// <summary>
/// Жёсткий контроль зарплаты в ответах AI-рекрутера — правилом, до отправки, независимо от промпта: сумма выше максимума вакансии (у вилки
/// «от X» без «до» — выше X), сумма при вакансии без зарплаты, другая валюта, бонусы, премии, KPI и «гарантированный доход», которых нет в
/// тексте вакансии, максимум вилки «сразу» или «гарантированно» (итоговая сумма — по опыту и итогам собеседования в пределах вилки), обещание
/// повысить или пересмотреть зарплату, согласие на ожидания выше вакансии — ответ не уходит. Отрицание («бонусы не предусмотрены») и вопросы
/// кандидату («какие KPI Вы использовали?») — не обещание.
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

    /// <summary>Обещание: «сразу», «гарантированно», «точно», «будете получать», «дадим», «с первого месяца».</summary>
    private static readonly string[] PromiseStems =
    [
        "сразу", "гарантир", "получите", "будете получать", "получать будете", "платим", "заплатим", "дадим", "с первого", "обеща",
        "darhol", "olasiz", "beramiz", "to'laymiz", "kafolat", "birinchi oydan", "дарҳол", "оласиз", "берамиз", "тўлаймиз", "кафолат",
        "биринчи ойдан",
    ];

    /// <summary>Повышение или пересмотр зарплаты (в предложении о деньгах).</summary>
    private static readonly string[] RaiseStems =
    [
        "повыс", "повышени", "подним", "увелич", "пересмотр", "индексац", "oshir", "ko'tar", "qayta ko'rib", "ошир", "кўтар", "қайта кўриб",
    ];

    private static readonly string[] MoneyStems =
    [
        "зарплат", "заработн", "оклад", "доход", "сумм", "ish haqi", "maosh", "oylik", "иш ҳақи", "маош", "ойлик",
    ];

    /// <summary>Согласие на ожидания выше вакансии: «договоримся», «без проблем», «реально».</summary>
    private static readonly string[] AgreeStems =
    [
        "договоримся", "согласуем", "без проблем", "реально", "сможем предложить", "сможем платить", "kelishamiz", "kelishib olamiz", "muammo yo'q",
        "келишамиз", "келишиб оламиз", "муаммо йўқ",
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
    public static SalaryViolation? Check(IReadOnlyList<string> messages, SalaryCeiling ceiling, string? candidateText = null)
    {
        var allowedText = Fold(ceiling.VacancyText);
        var cap0 = ceiling.Max ?? ceiling.Min;
        var candidateAbove = cap0 is { } c0 && Amounts(candidateText).Any(a => a > c0);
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
                var negated = Negations.Any(n => folded.Contains(n, StringComparison.Ordinal));
                if (!question && BonusStems.FirstOrDefault(b => folded.Contains(b, StringComparison.Ordinal) && !allowedText.Contains(b, StringComparison.Ordinal)) is { } bonus
                    && !negated)
                {
                    return new SalaryViolation("bonus", $"«{bonus}» нет в условиях вакансии — обещать нельзя.");
                }

                // Максимум вилки — не обещание: «сразу 6 млн», «гарантированно до 6 млн», «будете получать 6 млн» (без нижней границы).
                var promise = PromiseStems.Any(p => folded.Contains(p, StringComparison.Ordinal));
                var onlyMax = ceiling is { Max: { } max, Min: { } min } && min < max && amounts.Contains(max) && !amounts.Contains(min);
                if (!question && !negated && promise && (onlyMax || folded.Contains("максим", StringComparison.Ordinal) || folded.Contains("maksimal", StringComparison.Ordinal)
                                                         || folded.Contains("максимал", StringComparison.Ordinal)))
                {
                    return new SalaryViolation("promise_max", "Максимум вилки обещан сразу или как гарантированный — итоговая сумма зависит от опыта и собеседования.");
                }

                var money = amounts.Count > 0 || MoneyStems.Any(m => folded.Contains(m, StringComparison.Ordinal));
                if (!question && !negated && money && RaiseStems.FirstOrDefault(r => folded.Contains(r, StringComparison.Ordinal) && !allowedText.Contains(r, StringComparison.Ordinal)) is { } raise)
                {
                    return new SalaryViolation("raise", $"Обещание повысить или пересмотреть зарплату («{raise}…») — в условиях вакансии этого нет.");
                }

                if (!question && !negated && candidateAbove && AgreeStems.FirstOrDefault(a => folded.Contains(a, StringComparison.Ordinal)) is { } agree)
                {
                    return new SalaryViolation("agree_above", $"Согласие («{agree}») на ожидания кандидата выше максимума вакансии.");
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
    /// Ответ вместо нарушения: вилка вакансии, итоговая сумма — по опыту и собеседованию, без лишних обещаний. Ожидания кандидата выше —
    /// «Понимаю Ваши ожидания … Рассматриваете такие условия?»; у вакансии нет суммы или называть нельзя — null (передать HR).
    /// </summary>
    public static string? SafeAnswer(CandidateLang lang, SalaryCeiling ceiling, bool askToConsider)
    {
        if (!ceiling.CanDiscuss || Range(lang, ceiling.Min, ceiling.Max) is not { } range)
        {
            return null;
        }

        string P(string ru, string uzLatn, string uzCyrl) => CandidateLanguages.Pick(lang, ru, uzLatn, uzCyrl);
        var head = P($"Сейчас по этой вакансии предусмотрена зарплата {range}.", $"Hozircha bu vakansiya bo'yicha ish haqi {range} qilib belgilangan.",
            $"Ҳозирча бу вакансия бўйича иш ҳақи {range} қилиб белгиланган.");
        var final = P("Итоговая сумма зависит от опыта и результатов собеседования.", "Yakuniy summa tajriba va suhbat natijalariga bog'liq.",
            "Якуний сумма тажриба ва суҳбат натижаларига боғлиқ.");
        return askToConsider
            ? P("Понимаю Ваши ожидания.", "Kutishlaringizni tushunaman.", "Кутишларингизни тушунаман.") + $" {head} {final} " +
              P("Рассматриваете такие условия?", "Bunday shartlarni ko'rib chiqasizmi?", "Бундай шартларни кўриб чиқасизми?")
            : $"{head} {final} " + P("Других выплат в условиях вакансии не указано.", "Vakansiya shartlarida boshqa to'lovlar ko'rsatilmagan.",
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
