using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment.Documents;
using OneBase.Application.Telegram;
using OneBase.Domain.Recruitment;

namespace OneBase.Application.Recruitment.Qualification;

/// <summary>Место работы в резюме из переписки — только сказанное кандидатом.</summary>
public sealed record DialogResumeJob(string? Company, string? Position, string? Period, string? Duties, string? Achievements);

/// <summary>
/// Резюме, собранное из переписки: ФИО, контакты, город, желаемая должность, опыт (места работы, периоды, обязанности, достижения), навыки,
/// образование, ожидания по зарплате, когда готов выйти. Пустое — не придумывается.
/// </summary>
public sealed record DialogResumeView(
    string? FullName,
    string? Age,
    string? City,
    IReadOnlyList<string> Contacts,
    string? DesiredPosition,
    IReadOnlyList<DialogResumeJob> Jobs,
    string? WorkHistory,
    string? Duties,
    string? Achievements,
    string? Skills,
    string? Education,
    string? SalaryExpectation,
    string? StartDate,
    string? ReasonForLeaving,
    DateTimeOffset UpdatedAt);

public sealed record QualificationLineView(string Key, string Label, string Group, bool Required, string? Value, string? Source);

/// <summary>Квалификация по заявке: вакансия, профиль (агент, супервайзер), готово ли к приглашению, сколько из скольких, строки и чего не хватает.</summary>
public sealed record ApplicationQualificationView(Guid ApplicationId, string Vacancy, string Role, bool Complete, int Done, int Total, bool SalaryAboveMax,
    IReadOnlyList<QualificationLineView> Lines, IReadOnlyList<string> Missing);

public sealed record CandidateQualificationView(Guid CandidateId, IReadOnlyList<QualificationLineView> Person, IReadOnlyList<ApplicationQualificationView> Applications,
    DialogResumeView? Resume);

/// <summary>
/// Факты первичного отбора: запись из ответа AI-рекрутера (только ключи из списка квалификации; о человеке — на кандидата, по вакансии —
/// на заявку), из разбора резюме (не перекрывают сказанное кандидатом), проверка квалификации заявки перед приглашением, резюме из переписки.
/// </summary>
public sealed class QualificationService(IAppDbContext db, TimeProvider clock, VacancyRegions regions)
{
    public const int MaxValue = 1000;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Пустые и «не знаю»-ответы модели — не факт.</summary>
    private static bool Meaningful(string? value)
    {
        var v = value?.Trim().ToLowerInvariant();
        return !string.IsNullOrEmpty(v) && v is not ("-" or "—" or "?" or "null" or "n/a" or "неизвестно" or "не указано" or "нет данных" or "пусто");
    }

    /// <summary>Факты кандидата: о человеке и по заявке (если задана). Значение и источник.</summary>
    public async Task<(Dictionary<string, (string Value, string Source)> Person, Dictionary<string, (string Value, string Source)> Application)> FactsAsync(
        Guid candidateId, Guid? applicationId, CancellationToken ct)
    {
        var rows = await db.CandidateFacts.AsNoTracking()
            .Where(f => f.CandidateId == candidateId && (f.ApplicationId == null || f.ApplicationId == applicationId)).ToListAsync(ct);
        return (rows.Where(r => r.ApplicationId == null).ToDictionary(r => r.Key, r => (r.Value, r.Source), StringComparer.Ordinal),
            rows.Where(r => r.ApplicationId != null).ToDictionary(r => r.Key, r => (r.Value, r.Source), StringComparer.Ordinal));
    }

    /// <summary>Проверка квалификации заявки: факты, карточка, резюме, вопросы отбора вакансии.</summary>
    public async Task<QualificationCheck> CheckAsync(Guid applicationId, CancellationToken ct)
    {
        var application = await db.CandidateApplications.AsNoTracking().Include(a => a.Vacancy).Include(a => a.Candidate)
                              .FirstOrDefaultAsync(a => a.Id == applicationId, ct)
                          ?? throw new FieldNotFoundException("Отклик не найден.");
        return await CheckAsync(application, ct);
    }

