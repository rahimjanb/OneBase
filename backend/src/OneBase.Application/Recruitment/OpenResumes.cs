using System.Text.RegularExpressions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment.Hh;

namespace OneBase.Application.Recruitment;

// ---------- «Открытые резюме»: поиск по нашей базе, ручной поиск в HH, комментарий и «сохранённые» кандидаты ----------

/// <summary>
/// Поиск по нашей базе кандидатов: Q — слова (каждое должно встретиться в тексте резюме, навыках, должностях, желаемой должности, последнем месте
/// работы или имени); Position — должность (желаемая, последняя, из разбора резюме); стаж в месяцах (от и до); Region / District — город и район
/// (поле кандидата, место из разбора резюме, все написания: «Ташкент» = «Toshkent»; район Ташкента входит в город); Skills — все перечисленные навыки
/// (И); OnlySaved — только «сохранённые»; Source — источник (hh, telegram…); ContactsOpened — только те, кому открыли контакты в HeadHunter AI Search.
/// Sort: activity, experience, saved, name.
/// </summary>
public sealed record OpenResumeQuery(
    string? Q = null,
    string? Position = null,
    int? MinExperienceMonths = null,
    int? MaxExperienceMonths = null,
    string? Region = null,
    string? District = null,
    IReadOnlyList<string>? Skills = null,
    bool OnlySaved = false,
    string? Source = null,
    string Sort = "activity",
    int Page = 1,
    int PageSize = 30,
    bool ContactsOpened = false);

/// <summary>Открытый отклик кандидата: вакансия и этап (для строки результата).</summary>
public sealed record OpenResumeApplication(Guid Id, Guid VacancyId, string VacancyCode, string VacancyTitle, string Stage, string Source);

/// <summary>
/// Строка результата: кандидат, желаемая должность и последнее место, стаж, город и район (район Ташкента в поле «Город» показывается районом),
/// навыки (первые и сколько всего), источники, «сохранён», комментарий (кто и когда изменил), открытые отклики с этапом, сколько документов,
/// отрывок резюме с найденным словом, запрет связи, когда открыли контакты в HeadHunter AI Search (null — не открывали), сколько комментариев
/// в ленте сотрудников и последний из них.
/// </summary>
public sealed record OpenResumeRow(
    Guid Id,
    string FullName,
    string? DesiredPosition,
    string? LastJob,
    int? ExperienceMonths,
    string? City,
    string? District,
    IReadOnlyList<string> Skills,
    int SkillsTotal,
    IReadOnlyList<string> Sources,
    bool Saved,
    DateTimeOffset? SavedAt,
    string? Comment,
    DateTimeOffset? CommentUpdatedAt,
    string? CommentUpdatedBy,
    IReadOnlyList<OpenResumeApplication> Applications,
    int Resumes,
    DateTimeOffset LastActivityAt,
    string? Snippet,
    bool DoNotContact,
    string? Place = null,
    DateTimeOffset? ContactsOpenedAt = null,
    int Comments = 0,
    OpenResumeLastComment? LastComment = null);

/// <summary>Последний комментарий из ленты сотрудников (для строки списка; вся лента — GET candidates/{id}/comments).</summary>
public sealed record OpenResumeLastComment(string Author, string Text, DateTimeOffset At, string? Vacancy);

public sealed record OpenResumePage(IReadOnlyList<OpenResumeRow> Items, int Total, int Page, int PageSize, bool CanManage);

/// <summary>
/// Можно ли искать в HH прямо сейчас: подключён ли HH.uz и включён, доступ к поиску по базе резюме по последней проверке (null — не проверяли),
/// сколько запросов поиска осталось на сутки по настройкам OneBase; Message — почему нельзя (для экрана).
/// </summary>
public sealed record OpenResumeHhStatus(bool Connected, bool Enabled, bool? CanSearch, int SearchesLeftToday, bool CanManage, string? Message);

/// <summary>Подсказки фильтров: города и районы (справочник мест OneBase), частые навыки базы, источники, открытые вакансии, состояние HH.</summary>
public sealed record OpenResumeOptions(
    IReadOnlyList<string> Regions,
    IReadOnlyList<string> Districts,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Sources,
    IReadOnlyList<RecruitmentOption> Vacancies,
    bool CanManage,
    OpenResumeHhStatus Hh);

/// <summary>Комментарий рекрутеров к кандидату (поле карточки).</summary>
public sealed record CandidateCommentInput(string? Text);

