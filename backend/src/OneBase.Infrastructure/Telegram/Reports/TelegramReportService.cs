using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OneBase.Application.Abstractions;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Telegram.Reports;
using OneBase.Application.Telegram.Routing;
using OneBase.Application.Telegram.Weekly;
using OneBase.Domain.Audit;
using OneBase.Domain.Sales;
using OneBase.Domain.Telegram;

namespace OneBase.Infrastructure.Telegram.Reports;

/// <summary>
/// «Настройки → Telegram → Автоматические отчёты»: аккаунт, язык, порог «без закупа», обновление Linko перед отправкой; расписания 13
/// запусков шести отчётов (включаются отдельно — сохранение ничего не отправляет); получатели «роль → область → чаты → отчёты»;
/// предпросмотр, тест (только в выбранный чат), ручная отправка и повтор неудачных; история отправок и запусков. Иерархия — реальные данные
/// раздела «Продажи»; реальные цифры — только тому, у кого есть право на продажи (sales.read).
/// </summary>
public sealed class TelegramReportService(
    IAppDbContext db,
    TelegramReportSender sender,
    ReportEngine engine,
    IReportRenderer renderer,
    IAuditLogger audit,
    IConfiguration config,
    TimeProvider clock,
    DailyPlanService dailyPlans,
    WeeklyReportOptions weeklyDefaults,
    WeeklyPdfService weeklyPdf)
{
    private static readonly string[] Languages = ["ru", "uz", "uz-Cyrl"];
    private const int PageSize = 50;

    private const string NoSales = "Нет права на данные продаж (sales.read) — отчёты на реальных данных недоступны.";

    // ---------- Обзор ----------

    public async Task<ReportOverview> OverviewAsync(bool canUseSales, CancellationToken ct)
    {
        var settings = await SettingsAsync(ct);
        // Аккаунты продаж: номер, отданный другому подразделению (HR), автоотчётам не предлагается.
        var accounts = await SalesAccountsAsync(ct);
        var (teams, directions) = canUseSales ? await engine.StructureAsync(Today(), ct) : ([], []);
        var regions = teams.Select(r => new ReportRegionOption(r.Id, r.Name, r.DirectionId, r.Manager, r.SupervisorName,
                r.Supervisors.Select(s => new ReportPersonOption(s.Id, s.Name)).ToList(), r.Agents.Select(a => new ReportPersonOption(a.Id, a.Name)).ToList()))
            .ToList();
        var directionOptions = directions.Select(d => new ReportDirectionOption(d.Id, d.Name, d.Manager, teams.Count(t => t.DirectionId == d.Id))).ToList();
        var rmUsers = canUseSales ? await ReportScopes.RmUsersAsync(db, ct) : [];
        var rmOptions = rmUsers.Select(u => new ReportRmUserOption(u.Id, u.Name, u.RegionIds,
            teams.Where(t => u.RegionIds.Contains(t.Id)).SelectMany(t => t.Agents).Select(a => a.Id).Distinct().Count())).ToList();
        var (chats, otherChats) = await AccountChatsAsync(settings.AccountId, accounts, ct);
        var recipients = await RecipientsAsync(settings.AccountId, accounts, teams, directions, rmUsers, [.. chats, .. otherChats], ct);
        var since = clock.GetUtcNow().AddDays(-7);
        var statuses = await db.TelegramReportDeliveries.AsNoTracking().Where(d => d.CreatedAt >= since && d.Report != null).GroupBy(d => d.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var skipped = await db.TelegramReportDeliveries.AsNoTracking().Where(d => d.CreatedAt >= since && d.Report != null && d.Status == TelegramReportSender.Skipped)
            .GroupBy(d => d.Error).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var metrics = new ReportMetrics(statuses.GetValueOrDefault(TelegramReportSender.Sent), statuses.GetValueOrDefault(TelegramReportSender.Failed),
            statuses.GetValueOrDefault(TelegramReportSender.Skipped), statuses.GetValueOrDefault(TelegramReportSender.Unknown),
            statuses.GetValueOrDefault(TelegramReportSender.Pending) + statuses.GetValueOrDefault(TelegramReportSender.Sending),
            ReportSkipReasons.Count(skipped.Select(x => (x.Key, x.Count))));
        var sync = await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "orders" || s.Entity == "visits").Select(s => new { s.Entity, s.LastSuccessAt })
            .ToListAsync(ct);
        return new ReportOverview(SettingsView(settings), accounts, await JobsAsync(recipients, ct), recipients, directionOptions, regions, chats, canUseSales,
            WTelegramGateway.Enabled(config), metrics, WeeklyPdfView(await db.TelegramWeeklyPdfSettings.AsNoTracking().FirstOrDefaultAsync(ct)),
            new ReportFreshness(sync.FirstOrDefault(s => s.Entity == "orders")?.LastSuccessAt, sync.FirstOrDefault(s => s.Entity == "visits")?.LastSuccessAt), rmOptions,
            otherChats);
    }

    /// <summary>Аккаунты продаж (номер, отданный другому подразделению, автоотчётам не предлагается) — по дате подключения.</summary>
    private Task<List<ReportAccountOption>> SalesAccountsAsync(CancellationToken ct) =>
        db.AccountsServing(TelegramDepartments.Sales).AsNoTracking().OrderBy(a => a.CreatedAt)
            .Select(a => new ReportAccountOption(a.Id, a.Name, a.Status.ToString(), a.Username)).ToListAsync(ct);

    /// <summary>Чаты основного аккаунта и чаты остальных аккаунтов продаж (для галочек «Отправлять через»).</summary>
    private async Task<(List<ReportChatOption> Main, List<ReportChatOption> Others)> AccountChatsAsync(Guid? main, IReadOnlyList<ReportAccountOption> accounts,
        CancellationToken ct)
    {
        var mainChats = main is { } account ? await ChatsAsync(account, ct) : [];
        var others = new List<ReportChatOption>();
        foreach (var other in accounts.Where(a => a.Id != main))
        {
            others.AddRange(await ChatsAsync(other.Id, ct));
        }

        return (mainChats, others);
    }

    /// <summary>Получатели так, как их видит список, — с чатами всех аккаунтов продаж.</summary>
    private async Task<List<ReportRecipientView>> RecipientViewsAsync(Guid? main, IReadOnlyList<ReportRegionTeam> teams, IReadOnlyList<ReportDirection> directions,
        IReadOnlyList<ReportRmUser> rmUsers, CancellationToken ct)
    {
        var accounts = await SalesAccountsAsync(ct);
        var (chats, others) = await AccountChatsAsync(main, accounts, ct);
        return await RecipientsAsync(main, accounts, teams, directions, rmUsers, [.. chats, .. others], ct);
    }

    private WeeklyPdfSettingsView WeeklyPdfView(TelegramWeeklyPdfSettings? s) =>
        new(s?.RequireCompleteData ?? true, s?.SvTpCards ?? true, Formulas(weeklyDefaults.With(s)), Formulas(weeklyDefaults), s?.UpdatedAt, s?.IncludeMoney ?? true);

    private static WeeklyPdfFormulas Formulas(WeeklyReportOptions o) =>
        new(o.GoalAkbFactor, o.GoalPromoFactor, o.GoalPromoMin, o.ReturnShare15To30, o.ReturnShare30Plus, o.SleepFromDays, o.SleepDays, o.DeficitDays);

    private async Task<TelegramReportSettings> SettingsAsync(CancellationToken ct) =>
        await db.TelegramReportSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new TelegramReportSettings();

    private static ReportSettingsView SettingsView(TelegramReportSettings s) => new(s.AccountId, s.Language, s.NoPurchaseDays, s.RefreshBeforeSend, s.UpdatedAt);

    private async Task<List<ReportJobView>> JobsAsync(IReadOnlyList<ReportRecipientView> recipients, CancellationToken ct)
    {
        var stored = await db.TelegramReportJobs.AsNoTracking().ToDictionaryAsync(j => j.Code, ct);
        var codes = ReportCatalog.Jobs.Select(j => j.Code).ToArray();
        var lastRuns = (await db.TelegramReportRuns.AsNoTracking().Where(r => codes.Contains(r.Job)).OrderByDescending(r => r.StartedAt).Take(200).ToListAsync(ct))
            .GroupBy(r => r.Job).ToDictionary(g => g.Key, g => g.First());
        var now = clock.GetUtcNow();
        return ReportCatalog.Jobs.Select(info =>
        {
            var job = stored.GetValueOrDefault(info.Code) ?? ReportCatalog.Default(info);
            var run = lastRuns.GetValueOrDefault(info.Code);
            return new ReportJobView(info.Code, ReportCatalog.Key(info.Report), ReportCatalog.Title(info.Report), info.Slot, ReportCatalog.SlotTitle(info.Report, info.Slot), info.Roles,
                job.Enabled, job.Time.ToString("HH:mm"), job.TimeZone, ReportSchedules.IsoDays(job.Days), job.CatchUpMinutes, ReportSchedules.Next(job, now),
                run is null ? null : new ReportRunBrief(run.Id, run.Period, run.StartedAt, run.FinishedAt, run.Status, run.Planned, run.Sent, run.Failed, run.Skipped, run.Error),
                recipients.Count(r => r.Enabled && r.Reports.Contains(info.Code)), job.UpdatedAt, info.MonthEnd, info.MonthStart);
        }).ToList();
    }

    /// <summary>Чаты аккаунта: личные и группы; каналы — только где аккаунт может публиковать. LinkedUser — чей Telegram подтверждён кодом.</summary>
    private async Task<List<ReportChatOption>> ChatsAsync(Guid accountId, CancellationToken ct)
    {
        var chats = await db.TelegramChats.AsNoTracking()
            .Where(c => c.AccountId == accountId && (c.Type != TelegramChatType.Channel || c.CanSend))
            .OrderBy(c => c.Type).ThenBy(c => c.Title)
            .ToListAsync(ct);
        var linked = await (from p in db.TelegramUserPermissions.AsNoTracking()
                            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                            where p.AccountId == accountId && p.TelegramUserId != null && p.VerifiedAt != null
                            select new { p.TelegramUserId, u.FullName, UserId = u.Id })
            .ToListAsync(ct);
        var byPeer = linked.GroupBy(x => x.TelegramUserId!.Value).ToDictionary(g => g.Key, g => g.First());
        return chats.Select(c => (Chat: c, User: c.Type == TelegramChatType.Private ? byPeer.GetValueOrDefault(c.PeerId) : null))
            .Select(x => new ReportChatOption(x.Chat.Id, x.Chat.Title, x.Chat.Type.ToString(), x.Chat.Username, x.Chat.PeerId, x.Chat.CanSend, x.Chat.CannotSendReason,
                x.User?.FullName, x.User?.UserId, x.Chat.AccountId))
            .ToList();
    }

    private async Task<List<ReportRecipientView>> RecipientsAsync(Guid? main, IReadOnlyList<ReportAccountOption> salesAccounts, IReadOnlyList<ReportRegionTeam> teams,
        IReadOnlyList<ReportDirection> directions, IReadOnlyList<ReportRmUser> rmUsers, IReadOnlyList<ReportChatOption> accountChats, CancellationToken ct)
    {
        var rows = await db.TelegramReportSubscriptions.AsNoTracking().Include(s => s.Chats).OrderBy(s => s.Role).ThenBy(s => s.CreatedAt).ToListAsync(ct);
        var chatIds = rows.SelectMany(r => r.Chats.Select(c => c.ChatId)).Distinct().ToArray();
        var chats = await db.TelegramChats.AsNoTracking().Where(c => chatIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var linkedByChat = accountChats.Where(c => c.LinkedUser is not null).ToDictionary(c => c.Id, c => c.LinkedUser);
        // Те же люди и группы в диалогах аккаунтов продаж — куда уйдёт отчёт с каждого аккаунта получателя.
        var accountNames = salesAccounts.ToDictionary(a => a.Id, a => a.Name);
        var salesIds = accountNames.Keys.ToArray();
        var peers = chats.Values.Select(c => c.PeerId).Distinct().ToArray();
        var known = peers.Length == 0 ? []
            : await db.TelegramChats.AsNoTracking().Where(c => salesIds.Contains(c.AccountId) && peers.Contains(c.PeerId)).ToListAsync(ct);
        var regionIds = rows.Where(r => r.RegionId != null).Select(r => r.RegionId!.Value).Distinct().ToArray();
        var regionNames = await db.SalesRegions.AsNoTracking().Where(r => regionIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        // РМ-пользователь, потерявший роль, — в строке всё равно по имени (область не строится, причина — в Problem).
        var userIds = rows.Where(r => r.UserId != null).Select(r => r.UserId!.Value).Distinct().ToArray();
        var userNames = userIds.Length == 0 ? [] : await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var last = await db.TelegramReportDeliveries.AsNoTracking()
            .Where(d => d.SubscriptionId != null && ids.Contains(d.SubscriptionId.Value) && d.Report != null)
            .OrderByDescending(d => d.CreatedAt)
            .Take(800)
            .Select(d => new { d.SubscriptionId, d.Report, d.RecipientTitle, d.Status, d.CreatedAt, d.SentAt, d.Error })
            .ToListAsync(ct);
        // «Последние» выше — только самые новые строки журнала (около дня рассылки); последняя доставка и ошибки за 7 дней — по всему журналу.
        var lastSent = await db.TelegramReportDeliveries.AsNoTracking()
            .Where(d => d.SubscriptionId != null && ids.Contains(d.SubscriptionId.Value) && d.Report != null && d.Status == TelegramReportSender.Sent)
            .GroupBy(d => d.SubscriptionId!.Value)
            .Select(g => new { g.Key, At = g.Max(x => x.SentAt ?? x.CreatedAt) })
            .ToDictionaryAsync(x => x.Key, x => x.At, ct);
        var week = clock.GetUtcNow().AddDays(-7);
        var failedWeek = await db.TelegramReportDeliveries.AsNoTracking()
            .Where(d => d.SubscriptionId != null && ids.Contains(d.SubscriptionId.Value) && d.Report != null && d.CreatedAt >= week
                && (d.Status == TelegramReportSender.Failed || d.Status == TelegramReportSender.Unknown))
            .GroupBy(d => d.SubscriptionId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        string T(string ru) => ru;

        var views = new List<ReportRecipientView>();
        foreach (var s in rows)
        {
            var chosen = s.Chats.Select(c => chats.GetValueOrDefault(c.ChatId)).Where(c => c is not null).Select(c => c!).ToList();
            var sendAccounts = ReportAccounts.Of(s, main);
            var targets = ReportAccounts.Targets(sendAccounts, chosen, known);
            var chatRefs = chosen
                .Select(c => new ReportChatRef(c.Id, c.Title, c.Type.ToString(), c.CanSend, c.PeerId, linkedByChat.GetValueOrDefault(c.Id), c.AccountId,
                    targets.Targets.Where(t => t.Chosen.PeerId == c.PeerId && t.Chat!.CanSend).Select(t => t.Account).Distinct().ToList()))
                .ToList();
            string scopeTitle;
            int agents;
            string? problem = null;
            try
            {
                var resolved = teams.Count == 0 ? null : ReportScopes.Resolve(ReportScope.Of(s), teams, directions, T, rmUsers);
                scopeTitle = resolved?.Title ?? Fallback(s, regionNames, userNames);
                agents = resolved?.Agents.Count ?? 0;
            }
            catch (KeyNotFoundException ex)
            {
                scopeTitle = Fallback(s, regionNames, userNames);
                agents = 0;
                problem = ex.Message;
            }

            problem ??= ChatProblem(s, chosen, sendAccounts, targets, accountNames);
            var reports = ReportCatalog.ForRole(ReportCatalog.Parse(s.Reports), s.Role);
            if (problem is null && reports.Count == 0)
            {
                problem = "Не выбран ни один отчёт.";
            }

            var status = chatRefs.Count == 0 ? "none"
                : chatRefs.Any(c => c.Linked is not null && c.CanSend) ? "linked"
                : chatRefs.Any(c => c.Type == nameof(TelegramChatType.Private) && c.CanSend) ? "chat"
                : chatRefs.Any(c => c.CanSend) ? "group"
                : "blocked";
            var recent = last.Where(d => d.SubscriptionId == s.Id).GroupBy(d => (d.Report, d.RecipientTitle)).Select(g => g.First()).Take(6)
                .Select(d => new ReportDeliveryBrief(d.Report!, d.RecipientTitle, d.Status, d.SentAt ?? d.CreatedAt, d.Error)).ToList();
            // Супервайзер в строке: у СВ — выбранный (или СВР региона), у ТП — СВР его региона, как на картинке ТП; нет — «без супервайзера».
            var team = s.RegionId is { } teamId ? teams.FirstOrDefault(x => x.Id == teamId) : null;
            var supervisor = s.Role switch
            {
                TelegramReportRoles.Sv => s.SupervisorName ?? team?.SupervisorName,
                TelegramReportRoles.Tp => team?.SupervisorName,
                _ => null,
            };
            views.Add(new ReportRecipientView(s.Id, s.Role, s.Title ?? scopeTitle, scopeTitle, s.DirectionId, s.RegionId, s.RegionId is { } rid ? regionNames.GetValueOrDefault(rid) : null,
                s.SupervisorId, s.AgentId, agents, chatRefs, status, reports, s.Enabled, problem, recent, s.PdfLanguage, s.Language,
                s.Enabled ? null : s.DisabledAt, s.Enabled ? null : s.DisabledReason, s.Enabled ? null : s.DisabledUntil, string.IsNullOrWhiteSpace(supervisor) ? null : supervisor,
                lastSent.TryGetValue(s.Id, out var sentAt) ? sentAt : null, failedWeek.GetValueOrDefault(s.Id), s.UserId, s.AccountIds, sendAccounts));
        }

        return views;
    }

    private static string Fallback(TelegramReportSubscription s, IReadOnlyDictionary<Guid, string> regions, IReadOnlyDictionary<Guid, string> users) => s.Role switch
    {
        TelegramReportRoles.Rm => s.Title ?? (s.UserId is { } user && users.TryGetValue(user, out var name) ? $"РМ {name}" : "РМ"),
        TelegramReportRoles.Tp => $"ТП {s.AgentName ?? s.AgentId?.ToString()}",
        _ => string.Join(" · ", new[] { s.RegionId is { } r ? regions.GetValueOrDefault(r) : null, s.SupervisorName }.Where(x => !string.IsNullOrWhiteSpace(x))),
    };

    /// <summary>
    /// Почему отчёт уйдёт не во все чаты получателя или не со всех его аккаунтов: аккаунт убран из продаж или удалён, аккаунт не видит чат, в чат
    /// писать нельзя.
    /// </summary>
    private static string? ChatProblem(TelegramReportSubscription s, IReadOnlyList<TelegramChat> chats, IReadOnlyList<Guid> accounts, ReportTargets targets,
        IReadOnlyDictionary<Guid, string> names)
    {
        if (chats.Count == 0)
        {
            return NoChatsLeft;
        }

        if (accounts.Count == 0)
        {
            return "Не выбран аккаунт Telegram автоотчётов.";
        }

        if (accounts.FirstOrDefault(a => !names.ContainsKey(a)) is { } gone && gone != default)
        {
            return "Аккаунт Telegram из «Отправлять через» удалён или работает не для продаж — выберите другой.";
        }

        if (targets.Missing.FirstOrDefault() is { } missing)
        {
            return ReportAccounts.Unseen(names[missing.Account], missing.Chosen.Title);
        }

        var blocked = targets.Targets.Where(t => TelegramReportSender.ChatProblem(t.Chat, t.Account) is not null).ToList();
        return blocked.Count == 0
            ? null
            : $"Не уйдёт в: {string.Join(", ", blocked.Select(t => t.Chat!.Title).Distinct())} — {TelegramReportSender.ChatProblem(blocked[0].Chat, blocked[0].Account)}";
    }

    /// <summary>
    /// Получатель без единого чата: привязки сняли — смена основного аккаунта автоотчётов до 18.12.2026 снимала у всех получателей чаты прежнего
    /// аккаунта, удаление аккаунта Telegram снимает их каскадом (сохранить получателя без чата нельзя).
    /// </summary>
    public const string NoChatsLeft = "Чаты получателя отвязаны (смена или удаление аккаунта Telegram) — «Вернуть чаты» вернёт те же чаты по истории отправок, как было, или привяжите чат заново.";

    public const string RestoreNoHistory = "Отчёты ему ещё не уходили — по истории не найти, куда; привяжите чат вручную.";
    public const string RestoreNoAccount = "Не выбран аккаунт Telegram автоотчётов.";
    public const string RestoreUnseen = "Аккаунты отправки не видят этих людей и группы — напишите человеку или добавьте аккаунт в группу с аккаунта продаж и обновите чаты.";
    public const string RestoreBlocked = "Напишите человеку с аккаунта продаж или верните аккаунт в группу и обновите чаты.";

    /// <summary>
    /// «Вернуть чаты» — как было: получателям, которым отчёт сейчас никуда не уходит, — те самые чаты, куда уходили их отчёты, и тот аккаунт,
    /// с которого они уходили. Источник — ещё привязанные чаты и история отправок получателя с его последнего сохранения (нет ни одной —
    /// последний день отправок; удачные отправки важнее неудачных). Для каждого человека или группы (PeerId) по порядку: чат текущего аккаунта
    /// отправки, где можно писать; тот самый чат из истории; чат того же человека у аккаунта, с которого уходило; у основного аккаунта.
    /// Аккаунт найденного чата, которого нет среди аккаунтов отправки получателя, добавляется ему в «Отправлять через» — отчёты снова уходят
    /// с прежнего номера. Только аккаунты продаж; остальные привязки не трогаются. apply=false — только показать, что вернётся.
    /// </summary>
    public async Task<ReportChatRestore> RestoreChatsAsync(bool apply, bool canUseSales, Guid userId, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var main = (await SettingsAsync(ct)).AccountId;
        var accounts = await db.TelegramAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);
        var salesList = (await SalesAccountsAsync(ct)).Select(a => a.Id).ToList();
        var sales = salesList.ToHashSet();
        var rows = await db.TelegramReportSubscriptions.Include(s => s.Chats).OrderBy(s => s.Role).ThenBy(s => s.CreatedAt).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var history = (await db.TelegramReportDeliveries.AsNoTracking()
                .Where(d => d.SubscriptionId != null && ids.Contains(d.SubscriptionId.Value) && (d.ChatId != null || d.PeerId != null))
                .Select(d => new { Subscription = d.SubscriptionId!.Value, d.AccountId, d.ChatId, d.PeerId, d.Status, d.Period, d.CreatedAt })
                .ToListAsync(ct))
            .ToLookup(d => d.Subscription);
        var chatIds = rows.SelectMany(r => r.Chats.Select(c => c.ChatId))
            .Concat(history.SelectMany(g => g).Where(d => d.ChatId != null).Select(d => d.ChatId!.Value)).Distinct().ToArray();
        var byId = await db.TelegramChats.AsNoTracking().Where(c => chatIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var peers = byId.Values.Select(c => c.PeerId).Concat(history.SelectMany(g => g).Where(d => d.PeerId != null).Select(d => d.PeerId!.Value)).Distinct().ToArray();
        var known = peers.Length == 0 ? [] : await db.TelegramChats.AsNoTracking().Where(c => peers.Contains(c.PeerId)).ToListAsync(ct);
        var byKey = known.ToDictionary(c => (c.AccountId, c.PeerId));
        TelegramChat? Writable(Guid account, long peer) => sales.Contains(account) && byKey.GetValueOrDefault((account, peer)) is { CanSend: true } c ? c : null;
        string Name(Guid account) => accounts.TryGetValue(account, out var a) ? a.Name : "—";

        var items = new List<ReportChatRestoreItem>();
        var restored = 0;
        foreach (var s in rows)
        {
            var send = ReportAccounts.Of(s, main).Where(sales.Contains).ToList();
            var own = s.Chats.Select(l => byId.GetValueOrDefault(l.ChatId)).OfType<TelegramChat>().ToList();
            if (own.Any(c => send.Any(a => Writable(a, c.PeerId) is not null)))
            {
                continue; // уходит хотя бы в один чат — не трогаем
            }

            var since = s.UpdatedAt ?? s.CreatedAt;
            var past = history[s.Id].ToList();
            var window = past.Where(d => d.CreatedAt >= since).ToList();
            if (window.Count == 0 && past.Count > 0)
            {
                var lastDay = past.Max(d => d.Period);
                window = past.Where(d => d.Period == lastDay).ToList();
            }

            if (window.Any(d => d.Status == TelegramReportSender.Sent))
            {
                window = window.Where(d => d.Status == TelegramReportSender.Sent).ToList();
            }

            // Кто и откуда: ещё привязанные чаты, затем куда уходили отчёты (новые сначала).
            var refs = own.Select(c => (Account: c.AccountId, Chat: (Guid?)c.Id, Peer: (long?)c.PeerId))
                .Concat(window.OrderByDescending(d => d.CreatedAt)
                    .Select(d => (Account: d.AccountId, Chat: d.ChatId, Peer: d.PeerId ?? (d.ChatId is { } id && byId.TryGetValue(id, out var c) ? c.PeerId : (long?)null))))
                .Where(r => r.Peer is not null)
                .ToList();
            var found = new List<TelegramChat>();
            foreach (var peer in refs.Select(r => r.Peer!.Value).Distinct())
            {
                var mine = refs.Where(r => r.Peer == peer).ToList();
                var pick = send.Select(a => Writable(a, peer)).FirstOrDefault(c => c is not null)
                           ?? mine.Select(r => r.Chat is { } id ? byId.GetValueOrDefault(id) : null).FirstOrDefault(c => c is { CanSend: true } && sales.Contains(c.AccountId))
                           ?? mine.Select(r => Writable(r.Account, peer)).FirstOrDefault(c => c is not null)
                           ?? (main is { } m ? Writable(m, peer) : null);
                if (pick is not null && found.All(f => f.Id != pick.Id))
                {
                    found.Add(pick);
                }
            }

            if (found.Count == 0)
            {
                var peerSet = refs.Select(r => r.Peer!.Value).ToHashSet();
                var elsewhere = refs.Select(r => r.Chat is { } id ? byId.GetValueOrDefault(id) : null).FirstOrDefault(c => c is not null && !sales.Contains(c.AccountId));
                var blocked = known.FirstOrDefault(c => peerSet.Contains(c.PeerId) && sales.Contains(c.AccountId) && !c.CanSend
                                                        && (send.Contains(c.AccountId) || refs.Any(r => r.Account == c.AccountId)));
                items.Add(new ReportChatRestoreItem(s.Id, [], refs.Count == 0 ? (send.Count == 0 && main is null ? RestoreNoAccount : RestoreNoHistory)
                    : elsewhere is not null ? $"Отчёты уходили с аккаунта «{Name(elsewhere.AccountId)}» — он сейчас не для продаж: верните ему подразделение «Продажи» в настройках Telegram."
                    : blocked is not null ? $"Писать нельзя: {blocked.CannotSendReason ?? "аккаунт не может писать в этот чат"}. {RestoreBlocked}"
                    : RestoreUnseen));
                continue;
            }

            // С каких аккаунтов пойдёт: текущие, что пишут хоть в один найденный чат, и аккаунты найденных чатов (прежний номер).
            var next = send.Where(a => found.Any(f => Writable(a, f.PeerId) is not null)).Concat(found.Select(f => f.AccountId)).Distinct().ToList();
            if (next is [var only] && only == main)
            {
                next = [];
            }

            var via = next.Count > 0 ? next : main is { } mainId ? [mainId] : [];
            var offline = via.Where(a => accounts.TryGetValue(a, out var x) && x.Status != TelegramAccountStatus.Connected).ToList();
            restored++;
            items.Add(new ReportChatRestoreItem(s.Id, found.Select(c => c.Title).ToList(),
                offline.Count == 0 ? null : $"Аккаунт «{string.Join("», «", offline.Select(Name))}» не подключён — подключите его, иначе отчёты не уйдут.",
                via.Select(Name).ToList()));
            if (!apply)
            {
                continue;
            }

            // Чаты тех же людей и групп, куда писать нельзя, заменяются найденными; остальные привязки остаются.
            var replaced = found.Select(c => c.PeerId).ToHashSet();
            s.Chats.RemoveAll(l => byId.GetValueOrDefault(l.ChatId) is { } old && replaced.Contains(old.PeerId) && found.All(c => c.Id != old.Id));
            foreach (var chat in found.Where(c => s.Chats.All(l => l.ChatId != c.Id)))
            {
                s.Chats.Add(new TelegramReportSubscriptionChat { SubscriptionId = s.Id, ChatId = chat.Id });
            }

            if (!next.SequenceEqual(s.AccountIds))
            {
                s.AccountIds = next;
            }

            s.UpdatedAt = clock.GetUtcNow();
            s.UpdatedById = userId;
        }

        if (apply && restored > 0)
        {
            await db.SaveChangesAsync(ct);
            await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.chats_restored", nameof(TelegramReportSubscription), null,
                new { Restored = items.Where(i => i.Chats.Count > 0).Select(i => new { i.Id, i.Chats, i.Accounts }) }, ct);
        }

        return new ReportChatRestore(apply && restored > 0, restored, items.Count - restored, items);
    }

    // ---------- Настройки и расписания ----------

    public async Task<ReportSettingsView> SaveSettingsAsync(ReportSettingsInput input, Guid userId, CancellationToken ct)
    {
        var language = UiLanguage.Normalize(input.Language ?? "ru") ?? throw new ReportValidationException("Язык подписей — ru, uz или uz-Cyrl.");

        if (input.NoPurchaseDays is < 1 or > 365)
        {
            throw new ReportValidationException("Порог «без закупа» — от 1 до 365 дней.");
        }

        if (input.AccountId is { } account && !await db.ServesAsync(account, TelegramDepartments.Sales, ct))
        {
            throw new ReportValidationException("Аккаунт Telegram не найден или работает не для продаж.");
        }

        var settings = await db.TelegramReportSettings.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = new TelegramReportSettings();
            db.TelegramReportSettings.Add(settings);
        }

        settings.AccountId = input.AccountId;
        settings.Language = language;
        settings.NoPurchaseDays = input.NoPurchaseDays ?? settings.NoPurchaseDays;
        settings.RefreshBeforeSend = input.RefreshBeforeSend ?? settings.RefreshBeforeSend;
        settings.UpdatedAt = clock.GetUtcNow();
        settings.UpdatedById = userId;
        // Чаты получателей при смене основного аккаунта не удаляются: получатель без своих галочек «Отправлять через» получает отчёты с нового
        // основного аккаунта в те же чаты (тот же человек или группа в его диалогах); чего новый аккаунт не видит — в «Требуют внимания».

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.settings", nameof(TelegramReportSettings), "1",
            new { settings.AccountId, settings.Language, settings.NoPurchaseDays, settings.RefreshBeforeSend }, ct);
        return SettingsView(settings);
    }

    /// <summary>
    /// «Отчёты PDF»: только при полных данных, карточки ТП для СВ, формулы целей недели. Формула, равная значению по умолчанию (appsettings),
    /// хранится пустой — дальше следует за appsettings. Сохранение ничего не отправляет.
    /// </summary>
    public async Task<WeeklyPdfSettingsView> SaveWeeklyPdfAsync(WeeklyPdfSettingsInput input, Guid userId, CancellationToken ct)
    {
        if (input.Formulas is { } f)
        {
            if (f.GoalAkbFactor is < 0.5m or > 5m || f.GoalPromoFactor is < 0.5m or > 5m)
            {
                throw new ReportValidationException("Коэффициенты АКБ и акций — от 0,5 до 5.");
            }

            if (f.GoalPromoMin is < 0 or > 1000)
            {
                throw new ReportValidationException("Минимум ТТ по акциям — от 0 до 1000.");
            }

            if (f.ReturnShare15To30 is < 0 or > 1 || f.ReturnShare30Plus is < 0 or > 1)
            {
                throw new ReportValidationException("Доля спящих, которых вернуть, — от 0 до 100%.");
            }

            if (f.SleepFromDays is < 1 or > 90 || f.SleepDays <= f.SleepFromDays || f.SleepDays > 180)
            {
                throw new ReportValidationException("Спящие: «от» — 1–90 дней, граница «30+» — больше «от» и не больше 180.");
            }

            if (f.DeficitDays is < 1 or > 60)
            {
                throw new ReportValidationException("Дефицит у дилера — от 1 до 60 дней продаж.");
            }
        }

        var row = await db.TelegramWeeklyPdfSettings.FirstOrDefaultAsync(ct);
        if (row is null)
        {
            row = new TelegramWeeklyPdfSettings();
            db.TelegramWeeklyPdfSettings.Add(row);
        }

        row.RequireCompleteData = input.RequireCompleteData;
        row.SvTpCards = input.SvTpCards;
        row.IncludeMoney = input.IncludeMoney;
        if (input.Formulas is { } v)
        {
            var d = weeklyDefaults;
            row.GoalAkbFactor = v.GoalAkbFactor == d.GoalAkbFactor ? null : v.GoalAkbFactor;
            row.GoalPromoFactor = v.GoalPromoFactor == d.GoalPromoFactor ? null : v.GoalPromoFactor;
            row.GoalPromoMin = v.GoalPromoMin == d.GoalPromoMin ? null : v.GoalPromoMin;
            row.ReturnShare15To30 = v.ReturnShare15To30 == d.ReturnShare15To30 ? null : v.ReturnShare15To30;
            row.ReturnShare30Plus = v.ReturnShare30Plus == d.ReturnShare30Plus ? null : v.ReturnShare30Plus;
            row.SleepFromDays = v.SleepFromDays == d.SleepFromDays ? null : v.SleepFromDays;
            row.SleepDays = v.SleepDays == d.SleepDays ? null : v.SleepDays;
            row.DeficitDays = v.DeficitDays == d.DeficitDays ? null : v.DeficitDays;
        }

        row.UpdatedAt = clock.GetUtcNow();
        row.UpdatedById = userId;
        await db.SaveChangesAsync(ct);
        var view = WeeklyPdfView(row);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.weekly_pdf", nameof(TelegramWeeklyPdfSettings), "1",
            new { view.RequireCompleteData, view.SvTpCards, view.IncludeMoney, view.Formulas }, ct);
        return view;
    }

    /// <summary>
    /// Расписание запуска. Включение и смена времени «взводят» его с этого момента: время, которое сегодня уже прошло, не догоняется —
    /// после сохранения ничего не уходит сразу. Version растёт при каждом изменении.
    /// </summary>
    public async Task<ReportJobView> SaveJobAsync(string code, ReportJobInput input, Guid userId, CancellationToken ct)
    {
        var info = ReportCatalog.Find(code) ?? throw new KeyNotFoundException();
        var time = ReportSchedules.ParseTime(input.Time) ?? throw new ReportValidationException("Время — в формате ЧЧ:ММ, например 08:30.");
        var zone = string.IsNullOrWhiteSpace(input.TimeZone) ? ReportSchedules.DefaultTimeZone : input.TimeZone.Trim();
        if (ReportSchedules.Zone(zone) is null)
        {
            throw new ReportValidationException($"Часовой пояс «{zone}» не найден — укажите IANA, например Asia/Tashkent.");
        }

        var days = ReportSchedules.DaysOf(input.Days ?? []);
        if (input.Enabled && days == 0)
        {
            throw new ReportValidationException("Выберите хотя бы один день отправки.");
        }

        var catchUp = input.CatchUpMinutes ?? info.CatchUpMinutes;
        if (catchUp is < 0 or > ReportSchedules.MaxCatchUpMinutes)
        {
            throw new ReportValidationException("Догонять пропущенный запуск — от 0 до 1440 минут.");
        }

        var job = await db.TelegramReportJobs.FirstOrDefaultAsync(j => j.Code == code, ct);
        if (job is null)
        {
            job = ReportCatalog.Default(info);
            db.TelegramReportJobs.Add(job);
        }

        var now = clock.GetUtcNow();
        var changed = job.Enabled != input.Enabled || job.Time != time || job.TimeZone != zone || job.Days != days || job.CatchUpMinutes != catchUp;
        if (input.Enabled && (!job.Enabled || job.Time != time || job.TimeZone != zone || job.Days != days))
        {
            job.ArmedAt = now;
        }

        job.Enabled = input.Enabled;
        job.Time = time;
        job.TimeZone = zone;
        job.Days = days;
        job.CatchUpMinutes = catchUp;
        if (changed)
        {
            job.Version++;
        }

        job.UpdatedAt = now;
        job.UpdatedById = userId;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.job", nameof(TelegramReportJob), code,
            new { job.Enabled, Time = job.Time.ToString("HH:mm"), job.TimeZone, job.Days, job.CatchUpMinutes, job.Version }, ct);
        var settings = await SettingsAsync(ct);
        var (teams, directions) = await engine.StructureAsync(Today(), ct);
        return (await JobsAsync(await RecipientViewsAsync(settings.AccountId, teams, directions, await ReportScopes.RmUsersAsync(db, ct), ct), ct))
            .First(j => j.Code == code);
    }

    // ---------- Получатели ----------

    /// <summary>
    /// Получатель: роль, область — из данных «Продаж» месяца (РМ — направление или вся страна, СВ — регион и его супервайзер, ТП — агент),
    /// чаты аккаунта, куда можно писать, отчёты, подходящие роли.
    /// </summary>
    public async Task<ReportRecipientView> SaveRecipientAsync(Guid? id, ReportRecipientInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        var context = await RecipientContextAsync(canUseSales, ct);
        var (row, chatIds) = await ApplyRecipientAsync(id, input, context, userId, ct);
        if (id is null)
        {
            db.TelegramReportSubscriptions.Add(row);
        }

        await db.SaveChangesAsync(ct);
        await AuditRecipientAsync(row, id is null, chatIds, userId, ct);
        return (await RecipientViewsAsync(context.Settings.AccountId, context.Teams, context.Directions, context.RmUsers, ct)).First(s => s.Id == row.Id);
    }

    /// <summary>
    /// Массовое действие над получателями: каждая строка проверяется как при обычном сохранении, сохраняются все одним SaveChanges — ошибка в
    /// любой строке (««Азиз Каримов»: Выберите чат…») не сохраняет ни одной.
    /// </summary>
    public async Task<IReadOnlyList<ReportRecipientView>> SaveRecipientsAsync(ReportRecipientsBulkInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        var items = input.Items ?? [];
        if (items.Count == 0)
        {
            throw new ReportValidationException("Не выбран ни один получатель.");
        }

        if (items.Count > MaxBulk)
        {
            throw new ReportValidationException($"За раз — не больше {MaxBulk} получателей.");
        }

        if (items.Select(i => i.Id).Distinct().Count() != items.Count)
        {
            throw new ReportValidationException("Получатель указан дважды.");
        }

        var context = await RecipientContextAsync(canUseSales, ct);
        var saved = new List<(TelegramReportSubscription Row, List<Guid> ChatIds)>();
        foreach (var item in items)
        {
            try
            {
                saved.Add(await ApplyRecipientAsync(item.Id, item.Input, context, userId, ct));
            }
            catch (ReportValidationException ex)
            {
                var name = await db.TelegramReportSubscriptions.AsNoTracking().Where(s => s.Id == item.Id)
                    .Select(s => s.Title ?? s.AgentName ?? s.SupervisorName).FirstOrDefaultAsync(ct);
                throw new ReportValidationException(name is { Length: > 0 } ? $"«{name}»: {ex.Message}" : ex.Message);
            }
        }

        await db.SaveChangesAsync(ct);
        foreach (var (row, chatIds) in saved)
        {
            await AuditRecipientAsync(row, created: false, chatIds, userId, ct);
        }

        var ids = saved.Select(x => x.Row.Id).ToHashSet();
        return (await RecipientViewsAsync(context.Settings.AccountId, context.Teams, context.Directions, context.RmUsers, ct)).Where(r => ids.Contains(r.Id)).ToList();
    }

    private const int MaxBulk = 500;

    private sealed record RecipientContext(IReadOnlyList<ReportRegionTeam> Teams, IReadOnlyList<ReportDirection> Directions, TelegramReportSettings Settings,
        IReadOnlyList<ReportRmUser> RmUsers, IReadOnlyDictionary<Guid, string> SalesAccounts);

    private async Task<RecipientContext> RecipientContextAsync(bool canUseSales, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var (teams, directions) = await engine.StructureAsync(Today(), ct);
        return new RecipientContext(teams, directions, await SettingsAsync(ct), await ReportScopes.RmUsersAsync(db, ct),
            (await SalesAccountsAsync(ct)).ToDictionary(a => a.Id, a => a.Name));
    }

    /// <summary>Проверить получателя и перенести в строку (новую — не добавляя в контекст); сохраняет вызывающий.</summary>
    private async Task<(TelegramReportSubscription Row, List<Guid> ChatIds)> ApplyRecipientAsync(Guid? id, ReportRecipientInput input, RecipientContext context,
        Guid userId, CancellationToken ct)
    {
        var role = input.Role?.Trim().ToLowerInvariant() ?? "";
        if (!TelegramReportRoles.All.Contains(role))
        {
            throw new ReportValidationException("Роль получателя — РМ, СВ или ТП.");
        }

        var scope = role switch
        {
            // РМ — пользователь с ролью «РМ» (регионы из профиля) или направление; пользователь выбран — направление не сохраняется.
            TelegramReportRoles.Rm => new ReportScope(role, DirectionId: input.UserId is null ? input.DirectionId : null, UserId: input.UserId),
            TelegramReportRoles.Tp => new ReportScope(role, AgentId: input.AgentId ?? throw new ReportValidationException("Выберите ТП.")),
            _ => new ReportScope(role, RegionId: input.RegionId ?? throw new ReportValidationException("Выберите регион."), SupervisorId: input.SupervisorId),
        };
        var teams = context.Teams;
        ResolvedScope resolved;
        try
        {
            resolved = ReportScopes.Resolve(scope, teams, context.Directions, ru => ru, context.RmUsers);
        }
        catch (KeyNotFoundException ex)
        {
            throw new ReportValidationException(ex.Message);
        }

        var reports = ReportCatalog.ForRole(ReportCatalog.Parse(string.Join(',', input.Reports ?? [])), role);
        if (reports.Count == 0)
        {
            throw new ReportValidationException("Отметьте хотя бы один отчёт.");
        }

        var chatIds = (input.ChatIds ?? []).Distinct().ToList();
        if (chatIds.Count == 0)
        {
            throw new ReportValidationException("Выберите личный чат получателя или группу.");
        }

        var pdfLanguage = string.IsNullOrWhiteSpace(input.PdfLanguage)
            ? null
            : UiLanguage.Normalize(input.PdfLanguage) ?? throw new ReportValidationException("Язык PDF — ru, uz или uz-Cyrl.");
        var language = string.IsNullOrWhiteSpace(input.Language)
            ? null
            : UiLanguage.Normalize(input.Language) ?? throw new ReportValidationException("Язык картинок — ru, uz или uz-Cyrl.");

        var main = context.Settings.AccountId ?? throw new ReportValidationException("Сначала выберите аккаунт Telegram для автоотчётов.");
        var row = id is { } existingId
            ? await db.TelegramReportSubscriptions.Include(s => s.Chats).FirstOrDefaultAsync(s => s.Id == existingId, ct) ?? throw new KeyNotFoundException()
            : new TelegramReportSubscription { CreatedById = userId };

        // «Отправлять через»: не передано — как было (массовые действия выбор не стирают); только основной аккаунт — пусто: получатель следует за
        // основным аккаунтом автоотчётов. Аккаунт, отмеченный раньше и потом удалённый или отданный другому подразделению, сохранение не
        // блокирует — он отбрасывается (в панели его уже нет, снять галочку нельзя); новый — только аккаунт продаж.
        var storedAccounts = row.AccountIds.ToHashSet();
        var accountIds = (input.AccountIds ?? row.AccountIds).Distinct().Where(a => context.SalesAccounts.ContainsKey(a) || !storedAccounts.Contains(a)).ToList();
        if (accountIds.FirstOrDefault(a => !context.SalesAccounts.ContainsKey(a)) is var unknown && unknown != default)
        {
            throw new ReportValidationException("Аккаунт Telegram не найден или работает не для продаж — выберите другой в «Отправлять через».");
        }

        if (accountIds is [var only] && only == main)
        {
            accountIds = [];
        }

        var accounts = ReportAccounts.Of(accountIds, main);
        var chats = await db.TelegramChats.AsNoTracking().Where(c => chatIds.Contains(c.Id)).ToListAsync(ct);
        // Так же — уже сохранённый чат аккаунта, который больше не работает для продаж: отбрасывается, остальные чаты сохраняются.
        var stale = chats.Where(c => !context.SalesAccounts.ContainsKey(c.AccountId) && row.Chats.Any(x => x.ChatId == c.Id)).Select(c => c.Id).ToHashSet();
        if (stale.Count > 0)
        {
            chats.RemoveAll(c => stale.Contains(c.Id));
            chatIds.RemoveAll(stale.Contains);
            if (chatIds.Count == 0)
            {
                throw new ReportValidationException("Выберите личный чат получателя или группу.");
            }
        }

        if (chats.Count != chatIds.Count || chats.Any(c => !context.SalesAccounts.ContainsKey(c.AccountId)))
        {
            throw new ReportValidationException("Чат не найден у аккаунтов автоотчётов — обновите чаты.");
        }

        // Каждый выбранный чат должен получать отчёты хотя бы с одного отмеченного аккаунта; чего не видит второй аккаунт — предупреждение в списке.
        var targets = await ReportAccounts.TargetsAsync(db, accounts, chats, ct);
        foreach (var chat in chats.DistinctBy(c => c.PeerId))
        {
            var own = targets.Targets.Where(t => t.Chosen.PeerId == chat.PeerId).ToList();
            if (own.Count == 0)
            {
                throw new ReportValidationException(accounts.Count == 1
                    ? ReportAccounts.Unseen(context.SalesAccounts[accounts[0]], chat.Title)
                    : $"Чат «{chat.Title}» не виден ни одному из отмеченных аккаунтов — добавьте аккаунт в группу или напишите человеку с этого аккаунта и обновите чаты.");
            }

            if (own.All(t => TelegramReportSender.ChatProblem(t.Chat, t.Account) is not null))
            {
                throw new ReportValidationException($"Чат «{chat.Title}»: {TelegramReportSender.ChatProblem(own[0].Chat, own[0].Account)}");
            }
        }

        // Отключение: причина и срок — только у выключенного, включение их очищает. Срок — напоминание, сам получатель не включается.
        if (input.Enabled)
        {
            row.DisabledAt = null;
            row.DisabledReason = null;
            row.DisabledUntil = null;
        }
        else
        {
            if (input.DisabledUntil is { } until && until != row.DisabledUntil && until < Today())
            {
                throw new ReportValidationException("Срок отключения — не раньше сегодняшнего дня.");
            }

            row.DisabledAt = row.Enabled ? clock.GetUtcNow() : row.DisabledAt; // выключают сейчас — с этого момента; уже выключен — дата прежняя
            row.DisabledReason = string.IsNullOrWhiteSpace(input.DisabledReason) ? null : input.DisabledReason.Trim()[..Math.Min(input.DisabledReason.Trim().Length, 200)];
            row.DisabledUntil = input.DisabledUntil;
        }

        var team = role == TelegramReportRoles.Tp ? teams.First(t => t.Agents.Any(a => a.Id == input.AgentId)) : null;
        row.Role = role;
        row.Title = string.IsNullOrWhiteSpace(input.Title) ? null : input.Title.Trim()[..Math.Min(input.Title.Trim().Length, 200)];
        row.DirectionId = scope.DirectionId;
        row.UserId = scope.UserId;
        row.RegionId = role switch { TelegramReportRoles.Sv => input.RegionId, TelegramReportRoles.Tp => team!.Id, _ => null };
        row.SupervisorId = role == TelegramReportRoles.Sv ? input.SupervisorId : null;
        row.SupervisorName = role == TelegramReportRoles.Sv && input.SupervisorId is { } sid ? teams.First(t => t.Id == input.RegionId).Supervisors.First(s => s.Id == sid).Name : null;
        row.AgentId = role == TelegramReportRoles.Tp ? input.AgentId : null;
        row.AgentName = resolved.Agent?.Name;
        row.Reports = string.Join(',', reports);
        row.PdfLanguage = pdfLanguage;
        row.Language = language;
        row.Enabled = input.Enabled;
        row.AccountIds = accountIds;
        row.Chats.RemoveAll(c => !chatIds.Contains(c.ChatId));
        foreach (var chatId in chatIds.Where(c => row.Chats.All(x => x.ChatId != c)))
        {
            row.Chats.Add(new TelegramReportSubscriptionChat { SubscriptionId = row.Id, ChatId = chatId });
        }

        if (id is not null)
        {
            row.UpdatedAt = clock.GetUtcNow();
            row.UpdatedById = userId;
        }

        return (row, chatIds);
    }

    private Task AuditRecipientAsync(TelegramReportSubscription row, bool created, List<Guid> chatIds, Guid userId, CancellationToken ct) =>
        audit.LogAsync(ActorType.User, userId.ToString(), created ? "telegram.reports.recipient_created" : "telegram.reports.recipient_updated",
            nameof(TelegramReportSubscription), row.Id.ToString(),
            new { row.Role, row.UserId, row.DirectionId, row.RegionId, row.SupervisorId, row.AgentId, Chats = chatIds, row.AccountIds, row.Reports, row.PdfLanguage, row.Language, row.Enabled, row.DisabledReason, row.DisabledUntil },
            ct);

    public async Task DeleteRecipientAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var row = await db.TelegramReportSubscriptions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new KeyNotFoundException();
        db.TelegramReportSubscriptions.Remove(row);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.recipient_deleted", nameof(TelegramReportSubscription), id.ToString(), null, ct);
    }

    // ---------- Предпросмотр, тест, ручная отправка, повтор ----------

    public async Task<ReportPreview> PreviewAsync(ReportPreviewInput input, bool canUseSales, CancellationToken ct)
    {
        var (job, scope, date, at, language, categories) = await TargetAsync(input, canUseSales, ct);
        var report = await sender.BuildAsync(job, scope, date, at, language, ct, categories);
        var pages = renderer.Render(report);
        return new ReportPreview(pages.Select(p => "data:image/png;base64," + Convert.ToBase64String(p)).ToList(), report.Title, report.Scope, report.Caption,
            report.Summary, report.Notes, report.Problems, pages.Sum(p => (long)p.Length), report.Applies, report.SkipReason, report.Incomplete);
    }

    /// <summary>Тестовая отправка — только в выбранный чат (не получателям); на картинке «ТЕСТОВАЯ ОТПРАВКА». Повторов нет: результат сразу.</summary>
    public async Task<ReportSendResult> TestAsync(ReportTestInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        var (_, account, chat) = await TestChatAsync(input.ChatId, ct);

        var (job, scope, date, at, language, categories) = await TargetAsync(input.Report, canUseSales, ct);
        var delivery = new TelegramReportDelivery
        {
            Report = job,
            Period = date,
            Trigger = "test",
            DataMode = "real",
            Role = scope.Role,
            ScopeKey = scope.Key,
            AccountId = account,
            ChatId = chat!.Id,
            PeerId = chat.PeerId,
            RecipientTitle = TelegramReportSender.Trim(chat.Title, 255),
            ScopeTitle = "…",
            RegionId = scope.RegionId,
            SupervisorId = scope.SupervisorId,
            CreatedById = userId,
        };
        db.TelegramReportDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.test", nameof(TelegramReportDelivery), delivery.Id.ToString(),
            new { job, Scope = scope.Key, chat.Title }, ct);
        return await sender.AttemptAsync(delivery, chat, token => sender.BuildAsync(job, scope, date, at, language, token, categories), retry: false, ct, test: true);
    }

    /// <summary>
    /// Чат тестовой отправки и аккаунт, с которого она уйдёт, — тот, чей это чат (основной или другой аккаунт продаж: тест того, что получатель
    /// получит с этого аккаунта).
    /// </summary>
    private async Task<(TelegramReportSettings Settings, Guid Account, TelegramChat Chat)> TestChatAsync(Guid chatId, CancellationToken ct)
    {
        var settings = await SettingsAsync(ct);
        if (settings.AccountId is null)
        {
            throw new ReportValidationException("Сначала выберите аккаунт Telegram для автоотчётов.");
        }

        var chat = await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chatId, ct);
        if (chat is not null && !await db.ServesAsync(chat.AccountId, TelegramDepartments.Sales, ct))
        {
            throw new ReportValidationException("Чат принадлежит аккаунту Telegram, который работает не для продаж.");
        }

        if (TelegramReportSender.ChatProblem(chat, chat?.AccountId) is { } problem)
        {
            throw new ReportValidationException(problem);
        }

        return (settings, chat!.AccountId, chat);
    }

    /// <summary>
    /// Отправить отчёт получателю сейчас во все его чаты (реальные данные, сегодня). Уже отправлен сегодня в этот чат с этой областью —
    /// только с force: повтор явный. Временная ошибка — повтор автоматически (строка «в очереди»).
    /// </summary>
    public async Task<IReadOnlyList<ReportSendResult>> SendNowAsync(Guid recipientId, ReportSendInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var recipient = await db.TelegramReportSubscriptions.AsNoTracking().Include(s => s.Chats).FirstOrDefaultAsync(s => s.Id == recipientId, ct)
                        ?? throw new KeyNotFoundException();
        var job = ReportCatalog.Find(input.Job)?.Code ?? throw new ReportValidationException("Неизвестный отчёт.");
        if (!ReportCatalog.Find(job)!.Roles.Contains(recipient.Role))
        {
            throw new ReportValidationException("Этот отчёт — не для роли получателя.");
        }

        var settings = await SettingsAsync(ct);
        var main = settings.AccountId ?? throw new ReportValidationException("Сначала выберите аккаунт Telegram для автоотчётов.");
        var period = Today();
        var scope = ReportScope.Of(recipient);
        var chosenIds = recipient.Chats.Select(c => c.ChatId).ToArray();
        if (chosenIds.Length == 0)
        {
            throw new ReportValidationException("У получателя нет чатов.");
        }

        // С каждого аккаунта получателя — в его чат с тем же человеком или группой.
        var chosen = await db.TelegramChats.AsNoTracking().Where(c => chosenIds.Contains(c.Id)).ToListAsync(ct);
        var targets = await ReportAccounts.TargetsAsync(db, ReportAccounts.Of(recipient, main), chosen, ct);
        var chatIds = targets.Targets.Select(t => t.Chat!.Id).ToArray();
        var key = scope.Key;
        var previous = await db.TelegramReportDeliveries.AsNoTracking()
            .Where(d => d.Report == job && d.Period == period && d.ScopeKey == key && d.ChatId != null && chatIds.Contains(d.ChatId.Value) && d.Trigger != "test"
                        && (d.Status == TelegramReportSender.Sent || d.Status == TelegramReportSender.Sending || d.Status == TelegramReportSender.Pending))
            .ToListAsync(ct);
        if (previous.Any(d => d.Status is TelegramReportSender.Sending or TelegramReportSender.Pending))
        {
            throw new ReportConflictException("Этот отчёт получателю уже отправляется — дождитесь результата в истории.");
        }

        if (previous.FirstOrDefault(d => d.Status == TelegramReportSender.Sent) is { } sentBefore && !input.Force)
        {
            var at = sentBefore.SentAt is { } s ? ReportSchedules.Local(s, ReportSchedules.DefaultTimeZone).ToString("HH:mm") : "сегодня";
            throw new ReportConflictException($"«{ReportCatalog.Title(ReportCatalog.Find(job)!.Report)}» этому получателю сегодня уже отправлен ({at}). Отправить ещё раз?");
        }

        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.send", nameof(TelegramReportSubscription), recipientId.ToString(),
            new { job, input.Force, input.AllowIncomplete }, ct);
        var names = await db.TelegramAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name, ct);
        var results = new List<ReportSendResult>();
        foreach (var target in targets.Targets.Concat(targets.Missing))
        {
            var chat = target.Chat ?? target.Chosen;
            var account = target.Account;
            var chatId = chat.Id;
            var delivery = new TelegramReportDelivery
            {
                Report = job,
                Period = period,
                Trigger = "manual",
                DataMode = "real",
                SubscriptionId = recipient.Id,
                Role = recipient.Role,
                ScopeKey = key,
                AccountId = account,
                ChatId = chatId,
                PeerId = chat.PeerId,
                RecipientTitle = TelegramReportSender.Trim(chat.Title, 255),
                ScopeTitle = "…",
                RegionId = recipient.RegionId,
                SupervisorId = recipient.SupervisorId,
                CreatedById = userId,
            };
            db.TelegramReportDeliveries.Add(delivery);
            await db.SaveChangesAsync(ct);
            if (target.Chat is null)
            {
                results.Add(await sender.SkipAsync(delivery, ReportAccounts.Unseen(names.GetValueOrDefault(account, "—"), chat.Title)));
                continue;
            }

            if (!await db.ServesAsync(account, TelegramDepartments.Sales, ct))
            {
                results.Add(await sender.SkipAsync(delivery, $"Аккаунт Telegram «{names.GetValueOrDefault(account, "—")}» работает не для продаж — выберите другой в «Отправлять через»."));
                continue;
            }

            if (TelegramReportSender.ChatProblem(chat, account) is { } problem)
            {
                results.Add(await sender.SkipAsync(delivery, problem));
                continue;
            }

            results.Add(ReportCatalog.IsPdf(job)
                ? await weeklyPdf.AttemptAsync(delivery, chat!, scope, retry: true, ct, allowIncomplete: input.AllowIncomplete)
                : await sender.AttemptAsync(delivery, chat!, token => sender.BuildAsync(job, scope, period, null, recipient.Language, token,
                    recipient.Categories is { } chosen ? CategoryCardChoice.Parse(chosen) : null), retry: true, ct));
        }

        return results;
    }

    /// <summary>
    /// Повтор неудачной отправки: «ошибка» — сразу; «неизвестно» (тайм-аут посреди отправки) — только с force (администратор проверил чат).
    /// Тот же отчёт той же области в этот чат за этот день уже доставлен — отказ: дубль не уходит.
    /// </summary>
    public async Task<ReportSendResult> RetryAsync(Guid deliveryId, bool force, bool canUseSales, Guid userId, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var delivery = await db.TelegramReportDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId, ct) ?? throw new KeyNotFoundException();
        if (delivery.Report is null || ReportScope.Parse(delivery.ScopeKey) is not { } scope)
        {
            throw new ReportValidationException("Это отправка прежнего вида — её нельзя повторить.");
        }

        if (delivery.Status is not (TelegramReportSender.Failed or TelegramReportSender.Unknown))
        {
            throw new ReportValidationException("Повторить можно только неудачную отправку.");
        }

        if (delivery.Status == TelegramReportSender.Unknown && !force)
        {
            throw new ReportConflictException("Неизвестно, дошёл ли отчёт: Telegram мог его принять. Проверьте чат — если отчёта там нет, подтвердите повтор.");
        }

        // Отправка по расписанию — одна на запуск, день, чат и область: если тот же отчёт туда уже дошёл, повтор дал бы дубль. Ручная отправка
        // и так явная (повтор за день — только с подтверждением).
        var delivered = delivery.Trigger == "schedule" && await db.TelegramReportDeliveries.AsNoTracking().AnyAsync(d => d.Id != delivery.Id
            && d.Report == delivery.Report && d.Period == delivery.Period && d.ChatId == delivery.ChatId && d.ScopeKey == delivery.ScopeKey && d.Trigger != "test"
            && d.Status == TelegramReportSender.Sent, ct);
        if (delivered)
        {
            throw new ReportConflictException("Этот отчёт в этот чат за этот день уже доставлен другой отправкой — повтор не нужен.");
        }

        var chat = await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == delivery.ChatId, ct);
        // Язык и категории карточек получателя (если заданы) — как при отправке по расписанию.
        var recipient = delivery.SubscriptionId is { } sid
            ? await db.TelegramReportSubscriptions.AsNoTracking().Where(x => x.Id == sid).Select(x => new { x.Language, x.Categories }).FirstOrDefaultAsync(ct)
            : null;
        var language = recipient?.Language;
        var categories = recipient?.Categories is { } chosen ? CategoryCardChoice.Parse(chosen) : null;
        // Повтор — с того аккаунта, чей это чат (чат принадлежит аккаунту), если он всё ещё работает для продаж.
        if (chat is not null && !await db.ServesAsync(chat.AccountId, TelegramDepartments.Sales, ct))
        {
            throw new ReportValidationException("Чат принадлежит аккаунту Telegram, который работает не для продаж.");
        }

        if (TelegramReportSender.ChatProblem(chat, chat?.AccountId) is { } problem)
        {
            throw new ReportValidationException(problem);
        }

        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.retry", nameof(TelegramReportDelivery), deliveryId.ToString(), new { force }, ct);
        delivery.AccountId = chat!.AccountId;
        delivery.Error = null;
        var job = delivery.Report;
        var period = delivery.Period;
        return ReportCatalog.IsPdf(job)
            ? await weeklyPdf.AttemptAsync(delivery, chat!, scope, retry: true, ct)
            : await sender.AttemptAsync(delivery, chat!, token => sender.BuildAsync(job, scope, period, null, language, token, categories), retry: true, ct);
    }

    /// <summary>
    /// Тест еженедельного PDF — только в выбранный чат (не получателям), с пометкой «ТЕСТОВАЯ ОТПРАВКА»; неполные данные не мешают (пометка в
    /// подписи). Повторов нет: результат сразу; в истории — с этапами, логом и файлом.
    /// </summary>
    public async Task<ReportSendResult> WeeklyTestAsync(WeeklyPdfTestInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var (settings, account, chat) = await TestChatAsync(input.ChatId, ct);
        var language = string.IsNullOrWhiteSpace(input.Language)
            ? null
            : UiLanguage.Normalize(input.Language) ?? throw new ReportValidationException("Язык PDF — ru, uz или uz-Cyrl.");

        var scope = WeeklyScope(input.Role, input.DirectionId, input.RegionId, input.AgentId, input.UserId);
        var delivery = new TelegramReportDelivery
        {
            Report = ReportCatalog.Jobs.First(j => j.Report == ReportType.WeeklyPdf).Code,
            Period = input.Date ?? Today(),
            Trigger = "test",
            DataMode = "real",
            Role = scope.Role,
            ScopeKey = scope.Key,
            AccountId = account,
            ChatId = chat!.Id,
            PeerId = chat.PeerId,
            RecipientTitle = TelegramReportSender.Trim(chat.Title, 255),
            ScopeTitle = "…",
            RegionId = scope.RegionId,
            CreatedById = userId,
        };
        db.TelegramReportDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.weekly_test", nameof(TelegramReportDelivery), delivery.Id.ToString(),
            new { Scope = scope.Key, delivery.Period, language, chat.Title }, ct);
        return await weeklyPdf.AttemptAsync(delivery, chat, scope, retry: false, ct, test: true, language: language ?? settings.Language);
    }

    /// <summary>Область еженедельного PDF: rop — вся страна (РМ без направления), rm — пользователь-РМ или направление, sv — регион, tp — ТП.</summary>
    public static ReportScope WeeklyScope(string? role, Guid? directionId, Guid? regionId, long? agentId, Guid? userId = null) =>
        (role?.Trim().ToLowerInvariant() ?? TelegramReportRoles.Sv) switch
        {
            "rop" => new ReportScope(TelegramReportRoles.Rm),
            TelegramReportRoles.Rm => new ReportScope(TelegramReportRoles.Rm, DirectionId: userId is null ? directionId : null, UserId: userId),
            TelegramReportRoles.Sv => new ReportScope(TelegramReportRoles.Sv, RegionId: regionId ?? throw new ReportValidationException("Выберите регион.")),
            TelegramReportRoles.Tp => new ReportScope(TelegramReportRoles.Tp, AgentId: agentId ?? throw new ReportValidationException("Выберите ТП.")),
            _ => throw new ReportValidationException("Роль — РОП, РМ, СВ или ТП."),
        };

    /// <summary>
    /// Запуск, область, день, момент формирования, язык и категории карточек (отчёт 11) предпросмотра или теста: явно или по получателю.
    /// </summary>
    private async Task<(string Job, ReportScope Scope, DateOnly Date, DateTimeOffset? At, string? Language, IReadOnlyList<CategoryCardPick>? Categories)> TargetAsync(
        ReportPreviewInput input, bool canUseSales, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var info = ReportCatalog.Find(input.Job) ?? throw new ReportValidationException("Выберите отчёт.");
        if (info.Report == ReportType.WeeklyPdf)
        {
            throw new ReportValidationException("Еженедельный PDF — на вкладке «Отчёты PDF»: предпросмотр и скачивание.");
        }

        ReportScope scope;
        string? recipientLanguage = null;
        string? recipientCategories = null;
        if (input.RecipientId is { } recipientId)
        {
            var s = await db.TelegramReportSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == recipientId, ct) ?? throw new KeyNotFoundException();
            scope = ReportScope.Of(s);
            recipientLanguage = s.Language;
            recipientCategories = s.Categories;
        }
        else
        {
            var role = input.Role?.Trim().ToLowerInvariant() ?? TelegramReportRoles.Sv;
            scope = role switch
            {
                TelegramReportRoles.Rm => new ReportScope(role, DirectionId: input.UserId is null ? input.DirectionId : null, UserId: input.UserId),
                TelegramReportRoles.Tp => new ReportScope(role, AgentId: input.AgentId ?? throw new ReportValidationException("Выберите ТП.")),
                TelegramReportRoles.Sv => new ReportScope(role, RegionId: input.RegionId ?? throw new ReportValidationException("Выберите регион."), SupervisorId: input.SupervisorId),
                _ => throw new ReportValidationException("Роль — РМ, СВ или ТП."),
            };
        }

        if (!info.Roles.Contains(scope.Role))
        {
            throw new ReportValidationException("Этот отчёт — не для выбранной роли (напоминание 17:00 — только ТП).");
        }

        var job = await db.TelegramReportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Code == info.Code, ct) ?? ReportCatalog.Default(info);
        var now = ReportSchedules.Local(clock.GetUtcNow(), job.TimeZone);
        var date = input.Date ?? DateOnly.FromDateTime(now.DateTime);
        DateTimeOffset? at = null;
        if (ReportSchedules.ParseTime(input.Time) is { } time)
        {
            at = ReportSchedules.At(date, time, job.TimeZone);
        }
        else if (input.Time is { Length: > 0 })
        {
            throw new ReportValidationException("Время формирования — ЧЧ:ММ.");
        }
        else if (input.Date is { } d && d != DateOnly.FromDateTime(now.DateTime))
        {
            at = ReportSchedules.At(d, job.Time, job.TimeZone); // прошлый день — на время запуска
        }

        // Язык: выбранный в предпросмотре, иначе — получателя (если выбран получатель), иначе — из общих настроек.
        var language = UiLanguage.Normalize(input.Language) ?? recipientLanguage;
        // Категории карточек (и их товары): выбранные в предпросмотре, иначе — получателя, иначе — по умолчанию (решает построитель).
        var categories = input.Categories is { Count: > 0 } picked ? CategoryCardService.Picks(picked, input.Products)
            : recipientCategories is { } own ? CategoryCardChoice.Parse(own) : null;
        return (info.Code, scope, date, at, language, categories);
    }

    private DateOnly Today() => DateOnly.FromDateTime(ReportSchedules.Local(clock.GetUtcNow(), ReportSchedules.DefaultTimeZone).DateTime);

    // ---------- Дневные планы ТП («ТП без заказов») и праздники ----------

    /// <summary>Дневные планы на день: действующие строки и история пересчётов; имена и регионы — из оргструктуры «Продаж» месяца.</summary>
    public async Task<ReportDailyPlans> DailyPlansAsync(DateOnly? date, bool canUseSales, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var day = date ?? Today();
        var rows = await db.TelegramReportDailyPlans.AsNoTracking().Where(p => p.Date == day).OrderBy(p => p.ComputedAt).ToListAsync(ct);
        var (teams, _) = await engine.StructureAsync(day, ct);
        var regionOf = teams.SelectMany(t => t.Agents.Select(a => (a.Id, t.Name))).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Name);
        var ids = rows.Select(r => r.LinkoUserId).Distinct().ToArray();
        var names = (await db.LinkoUsers.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        var userIds = rows.Where(r => r.CreatedById != null).Select(r => r.CreatedById!.Value).Distinct().ToArray();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        ReportDailyPlanView View(TelegramReportDailyPlan p) => new(p.Id, p.LinkoUserId, names.GetValueOrDefault(p.LinkoUserId, $"ТП {p.LinkoUserId}"),
            regionOf.GetValueOrDefault(p.LinkoUserId), p.Date, p.MonthPlanSum, p.FactBeforeSum, p.RemainingSum, p.WorkDaysLeft, p.DailyPlanSum, p.Status, p.Note,
            p.Trigger, p.Reason, p.ComputedAt, p.SupersededAt, p.CreatedById is { } by ? users.GetValueOrDefault(by) : null);
        var monthStart = new DateOnly(day.Year, day.Month, 1);
        var holidays = await dailyPlans.HolidaysAsync(monthStart, monthStart.AddMonths(1).AddDays(-1), ct);
        return new ReportDailyPlans(day, DailyPlanMath.IsWorkingDay(day, holidays), DailyPlanMath.WorkDaysLeft(day, holidays),
            rows.Where(r => r.SupersededAt == null).Select(View).OrderBy(v => v.Region).ThenBy(v => v.Agent).ToList(),
            rows.Where(r => r.SupersededAt != null).Select(View).OrderByDescending(v => v.ComputedAt).ToList());
    }

    /// <summary>Пересчёт администратором с причиной: прежние строки дня остаются историей, новые считаются по текущим данным.</summary>
    public async Task<ReportDailyPlans> RecalculateDailyPlansAsync(DailyPlanRecalcInput input, bool canUseSales, Guid userId, CancellationToken ct)
    {
        if (!canUseSales)
        {
            throw new ReportForbiddenException(NoSales);
        }

        var reason = input.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            throw new ReportValidationException("Укажите причину пересчёта.");
        }

        var day = input.Date ?? Today();
        var added = await dailyPlans.RecalculateAsync(day, input.AgentId, reason[..Math.Min(reason.Length, 300)], userId, ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "telegram.reports.daily_plan_recalculated", nameof(TelegramReportDailyPlan), day.ToString("yyyy-MM-dd"),
            new { input.AgentId, reason, Rows = added.Count }, ct);
        return await DailyPlansAsync(day, true, ct);
    }

    /// <summary>Справочник праздников OneBase за год (нерабочие дни помимо воскресений).</summary>
    public async Task<IReadOnlyList<ReportHolidayView>> HolidaysAsync(int? year, CancellationToken ct)
    {
        var y = year ?? Today().Year;
        var (from, to) = (new DateOnly(y, 1, 1), new DateOnly(y, 12, 31));
        return await db.SalesHolidays.AsNoTracking().Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date)
            .Select(h => new ReportHolidayView(h.Id, h.Date, h.Name)).ToListAsync(ct);
    }

    public async Task<ReportHolidayView> AddHolidayAsync(HolidayInput input, Guid userId, CancellationToken ct)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new ReportValidationException("Укажите название праздника.");
        }

        if (input.Date.DayOfWeek == DayOfWeek.Sunday)
        {
            throw new ReportValidationException("Воскресенье и так нерабочий день — в справочник не нужно.");
        }

        if (await db.SalesHolidays.AnyAsync(h => h.Date == input.Date, ct))
        {
            throw new ReportConflictException("Эта дата уже в справочнике праздников.");
        }

        var row = new SalesHoliday { Date = input.Date, Name = name[..Math.Min(name.Length, 200)], CreatedById = userId };
        db.SalesHolidays.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "sales.holiday_added", nameof(SalesHoliday), row.Id.ToString(), new { row.Date, row.Name }, ct);
        return new ReportHolidayView(row.Id, row.Date, row.Name);
    }

    public async Task DeleteHolidayAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var row = await db.SalesHolidays.FirstOrDefaultAsync(h => h.Id == id, ct) ?? throw new KeyNotFoundException();
        db.SalesHolidays.Remove(row);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, userId.ToString(), "sales.holiday_deleted", nameof(SalesHoliday), id.ToString(), new { row.Date, row.Name }, ct);
    }

    // ---------- История ----------

    public async Task<ReportHistory> HistoryAsync(ReportHistoryQuery query, CancellationToken ct)
    {
        var q = db.TelegramReportDeliveries.AsNoTracking().Where(d => d.Report != null);
        if (query.From is { } from)
        {
            q = q.Where(d => d.Period >= from);
        }

        if (query.To is { } to)
        {
            q = q.Where(d => d.Period <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Report))
        {
            var report = query.Report.Trim();
            q = report.Contains('.') ? q.Where(d => d.Report == report) : q.Where(d => d.Report!.StartsWith(report + "."));
        }

        if (query.RegionId is { } region)
        {
            q = q.Where(d => d.RegionId == region);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            q = q.Where(d => d.Status == query.Status);
        }

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var rows = await q.OrderByDescending(d => d.CreatedAt).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var userIds = rows.Where(r => r.CreatedById != null && r.Trigger != "schedule").Select(r => r.CreatedById!.Value).Distinct().ToArray();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var items = rows.Select(d => new ReportDeliveryView(d.Id, d.CreatedAt, d.Report!, ReportCatalog.ReportTitle(d.Report),
            d.Period, d.Trigger, d.Role, d.RecipientTitle, d.ScopeTitle, d.RegionId, d.Status, d.Attempts, d.SentAt, d.NextAttemptAt, d.Error, d.Pages, d.Bytes, d.Summary,
            d.DataAsOf, d.DurationMs, d.Trigger != "schedule" && d.CreatedById is { } u ? names.GetValueOrDefault(u) : null,
            d.Trigger != "test" && d.Status is TelegramReportSender.Failed or TelegramReportSender.Unknown && ReportScope.Parse(d.ScopeKey) is not null,
            WeeklyPdfService.FilesOf(d).Select((f, i) => new WeeklyPdfFileView(i, f.Kind, f.Name, f.Pages, f.Bytes)).ToList(), d.Stage, d.Log)).ToList();

        var runs = db.TelegramReportRuns.AsNoTracking();
        if (query.From is { } rf)
        {
            runs = runs.Where(r => r.Period >= rf);
        }

        if (query.To is { } rt)
        {
            runs = runs.Where(r => r.Period <= rt);
        }

        var runRows = await runs.OrderByDescending(r => r.StartedAt).Take(40).ToListAsync(ct);
        var runViews = runRows.Select(r => new ReportRunView(r.Id, r.Job, ReportCatalog.Describe(r.Job),
            r.Period, r.ScheduledAt, r.StartedAt, r.FinishedAt, r.Status, r.Planned, r.Sent, r.Failed, r.Skipped, r.Error, r.DataAsOf)).ToList();
        return new ReportHistory(items, total, page, PageSize, runViews);
    }
}
