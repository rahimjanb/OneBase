using System.Text.RegularExpressions;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment.Qualification;

/// <summary>Чей факт: о человеке (общий для всех вакансий) или по конкретной вакансии (заявке).</summary>
public enum FactScope
{
    Candidate,
    Application,
}

/// <summary>Профиль вакансии для вопросов квалификации: торговый агент, супервайзер или прочие должности.</summary>
public enum VacancyRole
{
    General,
    Agent,
    Supervisor,
}

/// <summary>Пункт квалификации: ключ факта, подпись для HR, о чём спросить (подсказка модели), чей факт, группа.</summary>
public sealed record QualificationItem(string Key, string Label, string Ask, FactScope Scope, string Group);

/// <summary>Строка проверки: пункт, обязателен ли, что известно (значение и откуда).</summary>
public sealed record QualificationLine(string Key, string Label, string Ask, string Group, bool Required, string? Value, string? Source)
{
    public bool Done => !string.IsNullOrWhiteSpace(Value);
}

/// <summary>
/// Итог квалификации по заявке: все строки, чего не хватает (обязательное), готово ли к приглашению, что спросить следующим, сколько из
/// скольких, заявлен ли опыт по специальности, ожидания по зарплате выше максимума вакансии.
/// </summary>
public sealed record QualificationCheck(
    IReadOnlyList<QualificationLine> Lines,
    IReadOnlyList<QualificationLine> Missing,
    bool Complete,
    QualificationLine? Next,
    int Done,
    int Total,
    VacancyRole Role,
    bool ExperienceClaimed,
    bool SalaryAboveMax,
    int ProbesDone,
    int ProbesRequired);

/// <summary>
/// Что известно о кандидате помимо фактов переписки: карточка (город, имя), разбор резюме и HH, есть ли файл резюме; Applied — кандидат сам
/// откликнулся на вакансию (HH, код вакансии в Telegram) — интерес к ней уже понятен.
/// </summary>
public sealed record QualificationProfile(string? FullName, string? City, string? LastJob, int? ExperienceMonths, string? SalaryExpectation, string? Education,
    bool HasResume, bool Applied = false);

/// <summary>
/// Первичная квалификация кандидата перед приглашением на собеседование — по правилам, а не только по промпту: AI не может пригласить, пока
/// не собраны обязательные факты по обсуждаемой вакансии (<see cref="Check"/>). Общие факты о человеке (имя, город, прошлые места работы,
/// когда готов выйти, резюме) переходят между вакансиями; факты по вакансии (опыт именно по этой специальности, регион, зарплата на эту
/// должность, профильные вопросы агента или супервайзера) у каждой заявки свои.
/// </summary>
public static partial class QualificationRules
{
    public const string Core = "core";
    public const string Region = "region";
    public const string Experience = "experience";
    public const string Screening = "screening";

    // ---------- Факты о человеке ----------

    public static readonly QualificationItem FullName = new("full_name", "Имя", "Как Вас зовут?", FactScope.Candidate, Core);
    public static readonly QualificationItem Age = new("age", "Возраст", "Сколько Вам лет? (только если возраст есть в требованиях вакансии)", FactScope.Candidate, Core);
    public static readonly QualificationItem City = new("city", "Город проживания", "В каком городе или районе Вы живёте?", FactScope.Candidate, Core);
    public static readonly QualificationItem WorkHistory = new("work_history", "Где и сколько работал", "Где Вы работали раньше и сколько времени?", FactScope.Candidate, Core);
    public static readonly QualificationItem Duties = new("duties", "Обязанности на прошлой работе", "Какие обязанности Вы выполняли?", FactScope.Candidate, Core);
    public static readonly QualificationItem ReasonForLeaving = new("reason_for_leaving", "Почему ушёл с прошлой работы", "Почему ушли с прошлого места работы?", FactScope.Candidate, Core);
    public static readonly QualificationItem StartDate = new("start_date", "Когда готов выйти", "Когда Вы готовы приступить к работе?", FactScope.Candidate, Core);
    public static readonly QualificationItem Resume = new("resume", "Резюме", "Есть ли у Вас готовое резюме? Можно прислать сюда в PDF или Word.", FactScope.Candidate, Core);