    public async Task<QualificationCheck> CheckAsync(CandidateApplication application, CancellationToken ct)
    {
        var candidate = application.Candidate ?? await db.Candidates.AsNoTracking().FirstAsync(c => c.Id == application.CandidateId, ct);
        var vacancy = application.Vacancy ?? await db.Vacancies.AsNoTracking().FirstAsync(v => v.Id == application.VacancyId, ct);
        var (person, app) = await FactsAsync(candidate.Id, application.Id, ct);
        var hasResume = await db.CandidateResumes.AsNoTracking()
            .AnyAsync(r => r.CandidateId == candidate.Id && r.Status != DocumentStatus.Rejected && (r.DocumentType == null || r.DocumentType == "resume"), ct);
        return QualificationRules.Check(vacancy, person, app, Profile(candidate, hasResume, application.Source),
            RecruitmentService.ScreeningAnswers(application.ScreeningAnswers), (await regions.ForAsync(vacancy, ct))?.Ru);
    }

    public static QualificationProfile Profile(Candidate c, bool hasResume, string? applicationSource) =>
        new(c.FullName, c.City, c.LastJob, c.ExperienceMonths, c.SalaryExpectation, c.Education, hasResume, applicationSource is "hh" or "telegram" or "site");

    /// <summary>
    /// Записать факты из ответа модели (или правки HR). Ключи — только из списка квалификации; по вакансии — только при заявке (иначе
    /// пропускаются и возвращаются). Новое значение заменяет прежнее; пустое — ничего. Карточка кандидата дополняется (город, ожидания,
    /// желаемая должность, образование — только пустые поля), резюме из переписки пересобирается. Возвращает пропущенные ключи по вакансии.
    /// </summary>
    public async Task<IReadOnlyList<string>> SaveAsync(Guid candidateId, Guid? applicationId, IReadOnlyDictionary<string, string> facts, string source, int? messageId,
        CancellationToken ct, IReadOnlyList<DialogResumeJob>? jobs = null)
    {
        var skipped = new List<string>();
        var now = clock.GetUtcNow();
        var changed = false;
        var existing = await db.CandidateFacts.Where(f => f.CandidateId == candidateId && (f.ApplicationId == null || f.ApplicationId == applicationId)).ToListAsync(ct);
        foreach (var (rawKey, rawValue) in facts)
        {
            var key = rawKey.Trim().ToLowerInvariant();
            if (!QualificationRules.Catalog.ContainsKey(key) || !Meaningful(rawValue))
            {
                continue;
            }

            var scope = QualificationRules.ScopeOf(key);
            if (scope == FactScope.Application && applicationId is null)
            {
                skipped.Add(key);
                continue;
            }

            var target = scope == FactScope.Application ? applicationId : null;
            var value = SafeText.Cut(SafeText.Clean(rawValue.Trim()), MaxValue);
            var row = existing.FirstOrDefault(f => f.Key == key && f.ApplicationId == target);
            if (row is null)
            {
                row = new CandidateFact { CandidateId = candidateId, ApplicationId = target, Key = key, Value = value, Source = source, MessageId = messageId, CreatedAt = now };
                db.CandidateFacts.Add(row);
                existing.Add(row);
                changed = true;
            }
            else if (row.Value != value && !(source == "resume" && row.Source != "resume"))
            {
                row.Value = value;
                row.Source = source;
                row.MessageId = messageId;
                row.UpdatedAt = now;
                changed = true;
            }
        }

        if (jobs is { Count: > 0 })
        {
            var json = JsonSerializer.Serialize(jobs.Take(10).ToList(), Json);
            var row = existing.FirstOrDefault(f => f.Key == QualificationRules.WorkItemsKey && f.ApplicationId == null);
            if (row is null)
            {
                db.CandidateFacts.Add(new CandidateFact { CandidateId = candidateId, Key = QualificationRules.WorkItemsKey, Value = SafeText.Cut(json, 4000), Source = source, CreatedAt = now });
                changed = true;
            }
            else if (row.Value != json && !(source == "resume" && row.Source != "resume"))
            {
                row.Value = SafeText.Cut(json, 4000);
                row.Source = source;
                row.UpdatedAt = now;
                changed = true;
            }
        }

        if (!changed)
        {
            return skipped;
        }

        await db.SaveChangesAsync(ct);
        await SyncCandidateAsync(candidateId, ct);
        return skipped;
    }

    /// <summary>Из разбора резюме — факты о человеке, которых ещё нет (сказанное кандидатом не перекрывается).</summary>
    public Task FromResumeAsync(Guid candidateId, ResumeProfile profile, CancellationToken ct)
    {
        var facts = new Dictionary<string, string>(StringComparer.Ordinal);
        void Put(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts[key] = value.Trim();
            }
        }

