using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using OneBase.Infrastructure.Telegram.Reports;

namespace OneBase.AI.Tests;

/// <summary>
/// Запуск, который никому не ушёл, говорит почему: отчёт не отмечен ни одному включённому получателю (так было с еженедельным PDF — шаблон
/// «по роли» его не отмечал) или получатели с отчётом есть, но их чатов не видит аккаунт отправки, — а не общее «Нет получателей».
/// </summary>
public partial class TelegramReportDbTests
{
    [PostgresFact]
    public async Task Run_without_deliveries_tells_why_nobody_got_it()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        // ТП 61 отмечен только «ТП без заказов» 18:00; «Дневной план» 18:00 не отмечен никому.
        await service.SaveRecipientAsync(null, Tp(61, s.OtherChatId, "no-orders.evening"), true, s.AdminId, default);
        fixture.Clock.Now = Utc(s.Today, 16, 30);
        await service.SaveJobAsync("daily.evening", new ReportJobInput(true, "18:00", "Asia/Tashkent", EveryDay, null), s.AdminId, default);
        await service.SaveJobAsync("no-orders.evening", new ReportJobInput(true, "18:00", "Asia/Tashkent", EveryDay, null), s.AdminId, default);

        // Основной аккаунт сменили на второй, который чата ТП не видит: строка не ставится в очередь.
        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.Add(second);
        await db.SaveChangesAsync();
        fixture.Telegram.Sessions.Add(second.Id);
        await service.SaveSettingsAsync(new ReportSettingsInput(second.Id, null, null, null), s.AdminId, default);

        fixture.Clock.Now = Utc(s.Today, 18, 1);
        Assert.Equal(0, await Runner(sp).TickAsync(default));
        var runs = await db.TelegramReportRuns.AsNoTracking().Where(r => r.Period == s.Today).ToDictionaryAsync(r => r.Job);
        Assert.Equal(("done", 0, TelegramReportRunner.NoSubscribers), (runs["daily.evening"].Status, runs["daily.evening"].Planned, runs["daily.evening"].Error));
        Assert.Equal(("done", 0, TelegramReportRunner.NoVisibleChat), (runs["no-orders.evening"].Status, runs["no-orders.evening"].Planned, runs["no-orders.evening"].Error));
        Assert.Empty(fixture.Telegram.Sent);

        // Причина — по роли запуска: отчёт отмечен, но роль его не получает (как ТП и «итог команды» СВ) — «не отмечен».
        Assert.Equal(TelegramReportRunner.NoSubscribers, TelegramReportRunner.NoTargets("incentive.team", [("tp", ["incentive.team"])]));
        Assert.Equal(TelegramReportRunner.NoVisibleChat, TelegramReportRunner.NoTargets("weekly-pdf.monday", [("tp", ["weekly-pdf.monday"])]));
    }
}
