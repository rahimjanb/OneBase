using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Qualification;
using OneBase.Domain.Hr;
using OneBase.Domain.Recruitment;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>Регион работы вакансии — из её данных: название, регион ставки «Оргструктуры», поле «Город», описание.</summary>
public class VacancyRegionRulesTests
{
    private static readonly IReadOnlyList<VacancyPlace> Places = VacancyPlaces.With(["Ташкент город", "Чирчик", "Янгиюль · Зангиота · Назарбек · Килес", "Гулистан"]);

    private static Vacancy V(string title, string? city = null, string? description = null) =>
        new() { Title = title, City = city, Description = description, DepartmentId = Guid.NewGuid() };

    [Theory]
    [InlineData("Торговый агент (Чирчик)", "Чирчик", "Chirchiq")]
    [InlineData("Savdo agenti — Chirchiq", "Чирчик", "Chirchiq")]
    [InlineData("Savdo agenti Chirchiqda", "Чирчик", "Chirchiq")]
    [InlineData("Супервайзер в Самарканде", "Самарканд", "Samarqand")]
    [InlineData("Торговый агент по Янгиюлю", "Янгиюль", "Yangiyo'l")]
    [InlineData("Savdo agenti, Yangiyo'l", "Янгиюль", "Yangiyo'l")]
    [InlineData("Торговый представитель, Чиланзарский район", "Чиланзарский район (Ташкент)", "Chilonzor tumani (Toshkent)")]
    [InlineData("Торговый агент Ташкент, Юнусабад", "Юнусабадский район (Ташкент)", "Yunusobod tumani (Toshkent)")]
    [InlineData("Toshkent shahrida savdo agenti", "Ташкент", "Toshkent")]
    [InlineData("Торговый агент — Гулистан", "Гулистан", "Гулистан")]
    [InlineData("Торговый агент: Чирчик и Келес", "Чирчик, Килес", "Chirchiq, Keles")]
    public void Place_in_the_title_is_the_region(string title, string ru, string uzLatn)
    {
        var region = VacancyPlaces.Resolve(V(title, "Ташкент"), "Сырдарья", Places);
        Assert.Equal((ru, uzLatn, "title"), (region!.Ru, region.UzLatn, region.Source));
    }

    [Theory]
    [InlineData("Торговый агент Ташкентская область")]
    [InlineData("торговый агент чирчик")] // со строчной — не название места
    [InlineData("Новый торговый агент")]
    [InlineData("Классная работа для агента")]
    [InlineData("Ширина охвата — торговый агент")]
    public void Title_without_a_place_falls_back_to_the_city(string title)
    {
        var region = VacancyPlaces.Resolve(V(title, "Ташкент"), null, Places);
        Assert.Equal(("Ташкент", "Toshkent", "city"), (region!.Ru, region.UzLatn, region.Source));
    }

    [Fact]
    public void Region_of_the_staffing_slot_comes_before_the_city_and_the_title_place_before_both()
    {
        var region = VacancyPlaces.Resolve(V("Торговый агент", "Ташкент"), "Янгиюль · Зангиота · Назарбек · Килес", Places);
        Assert.Equal(("Янгиюль, Зангиота, Назарбек, Килес", "Yangiyo'l, Zangiota, Nazarbek, Keles", "Янгийўл, Зангиота, Назарбек, Келес", "request"),
            (region!.Ru, region.UzLatn, region.UzCyrl, region.Source));
        Assert.Equal("Чирчик", VacancyPlaces.Resolve(V("Торговый агент (Чирчик)", "Ташкент"), "Янгиюль · Зангиота · Назарбек · Килес", Places)!.Ru);
        Assert.Equal("Ташкент", VacancyPlaces.Resolve(V("Супервайзер", "Ташкент"), "Ташкент город", Places)!.Ru);
    }

    [Fact]
    public void City_is_taken_as_written_and_the_description_only_without_a_city()
    {
        Assert.Equal(("Гузар", "city"), (VacancyPlaces.Resolve(V("Бухгалтер", "Гузар"), null, Places)!.Ru, VacancyPlaces.Resolve(V("Бухгалтер", "Гузар"), null, Places)!.Source));
        var text = VacancyPlaces.Resolve(V("Торговый агент", null, "Работа в Чирчике, офис в Ташкенте"), null, Places);
        Assert.Equal(("Чирчик, Ташкент", "text"), (text!.Ru, text.Source));
        Assert.Equal("Ташкент", VacancyPlaces.Resolve(V("Торговый агент", "Ташкент", "Работа в Чирчике"), null, Places)!.Ru);
        Assert.Null(VacancyPlaces.Resolve(V("Торговый агент"), null, Places));
    }