        Put("city", profile.Location?.Value);
        Put("desired_position", profile.ProfessionalTitle?.Value);
        Put("education", string.Join("; ", profile.Education.Select(e => string.Join(", ", new[] { e.Institution, e.Degree, e.Year }.Where(x => !string.IsNullOrWhiteSpace(x))))
            .Where(x => x.Length > 0)));
        Put("skills", string.Join(", ", profile.Skills.Select(s => s.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Take(30)));
        var jobs = profile.WorkExperience.Where(w => !string.IsNullOrWhiteSpace(w.Company) || !string.IsNullOrWhiteSpace(w.Position)).Take(10)
            .Select(w => new DialogResumeJob(w.Company, w.Position, Period(w.From, w.To), w.Description, null)).ToList();
        if (jobs.Count > 0)
        {
            Put("work_history", string.Join("; ", jobs.Select(j => string.Join(", ", new[] { j.Position, j.Company, j.Period }.Where(x => !string.IsNullOrWhiteSpace(x))))));
            Put("duties", jobs.FirstOrDefault(j => !string.IsNullOrWhiteSpace(j.Duties))?.Duties);
        }

        return SaveAsync(candidateId, null, facts, "resume", null, ct, jobs);
    }

    private static string? Period(string? from, string? to) =>
        string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to) ? null : $"{from?.Trim() ?? "?"} — {to?.Trim() ?? "по н.в."}";

    /// <summary>Карточка кандидата из фактов (только пустые поля) и резюме из переписки.</summary>
    private async Task SyncCandidateAsync(Guid candidateId, CancellationToken ct)
    {
        var candidate = await db.Candidates.Include(c => c.Contacts).FirstOrDefaultAsync(c => c.Id == candidateId, ct);
        if (candidate is null)
        {
            return;
        }

        var facts = await db.CandidateFacts.AsNoTracking().Where(f => f.CandidateId == candidateId).OrderBy(f => f.UpdatedAt ?? f.CreatedAt).ToListAsync(ct);
        string? Person(string key) => facts.LastOrDefault(f => f.ApplicationId == null && f.Key == key)?.Value;
        string? Any(string key) => facts.LastOrDefault(f => f.Key == key)?.Value;
        candidate.City ??= SafeText.Cut(Person("city") ?? string.Empty, 100) is { Length: > 0 } city ? city : null;
        candidate.DesiredPosition ??= SafeText.Cut(Person("desired_position") ?? string.Empty, 200) is { Length: > 0 } pos ? pos : null;
        candidate.SalaryExpectation ??= SafeText.Cut(Any("salary_expectation") ?? string.Empty, 100) is { Length: > 0 } sal ? sal : null;
        candidate.Education ??= SafeText.Cut(Person("education") ?? string.Empty, 300) is { Length: > 0 } edu ? edu : null;
        var resume = BuildResume(candidate, facts);
        candidate.DialogResume = resume is null ? null : JsonSerializer.Serialize(resume, Json);
        candidate.DialogResumeAt = resume?.UpdatedAt;
        candidate.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Резюме из фактов (только сказанное; о человеке — общие факты, опыт по специальности и ожидания — последние по заявкам).</summary>
    public DialogResumeView? BuildResume(Candidate candidate, IReadOnlyList<CandidateFact> facts)
    {
        string? Person(string key) => facts.LastOrDefault(f => f.ApplicationId == null && f.Key == key)?.Value;
        string? Any(string key) => facts.LastOrDefault(f => f.Key == key)?.Value;
        var jobs = new List<DialogResumeJob>();
        if (Person(QualificationRules.WorkItemsKey) is { } json)
        {
            try
            {
                jobs = JsonSerializer.Deserialize<List<DialogResumeJob>>(json, Json) ?? [];
            }
            catch (JsonException)
            {
                // не список — без мест работы списком
            }
        }

        var contacts = candidate.Contacts.Where(c => c.Kind is CandidateContactKind.Phone or CandidateContactKind.Email or CandidateContactKind.TelegramUsername)
            .Select(c => c.Kind == CandidateContactKind.TelegramUsername ? "@" + c.Value.TrimStart('@') : c.Value).Distinct().Take(5).ToList();
        var work = Person("work_history");
        var experience = Any("specialty_experience");
        var history = work is null ? experience : experience is null || work.Contains(experience, StringComparison.OrdinalIgnoreCase) ? work : $"{work}. Опыт по специальности: {experience}";
        var view = new DialogResumeView(QualificationRules.RealName(candidate.FullName) ? candidate.FullName : Person("full_name"), Person("age"), Person("city") ?? candidate.City,
            contacts, Person("desired_position") ?? candidate.DesiredPosition, jobs, history, Person("duties"), Person("achievements"), Person("skills"),
            Person("education"), Any("salary_expectation"), Person("start_date"), Person("reason_for_leaving"), clock.GetUtcNow());
        return facts.Count == 0 ? null : view;
    }

    /// <summary>Для карточки кандидата и доски: факты о человеке, квалификация по каждой открытой заявке, резюме из переписки.</summary>
    public async Task<CandidateQualificationView> ViewAsync(RecruitmentContext ctx, Guid candidateId, CancellationToken ct)
    {
        if (!ctx.SeesCandidates)
        {
            throw new FieldForbiddenException("Нет доступа к подбору: нужно право «Подбор персонала: просмотр».");
        }

        var candidate = await db.Candidates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == candidateId, ct) ?? throw new FieldNotFoundException("Кандидат не найден.");
        var applications = await db.CandidateApplications.AsNoTracking().Include(a => a.Vacancy)
            .Where(a => a.CandidateId == candidateId).OrderBy(a => a.ClosedAt != null).ThenByDescending(a => a.StageChangedAt).Take(10).ToListAsync(ct);
        var list = new List<ApplicationQualificationView>();
        foreach (var a in applications)
        {
            a.Candidate = candidate;
            var check = await CheckAsync(a, ct);
            list.Add(new ApplicationQualificationView(a.Id, a.Vacancy?.Title ?? "—", check.Role.ToString().ToLowerInvariant(), check.Complete, check.Done, check.Total,
                check.SalaryAboveMax, check.Lines.Where(l => l.Group != QualificationRules.Core || QualificationRules.ScopeOf(l.Key) == FactScope.Application || l.Key.StartsWith("q:", StringComparison.Ordinal))
                    .Select(l => new QualificationLineView(l.Key, l.Label, l.Group, l.Required, l.Value, l.Source)).ToList(),
                check.Missing.Select(m => m.Label).ToList()));
        }

        var (person, _) = await FactsAsync(candidateId, null, ct);
        var first = applications.FirstOrDefault();
        var hasResume = await db.CandidateResumes.AsNoTracking().AnyAsync(r => r.CandidateId == candidateId && r.Status != DocumentStatus.Rejected, ct);
        var personCheck = QualificationRules.Check(first?.Vacancy, person, new Dictionary<string, (string, string)>(), Profile(candidate, hasResume, first?.Source));
        var personLines = personCheck.Lines.Where(l => QualificationRules.ScopeOf(l.Key) == FactScope.Candidate && !l.Key.StartsWith("q:", StringComparison.Ordinal))
            .Select(l => new QualificationLineView(l.Key, l.Label, l.Group, l.Required, l.Value, l.Source))
            .Concat(QualificationRules.ResumeExtras.Where(e => person.ContainsKey(e.Key))
                .Select(e => new QualificationLineView(e.Key, e.Label, e.Group, false, person[e.Key].Value, person[e.Key].Source)))
            .ToList();
        DialogResumeView? resume = null;
        if (candidate.DialogResume is { } json)
        {
            try
            {
                resume = JsonSerializer.Deserialize<DialogResumeView>(json, Json);
            }
            catch (JsonException)
            {
                resume = null;
            }
        }

        return new CandidateQualificationView(candidateId, personLines, list, resume);
    }

    /// <summary>Перенос фактов при слиянии дублей: факты удаляемого кандидата — оставшемуся (свои факты оставшегося важнее).</summary>
    public static async Task MergeAsync(IAppDbContext db, Guid keepId, Guid removeId, CancellationToken ct)
    {
        var keep = await db.CandidateFacts.AsNoTracking().Where(f => f.CandidateId == keepId && f.ApplicationId == null).Select(f => f.Key).ToListAsync(ct);
        await db.CandidateFacts.Where(f => f.CandidateId == removeId && f.ApplicationId == null && keep.Contains(f.Key)).ExecuteDeleteAsync(ct);
        await db.CandidateFacts.Where(f => f.CandidateId == removeId).ExecuteUpdateAsync(u => u.SetProperty(f => f.CandidateId, keepId), ct);
        await db.CandidateVoiceMessages.Where(v => v.CandidateId == removeId).ExecuteUpdateAsync(u => u.SetProperty(v => v.CandidateId, keepId), ct);
        await db.RecruiterDialogStates.Where(s => s.CandidateId == removeId).ExecuteUpdateAsync(u => u.SetProperty(s => s.CandidateId, keepId), ct);
    }
}
