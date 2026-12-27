using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Hh;
using OneBase.Domain.Audit;
using OneBase.Domain.Recruitment;
using OneBase.Infrastructure.Persistence;

namespace OneBase.Infrastructure.Recruitment;

/// <summary>
/// HR → «Подбор» → «Открытые резюме». «Наша база» — поиск по кандидатам OneBase прямо в базе (ILIKE по тексту резюме, разбору резюме, навыкам,
/// должностям, городу и району; навыки — все сразу; стаж; «сохранённые»; источник) — постранично, без загрузки всей базы в память. «HeadHunter» —
/// ручной поиск HR по базе резюме hh.uz через тот же Quota Guard, что и поиск по расписанию (только поиск: без полных резюме и контактов); найденные
/// заводятся как люди «HeadHunter AI Search» (карточка, действия). «Сохранить» — в базу OneBase (и к вакансии) и в «Сохранённые»; «Первичный звонок
/// пройден» — заявка на вакансию с источником hh на этапе «Новый» (Kanban «Кандидаты → HeadHunter»).
/// </summary>
public sealed class OpenResumesService(
    OneBaseDbContext db,
    RecruitmentService recruitment,
    HhSearchStore store,
    HhService hh,
    HhProspects prospects,
    HhMatchEvaluator evaluator,
    HhQuotaGuard guard,
    IAuditLogger audit,
    TimeProvider clock,
    ILogger<OpenResumesService> logger)
{
    private const string NotConnectedText = "HH.uz не подключён — подключите его в «Настройки → Интеграции → HR → HH.uz».";
    private const string DisabledText = "HH.uz выключен — включите его в «Настройки → Интеграции → HR → HH.uz».";
    private const string NoAccessText = "Нет доступа к поиску по базе резюме HH: услуга «Доступ к базе резюме» не куплена или закончилась. Проверьте в "
                                        + "«Настройки → Интеграции → HR → HH.uz» кнопкой «Проверить доступ HH».";

    private static void See(RecruitmentContext ctx)
    {
        if (!ctx.SeesCandidates)
        {
            throw new FieldForbiddenException("Нет доступа к подбору: нужно право «Подбор персонала: просмотр».");
        }
    }

    private static void Manage(RecruitmentContext ctx, string what)
    {
        if (!ctx.CanManage)
        {
            throw new FieldForbiddenException($"{what} может HR (право «Подбор персонала: управление»).");
        }
    }

    // ---------- Наша база ----------

    public async Task<OpenResumePage> SearchAsync(RecruitmentContext ctx, OpenResumeQuery query, CancellationToken ct)
    {
        See(ctx);
        if (query.MinExperienceMonths is < 0 || query.MaxExperienceMonths is < 0
            || (query.MinExperienceMonths is { } min && query.MaxExperienceMonths is { } max && min > max))
        {
            throw new FieldValidationException("Стаж: «от» не больше «до», без отрицательных значений.");
        }

        // Открыли контакты в HeadHunter AI Search, а карточки в базе ещё нет (открыли раньше) — добавить порцией: их место здесь.
        await prospects.BackfillOpenedAsync(HhProspects.BackfillBatch, ct);
        var opened = db.HhProspects.AsNoTracking().Where(p => p.ContactsOpenedAt != null && p.CandidateId != null);
        var candidates = db.Candidates.AsNoTracking();
        var words = OpenResumeRules.Keywords(query.Q);
        foreach (var word in words)
        {
            var p = OpenResumeRules.Contains(word);
            var inResumes = ResumeHits(p, text: true);
            candidates = candidates.Where(c => EF.Functions.ILike(c.FullName, p)
                                               || EF.Functions.ILike(c.DesiredPosition!, p)
                                               || EF.Functions.ILike(c.LastJob!, p)
                                               || db.CandidateSkills.Any(s => s.CandidateId == c.Id && EF.Functions.ILike(s.Name, p))
                                               || inResumes.Contains(c.Id));
        }

        if (Clean(query.Position) is { } position)
        {
            var p = OpenResumeRules.Contains(position);
            var inResumes = ResumeHits(p, text: false);
            candidates = candidates.Where(c => EF.Functions.ILike(c.DesiredPosition!, p) || EF.Functions.ILike(c.LastJob!, p) || inResumes.Contains(c.Id));
        }

        if (query.MinExperienceMonths is { } from)
        {
            candidates = candidates.Where(c => c.ExperienceMonths >= from);
        }

        if (query.MaxExperienceMonths is { } to)
        {
            candidates = candidates.Where(c => c.ExperienceMonths <= to);
        }

        if (OpenResumeRules.RegionPatterns(query.Region) is { Count: > 0 } regions)
        {
            var inPlace = PlaceHits(regions);
            candidates = candidates.Where(c => inPlace.Contains(c.Id));
        }

        if (OpenResumeRules.DistrictPatterns(query.District) is { Count: > 0 } districts)
        {
            var inPlace = PlaceHits(districts);
            candidates = candidates.Where(c => inPlace.Contains(c.Id));
        }

        foreach (var skill in OpenResumeRules.Skills(query.Skills))
        {
            candidates = candidates.Where(c => db.CandidateSkills.Any(s => s.CandidateId == c.Id && s.Normalized.Contains(skill)));
        }

        if (query.OnlySaved)
        {
            candidates = candidates.Where(c => c.SavedAt != null);
        }

        if (Clean(query.Source) is { } source)
        {
            candidates = candidates.Where(c => db.CandidateSources.Any(s => s.CandidateId == c.Id && s.Source == source));
        }

        if (query.ContactsOpened)
        {
            candidates = candidates.Where(c => opened.Any(p => p.CandidateId == c.Id));
        }

        var total = await candidates.CountAsync(ct);
        var sorted = query.Sort switch
        {
            "experience" => candidates.OrderByDescending(c => c.ExperienceMonths.HasValue).ThenByDescending(c => c.ExperienceMonths).ThenByDescending(c => c.LastActivityAt),
            "saved" => candidates.OrderByDescending(c => c.SavedAt.HasValue).ThenByDescending(c => c.SavedAt).ThenByDescending(c => c.LastActivityAt),
            "name" => candidates.OrderBy(c => c.FullName).ThenBy(c => c.Id),
            _ => candidates.OrderByDescending(c => c.LastActivityAt).ThenBy(c => c.Id),
        };
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var rows = await sorted.Skip((page - 1) * size).Take(size).Select(c => new
        {
            c.Id, c.FullName, c.DesiredPosition, c.LastJob, c.ExperienceMonths, c.City, c.District, c.SavedAt, c.Notes, c.NotesUpdatedAt, c.NotesUpdatedById,
            c.LastActivityAt, c.DoNotContact,
        }).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var skills = (await db.CandidateSkills.AsNoTracking().Where(s => ids.Contains(s.CandidateId)).OrderBy(s => s.Id)
                .Select(s => new { s.CandidateId, s.Name, s.Normalized }).ToListAsync(ct))
            .GroupBy(s => s.CandidateId).ToDictionary(g => g.Key, g => g.ToList());
        var sources = (await db.CandidateSources.AsNoTracking().Where(s => ids.Contains(s.CandidateId)).Select(s => new { s.CandidateId, s.Source }).ToListAsync(ct))
            .GroupBy(s => s.CandidateId).ToDictionary(g => g.Key, g => g.Select(x => x.Source).Distinct().ToList());
        var applications = await db.CandidateApplications.AsNoTracking()
            .Where(a => ids.Contains(a.CandidateId) && a.Stage != ApplicationStage.Hired && a.Stage != ApplicationStage.Rejected && a.Stage != ApplicationStage.Withdrawn)
            .OrderByDescending(a => a.StageChangedAt)
            .Select(a => new { a.Id, a.CandidateId, a.VacancyId, a.Vacancy!.Number, a.Vacancy.Title, a.Stage, a.Source }).ToListAsync(ct);
        var resumes = await db.CandidateResumes.AsNoTracking().Where(r => ids.Contains(r.CandidateId)).GroupBy(r => r.CandidateId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var openedAt = (await opened.Where(p => ids.Contains(p.CandidateId!.Value)).Select(p => new { CandidateId = p.CandidateId!.Value, p.ContactsOpenedAt }).ToListAsync(ct))
            .GroupBy(p => p.CandidateId).ToDictionary(g => g.Key, g => g.Max(x => x.ContactsOpenedAt));
        // Лента комментариев сотрудников: сколько живых (не удалённых) и последний — для строки; вся лента грузится по запросу.
        var live = await db.ApplicationComments.AsNoTracking().Where(c => ids.Contains(c.CandidateId) && c.DeletedAt == null)
            .Select(c => new { c.Id, c.CandidateId, c.CreatedAt }).ToListAsync(ct);
        var feed = live.GroupBy(c => c.CandidateId).ToDictionary(g => g.Key, g => g.Count());
        var lastIds = live.GroupBy(c => c.CandidateId).Select(g => g.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).First().Id).ToList();
        var lastComments = await db.ApplicationComments.AsNoTracking().Where(c => lastIds.Contains(c.Id))
            .Select(c => new { c.CandidateId, c.AuthorId, c.Text, c.CreatedAt, Vacancy = c.ApplicationId == null ? null
                : db.CandidateApplications.Where(a => a.Id == c.ApplicationId).Select(a => a.Vacancy!.Title).FirstOrDefault() }).ToListAsync(ct);
        var authors = rows.Where(r => r.NotesUpdatedById != null).Select(r => r.NotesUpdatedById!.Value).Concat(lastComments.Select(c => c.AuthorId)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => authors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var last = lastComments.ToDictionary(c => c.CandidateId, c => new OpenResumeLastComment(names.GetValueOrDefault(c.AuthorId) ?? "—", c.Text, c.CreatedAt, c.Vacancy));

        // Отрывок резюме со словом запроса — только для строк страницы (последний документ с текстом).
        var texts = new Dictionary<Guid, string>();
        if (words.Count > 0 && ids.Count > 0)
        {
            texts = (await db.CandidateResumes.AsNoTracking().Where(r => ids.Contains(r.CandidateId) && r.Text != null)
                    .OrderByDescending(r => r.CreatedAt).Select(r => new { r.CandidateId, r.Text }).ToListAsync(ct))
                .GroupBy(r => r.CandidateId).ToDictionary(g => g.Key, g => g.Select(x => x.Text!).FirstOrDefault(t => OpenResumeRules.Snippet(t, words) is not null)
                                                                         ?? string.Empty);
        }

        var items = rows.Select(r =>
        {
            var own = skills.GetValueOrDefault(r.Id) ?? [];
            var wanted = OpenResumeRules.Skills(query.Skills);
            // Совпавшие с фильтром навыки — первыми.
            var shown = own.OrderByDescending(s => wanted.Any(w => s.Normalized.Contains(w, StringComparison.Ordinal))).Select(s => s.Name).Take(8).ToList();
            return new OpenResumeRow(r.Id, r.FullName, r.DesiredPosition, r.LastJob, r.ExperienceMonths, r.City, OpenResumeRules.DistrictOf(r.City, r.District), shown,
                own.Count, sources.GetValueOrDefault(r.Id) ?? [], r.SavedAt is not null, r.SavedAt, r.Notes, r.NotesUpdatedAt,
                r.NotesUpdatedById is { } by ? names.GetValueOrDefault(by) : null,
                applications.Where(a => a.CandidateId == r.Id).Select(a => new OpenResumeApplication(a.Id, a.VacancyId, $"V{a.Number}", a.Title, a.Stage.ToString(), a.Source))
                    .ToList(),
                resumes.GetValueOrDefault(r.Id), r.LastActivityAt, OpenResumeRules.Snippet(texts.GetValueOrDefault(r.Id), words), r.DoNotContact,
                OpenResumeRules.PlaceLine(r.City, r.District), openedAt.GetValueOrDefault(r.Id), feed.GetValueOrDefault(r.Id), last.GetValueOrDefault(r.Id));
        }).ToList();
        return new OpenResumePage(items, total, page, size, ctx.CanManage);
    }

    /// <summary>
    /// Кандидаты, у которых в документах есть шаблон: в тексте резюме (text = true), в должности из разбора резюме, в местах работы (должность,
    /// компания). Подзапрос SQL — составляется с основным запросом.
    /// </summary>
    private IQueryable<Guid> ResumeHits(string pattern, bool text) => text
        ? db.Database.SqlQuery<Guid>($"""
            SELECT r."CandidateId" AS "Value" FROM recruitment."CandidateResumes" AS r
            WHERE r."Text" ILIKE {pattern}
               OR (r."Profile" -> 'professionalTitle' ->> 'value') ILIKE {pattern}
               OR EXISTS (SELECT 1 FROM jsonb_array_elements(CASE WHEN jsonb_typeof(r."Profile" -> 'workExperience') = 'array'
                                                                   THEN r."Profile" -> 'workExperience' ELSE '[]'::jsonb END) AS w
                          WHERE (w ->> 'position') ILIKE {pattern} OR (w ->> 'company') ILIKE {pattern})
            """)
        : db.Database.SqlQuery<Guid>($"""
            SELECT r."CandidateId" AS "Value" FROM recruitment."CandidateResumes" AS r
            WHERE (r."Profile" -> 'professionalTitle' ->> 'value') ILIKE {pattern}
               OR EXISTS (SELECT 1 FROM jsonb_array_elements(CASE WHEN jsonb_typeof(r."Profile" -> 'workExperience') = 'array'
                                                                   THEN r."Profile" -> 'workExperience' ELSE '[]'::jsonb END) AS w
                          WHERE (w ->> 'position') ILIKE {pattern})
            """);

    /// <summary>Кандидаты из места: город или район в карточке, место из разбора резюме — по любому из шаблонов (все написания места).</summary>
    private IQueryable<Guid> PlaceHits(IReadOnlyList<string> patterns)
    {
        var list = patterns.ToArray();
        return db.Database.SqlQuery<Guid>($"""
            SELECT c."Id" AS "Value" FROM recruitment."Candidates" AS c
            WHERE c."City" ILIKE ANY ({list}) OR c."District" ILIKE ANY ({list})
            UNION
            SELECT r."CandidateId" AS "Value" FROM recruitment."CandidateResumes" AS r
            WHERE (r."Profile" -> 'location' ->> 'value') ILIKE ANY ({list})
            """);
    }

    /// <summary>Подсказки фильтров и состояние HH для вкладки «HeadHunter».</summary>
    public async Task<OpenResumeOptions> OptionsAsync(RecruitmentContext ctx, CancellationToken ct)
    {
        See(ctx);
        var skills = await db.CandidateSkills.AsNoTracking().GroupBy(s => s.Normalized).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(40)
            .Select(g => g.Key).ToListAsync(ct);
        var vacancies = await db.Vacancies.AsNoTracking().Where(v => v.Status == VacancyStatus.Open || v.Status == VacancyStatus.Paused).OrderBy(v => v.Number)
            .Select(v => new RecruitmentOption(v.Id, v.Title, "V" + v.Number)).ToListAsync(ct);
        return new OpenResumeOptions(OpenResumeRules.Regions, OpenResumeRules.Districts, skills, RecruitmentRules.Sources, vacancies, ctx.CanManage,
            await HhStatusAsync(ctx, ct));
    }

    private async Task<OpenResumeHhStatus> HhStatusAsync(RecruitmentContext ctx, CancellationToken ct)
    {
        var c = await db.HhConnections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1, ct);
        var connected = c is { ProtectedAccessToken: not null, EmployerId: not null };
        var settings = await store.SettingsAsync(ct);
        var access = HhService.CachedAccess(settings);
        var left = Math.Max(0, settings.SearchRequestsPerDay - await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct));
        var message = !connected ? NotConnectedText
            : c!.Enabled == false ? DisabledText
            : access?.CanSearch == false ? NoAccessText
            : left == 0 ? "Суточное число запросов поиска HH по настройкам OneBase исчерпано — продолжить можно завтра или увеличить число в настройках поиска HH."
            : !ctx.CanManage ? "Искать в HH может HR (право «Подбор персонала: управление»)."
            : null;
        return new OpenResumeHhStatus(connected, c?.Enabled ?? false, access?.CanSearch, left, ctx.CanManage, message);
    }

    // ---------- HeadHunter: ручной поиск ----------

    /// <summary>
    /// Ручной поиск HR в базе резюме HH: одна страница выдачи (20 резюме) — один запрос поиска (Quota Guard: разрешение поиска OneBase и его
    /// суточное число). Полные резюме и контакты не запрашиваются. Свежесть — как у поиска по расписанию (срок и статусы из настроек). Найденные —
    /// в «HeadHunter AI Search» (без дублей); с вакансией — ещё и соответствие с оценкой по правилам (без AI).
    /// </summary>
    public async Task<HhManualSearchResult> SearchHhAsync(RecruitmentContext ctx, HhManualSearchInput input, CancellationToken ct)
    {
        Manage(ctx, "Искать в HH");
        if (input.VacancyId is { } vacancyId && !await db.Vacancies.AnyAsync(v => v.Id == vacancyId && v.Status == VacancyStatus.Open, ct))
        {
            throw new FieldValidationException("Оценивать найденных можно только для открытой вакансии.");
        }

        if (input.Page is < 0 or > 99)
        {
            throw new FieldValidationException("Страница выдачи HH — от 1 до 100.");
        }

        var settings = await store.SettingsAsync(ct);
        int Left(int used) => Math.Max(0, settings.SearchRequestsPerDay - used);
        HhManualSearchResult Stop(string status, string message, int used) => new(status, message, null, 0, input.Page, 0, 0, [], Left(used));

        var connection = await db.HhConnections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct);
        var usedBefore = await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct);
        if (connection is not { ProtectedAccessToken: not null, EmployerId: not null })
        {
            return Stop("not_connected", NotConnectedText, usedBefore);
        }

        if (!connection.Enabled)
        {
            return Stop("not_connected", DisabledText, usedBefore);
        }

        // Доступ к поиску по базе: проверка старше суток — проверить снова (бесплатные справочные методы), как перед поиском по расписанию.
        var now = clock.GetUtcNow();
        var access = HhService.CachedAccess(settings);
        if (access is null || access.CheckedAt < now.AddDays(-1))
        {
            try
            {
                access = await hh.RefreshAccessAsync(ctx.UserId, ct);
                settings = await store.SettingsAsync(ct);
            }
            catch (Exception ex) when (ex is HhApiException or HhBlockedException or HttpRequestException or FieldValidationException)
            {
                logger.LogWarning("HH: проверка доступа перед ручным поиском не выполнена — {Error}", ex.Message);
            }
        }

        if (access?.CanSearch == false)
        {
            return Stop("no_access", NoAccessText, usedBefore);
        }

        var areaName = OpenResumeRules.HhAreaName(input.Region, input.District);
        var area = await hh.AreaIdAsync(areaName, ct);
        string? notice = null;
        if (areaName is not null && area is not null && area == await hh.AreaIdAsync(null, ct))
        {
            notice = $"Города «{areaName}» нет в справочнике регионов HH — поиск по всему Узбекистану.";
        }

        var query = HhSearchRules.ValidQuery(OpenResumeRules.HhQuery(input, area, now.AddDays(-settings.MaxResumeAgeDays),
            HhResumeFreshness.Parse(settings.JobSearchStatuses)));
        var permit = await store.PermitAsync(HhOperations.ResumeSearch, true, null, ct);
        HhPage<HhResumeData> page;
        try
        {
            page = await hh.SearchResumesAsync(query, input.Page, OpenResumeRules.HhPerPage, permit, ctx.UserId, ct);
        }
        catch (HhBlockedException ex)
        {
            return Stop("blocked", ex.Message, await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct));
        }
        catch (HhApiException ex)
        {
            return Stop(HhOperations.IsBillingError(ex.Type, ex.Value) ? "no_access" : "failed", ex.Message, await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct));
        }
        catch (FieldValidationException ex)
        {
            return Stop("not_connected", ex.Message, usedBefore); // HH отключили между проверкой и запросом
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Stop("failed", "HH не ответил (сеть) — попробуйте ещё раз через минуту.", await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct));
        }

        var found = new List<(Guid Id, bool New)>();
        var skipped = 0;
        for (var i = 0; i < page.Items.Count; i++)
        {
            var item = page.Items[i];
            // HH вернул всё же устаревшее или «не ищет работу» — не заводим (как поиск по расписанию).
            if (store.Freshness(settings, item.UpdatedAt, item.JobSearchStatus).State is HhResumeFreshness.Stale or HhResumeFreshness.NotLooking)
            {
                skipped++;
                continue;
            }

            var r = await store.UpsertFoundAsync(item, input.VacancyId, null, input.Page * OpenResumeRules.HhPerPage + i + 1, ct, ctx.UserId);
            if (found.All(f => f.Id != r.ProspectId))
            {
                found.Add((r.ProspectId, r.NewProspect));
            }
        }

        if (input.VacancyId is { } evaluate && found.Count > 0)
        {
            await evaluator.EvaluateVacancyAsync(evaluate, ct); // оценка по правилам — сразу и бесплатно (без AI)
        }

        if (skipped > 0)
        {
            notice = string.Join(' ', new[] { notice, $"Пропущено резюме: {skipped} — устарели или человек не ищет работу (настройки свежести поиска HH)." }
                .Where(x => x is not null));
        }

        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "recruitment.open_resumes.hh_search", nameof(HhProspect), null, new
        {
            texts = query.Texts.Count, area, experience = input.Experience, vacancy = input.VacancyId, page = input.Page, page.Found, shown = found.Count, skipped,
        }, ct);
        var (rows, openedHidden) = await RowsAsync(found, input.VacancyId, settings, ct);
        if (openedHidden > 0)
        {
            notice = string.Join(' ', new[] { notice, $"Скрыто: {openedHidden} — контакты уже открыты, эти кандидаты во вкладке «Наша база» (фильтр «Контакты открыты»)." }
                .Where(x => x is not null));
        }

        return new HhManualSearchResult("ok", null, notice, page.Found, page.Page, page.Pages, skipped, rows,
            Left(await guard.UsedTodayAsync(HhOperations.ResumeSearch, ct)));
    }

    /// <summary>
    /// Строки найденных — в порядке выдачи HH: сводка последнего резюме, кандидат OneBase и «сохранён», оценка по вакансии (или лучшая). Кому уже открыли
    /// контакты — не показываются (они в «Нашей базе»): сколько скрыто.
    /// </summary>
    private async Task<(IReadOnlyList<HhFoundRow> Rows, int OpenedHidden)> RowsAsync(IReadOnlyList<(Guid Id, bool New)> found, Guid? vacancyId, HhSearchSettings settings,
        CancellationToken ct)
    {
        var ids = found.Select(f => f.Id).ToList();
        var people = await db.HhProspects.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var resumes = (await db.HhProspectResumes.AsNoTracking().Where(r => ids.Contains(r.ProspectId)).OrderByDescending(r => r.LastSeenAt)
                .Select(r => new { r.ProspectId, r.DataJson, r.SiteUrl }).ToListAsync(ct))
            .GroupBy(r => r.ProspectId).ToDictionary(g => g.Key, g => g.First());
        var scores = vacancyId is { } v
            ? await db.HhMatches.AsNoTracking().Where(m => ids.Contains(m.ProspectId) && m.VacancyId == v).ToDictionaryAsync(m => m.ProspectId, m => m.Score, ct)
            : new Dictionary<Guid, int?>();
        var candidateIds = people.Values.Where(p => p.CandidateId != null).Select(p => p.CandidateId!.Value).ToList();
        var saved = await db.Candidates.AsNoTracking().Where(c => candidateIds.Contains(c.Id) && c.SavedAt != null).Select(c => c.Id).ToListAsync(ct);
        var rows = new List<HhFoundRow>();
        var openedHidden = 0;
        foreach (var (id, isNew) in found)
        {
            if (!people.TryGetValue(id, out var p))
            {
                continue;
            }

            if (p.ContactsOpenedAt is not null)
            {
                openedHidden++;
                continue;
            }

            var resume = resumes.GetValueOrDefault(id);
            var data = HhSearchRules.FromDataJson(resume?.DataJson);
            var fresh = store.Freshness(settings, p.HhUpdatedAt, p.JobSearchStatus);
            var jobs = (data?.Jobs ?? []).Take(2)
                .Select(j => string.Join(" — ", new[] { j.Position, j.Company }.Where(x => !string.IsNullOrWhiteSpace(x))))
                .Where(x => x.Length > 0).ToList();
            var skills = data is null ? [] : data.Skills.Count > 0 ? data.Skills.Take(8).ToList() : data.ProfessionalRoles.Take(3).ToList();
            var name = p.ProtectedContacts is null ? null : store.Unprotect(p.ProtectedContacts)?.FullName;
            rows.Add(new HhFoundRow(p.Id, name, p.Title, p.Area, p.ExperienceMonths, p.SalaryAmount, p.SalaryCurrency, skills, jobs, p.Status.ToString(), p.DoNotContact,
                p.CandidateId, p.CandidateId is { } cid && saved.Contains(cid), p.HhUpdatedAt, p.JobSearchStatus, fresh.State, fresh.AgeDays, resume?.SiteUrl,
                vacancyId is null ? p.BestScore : scores.GetValueOrDefault(id), isNew));
        }

        return (rows, openedHidden);
    }

    /// <summary>
    /// «Сохранить» найденного в HH: в базу OneBase (обычный приём кандидата, без сообщений ему; с вакансией — и отклик на неё) и в «Сохранённые».
    /// Уже в базе и без вакансии — только отметка.
    /// </summary>
    public async Task<CandidateSavedView> SaveHhAsync(RecruitmentContext ctx, Guid prospectId, HhAddToBaseInput input, CancellationToken ct)
    {
        Manage(ctx, "Сохранять кандидатов");
        var person = await db.HhProspects.AsNoTracking().Where(p => p.Id == prospectId).Select(p => new { p.CandidateId }).FirstOrDefaultAsync(ct)
                     ?? throw new FieldNotFoundException("Найденный кандидат не найден (возможно, удалён по сроку хранения).");
        var candidateId = person.CandidateId is { } existing && input.VacancyId is null
            ? existing
            : await prospects.AddToBaseAsync(ctx, prospectId, input, ct);
        db.ChangeTracker.Clear();
        return await recruitment.SetSavedAsync(ctx, candidateId, true, ct);
    }

    // ---------- Первичный звонок ----------

    /// <summary>
    /// «Первичный звонок пройден» (карточка найденного в HH): вакансия — выбранная HR или единственная открытая вакансия соответствия; не в базе —
    /// добавляется в базу OneBase (обычный приём, без сообщений); заявка на вакансию — источник hh, этап «Новый» (существующая открытая не
    /// дублируется, закрытая возвращается в «Новый»); в истории заявки и найденного — «Первичный звонок пройден». Повтор ничего не меняет.
    /// </summary>
    public async Task<HhPrimaryCallResult> PrimaryCallAsync(RecruitmentContext ctx, Guid prospectId, HhPrimaryCallInput input, CancellationToken ct)
    {
        Manage(ctx, "Отмечать первичный звонок");
        var person = await db.HhProspects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == prospectId, ct)
                     ?? throw new FieldNotFoundException("Найденный кандидат не найден (возможно, удалён по сроку хранения).");
        Guid vacancyId;
        if (input.VacancyId is { } chosen)
        {
            vacancyId = chosen;
        }
        else
        {
            var matched = await db.HhMatches.AsNoTracking().Where(m => m.ProspectId == prospectId).Select(m => m.VacancyId).ToListAsync(ct);
            var open = await db.Vacancies.AsNoTracking().Where(v => matched.Contains(v.Id) && (v.Status == VacancyStatus.Open || v.Status == VacancyStatus.Paused))
                .Select(v => v.Id).ToListAsync(ct);
            vacancyId = open.Count == 1 ? open[0] : throw new FieldValidationException("Выберите вакансию, на которую кандидат прошёл первичный звонок.");
        }

        // Вакансию — до добавления в базу: на закрытую вакансию человек в базу не попадает.
        var vacancy = await db.Vacancies.AsNoTracking().Where(v => v.Id == vacancyId).Select(v => new { v.Title, v.Status }).FirstOrDefaultAsync(ct)
                      ?? throw new FieldNotFoundException("Вакансия не найдена.");
        if (vacancy.Status is not (VacancyStatus.Open or VacancyStatus.Paused))
        {
            throw new FieldValidationException($"Вакансия «{vacancy.Title}» не открыта — выберите открытую вакансию.");
        }

        var addedToBase = false;
        Guid candidateId;
        if (person.CandidateId is { } existing && await db.Candidates.AnyAsync(c => c.Id == existing, ct))
        {
            candidateId = existing;
        }
        else
        {
            candidateId = await prospects.AddToBaseAsync(ctx, prospectId, new HhAddToBaseInput(null), ct);
            addedToBase = true;
            db.ChangeTracker.Clear();
        }

        var application = await recruitment.PrimaryCallApplicationAsync(ctx, candidateId, vacancyId, ct);
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        var match = await db.HhMatches.FirstOrDefaultAsync(m => m.ProspectId == prospectId && m.VacancyId == vacancyId, ct);
        if (match is not null && (match.Review != HhMatchReview.Added || match.ApplicationId != application.ApplicationId))
        {
            (match.Review, match.ApplicationId, match.ReviewedAt, match.ReviewedById) = (HhMatchReview.Added, application.ApplicationId, now, ctx.UserId);
        }

        var prospect = await db.HhProspects.FirstAsync(p => p.Id == prospectId, ct);
        if (prospect.CandidateId != candidateId || prospect.Status != HhProspectStatus.InBase)
        {
            (prospect.CandidateId, prospect.Status) = (candidateId, HhProspectStatus.InBase);
        }

        if (!application.AlreadyRecorded)
        {
            store.Event(prospectId, OpenResumeRules.PrimaryCallEvent, ctx.UserId, vacancyId, match?.Id,
                $"{OpenResumeRules.PrimaryCallComment} — кандидат передан в подбор (Kanban «Кандидаты → HeadHunter»)."
                + (application.Reopened ? " Закрытая заявка возвращена в «Новый»." : string.Empty));
        }

        await db.SaveChangesAsync(ct);
        if (!application.AlreadyRecorded)
        {
            await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "recruitment.hh_search.primary_call", nameof(HhProspect), prospectId.ToString(), new
            {
                candidateId, application.ApplicationId, vacancyId, addedToBase, application.Created, application.Reopened,
            }, ct);
        }

        return new HhPrimaryCallResult(candidateId, application.ApplicationId, vacancyId, application.VacancyTitle, addedToBase, application.Created, application.Reopened,
            application.AlreadyRecorded, application.Stage, application.Source, prospect.DoNotContact);
    }

    private static string? Clean(string? value)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length <= 200 ? v : v[..200];
    }
}
