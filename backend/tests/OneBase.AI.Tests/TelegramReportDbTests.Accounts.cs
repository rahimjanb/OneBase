using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using OneBase.Infrastructure.Telegram;
using OneBase.Infrastructure.Telegram.Reports;

namespace OneBase.AI.Tests;

/// <summary>
/// «Отправлять через»: получатель выбирает галочками аккаунты Telegram продаж — отчёт уходит с каждого в те же чаты (тот же PeerId в
/// диалогах этого аккаунта). Чат, которого аккаунт не видит, — «Требуют внимания» и не ставится в очередь; аккаунт HR выбрать нельзя;
/// смена основного аккаунта чаты получателей не стирает; тест и повтор идут с аккаунта своего чата.
/// </summary>
public partial class TelegramReportDbTests
{
    [PostgresFact]
    public async Task Recipient_sends_through_every_checked_account_to_the_same_chats()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        // Второй аккаунт продаж видит группу и Азиза, но не Отабека; аккаунт HR — не для продаж.
        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        var hr = new TelegramAccount { Name = "HR", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.AddRange(second, hr);
        db.TelegramAccountDepartments.Add(new TelegramAccountDepartment { AccountId = hr.Id, Department = TelegramDepartments.Hr, IsDefault = true });
        var secondGroup = new TelegramChat { AccountId = second.Id, PeerId = GroupPeer, Type = TelegramChatType.Group, Title = "Хоразм — продажи" };
        var secondPrivate = new TelegramChat { AccountId = second.Id, PeerId = PrivatePeer, Type = TelegramChatType.Private, Title = "Азиз", AccessHash = 11 };
        var hrChat = new TelegramChat { AccountId = hr.Id, PeerId = PrivatePeer, Type = TelegramChatType.Private, Title = "Азиз (HR)", AccessHash = 12 };
        db.TelegramChats.AddRange(secondGroup, secondPrivate, hrChat);
        await db.SaveChangesAsync();
        fixture.Telegram.Sessions.Add(second.Id);
        fixture.Telegram.Sessions.Add(hr.Id);

        // Обзор: «Чаты» — только основного аккаунта (как раньше), чаты второго — отдельно; HR нет ни в аккаунтах, ни в чатах.
        var overview = await service.OverviewAsync(canUseSales: true, default);
        Assert.Contains(overview.Accounts, a => a.Id == second.Id);
        Assert.DoesNotContain(overview.Accounts, a => a.Id == hr.Id);
        Assert.All(overview.Chats, c => Assert.Equal(s.AccountId, c.AccountId));
        Assert.Contains(overview.OtherChats!, c => c.Id == secondGroup.Id && c.AccountId == second.Id);
        Assert.DoesNotContain(overview.OtherChats!, c => c.AccountId == hr.Id);

        // Проверки на сервере: аккаунт не для продаж или неизвестный — нельзя; только второй аккаунт и чат, которого он не видит, — нельзя.
        var both = new[] { s.AccountId, second.Id };
        var input = Sv(s, [s.GroupChatId, s.PrivateChatId], "daily.evening") with { AccountIds = both };
        await Assert.ThrowsAsync<ReportValidationException>(() => service.SaveRecipientAsync(null, input with { AccountIds = [hr.Id] }, true, s.AdminId, default));
        await Assert.ThrowsAsync<ReportValidationException>(() => service.SaveRecipientAsync(null, input with { AccountIds = [Guid.NewGuid()] }, true, s.AdminId, default));
        await Assert.ThrowsAsync<ReportValidationException>(() => service.SaveRecipientAsync(null, input with { ChatIds = [hrChat.Id] }, true, s.AdminId, default));
        var unseen = await Assert.ThrowsAsync<ReportValidationException>(
            () => service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening") with { AccountIds = [second.Id] }, true, s.AdminId, default));
        Assert.Contains("не видит чат «Отабек»", unseen.Message);

        var sv = await service.SaveRecipientAsync(null, input, true, s.AdminId, default);
        Assert.Equal(both, sv.AccountIds);
        Assert.Equal(both, sv.SendAccounts);
        Assert.Null(sv.Problem);
        Assert.All(sv.Chats, c => Assert.Equal(both.Order(), c.Via!.Order()));

        // ТП: Отабека видит только основной аккаунт — сохраняется, но «Требуют внимания» с причиной.
        var tp = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening") with { AccountIds = both }, true, s.AdminId, default);
        Assert.Equal(ReportAccounts.Unseen("Продажи 2", "Отабек"), tp.Problem);
        Assert.Equal([s.AccountId], Assert.Single(tp.Chats).Via);

        // Пусто или только основной — «как раньше»; null при сохранении выбор не стирает.
        var kept = await service.SaveRecipientAsync(sv.Id, input with { AccountIds = null }, true, s.AdminId, default);
        Assert.Equal(both, kept.AccountIds);
        var onlyMain = await service.SaveRecipientAsync(null, Tp(61, s.OtherChatId, "daily.evening") with { AccountIds = [s.AccountId] }, true, s.AdminId, default);
        Assert.Empty(onlyMain.AccountIds!);
        Assert.Equal([s.AccountId], onlyMain.SendAccounts);

        // По расписанию: СВ — в группу и Азизу с обоих аккаунтов, ТП 63 — только с основного (второй его не видит), ТП 61 — с основного.
        fixture.Clock.Now = Utc(s.Today, 16, 30);
        await service.SaveJobAsync("daily.evening", new ReportJobInput(true, "18:00", "Asia/Tashkent", EveryDay, null), s.AdminId, default);
        var runner = Runner(sp);
        fixture.Clock.Now = Utc(s.Today, 18, 1);
        Assert.Equal(6, await runner.TickAsync(default));
        Assert.Equal(0, await runner.TickAsync(default));
        Assert.Equal(
            new[] { (s.AccountId, GroupPeer), (s.AccountId, PrivatePeer), (s.AccountId, AgentPeer), (s.AccountId, OtherPeer), (second.Id, GroupPeer), (second.Id, PrivatePeer) }.Order(),
            fixture.Telegram.Sent.Select(m => (m.Account, m.Peer.PeerId)).Order());
        var scheduled = await db.TelegramReportDeliveries.AsNoTracking().Where(d => d.Report == "daily.evening" && d.AccountId == second.Id).ToListAsync();
        Assert.Equal(new Guid?[] { secondGroup.Id, secondPrivate.Id }.Order(), scheduled.Select(d => d.ChatId).Order());

        // «Отправить сейчас» ТП 63: с основного — ушло, со второго — «пропущено» с причиной.
        var now = await service.SendNowAsync(tp.Id, new ReportSendInput("daily.evening", true), true, s.AdminId, default);
        Assert.Equal(["sent", "skipped"], now.Select(r => r.Status).Order());
        Assert.Equal(ReportAccounts.Unseen("Продажи 2", "Отабек"), now.Single(r => r.Status == "skipped").Error);

        // Ошибка в группе — повтор идёт с аккаунта своей строки.
        fixture.Telegram.Sent.Clear();
        fixture.Telegram.Fail = (peer, _) => peer.PeerId == GroupPeer ? new TelegramException("USER_IS_BLOCKED", TelegramErrorKind.Permanent) : null;
        var failed = (await service.SendNowAsync(sv.Id, new ReportSendInput("daily.evening", true), true, s.AdminId, default)).Where(r => r.Status == "failed").ToList();
        Assert.Equal(2, failed.Count);
        fixture.Telegram.Fail = null;
        var secondFailed = await db.TelegramReportDeliveries.AsNoTracking()
            .SingleAsync(d => failed.Select(f => f.DeliveryId).Contains(d.Id) && d.AccountId == second.Id);
        Assert.Equal("sent", (await service.RetryAsync(secondFailed.Id, force: false, true, s.AdminId, default)).Status);
        Assert.Equal((second.Id, GroupPeer), (fixture.Telegram.Sent[^1].Account, fixture.Telegram.Sent[^1].Peer.PeerId));

        // Тест — с аккаунта выбранного чата.
        var preview = new ReportPreviewInput("daily.evening", null, null, null, null, null, sv.Id, null, null, null);
        Assert.Equal("sent", (await service.TestAsync(new ReportTestInput(preview, secondPrivate.Id), true, s.AdminId, default)).Status);
        Assert.Equal((second.Id, PrivatePeer), (fixture.Telegram.Sent[^1].Account, fixture.Telegram.Sent[^1].Peer.PeerId));
        await Assert.ThrowsAsync<ReportValidationException>(() => service.TestAsync(new ReportTestInput(preview, hrChat.Id), true, s.AdminId, default));

        // Смена основного аккаунта чаты не стирает: получатели без своих галочек идут со второго, где он их видит.
        await service.SaveSettingsAsync(new ReportSettingsInput(second.Id, null, null, null), s.AdminId, default);
        var recipients = (await service.OverviewAsync(true, default)).Recipients;
        var moved = recipients.Single(r => r.Id == onlyMain.Id);
        Assert.Equal([s.OtherChatId], moved.Chats.Select(c => c.Id));
        Assert.Equal([second.Id], moved.SendAccounts);
        Assert.Equal(ReportAccounts.Unseen("Продажи 2", "Бахтиёр"), moved.Problem);
        Assert.Equal(both, recipients.Single(r => r.Id == sv.Id).SendAccounts);
        Assert.Null(recipients.Single(r => r.Id == sv.Id).Problem);
        await service.SaveSettingsAsync(new ReportSettingsInput(s.AccountId, null, null, null), s.AdminId, default);
        Assert.Null((await service.OverviewAsync(true, default)).Recipients.Single(r => r.Id == onlyMain.Id).Problem);
        fixture.Clock.Now = null;
    }

    [PostgresFact]
    public async Task Account_given_to_hr_or_deleted_does_not_block_saving_a_recipient()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        var third = new TelegramAccount { Name = "Продажи 3", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.AddRange(second, third);
        var secondPrivate = new TelegramChat { AccountId = second.Id, PeerId = PrivatePeer, Type = TelegramChatType.Private, Title = "Азиз", AccessHash = 11 };
        db.TelegramChats.Add(secondPrivate);
        await db.SaveChangesAsync();

        // СВ: группа основного аккаунта и личный чат Азиза у второго, отправка с обоих.
        var input = Sv(s, [s.GroupChatId, secondPrivate.Id], "daily.evening") with { AccountIds = [s.AccountId, second.Id] };
        var sv = await service.SaveRecipientAsync(null, input, true, s.AdminId, default);
        Assert.Equal([s.AccountId, second.Id], sv.SendAccounts);

        // Второй номер отдали HR: у получателя — причина; сохранение того же ввода не падает — аккаунт и его чат отбрасываются.
        db.TelegramAccountDepartments.Add(new TelegramAccountDepartment { AccountId = second.Id, Department = TelegramDepartments.Hr, IsDefault = true });
        await db.SaveChangesAsync();
        Assert.Contains("не для продаж", (await service.OverviewAsync(true, default)).Recipients.Single(r => r.Id == sv.Id).Problem);
        var saved = await service.SaveRecipientAsync(sv.Id, input, true, s.AdminId, default);
        Assert.Empty(saved.AccountIds!);
        Assert.Equal([s.GroupChatId], saved.Chats.Select(c => c.Id));
        Assert.Null(saved.Problem);
        // Новый (не сохранённый раньше) аккаунт не для продаж — по-прежнему отказ.
        await Assert.ThrowsAsync<ReportValidationException>(() => service.SaveRecipientAsync(sv.Id, input, true, s.AdminId, default));

        // Удалённый аккаунт убирается из «Отправлять через».
        var tp = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening") with { AccountIds = [s.AccountId, third.Id] }, true, s.AdminId, default);
        Assert.Equal(ReportAccounts.Unseen("Продажи 3", "Отабек"), tp.Problem);
        await sp.GetRequiredService<TelegramAccountService>().DeleteAccountAsync(third.Id, s.AdminId, default);
        var after = (await service.OverviewAsync(true, default)).Recipients.Single(r => r.Id == tp.Id);
        Assert.Equal([s.AccountId], after.SendAccounts);
        Assert.Null(after.Problem);
    }
}
