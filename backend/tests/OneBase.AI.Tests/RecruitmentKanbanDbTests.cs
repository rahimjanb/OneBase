using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Agents;
using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Kanban;
using OneBase.Application.Recruitment.Telegram;
using OneBase.Domain.AI;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// Доска подбора (HR → Подбор → Kanban) на одноразовой базе: настоящий обработчик Telegram HR (подставной номер), очередь исходящих, AI-оценка
/// (подставная модель), собеседования, офферы и стажировки — карточки двигаются по событиям и по правилам доски.
/// </summary>
public class RecruitmentKanbanDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private readonly HrHarness _hr = new(fixture, 9800);
    private static readonly DateTimeOffset Monday = new(2026, 11, 16, 3, 0, 0, TimeSpan.Zero);

    private RecruitmentContext Hr => _hr.Hr with { CanOffer = true };

    private RecruitmentContext Viewer => new(fixture.ViewerId, true, false, []);

    private async Task<(IServiceScope Scope, OneBaseDbContext Db, Guid Vacancy, KanbanService Kanban)> StartAsync(bool recruiter = false)
    {
        var (scope, db) = await _hr.StartAsync(recruiter);
        fixture.Clock.Now = Monday;
        var vacancy = await _hr.OpenVacancyAsync(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<InterviewService>().SaveSettingsAsync(_hr.Hr, vacancy, new InterviewSettingsInput(fixture.AdminId,
            [fixture.ViewerId], 60, "1,2,3,4,5", "10:00", "13:00", "12:00-13:00", 2, 14, "office", "Ташкент, ул. Навои, 1", null, null, 70, null), default);
        return (scope, db, vacancy, scope.ServiceProvider.GetRequiredService<KanbanService>());
    }

    private static async Task<Guid> ApplicantAsync(IServiceProvider sp, OneBaseDbContext db, Guid vacancy, string name, string? notes = null)
    {
        var intake = await sp.GetRequiredService<RecruitmentService>().IntakeAsync(new CandidateIntake(name, "Ташкент", null, notes,
            [new IntakeContact(CandidateContactKind.Phone, $"+99890{Random.Shared.Next(1000000, 9999999)}", false)], "manual", null, null, vacancy, null), null, default);
        return await db.CandidateApplications.AsNoTracking().Where(a => a.CandidateId == intake.CandidateId && a.VacancyId == vacancy).Select(a => a.Id).SingleAsync();
    }

    private static KanbanCard? Find(KanbanBoardView board, Guid applicationId, out string column)
    {
        foreach (var c in board.Columns)
        {
            if (c.Cards.FirstOrDefault(x => x.ApplicationId == applicationId) is { } card)
            {
                column = c.Key;
                return card;
            }
        }

        column = "—";
        return null;
    }

    private async Task<string> ColumnAsync(KanbanService kanban, Guid applicationId, RecruitmentContext? ctx = null)
    {
        Find(await kanban.BoardAsync(ctx ?? Hr, new KanbanQuery(), default), applicationId, out var column);
        return column;
    }

    private void Tick(int minutes = 1) => fixture.Clock.Now = fixture.Clock.GetUtcNow().AddMinutes(minutes);

    [PostgresFact]
    public async Task Telegram_dialogs_move_cards_to_waiting_and_unsorted_inquiries_are_sorted_by_hr()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var number = (await db.Vacancies.AsNoTracking().SingleAsync(v => v.Id == vacancy)).Number;

        // 3. Кандидат написал в Telegram по вакансии — заявка в «Кандидатах» (раздел Telegram), сообщение не прочитано.
        var a = _hr.NewChat();
        await _hr.SayAsync(a, $"Здравствуйте, я по вакансии #V{number}");
        var aCandidate = await HrHarness.CandidateAsync(db, a);
        var aApp = await db.CandidateApplications.AsNoTracking().Where(x => x.CandidateId == aCandidate.Id).Select(x => x.Id).SingleAsync();
        var board = await kanban.BoardAsync(Hr, new KanbanQuery(), default);
        var card = Find(board, aApp, out var column);
        Assert.Equal(KanbanRules.Candidates, column);
        Assert.Equal(("telegram", 1, 1), (card!.Source, card.Unread, card.Messages));
        Assert.Equal(1, board.Sections!.Single(x => x.Key == KanbanRules.SectionTelegram).Total);
        Assert.Equal(0, board.Sections!.Single(x => x.Key == KanbanRules.SectionHh).Total);
        Assert.Null(Find(await kanban.BoardAsync(Hr, new KanbanQuery(Section: KanbanRules.SectionHh), default), aApp, out _));

        // 8. HR задал вопрос — ждём ответа: карточка в разделе «Ожидание ответа» (кто написал, когда напомнить).
        Tick();
        var dialog = await db.TelegramConversations.AsNoTracking().Where(c => c.RelatedId == aCandidate.Id).Select(c => c.Id).SingleAsync();
        await sp.GetRequiredService<RecruitmentTelegramService>().SendAsync(_hr.Hr, dialog, new SendInput("Сколько лет у вас опыта?", Guid.NewGuid()), default);
        await _hr.SendQueuedAsync();
        card = Find(await kanban.BoardAsync(Hr, new KanbanQuery(Section: KanbanRules.SectionWaiting), default), aApp, out column);
        Assert.Equal(KanbanRules.Candidates, column);
        Assert.Equal("user", card!.Waiting!.Author);
        Assert.Equal(card.Waiting.Since.AddHours(24), card.Waiting.FollowUpAt);
        Assert.Contains((await kanban.BoardAsync(Hr, new KanbanQuery(View: "waiting"), default)).Columns.SelectMany(x => x.Cards), x => x.ApplicationId == aApp);

        // 9. Кандидат ответил — карточка ушла из «Ожидания ответа», этап не менялся.
        Tick();
        await _hr.SayAsync(a, "5 лет вожу грузовик");
        Assert.Equal(KanbanRules.Candidates, await ColumnAsync(kanban, aApp));
        Assert.Null(Find(await kanban.BoardAsync(Hr, new KanbanQuery(Section: KanbanRules.SectionWaiting), default), aApp, out _));
        Assert.Equal(ApplicationStage.New, await db.CandidateApplications.AsNoTracking().Where(x => x.Id == aApp).Select(x => x.Stage).SingleAsync());

        // 4. Общий вопрос без вакансии — в «Неразобранных» (подсказка: вопрос), на доске заявки нет.
        var b = _hr.NewChat();
        await _hr.SayAsync(b, "Здравствуйте, где находится ваш офис?");
        var unsorted = await kanban.UnsortedAsync(Hr, default);
        var item = Assert.Single(unsorted);
        Assert.Equal("question", item.Intent);
        Assert.Equal(1, (await kanban.BoardAsync(Hr, new KanbanQuery(), default)).Unsorted);

        // 5. HR назначил вакансию — заявка в «Кандидатах», обращение ушло из списка.
        Assert.Empty(await kanban.UnsortedVacancyAsync(Hr, item.ConversationId, new KanbanUnsortedVacancyInput(vacancy), default));
        var bApp = await db.CandidateApplications.AsNoTracking().Where(x => x.CandidateId == item.CandidateId).Select(x => x.Id).SingleAsync();
        Assert.Equal(KanbanRules.Candidates, await ColumnAsync(kanban, bApp));

        // Закрыть обращение: уходит, пока человек не напишет снова. Подсказка «работа» — по словам.
        var c = _hr.NewChat();
        await _hr.SayAsync(c, "Хочу работать у вас");
        var job = Assert.Single(await kanban.UnsortedAsync(Hr, default));
        Assert.Equal("job", job.Intent);
        Assert.Empty(await kanban.UnsortedCloseAsync(Hr, job.ConversationId, default));
        Tick();
        await _hr.SayAsync(c, "Вы мне не ответили");
        Assert.Single(await kanban.UnsortedAsync(Hr, default));

        // Связать с существующим кандидатом: переписка переходит к нему, лишний профиль удаляется.
        var existing = await db.CandidateApplications.AsNoTracking().Where(x => x.Id == aApp).Select(x => x.CandidateId).SingleAsync();
        var inquiry = Assert.Single(await kanban.UnsortedAsync(Hr, default));
        Assert.Empty(await kanban.UnsortedLinkAsync(Hr, inquiry.ConversationId, new KanbanUnsortedLinkInput(existing), default));
        Assert.Equal(existing, await db.TelegramConversations.AsNoTracking().Where(x => x.Id == inquiry.ConversationId).Select(x => x.RelatedId).SingleAsync());
        Assert.False(await db.Candidates.AnyAsync(x => x.Id == inquiry.CandidateId));
        Assert.Equal(2, (await kanban.CardAsync(Hr, aApp, default)).Dialogs.Count);

        // Только чтение — менять нельзя.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => kanban.UnsortedCloseAsync(Viewer, inquiry.ConversationId, default));
    }

    [PostgresFact]
    public async Task Moves_follow_the_board_rules_and_a_rejection_keeps_its_reason()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var app = await ApplicantAsync(sp, db, vacancy, "Иван Иванов");
        Assert.Equal(KanbanRules.Candidates, await ColumnAsync(kanban, app));
        Assert.Equal(1, (await kanban.BoardAsync(Hr, new KanbanQuery(), default)).Sections!.Single(x => x.Key == KanbanRules.SectionOther).Total);

        // Нельзя через этапы, нельзя без собеседования и без причины отказа; в «Ожидание ответа» — только само.
        await Assert.ThrowsAsync<FieldValidationException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Hired, "New", null, null), default));
        var interview = await Assert.ThrowsAsync<FieldConflictException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Interview, "New", null, null), default));
        Assert.Contains("interview", JsonSerializer.Serialize(interview.Details));
        var reason = await Assert.ThrowsAsync<FieldConflictException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Rejected, "New", null, null), default));
        Assert.Contains("reason", JsonSerializer.Serialize(reason.Details));
        await Assert.ThrowsAsync<FieldValidationException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.SectionWaiting, "New", null, null), default));
        await Assert.ThrowsAsync<FieldForbiddenException>(() => kanban.MoveAsync(Viewer, app, new KanbanMoveInput(KanbanRules.Candidates, "New", null, null), default));

        // 7. HR перевёл в «Кандидаты»; второй сотрудник с устаревшей доской получает 409 и не затирает.
        var moved = await kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Candidates, "New", null, null), default);
        Assert.Equal(KanbanRules.Candidates, moved.Column);
        var stale = await Assert.ThrowsAsync<FieldConflictException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Rejected, "New", "LOW_EXPERIENCE", null), default));
        Assert.Contains("уже переместили", stale.Message);

        // 19. Вторая заявка того же кандидата живёт отдельно.
        var candidate = await db.CandidateApplications.AsNoTracking().Where(a => a.Id == app).Select(a => a.CandidateId).SingleAsync();
        var second = await _hr.OpenVacancyAsync(sp);
        await sp.GetRequiredService<RecruitmentService>().AddApplicationAsync(_hr.Hr, candidate, new ApplicationInput(second), default);
        var secondApp = await db.CandidateApplications.AsNoTracking().Where(a => a.CandidateId == candidate && a.VacancyId == second).Select(a => a.Id).SingleAsync();

        // 16–17. Отказ с причиной и комментарием: колонка «Отказ», причина и кто решил видны на карточке, код — в заявке.
        var rejected = await kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Rejected, "Screening", "LOW_EXPERIENCE", "Меньше года за рулём"), default);
        Assert.Equal((KanbanRules.Rejected, "Недостаточный опыт", "hr"), (rejected.Column, rejected.Reason, rejected.ReasonSource));
        var row = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.Id == app);
        Assert.Equal(("LOW_EXPERIENCE", "Недостаточный опыт: Меньше года за рулём"), (row.CloseReason, row.RejectReason));
        Assert.NotNull(row.ClosedAt);
        Assert.Equal(("Кандидаты · отбор", row.ClosedAt), (rejected.RejectedFrom, rejected.ClosedAt));
        Assert.Equal(KanbanRules.Candidates, await ColumnAsync(kanban, secondApp));
        var kpi = await kanban.KpiAsync(Hr, new KanbanQuery(), default);
        Assert.Equal((1, 1), (kpi.Columns[KanbanRules.Rejected], kpi.Active)); // отказ — вне активной воронки
        Assert.Contains((await kanban.BoardAsync(Hr, new KanbanQuery(Reason: "LOW_EXPERIENCE"), default)).Columns.SelectMany(x => x.Cards), x => x.ApplicationId == app);

        // 18. Вернуть в работу: причина закрытия снимается, история остаётся.
        var reopened = await kanban.ReopenAsync(Hr, app, new KanbanReopenInput(KanbanRules.Candidates, "Повторно рассмотреть"), default);
        Assert.Equal(KanbanRules.Candidates, reopened.Column);
        Assert.Null((await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.Id == app)).CloseReason);
        var history = await kanban.HistoryAsync(Hr, app, default);
        Assert.Contains(history, h => h.Kind == "stage" && h.Text.Contains("«Кандидаты» → «Отказ»") && h.Source == "hr" && h.Actor is not null);

        // «Кандидат сам отказался» — этап «Отозвал», но та же колонка «Отказ».
        var withdrew = await kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Rejected, null, "CANDIDATE_WITHDREW", null), default);
        Assert.Equal((KanbanRules.Rejected, "Withdrawn"), (withdrew.Column, withdrew.Stage));

        // Поиск: по ФИО, телефону, вакансии.
        var phone = await db.CandidateContacts.AsNoTracking().Where(c => c.CandidateId == candidate && c.Kind == CandidateContactKind.Phone).Select(c => c.Value).SingleAsync();
        foreach (var search in new[] { "иванов", phone[^7..], "водитель" })
        {
            Assert.Contains((await kanban.BoardAsync(Hr, new KanbanQuery(Search: search), default)).Columns.SelectMany(c => c.Cards), c => c.ApplicationId == secondApp);
        }

        Assert.DoesNotContain((await kanban.BoardAsync(Hr, new KanbanQuery(Search: "петров"), default)).Columns.SelectMany(c => c.Cards), c => c.ApplicationId == secondApp);
    }

    [PostgresFact]
    public async Task Ai_score_invitation_and_interview_result_move_the_card_unless_automation_is_off()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var app = await ApplicantAsync(sp, db, vacancy, "Сардор Алиев", "5 лет вожу грузовик, категория C");
        var manual = await ApplicantAsync(sp, db, vacancy, "Бекзод Каримов", "5 лет вожу грузовик, категория C");
        await kanban.AssignAsync(Hr, app, new KanbanAssignInput(fixture.ViewerId), default);
        await kanban.SetAutomationAsync(Hr, manual, new KanbanToggleInput(true), default);

        // 6–7. AI-оценка от 70% — «Кандидаты» (источник AI, объяснение), ответственному — уведомление.
        foreach (var id in new[] { app, manual })
        {
            fixture.Gateway.Script.Enqueue(_ => Score());
            await sp.GetRequiredService<ICandidateScorer>().ScoreAsync(_hr.Hr, id, default);
        }

        var card = Find(await kanban.BoardAsync(Hr, new KanbanQuery(), default), app, out var column);
        Assert.Equal(KanbanRules.Candidates, column);
        Assert.True(card!.Score >= 70);
        Assert.Equal(ApplicationStage.New, await db.CandidateApplications.AsNoTracking().Where(a => a.Id == manual).Select(a => a.Stage).SingleAsync()); // автопереходы выключены
        Assert.Contains(await db.ApplicationEvents.AsNoTracking().Where(e => e.ApplicationId == app).ToListAsync(),
            e => e.ToStage == ApplicationStage.Screening && e.Source == StageSources.Ai && e.Comment!.Contains("AI"));
        Assert.True(await db.UserNotifications.AnyAsync(n => n.RecipientId == fixture.ViewerId && n.Title.StartsWith("AI проанализировал")));
        Assert.Contains((await kanban.BoardAsync(Hr, new KanbanQuery(MinScore: 70), default)).Columns.SelectMany(c => c.Cards), c => c.ApplicationId == app);

        // 10. Приглашение с вариантами времени — «Собеседование 1».
        var interviews = sp.GetRequiredService<InterviewService>();
        var (_, slots) = await interviews.InviteAsync(app, fixture.AdminId, default);
        Assert.NotEmpty(slots);
        Assert.Equal(KanbanRules.Interview, await ColumnAsync(kanban, app));

        // 11–12. Кандидат выбрал время (подтверждено), собеседование прошло — «ждёт решения», но в колонке «Собеседование 1».
        var booked = await interviews.BookAsync(app, slots[0].StartsAt, null, null, null, default);
        card = Find(await kanban.BoardAsync(Hr, new KanbanQuery(), default), app, out _);
        Assert.Equal(("Confirmed", "Confirmed"), (card!.Interview!.Status, card.Interview.Confirmation));
        await interviews.SetStatusAsync(_hr.Hr, booked.Id, InterviewStatus.Completed, default);
        card = Find(await kanban.BoardAsync(Hr, new KanbanQuery(), default), app, out column);
        Assert.Equal((KanbanRules.Interview, "Decision", true, 1), (column, card!.Stage, card.DecisionPending, card.Round));

        // Повтор события ничего не меняет (переход идемпотентен).
        var events = await db.ApplicationEvents.CountAsync(e => e.ApplicationId == app);
        await Assert.ThrowsAsync<FieldValidationException>(() => interviews.SetStatusAsync(_hr.Hr, booked.Id, InterviewStatus.Completed, default));
        Assert.Equal(events, await db.ApplicationEvents.CountAsync(e => e.ApplicationId == app));

        // Второе приглашение после первого собеседования — «Собеседование 2»; решение после него остаётся во второй колонке.
        Tick(60 * 24);
        await interviews.InviteAsync(app, fixture.AdminId, default);
        Assert.Equal((KanbanRules.Interview2, ApplicationStage.Interview2),
            (await ColumnAsync(kanban, app), await db.CandidateApplications.AsNoTracking().Where(a => a.Id == app).Select(a => a.Stage).SingleAsync()));
        await sp.GetRequiredService<RecruitmentService>().ChangeStageAsync(_hr.Hr, app, new StageInput(ApplicationStage.Decision, "После второго собеседования", null), default);
        card = Find(await kanban.BoardAsync(Hr, new KanbanQuery(Status: KanbanRules.Interview2), default), app, out column);
        Assert.Equal((KanbanRules.Interview2, 2, true), (column, card!.Round, card.DecisionPending));
        Assert.Null(Find(await kanban.BoardAsync(Hr, new KanbanQuery(Status: KanbanRules.Interview), default), app, out _));
    }

    [PostgresFact]
    public async Task Offer_leads_to_internship_and_closed_or_to_rejection()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var recruitment = sp.GetRequiredService<RecruitmentService>();
        async Task<Guid> DecisionAsync(string name)
        {
            var id = await ApplicantAsync(sp, db, vacancy, name);
            await recruitment.ChangeStageAsync(_hr.Hr, id, new StageInput(ApplicationStage.Decision, "После собеседования", null), default);
            return id;
        }

        // 13. Оффер утверждает только человек с правом «офферы»; в «Стажер» без формы стажировки не перенести.
        var app = await DecisionAsync("Алишер Юсупов");
        var need = await Assert.ThrowsAsync<FieldConflictException>(() => kanban.MoveAsync(Hr, app, new KanbanMoveInput(KanbanRules.Internship, "Decision", null, null), default));
        Assert.Contains("internship", JsonSerializer.Serialize(need.Details));
        var offerInput = new KanbanOfferInput("Водитель-экспедитор", 7_500_000, "UZS", "Пятидневка, обед за счёт компании", new DateOnly(2026, 11, 20), false, null);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => kanban.SendOfferAsync(_hr.Hr, app, offerInput, default));
        var detail = await kanban.SendOfferAsync(Hr, app, offerInput, default);
        Assert.Equal((KanbanRules.Internship, "Offer", "Pending"), (detail.Card.Column, detail.Card.Stage, detail.Card.OfferStatus));

        // 14. Кандидат принял оффер — стажировка (даты, руководитель), 15. прошёл — «Принят».
        detail = await kanban.RespondOfferAsync(Hr, detail.Offers[0].Id,
            new KanbanOfferResponseInput("Accepted", "Готов выйти в понедельник", new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 4), fixture.ViewerId), default);
        Assert.Equal((KanbanRules.Internship, new DateOnly(2026, 12, 4)), (detail.Card.Column, detail.Card.InternshipEnd));
        var internship = Assert.Single(detail.Internships);
        Assert.Equal(("Active", fixture.ViewerId), (internship.Status, internship.SupervisorId!.Value));
        Assert.True(await db.UserNotifications.AnyAsync(n => n.RecipientId == fixture.ViewerId && n.Title == "Вы — руководитель стажировки"));
        detail = await kanban.CompleteInternshipAsync(Hr, internship.Id, new KanbanInternshipResultInput(true, 5, "Все маршруты без опозданий", "Берём"), default);
        Assert.Equal((KanbanRules.Hired, "Hired"), (detail.Card.Column, detail.Card.Stage));

        // Отклонил оффер — «Отказ» (кандидат), оффер — «отклонён».
        var declined = await DecisionAsync("Тимур Рахимов");
        detail = await kanban.SendOfferAsync(Hr, declined, offerInput, default);
        detail = await kanban.RespondOfferAsync(Hr, detail.Offers[0].Id, new KanbanOfferResponseInput("Declined", "Нашёл работу ближе к дому", null, null, null), default);
        Assert.Equal((KanbanRules.Rejected, "Withdrawn", "Кандидат отклонил оффер"), (detail.Card.Column, detail.Card.Stage, detail.Card.Reason));
        Assert.Equal("Declined", detail.Offers[0].Status);

        // Без стажировки по настройке: принятый оффер — сразу «Принят».
        await kanban.SaveSettingsAsync(Hr, new KanbanSettingsInput(true, false), default);
        var direct = await DecisionAsync("Нодир Ахмедов");
        detail = await kanban.SendOfferAsync(Hr, direct, offerInput, default);
        detail = await kanban.RespondOfferAsync(Hr, detail.Offers[0].Id, new KanbanOfferResponseInput("Accepted", null, null, null, null), default);
        Assert.Equal(KanbanRules.Hired, detail.Card.Column);

        // Отказ компании из «Оффера» отзывает оффер; стажировка не пройдена — «Отказ» с причиной.
        await kanban.SaveSettingsAsync(Hr, new KanbanSettingsInput(true, true), default);
        var failed = await DecisionAsync("Ойбек Турсунов");
        detail = await kanban.SendOfferAsync(Hr, failed, offerInput, default);
        detail = await kanban.RespondOfferAsync(Hr, detail.Offers[0].Id, new KanbanOfferResponseInput("Accepted", null, null, null, null), default);
        detail = await kanban.CompleteInternshipAsync(Hr, detail.Internships[0].Id, new KanbanInternshipResultInput(false, 2, "Опаздывал", null), default);
        Assert.Equal((KanbanRules.Rejected, "Не прошёл стажировку"), (detail.Card.Column, detail.Card.Reason));

        // Показатели: по реальным заявкам — дошли до оффера 4, наняты 2, отказы 2.
        var kpi = await kanban.KpiAsync(Hr, new KanbanQuery(), default);
        Assert.Equal((4, 4, 2, 2), (kpi.Received, kpi.ReachedOffer, kpi.Hired, kpi.Rejected));
        Assert.Equal((2, 0), (kpi.Columns[KanbanRules.Hired], kpi.Active));
        Assert.Equal(50m, kpi.OfferToHire);
    }

    [PostgresFact]
    public async Task Hr_manual_control_silences_the_ai_until_hr_gives_it_back()
    {
        var (scope, db, vacancy, kanban) = await StartAsync(recruiter: true);
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var number = (await db.Vacancies.AsNoTracking().SingleAsync(v => v.Id == vacancy)).Number;
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(_ => "{\"action\":\"reply\",\"messages\":[\"Спасибо! Сколько лет вы водите грузовик?\"]}");
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        await _hr.SendQueuedAsync();
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().Where(a => a.CandidateId == candidate.Id).Select(a => a.Id).SingleAsync();
        Assert.True(Find(await kanban.BoardAsync(Hr, new KanbanQuery(View: "ai"), default), app, out _)!.AiActive);

        // 20. HR взял диалог: AI больше не отвечает (модель даже не вызывается), через час сам к AI не возвращается.
        var detail = await kanban.SetAiAsync(Hr, app, new KanbanAiInput("manual"), default);
        Assert.True(detail.Dialogs[0].Held);
        var calls = fixture.Gateway.Calls.Count;
        var sent = (await HrHarness.SentAsync(db, chat)).Count;
        Tick();
        await _hr.SayAsync(chat, "7 лет");
        await _hr.SendQueuedAsync();
        Assert.Equal((calls, sent), (fixture.Gateway.Calls.Count, (await HrHarness.SentAsync(db, chat)).Count));
        fixture.Clock.Now = fixture.Clock.GetUtcNow().AddHours(2);
        await sp.GetRequiredService<HrWaiting>().HandBackAsync(default);
        Assert.Equal(TelegramConversationMode.Manual, await db.TelegramConversations.AsNoTracking().Where(c => c.Id == detail.Dialogs[0].Id).Select(c => c.Mode).SingleAsync());

        // Ответ AI, начатый до того, как HR взял диалог, не уходит (и тревогу не поднимает).
        var agent = await db.DialogAgents.AsNoTracking().FirstAsync();
        var conversation = await db.TelegramConversations.AsNoTracking().SingleAsync(c => c.Id == detail.Dialogs[0].Id);
        var late = await sp.GetRequiredService<DialogAgentDelivery>().DeliverAsync(new AgentReplyDraft(agent, conversation.Id, conversation.AccountId, conversation.PeerId,
            "Кандидат", null, "7 лет", "reply", ["Отлично, приглашаю на собеседование"]), default);
        Assert.Equal((DialogReplyStatus.Blocked, DialogAgentDelivery.TakenOverReason), (late.Status, late.BlockReason));

        // 21. Вернули AI — режим AI, сотрудник диалог больше не держит.
        detail = await kanban.SetAiAsync(Hr, app, new KanbanAiInput("ai"), default);
        Assert.Equal(("Ai", false), (detail.Dialogs[0].Mode, detail.Dialogs[0].Held));
        Assert.Null(await db.TelegramConversations.AsNoTracking().Where(c => c.Id == detail.Dialogs[0].Id).Select(c => c.AssignedUserId).SingleAsync());
        Assert.Contains(await kanban.HistoryAsync(Hr, app, default), h => h.Text.Contains("ручное управление"));
    }

    [PostgresFact]
    public async Task Comments_are_internal_and_edits_keep_history()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var app = await ApplicantAsync(scope.ServiceProvider, db, vacancy, "Жасур Назаров");

        var comments = await kanban.AddCommentAsync(Hr, app, new KanbanCommentInput("Хорошо знает рынок кондитерских изделий"), default);
        var mine = Assert.Single(comments);
        Assert.True(mine.CanEdit);
        comments = await kanban.AddCommentAsync(Viewer, app, new KanbanCommentInput("Уточнить зарплатные ожидания"), default);
        Assert.Equal(2, comments.Count);
        await Assert.ThrowsAsync<FieldForbiddenException>(() => kanban.EditCommentAsync(Viewer, mine.Id, new KanbanCommentInput("чужой"), default));
        comments = await kanban.EditCommentAsync(Hr, mine.Id, new KanbanCommentInput("Хорошо знает рынок кондитерских изделий и дилеров"), default);
        Assert.Equal(1, comments.Single(c => c.Id == mine.Id).Edits);
        comments = await kanban.DeleteCommentAsync(Hr, comments.Single(c => c.AuthorId == fixture.ViewerId).Id, default);
        Assert.True(comments.Single(c => c.AuthorId == fixture.ViewerId).Deleted);
        var edits = await db.ApplicationComments.AsNoTracking().Where(c => c.Id == mine.Id).Select(c => c.Edits).SingleAsync();
        Assert.Contains("Хорошо знает рынок кондитерских изделий", edits);

        var history = await kanban.HistoryAsync(Hr, app, default);
        Assert.Equal(2, history.Count(h => h.Text == "Комментарий HR добавлен"));
        Assert.Contains(history, h => h.Text == "Комментарий HR удалён");
        Assert.False(await db.TelegramOutgoingMessages.AnyAsync()); // комментарии кандидату не уходят
    }

    [PostgresFact]
    public async Task Candidate_comment_feed_is_shared_by_board_and_open_resumes_and_survives_a_merge()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var app = await ApplicantAsync(sp, db, vacancy, "Камола Юсупова");
        var candidate = await db.CandidateApplications.AsNoTracking().Where(a => a.Id == app).Select(a => a.CandidateId).SingleAsync();
        var title = await db.Vacancies.AsNoTracking().Where(v => v.Id == vacancy).Select(v => v.Title).SingleAsync();

        // Без заявки («Открытые резюме», карточка) и с доски — одна лента у человека; у написанного на доске — вакансия.
        var feed = await kanban.AddCandidateCommentAsync(Viewer, candidate, new KanbanCommentInput("Перезвонить в январе"), default);
        var general = Assert.Single(feed);
        Assert.Null(general.ApplicationId);
        Assert.Null(general.Vacancy);
        Assert.True(general.CanEdit);
        Tick();
        feed = await kanban.AddCommentAsync(Hr, app, new KanbanCommentInput("Сильная в переговорах"), default);
        Assert.Equal(new[] { "Перезвонить в январе", "Сильная в переговорах" }, feed.Select(c => c.Text).ToArray());
        Assert.Equal(app, feed[1].ApplicationId);
        Assert.Equal(title, feed[1].Vacancy);
        Assert.Equal(2, (await kanban.CandidateCommentsAsync(Viewer, candidate, default)).Count);
        Assert.Equal(1, (await kanban.HistoryAsync(Hr, app, default)).Count(h => h.Text == "Комментарий HR добавлен")); // история заявки — только её комментарии

        // Правка и удаление: автор или HR; пустой и длиннее 4000 — ошибка; кандидата нет — ошибка.
        await Assert.ThrowsAsync<FieldForbiddenException>(() => kanban.EditCommentAsync(Viewer, feed[1].Id, new KanbanCommentInput("чужой"), default));
        feed = await kanban.EditCommentAsync(Hr, general.Id, new KanbanCommentInput("Перезвонить 10 января"), default);
        Assert.Equal(("Перезвонить 10 января", 1), (feed[0].Text, feed[0].Edits));
        await Assert.ThrowsAsync<FieldValidationException>(() => kanban.AddCandidateCommentAsync(Hr, candidate, new KanbanCommentInput("  "), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => kanban.AddCandidateCommentAsync(Hr, candidate, new KanbanCommentInput(new string('я', 4001)), default));
        await Assert.ThrowsAsync<FieldNotFoundException>(() => kanban.AddCandidateCommentAsync(Hr, Guid.NewGuid(), new KanbanCommentInput("кто это"), default));
        Tick();
        var temp = (await kanban.AddCandidateCommentAsync(Viewer, candidate, new KanbanCommentInput("черновик"), default)).Single(c => c.Text == "черновик");
        feed = await kanban.DeleteCommentAsync(Viewer, temp.Id, default);
        Assert.True(feed.Single(c => c.Id == temp.Id).Deleted);
        Assert.Equal(fixture.Clock.GetUtcNow(), await db.Candidates.AsNoTracking().Where(c => c.Id == candidate).Select(c => c.LastActivityAt).SingleAsync());

        // «Открытые резюме»: в строке — сколько живых комментариев и последний (с вакансией), без запроса на каждую строку.
        var resumes = sp.GetRequiredService<OneBase.Infrastructure.Recruitment.OpenResumesService>();
        var row = (await resumes.SearchAsync(Hr, new OpenResumeQuery(Q: "Камола"), default)).Items.Single(r => r.Id == candidate);
        Assert.Equal(2, row.Comments);
        Assert.Equal(("Сильная в переговорах", title), (row.LastComment?.Text, row.LastComment?.Vacancy));

        // Слияние дублей: лента второго и комментарии его заявки на ту же вакансию — к оставшемуся.
        var twinApp = await ApplicantAsync(sp, db, vacancy, "Камола Юсупова (дубль)");
        var twin = await db.CandidateApplications.AsNoTracking().Where(a => a.Id == twinApp).Select(a => a.CandidateId).SingleAsync();
        await kanban.AddCandidateCommentAsync(Hr, twin, new KanbanCommentInput("Звонила сама"), default);
        await kanban.AddCommentAsync(Hr, twinApp, new KanbanCommentInput("Готова выйти с понедельника"), default);
        var duplicate = new CandidateDuplicate { CandidateId = candidate, OtherCandidateId = twin, Kind = CandidateContactKind.Phone, Value = "+998901112233" };
        db.CandidateDuplicates.Add(duplicate);
        await db.SaveChangesAsync();
        await sp.GetRequiredService<RecruitmentService>().MergeDuplicateAsync(Hr, duplicate.Id, candidate, default);
        feed = await kanban.CandidateCommentsAsync(Hr, candidate, default);
        Assert.Contains(feed, c => c.Text == "Звонила сама" && c.ApplicationId == null);
        Assert.Contains(feed, c => c.Text == "Готова выйти с понедельника" && c.ApplicationId == app);
        Assert.Equal(5, feed.Count);

        // Удаление данных кандидата — лента уходит вместе с ним.
        await sp.GetRequiredService<RecruitmentService>().DeleteCandidateDataAsync(candidate, "manual", null, default);
        Assert.False(await db.ApplicationComments.AnyAsync(c => c.CandidateId == candidate || c.CandidateId == twin));
    }

    [PostgresFact]
    public async Task Interns_get_the_training_link_once_and_hr_can_send_it_again()
    {
        var (scope, db, vacancy, kanban) = await StartAsync();
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var number = (await db.Vacancies.AsNoTracking().SingleAsync(v => v.Id == vacancy)).Number;
        var settings = await kanban.SaveSettingsAsync(Hr, new KanbanSettingsInput(true, true, "https://learn.example.uz/start", "{имя}, добро пожаловать! Материалы: {ссылка}"),
            default);
        Assert.Equal("https://learn.example.uz/start", settings.TrainingUrl);
        await Assert.ThrowsAsync<FieldValidationException>(() => kanban.SaveSettingsAsync(Hr, new KanbanSettingsInput(true, true, "javascript:alert(1)", null), default));

        var chat = _hr.NewChat();
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().Where(a => a.CandidateId == candidate.Id).Select(a => a.Id).SingleAsync();

        // Перевод в «Стажер» (форма стажировки) — ссылка уходит сразу.
        var detail = await kanban.StartInternshipAsync(Hr, app, new KanbanInternshipInput(new DateOnly(2026, 11, 17), null, null, null), default);
        Assert.Equal((KanbanRules.Internship, "queued"), (detail.Card.Column, detail.Training!.Status));
        await _hr.SendQueuedAsync();
        var training = sp.GetRequiredService<TrainingMaterials>();
        await training.SweepAsync(default);
        detail = await kanban.CardAsync(Hr, app, default);
        Assert.Equal(("sent", 1), (detail.Training!.Status, detail.Training.Attempts));
        Assert.Single(await HrHarness.SentAsync(db, chat), t => t.Contains("https://learn.example.uz/start"));

        // Повторно не уходит: обновление карточки, круг автоматики, повторный вызов.
        await kanban.AssignAsync(Hr, app, new KanbanAssignInput(fixture.ViewerId), default);
        Tick(10);
        await training.SweepAsync(default);
        await training.SendAsync(app, null, false, default);
        Assert.Equal(1, await db.TelegramOutgoingMessages.CountAsync(m => m.Kind == "training"));

        // «Отправить ещё раз» — вторая попытка, в истории — обе.
        detail = await kanban.SendTrainingAsync(Hr, app, default);
        Assert.Equal(2, detail.Training!.Attempts);
        Assert.Equal(2, await db.TelegramOutgoingMessages.CountAsync(m => m.Kind == "training"));
        Assert.Equal(2, (await kanban.HistoryAsync(Hr, app, default)).Count(h => h.Text.Contains("обучающие материалы")));

        // Нет Telegram-диалога — «нет канала» (HR видит в карточке); ссылка вакансии главнее общей.
        await db.Vacancies.Where(v => v.Id == vacancy).ExecuteUpdateAsync(u => u.SetProperty(v => v.TrainingUrl, "https://learn.example.uz/drivers"));
        var manual = await ApplicantAsync(sp, db, vacancy, "Шерзод Холматов");
        detail = await kanban.StartInternshipAsync(Hr, manual, new KanbanInternshipInput(new DateOnly(2026, 11, 17), null, null, null), default);
        Assert.Equal(("no_channel", "https://learn.example.uz/drivers"), (detail.Training!.Status, detail.Training.Url));

        // Стажёр, ставший стажёром в обход доски, — ссылку отправит круг автоматики.
        var other = await ApplicantAsync(sp, db, vacancy, "Улугбек Саидов");
        Tick();
        await sp.GetRequiredService<RecruitmentService>().ChangeStageAsync(_hr.Hr, other, new StageInput(ApplicationStage.Internship, "Стажировка", null), default);
        await training.SweepAsync(default);
        Assert.True(await db.CandidateTrainingDeliveries.AnyAsync(d => d.ApplicationId == other));
    }

    [PostgresFact]
    public async Task Recruiter_message_pauses_the_ai_until_handed_back_and_switches_are_logged()
    {
        var (scope, db, vacancy, kanban) = await StartAsync(recruiter: true);
        using var owned = scope;
        var sp = scope.ServiceProvider;
        var number = (await db.Vacancies.AsNoTracking().SingleAsync(v => v.Id == vacancy)).Number;
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(_ => "{\"action\":\"reply\",\"messages\":[\"Спасибо! Сколько лет вы водите грузовик?\"]}");
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        await _hr.SendQueuedAsync();
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().Where(a => a.CandidateId == candidate.Id).Select(a => a.Id).SingleAsync();
        var dialog = await db.TelegramConversations.AsNoTracking().Where(c => c.RelatedId == candidate.Id).Select(c => c.Id).SingleAsync();
        Assert.Equal("ai", (await kanban.CardAsync(Hr, app, default)).Card.AiState);
        async Task<(TelegramConversationMode, string?)> ModeAsync()
        {
            var row = await db.TelegramConversations.AsNoTracking().Where(c => c.Id == dialog).Select(c => new { c.Mode, c.ModeReason }).SingleAsync();
            return (row.Mode, row.ModeReason);
        }

        // Рекрутер написал из OneBase — «Рекрутер ведёт диалог»: AI молчит даже на новые сообщения кандидата и сам не возвращается.
        Tick();
        await sp.GetRequiredService<RecruitmentTelegramService>().SendAsync(_hr.Hr, dialog, new SendInput("Добрый день, это HR. Удобно поговорить?", Guid.NewGuid()), default);
        await _hr.SendQueuedAsync();
        var detail = await kanban.CardAsync(Hr, app, default);
        Assert.Equal(("recruiter", "Рекрутер ведёт диалог", "recruiter"), (detail.Dialogs[0].Control!.State, detail.Dialogs[0].Control!.Title, detail.Card.AiState));
        var calls = fixture.Gateway.Calls.Count;
        Tick();
        await _hr.SayAsync(chat, "Да, 7 лет вожу");
        Tick(30);
        await _hr.SayAsync(chat, "Вы тут?");
        await _hr.SendQueuedAsync();
        fixture.Clock.Now = fixture.Clock.GetUtcNow().AddHours(3);
        await sp.GetRequiredService<HrWaiting>().HandBackAsync(default);
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Equal((TelegramConversationMode.Manual, TelegramConversationModeReasons.HrMessage), await ModeAsync());

        // «Передать AI» — снова «AI активен».
        detail = await kanban.SetAiAsync(Hr, app, new KanbanAiInput("ai"), default);
        Assert.Equal("ai", detail.Dialogs[0].Control!.State);

        // Рекрутер ответил с телефона — тоже пауза до «Передать AI».
        Tick(5);
        await _hr.PhoneAsync(chat, "Перезвоню вам через 10 минут");
        Assert.Equal((TelegramConversationMode.Manual, TelegramConversationModeReasons.PhoneMessage), await ModeAsync());

        // AI сам передал вопрос (никто из людей не вмешался) — через час AI продолжает сам.
        Tick();
        await kanban.SetAiAsync(Hr, app, new KanbanAiInput("ai"), default);
        Tick(5);
        await Application.Telegram.Routing.ConversationModes.SetAsync(db, dialog, TelegramConversationMode.Manual, TelegramConversationModeReasons.Handoff, null,
            fixture.Clock.GetUtcNow(), default);
        Assert.Equal("paused", (await kanban.CardAsync(Hr, app, default)).Card.AiState);
        // Строки очереди исходящих (сообщение HR) получают время создания по настоящим часам, а доска в тестах живёт 16.11.2026 —
        // переводим часы на 2 часа позже обоих, иначе сообщение HR выглядело бы «свежим».
        var later = fixture.Clock.GetUtcNow() > DateTimeOffset.UtcNow ? fixture.Clock.GetUtcNow() : DateTimeOffset.UtcNow;
        fixture.Clock.Now = later.AddHours(2);
        await sp.GetRequiredService<HrWaiting>().HandBackAsync(default);
        Assert.Equal((TelegramConversationMode.Ai, TelegramConversationModeReasons.HrTimeout), await ModeAsync());

        // История переключений: что, почему, кто.
        var modes = (await sp.GetRequiredService<HrDialogService>().ModesAsync(Hr, dialog, default)).OrderBy(m => m.At).Select(m => m.Reason).ToList();
        Assert.Equal([TelegramConversationModeReasons.HrMessage, TelegramConversationModeReasons.HandBack, TelegramConversationModeReasons.PhoneMessage,
            TelegramConversationModeReasons.HandBack, TelegramConversationModeReasons.Handoff, TelegramConversationModeReasons.HrTimeout], modes);
    }

    /// <summary>Ответ модели AI-скрининга: опыт и навыки подтверждены цитатами из заметок кандидата — оценка выше порога 70.</summary>
    private static string Score() => JsonSerializer.Serialize(new
    {
        criteria = new object[]
        {
            new { code = "experience", status = "met", points = 25, explanation = "стаж", quotes = new[] { "5 лет" } },
            new { code = "skills", status = "met", points = 25, explanation = "права", quotes = new[] { "категория C" } },
            new { code = "requirements", status = "met", points = 20, explanation = "права", quotes = new[] { "категория C" } },
            new { code = "achievements", status = "not_stated", points = 0, explanation = "", quotes = Array.Empty<string>() },
        },
        summary = "Опытный водитель категории C",
    });
}
