using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Telegram;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Persistence;
using OneBase.Infrastructure.Telegram;
using OneBase.Infrastructure.Telegram.Reports;

namespace OneBase.AI.Tests;

/// <summary>
/// «Нет чата» у всех получателей: чаты аккаунта Telegram удаляются вместе с ним, а с ними — привязки получателей. «Вернуть чаты» находит тех
/// же людей и группы (PeerId) у аккаунта отправки по привязанным чатам и истории отправок; удаление аккаунта переносит привязки сам и не
/// оставляет получателей без чата молча; основной аккаунт автоотчётов не удаляется.
/// </summary>
public partial class TelegramReportDbTests
{
    [PostgresFact]
    public async Task Chats_deleted_with_the_account_come_back_from_delivery_history()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        // Получатели на старом аккаунте; вечерний отчёт ушёл всем (в истории — их люди и группы).
        var sv = await service.SaveRecipientAsync(null, Sv(s, [s.GroupChatId], "daily.evening"), true, s.AdminId, default);
        var otabek = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening"), true, s.AdminId, default);
        var bakhtiyor = await service.SaveRecipientAsync(null, Tp(61, s.OtherChatId, "daily.evening"), true, s.AdminId, default);
        var dilshod = await service.SaveRecipientAsync(null, Tp(62, s.PrivateChatId, "daily.evening"), true, s.AdminId, default);
        fixture.Clock.Now = Utc(s.Today, 16, 30);
        await service.SaveJobAsync("daily.evening", new ReportJobInput(true, "18:00", "Asia/Tashkent", EveryDay, null), s.AdminId, default);
        fixture.Clock.Now = Utc(s.Today, 18, 1);
        Assert.Equal(4, await Runner(sp).TickAsync(default));
        // РМ добавлен после отправки — ему отчёты ещё не уходили.
        var rm = await service.SaveRecipientAsync(null, new ReportRecipientInput(TelegramReportRoles.Rm, null, null, null, null, null, [s.AgentChatId], ["daily.evening"], true),
            true, s.AdminId, default);

        // Новый номер «Продажи 2» видит группу и Отабека; Бахтиёр есть, но писать нельзя; Азиза нет.
        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.Add(second);
        var group2 = new TelegramChat { AccountId = second.Id, PeerId = GroupPeer, Type = TelegramChatType.Group, Title = "Хоразм — продажи (2)" };
        var otabek2 = new TelegramChat { AccountId = second.Id, PeerId = AgentPeer, Type = TelegramChatType.Private, Title = "Отабек (2)", AccessHash = 21 };
        var bakhtiyor2 = new TelegramChat
        {
            AccountId = second.Id, PeerId = OtherPeer, Type = TelegramChatType.Private, Title = "Бахтиёр (2)", AccessHash = 23, CanSend = false,
            CannotSendReason = "чата больше нет в диалогах аккаунта",
        };
        db.TelegramChats.AddRange(group2, otabek2, bakhtiyor2);
        await db.SaveChangesAsync();
        fixture.Telegram.Sessions.Add(second.Id);
        await service.SaveSettingsAsync(new ReportSettingsInput(second.Id, null, null, null), s.AdminId, default);

        // Так было до защиты: старый аккаунт удалили — его чаты и все привязки получателей ушли каскадом.
        await db.TelegramChats.Where(c => c.AccountId == s.AccountId).ExecuteDeleteAsync();
        var lost = (await service.OverviewAsync(true, default)).Recipients;
        Assert.All(lost, r => Assert.Empty(r.Chats));
        Assert.All(lost, r => Assert.Equal(TelegramReportService.NoChatsLeft, r.Problem));

        // Сначала — что вернётся; привязки не меняются.
        var plan = await service.RestoreChatsAsync(apply: false, true, s.AdminId, default);
        Assert.False(plan.Applied);
        Assert.Equal((2, 3), (plan.Restored, plan.Unresolved));
        var items = plan.Items.ToDictionary(i => i.Id);
        Assert.Equal(["Хоразм — продажи (2)"], items[sv.Id].Chats);
        Assert.Equal(["Отабек (2)"], items[otabek.Id].Chats);
        Assert.Equal($"Писать нельзя: чата больше нет в диалогах аккаунта. {TelegramReportService.RestoreBlocked}", items[bakhtiyor.Id].Reason);
        Assert.Equal(TelegramReportService.RestoreUnseen, items[dilshod.Id].Reason);
        Assert.Equal(TelegramReportService.RestoreNoHistory, items[rm.Id].Reason);
        Assert.Empty(await db.TelegramReportSubscriptionChats.AsNoTracking().ToListAsync());

