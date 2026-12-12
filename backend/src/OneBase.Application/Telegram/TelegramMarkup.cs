using System.Text;
using System.Text.RegularExpressions;

namespace OneBase.Application.Telegram;

/// <summary>
/// Текст с emoji: обрезка без разрыва символа. Emoji — это часто пара суррогатов UTF-16 (😀), иногда последовательность с соединителем
/// (👨‍👩‍👧) или модификатором цвета кожи; обычный <c>s[..n]</c> может разрезать её посередине, и в базе и в Telegram окажется «�».
/// </summary>
public static class SafeText
{
    /// <summary>Не длиннее max символов UTF-16, не разрывая emoji и составные символы; обрезанное — с «…», если ellipsis.</summary>
    public static string Cut(string text, int max, bool ellipsis = false)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var limit = ellipsis ? Math.Max(0, max - 1) : max;
        var sb = new StringBuilder(limit);
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            var element = e.GetTextElement();
            if (sb.Length + element.Length > limit)
            {
                break;
            }

            sb.Append(element);
        }

        return ellipsis ? sb.ToString().TrimEnd() + "…" : sb.ToString();
    }

    /// <summary>Строка без одиночных суррогатов (битых половинок emoji) — их заменяет «�» только там, где они уже испорчены.</summary>
    public static string Clean(string text)
    {
        var bad = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                bad = true;
                break;
            }
        }

        if (!bad)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                sb.Append(text, i, 2);
                i++;
            }
            else
            {
                sb.Append(char.IsSurrogate(text[i]) ? '�' : text[i]);
            }
        }

        return sb.ToString();
    }
}

/// <summary>Отрезок форматирования сообщения Telegram (как в MessageEntity): тип, смещение и длина в символах UTF-16, ссылка.</summary>
public sealed record TelegramTextStyle(string Type, int Offset, int Length, string? Url = null);

/// <summary>
/// Простая разметка сообщений HR (как в мессенджерах): **жирный**, __курсив__, ~~зачёркнутый~~, `код`, [текст](https://ссылка). Исходящее с
/// разметкой уходит в Telegram форматированным (HTML-сущности Telegram, остальной текст экранируется — «&lt;3» и «&amp;» не ломают отправку);
/// без разметки — как есть. Входящее форматирование Telegram (жирный, курсив, код, ссылки) превращается в ту же разметку — HR видит его в
/// переписке. Emoji, в том числе Telegram Custom Emoji (в тексте у них есть обычный emoji-заменитель), и переносы строк сохраняются.
/// </summary>
public static partial class TelegramMarkup
{
    /// <summary>Есть ли в тексте разметка, которую стоит отправлять форматированной.</summary>
    public static bool HasMarkup(string? text) => !string.IsNullOrEmpty(text) && MarkupPattern().IsMatch(text);

    /// <summary>Разметка → HTML Telegram (b, i, s, code, a). Без разметки — null (отправлять обычным текстом).</summary>
    public static string? ToHtml(string? text)
    {
        if (!HasMarkup(text))
        {
            return null;
        }

        var sb = new StringBuilder(text!.Length + 32);
        var last = 0;
        foreach (Match m in MarkupPattern().Matches(text))
        {
            sb.Append(Escape(text[last..m.Index]));
            if (m.Groups["bold"].Success)
            {
                sb.Append("<b>").Append(Escape(m.Groups["bold"].Value)).Append("</b>");
            }
            else if (m.Groups["italic"].Success)
            {
                sb.Append("<i>").Append(Escape(m.Groups["italic"].Value)).Append("</i>");
            }
            else if (m.Groups["strike"].Success)
            {
                sb.Append("<s>").Append(Escape(m.Groups["strike"].Value)).Append("</s>");
            }
            else if (m.Groups["code"].Success)
            {
                sb.Append("<code>").Append(Escape(m.Groups["code"].Value)).Append("</code>");
            }
            else
            {
                sb.Append("<a href=\"").Append(Escape(m.Groups["url"].Value)).Append("\">")
                    .Append(Escape(m.Groups["label"].Value)).Append("</a>");
            }

            last = m.Index + m.Length;
        }

        sb.Append(Escape(text[last..]));
        return sb.ToString();
    }

    /// <summary>Экранирование для HTML Telegram: только &amp;, &lt;, &gt; и кавычка — emoji и кириллица остаются символами.</summary>
    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>Входящее форматирование Telegram → разметка. Неизвестные типы (упоминания, хэштеги, custom emoji) — текст как есть.</summary>
    public static string FromStyles(string text, IReadOnlyList<TelegramTextStyle> styles)
    {
        var usable = styles.Where(s => s.Length > 0 && s.Offset >= 0 && s.Offset + s.Length <= text.Length && Marks(s) is not null)
            .OrderBy(s => s.Offset).ToList();
        if (usable.Count == 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length + usable.Count * 6);
        var at = 0;
        foreach (var s in usable)
        {
            if (s.Offset < at)
            {
                continue; // вложенное форматирование — внешнее важнее
            }

            var (open, close) = Marks(s)!.Value;
            sb.Append(text, at, s.Offset - at);
            var inner = text.Substring(s.Offset, s.Length);
            // Пробелы по краям — за пределами разметки (иначе «** жирный**» не распознаётся).
            var lead = inner.Length - inner.TrimStart().Length;
            var trail = inner.Length - inner.TrimEnd().Length;
            var core = inner.Trim();
            sb.Append(inner, 0, lead);
            sb.Append(core.Length == 0 ? string.Empty : open + core + close);
            sb.Append(inner, inner.Length - trail, trail);
            at = s.Offset + s.Length;
        }

        sb.Append(text, at, text.Length - at);
        return sb.ToString();
    }

    private static (string Open, string Close)? Marks(TelegramTextStyle s) => s.Type switch
    {
        "bold" => ("**", "**"),
        "italic" => ("__", "__"),
        "strike" => ("~~", "~~"),
        "code" => ("`", "`"),
        "url" when s.Url is { Length: > 0 } url && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" => ("[", $"]({url})"),
        _ => null,
    };

    [GeneratedRegex(@"\*\*(?<bold>[^*\n][^*]*?)\*\*|__(?<italic>[^_\n][^_]*?)__|~~(?<strike>[^~\n][^~]*?)~~|`(?<code>[^`\n]+)`|\[(?<label>[^\]\n]+)\]\((?<url>https?://[^\s)]+)\)")]
    private static partial Regex MarkupPattern();
}
