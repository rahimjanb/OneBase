using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Domain.Hr;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment;

/// <summary>
/// Регион работы вакансии на трёх языках кандидата и откуда он взят: title — название вакансии, request — регион ставки оргструктуры, по
/// которой открыта вакансия (заявка на сотрудника), city — поле «Город», text — описание или условия (когда города нет).
/// </summary>
public sealed record VacancyRegion(string Ru, string UzLatn, string UzCyrl, string Source)
{
    public string Name(CandidateLang lang) => CandidateLanguages.Pick(lang, Ru, UzLatn, UzCyrl);
}

/// <summary>Место из справочника: русское название (как в оргструктуре), узбекские латиница и кириллица, другие написания.</summary>
public sealed record VacancyPlace(string Ru, string UzLatn, string UzCyrl, params string[] Aliases)
{
    /// <summary>Район Ташкента — в названии для кандидата добавляется город.</summary>
    public bool TashkentDistrict { get; init; }

    /// <summary>Сам город Ташкент: «Ташкентская область» — уже не он.</summary>
    public bool TashkentCity { get; init; }

    public IEnumerable<string> Spellings => new[] { Ru, UzLatn, UzCyrl }.Concat(Aliases);
}

/// <summary>
/// Где работа по вакансии — из данных самой вакансии, без отдельного справочника территорий: регионы «Оргструктуры» HR (их названия и части
/// через «·») и районы Ташкента; названия сравниваются по словам с большой буквы, с падежами («в Чирчике», «Янгиюлю»), прилагательными
/// («Чиланзарский район») и узбекским написанием («Chirchiq», «Чирчиқ»). Не нашлось — поле «Город» как есть.
/// </summary>
public static class VacancyPlaces
{
    /// <summary>Известные написания регионов «Оргструктуры» и районов Ташкента (регион, которого здесь нет, ищется по русскому названию).</summary>
    public static readonly IReadOnlyList<VacancyPlace> Known =
    [
        new("Ташкент город", "Toshkent shahri", "Тошкент шаҳри", "Ташкент", "Toshkent", "Тошкент", "Tashkent") { TashkentCity = true },
        new("Чирчик", "Chirchiq", "Чирчиқ"),
        new("Кибрай", "Qibray", "Қибрай"),
        new("Алмалык", "Olmaliq", "Олмалиқ"),
        new("Ахангаран", "Ohangaron", "Оҳангарон"),
        new("Ангрен", "Angren", "Ангрен"),
        new("Пискент", "Piskent", "Пискент"),
        new("Бука", "Bo'ka", "Бўка"),
        new("Нурафшон", "Nurafshon", "Нурафшон", "Нурафшан"),
        new("Бекабад", "Bekobod", "Бекобод"),
        new("Зафар", "Zafar", "Зафар"),
        new("Ширин", "Shirin", "Ширин"),
        new("Янгиюль", "Yangiyo'l", "Янгийўл"),
        new("Зангиота", "Zangiota", "Зангиота", "Зангиата"),
        new("Назарбек", "Nazarbek", "Назарбек"),
        new("Килес", "Keles", "Келес"),
        new("Сырдарья", "Sirdaryo", "Сирдарё"),
        new("Коканд", "Qo'qon", "Қўқон"),
        new("Фергана", "Farg'ona", "Фарғона"),
        new("Маргилан", "Marg'ilon", "Марғилон"),
        new("Наманган", "Namangan", "Наманган"),
        new("Андижан", "Andijon", "Андижон"),
        new("Термез", "Termiz", "Термиз"),
        new("Денау", "Denov", "Денов"),
        new("Карши", "Qarshi", "Қарши"),
        new("Шахрисабз", "Shahrisabz", "Шаҳрисабз"),
        new("Самарканд", "Samarqand", "Самарқанд"),
        new("Джизак", "Jizzax", "Жиззах"),
        new("Нукус", "Nukus", "Нукус"),
        new("Хорезм", "Xorazm", "Хоразм"),
        new("Бухара", "Buxoro", "Бухоро"),
        new("Навои", "Navoiy", "Навоий"),
        new("Алмазарский район", "Olmazor tumani", "Олмазор тумани", "Алмазар", "Олмазор", "Olmazor") { TashkentDistrict = true },
        new("Бектемирский район", "Bektemir tumani", "Бектемир тумани", "Бектемир", "Bektemir") { TashkentDistrict = true },
        new("Мирабадский район", "Mirobod tumani", "Миробод тумани", "Мирабад", "Миробод", "Mirobod") { TashkentDistrict = true },
        new("Мирзо-Улугбекский район", "Mirzo Ulug'bek tumani", "Мирзо Улуғбек тумани", "Мирзо-Улугбек", "Мирзо Улуғбек", "Mirzo Ulug'bek")
            { TashkentDistrict = true },
        new("Сергелийский район", "Sergeli tumani", "Сергели тумани", "Сергели", "Sergeli") { TashkentDistrict = true },
        new("Учтепинский район", "Uchtepa tumani", "Учтепа тумани", "Учтепа", "Uchtepa") { TashkentDistrict = true },
        new("Чиланзарский район", "Chilonzor tumani", "Чилонзор тумани", "Чиланзар", "Чилонзор", "Chilonzor") { TashkentDistrict = true },
        new("Шайхантахурский район", "Shayxontohur tumani", "Шайхонтоҳур тумани", "Шайхантахур", "Шайхонтоҳур", "Shayxontohur") { TashkentDistrict = true },
        new("Юнусабадский район", "Yunusobod tumani", "Юнусобод тумани", "Юнусабад", "Юнусобод", "Yunusobod") { TashkentDistrict = true },
        new("Яккасарайский район", "Yakkasaroy tumani", "Яккасарой тумани", "Яккасарай", "Яккасарой", "Yakkasaroy") { TashkentDistrict = true },
        new("Яшнабадский район", "Yashnobod tumani", "Яшнобод тумани", "Яшнабад", "Яшнобод", "Yashnobod") { TashkentDistrict = true },
        new("Янгихаётский район", "Yangihayot tumani", "Янгиҳаёт тумани", "Янгихаёт", "Янгиҳаёт", "Yangihayot") { TashkentDistrict = true },
    ];

