using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using OneBase.Application.Abstractions;
using OneBase.Application.Telegram;
using OneBase.Application.Telegram.Routing;
using OneBase.Application.Telegram.Incentive;
using OneBase.Application.Telegram.Reports;
using OneBase.Domain.Telegram;
using OneBase.Infrastructure.Linko;
using OneBase.Infrastructure.Persistence;

namespace OneBase.Infrastructure.Telegram.Reports;

/// <summary>
/// Очередь автоотчётов в PostgreSQL. Наступил запуск расписания — строка журнала запусков (один запуск на код и день: второй экземпляр
/// службы его не начнёт) и по строке отправки на каждый чат каждого получателя этого запуска; ключ «запуск × день × чат × область»
/// уникален — человек в двух получателях или повторный круг дубля не создадут. Затем строки отправляются по одной; ошибка одного получателя
/// не останавливает остальных. Запуск, пропущенный дольше CatchUpMinutes (сервер не работал), не отправляется — в журнал «пропущен».
/// «Отправляется» дольше 10 минут (сервер упал посреди отправки) — «неизвестно»: лучше пропуск, чем дубль.
/// </summary>
public sealed class TelegramReportRunner(IServiceScopeFactory scopes, TimeProvider clock, ILogger<TelegramReportRunner> logger)
{
    /// <summary>Пауза между отправками одного аккаунта (в тестах — без ожидания).</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>Обновление данных Linko перед отправкой; в тестах — подставное.</summary>
    public Func<IServiceProvider, CancellationToken, Task>? Refresh { get; set; }

    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    /// <summary>Свежее этого данные Linko перед отправкой не обновляются.</summary>
    public static readonly TimeSpan FreshEnough = TimeSpan.FromMinutes(10);

    /// <summary>На какой день дневные планы ТП уже подготовлены этим экземпляром (строки в базе — защита от повтора при перезапуске).</summary>
    private DateOnly _dailyPlansPreparedFor;

    /// <summary>За какой день итоги акций ноября уже закрыты этим экземпляром (в базе — защита от повтора при перезапуске).</summary>
    private DateOnly _incentiveClosedFor;

    public async Task<int> TickAsync(CancellationToken ct)
    {
        await PrepareDailyPlansAsync(ct);
        await CloseIncentiveDayAsync(ct);
        try
        {
            await EnqueueDueAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Постановка в очередь не удалась (база, данные запуска) — уже поставленное всё равно уходит, итоги запусков подводятся.
            logger.LogWarning(ex, "Автоотчёты: наступившие запуски не поставлены в очередь — следующий круг");
        }

        var sent = await SendPendingAsync(ct);
        await FinishRunsAsync(ct);
        return sent;
    }

