using System.Text.RegularExpressions;

namespace OneBase.Application.Recruitment;

/// <summary>
/// Кандидат спрашивает, где офис: просит локацию или адрес, спрашивает, где находитесь, как добраться, где будет собеседование (русский,
/// узбекский латиницей и кириллицей). Подстраховка к решению модели (office_location): по любому из них AI-рекрутер отправляет точку офиса.
/// «Скину свою локацию», «мой адрес …», присланная кандидатом геопозиция — не вопрос об офисе.
/// </summary>
public static partial class OfficeLocationRules
{
    public static bool Asks(string? text)
    {
        // Кандидат сам прислал геопозицию («📍 Локация · на карте») — это не вопрос; решает модель по смыслу.
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith("📍", StringComparison.Ordinal))
        {
            return false;
        }

        var t = text.ToLowerInvariant().Replace('ё', 'е').Replace('ʻ', '\'').Replace('‘', '\'').Replace('’', '\'').Replace('`', '\'');
        return Location().IsMatch(t) || Where().IsMatch(t) || Address().IsMatch(t);
    }

    /// <summary>Локация, геолокация, точка на карте (не своя).</summary>
    [GeneratedRegex(@"(?<!(сво[юея]|мо[юяей]|моё|o'z|mening|ўз|менинг)\s+)\b((гео)?локац|(geo)?lokats|lokaciya|локейшн|location|точк\w*\s+на\s+карт|xaritada|харитада)")]
    private static partial Regex Location();

    /// <summary>Где вы находитесь, где офис, как добраться, где будет собеседование; qayerda joylashgan, ofis qayerda, qanday borsa bo'ladi.</summary>
    [GeneratedRegex(@"где\s+(вы\s+|у\s+вас\s+|же\s+)?(наход|располож|ваш\s+офис|офис|компан|будет\s+собесед|будет\s+интервью|проход\w*\s+собесед|собесед)" +
                    @"|офис\w*\s+(где|находит|располож)|как\s+(к\s+вам\s+|до\s+вас\s+|до\s+офиса\s+)?(доехать|добраться|проехать|пройти|найти\s+(вас|офис))" +
                    @"|в\s+как\w+\s+районе\s+(вы|офис|наход)" +
                    @"|(ofis|офис)\w*\s+(qayer|қаер|каер)|qayerda(siz|\s+joylash)|қаерда(сиз|\s+жойлаш)|каерда(сиз|\s+жойлаш)|qanday\s+bor|қандай\s+бор")]
    private static partial Regex Where();

    /// <summary>Адрес офиса: «адрес?», «ваш адрес», «скиньте адрес», «адрес офиса», «manzilni yuboring», «ofis manzili».</summary>
    [GeneratedRegex(@"(?<!(мой|свой|мои|men|mening|менинг)\s+)(адрес|manzil|манзил)\w*\s*(\?|офис|ofis|компан|фирм|ваш|у\s+вас|qayer|қаер|yubor|юбор|ayt|айт|tashla|ташла)" +
                    @"|(ваш|вашего|вашей|компании|офиса|фирмы)\s+адрес" +
                    @"|(скиньте|скинете|отправьте|пришлите|подскажите|напишите|дайте|скажите|какой|можно)\s+(\S+\s+)?(адрес|локац|геолок)" +
                    @"|(ofis|офис|kompaniya|компания)\w*\s+(manzil|манзил)")]
    private static partial Regex Address();
}