    private static readonly string[] AdjectiveEndings = ["ского", "скому", "ском", "ский", "ская", "ское", "ской", "скую", "ские", "ских"];
    private static readonly string[] RegionWords = ["обл", "вилоят", "viloyat", "region"];

    /// <summary>Окончания падежей: русские и узбекские (латиница и кириллица).</summary>
    private static readonly HashSet<string> CaseEndings = new(StringComparer.Ordinal)
    {
        "а", "е", "и", "у", "ю", "я", "ы", "ом", "ем", "ой", "ей", "ью",
        "da", "ga", "ka", "dan", "ni", "ning", "dagi", "lik", "liklar",
        "да", "га", "ка", "дан", "ни", "нинг", "даги", "лик", "ликлар",
    };

    /// <summary>
    /// Справочник для поиска: известные места и части регионов «Оргструктуры» («Янгиюль · Зангиота» — два места); регион, которого нет в
    /// известных, — по русскому названию.
    /// </summary>
    public static IReadOnlyList<VacancyPlace> With(IEnumerable<string> orgRegionTitles)
    {
        var list = Known.ToList();
        foreach (var part in orgRegionTitles.SelectMany(Parts))
        {
            if (Lookup(part) is null && list.All(p => Fold(p.Ru) != Fold(part)))
            {
                list.Add(new VacancyPlace(part, part, part));
            }
        }

        return list;
    }

    /// <summary>Части региона «Оргструктуры»: «Янгиюль · Зангиота · Назарбек · Килес» → четыре места.</summary>
    public static IEnumerable<string> Parts(string title) => title.Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Известное место по любому написанию.</summary>
    public static VacancyPlace? Lookup(string name)
    {
        var key = Fold(name);
        return Known.FirstOrDefault(p => p.Spellings.Any(s => Fold(s) == key));
    }

    /// <summary>Места, названные в тексте, по порядку первого упоминания; район Ташкента вытесняет сам «Ташкент».</summary>
    public static List<VacancyPlace> Find(string? text, IReadOnlyList<VacancyPlace> places)
    {
        var words = Words(text);
        var found = new List<(int At, VacancyPlace Place)>();
        foreach (var place in places)
        {
            foreach (var spelling in place.Spellings.Distinct(StringComparer.Ordinal))
            {
                var name = Words(spelling).Select(w => w.Key).ToList();
                if (name.Count == 0)
                {
                    continue;
                }

                for (var i = 0; i + name.Count <= words.Count; i++)
                {
                    if (!words[i].Capital || !Same(words, i, name))
                    {
                        continue;
                    }

                    var next = i + name.Count < words.Count ? words[i + name.Count].Key : null;
                    if (place.TashkentCity && next is not null && RegionWords.Any(r => next.StartsWith(r, StringComparison.Ordinal)))
                    {
                        continue; // «Ташкентская область» — не город
                    }

                    found.Add((i, place));
                    break;
                }
            }
        }

        var result = found.OrderBy(f => f.At).Select(f => f.Place).Distinct().ToList();
        if (result.Any(p => p.TashkentDistrict))
        {
            result.RemoveAll(p => p.TashkentCity);
        }

        return result;
    }

