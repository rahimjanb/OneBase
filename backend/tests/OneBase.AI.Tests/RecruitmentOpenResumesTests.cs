using System.Reflection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Hh;
using OneBase.Domain.Recruitment;
using OneBase.Infrastructure.Persistence;
using OneBase.Infrastructure.Recruitment;
using OneBase.Infrastructure.Telegram;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// «Открытые резюме» (21.12.2026): поиск по базе кандидатов (слова из текста резюме, должность, стаж, город и район, навыки — все, «Сохранённые»,
/// источник), звёздочка «Сохранить», «Комментарий» с журналом и правами, ручной поиск в HH через Quota Guard без платных действий,
/// «Первичный звонок пройден» — заявка с источником hh на этапе «Новый» без дублей.
/// </summary>
[Collection(HhTestCollection.Name)]
public class RecruitmentOpenResumesTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private sealed record Ctx(IServiceScope Scope, OneBaseDbContext Db, RecruitmentContext Hr, RecruitmentService Recruitment, OpenResumesService Resumes,
        HhSearchStore Store, FakeHh Fake, Guid Vacancy, Guid Other) : IDisposable
    {
        public void Dispose() => Scope.Dispose();
    }

    private async Task<Ctx> StartAsync(bool connectHh = true)
    {
        await fixture.ResetAsync();
        typeof(HhQuotaGuard).GetMethod("ClearPauses", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
        typeof(HhService).GetMethod("ClearAreas", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
        var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        foreach (var task in new Func<Task>[]
                 {
                     () => db.HhProspects.ExecuteDeleteAsync(), () => db.HhSearchRuns.ExecuteDeleteAsync(), () => db.HhSearchSettings.ExecuteDeleteAsync(),
                     () => db.HhVacancySearches.ExecuteDeleteAsync(), () => db.HhConnections.ExecuteDeleteAsync(), () => db.HhApiCalls.ExecuteDeleteAsync(),
                     () => db.RecruitmentJobs.ExecuteDeleteAsync(), () => db.Candidates.ExecuteDeleteAsync(), () => db.Vacancies.ExecuteDeleteAsync(),
                 })
        {
            await task();
        }

        if (!await db.Departments.AnyAsync(d => d.Code == "it"))
        {
            db.Departments.Add(new OneBase.Domain.Identity.Department { Code = "it", Name = "ИТ" });
            await db.SaveChangesAsync();
        }

        var fake = new FakeHh();
        var type = typeof(TelegramAccountService).Assembly.GetType("OneBase.Infrastructure.Recruitment.HhClient")!;
        var api = (IHhApi)Activator.CreateInstance(type, new HttpClient(fake))!;
        var guard = new HhQuotaGuard(db, fixture.Clock, NullLogger<HhQuotaGuard>.Instance);
        var recruitment = sp.GetRequiredService<RecruitmentService>();
        var audit = sp.GetRequiredService<IAuditLogger>();
        var hh = new HhService(db, api, guard, sp.GetRequiredService<IDataProtectionProvider>(), recruitment, sp.GetRequiredService<RecruitmentExceptions>(), audit,
            fixture.Clock, NullLogger<HhService>.Instance);
        var hr = new RecruitmentContext(fixture.AdminId, true, true, []);
        if (connectHh)
        {
            await hh.SaveSettingsAsync(hr, new HhSettingsInput("client-1", "secret-1", "https://onebase.example.com/hr/recruitment/hh/callback", "dev@example.com", true),
                default);
            var url = await hh.StartConnectAsync(hr, default);
            await hh.CompleteConnectAsync(hr, "code-1", Uri.UnescapeDataString(url.Split("state=")[1].Split('&')[0]), default);
        }

        var it = (await db.Departments.FirstAsync(d => d.Code == "it")).Id;
        async Task<Guid> Vacancy(string title)
        {
            var v = await recruitment.CreateVacancyAsync(hr, new VacancyInput(title, it, "Поддержка серверов", "Windows Server", "5/2", 8_000_000, 12_000_000, "Ташкент", "full", 1, null),
                default);
            await recruitment.SetVacancyStatusAsync(hr, v.Id, VacancyStatus.Open, default);
            return v.Id;
        }

        var vacancy = await Vacancy("Системный администратор");
        var other = await Vacancy("Инженер техподдержки");
        var store = sp.GetRequiredService<HhSearchStore>();
        var evaluator = RecruitmentHhContactsTests.Evaluator(db, store, sp);
        var prospects = new HhProspects(db, store, hh, sp.GetRequiredService<HhMatchAnalysis>(), evaluator, recruitment, guard, audit, fixture.Clock);
        var resumes = new OpenResumesService(db, recruitment, store, hh, prospects, evaluator, guard, audit, fixture.Clock, NullLogger<OpenResumesService>.Instance);
        db.ChangeTracker.Clear();
        return new Ctx(scope, db, hr, recruitment, resumes, store, fake, vacancy, other);
    }

    /// <summary>Кандидат с полями резюме, навыками и (необязательно) документом резюме с текстом и разбором.</summary>
    private static async Task<Guid> CandidateAsync(Ctx c, string name, string? city, string? district, string? position, string? lastJob, int? months,
        string[] skills, string? text = null, string? profile = null, string source = "manual")
    {
        var id = (await c.Recruitment.CreateCandidateAsync(c.Hr, new CandidateInput(name, city, null, null, [], source, null, null, null, district), default)).CandidateId;
        var candidate = await c.Db.Candidates.SingleAsync(x => x.Id == id);
        (candidate.DesiredPosition, candidate.LastJob, candidate.ExperienceMonths) = (position, lastJob, months);
        foreach (var skill in skills)
        {
            c.Db.CandidateSkills.Add(new CandidateSkill
            {
                CandidateId = id, Name = skill, Normalized = OneBase.Application.Recruitment.Screening.ScreeningRules.NormalizeSkill(skill)!,
            });
        }

        if (text is not null || profile is not null)
        {
            c.Db.CandidateResumes.Add(new CandidateResume
            {
                CandidateId = id, FileName = "cv.pdf", ContentType = "application/pdf", ObjectKey = $"test/{id}", Source = "manual", Text = text, Profile = profile,
            });
        }

        await c.Db.SaveChangesAsync();
        c.Db.ChangeTracker.Clear();
        return id;
    }

    private static async Task<IReadOnlyList<string>> NamesAsync(Ctx c, OpenResumeQuery q) =>
        (await c.Resumes.SearchAsync(c.Hr, q, default)).Items.Select(i => i.FullName).Order().ToList();

    [PostgresFact]
    public async Task Search_filters_by_resume_text_position_experience_place_skills_saved_and_source()
    {
        using var c = await StartAsync(connectHh: false);
        var alisher = await CandidateAsync(c, "Алишер Каримов", "Чиланзар", null, "Торговый представитель", "Супервайзер", 50, ["1С", "Excel", "Продажи"],
            "Работал на складе Coca-Cola, вёл учёт товара в 1С, 100% выполнение плана",
            """{"professionalTitle":{"value":"Мерчендайзер"},"location":{"value":"Ташкент"},"workExperience":[{"position":"Экспедитор","company":"ООО Логистика"}]}""");
        await CandidateAsync(c, "Bobur Toshmatov", "Samarqand", null, "Водитель", null, 8, ["Категория C"], "Водитель-экспедитор, категория C", null, "referral");
        var dilnoza = await CandidateAsync(c, "Дилноза Юсупова", "Ташкент", "Юнусабадский район", null, "Кассир", 30, ["Excel", "1С: Розница"]);

        // Слова — из текста резюме (не из карточки), и все слова сразу; спецсимволы LIKE экранируются.
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Q: "склад coca-cola")));
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Q: "100%")));
        Assert.Empty(await NamesAsync(c, new OpenResumeQuery(Q: "_ло")));  // «_» — буква, а не любой символ LIKE
        Assert.Empty(await NamesAsync(c, new OpenResumeQuery(Q: "склад водитель")));
        Assert.Equal(["Bobur Toshmatov"], await NamesAsync(c, new OpenResumeQuery(Q: "экспедитор категория")));
        var hit = Assert.Single((await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(Q: "складе"), default)).Items);
        Assert.Contains("складе", hit.Snippet);

        // Должность: желаемая, последняя, заголовок и должности из разбора резюме.
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Position: "торговый")));
        Assert.Equal(["Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(Position: "кассир")));
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Position: "мерчендайзер")));
        // У Бобура «экспедитор» только в тексте резюме — по должности не находится (это поиск по словам).
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Position: "экспедитор")));

        // Стаж — чипы «без опыта» (до 11 мес.) и «от 3 лет»; неверный диапазон — ошибка.
        var (min, max) = OpenResumeRules.Experience("none");
        Assert.Equal(["Bobur Toshmatov"], await NamesAsync(c, new OpenResumeQuery(MinExperienceMonths: min, MaxExperienceMonths: max)));
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(MinExperienceMonths: OpenResumeRules.Experience("3").Min)));
        await Assert.ThrowsAsync<FieldValidationException>(() => c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(MinExperienceMonths: 40, MaxExperienceMonths: 12), default));

        // Город: любое написание, у Ташкента — и его районы («Чиланзар» в поле «Город»); район — указанный HR или из поля «Город».
        Assert.Equal(["Алишер Каримов", "Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(Region: "Toshkent")));
        Assert.Equal(["Bobur Toshmatov"], await NamesAsync(c, new OpenResumeQuery(Region: "Самарканд")));
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(District: "Chilonzor")));
        Assert.Equal(["Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(Region: "Ташкент", District: "Юнусабад")));
        var row = (await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(District: "Чиланзар"), default)).Items.Single();
        Assert.Equal(("Чиланзар", "Ташкент · Чиланзарский район"), (row.City, row.Place));
        Assert.Equal("Чиланзар", (await c.Db.Candidates.AsNoTracking().SingleAsync(x => x.Id == alisher)).City); // данные не меняются

        // Навыки — все выбранные сразу (AND), без учёта регистра; совпавшие — первыми.
        Assert.Equal(["Алишер Каримов", "Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(Skills: ["excel"])));
        Assert.Equal(["Алишер Каримов", "Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(Skills: ["Excel", "1с"])));
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Skills: ["Excel", "продажи"])));
        Assert.Equal("Продажи", (await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(Skills: ["продажи"]), default)).Items.Single().Skills[0]);

        // Источник и «Сохранённые».
        Assert.Equal(["Bobur Toshmatov"], await NamesAsync(c, new OpenResumeQuery(Source: "referral")));
        await c.Recruitment.SetSavedAsync(c.Hr, dilnoza, true, default);
        Assert.Equal(["Дилноза Юсупова"], await NamesAsync(c, new OpenResumeQuery(OnlySaved: true)));
        Assert.Equal("Дилноза Юсупова", (await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(Sort: "saved"), default)).Items[0].FullName);
        Assert.Equal(3, (await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(), default)).Total);

        // Всё сразу.
        Assert.Equal(["Алишер Каримов"], await NamesAsync(c, new OpenResumeQuery(Q: "1С", Position: "представитель", MinExperienceMonths: 12, Region: "Ташкент",
            District: "Чиланзар", Skills: ["Excel"])));

        // Без права «просмотр» — нельзя.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => c.Resumes.SearchAsync(new RecruitmentContext(Guid.NewGuid(), false, false, []), new OpenResumeQuery(), default));
    }

    [PostgresFact]
    public async Task Saved_toggle_is_idempotent_audited_and_manage_only()
    {
        using var c = await StartAsync(connectHh: false);
        var id = await CandidateAsync(c, "Санжар Алиев", "Ташкент", null, "Кладовщик", null, 24, []);

        var saved = await c.Recruitment.SetSavedAsync(c.Hr, id, true, default);
        Assert.True(saved.Saved);
        Assert.NotNull(saved.SavedAt);
        Assert.Equal("Администратор", saved.SavedBy);
        await c.Recruitment.SetSavedAsync(c.Hr, id, true, default); // повторно — без изменений и без второй записи журнала
        Assert.Equal(1, await c.Db.AuditLogs.CountAsync(a => a.Action == "recruitment.candidate.saved" && a.EntityId == id.ToString()));
        var card = await c.Recruitment.CandidateAsync(c.Hr, id, default);
        Assert.Equal(("Администратор", true), (card.SavedBy, card.SavedAt is not null));
        Assert.True((await c.Recruitment.CandidatesAsync(c.Hr, new CandidateQuery(null, null, null, false), default)).Items.Single().Saved);

        var viewer = new RecruitmentContext(Guid.NewGuid(), true, false, []);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => c.Recruitment.SetSavedAsync(viewer, id, false, default));

        var removed = await c.Recruitment.SetSavedAsync(c.Hr, id, false, default);
        Assert.Equal((false, (DateTimeOffset?)null, (string?)null), (removed.Saved, removed.SavedAt, removed.SavedBy));
        Assert.True(await c.Db.AuditLogs.AnyAsync(a => a.Action == "recruitment.candidate.unsaved" && a.EntityId == id.ToString()));
        Assert.Null((await c.Db.Candidates.AsNoTracking().SingleAsync(x => x.Id == id)).SavedById);
    }

    [PostgresFact]
    public async Task Comment_is_saved_in_the_card_with_author_audit_limit_and_rights()
    {
        using var c = await StartAsync(connectHh: false);
        var id = await CandidateAsync(c, "Малика Рахимова", "Ташкент", null, "Оператор", null, 12, []);

        var view = await c.Recruitment.SaveCommentAsync(c.Hr, id, "  Перезвонить после 18:00, хочет офис рядом с метро  ", default);
        Assert.Equal(("Перезвонить после 18:00, хочет офис рядом с метро", "Администратор", true), (view.Text, view.UpdatedBy, view.CanEdit));
        var card = await c.Recruitment.CandidateAsync(c.Hr, id, default);
        Assert.Equal(("Перезвонить после 18:00, хочет офис рядом с метро", "Администратор"), (card.Notes, card.NotesUpdatedBy));
        Assert.NotNull(card.NotesUpdatedAt);

        await c.Recruitment.SaveCommentAsync(c.Hr, id, "Пришёл на встречу", default);
        await c.Recruitment.SaveCommentAsync(c.Hr, id, "Пришёл на встречу", default); // без изменений — без записи журнала
        var logs = await c.Db.AuditLogs.AsNoTracking().Where(a => a.Action == "recruitment.candidate.comment" && a.EntityId == id.ToString()).OrderBy(a => a.Id)
            .Select(a => a.Data!).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.Contains("Перезвонить после 18:00", logs[1]); // «было»
        Assert.Contains("Пришёл на встречу", logs[1]); // «стало»

        // Комментарий в строке «Открытых резюме» и отдельным запросом.
        var row = (await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(Q: "Малика"), default)).Items.Single();
        Assert.Equal(("Пришёл на встречу", "Администратор"), (row.Comment, row.CommentUpdatedBy));
        Assert.Equal("Пришёл на встречу", (await c.Recruitment.CommentAsync(c.Hr, id, default)).Text);

        // Лимит 4000, пустой — очищает; «просмотр» — только читать.
        await Assert.ThrowsAsync<FieldValidationException>(() => c.Recruitment.SaveCommentAsync(c.Hr, id, new string('а', 4001), default));
        var viewer = new RecruitmentContext(Guid.NewGuid(), true, false, []);
        Assert.False((await c.Recruitment.CommentAsync(viewer, id, default)).CanEdit);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => c.Recruitment.SaveCommentAsync(viewer, id, "чужой текст", default));
        Assert.Null((await c.Recruitment.SaveCommentAsync(c.Hr, id, "   ", default)).Text);
        Assert.Null((await c.Db.Candidates.AsNoTracking().SingleAsync(x => x.Id == id)).Notes);

        // Правка карточки не трогает комментарий, если его не меняли; район сохраняется.
        await c.Recruitment.SaveCommentAsync(c.Hr, id, "Готова выйти с понедельника", default);
        var before = await c.Db.AuditLogs.CountAsync(a => a.Action == "recruitment.candidate.comment");
        var updated = await c.Recruitment.UpdateCandidateAsync(c.Hr, id, new CandidateUpdateInput("Малика Рахимова", "Ташкент", null, "Готова выйти с понедельника", null,
            "Мирзо-Улугбекский район"), default);
        Assert.Equal(("Мирзо-Улугбекский район", "Ташкент · Мирзо-Улугбекский район"), (updated.District, updated.Place));
        Assert.Equal(before, await c.Db.AuditLogs.CountAsync(a => a.Action == "recruitment.candidate.comment"));
    }

    [PostgresFact]
    public async Task Manual_hh_search_goes_through_the_quota_guard_without_paid_calls_and_saves_found_people()
    {
        using var c = await StartAsync();
        await c.Store.SaveSettingsAsync(c.Hr, new HhSearchSettingsInput(SearchRequestsPerDay: 1), default);

        // Без слов, должности и навыков — HH искать нечем.
        await Assert.ThrowsAsync<FieldValidationException>(() => c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Region: "Ташкент"), default));
        // «Просмотр» — искать нельзя.
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            c.Resumes.SearchHhAsync(new RecruitmentContext(Guid.NewGuid(), true, false, []), new HhManualSearchInput(Keywords: "администратор"), default));

        var result = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput("Windows", "Системный администратор", ["Active Directory"], "3", null, "Чиланзар",
            c.Vacancy), default);
        Assert.Equal(("ok", 2, 0), (result.Status, result.Items.Count, result.SearchesLeftToday));
        Assert.All(result.Items, i => Assert.True(i.New));
        Assert.All(result.Items, i => Assert.NotNull(i.Score)); // оценка для вакансии — по правилам, без AI

        // Запрос: слова везде, должность в названии, навыки в поле «навыки», опыт, регион Ташкент (район — к тексту), свежесть.
        var query = Uri.UnescapeDataString(Assert.Single(c.Fake.ResumeQueries));
        Assert.Contains("text.field=title", query);
        Assert.Contains("text.field=skills", query);
        Assert.Contains("experience=between3And6", query);
        Assert.Contains("area=2759", query);
        Assert.Contains("Чиланзар", query);
        // Платного нет: ни просмотра полного резюме, ни контактов.
        Assert.DoesNotContain(c.Fake.Requests, r => r.Url.Contains("/resumes/s", StringComparison.Ordinal));
        var calls = await c.Db.HhApiCalls.AsNoTracking().ToListAsync();
        Assert.Equal(("manual", true), (calls.Single(x => x.Operation == HhOperations.ResumeSearch).Trigger, calls.Single(x => x.Operation == HhOperations.ResumeSearch).Allowed));
        Assert.DoesNotContain(calls, x => x.Operation is HhOperations.ResumeViewFound or HhOperations.Contacts or HhOperations.ResumeView);

        // Найденные — в «HeadHunter AI Search» с событием «найден поиском HR», без дублей при повторе.
        Assert.Equal(2, await c.Db.HhProspects.CountAsync());
        Assert.Equal(2, await c.Db.HhMatches.CountAsync(m => m.VacancyId == c.Vacancy));
        Assert.Contains(await c.Db.HhProspectEvents.AsNoTracking().Select(e => e.Text).ToListAsync(), t => t != null && t.Contains("Открытых резюме"));

        // Суточное число поисков исчерпано — Quota Guard не пускает, HH не вызывается.
        var blocked = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Keywords: "администратор"), default);
        Assert.Equal(("blocked", 0), (blocked.Status, blocked.Items.Count));
        Assert.Single(c.Fake.ResumeQueries);

        // «Сохранить» найденного: в базу OneBase (с вакансией — заявка hh) и в «Сохранённые».
        var first = result.Items[0];
        var saved = await c.Resumes.SaveHhAsync(c.Hr, first.ProspectId, new HhAddToBaseInput(c.Vacancy), default);
        Assert.True(saved.Saved);
        var candidate = await c.Db.Candidates.AsNoTracking().Include(x => x.Applications).SingleAsync(x => x.Id == saved.CandidateId);
        Assert.NotNull(candidate.SavedAt);
        var app = Assert.Single(candidate.Applications);
        Assert.Equal((c.Vacancy, "hh", ApplicationStage.New), (app.VacancyId, app.Source, app.Stage));
        Assert.Equal(saved.CandidateId, (await c.Db.HhProspects.AsNoTracking().SingleAsync(p => p.Id == first.ProspectId)).CandidateId);
        Assert.Empty(await c.Db.TelegramOutgoingMessages.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task Manual_hh_search_explains_missing_connection_and_access()
    {
        using (var off = await StartAsync(connectHh: false))
        {
            var options = await off.Resumes.OptionsAsync(off.Hr, default);
            Assert.False(options.Hh.Connected);
            Assert.Contains("HH.uz", options.Hh.Message);
            var r = await off.Resumes.SearchHhAsync(off.Hr, new HhManualSearchInput(Keywords: "водитель"), default);
            Assert.Equal("not_connected", r.Status);
            Assert.Contains("Настройки → Интеграции → HR → HH.uz", r.Message);
            Assert.Contains(options.Regions, x => x == "Ташкент");
            Assert.Contains(options.Districts, x => x.StartsWith("Чиланзар", StringComparison.Ordinal));
        }

        using var c = await StartAsync();
        c.Fake.Search = "payment";
        var paid = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Keywords: "водитель"), default);
        Assert.Equal(("no_access", 0), (paid.Status, paid.Items.Count));
        Assert.Empty(await c.Db.HhProspects.ToListAsync());
    }

    /// <summary>
    /// 28.12.2026: кому открыли контакты в HeadHunter AI Search — во вкладке поиска HH не показываются (они в «Нашей базе», в пояснении — сколько
    /// скрыто); открытые раньше без карточки в базе — добавляются при открытии «Нашей базы» и видны с фильтром «Контакты открыты».
    /// </summary>
    [PostgresFact]
    public async Task People_with_opened_contacts_move_from_hh_results_to_our_base()
    {
        using var c = await StartAsync();
        var first = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Keywords: "администратор"), default);
        Assert.Equal(2, first.Items.Count);
        var opened = first.Items[0].ProspectId;
        await c.Db.HhProspects.Where(p => p.Id == opened).ExecuteUpdateAsync(u => u.SetProperty(p => p.ContactsOpenedAt, DateTimeOffset.UtcNow));
        c.Db.ChangeTracker.Clear();

        var again = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Keywords: "администратор"), default);
        Assert.Equal(first.Items[1].ProspectId, Assert.Single(again.Items).ProspectId);
        Assert.Contains("контакты уже открыты", again.Notice);

        Assert.Empty((await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(OnlySaved: true), default)).Items);
        var page = await c.Resumes.SearchAsync(c.Hr, new OpenResumeQuery(ContactsOpened: true), default);
        var row = Assert.Single(page.Items);
        Assert.NotNull(row.ContactsOpenedAt);
        Assert.Equal(row.Id, (await c.Db.HhProspects.AsNoTracking().SingleAsync(p => p.Id == opened)).CandidateId);
    }

    [PostgresFact]
    public async Task Primary_call_creates_one_hh_application_at_new_and_never_duplicates()
    {
        using var c = await StartAsync();
        var found = await c.Resumes.SearchHhAsync(c.Hr, new HhManualSearchInput(Keywords: "администратор", VacancyId: c.Vacancy), default);
        var prospect = found.Items[0].ProspectId;

        // Без вакансии и с двумя открытыми вариантами — нужно выбрать (вакансия соответствия одна — её и берём).
        var other = found.Items[1].ProspectId;
        var otherResume = await c.Db.HhProspectResumes.AsNoTracking().FirstAsync(r => r.ProspectId == other);
        await c.Store.UpsertFoundAsync(HhSearchRules.FromDataJson(otherResume.DataJson)!, c.Other, null, 1, default);
        await Assert.ThrowsAsync<FieldValidationException>(() => c.Resumes.PrimaryCallAsync(c.Hr, other, new HhPrimaryCallInput(null), default));
        Assert.Null((await c.Db.HhProspects.AsNoTracking().SingleAsync(p => p.Id == other)).CandidateId); // вакансия проверяется до «в базу»

        // «Просмотр» — нельзя.
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            c.Resumes.PrimaryCallAsync(new RecruitmentContext(Guid.NewGuid(), true, false, []), prospect, new HhPrimaryCallInput(c.Vacancy), default));

        // Первый раз: в базу, заявка hh на «Новый», событие истории HH и комментарий в истории заявки.
        var first = await c.Resumes.PrimaryCallAsync(c.Hr, prospect, new HhPrimaryCallInput(null), default);
        Assert.Equal((true, true, false, false, "New", "hh", c.Vacancy), (first.AddedToBase, first.ApplicationCreated, first.Reopened, first.AlreadyRecorded, first.Stage,
            first.ApplicationSource, first.VacancyId));
        var app = await c.Db.CandidateApplications.AsNoTracking().SingleAsync(a => a.Id == first.ApplicationId);
        Assert.Equal((first.CandidateId, ApplicationStage.New, "hh"), (app.CandidateId, app.Stage, app.Source));
        var events = await c.Db.ApplicationEvents.AsNoTracking().Where(e => e.ApplicationId == app.Id).ToListAsync();
        Assert.Single(events, e => e.Comment == OpenResumeRules.PrimaryCallComment && e.Source == "hr" && e.ToStage == ApplicationStage.New);
        Assert.Equal(1, await c.Db.HhProspectEvents.CountAsync(e => e.ProspectId == prospect && e.Kind == OpenResumeRules.PrimaryCallEvent));
        var match = await c.Db.HhMatches.AsNoTracking().SingleAsync(m => m.ProspectId == prospect && m.VacancyId == c.Vacancy);
        Assert.Equal((HhMatchReview.Added, first.ApplicationId), (match.Review, match.ApplicationId));
        Assert.Equal(HhProspectStatus.InBase, (await c.Db.HhProspects.AsNoTracking().SingleAsync(p => p.Id == prospect)).Status);
        Assert.True(await c.Db.AuditLogs.AnyAsync(a => a.Action == "recruitment.hh_search.primary_call"));

        // Повторно — ничего не дублируется.
        var again = await c.Resumes.PrimaryCallAsync(c.Hr, prospect, new HhPrimaryCallInput(c.Vacancy), default);
        Assert.Equal((first.ApplicationId, false, false, true), (again.ApplicationId, again.AddedToBase, again.ApplicationCreated, again.AlreadyRecorded));
        Assert.Equal(1, await c.Db.CandidateApplications.CountAsync(a => a.CandidateId == first.CandidateId));
        Assert.Equal(1, await c.Db.ApplicationEvents.CountAsync(e => e.ApplicationId == first.ApplicationId && e.Comment == OpenResumeRules.PrimaryCallComment));
        Assert.Equal(1, await c.Db.HhProspectEvents.CountAsync(e => e.ProspectId == prospect && e.Kind == OpenResumeRules.PrimaryCallEvent));
        Assert.Equal(1, await c.Db.Candidates.CountAsync());

        // Отказ, затем снова звонок — та же заявка возвращается на «Новый» (уникальность кандидат + вакансия), без второй заявки.
        await c.Recruitment.ChangeStageAsync(c.Hr, first.ApplicationId, new StageInput(ApplicationStage.Rejected, null, "Не вышел на связь"), default);
        var reopened = await c.Resumes.PrimaryCallAsync(c.Hr, prospect, new HhPrimaryCallInput(c.Vacancy), default);
        Assert.Equal((first.ApplicationId, true, false, "New"), (reopened.ApplicationId, reopened.Reopened, reopened.ApplicationCreated, reopened.Stage));
        Assert.Equal(1, await c.Db.CandidateApplications.CountAsync(a => a.CandidateId == first.CandidateId));

        // Кандидат уже в базе, но без заявки на эту вакансию — заявка создаётся, в базу повторно не добавляется.
        var second = await c.Resumes.PrimaryCallAsync(c.Hr, prospect, new HhPrimaryCallInput(c.Other), default);
        Assert.Equal((false, true, first.CandidateId, "hh"), (second.AddedToBase, second.ApplicationCreated, second.CandidateId, second.ApplicationSource));
        Assert.Equal(2, await c.Db.CandidateApplications.CountAsync(a => a.CandidateId == first.CandidateId));
    }

    [Fact]
    public void Rules_build_hh_query_places_and_keywords()
    {
        Assert.Equal(["склад", "1С", "C++"], OpenResumeRules.Keywords("  склад, 1С;  «C++» склад a "));
        Assert.Equal("%50\\%\\_x%", OpenResumeRules.Contains("50%_x"));
        Assert.Throws<FieldValidationException>(() => OpenResumeRules.Experience("10"));
        Assert.Equal("Ташкент · Чиланзарский район", OpenResumeRules.PlaceLine("Чиланзар", null));
        Assert.Equal("Самарканд", OpenResumeRules.PlaceLine("Самарканд", null));
        Assert.Equal("Ташкент · Юнусабадский район", OpenResumeRules.PlaceLine("Ташкент", "Юнусабадский район"));
        Assert.Null(OpenResumeRules.PlaceLine(null, " "));
        Assert.Equal("Ташкент", OpenResumeRules.HhAreaName(null, "Юнусабад"));
        Assert.Equal("Ташкент", OpenResumeRules.HhAreaName("Toshkent", null));

        var query = OpenResumeRules.HhQuery(new HhManualSearchInput("склад", "Кладовщик", ["1С", "Excel"], "none", null, "Юнусабад"), "2759",
            DateTimeOffset.UtcNow.AddDays(-60), ["active_search"]);
        Assert.Equal(["2759"], query.Areas);
        Assert.Equal(["noExperience"], query.Experience);
        Assert.Contains(query.Texts, t => t.Field == "title" && t.Text == "Кладовщик");
        Assert.Contains(query.Texts, t => t.Field == "skills" && t.Text.Contains("Excel"));
        Assert.Contains(query.Texts, t => t.Logic == "any" && t.Text.Contains("Юнусабад"));
        Assert.Equal(4, HhSearchRules.ValidQuery(query).Texts.Count);
        Assert.Throws<FieldValidationException>(() => OpenResumeRules.HhQuery(new HhManualSearchInput(Region: "Ташкент"), "2759", DateTimeOffset.UtcNow, []));
    }
}