    // ---------- Факты по вакансии ----------

    public static readonly QualificationItem Interest = new("interest", "Интерес к вакансии", "Интересна ли Вам эта вакансия?", FactScope.Application, Core);
    public static readonly QualificationItem SpecialtyExperience = new("specialty_experience", "Опыт по этой специальности",
        "Есть ли у Вас опыт работы по этой специальности и сколько?", FactScope.Application, Core);
    public static readonly QualificationItem SalaryExpectation = new("salary_expectation", "Ожидаемая зарплата", "Какую зарплату Вы ожидаете?", FactScope.Application, Core);
    public static readonly QualificationItem SalaryOk = new("salary_ok", "Согласен на зарплату вакансии",
        "Ожидания выше максимума вакансии — готов ли рассмотреть условия вакансии?", FactScope.Application, Core);

    public static readonly QualificationItem RegionOk = new("region_ok", "Удобно работать в регионе вакансии", "Удобно ли Вам работать в {city}?", FactScope.Application, Region);
    public static readonly QualificationItem Commute = new("commute", "Может добираться до работы", "Есть ли возможность добираться до места работы?", FactScope.Application, Region);
    public static readonly QualificationItem FieldVisits = new("field_visits", "Готов регулярно посещать торговые точки",
        "Готовы ли Вы каждый день посещать торговые точки на своей территории?", FactScope.Application, Region);
    public static readonly QualificationItem PrevRegion = new("prev_region", "География прежней работы",
        "В каких районах или регионах Вы работали раньше? Работали ли в {city}?", FactScope.Application, Region);

    /// <summary>Профильные вопросы торговому агенту (если заявил опыт).</summary>
    public static readonly IReadOnlyList<QualificationItem> AgentProbes =
    [
        new("agent_products", "С какими продуктами работал", "С какими продуктами или брендами Вы работали?", FactScope.Application, Experience),
        new("agent_outlets", "Сколько торговых точек обслуживал", "Сколько торговых точек было на Вашей территории?", FactScope.Application, Experience),
        new("agent_daily_visits", "Сколько точек посещал в день", "Сколько точек Вы посещали за день?", FactScope.Application, Experience),
        new("agent_plan", "Как выполнял план продаж", "Как Вы выполняли план продаж — какой был план и процент выполнения?", FactScope.Application, Experience),
        new("agent_territory", "Какие территории обслуживал", "Какие районы или территории Вы обслуживали?", FactScope.Application, Experience),
        new("agent_results", "Результаты работы", "Какими результатами в работе Вы гордитесь?", FactScope.Application, Experience),
    ];

    /// <summary>Профильные вопросы супервайзеру (если заявил опыт).</summary>
    public static readonly IReadOnlyList<QualificationItem> SupervisorProbes =
    [
        new("sup_team", "Сколько агентов было в подчинении", "Сколько агентов было у Вас в подчинении?", FactScope.Application, Experience),
        new("sup_regions", "Какие регионы контролировал", "Какие регионы или районы Вы контролировали?", FactScope.Application, Experience),
        new("sup_territory", "Как распределял территории", "Как Вы распределяли территории между агентами?", FactScope.Application, Experience),
        new("sup_plan_control", "Как контролировал выполнение плана", "Как Вы контролировали выполнение планов?", FactScope.Application, Experience),
        new("sup_underperformance", "Что делал при невыполнении плана", "Что Вы делали, когда агент не выполнял план?", FactScope.Application, Experience),
        new("sup_kpi", "Какие KPI использовал", "Какие KPI Вы использовали?", FactScope.Application, Experience),
        new("sup_results", "Результаты команды", "Каких результатов достигла Ваша команда?", FactScope.Application, Experience),
    ];