    /// <summary>Регион для кандидата из найденных мест (на каждом языке — через запятую).</summary>
    public static VacancyRegion Region(IReadOnlyList<VacancyPlace> found, string source)
    {
        string Join(Func<VacancyPlace, string> name, string city) =>
            string.Join(", ", found.Select(p => p.TashkentDistrict ? $"{name(p)} ({city})" : p.TashkentCity ? city : name(p)));
        return new VacancyRegion(Join(p => p.Ru, "Ташкент"), Join(p => p.UzLatn, "Toshkent"), Join(p => p.UzCyrl, "Тошкент"), source);
    }

    /// <summary>
    /// Регион вакансии: районы, указанные в вакансии; иначе место в названии; иначе регион ставки «Оргструктуры» (заявка на сотрудника); иначе
    /// поле «Город» (узнанное место или как написано); нет города — место из описания, требований или условий. Ничего — null.
    /// </summary>
    public static VacancyRegion? Resolve(Vacancy v, string? orgRegion, IReadOnlyList<VacancyPlace> places)
    {
        // Районы, указанные в вакансии, — главнее всего: AI называет именно их (известные — на языке кандидата, остальные как написаны).
        if (v.Districts.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } districts)
        {
            return Region(districts.Select(d => Lookup(d) ?? places.FirstOrDefault(x => Fold(x.Ru) == Fold(d)) ?? new VacancyPlace(d, d, d)).ToList(), "districts");
        }

        if (Find(v.Title, places) is { Count: > 0 } inTitle)
        {
            return Region(inTitle, "title");
        }

        if (!string.IsNullOrWhiteSpace(orgRegion))
        {
            var parts = Parts(orgRegion).Select(p => Lookup(p) ?? places.FirstOrDefault(x => Fold(x.Ru) == Fold(p)) ?? new VacancyPlace(p, p, p)).ToList();
            if (parts.Count > 0)
            {
                return Region(parts, "request");
            }
        }

        if (!string.IsNullOrWhiteSpace(v.City))
        {
            return Find(v.City, places) is { Count: > 0 } inCity ? Region(inCity, "city") : new VacancyRegion(v.City.Trim(), v.City.Trim(), v.City.Trim(), "city");
        }

