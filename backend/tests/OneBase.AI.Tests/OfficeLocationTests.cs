using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.AI.Recruitment;
using OneBase.Application.Agents;
using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.AI;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>
/// Локация офиса: кандидат спрашивает, где офис, — AI-рекрутер отвечает адресом, под ответом ссылка на офис в картах, следом точка на карте
/// (карточка места Telegram); приглашение на собеседование в офис — тоже со ссылкой и точкой, подтверждение записи и напоминание — со ссылкой.
/// Точка и ссылка — из общих настроек подбора или своя точка у вакансии; у вакансии другой адрес без своей точки — офис не шлём.
/// Модель — подставная, Telegram — подставной.
/// </summary>
public class OfficeLocationTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private const string Office = "г. Ташкент, Алмазарский район, ул. Олтинсой, 72";
    private const double Lat = 41.354745, Lon = 69.238811;
    private const string Point = "41.354745, 69.238811";

    // Офис компании: ссылка «Поделиться» из Яндекс Карт и точка из неё (ул. Олтинсой, 72).
    private const string MapUrl = "https://yandex.uz/maps/-/CXTeYDKN";
    private const double OfficeLat = 41.361023, OfficeLon = 69.239582;
    private const string Link = "📍 Локация офиса: " + MapUrl;

    private readonly HrHarness _hr = new(fixture, 9900);

    private static string Reply(string text, bool location = false) =>
        $"{{\"action\":\"reply\",\"messages\":[{JsonSerializer.Serialize(text)}]{(location ? ",\"office_location\":true" : string.Empty)}}}";

    private async Task<(IServiceScope Scope, OneBaseDbContext Db)> StartAsync()
    {
        var (scope, db) = await _hr.StartAsync();
        fixture.Clock.Now = new DateTimeOffset(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);
        return (scope, db);
    }

    private Task<AiSettingsView> OfficeAsync(IServiceProvider sp, string? address, string? location, string? mapUrl = null) =>
        sp.GetRequiredService<RecruitmentAutomation>().SaveAiSettingsAsync(_hr.Hr,
            new AiSettingsInput("09:00", "18:00", 45, "1,2,3,4,5", false, true, true, address, location, mapUrl), default);

    private async Task<int> VacancyAsync(IServiceProvider sp, string title, string city)
    {
        var service = sp.GetRequiredService<RecruitmentService>();
        var v = await service.CreateVacancyAsync(_hr.Hr, new VacancyInput(title, _hr.Sales, $"{title}: работа с клиентами", null, null, 6_000_000, 8_000_000, city,
            "full", 1, null), default);
        await service.SetVacancyStatusAsync(_hr.Hr, v.Id, VacancyStatus.Open, default);
        return (await sp.GetRequiredService<OneBaseDbContext>().Vacancies.AsNoTracking().SingleAsync(x => x.Id == v.Id)).Number;
    }

    private async Task<HrHarness.Chat> ApplyAsync(int number)
    {
        var chat = _hr.NewChat();
        fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Расскажите о себе."));
        await _hr.SayAsync(chat, $"Здравствуйте, я по вакансии #V{number}");
        await FlushAsync();
        return chat;
    }

    /// <summary>Отправить очередь: точка стоит на миллисекунды позже частей ответа (уходит после текста) — часы теста сдвигаются на секунду.</summary>
    private async Task FlushAsync()
    {
        fixture.Clock.Now = fixture.Clock.GetUtcNow().AddSeconds(1);
        await _hr.SendQueuedAsync();
    }

    private List<TelegramOutgoing> Sent(HrHarness.Chat chat) =>
        fixture.Telegram.Sent.Where(s => s.Peer.PeerId == chat.Peer.PeerId).Select(s => s.Message).ToList();

    // ---------- Сквозной сценарий ----------

    [PostgresFact]
    public async Task Asking_where_the_office_is_sends_the_address_and_then_a_Telegram_location()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var view = await OfficeAsync(sp, Office, "https://www.google.com/maps/place/Office/@41.35,69.23,17z/data=!3m1!4b1!4m6!3m5!8m2!3d41.354745!4d69.238811", MapUrl);
        Assert.Equal((Office, "41.354745, 69.238811", MapUrl), (view.OfficeAddress, view.OfficeLocation, view.OfficeMapUrl));

        var chat = await ApplyAsync(await VacancyAsync(sp, "Торговый агент", "Ташкент"));
        fixture.Gateway.Script.Enqueue(m =>
        {
            // Модель знает адрес офиса и что точку отправит система.
            Assert.Contains(m, x => x.Content.Contains($"Офис: {Office}.", StringComparison.Ordinal) && x.Content.Contains("office_location: true", StringComparison.Ordinal));
            return Reply($"Наш офис: {Office}. Отправляю локацию.", location: true);
        });
        await _hr.SayAsync(chat, "А где находится ваш офис?");
        await FlushAsync();

        // Ответ, под ним — ссылка из настроек (в том же сообщении), следом — точка.
        var sent = Sent(chat);
        Assert.Equal($"Наш офис: {Office}. Отправляю локацию.\n{Link}", sent[^2].Text);
        Assert.Null(sent[^2].Location);
        Assert.Null(sent[^1].Text); // точка — отдельным сообщением, без текста
        Assert.Equal(new TelegramLocation(Lat, Lon, "Офис", Office), sent[^1].Location);

        // В истории переписки — строка с адресом и ссылкой на карту; AI-рекрутер увидит её в следующем ходе.
        var line = $"📍 Офис — {Office} · [на карте](https://maps.google.com/?q=41.354745,69.238811)";
        var history = await db.TelegramConversationMessages.AsNoTracking().Where(m => m.PeerId == chat.Peer.PeerId).OrderBy(m => m.SentAt).ToListAsync();
        Assert.Equal((line, "ai"), (history[^1].Text, history[^1].Author));

        // Эхо карточки места из Telegram (исходящее с тем же ID) — без второй строки в истории.
        var row = await db.TelegramOutgoingMessages.AsNoTracking().SingleAsync(m => m.PeerId == chat.Peer.PeerId && m.LocationLatitude != null);
        await IncomingAsync(chat, int.Parse(row.MessageIds!), outgoing: true, new TelegramLocation(Lat, Lon, "Офис", Office));
        Assert.Equal(1, await db.TelegramConversationMessages.CountAsync(m => m.PeerId == chat.Peer.PeerId && m.Text == line));

        // В следующем ходе модель видит отправленную локацию в переписке.
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("📍 Офис", StringComparison.Ordinal));
            return Reply("Пожалуйста! Сколько лет Вы работали торговым агентом?");
        });
        await _hr.SayAsync(chat, "Спасибо");
        await FlushAsync();
        Assert.Null(Sent(chat)[^1].Location);
    }

    [PostgresFact]
    public async Task The_rule_sends_the_location_even_if_the_model_forgot_the_flag_and_only_once_per_answer()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        await OfficeAsync(sp, Office, Point);
        var chat = await ApplyAsync(await VacancyAsync(sp, "Торговый агент", "Ташкент"));

        var before = Sent(chat).Count;
        fixture.Gateway.Script.Enqueue(_ => """{"action":"reply","messages":["Конечно! Ждём Вас в офисе."]}""");
        await _hr.SayAsync(chat, "Скиньте, пожалуйста, локацию");
        await FlushAsync();

        var sent = Sent(chat);
        Assert.Equal(2, sent.Count - before); // ответ и одна точка
        // Ссылки в настройках нет — ссылка на точку (Google Карты).
        Assert.Equal("Конечно! Ждём Вас в офисе.\n📍 Локация офиса: https://maps.google.com/?q=41.354745,69.238811", sent[^2].Text);
        Assert.Equal(new TelegramLocation(Lat, Lon, "Офис", Office), sent[^1].Location);

        // Точка связана с ответом AI: та же запись журнала, отправлена сразу за текстом.
        var rows = await db.TelegramOutgoingMessages.AsNoTracking().Where(m => m.PeerId == chat.Peer.PeerId).OrderBy(m => m.NextAttemptAt).ToListAsync();
        Assert.Equal((rows[^2].RelatedId, "ai", "reply"), (rows[^1].RelatedId, rows[^1].Author, rows[^1].Kind));

        // Кандидат сам прислал свою геопозицию — модель видит её в переписке, но это не вопрос об офисе: точку офиса в ответ не шлём.
        before = Sent(chat).Count;
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("📍 Локация · [на карте](https://maps.google.com/?q=41.311,69.279)", StringComparison.Ordinal));
            return Reply("Спасибо! Вы живёте недалеко от офиса.");
        });
        await IncomingAsync(chat, ++chat.Next, outgoing: false, new TelegramLocation(41.311, 69.279));
        await FlushAsync();
        Assert.Equal(1, Sent(chat).Count - before);
        Assert.Null(Sent(chat)[^1].Location);
    }

    [PostgresFact]
    public async Task No_point_no_location_and_a_vacancy_with_another_address_gets_its_own_point_only()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;

        // Точки нет — только адрес текстом; модель знает, что отправить локацию нельзя.
        await OfficeAsync(sp, Office, null);
        var tashkent = await VacancyAsync(sp, "Торговый агент", "Ташкент");
        var chat = await ApplyAsync(tashkent);
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("Точки на карте в OneBase нет", StringComparison.Ordinal));
            return Reply($"Наш офис: {Office}.", location: true);
        });
        await _hr.SayAsync(chat, "Где ваш офис?");
        await FlushAsync();
        Assert.DoesNotContain(Sent(chat), s => s.Location is not null);

        // Филиал: у вакансии свой адрес без точки — точку офиса в Ташкенте не шлём.
        await OfficeAsync(sp, null, Point);
        var samarkand = await VacancyAsync(sp, "Торговый агент", "Самарканд");
        var samarkandId = await db.Vacancies.AsNoTracking().Where(v => v.Number == samarkand).Select(v => v.Id).SingleAsync();
        var interviews = sp.GetRequiredService<InterviewService>();
        InterviewSettingsInput Settings(string? location) => new(null, null, null, null, null, null, null, null, null, "office", "Самарканд, ул. Регистан, 1", null,
            null, null, null, location);
        await interviews.SaveSettingsAsync(_hr.Hr, samarkandId, Settings(null), default);
        var branch = await ApplyAsync(samarkand);
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("Офис: Самарканд, ул. Регистан, 1. Точки на карте в OneBase нет", StringComparison.Ordinal));
            return Reply("Собеседование: Самарканд, ул. Регистан, 1.", location: true);
        });
        await _hr.SayAsync(branch, "Где будет собеседование?");
        await FlushAsync();
        Assert.DoesNotContain(Sent(branch), s => s.Location is not null);

        // Своя точка филиала (ссылка Яндекс Карт: долгота, широта) — её и шлём; у ташкентской вакансии — точка офиса.
        var view = await interviews.SaveSettingsAsync(_hr.Hr, samarkandId, Settings("https://yandex.uz/maps/10334/samarkand/?ll=66.975%2C39.6547&z=17"), default);
        Assert.Equal(("39.6547, 66.975", "Самарканд, ул. Регистан, 1", "39.6547, 66.975"), (view.Location, view.EffectiveAddress, view.EffectiveLocation));
        fixture.Gateway.Script.Enqueue(_ => Reply("Отправляю локацию.", location: true));
        await _hr.SayAsync(branch, "Скиньте локацию");
        await FlushAsync();
        Assert.Equal(new TelegramLocation(39.6547, 66.975, "Офис", "Самарканд, ул. Регистан, 1"), Sent(branch)[^1].Location);

        fixture.Gateway.Script.Enqueue(_ => Reply("Вот наш офис.", location: true));
        await _hr.SayAsync(chat, "А локацию можно?");
        await FlushAsync();
        Assert.Equal(new TelegramLocation(Lat, Lon, "Офис", Office), Sent(chat)[^1].Location);

        // null — точку не менять; пусто — убрать.
        view = await interviews.SaveSettingsAsync(_hr.Hr, samarkandId, Settings(null), default);
        Assert.Equal("39.6547, 66.975", view.Location);
        view = await interviews.SaveSettingsAsync(_hr.Hr, samarkandId, Settings(""), default);
        Assert.Null(view.Location);
    }

    [PostgresFact]
    public async Task Settings_take_coordinates_or_full_map_links_and_reject_short_links()
    {
        var (scope, _) = await StartAsync();
        using var __ = scope;
        var sp = scope.ServiceProvider;
        var view = await OfficeAsync(sp, $"  {Office}  ", "https://2gis.uz/tashkent/geo/70030076179437470/69.238811,41.354745");
        Assert.Equal((Office, "41.354745, 69.238811"), (view.OfficeAddress, view.OfficeLocation));

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => OfficeAsync(sp, Office, "https://maps.app.goo.gl/AbCdEf123"));
        Assert.Equal(MapPoints.Hint, error.Message);

        view = await OfficeAsync(sp, null, null); // не менять
        Assert.Equal((Office, "41.354745, 69.238811"), (view.OfficeAddress, view.OfficeLocation));
        view = await OfficeAsync(sp, "", "");
        Assert.Equal((null, null), (view.OfficeAddress, view.OfficeLocation));

        // Ссылка на офис в картах — любая https, короткая тоже (её получит кандидат как есть); не https или с пробелами — ошибка.
        view = await OfficeAsync(sp, Office, null, $"  {MapUrl}  ");
        Assert.Equal((MapUrl, (string?)null), (view.OfficeMapUrl, view.OfficeLocation)); // из короткой ссылки точку не взять
        await Assert.ThrowsAsync<FieldValidationException>(() => OfficeAsync(sp, null, null, "http://yandex.uz/maps/-/CXTeYDKN"));
        await Assert.ThrowsAsync<FieldValidationException>(() => OfficeAsync(sp, null, null, "yandex.uz/maps/-/CXTeYDKN"));
        await Assert.ThrowsAsync<FieldValidationException>(() => OfficeAsync(sp, null, null, "https://yandex.uz/maps/-/CX TeYDKN"));
        view = await OfficeAsync(sp, null, null, null); // не менять
        Assert.Equal(MapUrl, view.OfficeMapUrl);

        // Полная ссылка, а точки нет — точка из ссылки; точка уже есть — не трогаем.
        const string full = "https://yandex.uz/maps/10335/tashkent/house/oltinsoy_ko_chasi_72/YkAYdARpTE0FQFprfX93cHxhZw==/?ll=69.239582%2C41.361023&z=17.5";
        view = await OfficeAsync(sp, null, null, full);
        Assert.Equal((full, "41.361023, 69.239582"), (view.OfficeMapUrl, view.OfficeLocation));
        view = await OfficeAsync(sp, null, Point, MapUrl);
        view = await OfficeAsync(sp, null, null, full);
        Assert.Equal(Point, view.OfficeLocation);
        view = await OfficeAsync(sp, null, null, "");
        Assert.Equal(((string?)null, Point), (view.OfficeMapUrl, view.OfficeLocation));
    }

    // ---------- Приглашение на собеседование ----------

    /// <summary>Офис компании (адрес, точка, ссылка) и вакансия водителя с собеседованиями в офисе (адрес вакансии не задан — офис компании).</summary>
    private async Task<(Guid Vacancy, int Number)> OfficeInterviewsAsync(IServiceProvider sp, string? address = null)
    {
        await OfficeAsync(sp, Office, $"{OfficeLat.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {OfficeLon.ToString(System.Globalization.CultureInfo.InvariantCulture)}", MapUrl);
        var number = await VacancyAsync(sp, "Водитель-экспедитор", "Ташкент");
        var id = await sp.GetRequiredService<OneBaseDbContext>().Vacancies.AsNoTracking().Where(v => v.Number == number).Select(v => v.Id).SingleAsync();
        await sp.GetRequiredService<InterviewService>().SaveSettingsAsync(_hr.Hr, id, new InterviewSettingsInput(fixture.AdminId, [], 30, "1,2,3,4,5", "09:00", "18:00",
            null, 1, 14, "office", address, null, null, null, null), default);
        return (id, number);
    }

    [PostgresFact]
    public async Task The_ai_invitation_has_no_address_and_the_booking_brings_the_address_the_map_link_and_the_location()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (_, number) = await OfficeInterviewsAsync(sp);
        var chat = await ApplyAsync(number);

        // Квалификация пройдена — модель приглашает: время ещё не согласовано — ни адреса, ни ссылки, ни точки офиса.
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("адрес и карту сам не присылай: их система отправит в подтверждении записи", StringComparison.Ordinal));
            return "{\"action\":\"propose_interview\",\"messages\":[\"Вы нам подходите!\"]," + HrHarness.QualifiedFacts + "}";
        });
        await _hr.SayAsync(chat, "Всё рассказал");
        await FlushAsync();
        var sent = Sent(chat);
        Assert.Equal($"Вы нам подходите! {RecruiterTexts.AskTime(CandidateLang.Ru)}", sent[^1].Text);
        Assert.DoesNotContain(sent, m => m.Location is not null || m.Text.Contains(MapUrl, StringComparison.Ordinal) || m.Text.Contains(Office, StringComparison.Ordinal));

        // Кандидат называет время — запись (без модели); только теперь — дата, время, адрес, ссылка и следом точка офиса.
        var before = Sent(chat).Count;
        await _hr.SayAsync(chat, "Завтра в 10:00 удобно");
        await FlushAsync();
        sent = Sent(chat);
        Assert.Equal(2, sent.Count - before);
        Assert.Contains("собеседование назначено на 17.11 10:00", sent[^2].Text);
        Assert.Contains($"адрес: {Office}", sent[^2].Text);
        Assert.EndsWith($"\n\n{Link}", sent[^2].Text);
        Assert.Equal(new TelegramLocation(OfficeLat, OfficeLon, "Офис", Office), sent[^1].Location);

        // Напоминание за сутки — тоже со ссылкой.
        fixture.Clock.Now = new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await sp.GetRequiredService<InterviewService>().RemindAsync(default));
        Assert.EndsWith(Link, (await HrHarness.SentAsync(db, chat))[^1]);
    }

    [PostgresFact]
    public async Task The_hr_invitation_with_time_options_carries_the_link_and_the_location_but_not_for_another_address()
    {
        var (scope, db) = await StartAsync();
        using var _ = scope;
        var sp = scope.ServiceProvider;
        var (vacancy, number) = await OfficeInterviewsAsync(sp, "Олтинсой 72"); // адрес вакансии — тот же офис
        var chat = await ApplyAsync(number);
        var candidate = await HrHarness.CandidateAsync(db, chat);
        var app = await db.CandidateApplications.AsNoTracking().SingleAsync(a => a.CandidateId == candidate.Id && a.VacancyId == vacancy);

        var (_, slots) = await sp.GetRequiredService<InterviewService>().InviteAsync(app.Id, fixture.AdminId, default);
        Assert.NotEmpty(slots);
        await FlushAsync();
        var sent = Sent(chat);
        Assert.Contains("1) ", sent[^2].Text);
        Assert.EndsWith($"\n\n{Link}", sent[^2].Text);
        Assert.Equal(new TelegramLocation(OfficeLat, OfficeLon, "Офис", "Олтинсой 72"), sent[^1].Location);
        var rows = await db.TelegramOutgoingMessages.AsNoTracking().Where(m => m.PeerId == chat.Peer.PeerId).OrderBy(m => m.NextAttemptAt).ToListAsync();
        Assert.Equal(("interview", "user"), (rows[^1].Kind, rows[^1].Author));

        // Собеседование не в офисе (онлайн) — ни ссылки, ни точки.
        var online = await db.Interviews.SingleAsync(i => i.ApplicationId == app.Id);
        online.Format = "online";
        Assert.Null(await sp.GetRequiredService<InterviewService>().PlaceAsync(online, default));
        // HR вписал собеседованию другой адрес — тоже без ссылки офиса.
        online.Format = "office";
        online.Location = "Самарканд, ул. Регистан, 1";
        Assert.Null(await sp.GetRequiredService<InterviewService>().PlaceAsync(online, default));
        online.Location = null;
        Assert.Equal(MapUrl, (await sp.GetRequiredService<InterviewService>().PlaceAsync(online, default))?.MapUrl);
    }

    private async Task IncomingAsync(HrHarness.Chat chat, int messageId, bool outgoing, TelegramLocation location)
    {
        var m = new TelegramIncoming(chat.Account, chat.Peer, "Кандидат", messageId, outgoing ? 777_000_555 : chat.User, null, "Кандидат Тестов", string.Empty,
            fixture.Clock.GetUtcNow(), outgoing, false, Location: location);
        using var scope = fixture.Services.CreateScope();
        var route = await scope.ServiceProvider.GetRequiredService<TelegramMessageRouter>().RouteAsync(m, default);
        await scope.ServiceProvider.GetServices<ITelegramDepartmentHandler>().Single(h => h.Department == "hr").HandleAsync(m, route, default);
        await HrHarness.TurnsAsync(fixture);
    }

    // ---------- Правила ----------

    [Theory]
    [InlineData("41.354745, 69.238811", 41.354745, 69.238811)]
    [InlineData("41.354745 69.238811", 41.354745, 69.238811)]
    [InlineData("41.354745° N, 69.238811° E", 41.354745, 69.238811)]
    [InlineData("41,354745, 69,238811", 41.354745, 69.238811)]
    [InlineData("41,354745 69,238811", 41.354745, 69.238811)]
    [InlineData("41,354745; 69,238811", 41.354745, 69.238811)]
    [InlineData("https://www.google.com/maps/place/X/@41.3,69.2,17z/data=!3m1!4b1!4m6!3m5!8m2!3d41.354745!4d69.238811", 41.354745, 69.238811)]
    [InlineData("https://www.google.com/maps/@41.354745,69.238811,17z", 41.354745, 69.238811)]
    [InlineData("https://maps.google.com/?q=41.354745,69.238811", 41.354745, 69.238811)]
    [InlineData("https://www.google.com/maps/search/?api=1&query=41.354745%2C69.238811", 41.354745, 69.238811)]
    [InlineData("https://yandex.uz/maps/10335/tashkent/?ll=69.238811%2C41.354745&z=17", 41.354745, 69.238811)]
    [InlineData("https://yandex.uz/maps/?pt=69.238811,41.354745&z=17&l=map", 41.354745, 69.238811)]
    [InlineData("https://yandex.ru/maps/?whatshere%5Bpoint%5D=69.238811%2C41.354745&whatshere%5Bzoom%5D=17", 41.354745, 69.238811)]
    [InlineData("https://2gis.uz/tashkent/geo/70030076179437470/69.238811,41.354745", 41.354745, 69.238811)]
    [InlineData("https://2gis.uz/tashkent?m=69.238811%2C41.354745%2F17", 41.354745, 69.238811)]
    [InlineData("https://www.openstreetmap.org/?mlat=41.354745&mlon=69.238811#map=17/41.35/69.23", 41.354745, 69.238811)]
    [InlineData("https://www.openstreetmap.org/#map=17/41.354745/69.238811", 41.354745, 69.238811)]
    [InlineData("https://yandex.uz/maps/10335/tashkent/house/oltinsoy_ko_chasi_72/YkAYdARpTE0FQFprfX93cHxhZw==/?ll=69.239582%2C41.361023&z=17.5&utm_source=share", 41.361023,
        69.239582)]
    public void Map_points_are_read_from_coordinates_and_full_map_links(string input, double lat, double lon) =>
        Assert.Equal((lat, lon), MapPoints.Parse(input));

    [Theory]
    [InlineData("https://maps.app.goo.gl/AbCdEf123")]
    [InlineData("https://yandex.uz/maps/-/CDqZaB~2")]
    [InlineData(MapUrl)]
    [InlineData("Олтинсой 72")]
    [InlineData("")]
    [InlineData("100, 200")]
    [InlineData("0, 0")]
    public void Short_links_addresses_and_impossible_coordinates_are_not_points(string input) => Assert.Null(MapPoints.Parse(input));

    [Fact]
    public void A_sent_location_is_written_to_the_history_as_an_address_with_a_map_link()
    {
        Assert.Equal("📍 Офис — ул. Олтинсой, 72 · [на карте](https://maps.google.com/?q=41.354745,69.238811)",
            MapPoints.Describe(new TelegramLocation(Lat, Lon, "Офис", "ул. Олтинсой, 72")));
        Assert.Equal("📍 Локация · [на карте](https://maps.google.com/?q=41.3,69.2)", MapPoints.Describe(new TelegramLocation(41.3, 69.2)));
    }

    [Theory]
    [InlineData("Где находится ваш офис?")]
    [InlineData("А где вы находитесь?")]
    [InlineData("Скиньте локацию")]
    [InlineData("Отправьте, пожалуйста, геолокацию")]
    [InlineData("Адрес?")]
    [InlineData("Какой у вас адрес?")]
    [InlineData("Подскажите адрес офиса")]
    [InlineData("Как к вам добраться?")]
    [InlineData("Где будет собеседование?")]
    [InlineData("Офис где?")]
    [InlineData("Ofis qayerda?")]
    [InlineData("Lokatsiya tashlab bering")]
    [InlineData("Manzilni yuboring")]
    [InlineData("Qayerda joylashgansiz?")]
    [InlineData("Qanday borsa bo'ladi?")]
    [InlineData("Офис манзили қаерда?")]
    [InlineData("Қаердасиз?")]
    [InlineData("Локацияни ташлаб юборинг")]
    public void Questions_about_the_office_location_are_recognized(string text) => Assert.True(OfficeLocationRules.Asks(text));

    [Theory]
    [InlineData("Здравствуйте, я по вакансии торгового агента")]
    [InlineData("Скину свою локацию")]
    [InlineData("Отправлю свою геолокацию")]
    [InlineData("Мой адрес Юнусабад 5, подойдёт?")]
    [InlineData("Где будет работа, по каким точкам?")]
    [InlineData("У меня 3 года опыта, работал в Чиланзаре")]
    [InlineData("Men 25 yoshdaman")]
    [InlineData("📍 Локация · [на карте](https://maps.google.com/?q=41.3,69.2)")]
    [InlineData("")]
    public void Other_messages_are_not_questions_about_the_office(string text) => Assert.False(OfficeLocationRules.Asks(text));

    [Theory]
    [InlineData("Олтинсой 72", true)]
    [InlineData("ул. Олтинсой, 72", true)]
    [InlineData("Ташкент, Олтинсой, д. 72", true)]
    [InlineData("олтинсой 2", false)]
    [InlineData("Самарканд, ул. Регистан, 1", false)]
    [InlineData("Ташкент", false)]
    public void A_vacancy_address_is_the_office_when_its_words_and_house_number_match(string address, bool same) =>
        Assert.Equal(same, InterviewService.SameAddress(address, Office));

    [Fact]
    public void The_office_point_is_used_only_where_the_interview_is_at_the_office_address()
    {
        var settings = new RecruitmentSettings { OfficeAddress = Office, OfficeLatitude = Lat, OfficeLongitude = Lon, OfficeMapUrl = MapUrl };
        Assert.Equal(new OfficeLocation(Office, Lat, Lon, MapUrl), InterviewService.Place(null, settings));
        Assert.Equal(new OfficeLocation("Олтинсой 72", Lat, Lon, MapUrl), InterviewService.Place(new VacancyInterviewSettings { Address = "Олтинсой 72" }, settings));
        Assert.Equal(new OfficeLocation("Самарканд, Регистан 1", null, null),
            InterviewService.Place(new VacancyInterviewSettings { Address = "Самарканд, Регистан 1" }, settings));
        Assert.Equal(new OfficeLocation("Самарканд, Регистан 1", 39.65, 66.97, "https://maps.google.com/?q=39.65,66.97"),
            InterviewService.Place(new VacancyInterviewSettings { Address = "Самарканд, Регистан 1", Latitude = 39.65, Longitude = 66.97 }, settings));

        // Ссылки в настройках нет — ссылка на точку офиса; нет и точки — без ссылки.
        settings.OfficeMapUrl = null;
        Assert.Equal("https://maps.google.com/?q=41.354745,69.238811", InterviewService.Place(null, settings).MapUrl);
        Assert.Null(InterviewService.Place(null, new RecruitmentSettings { OfficeAddress = Office }).MapUrl);
    }

    [Fact]
    public void The_map_link_goes_under_the_answer_whole_even_when_the_answer_is_long()
    {
        var agent = new DialogAgent { Department = "hr", Kind = "recruiter", Name = "AI-рекрутер", SplitMessages = true, MaxReplyChars = 300 };
        var line = RecruiterTexts.OfficeLink(CandidateLang.Ru, MapUrl);
        Assert.Equal(Link, line);

        // Длинный ответ модели: укорачивается заранее, ссылка — целиком под последним сообщением и переживает лимит при отправке.
        var longText = string.Join(" ", Enumerable.Repeat("Наш офис находится в Алмазарском районе.", 12));
        var parts = RecruiterAgent.WithMapLink([longText, "Ждём Вас!"], line, MapUrl, template: false, agent);
        var delivered = DialogAgentRules.Parts(parts, agent.SplitMessages, agent.MaxReplyChars);
        Assert.EndsWith($"\n{Link}", delivered[^1]);
        Assert.True(delivered.Sum(p => p.Length) <= agent.MaxReplyChars);

        // Одним сообщением — то же; короткий ответ — без изменений, ссылка новой строкой.
        agent.SplitMessages = false;
        delivered = DialogAgentRules.Parts(RecruiterAgent.WithMapLink([longText], line, MapUrl, false, agent), false, agent.MaxReplyChars);
        Assert.EndsWith($"\n{Link}", Assert.Single(delivered));
        Assert.Equal([$"Ждём Вас!\n{Link}"], RecruiterAgent.WithMapLink(["Ждём Вас!"], line, MapUrl, false, agent));

        // Готовый текст OneBase — ссылка через пустую строку; ссылка уже есть — как есть.
        Assert.Equal(["Первое", $"Второе\n\n{Link}"], RecruiterAgent.WithMapLink(["Первое", "Второе"], line, MapUrl, template: true, agent));
        Assert.Equal([$"Вот ссылка: {MapUrl}"], RecruiterAgent.WithMapLink([$"Вот ссылка: {MapUrl}"], line, MapUrl, false, agent));
        Assert.Equal("Текст", RecruiterTexts.WithMap(CandidateLang.Ru, "Текст", null));
        Assert.Equal("Текст\n\n📍 Ofis lokatsiyasi: " + MapUrl, RecruiterTexts.WithMap(CandidateLang.UzLatn, "Текст", MapUrl));
    }

    [Fact]
    public void The_model_flag_is_read_from_the_answer()
    {
        Assert.True(RecruiterAgent.Parse("""{"action":"reply","messages":["Вот адрес"],"office_location":true}""")!.OfficeLocation);
        Assert.True(RecruiterAgent.Parse("""{"action":"reply","messages":["Вот адрес"],"office_location":"true"}""")!.OfficeLocation);
        Assert.False(RecruiterAgent.Parse("""{"action":"reply","messages":["Здравствуйте"],"office_location":false}""")!.OfficeLocation);
        Assert.False(RecruiterAgent.Parse("""{"action":"reply","messages":["Здравствуйте"]}""")!.OfficeLocation);
        Assert.Contains("office_location: true", RecruiterAgent.OfficeSection(new OfficeLocation(Office, Lat, Lon)), StringComparison.Ordinal);
        Assert.Contains("ссылку на офис в картах", RecruiterAgent.OfficeSection(new OfficeLocation(Office, null, null, MapUrl)), StringComparison.Ordinal);
        Assert.Contains("Точки на карте в OneBase нет", RecruiterAgent.OfficeSection(new OfficeLocation(Office, null, null)), StringComparison.Ordinal);
        Assert.Contains("не придумывай", RecruiterAgent.OfficeSection(null), StringComparison.Ordinal);
    }
}
