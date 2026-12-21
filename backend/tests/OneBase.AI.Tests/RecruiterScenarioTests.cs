using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.AI.Recruitment;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Qualification;
using OneBase.Application.Recruitment.Telegram;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.AI;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// AI-рекрутер — сценарии задания «Behavior fix &amp; conversation intelligence» (1–12): вилка зарплаты, серия сообщений, язык последнего
/// полноценного сообщения, умеренный отбор, регион из данных вакансии, другое место — открытые вакансии, приглашение без адреса, запись по
/// календарю и потом детали, «Хорошо» — тишина, отказ и запрет связи, нет данных — не выдумывать, повтор Update. Модель и Telegram — подставные:
/// проверяется логика OneBase (что уходит кандидату, что записано, что получила модель), а не качество модели.
/// </summary>
public class RecruiterScenarioDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private readonly HrHarness _hr = new(fixture, 9_980_000);

    /// <summary>Понедельник 16.11.2026, 10:00 Ташкента.</summary>
    private static readonly DateTimeOffset Monday = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Local(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(5)).ToUniversalTime();

    private static string Reply(string text, string? extra = null) =>
        $"{{\"action\":\"reply\",\"messages\":[{JsonSerializer.Serialize(text)}]{(extra is null ? string.Empty : "," + extra)}}}";

    private static string Facts(params (string Key, string Value)[] facts) =>
        "\"facts\":{" + string.Join(",", facts.Select(f => $"{JsonSerializer.Serialize(f.Key)}:{JsonSerializer.Serialize(f.Value)}")) + "}";

    private RecruiterTurnOptions Turns => fixture.Services.GetRequiredService<RecruiterTurnOptions>();

    private async Task<(IServiceScope Scope, OneBaseDbContext Db)> StartAsync()
    {
        var (scope, db) = await _hr.StartAsync();
        fixture.Clock.Now = Monday;
        return (scope, db);
    }

    private async Task<(Guid Id, int Number)> VacancyAsync(IServiceProvider sp, string title, string? city, decimal? from, decimal? to)
    {
        var service = sp.GetRequiredService<RecruitmentService>();
        var v = await service.CreateVacancyAsync(_hr.Hr, new VacancyInput(title, _hr.Sales, $"{title}: работа с клиентами", null, null, from, to, city, "full", 1, null),
            default);
        await service.SetVacancyStatusAsync(_hr.Hr, v.Id, VacancyStatus.Open, default);
        return (v.Id, (await sp.GetRequiredService<OneBaseDbContext>().Vacancies.AsNoTracking().SingleAsync(x => x.Id == v.Id)).Number);
    }

    /// <summary>Собеседования вакансии в офисе: интервьюер — админ («Администратор»), 30 минут, пн–пт 9–18, срок записи 1 ч.</summary>
    private async Task InterviewSettingsAsync(IServiceProvider sp, Guid vacancy) =>
        await sp.GetRequiredService<InterviewService>().SaveSettingsAsync(_hr.Hr, vacancy, new InterviewSettingsInput(fixture.AdminId, [], 30, "1,2,3,4,5",
            "09:00", "18:00", null, 1, 14, "office", "Ташкент, ул. Навои, 1", null, null, null, null), default);

    private async Task<HrHarness.Chat> ApplyAsync(int number, Func<IReadOnlyList<OneBase.AI.Llm.LlmMessage>, string>? first = null)
    {
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(m => first?.Invoke(m) ?? Reply("Здравствуйте! Расскажите, пожалуйста, о своём опыте."));
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        return chat;
    }

    private static async Task<string> LastAsync(OneBaseDbContext db, HrHarness.Chat chat) => (await HrHarness.SentAsync(db, chat))[^1];

    private static Task<List<DialogAgentReply>> JournalAsync(OneBaseDbContext db, HrHarness.Chat chat) =>
        db.DialogAgentReplies.AsNoTracking().Where(r => r.PeerId == chat.Peer.PeerId).OrderBy(r => r.CreatedAt).ToListAsync();

    // ---------- 1. Зарплата: максимум 6 млн, кандидат хочет 8 ----------

    [PostgresFact]
    public async Task S01_salary_above_the_fork_is_not_agreed_and_the_maximum_is_not_promised()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var (_, number) = await VacancyAsync(scope.ServiceProvider, "Оператор колл-центра", "Ташкент", 4_000_000, 6_000_000);
        var chat = await ApplyAsync(number);

        // Модель соглашается («договоримся»), переписанный ответ обещает максимум «сразу» — оба не уходят: условия вакансии шаблоном.
        fixture.Gateway.Script.Enqueue(_ => Reply("Думаю, договоримся!"));
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains("Согласие («договоримся»)", m[^1].Content);
            return Reply("Сразу будете получать 6 000 000 сум.");
        });
        await _hr.SayAsync(chat, "Сколько платят? Я рассчитываю на 8 млн");

        Assert.Equal("Понимаю Ваши ожидания. Сейчас по этой вакансии предусмотрена зарплата от 4 000 000 до 6 000 000 сум. Итоговая сумма зависит от опыта " +
                     "и результатов собеседования. Рассматриваете такие условия?", await LastAsync(db, chat));
        Assert.DoesNotContain(await HrHarness.SentAsync(db, chat), t => t.Contains("договоримся") || t.Contains("Сразу") || t.Contains("8 млн"));
        Assert.Contains("зарплата от 4 000 000 до 6 000 000 сум (оклад не указан)", (await JournalAsync(db, chat))[^1].Basis);
    }

    // ---------- 2. Три сообщения подряд — один ответ ----------

    [PostgresFact]
    public async Task S02_three_messages_in_a_row_get_one_reply()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        Turns.BatchSeconds = 4;
        try
        {
            var chat = _hr.NewChat();
            var calls = fixture.Gateway.Calls.Count;
            await _hr.SayAsync(chat, "Здравствуйте");
            fixture.Clock.Now = Monday.AddSeconds(2);
            await _hr.SayAsync(chat, "Хочу работать у вас");
            fixture.Clock.Now = Monday.AddSeconds(4);
            await _hr.SayAsync(chat, "Какие есть вакансии?");
            Assert.Equal(calls, fixture.Gateway.Calls.Count); // серия ещё идёт — модель не звали

            fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Расскажите, пожалуйста, кем Вы работали раньше?"));
            fixture.Clock.Now = Monday.AddSeconds(6);
            await HrHarness.TurnsAsync(fixture);

            Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
            Assert.Single(await HrHarness.SentAsync(db, chat));
            var row = Assert.Single(await JournalAsync(db, chat));
            Assert.Contains("сообщений в серии: 3", row.Basis);
            Assert.Equal(RecruiterPhases.AwaitingClarification, row.Phase);
        }
        finally
        {
            Turns.BatchSeconds = 0;
        }
    }

    // ---------- 3. Узбекский, потом русский — ответ по-русски ----------

    [PostgresFact]
    public async Task S03_reply_follows_the_language_of_the_last_full_message()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains(RecruiterAgent.LanguageRule(CandidateLang.UzLatn), StringComparison.Ordinal));
            return Reply("Assalomu alaykum! Qanday ish sizni qiziqtiradi?");
        });
        await _hr.SayAsync(chat, "Assalomu alaykum, ish haqida ma'lumot bersangiz");

        // Одно слово по-русски язык не меняет; полноценное сообщение по-русски — меняет сразу.
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains(RecruiterAgent.LanguageRule(CandidateLang.Ru), StringComparison.Ordinal));
            return Reply("Расскажите, пожалуйста, кем Вы работали раньше?");
        });
        await _hr.SayAsync(chat, "Скажите, пожалуйста, какие у вас есть вакансии");
        var candidate = await HrHarness.CandidateAsync(db, chat);
        Assert.Equal(CandidateLang.Ru, CandidateLanguages.Of(candidate.Language, candidate.PreferredScript));
        Assert.Equal("Расскажите, пожалуйста, кем Вы работали раньше?", await LastAsync(db, chat));
        Assert.Contains("язык ru", (await JournalAsync(db, chat))[^1].Basis);
    }

    // ---------- 4. Один ответ — не приглашение и не допрос ----------

    [PostgresFact]
    public async Task S04_one_short_answer_does_not_invite_and_the_screening_stays_moderate()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Торговый агент", "Ташкент", 5_000_000, 7_000_000);
        await InterviewSettingsAsync(sp, vacancy);
        var chat = await ApplyAsync(number);

        // «Да, опыт есть» — модель зовёт на собеседование: правило не пускает, ответ переписан со следующим вопросом.
        fixture.Gateway.Script.Enqueue(_ => $"{{\"action\":\"propose_interview\",\"messages\":[\"Отлично, приглашаем!\"],{Facts(("full_name", "Азиз Каримов"),
            ("specialty_experience", "да, есть"))}}}");
        fixture.Gateway.Script.Enqueue(_ => Reply("Отлично! С какими продуктами Вы работали и сколько точек обслуживали?"));
        await _hr.SayAsync(chat, "Да, опыт есть");
        Assert.Equal("Отлично! С какими продуктами Вы работали и сколько точек обслуживали?", await LastAsync(db, chat));
        Assert.False(await db.Interviews.AnyAsync());

        // Осталось выяснить не больше пяти пунктов: два профильных, регион, поездки по точкам, зарплата.
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == vacancy);
        var check = await sp.GetRequiredService<QualificationService>().CheckAsync(app.Id, default);
        Assert.Equal(["agent_products", "agent_outlets", "region_ok", "field_visits", "salary_expectation"], check.Missing.Select(m => m.Key));
        Assert.DoesNotContain(check.Missing, m => m.Key is "work_history" or "duties" or "reason_for_leaving" or "start_date" or "resume" or "commute");
    }

    // ---------- 5–6. Регион — из данных вакансии; другое место — открытые вакансии ----------

    [PostgresFact]
    public async Task S05_S06_region_comes_from_the_vacancy_and_another_place_is_offered_only_from_open_vacancies()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (chirchik, number) = await VacancyAsync(sp, "Торговый агент (Чирчик)", "Ташкент", 5_000_000, 7_000_000);
        await VacancyAsync(sp, "Торговый агент — Юнусабадский район", "Ташкент", 5_000_000, 7_000_000);

        var chat = await ApplyAsync(number, m =>
        {
            Assert.Contains(m, x => x.Content.Contains("Регион работы: Чирчик — из названия вакансии.", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("не придумывай районы, точки, маршруты и свободные территории", StringComparison.Ordinal));
            return Reply("Здравствуйте! Регион работы — Чирчик. Вам там удобно работать?");
        });
        Assert.Equal("Здравствуйте! Регион работы — Чирчик. Вам там удобно работать?", await LastAsync(db, chat));
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == chirchik);
        var check = await sp.GetRequiredService<QualificationService>().CheckAsync(app.Id, default);
        Assert.Contains("Чирчик", check.Lines.Single(l => l.Key == QualificationRules.RegionOk.Key).Ask);

        // Кандидату неудобно — модель видит только реально открытые вакансии с их регионами (других районов в данных нет).
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("регион работы: Юнусабад", StringComparison.Ordinal));
            Assert.DoesNotContain(m, x => x.Content.Contains("Сергел", StringComparison.Ordinal));
            return Reply("Понимаю. Есть открытая вакансия торгового агента в Юнусабадском районе — рассмотрите её?", Facts(("region_ok", "нет, неудобно")));
        });
        await _hr.SayAsync(chat, "В Чирчике мне неудобно, я живу в Юнусабаде");
        Assert.Contains("Юнусабад", await LastAsync(db, chat));
    }

    // ---------- 7–9. Приглашение без адреса; запись по календарю, потом детали; «Хорошо» — тишина ----------

    [PostgresFact]
    public async Task S07_S08_S09_invitation_without_address_booking_then_details_and_silence_after_ok()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await VacancyAsync(sp, "Водитель-экспедитор", "Ташкент", 6_000_000, 8_000_000);
        await InterviewSettingsAsync(sp, vacancy);
        var chat = await ApplyAsync(number);

        // 7. Квалификация пройдена — приглашение: «Когда Вам было бы удобно прийти?», без адреса, карты и точки.
        fixture.Gateway.Script.Enqueue(_ => "{\"action\":\"propose_interview\",\"messages\":[],\"reason\":\"квалификация пройдена\"," + HrHarness.QualifiedFacts + "}");
        await _hr.SayAsync(chat, "Всё рассказал");
        Assert.Equal(RecruiterTexts.InviteAskTime(CandidateLang.Ru), await LastAsync(db, chat));
        Assert.Equal("Отлично! Приглашаем Вас на собеседование. Когда Вам было бы удобно прийти?", RecruiterTexts.InviteAskTime(CandidateLang.Ru));
        Assert.DoesNotContain(await HrHarness.SentAsync(db, chat), t => t.Contains("Навои"));
        Assert.False(await db.TelegramOutgoingMessages.AnyAsync(m => m.PeerId == chat.Peer.PeerId && m.LocationLatitude != null));
        Assert.Equal(RecruiterPhases.AwaitingInterviewChoice, (await JournalAsync(db, chat))[^1].Phase);

        // 8. Кандидат назвал время — сверка с календарём без модели, запись создана, и только потом дата, время, адрес и интервьюер.
        var calls = fixture.Gateway.Calls.Count;
        await _hr.SayAsync(chat, "Завтра в 10:00");
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        var interview = await db.Interviews.AsNoTracking().SingleAsync();
        Assert.Equal((InterviewStatus.Confirmed, Local(17, 10)), (interview.Status, interview.StartsAt));
        var booked = await LastAsync(db, chat);
        Assert.Contains("собеседование назначено на 17.11 10:00", booked);
        Assert.Contains("Навои", booked);
        Assert.Contains("Собеседование проведёт Администратор", booked);
        Assert.Equal(RecruiterPhases.InterviewConfirmed, (await JournalAsync(db, chat))[^1].Phase);

        // Перенос меняет ту же запись, второй не появляется.
        await _hr.SayAsync(chat, "Можно перенести на завтра в 11:00?");
        var moved = await db.Interviews.AsNoTracking().SingleAsync();
        Assert.Equal((interview.Id, Local(17, 11)), (moved.Id, moved.StartsAt));

        // 9. «Хорошо, спасибо» после подтверждения — AI молчит: ни модели, ни сообщения; в журнале — «без ответа», этап тот же.
        var sent = (await HrHarness.SentAsync(db, chat)).Count;
        await _hr.SayAsync(chat, "Хорошо, спасибо");
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Equal(sent, (await HrHarness.SentAsync(db, chat)).Count);
        var silent = (await JournalAsync(db, chat))[^1];
        Assert.Equal((DialogReplyStatus.Silent, "wait", RecruiterPhases.InterviewConfirmed), (silent.Status, silent.Action, silent.Phase));
        Assert.Contains("только подтвердил", silent.Reason);
        Assert.Contains(await db.TelegramOutgoingMessages.AsNoTracking().Where(m => m.PeerId == chat.Peer.PeerId).ToListAsync(),
            m => m.Status == TelegramOutboxStatus.Pending && m.Text.Contains("назначено на 17.11 11:00")); // подтверждение не отменено — дойдёт
    }

    [PostgresFact]
    public async Task S09_ok_after_a_question_goes_to_the_model_and_its_wait_sends_nothing()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var (_, number) = await VacancyAsync(scope.ServiceProvider, "Оператор колл-центра", "Ташкент", 4_000_000, 6_000_000);
        var chat = await ApplyAsync(number, _ => Reply("Здравствуйте! Пришлите, пожалуйста, резюме, если оно есть?"));

        // Прошлое сообщение — с вопросом: «Ок» решает модель; она ждёт (action wait) — ничего не уходит, запись в журнале с причиной.
        fixture.Gateway.Script.Enqueue(_ => "{\"action\":\"wait\",\"messages\":[],\"reason\":\"кандидат пришлёт резюме\"}");
        var sent = (await HrHarness.SentAsync(db, chat)).Count;
        await _hr.SayAsync(chat, "Ок");
        Assert.Equal(sent, (await HrHarness.SentAsync(db, chat)).Count);
        var row = (await JournalAsync(db, chat))[^1];
        Assert.Equal((DialogReplyStatus.Silent, "AI: кандидат пришлёт резюме"), (row.Status, row.Reason));
        Assert.Empty(await db.RecruitmentExceptions.AsNoTracking().ToListAsync()); // молчание — не сбой и не передача HR
    }

    // ---------- 10. «Не интересует» и «Не пишите мне» ----------

    [PostgresFact]
    public async Task S10_not_interested_closes_and_do_not_contact_stops_everything()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var (vacancy, number) = await VacancyAsync(scope.ServiceProvider, "Оператор колл-центра", "Ташкент", 4_000_000, 6_000_000);

        // Запрет связи переживает удаление кандидата (так задумано) — у этого сценария свой собеседник, которого нет в других тестах класса.
        for (var i = 0; i < 100; i++)
        {
            _hr.NewChat();
        }

        var chat = await ApplyAsync(number);

        var calls = fixture.Gateway.Calls.Count;
        await _hr.SayAsync(chat, "Не интересует");
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == vacancy);
        Assert.Equal(ApplicationStage.Withdrawn, app.Stage);
        Assert.Equal(RecruiterPhases.ConversationClosed, (await JournalAsync(db, chat))[^1].Phase);

        var sent = (await HrHarness.SentAsync(db, chat)).Count;
        await _hr.SayAsync(chat, "Больше не пишите мне");
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Equal(sent, (await HrHarness.SentAsync(db, chat)).Count);
        Assert.True((await HrHarness.CandidateAsync(db, chat)).DoNotContact);
        // Запрет ставится ещё до очереди ходов AI — запись в журнале намерений (причина закрытия), модель не участвует.
        Assert.Contains(await db.CandidateIntentEvents.AsNoTracking().ToListAsync(), e => e.CandidateId == candidate.Id && e.Intent == "DO_NOT_CONTACT");

        // Дальше — ни модели, ни ответа.
        await _hr.SayAsync(chat, "Здравствуйте");
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Equal(sent, (await HrHarness.SentAsync(db, chat)).Count);
    }

    // ---------- 11. Нет зарплаты и региона в вакансии — не выдумывать ----------

    [PostgresFact]
    public async Task S11_without_salary_or_region_in_the_vacancy_nothing_is_invented()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var (_, number) = await VacancyAsync(scope.ServiceProvider, "Оператор", null, null, null);
        var chat = await ApplyAsync(number, m =>
        {
            Assert.DoesNotContain(m, x => x.Content.Contains("Регион работы:", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("не указана (обсуждает HR)", StringComparison.Ordinal));
            return Reply("Здравствуйте! Расскажите, пожалуйста, о своём опыте.");
        });

        fixture.Gateway.Script.Enqueue(_ => Reply("Около 5 млн сум."));
        await _hr.SayAsync(chat, "Какая зарплата?");
        Assert.Equal(RecruiterTexts.Handoff(CandidateLang.Ru), await LastAsync(db, chat));
        Assert.DoesNotContain(await HrHarness.SentAsync(db, chat), t => t.Contains("5 млн"));
        Assert.Contains(await db.RecruitmentExceptions.AsNoTracking().ToListAsync(), e => e.Kind == "salary");
        var row = (await JournalAsync(db, chat))[^1];
        Assert.Equal(RecruiterPhases.HumanHandoff, row.Phase);
        Assert.Contains("зарплата в вакансии не указана", row.Basis);
    }

    // ---------- 12. Повтор того же Update — без повторной обработки ----------

    [PostgresFact]
    public async Task S12_the_same_update_delivered_twice_is_handled_once()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var chat = _hr.NewChat();
        var m = new TelegramIncoming(chat.Account, chat.Peer, "Кандидат", 1, chat.User, null, "Кандидат Тестов", "Здравствуйте, ищу работу",
            fixture.Clock.GetUtcNow(), false, false);
        fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Кем Вы работали раньше?"));
        var calls = fixture.Gateway.Calls.Count;
        for (var i = 0; i < 2; i++)
        {
            using var s = fixture.Services.CreateScope();
            var route = await s.ServiceProvider.GetRequiredService<TelegramMessageRouter>().RouteAsync(m, default);
            await s.ServiceProvider.GetServices<ITelegramDepartmentHandler>().Single(h => h.Department == "hr").HandleAsync(m, route, default);
            await HrHarness.TurnsAsync(fixture);
        }

        Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
        Assert.Single(await HrHarness.SentAsync(db, chat));
        Assert.Single(await JournalAsync(db, chat));
        Assert.Equal(1, await db.TelegramConversationMessages.CountAsync(x => x.Direction == TelegramMessageDirection.In));
    }

    // ---------- Пересланное сообщение — не язык кандидата ----------

    [PostgresFact]
    public async Task Forwarded_text_does_not_change_the_language()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Кем Вы работали раньше?"));
        await _hr.SayAsync(chat, "Здравствуйте, ищу работу водителем");

        // Кандидат пересылает пост вакансии по-узбекски — язык переписки остаётся русским.
        var forwarded = new TelegramIncoming(chat.Account, chat.Peer, "Кандидат", ++chat.Next, chat.User, null, "Кандидат Тестов",
            "Assalomu alaykum! Kompaniyamizga haydovchi kerak, ish haqi yaxshi, murojaat qiling", fixture.Clock.GetUtcNow(), false, false, Forwarded: true);
        fixture.Gateway.Script.Enqueue(msgs =>
        {
            Assert.Contains(msgs, x => x.Content.Contains(RecruiterAgent.LanguageRule(CandidateLang.Ru), StringComparison.Ordinal));
            return Reply("Это вакансия водителя? Расскажите, пожалуйста, о своём опыте.");
        });
        using (var s = fixture.Services.CreateScope())
        {
            var route = await s.ServiceProvider.GetRequiredService<TelegramMessageRouter>().RouteAsync(forwarded, default);
            await s.ServiceProvider.GetServices<ITelegramDepartmentHandler>().Single(h => h.Department == "hr").HandleAsync(forwarded, route, default);
            await HrHarness.TurnsAsync(fixture);
        }

        var candidate = await HrHarness.CandidateAsync(db, chat);
        Assert.Equal(CandidateLang.Ru, CandidateLanguages.Of(candidate.Language, candidate.PreferredScript));
    }
}