    /// <summary>
    /// Сколько профильных вопросов должно быть отвечено, если кандидат заявил опыт: «да, есть опыт» — не ответ, но и не допрос — двух
    /// содержательных ответов хватает, чтобы понять, настоящий ли опыт.
    /// </summary>
    public static int ProbesRequired(VacancyRole role) => role switch
    {
        VacancyRole.Agent => 2,
        VacancyRole.Supervisor => 2,
        _ => 0,
    };

    /// <summary>
    /// Необязательные пункты: спрашиваются, только если к слову (или видны из резюме), на приглашение не влияют. Первичный отбор умеренный —
    /// опыт и его проверка, регион и условия работы, зарплата, вопросы HR: обычно 3–5 содержательных вопросов.
    /// </summary>
    public static readonly IReadOnlySet<string> Optional = new HashSet<string>(StringComparer.Ordinal)
    {
        City.Key, WorkHistory.Key, Duties.Key, ReasonForLeaving.Key, Commute.Key, PrevRegion.Key, StartDate.Key, Resume.Key,
    };

    /// <summary>Дополнительные факты для резюме из переписки (не обязательны для приглашения).</summary>
    public static readonly IReadOnlyList<QualificationItem> ResumeExtras =
    [
        new("achievements", "Достижения", "Какие у Вас достижения на прошлых местах работы?", FactScope.Candidate, Core),
        new("skills", "Навыки", "Какие у Вас навыки (программы, водительские права, языки)?", FactScope.Candidate, Core),
        new("education", "Образование", "Какое у Вас образование?", FactScope.Candidate, Core),
        new("desired_position", "Желаемая должность", "Кем Вы хотите работать?", FactScope.Candidate, Core),
    ];

    /// <summary>Места работы списком (JSON) — для структурированного резюме из переписки.</summary>
    public const string WorkItemsKey = "work_items";

    /// <summary>Все ключи фактов, которые принимаются от модели, — с областью (о человеке или по вакансии).</summary>
    public static readonly IReadOnlyDictionary<string, QualificationItem> Catalog = new[]
        {
            FullName, Age, City, WorkHistory, Duties, ReasonForLeaving, StartDate, Resume, Interest, SpecialtyExperience, SalaryExpectation, SalaryOk,
            RegionOk, Commute, FieldVisits, PrevRegion,
        }
        .Concat(AgentProbes).Concat(SupervisorProbes).Concat(ResumeExtras)
        .ToDictionary(i => i.Key, StringComparer.Ordinal);

    public static FactScope ScopeOf(string key) => Catalog.TryGetValue(key, out var item) ? item.Scope : FactScope.Candidate;

    /// <summary>Профиль вакансии по названию: агент (торговый агент, торговый представитель, savdo agenti), супервайзер.</summary>
    public static VacancyRole Role(Vacancy? v)
    {
        var title = (v?.Title ?? string.Empty).ToLowerInvariant();
        if (title.Contains("супервайз", StringComparison.Ordinal) || title.Contains("супервиз", StringComparison.Ordinal) || title.Contains("supervis", StringComparison.Ordinal)
            || title.Contains("супервайзер", StringComparison.Ordinal))
        {
            return VacancyRole.Supervisor;
        }

        return AgentPattern().IsMatch(title) ? VacancyRole.Agent : VacancyRole.General;
    }

    /// <summary>Работа в поле (агент, супервайзер) — регион, торговые точки и география прежней работы обязательны.</summary>
    public static bool FieldWork(VacancyRole role) => role is VacancyRole.Agent or VacancyRole.Supervisor;

    /// <summary>Возраст спрашивается, только если он есть в требованиях вакансии («от 20 до 35 лет», «возраст», «yosh»).</summary>
    public static bool AsksAge(Vacancy? v) => v is not null && AgePattern().IsMatch($"{v.Requirements}\n{v.Description}\n{v.Conditions}");

    /// <summary>Отрицательный ответ: «нет», «не работал», «без опыта», «yo'q», «йўқ».</summary>
    public static bool IsNegative(string? value)
    {
        var t = (value ?? string.Empty).Trim().ToLowerInvariant().Replace('ʻ', '\'').Replace('’', '\'');
        return t.Length > 0 && NegativePattern().IsMatch(t);
    }