/// <summary>Комментарий: текст, когда и кто изменил (null при UpdatedAt — системой), может ли текущий пользователь править.</summary>
public sealed record CandidateCommentView(Guid CandidateId, string? Text, DateTimeOffset? UpdatedAt, string? UpdatedBy, bool CanEdit, int MaxLength = OpenResumeRules.CommentMax);

/// <summary>«Сохранённый» кандидат: когда и кем сохранён.</summary>
public sealed record CandidateSavedView(Guid CandidateId, bool Saved, DateTimeOffset? SavedAt, string? SavedBy);

/// <summary>
/// Ручной поиск в базе резюме HH (кнопка HR): ключевые слова (везде), должность (заголовок резюме), навыки (все — в поле «навыки»), опыт (чип: none,
/// 1, 3, 6 лет), регион (город → регион HH), район (параметра района у HH нет — его написания идут в текст, «любое из»), вакансия (необязательно —
/// для оценки соответствия по правилам), страница выдачи HH (с 0).
/// </summary>
public sealed record HhManualSearchInput(
    string? Keywords = null,
    string? Position = null,
    IReadOnlyList<string>? Skills = null,
    string? Experience = null,
    string? Region = null,
    string? District = null,
    Guid? VacancyId = null,
    int Page = 0);

/// <summary>
/// Найденное резюме HH (человек — запись «HeadHunter AI Search»): должность, город, стаж, зарплата, навыки, последние места работы, статус, запрет
/// связи, кандидат OneBase (если уже в базе) и «сохранён», свежесть, ссылка на hh.uz, соответствие вакансии (по правилам), новый ли для OneBase.
/// </summary>
public sealed record HhFoundRow(
    Guid ProspectId,
    string? Name,
    string? Title,
    string? Area,
    int? ExperienceMonths,
    int? SalaryAmount,
    string? SalaryCurrency,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Jobs,
    string Status,
    bool DoNotContact,
    Guid? CandidateId,
    bool Saved,
    DateTimeOffset? HhUpdatedAt,
    string? JobSearchStatus,
    string? Freshness,
    int? ResumeAgeDays,
    string? SiteUrl,
    int? Score,
    bool New);

/// <summary>
/// Итог ручного поиска в HH. Status: ok; not_connected — HH.uz не подключён или выключен; no_access — нет услуги доступа к базе резюме; blocked —
/// Quota Guard не пустил (суточное число запросов, пауза HH); failed — HH ответил ошибкой или не ответил. Message — для экрана; Notice — пояснение
/// при успехе (регион не найден в справочнике HH; устаревшие резюме пропущены).
/// </summary>
public sealed record HhManualSearchResult(
    string Status,
    string? Message,
    string? Notice,
    int Found,
    int Page,
    int Pages,
    int Skipped,
    IReadOnlyList<HhFoundRow> Items,
    int SearchesLeftToday);

/// <summary>«Первичный звонок пройден»: вакансия (null — вакансия соответствия, если она одна).</summary>
public sealed record HhPrimaryCallInput(Guid? VacancyId);

/// <summary>
/// Итог «Первичный звонок пройден»: кандидат и заявка; AddedToBase — человек добавлен в базу сейчас; ApplicationCreated — заявка создана (источник
/// hh, этап «Новый»); Reopened — закрытая заявка возвращена в «Новый»; AlreadyRecorded — звонок уже отмечен (повтор ничего не меняет); Stage и
/// Source — этап и источник заявки сейчас (Kanban «Кандидаты → HeadHunter» показывает New / Screening с источником hh).
/// </summary>
public sealed record HhPrimaryCallResult(
    Guid CandidateId,
    Guid ApplicationId,
    Guid VacancyId,
    string VacancyTitle,
    bool AddedToBase,
    bool ApplicationCreated,
    bool Reopened,
    bool AlreadyRecorded,
    string Stage,
    string ApplicationSource,
    bool DoNotContact);

/// <summary>Заявка после отметки первичного звонка (RecruitmentService.PrimaryCallApplicationAsync).</summary>
public sealed record PrimaryCallApplication(Guid ApplicationId, bool Created, bool Reopened, bool AlreadyRecorded, string Stage, string Source, string VacancyTitle);

/// <summary>
/// Правила «Открытых резюме» без базы: слова запроса, шаблоны LIKE, написания мест (город и районы Ташкента — <see cref="VacancyPlaces"/>), чипы стажа
/// и запрос поиска HH из формы.
/// </summary>
public static partial class OpenResumeRules
{
    /// <summary>Комментарий к кандидату — не длиннее (как поле Notes).</summary>
    public const int CommentMax = 4000;

    /// <summary>Запись истории HH и комментарий заявки при отметке «Первичный звонок пройден».</summary>
    public const string PrimaryCallComment = "Первичный звонок пройден";