        // Вернуть: СВ и Отабек снова получают отчёт с нового номера; остальные — с причиной, привязать вручную.
        var done = await service.RestoreChatsAsync(apply: true, true, s.AdminId, default);
        Assert.Equal((true, 2, 3), (done.Applied, done.Restored, done.Unresolved));
        var after = (await service.OverviewAsync(true, default)).Recipients.ToDictionary(r => r.Id);
        Assert.Equal([group2.Id], after[sv.Id].Chats.Select(c => c.Id));
        Assert.Null(after[sv.Id].Problem);
        Assert.Equal([second.Id], Assert.Single(after[otabek.Id].Chats).Via);
        Assert.Empty(after[dilshod.Id].Chats);
        fixture.Telegram.Sent.Clear();
        var sent = await service.SendNowAsync(sv.Id, new ReportSendInput("daily.evening", true), true, s.AdminId, default);
        Assert.Equal("sent", Assert.Single(sent).Status);
        Assert.Equal((second.Id, GroupPeer), (fixture.Telegram.Sent[^1].Account, fixture.Telegram.Sent[^1].Peer.PeerId));

        // Повторно — возвращать уже некого из тех, кому уходит.
        var again = await service.RestoreChatsAsync(apply: false, true, s.AdminId, default);
        Assert.Equal((0, 3), (again.Restored, again.Unresolved));
        fixture.Clock.Now = null;
    }

    [PostgresFact]
    public async Task Restore_brings_back_the_old_chats_and_the_old_account()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        // Как было: отчёты уходили со старого номера в группу и Отабеку.
        var sv = await service.SaveRecipientAsync(null, Sv(s, [s.GroupChatId], "daily.evening"), true, s.AdminId, default);
        var otabek = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening"), true, s.AdminId, default);
        fixture.Clock.Now = Utc(s.Today, 16, 30);
        await service.SaveJobAsync("daily.evening", new ReportJobInput(true, "18:00", "Asia/Tashkent", EveryDay, null), s.AdminId, default);
        fixture.Clock.Now = Utc(s.Today, 18, 1);
        Assert.Equal(2, await Runner(sp).TickAsync(default));

        // Основным сделали новый номер, у которого этих переписок нет, а привязки к чатам старого сняли (так делала смена аккаунта до 18.12).
        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.Add(second);
        await db.SaveChangesAsync();
        fixture.Telegram.Sessions.Add(second.Id);
        await service.SaveSettingsAsync(new ReportSettingsInput(second.Id, null, null, null), s.AdminId, default);
        await db.TelegramReportSubscriptionChats.ExecuteDeleteAsync();
        db.ChangeTracker.Clear(); // как в новом запросе: снятые привязки не остаются в памяти контекста
        var oldName = await db.TelegramAccounts.AsNoTracking().Where(a => a.Id == s.AccountId).Select(a => a.Name).SingleAsync();

        // Старый номер отключён — вернётся, но с предупреждением.
        await db.TelegramAccounts.Where(a => a.Id == s.AccountId).ExecuteUpdateAsync(u => u.SetProperty(a => a.Status, TelegramAccountStatus.Disconnected));
        var offline = (await service.RestoreChatsAsync(apply: false, true, s.AdminId, default)).Items.Single(i => i.Id == sv.Id);
        Assert.Equal(["Хоразм — продажи"], offline.Chats);
        Assert.Contains("не подключён", offline.Reason);
        await db.TelegramAccounts.Where(a => a.Id == s.AccountId).ExecuteUpdateAsync(u => u.SetProperty(a => a.Status, TelegramAccountStatus.Connected));

        var plan = await service.RestoreChatsAsync(apply: false, true, s.AdminId, default);
        Assert.Equal((2, 0), (plan.Restored, plan.Unresolved));
        Assert.All(plan.Items, i => Assert.Equal([oldName], i.Accounts));
        Assert.Equal(["Отабек"], plan.Items.Single(i => i.Id == otabek.Id).Chats);

        // Вернуть: те самые чаты, отправка — со старого номера («Отправлять через»), отчёт уходит.
        await service.RestoreChatsAsync(apply: true, true, s.AdminId, default);
        var after = (await service.OverviewAsync(true, default)).Recipients.ToDictionary(r => r.Id);
        Assert.Equal([s.GroupChatId], after[sv.Id].Chats.Select(c => c.Id));
        Assert.Equal([s.AccountId], after[sv.Id].AccountIds);
        Assert.Equal([s.AgentChatId], after[otabek.Id].Chats.Select(c => c.Id));
        Assert.All(after.Values, r => Assert.Null(r.Problem));
        fixture.Telegram.Sent.Clear();
        Assert.Equal("sent", Assert.Single(await service.SendNowAsync(otabek.Id, new ReportSendInput("daily.evening", true), true, s.AdminId, default)).Status);
        Assert.Equal((s.AccountId, AgentPeer), (fixture.Telegram.Sent[^1].Account, fixture.Telegram.Sent[^1].Peer.PeerId));
        fixture.Clock.Now = null;
    }

    [PostgresFact]
    public async Task Deleting_an_account_moves_recipient_chats_or_refuses()
    {
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<TelegramReportService>();
        var accounts = sp.GetRequiredService<TelegramAccountService>();
        var db = sp.GetRequiredService<OneBaseDbContext>();

        var sv = await service.SaveRecipientAsync(null, Sv(s, [s.GroupChatId], "daily.evening"), true, s.AdminId, default);
        var otabek = await service.SaveRecipientAsync(null, Tp(63, s.AgentChatId, "daily.evening"), true, s.AdminId, default);
        var second = new TelegramAccount { Name = "Продажи 2", Status = TelegramAccountStatus.Connected, CreatedById = s.AdminId };
        db.TelegramAccounts.Add(second);
        var group2 = new TelegramChat { AccountId = second.Id, PeerId = GroupPeer, Type = TelegramChatType.Group, Title = "Хоразм — продажи (2)" };
        db.TelegramChats.Add(group2);
        await db.SaveChangesAsync();
        fixture.Telegram.Sessions.Add(second.Id);

        // Основной аккаунт автоотчётов — не удаляется, пока не выбран другой.
        var main = await Assert.ThrowsAsync<TelegramException>(() => accounts.DeleteAccountAsync(s.AccountId, s.AdminId, default));
        Assert.Equal(TelegramAccountService.ReportsMainAccount, main.Message);

        // Основной — второй номер, но Отабека он не видит: удаление остановлено, привязки на месте.
        await service.SaveSettingsAsync(new ReportSettingsInput(second.Id, null, null, null), s.AdminId, default);
        var stranded = await Assert.ThrowsAsync<TelegramException>(() => accounts.DeleteAccountAsync(s.AccountId, s.AdminId, default));
        Assert.Contains("1 останутся без чата", stranded.Message);
        Assert.Equal(2, await db.TelegramReportSubscriptionChats.AsNoTracking().CountAsync());
        Assert.True(await db.TelegramAccounts.AnyAsync(a => a.Id == s.AccountId));

        // Второй номер написал Отабеку — удаление переносит обе привязки на его чаты, отчёты уходят.
        var otabek2 = new TelegramChat { AccountId = second.Id, PeerId = AgentPeer, Type = TelegramChatType.Private, Title = "Отабек (2)", AccessHash = 21 };
        db.TelegramChats.Add(otabek2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await accounts.DeleteAccountAsync(s.AccountId, s.AdminId, default);
        var after = (await service.OverviewAsync(true, default)).Recipients.ToDictionary(r => r.Id);
        Assert.Equal([group2.Id], after[sv.Id].Chats.Select(c => c.Id));
        Assert.Equal([otabek2.Id], after[otabek.Id].Chats.Select(c => c.Id));
        Assert.All(after.Values, r => Assert.Null(r.Problem));
    }

    [PostgresFact]
    public async Task Empty_dialog_list_does_not_mark_every_chat_gone()
    {
        // Сбой ответа Telegram (пустой список при известных чатах) не делает «писать нельзя» всем чатам разом; обычная синхронизация — делает
        // пропавшим.
        var s = await SeedAsync();
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var gateway = fixture.Telegram;
        gateway.Dialogs.Clear();

        Assert.Equal(0, await TelegramChatSync.SyncAsync(db, gateway, s.AccountId, DateTimeOffset.UtcNow, default));
        var untouched = await db.TelegramChats.AsNoTracking().Where(c => c.AccountId == s.AccountId).ToDictionaryAsync(c => c.PeerId);
        Assert.All(new[] { GroupPeer, PrivatePeer, AgentPeer, OtherPeer }, peer => Assert.True(untouched[peer].CanSend));

        gateway.Dialogs.Add(new TelegramDialog(new TelegramPeerRef(PrivatePeer, TelegramChatType.Private, false, 1), "Азиз", null, true, null));
        Assert.Equal(1, await TelegramChatSync.SyncAsync(db, gateway, s.AccountId, DateTimeOffset.UtcNow, default));
        var chats = await db.TelegramChats.AsNoTracking().Where(c => c.AccountId == s.AccountId).ToDictionaryAsync(c => c.PeerId);
        Assert.True(chats[PrivatePeer].CanSend);
        Assert.Equal((false, "чата больше нет в диалогах аккаунта"), (chats[AgentPeer].CanSend, chats[AgentPeer].CannotSendReason));
        gateway.Dialogs.Clear();
    }
}