    /// <summary>
    /// Пункты квалификации вакансии по порядку разговора: интерес, имя и город, опыт и профильные вопросы, прошлая работа, регион, деньги, срок,
    /// резюме. region — регион работы из данных вакансии (<see cref="VacancyRegions"/>); нет — поле «Город».
    /// </summary>
    public static IReadOnlyList<QualificationItem> Items(Vacancy? v, string? region = null)
    {
        var role = Role(v);
        var place = string.IsNullOrWhiteSpace(region) ? v?.City : region;
        var list = new List<QualificationItem> { Interest, FullName, City, SpecialtyExperience };
        list.AddRange(role switch
        {
            VacancyRole.Agent => AgentProbes,
            VacancyRole.Supervisor => SupervisorProbes,
            _ => [],
        });
        list.AddRange([WorkHistory, Duties, ReasonForLeaving]);
        if (!string.IsNullOrWhiteSpace(place) || FieldWork(role))
        {
            list.Add(Personal(RegionOk, place));
            list.Add(Commute);
        }

        if (FieldWork(role))
        {
            list.Add(FieldVisits);
            list.Add(Personal(PrevRegion, place));
        }

        list.AddRange([SalaryExpectation, SalaryOk, StartDate, Resume]);
        if (AsksAge(v))
        {
            list.Add(Age);
        }

        return list;
    }

    private static QualificationItem Personal(QualificationItem item, string? city) =>
        item with { Ask = item.Ask.Replace("{city}", string.IsNullOrWhiteSpace(city) ? "регионе вакансии" : city!.Trim(), StringComparison.Ordinal) };