    [Fact]
    public void Region_names_the_place_in_the_candidates_language_and_in_the_qualification_question()
    {
        var region = VacancyPlaces.Resolve(V("Торговый агент (Чирчик)"), null, Places)!;
        Assert.Equal(("Чирчик", "Chirchiq", "Чирчиқ"), (region.Name(CandidateLang.Ru), region.Name(CandidateLang.UzLatn), region.Name(CandidateLang.UzCyrl)));
        Assert.Equal("Регион работы — Чирчик. Вам там удобно работать?", RecruiterTexts.QualificationAsk(CandidateLang.Ru, "region_ok", "Чирчик", "x"));
        Assert.Equal("Ish hududi — Chirchiq. Sizga u yerda ishlash qulaymi?", RecruiterTexts.QualificationAsk(CandidateLang.UzLatn, "region_ok", "Chirchiq", "x"));

        var agent = V("Торговый агент", "Ташкент");
        var items = QualificationRules.Items(agent, "Янгиюль, Зангиота");
        Assert.Contains("Янгиюль, Зангиота", items.Single(i => i.Key == "region_ok").Ask, StringComparison.Ordinal);
        Assert.Contains("Ташкент", QualificationRules.Items(agent).Single(i => i.Key == "region_ok").Ask, StringComparison.Ordinal);
    }
}

/// <summary>Регион ставки «Оргструктуры» доходит до AI-рекрутера: в данных вакансии для модели и в вопросе квалификации.</summary>
public class VacancyRegionDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private readonly HrHarness _hr = new(fixture, 9_960_000);

    [PostgresFact]
    public async Task Vacancy_opened_for_a_staffing_slot_tells_the_recruiter_its_region()
    {
        var (scope, db) = await _hr.StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        fixture.Clock.Now = new DateTimeOffset(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

        // Ставка: роль «Торговые агенты» внутри региона «Янгиюль · Зангиота» — регион ближайший сверху.
        var region = new HrOrgNode { Kind = HrOrgKinds.Region, Title = "Янгиюль · Зангиота", Positions = 4, Vacancies = 2 };
        var role = new HrOrgNode { Kind = HrOrgKinds.Role, Title = "Торговые агенты", ParentId = region.Id };
        db.HrOrgNodes.AddRange(region, role);
        var request = new HiringRequest { Position = "Торговый агент", DepartmentId = _hr.Sales, CreatedById = fixture.AdminId, OrgNodeId = role.Id,
            Status = HiringRequestStatus.Approved };
        db.HiringRequests.Add(request);
        await db.SaveChangesAsync();
        var vacancyId = await _hr.OpenVacancyAsync(sp, v =>
        {
            v.Title = "Торговый агент";
            v.City = "Ташкент";
            v.HiringRequestId = request.Id;
        });
        var vacancy = await db.Vacancies.AsNoTracking().SingleAsync(v => v.Id == vacancyId);

        var found = await sp.GetRequiredService<VacancyRegions>().ForAsync(vacancy, default);
        Assert.Equal(("Янгиюль, Зангиота", "request"), (found!.Ru, found.Source));

        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("Регион работы: Янгиюль, Зангиота — регион ставки в оргструктуре", StringComparison.Ordinal));
            Assert.Contains(m, x => x.Content.Contains("не придумывай районы", StringComparison.Ordinal));
            return $"{{\"action\":\"reply\",\"messages\":[{JsonSerializer.Serialize("Здравствуйте! Расскажите о себе.")}]}}";
        });
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{vacancy.Number}");

        var candidate = await HrHarness.CandidateAsync(db, chat);
        var application = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == vacancyId);
        var check = await sp.GetRequiredService<QualificationService>().CheckAsync(application.Id, default);
        Assert.Contains("Янгиюль, Зангиота", check.Lines.Single(l => l.Key == "region_ok").Ask, StringComparison.Ordinal);
    }
}