        return Find($"{v.Description}\n{v.Requirements}\n{v.Conditions}", places) is { Count: > 0 } inText ? Region(inText.Take(3).ToList(), "text") : null;
    }

    private static bool Same(List<(string Key, bool Capital)> words, int at, List<string> name)
    {
        for (var k = 0; k < name.Count - 1; k++)
        {
            if (words[at + k].Key != name[k])
            {
                return false;
            }
        }

        var word = Adjective(words[at + name.Count - 1].Key);
        var last = name[^1];
        if (word == last)
        {
            return true;
        }

        // Падеж: «Чирчике», «Янгиюлю», «Фергане», «Chirchiqda» — основа места (без конечной гласной или «ь») и окончание из списка. Короткие
        // названия («Ширин», «Нукус») — только целиком: «Ширина» — не место.
        if (last.Length < 6)
        {
            return false;
        }

        var stem = "аеёиоуыэюяьй".Contains(last[^1]) ? last[..^1] : last;
        return word.StartsWith(stem, StringComparison.Ordinal) && CaseEndings.Contains(word[stem.Length..]);
    }

    /// <summary>«чиланзарский» → «чиланзар».</summary>
    private static string Adjective(string word)
    {
        foreach (var end in AdjectiveEndings)
        {
            if (word.Length > end.Length + 3 && word.EndsWith(end, StringComparison.Ordinal))
            {
                return word[..^end.Length];
            }
        }

        return word;
    }

    /// <summary>Слова текста: ключ сравнения (строчные, ё → е, узбекские буквы как русские, без апострофов) и с большой ли буквы.</summary>
    private static List<(string Key, bool Capital)> Words(string? text)
    {
        var result = new List<(string, bool)>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && (char.IsLetter(text[i]) || IsApostrophe(text[i]) && start >= 0 && i + 1 < text.Length && char.IsLetter(text[i + 1]));
            if (letter && start < 0)
            {
                start = i;
            }
            else if (!letter && start >= 0)
            {
                var word = text[start..i];
                result.Add((Fold(word), char.IsUpper(word[0])));
                start = -1;
            }
        }

        return result;
    }

    private static bool IsApostrophe(char c) => c is '\'' or 'ʻ' or 'ʼ' or '’' or '‘' or '`';

    private static string Fold(string text)
    {
        var chars = new List<char>(text.Length);
        foreach (var ch in text.ToLowerInvariant())
        {
            if (IsApostrophe(ch))
            {
                continue;
            }

            chars.Add(ch switch
            {
                'ё' => 'е',
                'ў' => 'у',
                'қ' => 'к',
                'ғ' => 'г',
                'ҳ' => 'х',
                '-' => ' ',
                _ => ch,
            });
        }

        return string.Join(' ', new string([.. chars]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

/// <summary>Регионы вакансий — из их данных и заявок на сотрудника (узел-регион «Оргструктуры»), без отдельного справочника территорий.</summary>
public sealed class VacancyRegions(IAppDbContext db)
{
    /// <summary>
    /// Районы работы по ставке «Оргструктуры» (заявка на сотрудника): части названия ближайшего сверху региона — «Янгиюль · Зангиота · Назарбек»
    /// → три района. Узла нет или он не в регионе — пусто.
    /// </summary>
    public static async Task<List<string>> OrgDistrictsAsync(IAppDbContext db, Guid? nodeId, CancellationToken ct)
    {
        for (var depth = 0; nodeId is { } id && depth < 20; depth++)
        {
            var node = await db.HrOrgNodes.AsNoTracking().Where(n => n.Id == id).Select(n => new { n.Kind, n.Title, n.ParentId }).FirstOrDefaultAsync(ct);
            if (node is null)
            {
                break;
            }

            if (node.Kind == HrOrgKinds.Region)
            {
                return VacancyPlaces.Parts(node.Title).ToList();
            }

            nodeId = node.ParentId;
        }

        return [];
    }

    public async Task<VacancyRegion?> ForAsync(Vacancy? vacancy, CancellationToken ct) =>
        vacancy is null ? null : (await ForAsync([vacancy], ct)).GetValueOrDefault(vacancy.Id);

    public async Task<IReadOnlyDictionary<Guid, VacancyRegion>> ForAsync(IEnumerable<Vacancy?> vacancies, CancellationToken ct)
    {
        var list = vacancies.OfType<Vacancy>().DistinctBy(v => v.Id).ToList();
        if (list.Count == 0)
        {
            return new Dictionary<Guid, VacancyRegion>();
        }

        var nodes = await db.HrOrgNodes.AsNoTracking().Select(n => new { n.Id, n.ParentId, n.Kind, n.Title }).ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        var requestIds = list.Where(v => v.HiringRequestId != null).Select(v => v.HiringRequestId!.Value).Distinct().ToList();
        var requests = requestIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await db.HiringRequests.AsNoTracking().Where(r => requestIds.Contains(r.Id) && r.OrgNodeId != null)
                .ToDictionaryAsync(r => r.Id, r => r.OrgNodeId!.Value, ct);
        var places = VacancyPlaces.With(nodes.Where(n => n.Kind == HrOrgKinds.Region).Select(n => n.Title));

        // Узел ставки — регион или роль внутри региона: регион — ближайший сверху.
        string? RegionOf(Guid? nodeId)
        {
            for (var depth = 0; nodeId is { } id && byId.TryGetValue(id, out var node) && depth < 20; depth++)
            {
                if (node.Kind == HrOrgKinds.Region)
                {
                    return node.Title;
                }

                nodeId = node.ParentId;
            }

            return null;
        }

        var result = new Dictionary<Guid, VacancyRegion>();
        foreach (var v in list)
        {
            var org = v.HiringRequestId is { } r && requests.TryGetValue(r, out var node) ? RegionOf(node) : null;
            if (VacancyPlaces.Resolve(v, org, places) is { } region)
            {
                result[v.Id] = region;
            }
        }

        return result;
    }
}
