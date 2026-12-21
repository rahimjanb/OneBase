using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Kanban;
using OneBase.Application.Recruitment.Qualification;
using OneBase.Application.Recruitment.Telegram;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// Правила доработки AI-рекрутера без базы: структура зарплаты (оклад, KPI, итог), районы вакансии, ссылка на обучение, причины паузы AI,
/// шесть колонок доски.
/// </summary>
public class HrRecruiterRulesTests
{
    private static SalaryCeiling Ceiling(decimal? from, decimal? to, decimal? fixedPart = null, decimal? variableMax = null, string? note = null) =>
        SalaryCeiling.Of(new Vacancy
        {
            Title = "Торговый представитель", SalaryFrom = from, SalaryTo = to, SalaryFixed = fixedPart, SalaryVariableMax = variableMax, SalaryVariableNote = note,
        }, true);

    [Fact]
    public void Ai_never_calls_an_amount_fixed_when_the_vacancy_has_no_fixed_part()
    {
        var range = Ceiling(6_000_000, 10_000_000);
        Assert.Equal("fixed_unknown", SalaryGuard.Check(["У нас фиксированная зарплата 10 млн."], range)?.Kind);
        Assert.Equal("fixed_unknown", SalaryGuard.Check(["Оклад — 10 000 000 сум."], range)?.Kind);
        Assert.Null(SalaryGuard.Check(["Зарплата от 6 до 10 млн сум, итог зависит от опыта и собеседования."], range));
        Assert.Contains("в вакансии не указана — сумму оклада не называй", SalaryGuard.Describe(range));
    }

    [Fact]
    public void Fixed_part_variable_part_and_total_are_kept_apart()
    {
        var pay = Ceiling(4_000_000, 10_000_000, 4_000_000, 6_000_000, "процент от плана продаж");
        Assert.True(pay.HasVariable);
        Assert.Null(SalaryGuard.Check(["Оклад 4 млн сум."], pay));
        Assert.Equal("fixed_above", SalaryGuard.Check(["Фиксированная часть — 10 000 000 сум."], pay)?.Kind);
        Assert.Equal("kpi_hidden", SalaryGuard.Check(["Будете получать 10 млн."], pay)?.Kind);
        Assert.Null(SalaryGuard.Check(["Итоговый заработок от 4 до 10 млн и зависит от выполнения KPI."], pay));

        var answer = SalaryGuard.SafeAnswer(CandidateLang.Ru, pay, false)!;
        Assert.Contains("Фиксированная часть (оклад) — 4 000 000 сум.", answer);
        Assert.Contains("переменная часть за выполнение KPI — до 6 000 000 сум (процент от плана продаж)", answer);
        Assert.Contains("зависит от выполнения KPI", answer);
        Assert.Null(SalaryGuard.Check([answer], pay)); // свой безопасный ответ проходит проверку
        Assert.Equal("от 4 000 000 до 10 000 000 сум (оклад 4 000 000 + KPI до 6 000 000)", SalaryGuard.Short(pay));
    }

    [Fact]
    public void Missing_salary_details_are_left_to_the_recruiter()
    {
        // KPI есть, оклада нет — AI не называет фиксированную сумму, говорит, что уточнит рекрутер.
        var kpiOnly = Ceiling(6_000_000, 10_000_000, null, null, "бонус за выполнение плана");
        var answer = SalaryGuard.SafeAnswer(CandidateLang.Ru, kpiOnly, false)!;
        Assert.Contains("уточнит рекрутер", answer);
        Assert.DoesNotContain("Фиксированная часть (оклад) —", answer);
        Assert.Null(SalaryGuard.SafeAnswer(CandidateLang.Ru, Ceiling(null, null), false)); // ничего нет — вопрос рекрутеру

        // Без вилки потолок — оклад плюс переменная часть.
        var noRange = Ceiling(null, null, 4_000_000, 3_000_000);
        Assert.Equal(7_000_000m, noRange.Cap);
        Assert.Equal("above_max", SalaryGuard.Check(["Можно заработать до 12 млн при выполнении KPI."], noRange)?.Kind);
    }

