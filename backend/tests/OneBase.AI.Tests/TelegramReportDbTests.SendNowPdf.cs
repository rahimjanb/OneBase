using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Sales;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Weekly;
using OneBase.Domain.Sales;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using OneBase.Infrastructure.Telegram.Reports;

namespace OneBase.AI.Tests;

/// <summary>
/// «Отправить сейчас» еженедельного PDF супервайзеру, РМ и ТП (28.12: в окне кнопки PDF-запуска не было — отправить вручную было нельзя):
/// уходит сразу документами за прошлую неделю, без включённого запуска; повтор в тот же день — только с подтверждением; при неполных данных
/// и «только при полных данных» — «пропущено» с причиной, а по подтверждению «всё равно» — уходит с пометкой в подписи.
/// </summary>
public partial class TelegramReportDbTests
{
    [PostgresFact]
    public async Task Send_now_delivers_weekly_pdf_to_supervisor_rm_and_agent_and_incomplete_data_only_on_confirm()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();
        await db.TelegramWeeklyPdfSettings.ExecuteDeleteAsync();

        // Команда отчётной недели — по заказам и визитам в её субботу (как в плановом тесте: в первые дни месяца это прошлый месяц).
        var saturday = WeeklyReportMath.ScheduledThrough(s.Today);
        var orderId = 800_000_108L;
        foreach (var (rep, market) in new[] { (61L, 1101L), (62L, 1103L), (63L, 1101L) })
        {
            db.LinkoOrders.Add(new LinkoOrder
            {
                Id = orderId, CreatedAt = saturday.ToDateTime(new TimeOnly(11, 0)), CreatedDate = saturday, AcceptedAt = saturday.ToDateTime(new TimeOnly(11, 0)),
                AcceptedDate = saturday, Status = "delivered", MarketId = market, BranchId = 5, BranchName = "Хоразм", AgentId = rep, TotalPrice = 1_000_000, TotalWeight = 30,
            });
            db.LinkoOrderLines.Add(new LinkoOrderLine { Id = orderId, OrderId = orderId, ProductId = 100, Amount = 30, Price = 1_000_000m / 30, TotalPrice = 1_000_000, TotalWeight = 30 });
            orderId++;
        }

        if (saturday.Month != s.Today.Month)
        {
            db.LinkoVisits.AddRange(
                new LinkoVisit { Id = 700_109, UserId = 62, MarketId = 1103, Day = saturday, Date = saturday.ToDateTime(new TimeOnly(10, 0)), IsInPlan = true, Status = "done" },
                new LinkoVisit { Id = 700_110, UserId = 63, MarketId = 1101, Day = saturday, Date = saturday.ToDateTime(new TimeOnly(11, 0)), IsInPlan = true, Status = "done" });
        }

        await db.SaveChangesAsync();
        sp.GetRequiredService<SalesCacheSignal>().InvalidateHistory();
        var pdf = (await service.OverviewAsync(true, default)).WeeklyPdf;
        await service.SaveWeeklyPdfAsync(new WeeklyPdfSettingsInput(false, true, pdf.Defaults), s.AdminId, default);

