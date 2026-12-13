using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Documents;
using OneBase.Application.Recruitment.Jobs;
using OneBase.Application.Recruitment.Kanban;
using OneBase.Application.Recruitment.Qualification;
using OneBase.Application.Recruitment.Telegram;
using OneBase.Application.Telegram;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// AI-рекрутер — сценарии задания: новый день и возвращение через несколько дней (1–2), другая вакансия без преждевременного приглашения (3),
/// проверка опыта (4), регион (5), резюме Word (6), резюме из переписки (7), жёсткий контроль зарплаты (8), аватар Telegram (9), emoji и
/// форматирование (10), голосовые (11), ближайшее свободное время (12), без пересечений (13), одновременная запись (14), повторное обращение
/// (15). Модель — подставная (ответы по сценарию), Telegram и распознавание речи — подставные: проверяется логика OneBase, а не качество модели.
/// </summary>
public class RecruiterQualificationDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private readonly HrHarness _hr = new(fixture, 9700);

    /// <summary>Понедельник 16.11.2026, 10:00 Ташкента.</summary>
    private static readonly DateTimeOffset Monday = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Local(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(5)).ToUniversalTime();

    private static string Reply(string text, string? extra = null) =>
        $"{{\"action\":\"reply\",\"messages\":[{JsonSerializer.Serialize(text)}]{(extra is null ? string.Empty : "," + extra)}}}";

    private static string Facts(params (string Key, string Value)[] facts) =>
        "\"facts\":{" + string.Join(",", facts.Select(f => $"{JsonSerializer.Serialize(f.Key)}:{JsonSerializer.Serialize(f.Value)}")) + "}";

    private async Task<(IServiceScope Scope, OneBaseDbContext Db)> StartAsync(DateTimeOffset? now = null)
    {
        var (scope, db) = await _hr.StartAsync();
        fixture.Clock.Now = now ?? Monday;
        return (scope, db);
    }

    private async Task<(Guid Id, int Number)> VacancyAsync(IServiceProvider sp, string title, string? city, decimal? from, decimal? to, string? conditions = null,
        string? requirements = null)
    {
        var service = sp.GetRequiredService<RecruitmentService>();
        var v = await service.CreateVacancyAsync(_hr.Hr, new VacancyInput(title, _hr.Sales, $"{title}: работа с клиентами", requirements, conditions, from, to, city, "full", 1, null),
            default);
        await service.SetVacancyStatusAsync(_hr.Hr, v.Id, VacancyStatus.Open, default);
        var db = sp.GetRequiredService<OneBaseDbContext>();
        return (v.Id, (await db.Vacancies.AsNoTracking().SingleAsync(x => x.Id == v.Id)).Number);
    }

    /// <summary>Настройки собеседований вакансии: интервьюер — админ, длительность, часы, пн–пт, срок записи 1 ч, без порога оценки.</summary>
    private async Task InterviewSettingsAsync(IServiceProvider sp, Guid vacancy, int minutes, string start = "09:00", string end = "18:00") =>
        await sp.GetRequiredService<InterviewService>().SaveSettingsAsync(_hr.Hr, vacancy, new InterviewSettingsInput(fixture.AdminId, [], minutes, "1,2,3,4,5",
            start, end, null, 1, 14, "office", "Ташкент, ул. Навои, 1", null, null, null, null), default);

    private async Task<HrHarness.Chat> ApplyAsync(int number, string firstReply = "Здравствуйте! Расскажите о себе.")
    {
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(_ => Reply(firstReply));
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        return chat;
    }

    private static async Task<CandidateApplication> ApplicationAsync(OneBaseDbContext db, HrHarness.Chat chat, Guid vacancy)
    {
        var candidate = await HrHarness.CandidateAsync(db, chat);
        return await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == vacancy);
    }

    private static async Task<string> LastAsync(OneBaseDbContext db, HrHarness.Chat chat) => (await HrHarness.SentAsync(db, chat))[^1];

    // ---------- 1–2. Новый день и возвращение ----------

    [PostgresFact]
    public async Task New_day_greets_once_and_keeps_the_history_returning_after_days_does_not_continue_the_old_question()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var (vacancy, number) = await VacancyAsync(scope.ServiceProvider, "Водитель", "Ташкент", 6_000_000, 8_000_000);
        var chat = await ApplyAsync(number, "Здравствуйте! В каком городе Вы живёте?");
        fixture.Gateway.Script.Enqueue(_ => Reply("Спасибо! Есть ли у Вас опыт водителем?", Facts(("city", "Ташкент"))));
        await _hr.SayAsync(chat, "Живу в Ташкенте");

        // Тест 1. Вторник: кандидат пишет впервые за день — модель знает это и видит вчерашнюю историю; забыла поздороваться — приветствие правилом.
        fixture.Clock.Now = Monday.AddDays(1);
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("впервые за сегодня", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("Живу в Ташкенте", StringComparison.Ordinal)); // история не потеряна
            Assert.Contains(m, x => x.Content.Contains("[Система: перерыв 1 дн.", StringComparison.Ordinal));
            return Reply("Продолжим обсуждение вакансии? Есть ли у Вас опыт водителем?");
        });
        await _hr.SayAsync(chat, "Добрый день, я по вчерашней вакансии");
        Assert.Equal("Здравствуйте! Продолжим обсуждение вакансии? Есть ли у Вас опыт водителем?", await LastAsync(db, chat));

        // В тот же день — без нового приветствия.
        fixture.Clock.Now = Monday.AddDays(1).AddMinutes(10);
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("не здоровайся заново", StringComparison.Ordinal));
            return Reply("Отлично, сколько лет?");
        });
        await _hr.SayAsync(chat, "Да, есть опыт");
        Assert.Equal("Отлично, сколько лет?", await LastAsync(db, chat));

        // Тест 2. Через 4 дня: «вернулся», не продолжаем старый вопрос; профиль (город) помнит; приветствие «Рад снова Вас видеть».
        fixture.Clock.Now = Monday.AddDays(5);
        var before = await db.TelegramConversationMessages.CountAsync();
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("вернулся через 4 дн.", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("Не продолжай старый вопрос", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("✓ city: Город проживания — Ташкент", StringComparison.Ordinal)); // профиль помнит
            return Reply("Вы всё ещё рассматриваете вакансию водителя?");
        });
        await _hr.SayAsync(chat, "Здравствуйте");
        Assert.Equal("Здравствуйте! Рад снова Вас видеть. Вы всё ещё рассматриваете вакансию водителя?", await LastAsync(db, chat));
        Assert.True(await db.TelegramConversationMessages.CountAsync() > before); // история не удалялась
        var state = await db.RecruiterDialogStates.AsNoTracking().SingleAsync();
        Assert.Equal((DialogSessionRules.Returning, 4, DateOnly.FromDateTime(Monday.AddDays(5).ToOffset(TimeSpan.FromHours(5)).DateTime)),
            (state.SessionKind, state.GapDays, state.GreetedOn!.Value));
        Assert.Equal(vacancy, state.FocusVacancyId);
    }

    // ---------- 3. Другая вакансия ----------

    [PostgresFact]
    public async Task Asking_about_another_vacancy_starts_its_own_qualification_and_never_invites_at_once()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (agent, agentNumber) = await VacancyAsync(sp, "Торговый агент", "Ташкент", 5_000_000, 7_000_000);
        var (supervisor, supervisorNumber) = await VacancyAsync(sp, "Супервайзер", "Ташкент", 9_000_000, 12_000_000);
        await InterviewSettingsAsync(sp, agent, 30);
        await InterviewSettingsAsync(sp, supervisor, 30);
        var chat = await ApplyAsync(agentNumber);
        // По агенту кандидат многое рассказал (опыт агентом, точки, план).
        fixture.Gateway.Script.Enqueue(_ => Reply("Спасибо!", Facts(("specialty_experience", "3 года торговым агентом"), ("agent_products", "напитки"),
            ("agent_outlets", "60 точек"), ("agent_plan", "план 100–110%"), ("city", "Ташкент"))));
        await _hr.SayAsync(chat, "3 года агентом, напитки, 60 точек, план выполнял");

        // «А есть вакансия супервайзера?» — модель (как в ошибке) сразу зовёт на собеседование по другой вакансии: система не приглашает,
        // переключает разговор на супервайзера и просит модель переписать ответ — со своим вопросом квалификации.
        fixture.Gateway.Script.Enqueue(_ => $"{{\"action\":\"propose_interview\",\"messages\":[\"Приходите завтра на собеседование\"],\"vacancy\":\"V{supervisorNumber}\"}}");
        fixture.Gateway.Script.Enqueue(m =>
        {
            var check = m.Last(x => x.Content.Contains("[Проверка системы", StringComparison.Ordinal)).Content;
            Assert.Contains("Приглашать на собеседование рано", check);
            Assert.Contains("Опыт по этой специальности", check); // опыт агентом в квалификацию супервайзера не переносится
            return Reply("Да, у нас есть такая вакансия. Расскажите, пожалуйста, есть ли у Вас опыт работы супервайзером?", $"\"vacancy\":\"V{supervisorNumber}\"");
        });
        await _hr.SayAsync(chat, "А у вас есть вакансия супервайзера?");
        Assert.Equal("Да, у нас есть такая вакансия. Расскажите, пожалуйста, есть ли у Вас опыт работы супервайзером?", await LastAsync(db, chat));
        Assert.False(await db.Interviews.AnyAsync());
        Assert.DoesNotContain(await HrHarness.SentAsync(db, chat), t => t.Contains("собеседование", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("hr.recruiter.qualification", fixture.Gateway.Calls[^1].Options.Context.Purpose);

        // Квалификации раздельные: у агента — опыт и профильные ответы, у супервайзера — своих фактов ещё нет.
        var qualification = sp.GetRequiredService<QualificationService>();
        var agentApp = await ApplicationAsync(db, chat, agent);
        var supervisorApp = await ApplicationAsync(db, chat, supervisor);
        var agentCheck = await qualification.CheckAsync(agentApp.Id, default);
        var supervisorCheck = await qualification.CheckAsync(supervisorApp.Id, default);
        Assert.Equal((VacancyRole.Agent, true, 3), (agentCheck.Role, agentCheck.ExperienceClaimed, agentCheck.ProbesDone));
        Assert.Equal((VacancyRole.Supervisor, false, 0), (supervisorCheck.Role, supervisorCheck.ExperienceClaimed, supervisorCheck.ProbesDone));
        Assert.Contains(supervisorCheck.Missing, l => l.Key == "specialty_experience");
        Assert.Contains(supervisorCheck.Lines, l => l is { Key: "city", Done: true }); // факт о человеке — общий
        Assert.Equal(supervisorApp.Id, (await db.RecruiterDialogStates.AsNoTracking().SingleAsync()).FocusApplicationId);

        // Высокая оценка резюме без квалификации тоже не рассылает варианты времени (автоприглашение после оценки).
        await sp.GetRequiredService<InterviewService>().SaveSettingsAsync(_hr.Hr, supervisor, new InterviewSettingsInput(fixture.AdminId, [], 30, "1,2,3,4,5",
            "09:00", "18:00", null, 1, 14, "office", null, null, null, 50, null), default);
        db.CandidateScores.Add(new CandidateScore { ApplicationId = supervisorApp.Id, CandidateId = supervisorApp.CandidateId, Overall = 95, Model = "test", Summary = "Сильный", CriteriaJson = "[]" });
        await db.SaveChangesAsync();
        await sp.GetRequiredService<IInterviewInviter>().AfterScoringAsync(supervisorApp.Id, default);
        Assert.False(await db.RecruitmentJobs.AnyAsync(j => j.Queue == RecruitmentQueues.Scheduling));
    }

    // ---------- 4–5. Проверка опыта и регион ----------

    [PostgresFact]
    public async Task Claimed_experience_is_checked_with_role_questions_and_a_regional_vacancy_asks_about_the_region_before_any_invitation()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Торговый агент", "Самарканд", 5_000_000, 7_000_000);
        await InterviewSettingsAsync(sp, vacancy, 30);
        var chat = await ApplyAsync(number);

        // Тест 4. «Да, опыт есть» и всё общее известно — модель зовёт: правило не пускает (нет профильных ответов и региона); переписать не
        // вышло — следующий вопрос шаблоном: профильный вопрос агента.
        var core = Facts(("full_name", "Азиз Каримов"), ("city", "Ташкент"), ("specialty_experience", "да, есть опыт"), ("work_history", "ООО «Савдо», 2021–2024"),
            ("duties", "продажи в точках"), ("reason_for_leaving", "переезд"), ("salary_expectation", "6 млн"), ("start_date", "через неделю"), ("resume", "нет резюме"));
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("Профиль: торговый агент", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("Удобно ли Вам работать в Самарканд?", StringComparison.Ordinal)); // тест 5: регион вакансии
            return $"{{\"action\":\"propose_interview\",\"messages\":[\"Отлично, приглашаем!\"],{core}}}";
        });
        await _hr.SayAsync(chat, "Да, опыт есть, работал агентом");
        var question = await LastAsync(db, chat);
        Assert.Equal(RecruiterTexts.QualificationAsk(CandidateLang.Ru, "agent_products", "Самарканд", "С какими продуктами работал"), question);
        Assert.False(await db.Interviews.AnyAsync());

        var check = await sp.GetRequiredService<QualificationService>().CheckAsync((await ApplicationAsync(db, chat, vacancy)).Id, default);
        // Умеренный отбор: два профильных ответа, регион и готовность ездить по точкам; добираться и где работал раньше — по желанию.
        Assert.Equal((false, true, 0, 2), (check.Complete, check.ExperienceClaimed, check.ProbesDone, check.ProbesRequired));
        Assert.Equal(["agent_products", "agent_outlets", "region_ok", "field_visits"], check.Missing.Select(m => m.Key));

        // Профильные ответы есть, регион ещё не выяснен — всё ещё рано.
        fixture.Gateway.Script.Enqueue(_ => $"{{\"action\":\"propose_interview\",\"messages\":[\"Приглашаем!\"],{Facts(("agent_products", "кондитерка"),
            ("agent_outlets", "80"), ("agent_daily_visits", "25 в день"))}}}");
        await _hr.SayAsync(chat, "Кондитерка, 80 точек, по 25 в день");
        Assert.Equal(RecruiterTexts.QualificationAsk(CandidateLang.Ru, "region_ok", "Самарканд", "Удобно работать в регионе вакансии"), await LastAsync(db, chat));

        // Тест 5. Регион выяснен (удобно, добирается, готов ездить по точкам, работал там раньше) — приглашение и вопрос о времени.
        fixture.Gateway.Script.Enqueue(_ => $"{{\"action\":\"propose_interview\",\"messages\":[\"Спасибо, Вы нам подходите!\"],{Facts(("region_ok", "да, переезжаю в Самарканд"),
            ("commute", "да, на машине"), ("field_visits", "да"), ("prev_region", "работал в Самарканде и Каттакургане"))}}}");
        await _hr.SayAsync(chat, "Переезжаю в Самарканд, на машине, работал там раньше");
        Assert.Equal($"Спасибо, Вы нам подходите! {RecruiterTexts.AskTime(CandidateLang.Ru)}", await LastAsync(db, chat));
        var proposed = await db.Interviews.AsNoTracking().SingleAsync();
        Assert.Equal((InterviewStatus.Proposed, "[]"), (proposed.Status, proposed.ProposedSlotsJson));
        Assert.Equal(ApplicationStage.Interview, (await ApplicationAsync(db, chat, vacancy)).Stage); // Kanban: «Собеседование»
    }

    [Fact]
    public void Supervisor_needs_two_role_answers_and_negative_experience_needs_none()
    {
        var supervisor = new Vacancy { Title = "Супервайзер отдела продаж", City = "Ташкент" };
        var person = new Dictionary<string, (string, string)>();
        var claimed = new Dictionary<string, (string, string)> { ["specialty_experience"] = ("да, 2 года", "candidate"), ["sup_team"] = ("8 агентов", "candidate") };
        var check = QualificationRules.Check(supervisor, person, claimed, new QualificationProfile("Азиз", null, null, null, null, null, false, true));
        Assert.Equal((VacancyRole.Supervisor, 1, 2), (check.Role, check.ProbesDone, check.ProbesRequired));
        Assert.Equal(["sup_regions"], check.Missing.Where(m => m.Group == QualificationRules.Experience).Select(m => m.Key));

        var none = QualificationRules.Check(supervisor, person, new Dictionary<string, (string, string)> { ["specialty_experience"] = ("нет, не работал", "candidate") },
            new QualificationProfile("Азиз", null, null, null, null, null, false, true));
        Assert.Equal((false, 0), (none.ExperienceClaimed, none.ProbesRequired));
        Assert.Equal(VacancyRole.Agent, QualificationRules.Role(new Vacancy { Title = "Торговый представитель" }));
        Assert.Equal(VacancyRole.Agent, QualificationRules.Role(new Vacancy { Title = "Savdo agenti" }));
        Assert.Equal(VacancyRole.General, QualificationRules.Role(new Vacancy { Title = "Бухгалтер" }));
        Assert.True(QualificationRules.AsksAge(new Vacancy { Title = "Агент", Requirements = "Возраст от 20 до 35 лет" }));
        Assert.False(QualificationRules.AsksAge(new Vacancy { Title = "Агент", Requirements = "Опыт от 2 лет" }));
    }

    // ---------- 6–7. Резюме ----------

    [PostgresFact]
    public async Task Word_resume_fills_the_qualification_and_without_a_resume_the_dialog_builds_one_from_facts_only()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Водитель-экспедитор", "Ташкент", 6_000_000, 8_000_000);
        var chat = await ApplyAsync(number);

        // Тест 6. Резюме Word: принято сразу, разобрано в фоне; места работы, город, образование — в квалификацию (источник — резюме), рекрутер
        // продолжает и спрашивает только недостающее.
        await _hr.SayAsync(chat, string.Empty, "rezyume.docx", ResumeDocumentTests.Fixture("resume.docx"),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        Assert.Equal(RecruiterTexts.ResumeReceived(CandidateLang.Ru), await LastAsync(db, chat));
        fixture.Gateway.Script.Enqueue(_ => JsonSerializer.Serialize(new
        {
            fullName = new { value = "Каримов Сардор", evidence = "Каримов", basis = "stated" },
            location = new { value = "Ташкент", evidence = "Ташкент", basis = "stated" },
            workExperience = new[] { new { company = "ООО «Логистика Плюс»", position = "водитель-экспедитор", from = "2019", to = "2024", description = "развоз товара" } },
            education = new[] { new { institution = "автотехникум", year = "2015" } },
            skills = new[] { new { value = "Категория C", basis = "stated" } },
            summary = "Водитель с опытом",
        }));
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("work_history: Где и сколько работал — водитель-экспедитор, ООО «Логистика Плюс», 2019 — 2024 (resume)",
                StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("спроси только то, чего в нём не хватает", StringComparison.Ordinal));
            return Reply("Посмотрел резюме. Почему Вы ушли из «Логистика Плюс»?");
        });
        await _hr.DrainAsync();
        Assert.Equal("Посмотрел резюме. Почему Вы ушли из «Логистика Плюс»?", await LastAsync(db, chat));
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var resumeFacts = await db.CandidateFacts.AsNoTracking().Where(f => f.CandidateId == candidate.Id && f.Source == "resume").Select(f => f.Key).ToListAsync();
        Assert.Contains("work_history", resumeFacts);
        Assert.Contains("education", resumeFacts);
        var check = await sp.GetRequiredService<QualificationService>().CheckAsync((await ApplicationAsync(db, chat, vacancy)).Id, default);
        Assert.Contains(check.Lines, l => l is { Key: "resume", Done: true });
        Assert.Contains(check.Lines, l => l is { Key: "work_history", Done: true, Source: "resume" });

        // Тест 7. Другой кандидат без резюме: сведения собираются в переписке — резюме OneBase составляет само, только из сказанного.
        var other = await ApplyAsync(number);
        fixture.Gateway.Script.Enqueue(_ => Reply("Понял, без резюме тоже можно. Где Вы работали?", Facts(("resume", "резюме нет"))));
        await _hr.SayAsync(other, "Резюме нет");
        fixture.Gateway.Script.Enqueue(_ => Reply("Какие были обязанности?", Facts(("work_history", "«Трансавто», водитель, 2020–2023"), ("skills", "категория C, Excel")) +
            ",\"work\":[{\"company\":\"Трансавто\",\"position\":\"водитель\",\"period\":\"2020–2023\",\"duties\":\"\",\"achievements\":\"\"}]"));
        await _hr.SayAsync(other, "В «Трансавто» водителем с 2020 по 2023");
        fixture.Gateway.Script.Enqueue(_ => Reply("Спасибо!", Facts(("duties", "доставка по Ташкенту"), ("achievements", "без аварий 3 года"), ("education", "колледж"))));
        await _hr.SayAsync(other, "Доставка по Ташкенту, без аварий 3 года, колледж");
        var view = await sp.GetRequiredService<QualificationService>().ViewAsync(_hr.Hr, (await HrHarness.CandidateAsync(db, other)).Id, default);
        var resume = view.Resume!;
        Assert.Equal(("Трансавто", "водитель", "2020–2023"), (resume.Jobs.Single().Company, resume.Jobs.Single().Position, resume.Jobs.Single().Period));
        Assert.Equal(("доставка по Ташкенту", "без аварий 3 года", "категория C, Excel", "колледж"), (resume.Duties, resume.Achievements, resume.Skills, resume.Education));
        Assert.Null(resume.Age); // не говорил — не придумано
        Assert.Null(resume.SalaryExpectation);
        Assert.Contains(view.Person, l => l is { Key: "resume", Value: "резюме нет" });
    }

    // ---------- 8. Зарплата ----------

    [PostgresFact]
    public async Task Salary_above_the_vacancy_maximum_or_unlisted_bonuses_never_reach_the_candidate()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (_, number) = await VacancyAsync(sp, "Торговый агент", "Ташкент", 4_000_000, 5_000_000);
        var chat = await ApplyAsync(number);

        // Модель пообещала 7 млн, переписала на 6 млн — снова выше максимума: кандидату — условия вакансии шаблоном (ожидания выше — «готовы ли»).
        fixture.Gateway.Script.Enqueue(_ => Reply("У нас платят до 7 000 000 сум, договоримся!"));
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains("выше максимума вакансии 5 000 000", m[^1].Content);
            return Reply("Можем предложить 6 млн.");
        });
        await _hr.SayAsync(chat, "Сколько платят? Я хочу 7 млн");
        Assert.Equal("Понимаю Ваши ожидания. Сейчас по этой вакансии предусмотрена зарплата от 4 000 000 до 5 000 000 сум. Итоговая сумма зависит от опыта " +
                     "и результатов собеседования. Рассматриваете такие условия?", await LastAsync(db, chat));
        Assert.Equal(["hr.recruiter.reply", "hr.recruiter.salary"], fixture.Gateway.Calls.TakeLast(2).Select(c => c.Options.Context.Purpose));
        Assert.DoesNotContain(await HrHarness.SentAsync(db, chat), t => t.Contains("7 000 000") || t.Contains("6 млн"));

        // Бонусов в условиях нет — «плюс премии» не уходит; переписанный ответ (без обещаний) — уходит.
        fixture.Gateway.Script.Enqueue(_ => Reply("Зарплата до 5 000 000 сум плюс ежемесячные премии."));
        fixture.Gateway.Script.Enqueue(_ => Reply("Зарплата до 5 000 000 сум. Премии в условиях вакансии не указаны."));
        await _hr.SayAsync(chat, "А премии есть?");
        Assert.Equal("Зарплата до 5 000 000 сум. Премии в условиях вакансии не указаны.", await LastAsync(db, chat));

        // Вакансия без зарплаты: сумму назвать нельзя — передача HR (вопрос о зарплате).
        var (_, noSalary) = await VacancyAsync(sp, "Оператор", "Ташкент", null, null);
        var operatorChat = await ApplyAsync(noSalary);
        fixture.Gateway.Script.Enqueue(_ => Reply("Около 4 млн сум."));
        await _hr.SayAsync(operatorChat, "Какая зарплата?");
        Assert.Equal(RecruiterTexts.Handoff(CandidateLang.Ru), await LastAsync(db, operatorChat));
        Assert.Contains(await db.RecruitmentExceptions.AsNoTracking().ToListAsync(), e => e.Kind == "salary");
    }

    [Theory]
    [InlineData("До 5 000 000 сум", null)]
    [InlineData("от 4 000 000 до 5 000 000 сум", null)]
    [InlineData("Зарплата 6 млн", "above_max")]
    [InlineData("6–7 миллионов", "above_max")]
    [InlineData("5,5 млн сум", "above_max")]
    [InlineData("5.000.001 сум", "above_max")]
    [InlineData("Можем 500 долларов", "foreign")]
    [InlineData("плюс бонусы за план", "bonus")]
    [InlineData("Бонусы в вакансии не предусмотрены.", null)]
    [InlineData("Какие KPI Вы использовали?", null)]
    [InlineData("Позвоните: +998901234567", null)]
    [InlineData("Опыт от 2 лет, 120 точек, собеседование 14:30", null)]
    [InlineData("Гарантированный доход 5 млн", "bonus")]
    [InlineData("Вы сразу будете получать 5 000 000 сум", "promise_max")]
    [InlineData("С первого месяца получите 5 млн", "promise_max")]
    [InlineData("Сразу будет максимальная зарплата", "promise_max")]
    [InlineData("Зарплата от 4 000 000 до 5 000 000 сум, итоговая сумма — по опыту и итогам собеседования", null)]
    [InlineData("Через три месяца повысим зарплату", "raise")]
    [InlineData("Зарплату можно будет пересмотреть после испытательного срока", "raise")]
    [InlineData("Вы будете увеличивать продажи в регионе", null)]
    [InlineData("Darhol 5 000 000 so'm olasiz", "promise_max")]
    public void Salary_guard_reads_amounts_ranges_currencies_and_promises(string message, string? violation)
    {
        var ceiling = new SalaryCeiling(4_000_000, 5_000_000, "Торговый агент\nРабота с точками", true);
        Assert.Equal(violation, SalaryGuard.Check([message], ceiling)?.Kind);
    }

    [Fact]
    public void Salary_guard_without_a_salary_or_permission_blocks_any_amount_and_formats_the_answer()
    {
        Assert.Equal("no_salary", SalaryGuard.Check(["Около 4 млн"], new SalaryCeiling(null, null, "Оператор", true))?.Kind);
        Assert.Equal("not_allowed", SalaryGuard.Check(["До 5 000 000 сум"], new SalaryCeiling(4_000_000, 5_000_000, "Агент", false))?.Kind);
        Assert.Equal("above_max", SalaryGuard.Check(["до 6 млн"], new SalaryCeiling(4_000_000, null, "Агент", true))?.Kind); // «от 4 млн» — выше нельзя
        Assert.Null(SalaryGuard.Check(["Премия 10% от продаж"], new SalaryCeiling(4_000_000, 5_000_000, "Условия: премия 10% от продаж", true)));

        // Кандидат хочет больше максимума: «договоримся» — согласие, нельзя; вопрос «рассматриваете?» — можно. Пересмотр есть в условиях — можно.
        var fork = new SalaryCeiling(4_000_000, 5_000_000, "Агент", true);
        Assert.Equal("agree_above", SalaryGuard.Check(["Думаю, договоримся."], fork, "Хочу 8 млн")?.Kind);
        Assert.Null(SalaryGuard.Check(["Думаю, договоримся о времени собеседования."], fork, "Когда можно прийти?"));
        Assert.Null(SalaryGuard.Check(["Рассматриваете такие условия?"], fork, "Хочу 8 млн"));
        Assert.Null(SalaryGuard.Check(["Через 3 месяца — пересмотр зарплаты по результатам."], new SalaryCeiling(4_000_000, 5_000_000,
            "Условия: пересмотр зарплаты через 3 месяца", true)));
        Assert.Equal("Понимаю Ваши ожидания. Сейчас по этой вакансии предусмотрена зарплата от 4 000 000 до 5 000 000 сум. Итоговая сумма зависит от опыта " +
                     "и результатов собеседования. Рассматриваете такие условия?", SalaryGuard.SafeAnswer(CandidateLang.Ru, fork, true));
        Assert.Equal([4_000_000m, 5_000_000m], SalaryGuard.Amounts("4 000 000 – 5 000 000 сум"));
        Assert.Equal([6_000_000m, 7_000_000m], SalaryGuard.Amounts("6-7 млн"));
        Assert.Equal("5 000 000", SalaryGuard.Format(5_000_000));
        Assert.Equal("4 000 000 so'mdan 5 000 000 so'mgacha", SalaryGuard.Range(CandidateLang.UzLatn, 4_000_000, 5_000_000));
    }

    // ---------- 9–10. Аватар, emoji и форматирование ----------

    [PostgresFact]
    public async Task Telegram_profile_photo_becomes_the_avatar_in_hr_and_kanban_and_follows_changes()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Водитель", "Ташкент", 6_000_000, 8_000_000);
        var chat = _hr.NewChat();
        var jpeg = Encoding.ASCII.GetBytes("jpeg-1");
        fixture.Telegram.ProfilePhotos[chat.Peer.PeerId] = new TelegramProfilePhoto(111, jpeg);
        fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте!"));
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        await _hr.DrainAsync();

        var candidate = await HrHarness.CandidateAsync(db, chat);
        Assert.Equal(111, candidate.AvatarPhotoId);
        var media = sp.GetRequiredService<CandidateMediaService>();
        Assert.Equal(jpeg, (await media.AvatarAsync(_hr.Hr, candidate.Id, default)).Content);
        Assert.NotNull((await sp.GetRequiredService<HrDialogService>().ListAsync(_hr.Hr, null, default)).Single().AvatarAt);
        var board = await sp.GetRequiredService<KanbanService>().BoardAsync(_hr.Hr, new KanbanQuery(), default);
        Assert.NotNull(board.Columns.SelectMany(c => c.Cards).Single(c => c.CandidateId == candidate.Id).AvatarAt);
        Assert.NotNull((await sp.GetRequiredService<RecruitmentService>().CandidateAsync(_hr.Hr, candidate.Id, default)).AvatarAt);

        // Через сутки — проверка снова: то же фото не скачивается; сменили — новое; убрали — инициалы.
        fixture.Clock.Now = Monday.AddDays(2);
        fixture.Gateway.Script.Enqueue(_ => Reply("Хорошо"));
        await _hr.SayAsync(chat, "Добрый день");
        await _hr.DrainAsync();
        Assert.Equal(1, fixture.Telegram.PhotoDownloads);

        fixture.Telegram.ProfilePhotos[chat.Peer.PeerId] = new TelegramProfilePhoto(222, Encoding.ASCII.GetBytes("jpeg-2"));
        fixture.Clock.Now = Monday.AddDays(4);
        fixture.Gateway.Script.Enqueue(_ => Reply("Хорошо"));
        await _hr.SayAsync(chat, "Ещё вопрос");
        await _hr.DrainAsync();
        Assert.Equal("jpeg-2", Encoding.ASCII.GetString((await media.AvatarAsync(_hr.Hr, candidate.Id, default)).Content));

        fixture.Telegram.ProfilePhotos.Remove(chat.Peer.PeerId);
        fixture.Clock.Now = Monday.AddDays(6);
        fixture.Gateway.Script.Enqueue(_ => Reply("Хорошо"));
        await _hr.SayAsync(chat, "И ещё");
        await _hr.DrainAsync();
        Assert.Null((await HrHarness.CandidateAsync(db, chat)).AvatarKey);
        Assert.Null((await sp.GetRequiredService<HrDialogService>().ListAsync(_hr.Hr, null, default)).Single().AvatarAt);
        Assert.NotEqual(Guid.Empty, vacancy);
    }

    [PostgresFact]
    public async Task Emoji_custom_emoji_fallbacks_line_breaks_and_formatting_survive_both_ways()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (_, number) = await VacancyAsync(sp, "Водитель", "Ташкент", 6_000_000, 8_000_000);
        var chat = await ApplyAsync(number);

        // Входящее: обычные emoji, составной emoji семьи, тон кожи, emoji-заменитель custom emoji (🔥), перенос строки, жирный и ссылка.
        var text = "Привет 👋🏽\nСемья: 👨‍👩‍👧 жирно 🔥 сайт";
        var bold = text.IndexOf("жирно", StringComparison.Ordinal);
        var link = text.IndexOf("сайт", StringComparison.Ordinal);
        fixture.Gateway.Script.Enqueue(_ => Reply("Спасибо 🙂"));
        await _hr.IncomingAsync(chat, text, styles: [new TelegramTextStyle("bold", bold, 5), new TelegramTextStyle("url", link, 4, "https://example.com"),
            new TelegramTextStyle("custom_emoji", text.IndexOf("🔥", StringComparison.Ordinal), 2)]);
        await _hr.SendQueuedAsync(); // ответ AI с emoji ушёл до того, как пишет HR
        var saved = await db.TelegramConversationMessages.AsNoTracking().Where(m => m.Direction == TelegramMessageDirection.In).OrderBy(m => m.Id).Select(m => m.Text).ToListAsync();
        Assert.Equal("Привет 👋🏽\nСемья: 👨‍👩‍👧 **жирно** 🔥 [сайт](https://example.com)", saved[^1]);

        // Исходящее HR с разметкой — форматированным сообщением (HTML Telegram, спецсимволы экранированы), emoji как есть; без разметки — текстом.
        var dialogs = sp.GetRequiredService<HrDialogService>();
        var conversation = (await dialogs.ListAsync(_hr.Hr, null, default)).Single().Id;
        var telegram = sp.GetRequiredService<RecruitmentTelegramService>();
        await telegram.SendAsync(_hr.Hr, conversation, new SendInput("**Важно**: приходите 🙂\n<3 & ok", Guid.NewGuid()), default);
        await telegram.SendAsync(_hr.Hr, conversation, new SendInput("Ок 🙂 <3 & 2*2=4", Guid.NewGuid()), default);
        await _hr.SendQueuedAsync();
        var sent = fixture.Telegram.Sent.Where(s => s.Peer.PeerId == chat.Peer.PeerId).Select(s => s.Message).ToList();
        Assert.Contains(sent, m => m is { Html: true, Text: "<b>Важно</b>: приходите 🙂\n&lt;3 &amp; ok" });
        Assert.Contains(sent, m => m is { Html: false, Text: "Ок 🙂 <3 & 2*2=4" });
        Assert.Contains(sent, m => m.Text == "Спасибо 🙂");
    }

    [Fact]
    public void Text_is_cut_without_breaking_emoji_and_markup_round_trips()
    {
        Assert.Equal("ab👨‍👩‍👧", SafeText.Cut("ab👨‍👩‍👧cd", 10));
        Assert.Equal("ab", SafeText.Cut("ab👨‍👩‍👧cd", 5)); // семья — 8 символов UTF-16: целиком или никак
        Assert.Equal("ab…", SafeText.Cut("ab😀cd", 3, ellipsis: true));
        Assert.Equal("a�b", SafeText.Clean("a\uD83Db"));
        Assert.Null(TelegramMarkup.ToHtml("Просто текст 🙂 <3"));
        Assert.Equal("<i>курсив</i> и <code>x&lt;y</code> и <s>нет</s>", TelegramMarkup.ToHtml("__курсив__ и `x<y` и ~~нет~~"));
        Assert.Equal("<a href=\"https://t.me/x\">ссылка</a>", TelegramMarkup.ToHtml("[ссылка](https://t.me/x)"));
        Assert.Equal("a **b** c", TelegramMarkup.FromStyles("a b c", [new TelegramTextStyle("bold", 2, 1)]));
        Assert.Equal("x", TelegramMarkup.FromStyles("x", [new TelegramTextStyle("bold", 5, 3)])); // за пределами текста — без разметки
    }

    // ---------- 11. Голосовые ----------

    [PostgresFact]
    public async Task Voice_message_is_transcribed_and_answered_as_a_normal_reply_failures_ask_for_text()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (_, number) = await VacancyAsync(sp, "Торговый агент", "Ташкент", 5_000_000, 7_000_000);
        var chat = await ApplyAsync(number, "Здравствуйте! Есть ли у Вас опыт торговым агентом?");
        var calls = fixture.Gateway.Calls.Count;

        // Голосовое: ответ не сразу (сначала расшифровка), запись — в хранилище, расшифровка — в переписке, ответ AI — по ней, без «начала заново».
        await _hr.IncomingAsync(chat, string.Empty, new TelegramIncomingFile("voice_2.ogg", "audio/ogg", 9000, true, 12),
            bytes: Encoding.UTF8.GetBytes("Да, работал торговым агентом три года"));
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        var voice = await db.CandidateVoiceMessages.AsNoTracking().SingleAsync();
        Assert.Equal((VoiceMessageStatus.Pending, 12, true), (voice.Status, voice.DurationSeconds, voice.AutoReply));
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("[голосовое сообщение, расшифровка] Да, работал торговым агентом три года", StringComparison.Ordinal));
            Assert.DoesNotContain(m, x => x.Content.Contains("[файл: voice_", StringComparison.Ordinal));
            Assert.DoesNotContain(m, x => x.Content.Contains("впервые за сегодня", StringComparison.Ordinal));
            return Reply("Отлично! С какими продуктами Вы работали?", Facts(("specialty_experience", "3 года торговым агентом")));
        });
        await _hr.DrainAsync();
        Assert.Equal("Отлично! С какими продуктами Вы работали?", await LastAsync(db, chat));
        voice = await db.CandidateVoiceMessages.AsNoTracking().SingleAsync();
        Assert.Equal((VoiceMessageStatus.Done, "Да, работал торговым агентом три года"), (voice.Status, voice.Transcript));
        Assert.NotNull(voice.ObjectKey);
        Assert.Equal("Да, работал торговым агентом три года",
            (await db.TelegramConversationMessages.AsNoTracking().SingleAsync(m => m.Id == voice.ConversationMessageId)).Text);
        Assert.Contains(await db.CandidateFacts.AsNoTracking().ToListAsync(), f => f.Key == "specialty_experience");
        var item = (await sp.GetRequiredService<HrDialogService>().GetAsync(_hr.Hr, voice.ConversationId, default)).Items.Single(i => i.Voice is not null);
        Assert.Equal(("Done", true, (HrDialogAttachment?)null), (item.Voice!.Status, item.Voice.HasAudio, item.Attachment));
        Assert.Equal(Encoding.UTF8.GetBytes("Да, работал торговым агентом три года"),
            (await sp.GetRequiredService<CandidateMediaService>().VoiceAsync(_hr.Hr, voice.Id, default)).Content);

        // Распознавание недоступно (нет ключа) — кандидата просят написать текстом, HR видит причину; модель не вызывается.
        fixture.Speech.Unavailable = "Голос не настроен: нужен ключ OpenAI в «Настройки → AI → Провайдеры».";
        calls = fixture.Gateway.Calls.Count;
        await _hr.IncomingAsync(chat, string.Empty, new TelegramIncomingFile("voice_3.ogg", "audio/ogg", 5000, true, 7), bytes: [1, 2, 3]);
        await _hr.DrainAsync();
        Assert.Equal(RecruiterTexts.VoiceFailed(CandidateLang.Ru), await LastAsync(db, chat));
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Contains(await db.RecruitmentExceptions.AsNoTracking().ToListAsync(), e => e.Kind == "technical" && e.Message.Contains("ключ OpenAI"));

        // Тишина — «не слышно», запись недоступна для скачивания — тоже просьба написать текстом.
        fixture.Speech.Unavailable = null;
        fixture.Speech.Transcript = _ => "  ";
        await _hr.IncomingAsync(chat, string.Empty, new TelegramIncomingFile("voice_4.ogg", "audio/ogg", 100, true, 2), bytes: [0]);
        await _hr.DrainAsync();
        Assert.Equal(RecruiterTexts.VoiceEmpty(CandidateLang.Ru), await LastAsync(db, chat));
        await _hr.IncomingAsync(chat, string.Empty, new TelegramIncomingFile("voice_5.ogg", "audio/ogg", 100, true, 2)); // байтов нет — ссылка потеряна
        await _hr.DrainAsync();
        Assert.Equal(VoiceMessageStatus.Failed, (await db.CandidateVoiceMessages.AsNoTracking().OrderBy(v => v.CreatedAt).LastAsync()).Status);
    }

    // ---------- 12–14. Время собеседования ----------

    /// <summary>Кандидат прошёл квалификацию и его спросили, когда удобно (как после приглашения AI).</summary>
    private async Task<(HrHarness.Chat Chat, CandidateApplication Application)> AskedAsync(OneBaseDbContext db, IServiceProvider sp, Guid vacancy, int number)
    {
        var chat = await ApplyAsync(number);
        fixture.Gateway.Script.Enqueue(_ => "{\"action\":\"propose_interview\",\"messages\":[\"Вы нам подходите!\"]," + HrHarness.QualifiedFacts + "}");
        await _hr.SayAsync(chat, "Всё рассказал");
        Assert.EndsWith(RecruiterTexts.AskTime(CandidateLang.Ru), await LastAsync(db, chat));
        return (chat, await ApplicationAsync(db, chat, vacancy));
    }

    [PostgresFact]
    public async Task Requested_time_is_checked_against_the_calendar_the_nearest_free_slot_never_overlaps_and_simultaneous_yes_books_once()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var interviews = sp.GetRequiredService<InterviewService>();
        var (shortVacancy, shortNumber) = await VacancyAsync(sp, "Водитель-экспедитор", "Ташкент", 6_000_000, 8_000_000);
        await InterviewSettingsAsync(sp, shortVacancy, 30);

        // Тест 12. Вторник 14:00–14:30 — собеседование другого кандидата. Кандидат просит «завтра в 14:00» — занято: ближайшее после — 14:30.
        var (first, firstApp) = await AskedAsync(db, sp, shortVacancy, shortNumber);
        await interviews.BookAsync(firstApp.Id, Local(17, 14), null, null, null, default);
        var (second, secondApp) = await AskedAsync(db, sp, shortVacancy, shortNumber);
        var calls = fixture.Gateway.Calls.Count;
        await _hr.SayAsync(second, "Завтра в 14:00");
        Assert.Equal("К сожалению, на 14:00 уже запланировано собеседование. Могу предложить Вам вт 17.11 в 14:30 или в 15:00. Какое время Вам удобнее?",
            await LastAsync(db, second));
        Assert.Equal(calls, fixture.Gateway.Calls.Count); // время разобрано без модели

        // Тест 14. Третьему кандидату тоже предложили 14:30; оба отвечают «да» одновременно — записан один, второму — ближайшее свободное.
        var (third, thirdApp) = await AskedAsync(db, sp, shortVacancy, shortNumber);
        await _hr.SayAsync(third, "Завтра в 14:00");
        Assert.EndsWith("Могу предложить Вам вт 17.11 в 14:30 или в 15:00. Какое время Вам удобнее?", await LastAsync(db, third)); // «да» — первое
        await Task.WhenAll(_hr.SayAsync(second, "Да"), _hr.SayAsync(third, "Да"));
        var booked = await db.Interviews.AsNoTracking().Where(i => i.Status == InterviewStatus.Confirmed && i.StartsAt == Local(17, 14, 30)).ToListAsync();
        var winner = Assert.Single(booked).ApplicationId;
        var loser = winner == secondApp.Id ? third : second;
        Assert.Contains(winner, new[] { secondApp.Id, thirdApp.Id });
        Assert.Equal("К сожалению, на 14:30 уже запланировано собеседование. Могу предложить Вам вт 17.11 в 15:00 или в 15:30. Какое время Вам удобнее?",
            await LastAsync(db, loser));
        Assert.Equal(2, await db.CalendarEvents.CountAsync()); // 14:00 и 14:30 — по одному событию

        // Тест 13. Вакансия на час, тот же интервьюер: заняты 14:00–14:30 и 14:30–15:00 (кандидаты выше) и 15:30–16:00. Просят 14:00 —
        // не 15:00 (пересекается с 15:30), а 16:00: длительность целиком помещается до следующего собеседования.
        var (longVacancy, longNumber) = await VacancyAsync(sp, "Водитель-экспедитор", "Ташкент", 6_000_000, 8_000_000);
        await InterviewSettingsAsync(sp, longVacancy, 60);
        var (fourth, fourthApp) = await AskedAsync(db, sp, shortVacancy, shortNumber);
        await interviews.BookAsync(fourthApp.Id, Local(17, 15, 30), null, null, null, default);
        var (fifth, _) = await AskedAsync(db, sp, longVacancy, longNumber);
        await _hr.SayAsync(fifth, "Завтра в 14:00");
        Assert.Equal("К сожалению, на 14:00 уже запланировано собеседование. Могу предложить Вам вт 17.11 в 16:00 или в 16:30. Какое время Вам удобнее?",
            await LastAsync(db, fifth));
        var suggestion = await interviews.NearestAsync(longVacancy, new SlotWish(new DateOnly(2026, 11, 17), null, new TimeOnly(14, 0)), null, default);
        Assert.Equal(("busy_interview", Local(17, 16)), (suggestion.Reason, suggestion.Nearest!.StartsAt));

        // Вне часов собеседований и в выходной — понятная причина и ближайшее рабочее время.
        await _hr.SayAsync(fifth, "Завтра в 20:00");
        Assert.StartsWith("Собеседования проходят с 09:00 до 18:00. Могу предложить Вам ср 18.11 в 09:00 или в 09:30.", await LastAsync(db, fifth));
        var weekend = await interviews.NearestAsync(longVacancy, new SlotWish(new DateOnly(2026, 11, 21), null, new TimeOnly(11, 0)), null, default);
        Assert.Equal(("day_off", Local(23, 9)), (weekend.Reason, weekend.Nearest!.StartsAt));
        Assert.NotEqual(first.Peer.PeerId, fourth.Peer.PeerId);
    }

    [Theory]
    [InlineData("Завтра в 14:00", 17, 14, 0)]
    [InlineData("завтра в 14", 17, 14, 0)]
    [InlineData("Можно послезавтра в 10.30?", 18, 10, 30)]
    [InlineData("в четверг в 3", 19, 15, 0)]
    [InlineData("12.12 в 15:00", -1, 15, 0)]
    [InlineData("ertaga soat 11:00", 17, 11, 0)]
    [InlineData("Давайте в 15:30", 0, 15, 30)]
    public void Time_wishes_are_read_without_the_model(string text, int day, int hour, int minute)
    {
        var today = new DateOnly(2026, 11, 16);
        var wish = SlotWishParser.Parse(text, today)!;
        Assert.Equal(new TimeOnly(hour, minute), wish.Time);
        Assert.Equal(day switch { 0 => null, -1 => new DateOnly(2026, 12, 12), _ => new DateOnly(2026, 11, day) }, wish.Date);
    }

    [Theory]
    [InlineData("Работал 3 года в 2 компаниях")]
    [InlineData("Мне 25 лет")]
    [InlineData("Есть опыт в 120 точках")]
    public void Numbers_that_are_not_times_are_not_read_as_times(string text) => Assert.Null(SlotWishParser.Parse(text, new DateOnly(2026, 11, 16))?.Time);

    [Fact]
    public void Session_kind_follows_tashkent_calendar_days()
    {
        var monday = new DateTimeOffset(2026, 11, 16, 18, 0, 0, TimeSpan.Zero); // 23:00 Ташкента
        Assert.Equal((DialogSessionRules.First, 0), DialogSessionRules.Kind(null, monday));
        Assert.Equal((DialogSessionRules.Continue, 0), DialogSessionRules.Kind(monday.AddMinutes(-30), monday));
        Assert.Equal((DialogSessionRules.NewDay, 1), DialogSessionRules.Kind(monday, monday.AddHours(2))); // 01:00 вторника по Ташкенту
        Assert.Equal((DialogSessionRules.NewDay, 2), DialogSessionRules.Kind(monday, monday.AddDays(2)));
        Assert.Equal((DialogSessionRules.Returning, 3), DialogSessionRules.Kind(monday, monday.AddDays(3)));
        Assert.True(DialogSessionRules.Greets("Здравствуйте! Рад снова"));
        Assert.True(DialogSessionRules.Greets("Assalomu alaykum"));
        Assert.False(DialogSessionRules.Greets("Сколько лет опыта?"));
    }

    // ---------- 15. Повторное обращение ----------

    [PostgresFact]
    public async Task Same_telegram_user_writing_again_keeps_one_candidate_card()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Водитель", "Ташкент", 6_000_000, 8_000_000);
        var chat = await ApplyAsync(number);
        var candidate = await HrHarness.CandidateAsync(db, chat);

        // Через месяц, после отказа по вакансии — тот же человек пишет снова: та же карточка и тот же диалог, история и источник сохранены.
        var application = await ApplicationAsync(db, chat, vacancy);
        await sp.GetRequiredService<RecruitmentService>().ChangeStageAsync(_hr.Hr, application.Id, new StageInput(ApplicationStage.Rejected, null, "Нет прав"), default);
        fixture.Clock.Now = Monday.AddDays(30);
        fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Чем могу помочь?"));
        await _hr.SayAsync(chat, "Здравствуйте, есть новые вакансии?");
        Assert.Equal(1, await db.Candidates.CountAsync());
        Assert.Equal(1, await db.TelegramConversations.CountAsync(c => c.PeerId == chat.Peer.PeerId));
        Assert.Equal(candidate.Id, (await HrHarness.CandidateAsync(db, chat)).Id);
        Assert.Contains((await db.Candidates.AsNoTracking().Include(c => c.Sources).SingleAsync()).Sources, s => s.Source == "telegram");
        Assert.Equal(2, await db.TelegramConversationMessages.CountAsync(m => m.PeerId == chat.Peer.PeerId && m.Direction == TelegramMessageDirection.In));
    }
}