    /// <summary>
    /// Утренняя задача дневных планов ТП («ТП без заказов»): с 08:00 по Ташкенту один раз в день — всем ТП оргструктуры; строки уже есть
    /// (перезапуск, второй экземпляр) — ничего не добавляется. Не вышло — журнал и следующий круг.
    /// </summary>
    public async Task PrepareDailyPlansAsync(CancellationToken ct)
    {
        var local = ReportSchedules.Local(clock.GetUtcNow(), ReportSchedules.DefaultTimeZone);
        var today = DateOnly.FromDateTime(local.DateTime);
        if (_dailyPlansPreparedFor == today || TimeOnly.FromDateTime(local.DateTime) < DailyPlanService.MorningAt)
        {
            return;
        }

        using var scope = scopes.CreateScope();
        try
        {
            var added = await scope.ServiceProvider.GetRequiredService<DailyPlanService>().PrepareAsync(today, ct);
            _dailyPlansPreparedFor = today;
            if (added > 0)
            {
                logger.LogInformation("Дневные планы ТП на {Date}: посчитано {Count}", today, added);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Дневные планы ТП на {Date} не посчитаны — следующий круг", today);
        }
    }

    /// <summary>
    /// Закрытие дня акций ноября: с 19:00 по Ташкенту (пн–сб) один раз в день — итоги ТП оргструктуры и победители TW-01 в историю, в субботу —
    /// список спящих на следующую неделю. Не зависит от получателей и включённых запусков: работает, пока акция включена. Не вышло — журнал и
    /// следующий круг.
    /// </summary>
    public async Task CloseIncentiveDayAsync(CancellationToken ct)
    {
        var local = ReportSchedules.Local(clock.GetUtcNow(), ReportSchedules.DefaultTimeZone);
        var today = DateOnly.FromDateTime(local.DateTime);
        if (_incentiveClosedFor == today || today.DayOfWeek == DayOfWeek.Sunday || TimeOnly.FromDateTime(local.DateTime) < IncentiveResultsService.CloseAt)
        {
            return;
        }

        using var scope = scopes.CreateScope();
        try
        {
            var (teams, _) = await scope.ServiceProvider.GetRequiredService<ReportEngine>().StructureAsync(today, ct);
            var participants = teams.SelectMany(t => t.Agents).Select(a => a.Id).Distinct().ToList();
            var closed = await scope.ServiceProvider.GetRequiredService<IncentiveResultsService>().CloseDueAsync(today, participants, ct);
            _incentiveClosedFor = today;
            if (closed is not null)
            {
                logger.LogInformation("Акция {Program}: день {Date} закрыт — итогов ТП {Count}{Sleeping}", closed.Program, closed.Date, closed.Written,
                    closed.Sleeping is { } r ? $"; спящие на неделю: +{r.Added} −{r.Removed}, в списке {r.Active}" : "");
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Итоги акции за {Date} не закрыты — следующий круг", today);
        }
    }

    /// <summary>Наступившие запуски → журнал запусков и строки отправок «в очереди»; пропущенные после простоя — «пропущен».</summary>
    public async Task<int> EnqueueDueAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var now = clock.GetUtcNow();
        await db.TelegramReportDeliveries.Where(d => d.Status == TelegramReportSender.Sending && d.LastAttemptAt < now - TelegramRules.StaleSending)
            .ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, TelegramReportSender.Unknown).SetProperty(d => d.NextAttemptAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, "Неизвестно, дошёл ли отчёт: сервер прервал отправку. Автоповтора нет, чтобы не отправить дважды — проверьте чат и при необходимости отправьте вручную."), ct);
        // Строки прежнего вида дневного отчёта, оставшиеся в очереди при обновлении, — не отправляются.
        await db.TelegramReportDeliveries.Where(d => d.Report == null && d.Status == TelegramReportSender.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, TelegramReportSender.Skipped).SetProperty(d => d.NextAttemptAt, (DateTimeOffset?)null)
                .SetProperty(d => d.Error, "Автоотчёты обновлены: отправка прежнего вида отменена."), ct);

        var settings = await db.TelegramReportSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        // В порядке каталога: запуски в одно время ставятся в очередь (и уходят) по порядку — карточка акции 18:00 после «Поля боя».
        var jobs = (await db.TelegramReportJobs.AsNoTracking().Where(j => j.Enabled).ToListAsync(ct)).OrderBy(j => ReportCatalog.Order(j.Code)).ToList();
        var added = 0;
        var refreshed = false;
        foreach (var job in jobs)
        {
            try
            {
                if (ReportCatalog.Find(job.Code) is not { } info)
                {
                    continue;
                }

                if (ReportSchedules.Missed(job, now) is { } missed && !await db.TelegramReportRuns.AnyAsync(r => r.Job == job.Code && r.Period == missed.Period, ct))
                {
                    await CreateRunAsync(db, new TelegramReportRun
                    {
                        Job = job.Code, Period = missed.Period, ScheduledAt = missed.At, StartedAt = now, FinishedAt = now, Status = "skipped",
                        Error = $"Сервер не работал в {ReportSchedules.Local(missed.At, job.TimeZone):dd.MM HH:mm}: отчёт старше {job.CatchUpMinutes} мин не отправлен.",
                    }, ct);
                }

                if (ReportSchedules.Due(job, now) is not { } slot)
                {
                    continue;
                }

                var run = await db.TelegramReportRuns.FirstOrDefaultAsync(r => r.Job == job.Code && r.Period == slot.Period, ct);
                if (run is { Status: "skipped" })
                {
                    continue; // запуск пропущен после простоя — не отправляется
                }

                if (settings?.AccountId is not { } account)
                {
                    if (run is null)
                    {
                        await CreateRunAsync(db, new TelegramReportRun
                        {
                            Job = job.Code, Period = slot.Period, ScheduledAt = slot.At, StartedAt = now, FinishedAt = now, Status = "failed",
                            Error = "Не выбран аккаунт Telegram автоотчётов — «Автоматические отчёты → Расписание».",
                        }, ct);
                    }

                    continue;
                }

                if (run is null)
                {
                    if (settings.RefreshBeforeSend && !refreshed)
                    {
                        await RefreshAsync(sp, ct);
                        refreshed = true;
                    }

                    run = await CreateRunAsync(db, new TelegramReportRun { Job = job.Code, Period = slot.Period, ScheduledAt = slot.At, StartedAt = now }, ct);
                    if (run is null)
                    {
                        continue; // запуск начал другой экземпляр службы
                    }

                    run.DataAsOf = await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "orders").Select(s => s.LastSuccessAt).FirstOrDefaultAsync(ct);
                    await db.SaveChangesAsync(ct);
                }

                var queued = await EnqueueRunAsync(db, run, info, account, ct);
                if (queued > 0 && run.Status != "running")
                {
                    // Получатель добавлен, пока не прошло время догона: запуск снова идёт.
                    run.Status = "running";
                    run.FinishedAt = null;
                    await db.SaveChangesAsync(ct);
                }

                added += queued;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Сбой одного запуска (данные, база) не мешает остальным: в журнал, следующий круг попробует снова.
                logger.LogWarning(ex, "Автоотчёт {Job}: запуск не поставлен в очередь — следующий круг", job.Code);
                db.ChangeTracker.Clear();
            }
        }

        return added;
    }

    /// <summary>
    /// Строки отправок запуска: каждый включённый получатель с этим запуском × каждый его аккаунт («Отправлять через», без отметок — основной
    /// аккаунт main) × каждый его чат в диалогах этого аккаунта (тот же человек или группа по PeerId); ключ — запуск, день, чат, область. Чат,
    /// которого аккаунт не видит, в очередь не ставится — причина у получателя в «Требуют внимания».
    /// </summary>
    private async Task<int> EnqueueRunAsync(OneBaseDbContext db, TelegramReportRun run, ReportJobInfo info, Guid main, CancellationToken ct)
    {
        var recipients = (await db.TelegramReportSubscriptions.AsNoTracking().Include(s => s.Chats).Where(s => s.Enabled).ToListAsync(ct))
            .Where(s => ReportCatalog.Parse(s.Reports).Contains(info.Code) && info.Roles.Contains(s.Role))
            .ToList();
        var chosenIds = recipients.SelectMany(r => r.Chats.Select(c => c.ChatId)).Distinct().ToArray();
        var chosen = await db.TelegramChats.AsNoTracking().Where(c => chosenIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var accounts = recipients.SelectMany(r => ReportAccounts.Of(r, main)).Distinct().ToArray();
        var peers = chosen.Values.Select(c => c.PeerId).Distinct().ToArray();
        var known = await db.TelegramChats.AsNoTracking().Where(c => accounts.Contains(c.AccountId) && peers.Contains(c.PeerId)).ToListAsync(ct);
        var done = (await db.TelegramReportDeliveries.AsNoTracking()
                .Where(d => d.Trigger == "schedule" && d.Report == info.Code && d.Period == run.Period && d.ChatId != null)
                .Select(d => new { Chat = d.ChatId!.Value, d.ScopeKey }).ToListAsync(ct))
            .Select(d => (d.Chat, d.ScopeKey ?? ""))
            .ToHashSet();
        var added = 0;
        foreach (var recipient in recipients)
        {
            var key = ReportScope.Of(recipient).Key;
            var own = recipient.Chats.Select(c => chosen.GetValueOrDefault(c.ChatId)).Where(c => c is not null).Select(c => c!).ToList();
            var targets = ReportAccounts.Targets(ReportAccounts.Of(recipient, main), own, known).Targets;
            foreach (var target in targets.Where(t => done.Add((t.Chat!.Id, key))))
            {
                db.TelegramReportDeliveries.Add(new TelegramReportDelivery
                {
                    Report = info.Code,
                    RunId = run.Id,
                    Period = run.Period,
                    Trigger = "schedule",
                    DataMode = "real",
                    SubscriptionId = recipient.Id,
                    Role = recipient.Role,
                    ScopeKey = key,
                    AccountId = target.Account,
                    ChatId = target.Chat!.Id,
                    RecipientTitle = "…",
                    ScopeTitle = "…",
                    RegionId = recipient.RegionId,
                    SupervisorId = recipient.SupervisorId,
                    CreatedById = recipient.CreatedById,
                });
                try
                {
                    await db.SaveChangesAsync(ct);
                    added++;
                }
                catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Эту строку уже поставил другой экземпляр или прошлый круг — второй раз не отправляем.
                    Detach(db);
                }
            }
        }

        if (added > 0)
        {
            logger.LogInformation("Автоотчёт {Job} за {Period}: в очередь {Count} отправок", info.Code, run.Period, added);
        }

        return added;
    }

    private static async Task<TelegramReportRun?> CreateRunAsync(OneBaseDbContext db, TelegramReportRun run, CancellationToken ct)
    {
        db.TelegramReportRuns.Add(run);
        try
        {
            await db.SaveChangesAsync(ct);
            return run;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            Detach(db);
            return null;
        }
    }

    private static void Detach(OneBaseDbContext db)
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Свежие заказы и визиты перед отправкой: последнее обновление старше 10 минут — обычное обновление Linko (идёт плановое — дождаться,
    /// до 10 минут). Linko недоступен — отчёт уйдёт по последним данным с пометкой «данные на …» или «неполные данные».
    /// </summary>
    private async Task RefreshAsync(IServiceProvider sp, CancellationToken ct)
    {
        if (Refresh is { } refresh)
        {
            await refresh(sp, ct);
            return;
        }

        var db = sp.GetRequiredService<IAppDbContext>();
        var last = await db.LinkoSyncStates.AsNoTracking().Where(s => s.Entity == "orders").Select(s => s.LastSuccessAt).FirstOrDefaultAsync(ct);
        if (last is { } l && clock.GetUtcNow() - l < FreshEnough)
        {
            return;
        }

        var coordinator = sp.GetService<LinkoSyncCoordinator>();
        if (coordinator is null)
        {
            return;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromMinutes(10));
            if (await coordinator.RunAsync(LinkoSyncMode.Incremental, limit.Token) is null)
            {
                // Идёт другое обновление (плановое в 11:00 / 17:00) — дождаться его.
                while (coordinator.IsRunning && !limit.IsCancellationRequested)
                {
                    await Delay(TimeSpan.FromSeconds(15), limit.Token);
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Автоотчёты: данные Linko перед отправкой не обновились — отчёты уйдут по последним данным");
        }
    }

    /// <summary>Отправить готовые строки (по расписанию и ручные с повтором) по одной, с паузой. Возвращает, сколько ушло.</summary>
    public async Task<int> SendPendingAsync(CancellationToken ct)
    {
        var sent = 0;
        var tried = new HashSet<Guid>();
        while (!ct.IsCancellationRequested)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<IAppDbContext>();
            var now = clock.GetUtcNow();
            var delivery = await db.TelegramReportDeliveries
                .Where(d => d.Status == TelegramReportSender.Pending && d.Report != null && d.ChatId != null && (d.NextAttemptAt == null || d.NextAttemptAt <= now)
                            && !tried.Contains(d.Id))
                .OrderBy(d => d.CreatedAt)
                .FirstOrDefaultAsync(ct);
            if (delivery is null)
            {
                return sent;
            }

            tried.Add(delivery.Id);
            ReportSendResult result;
            try
            {
                result = await ProcessAsync(sp, delivery, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Сбой до отправки (проверки получателя, аккаунта, чата) раньше обрывал круг, а строка оставалась первой в очереди — за ней не
                // уходило ничего. Теперь строка — «ошибка» с причиной, очередь идёт дальше.
                logger.LogError(ex, "Автоотчёт {Delivery}: строка отправки не обработана", delivery.Id);
                await FailQuietlyAsync(delivery.Id, ct);
                continue;
            }

            if (result.Status == TelegramReportSender.Sent)
            {
                sent++;
                await Delay(Pause, ct);
            }
        }

        return sent;
    }

    /// <summary>Строка, на которой упала обработка, — «ошибка» (в своей области: прежний контекст мог остаться в сломанном состоянии).</summary>
    private async Task FailQuietlyAsync(Guid id, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
            await db.TelegramReportDeliveries.Where(d => d.Id == id && (d.Status == TelegramReportSender.Pending || d.Status == TelegramReportSender.Sending))
                .ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, TelegramReportSender.Failed).SetProperty(d => d.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(d => d.Error, "Внутренняя ошибка OneBase при подготовке отправки — подробности в журнале сервера; «Повторить» в «Истории»."), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Автоотчёт {Delivery}: статус «ошибка» не записан", id);
        }
    }

    /// <summary>
    /// Строка отправки: получатель ещё включён и подписан, аккаунт подключён, чат доступен (иначе — «пропущено» с причиной), отчёт области
    /// (область — из ключа строки: права проверяются при построении) и отправка.
    /// </summary>
    private static async Task<ReportSendResult> ProcessAsync(IServiceProvider sp, TelegramReportDelivery delivery, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IAppDbContext>();
        var sender = sp.GetRequiredService<TelegramReportSender>();
        var chat = await db.TelegramChats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == delivery.ChatId, ct);
        delivery.RecipientTitle = TelegramReportSender.Trim(chat?.Title ?? "—", 255);
        if (delivery.SubscriptionId is { } subscriptionId)
        {
            var subscription = await db.TelegramReportSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == subscriptionId, ct);
            if (subscription is null || !subscription.Enabled || (delivery.Trigger == "schedule" && !ReportCatalog.Parse(subscription.Reports).Contains(delivery.Report!)))
            {
                return await sender.SkipAsync(delivery, subscription is null ? "Получатель удалён." : "Получатель отключён или отписан от этого отчёта.");
            }
        }

        if (ReportScope.Parse(delivery.ScopeKey) is not { } scope)
        {
            return await sender.FailAsync(delivery, "Область отчёта не определена.");
        }

        // Аккаунт — тот, чей это чат: строка поставлена для одного из аккаунтов получателя («Отправлять через»).
        if (chat is null)
        {
            return await sender.SkipAsync(delivery, TelegramReportSender.ChatProblem(null, null)!);
        }

        delivery.AccountId = chat.AccountId;
        var account = await db.TelegramAccounts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == chat.AccountId, ct);
        if (account is not { Status: TelegramAccountStatus.Connected })
        {
            return await sender.FailAsync(delivery, account is null
                ? "Аккаунт Telegram удалён — выберите другой в «Отправлять через» у получателя."
                : $"Аккаунт Telegram «{account.Name}» не подключён — «Настройки → Telegram → Подключение».");
        }

        if (!await db.ServesAsync(account.Id, TelegramDepartments.Sales, ct))
        {
            return await sender.SkipAsync(delivery, $"Аккаунт Telegram «{account.Name}» работает не для продаж — выберите другой в «Отправлять через» у получателя.");
        }

        if (delivery.SubscriptionId is { } owner)
        {
            // Галочку аккаунта сняли (или сменили основной аккаунт) после постановки в очередь — с него уже не отправляем.
            var main = await db.TelegramReportSettings.AsNoTracking().Select(x => x.AccountId).FirstOrDefaultAsync(ct);
            var picked = await db.TelegramReportSubscriptions.AsNoTracking().Where(x => x.Id == owner).Select(x => x.AccountIds).FirstOrDefaultAsync(ct) ?? [];
            if (!ReportAccounts.Of(picked, main).Contains(account.Id))
            {
                return await sender.SkipAsync(delivery, $"Аккаунт Telegram «{account.Name}» убран у получателя из «Отправлять через».");
            }
        }

        if (TelegramReportSender.ChatProblem(chat, account.Id) is { } problem)
        {
            return await sender.SkipAsync(delivery, problem);
        }

        var job = delivery.Report!;
        var period = delivery.Period;
        if (ReportCatalog.IsPdf(job))
        {
            // Еженедельный PDF: отчёт за последнюю полную неделю дня запуска, документом с подписью; файлы — в хранилище.
            return await sp.GetRequiredService<WeeklyPdfService>().AttemptAsync(delivery, chat, scope, retry: true, ct);
        }

        // Язык картинок и категории карточек получателя (если заданы), иначе — из общих настроек.
        var recipient = delivery.SubscriptionId is { } sid
            ? await db.TelegramReportSubscriptions.AsNoTracking().Where(x => x.Id == sid).Select(x => new { x.Language, x.Categories }).FirstOrDefaultAsync(ct)
            : null;
        var categories = recipient?.Categories is { } chosen ? CategoryCardChoice.Parse(chosen) : null;
        return await sender.AttemptAsync(delivery, chat, token => sender.BuildAsync(job, scope, period, null, recipient?.Language, token, categories), retry: true, ct);
    }

    /// <summary>Итог запуска без отправок: ни у одного включённого получателя его роли запуск не отмечен.</summary>
    public const string NoSubscribers =
        "Ни у одного включённого получателя этот отчёт не отмечен — отметьте его в «Получателях» (выбрать получателей → «Включить отчёт»).";

    /// <summary>Итог запуска без отправок: получатели с отчётом есть, но их чатов не видит ни один аккаунт отправки.</summary>
    public const string NoVisibleChat =
        "Получатели с этим отчётом есть, но их чаты не видит аккаунт отправки — проверьте чаты и «Отправлять через» у получателей.";

    /// <summary>Почему запуск никому не ушёл: отчёт никому не отмечен или чаты отмеченных не видит аккаунт отправки.</summary>
    public static string NoTargets(string job, IEnumerable<(string Role, IReadOnlyList<string> Reports)> enabledRecipients) =>
        ReportCatalog.Find(job) is { } info && enabledRecipients.Any(r => info.Roles.Contains(r.Role) && r.Reports.Contains(job)) ? NoVisibleChat : NoSubscribers;

    /// <summary>
    /// Запуски, у которых не осталось отправок в очереди: итог (done / partial) и счётчики; без отправок — причина (никому не отмечен или чаты
    /// не видны аккаунту), а не общее «нет получателей».
    /// </summary>
    public async Task FinishRunsAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var now = clock.GetUtcNow();
        List<(string Role, IReadOnlyList<string> Reports)>? recipients = null;
        foreach (var run in await db.TelegramReportRuns.Where(r => r.Status == "running").ToListAsync(ct))
        {
            var statuses = await db.TelegramReportDeliveries.AsNoTracking().Where(d => d.RunId == run.Id).Select(d => d.Status).ToListAsync(ct);
            run.Planned = statuses.Count;
            run.Sent = statuses.Count(s => s == TelegramReportSender.Sent);
            run.Failed = statuses.Count(s => s is TelegramReportSender.Failed or TelegramReportSender.Unknown);
            run.Skipped = statuses.Count(s => s == TelegramReportSender.Skipped);
            if (statuses.Any(s => s is TelegramReportSender.Pending or TelegramReportSender.Sending))
            {
                continue;
            }

            run.Status = run.Failed > 0 ? "partial" : "done";
            run.FinishedAt = now;
            if (run.Planned == 0)
            {
                recipients ??= (await db.TelegramReportSubscriptions.AsNoTracking().Where(x => x.Enabled).Select(x => new { x.Role, x.Reports }).ToListAsync(ct))
                    .Select(x => (x.Role, ReportCatalog.Parse(x.Reports))).ToList();
                run.Error = NoTargets(run.Job, recipients);
            }
            else
            {
                run.Error = null;
            }
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Фоновая служба автоотчётов: раз в 30 секунд — наступившие запуски, очередь отправки, итоги запусков. В среде, где Telegram выключен
/// (локально: Telegram:Enabled=false — аккаунт работает на проде), не запускается: две копии одной сессии разорвали бы её.
/// </summary>
internal sealed class TelegramReportWorker(TelegramReportRunner runner, IConfiguration config, ILogger<TelegramReportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!WTelegramGateway.Enabled(config))
        {
            logger.LogInformation("Автоотчёты: Telegram выключен в этой среде (Telegram:Enabled=false)");
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do
            {
                try
                {
                    await runner.TickAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // Обрыв сети или базы — не остановка сервера: в журнал, следующий круг через 30 с.
                    logger.LogWarning(ex, "Автоотчёты: круг не выполнен");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // остановка сервера
        }
    }
}