    public const string PrimaryCallEvent = "primary_call";

    public const int HhPerPage = 20;

    public static readonly IReadOnlyList<string> Sorts = ["activity", "experience", "saved", "name"];

    /// <summary>Чипы стажа: без опыта (до года), от 1, 3 и 6 лет.</summary>
    public static readonly IReadOnlyList<string> ExperienceChips = ["none", "1", "3", "6"];

    /// <summary>Слова запроса: от 2 символов, без знаков по краям, без повторов, не больше 6.</summary>
    public static IReadOnlyList<string> Keywords(string? q) =>
        string.IsNullOrWhiteSpace(q)
            ? []
            : Separators().Split(q.Trim())
                .Select(w => w.Trim('.', ',', ';', ':', '!', '?', '"', '«', '»', '(', ')', '\'', '*', '%'))
                .Where(w => w.Length >= 2)
                .Select(w => w.Length > 60 ? w[..60] : w)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToList();

    /// <summary>Шаблон «содержит» для LIKE / ILIKE: %, _ и \ в тексте — буквально.</summary>
    public static string Contains(string text) =>
        "%" + text.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    /// <summary>Навыки из фильтра: каждый — нормализованный (как CandidateSkills.Normalized), без пустых и повторов, не больше 10.</summary>
    public static IReadOnlyList<string> Skills(IEnumerable<string>? skills) =>
        (skills ?? [])
            .SelectMany(s => (s ?? string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
            .Select(Screening.ScreeningRules.NormalizeSkill)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(10)
            .ToList();

    /// <summary>Чип стажа → месяцы (от, до): без опыта — до 11 месяцев включительно; 1+, 3+, 6+ лет — от 12, 36, 72.</summary>
    public static (int? Min, int? Max) Experience(string? chip) => chip switch
    {
        "none" => (null, 11),
        "1" => (12, null),
        "3" => (36, null),
        "6" => (72, null),
        null or "" => (null, null),
        _ => throw new FieldValidationException("Опыт: без опыта, от 1, 3 или 6 лет."),
    };

    /// <summary>Чип стажа → значения experience поиска HH (noExperience — меньше года).</summary>
    public static IReadOnlyList<string>? HhExperience(string? chip) => chip switch
    {
        "none" => ["noExperience"],
        "1" => ["between1And3", "between3And6", "moreThan6"],
        "3" => ["between3And6", "moreThan6"],
        "6" => ["moreThan6"],
        null or "" => null,
        _ => throw new FieldValidationException("Опыт: без опыта, от 1, 3 или 6 лет."),
    };

    /// <summary>Город для подсказок: регионы и города справочника мест (кроме районов Ташкента); сам Ташкент — «Ташкент».</summary>
    public static IReadOnlyList<string> Regions { get; } =
        VacancyPlaces.Known.Where(p => !p.TashkentDistrict).Select(p => p.TashkentCity ? "Ташкент" : p.Ru).ToList();

    /// <summary>Районы Ташкента для подсказок.</summary>
    public static IReadOnlyList<string> Districts { get; } = VacancyPlaces.Known.Where(p => p.TashkentDistrict).Select(p => p.Ru).ToList();

    /// <summary>
    /// Шаблоны города для поиска: все написания места из справочника («Ташкент» = «Toshkent» = «Тошкент»); у Ташкента — ещё и все его районы
    /// (кандидат из «Чиланзара» — тоже из Ташкента). Места нет в справочнике — как написал HR.
    /// </summary>
    public static IReadOnlyList<string> RegionPatterns(string? region)
    {
        var text = Clean(region);
        if (text is null)
        {
            return [];
        }

        var place = VacancyPlaces.Lookup(text);
        var spellings = place is null ? [text] : place.Spellings.ToList();
        if (place is { TashkentCity: true })
        {
            spellings.AddRange(VacancyPlaces.Known.Where(p => p.TashkentDistrict).SelectMany(p => p.Spellings));
        }

        return Patterns(spellings);
    }

    /// <summary>Шаблоны района: написания района из справочника («Чиланзарский район» = «Чиланзар» = «Chilonzor»); нет в справочнике — как написал HR.</summary>
    public static IReadOnlyList<string> DistrictPatterns(string? district)
    {
        var text = Clean(district);
        if (text is null)
        {
            return [];
        }

        return Patterns(VacancyPlaces.Lookup(text) is { } place ? place.Spellings : [text]);
    }

    /// <summary>Район для показа: указанный HR; иначе — если в поле «Город» записан район Ташкента (данные не меняются).</summary>
    public static string? DistrictOf(string? city, string? district) =>
        Clean(district) ?? (Clean(city) is { } c && VacancyPlaces.Lookup(c) is { TashkentDistrict: true } place ? place.Ru : null);

    /// <summary>
    /// Место для показа: «город · район». Район Ташкента, записанный в поле «Город», показывается как «Ташкент · район» — данные не меняются.
    /// </summary>
    public static string? PlaceLine(string? city, string? district)
    {
        var c = Clean(city);
        var shownCity = c is not null && VacancyPlaces.Lookup(c) is { TashkentDistrict: true } ? "Ташкент" : c;
        var d = DistrictOf(city, district);
        if (d is not null && shownCity is not null && string.Equals(d, shownCity, StringComparison.OrdinalIgnoreCase))
        {
            d = null;
        }

        var parts = new[] { shownCity, d }.Where(x => x is not null).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>Город для регионов HH: место из справочника по-русски (Ташкент и его районы — «Ташкент»); район без города — Ташкент.</summary>
    public static string? HhAreaName(string? region, string? district)
    {
        var text = Clean(region);
        if (text is null)
        {
            return Clean(district) is { } d && VacancyPlaces.Lookup(d) is { TashkentDistrict: true } ? "Ташкент" : null;
        }

        return VacancyPlaces.Lookup(text) switch
        {
            { TashkentCity: true } or { TashkentDistrict: true } => "Ташкент",
            { } place => place.Ru,
            null => text,
        };
    }

    /// <summary>
    /// Запрос поиска HH из формы: слова — везде (все), должность — в заголовке резюме, навыки — в поле «навыки» (все), район — любое из его
    /// написаний (у HH нет параметра района); регион — ID региона HH; опыт — значения HH; свежесть — резюме, обновлённые не раньше freshFrom, и
    /// статусы поиска работы из настроек. Ни одного текстового условия — ошибка (HH ищет по тексту).
    /// </summary>
    public static HhResumeQuery HhQuery(HhManualSearchInput input, string? areaId, DateTimeOffset freshFrom, IReadOnlyList<string> jobSearchStatuses)
    {
        var texts = new List<HhSearchText>();
        if (Clean(input.Keywords) is { } keywords)
        {
            texts.Add(new HhSearchText(Cut(keywords, 200), "all", "everywhere"));
        }

        if (Clean(input.Position) is { } position)
        {
            texts.Add(new HhSearchText(Cut(position, 200), "all", "title"));
        }

        var skills = (input.Skills ?? []).SelectMany(s => (s ?? string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
            .Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
        if (skills.Count > 0)
        {
            texts.Add(new HhSearchText(Cut(string.Join(' ', skills), 200), "all", "skills"));
        }

        if (texts.Count == 0)
        {
            throw new FieldValidationException("Укажите ключевые слова, должность или навыки — HH ищет по тексту резюме.");
        }

        if (Clean(input.District) is { } district)
        {
            var place = VacancyPlaces.Lookup(district);
            var words = (place is null ? [district] : place.Spellings.Where(s => !s.Contains(' ', StringComparison.Ordinal)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            texts.Add(new HhSearchText(Cut(string.Join(' ', words.Count > 0 ? words : [district]), 200), "any", "everywhere"));
        }

        return new HhResumeQuery(texts, areaId is null ? null : [areaId], Experience: HhExperience(input.Experience), DateFrom: freshFrom,
            JobSearchStatuses: jobSearchStatuses.Count > 0 ? jobSearchStatuses : null);
    }

    /// <summary>Отрывок текста вокруг первого найденного слова (до ~160 символов, пробелы схлопнуты); не нашлось — null.</summary>
    public static string? Snippet(string? text, IReadOnlyList<string> words, int radius = 70)
    {
        if (string.IsNullOrWhiteSpace(text) || words.Count == 0)
        {
            return null;
        }

        var hit = words.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
        if (hit < 0)
        {
            return null;
        }

        var from = Math.Max(0, hit - radius);
        var to = Math.Min(text.Length, hit + radius + words.Max(w => w.Length));
        var part = Spaces().Replace(text[from..to], " ").Trim();
        return (from > 0 ? "…" : string.Empty) + part + (to < text.Length ? "…" : string.Empty);
    }

    private static IReadOnlyList<string> Patterns(IEnumerable<string> spellings) =>
        spellings.Select(s => s.Trim()).Where(s => s.Length >= 2).Distinct(StringComparer.OrdinalIgnoreCase).Select(Contains).ToList();

    private static string? Clean(string? value)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length <= 100 ? v : v[..100];
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

    [GeneratedRegex(@"[\s,;]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