        // Получатели с PDF-запуском; сам запуск выключен — кнопка от этого не зависит.
        var sv = await service.SaveRecipientAsync(null, Sv(s, [s.GroupChatId], "weekly-pdf.monday"), true, s.AdminId, default);
        var tp = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "weekly-pdf.monday"), true, s.AdminId, default);
        var rm = await service.SaveRecipientAsync(null,
            new ReportRecipientInput(TelegramReportRoles.Rm, null, null, null, null, null, [s.PrivateChatId], ["weekly-pdf.monday"], true), true, s.AdminId, default);
        Assert.False((await service.OverviewAsync(true, default)).Jobs.Single(j => j.Code == "weekly-pdf.monday").Enabled);

        async Task<IReadOnlyList<TelegramFile>> SendAsync(Guid recipient, long peer)
        {
            var before = fixture.Telegram.Sent.Count;
            var result = Assert.Single(await service.SendNowAsync(recipient, new ReportSendInput("weekly-pdf.monday", false), true, s.AdminId, default));
            Assert.True(result.Status == "sent", $"{result.Status}: {result.Error}");
            var message = Assert.Single(fixture.Telegram.Sent.Skip(before)).Message;
            Assert.Equal(peer, fixture.Telegram.Sent[^1].Peer.PeerId);
            Assert.All(message.Files, f => Assert.Equal(("%PDF", false), (System.Text.Encoding.ASCII.GetString(f.Content, 0, 4), f.Photo)));
            return message.Files;
        }

        // СВ — отчёт команды и карточки ТП, РМ — отчёт по области, ТП — только своя карточка.
        var svFiles = await SendAsync(sv.Id, GroupPeer);
        Assert.Equal(2, svFiles.Count);
        Assert.Contains(svFiles, f => f.FileName.StartsWith("weekly-cards-", StringComparison.Ordinal));
        Assert.Single(await SendAsync(rm.Id, PrivatePeer));
        Assert.StartsWith("weekly-cards-", Assert.Single(await SendAsync(tp.Id, AgentPeer)).FileName, StringComparison.Ordinal);
        var rows = await db.TelegramReportDeliveries.AsNoTracking().Where(d => d.Report == "weekly-pdf.monday").ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, d => Assert.Equal(("sent", "manual", WeeklyPdfService.StageSent), (d.Status, d.Trigger, d.Stage)));

        // Повтор в тот же день — только явно.
        await Assert.ThrowsAsync<ReportConflictException>(() => service.SendNowAsync(tp.Id, new ReportSendInput("weekly-pdf.monday", false), true, s.AdminId, default));

        // «Только при полных данных», заказов Linko нет: без подтверждения — «пропущено» с причиной, по ней окно спрашивает «отправить всё равно».
        await service.SaveWeeklyPdfAsync(new WeeklyPdfSettingsInput(true, true, pdf.Defaults), s.AdminId, default);
        await db.LinkoSyncStates.Where(x => x.Entity == "orders").ExecuteDeleteAsync();
        var sentBefore = fixture.Telegram.Sent.Count;
        var skipped = Assert.Single(await service.SendNowAsync(tp.Id, new ReportSendInput("weekly-pdf.monday", true), true, s.AdminId, default));
        Assert.Equal("skipped", skipped.Status);
        Assert.StartsWith(WeeklyPdfService.IncompletePrefix, skipped.Error);
        Assert.Equal(sentBefore, fixture.Telegram.Sent.Count);

        var anyway = Assert.Single(await service.SendNowAsync(tp.Id, new ReportSendInput("weekly-pdf.monday", true, AllowIncomplete: true), true, s.AdminId, default));
        Assert.True(anyway.Status == "sent", $"{anyway.Status}: {anyway.Error}");
        var message = fixture.Telegram.Sent[^1];
        Assert.Equal(AgentPeer, message.Peer.PeerId);
        Assert.Contains("неполные", message.Message.Text);
        Assert.Single(message.Message.Files);

        // Подтверждение хранится у строки: сбой связи при отправке «всё равно» — автоповтор тоже уходит, а не «пропущено».
        fixture.Telegram.Fail = (peer, _) => peer.PeerId == AgentPeer ? new TelegramException("Нет связи с Telegram: IOException", TelegramErrorKind.Transient) : null;
        var retried = Assert.Single(await service.SendNowAsync(tp.Id, new ReportSendInput("weekly-pdf.monday", true, AllowIncomplete: true), true, s.AdminId, default));
        Assert.Equal("pending", retried.Status);
        Assert.Contains(WeeklyPdfService.IncompleteConfirmed, (await db.TelegramReportDeliveries.AsNoTracking().SingleAsync(d => d.Id == retried.DeliveryId)).Log);
        fixture.Telegram.Fail = null;
        fixture.Clock.Now = (await db.TelegramReportDeliveries.AsNoTracking().SingleAsync(d => d.Id == retried.DeliveryId)).NextAttemptAt!.Value.AddMinutes(1);
        await Runner(sp).TickAsync(default);
        var after = await db.TelegramReportDeliveries.AsNoTracking().SingleAsync(d => d.Id == retried.DeliveryId);
        Assert.True(after.Status == "sent", $"{after.Status}: {after.Error}");

        // Автоотправка флаг не видит: по расписанию при неполных данных по-прежнему пропуск (проверяется в плановом тесте выше).
        await db.TelegramWeeklyPdfSettings.ExecuteDeleteAsync();
    }
}