    [Fact]
    public void Vacancy_districts_and_training_link_are_validated_and_named_as_given()
    {
        Assert.Equal(["Чиланзар", "Юнусабад"], RecruitmentService.Districts([" Чиланзар ", "чиланзар", "", "Юнусабад"]));
        Assert.Throws<FieldValidationException>(() => RecruitmentService.Districts(Enumerable.Range(1, 31).Select(i => $"Район {i}")));
        Assert.Equal("https://learn.example.uz/a", RecruitmentService.TrainingLink(" https://learn.example.uz/a "));
        Assert.Null(RecruitmentService.TrainingLink("  "));
        Assert.Throws<FieldValidationException>(() => RecruitmentService.TrainingLink("javascript:alert(1)"));

        var vacancy = new Vacancy { Title = "Торговый представитель — Чирчик", City = "Чирчик", Districts = ["Чиланзар", "Массив Каракамыш"] };
        var region = VacancyPlaces.Resolve(vacancy, "Янгиюль · Зангиота", VacancyPlaces.With(["Янгиюль · Зангиота"]))!;
        Assert.Equal("districts", region.Source); // районы вакансии главнее названия и региона заявки
        Assert.Equal("Чиланзарский район (Ташкент), Массив Каракамыш", region.Ru);
        Assert.Equal("Chilonzor tumani (Toshkent), Массив Каракамыш", region.UzLatn);
    }

    [Fact]
    public void Human_intervention_holds_the_ai_and_only_its_own_handoff_returns_by_itself()
    {
        foreach (var reason in new[] { TelegramConversationModeReasons.HrMessage, TelegramConversationModeReasons.PhoneMessage, TelegramConversationModeReasons.Takeover })
        {
            Assert.True(TelegramConversationModeReasons.ByHuman(reason));
            Assert.Equal(("recruiter", "Рекрутер ведёт диалог"), (AiControls.Of(TelegramConversationMode.Manual, reason, null, null).State,
                AiControls.Of(TelegramConversationMode.Manual, reason, null, null).Title));
        }

        Assert.True(TelegramConversationModeReasons.Holds(null)); // старые диалоги «вручную» — тоже держат
        Assert.False(TelegramConversationModeReasons.Holds(TelegramConversationModeReasons.Handoff));
        var handoff = AiControls.Of(TelegramConversationMode.Manual, TelegramConversationModeReasons.Handoff, null, null);
        Assert.Equal(("paused", true), (handoff.State, handoff.ReturnsByItself));
        Assert.Equal("ai", AiControls.Of(TelegramConversationMode.Ai, TelegramConversationModeReasons.HandBack, null, null).State);
    }

    [Fact]
    public void Board_has_six_columns_and_decision_sits_in_its_interview_round()
    {
        Assert.Equal(["candidates", "interview1", "interview2", "internship", "hired", "rejected"], KanbanRules.Columns.Select(c => c.Key));
        Assert.Equal(["Кандидаты", "Собеседование 1", "Собеседование 2", "Стажер", "Принят", "Отказ"], KanbanRules.Columns.Select(c => c.Title));
        Assert.Equal(KanbanRules.Interview, KanbanRules.ColumnOf(ApplicationStage.Decision));
        Assert.Equal(KanbanRules.Interview2, KanbanRules.ColumnOf(ApplicationStage.Decision, secondRound: true));
        Assert.Equal(KanbanRules.Internship, KanbanRules.ColumnOf(ApplicationStage.Offer));
        Assert.Equal(KanbanRules.Rejected, KanbanRules.ColumnOf(ApplicationStage.Withdrawn));
        Assert.Equal((KanbanRules.SectionHh, KanbanRules.SectionTelegram, KanbanRules.SectionOther),
            (KanbanRules.SectionOf("hh"), KanbanRules.SectionOf("telegram"), KanbanRules.SectionOf("referral")));
        Assert.Contains("Ожидание ответа", KanbanRules.Sections.Select(s => s.Title));

        // Второе собеседование — только с новым приглашением; в «Стажер» — с формой стажировки из любой открытой колонки.
        Assert.Equal("interview", KanbanRules.Requirement(ApplicationStage.Decision, ApplicationStage.Interview2, false, false));
        Assert.Null(KanbanRules.Requirement(ApplicationStage.Interview, ApplicationStage.Interview2, true, false));
        Assert.Contains(ApplicationStage.Internship, KanbanRules.Targets(ApplicationStage.Screening));
        Assert.Equal("internship", KanbanRules.Requirement(ApplicationStage.Interview2, ApplicationStage.Internship, false, false));
        Assert.Equal([ApplicationStage.Screening], KanbanRules.Targets(ApplicationStage.Rejected)); // закрытую — только вернуть в работу
        Assert.Equal(["candidates", "interview1", "interview2", "internship"], KanbanRules.Active);
    }
}
