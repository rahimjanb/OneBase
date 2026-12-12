using System.Globalization;
using System.Text.RegularExpressions;

namespace OneBase.Application.Telegram;

/// <summary>
/// Точка на карте из того, что вставил сотрудник: координаты «41.311081, 69.240562» (или с десятичной запятой) или полная ссылка из Google Карт, Яндекс Карт, 2ГИС,
/// OpenStreetMap. Короткие ссылки (maps.app.goo.gl, yandex…/maps/-/…) без сети не раскрыть — их не принимаем, просим полную или координаты.
/// Описание точки для истории переписки — одинаковое у отправленной и у вернувшейся из Telegram (эхо исходящего), чтобы не было дублей.
/// </summary>
public static partial class MapPoints
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private const string Num = @"(-?\d{1,3}(?:\.\d+)?)";

    public const string Hint = "Точка на карте: координаты «41.311081, 69.240562» или полная ссылка из Google Карт, Яндекс Карт или 2ГИС.";

    /// <summary>Широта и долгота; null — не похоже на точку (или короткая ссылка).</summary>
    public static (double Latitude, double Longitude)? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var text = input.Trim();
        try
        {
            text = Uri.UnescapeDataString(text);
        }
        catch (UriFormatException)
        {
            // не ссылка — как есть
        }

        var lower = text.ToLowerInvariant();
        var lonFirst = lower.Contains("yandex", StringComparison.Ordinal) || lower.Contains("2gis", StringComparison.Ordinal);

        // Google: место — !3d<широта>!4d<долгота> (точнее, чем центр карты @…).
        if (Match(GooglePlace(), text, latFirst: true) is { } place)
        {
            return place;
        }

        if (lonFirst)
        {
            // Яндекс: pt= / whatshere[point]= / ll= — «долгота,широта»; 2ГИС: m=… или …/geo/…/<долгота>,<широта>.
            foreach (var regex in new[] { YandexPoint(), YandexWhatsHere(), YandexLl(), TwoGisM(), TwoGisPath() })
            {
                if (Match(regex, text, latFirst: false) is { } p)
                {
                    return p;
                }
            }

            return null;
        }

        foreach (var regex in new[] { GoogleAt(), GoogleQuery(), OsmMarker() })
        {
            if (Match(regex, text, latFirst: true) is { } p)
            {
                return p;
            }
        }

        if (OsmHash().Match(text) is { Success: true } hash)
        {
            return Valid(hash.Groups[1].Value, hash.Groups[2].Value);
        }

        if (Plain().Match(text) is { Success: true } plain)
        {
            return Valid(plain.Groups[1].Value, plain.Groups[2].Value);
        }

        // Десятичная запятая: «41,354745, 69,238811», «41,354745 69,238811».
        return PlainComma().Match(text) is { Success: true } c
            ? Valid($"{c.Groups[1].Value}.{c.Groups[2].Value}", $"{c.Groups[3].Value}.{c.Groups[4].Value}")
            : null;
    }

    /// <summary>Координаты для поля настроек: «41.311081, 69.240562».</summary>
    public static string Format(double latitude, double longitude) =>
        $"{latitude.ToString("0.######", Inv)}, {longitude.ToString("0.######", Inv)}";

    /// <summary>Ссылка на точку в Google Картах (проверить точку, ссылка в истории переписки).</summary>
    public static string Link(double latitude, double longitude) =>
        $"https://maps.google.com/?q={latitude.ToString("0.######", Inv)},{longitude.ToString("0.######", Inv)}";

    /// <summary>Строка истории переписки: «📍 Офис — адрес · [на карте](ссылка)».</summary>
    public static string Describe(TelegramLocation location)
    {
        var name = string.Join(" — ", new[] { location.Title, location.Address }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        return $"📍 {(name.Length > 0 ? name : "Локация")} · [на карте]({Link(location.Latitude, location.Longitude)})";
    }

    private static (double, double)? Match(Regex regex, string text, bool latFirst)
    {
        var m = regex.Match(text);
        if (!m.Success)
        {
            return null;
        }

        return latFirst ? Valid(m.Groups[1].Value, m.Groups[2].Value) : Valid(m.Groups[2].Value, m.Groups[1].Value);
    }

    private static (double, double)? Valid(string lat, string lon)
    {
        if (!double.TryParse(lat, NumberStyles.Float, Inv, out var la) || !double.TryParse(lon, NumberStyles.Float, Inv, out var lo))
        {
            return null;
        }

        return la is >= -90 and <= 90 && lo is >= -180 and <= 180 && (la != 0 || lo != 0) ? (Math.Round(la, 7), Math.Round(lo, 7)) : null;
    }

    [GeneratedRegex(@"!3d" + Num + @"!4d" + Num)]
    private static partial Regex GooglePlace();

    [GeneratedRegex(@"@" + Num + @",\s*" + Num)]
    private static partial Regex GoogleAt();

    [GeneratedRegex(@"[?&](?:q|query|ll|center|destination|daddr)=(?:loc:)?" + Num + @",\s*" + Num)]
    private static partial Regex GoogleQuery();

    [GeneratedRegex(@"[?&]mlat=" + Num + @"&mlon=" + Num)]
    private static partial Regex OsmMarker();

    [GeneratedRegex(@"#map=\d{1,2}/" + Num + "/" + Num)]
    private static partial Regex OsmHash();

    [GeneratedRegex(@"[?&]pt=" + Num + "," + Num)]
    private static partial Regex YandexPoint();

    [GeneratedRegex(@"whatshere\[point\]=" + Num + "," + Num)]
    private static partial Regex YandexWhatsHere();

    [GeneratedRegex(@"[?&]ll=" + Num + "," + Num)]
    private static partial Regex YandexLl();

    [GeneratedRegex(@"[?&]m=" + Num + "," + Num)]
    private static partial Regex TwoGisM();

    [GeneratedRegex(@"/" + Num + "," + Num + @"(?:[/?#]|$)")]
    private static partial Regex TwoGisPath();

    [GeneratedRegex(@"^\s*(-?\d{1,2}(?:\.\d+)?)°?\s*[NnСс]?\s*[,;\s]\s*(-?\d{1,3}(?:\.\d+)?)°?\s*[EeВв]?\s*$")]
    private static partial Regex Plain();

    [GeneratedRegex(@"^\s*(-?\d{1,2}),(\d+)(?:\s*;\s*|,\s+|\s+)(-?\d{1,3}),(\d+)\s*$")]
    private static partial Regex PlainComma();
}