    /// <summary>
    /// Проверка квалификации заявки. Известное — из фактов переписки (о человеке и по этой заявке), карточки, резюме и HH. Обязательное: интерес,
    /// имя, опыт по специальности, профильные вопросы (не меньше <see cref="ProbesRequired"/>, если кандидат заявил опыт; без опыта — не нужны),
    /// регион работы, готовность ездить по точкам (агент, супервайзер), ожидания по зарплате, согласие на зарплату (только когда ожидания выше
    /// максимума вакансии), возраст (если он в требованиях) и вопросы отбора вакансии. Остальное (<see cref="Optional"/>) — по желанию.
    /// Кандидат отказался от вакансии или от её зарплаты — квалификация не пройдена.
    /// </summary>
    public static QualificationCheck Check(Vacancy? vacancy, IReadOnlyDictionary<string, (string Value, string Source)> personFacts,
        IReadOnlyDictionary<string, (string Value, string Source)> applicationFacts, QualificationProfile profile, IReadOnlyDictionary<string, string>? screeningAnswers = null,
        string? region = null)
    {
        var role = Role(vacancy);
        (string Value, string Source)? Known(QualificationItem item)
        {
            var facts = item.Scope == FactScope.Candidate ? personFacts : applicationFacts;
            if (facts.TryGetValue(item.Key, out var f) && !string.IsNullOrWhiteSpace(f.Value))
            {
                return f;
            }

            return item.Key switch
            {
                "full_name" when RealName(profile.FullName) => (profile.FullName!, "telegram"),
                "city" when !string.IsNullOrWhiteSpace(profile.City) => (profile.City!, "profile"),
                "work_history" when !string.IsNullOrWhiteSpace(profile.LastJob) =>
                    (profile.LastJob + (profile.ExperienceMonths is { } m ? $", стаж {m / 12} г. {m % 12} мес." : string.Empty), "resume"),
                "salary_expectation" when !string.IsNullOrWhiteSpace(profile.SalaryExpectation) => (profile.SalaryExpectation!, "resume"),
                "resume" when profile.HasResume => ("резюме получено", "resume"),
                "interest" when profile.Applied => ("откликнулся на вакансию", "application"),
                _ => null,
            };
        }

        var experience = applicationFacts.TryGetValue(SpecialtyExperience.Key, out var exp) ? exp.Value : null;
        var claimed = !string.IsNullOrWhiteSpace(experience) && !IsNegative(experience);
        var max = vacancy?.SalaryTo ?? vacancy?.SalaryFrom;
        var aboveMax = max is { } cap && SalaryGuard.Amounts(Known(SalaryExpectation)?.Value).Any(a => a > cap);
        var lines = new List<QualificationLine>();
        foreach (var item in Items(vacancy, region))
        {
            var known = Known(item);
            var required = item.Group != Experience && !Optional.Contains(item.Key) && (item.Key != SalaryOk.Key || aboveMax);
            lines.Add(new QualificationLine(item.Key, item.Label, item.Ask, item.Group, required, known?.Value, known?.Source));
        }

        if (vacancy is not null)
        {
            foreach (var q in Agents.DialogAgentRules.Lines(vacancy.ScreeningQuestions).Take(20))
            {
                var answer = screeningAnswers is not null && screeningAnswers.TryGetValue(q, out var a) ? a : null;
                lines.Add(new QualificationLine("q:" + q, q, q, Screening, true, answer, answer is null ? null : "candidate"));
            }
        }

        // Профильные вопросы: заявил опыт — нужно столько ответов, сколько требует профиль; недостающие — первые неотвеченные по порядку.
        var probesDone = lines.Count(l => l.Group == Experience && l.Done);
        var probesRequired = claimed ? Math.Min(ProbesRequired(role), lines.Count(l => l.Group == Experience)) : 0;
        var need = probesRequired - probesDone;
        for (var i = 0; i < lines.Count && need > 0; i++)
        {
            if (lines[i].Group == Experience && !lines[i].Done)
            {
                lines[i] = lines[i] with { Required = true };
                need--;
            }
        }

        var missing = lines.Where(l => l.Required && !l.Done).ToList();
        var salaryRefused = aboveMax && applicationFacts.TryGetValue(SalaryOk.Key, out var ok) && IsNegative(ok.Value);
        var interestRefused = applicationFacts.TryGetValue(Interest.Key, out var interest) && IsNegative(interest.Value);
        var complete = missing.Count == 0 && !salaryRefused && !interestRefused;
        var total = lines.Count(l => l.Required && l.Group != Experience) + probesRequired;
        var done = lines.Count(l => l.Required && l.Group != Experience && l.Done) + Math.Min(probesDone, probesRequired);
        return new QualificationCheck(lines, missing, complete, missing.FirstOrDefault(), done, total, role, claimed, aboveMax, probesDone, probesRequired);
    }

    /// <summary>Имя похоже на настоящее, а не на заглушку («@nick», «Telegram 123», «Кандидат из Telegram»).</summary>
    public static bool RealName(string? name)
    {
        var n = (name ?? string.Empty).Trim();
        return n.Length >= 2 && !n.StartsWith('@') && !n.StartsWith("Telegram ", StringComparison.Ordinal) && !n.StartsWith("Кандидат", StringComparison.Ordinal)
               && n.Any(char.IsLetter);
    }

    [GeneratedRegex(@"торгов\w*\s+(агент|представ)|(?<!\p{L})агент|(?<!\p{L})agent|savdo\s+agent|савдо\s+агент|мерчендайз|merchandis", RegexOptions.CultureInvariant)]
    private static partial Regex AgentPattern();

    [GeneratedRegex(@"возраст|(?<!\d)(от|до)\s*\d{2}\s*(до\s*\d{2}\s*)?(лет|год)|\d{2}\s*[-–]\s*\d{2}\s*(лет|год)|yosh|ёш", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AgePattern();

    [GeneratedRegex(@"^(нет|не\b|неа|no\b|yo'q|yoq|йўқ|йук|йок)|без опыта|не работал|не работала|не было|не имею|не готов|не готова|не удобно|неудобно|не смогу|не интересно|tajriba(m)?\s+yo'q|tajribasiz|тажриба(м)?\s+йўқ|ishlamaganman|ишламаганман", RegexOptions.CultureInvariant)]
    private static partial Regex NegativePattern();
}
