using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Sales;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.WorkTime;
using OneBase.Application.Security;
using OneBase.Domain.Identity;
using OneBase.Domain.Sales;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Рабочее время ТП на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): начало и окончание дня — первый и последний визит
/// Linko, исправления руководителя сильнее Linko (одно действующее на день и вид — и в базе) и с историей, графики с историей, разовые
/// изменения, опоздания / ранний уход / отсутствие в таблице дня и отчёте, права по охвату продаж, уведомления без повторов (ранний уход — по
/// последнему визиту), роль «Торговый представитель».
/// «Сейчас» — сегодня 10:00 по Ташкенту (часы теста).
/// </summary>
public class SalesWorkTimeDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private sealed record Org(string S, Guid A1, Guid B1, long Agent1, long Agent2, Guid RmA, Guid RmB, Guid Tp1, Guid Admin);

    private static long _ids = 870_000_000;

    private static readonly DateOnly Today = FieldClock.Today;

    private static DateTimeOffset Local(DateOnly day, int h, int m) => new(day.ToDateTime(new TimeOnly(h, m)), FieldClock.Offset);

    private static readonly WorkDayInput Shift9to18 = new(true, "09:00", "18:00", "13:00", "14:00");

    private static WorkDayInput[] EveryDay(WorkDayInput day) => Enumerable.Repeat(day, 7).ToArray();

    private async Task<Org> SeedAsync()
    {
        fixture.Clock.Now = Local(Today, 10, 0).ToUniversalTime();
        var s = Guid.NewGuid().ToString("N")[..6];
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OneBaseDbContext>();
        var dirA = new SalesDirection { Name = $"Восток {s}", ManagerName = "РМ Восток" };
        var dirB = new SalesDirection { Name = $"Запад {s}", ManagerName = "РМ Запад" };
        var a1 = new SalesRegion { LinkoBranchId = Interlocked.Increment(ref _ids), Name = $"Самарканд {s}", Direction = dirA, SupervisorName = $"СВР Самарканд {s}" };
        var b1 = new SalesRegion { LinkoBranchId = Interlocked.Increment(ref _ids), Name = $"Бухара {s}", Direction = dirB };
        db.SalesDirections.AddRange(dirA, dirB);
        db.SalesRegions.AddRange(a1, b1);
        var (agent1, agent2) = (Interlocked.Increment(ref _ids), Interlocked.Increment(ref _ids));
        db.LinkoUsers.AddRange(new LinkoUser { Id = agent1, FirstName = "Азиз", SecondName = $"Каримов {s}", IsActive = true, JobName = "Агент" },
            new LinkoUser { Id = agent2, FirstName = "Бобур", SecondName = $"Алиев {s}", IsActive = true, JobName = "Агент" });
        db.SalesAgentProfiles.AddRange(new SalesAgentProfile { LinkoUserId = agent1, Region = a1 }, new SalesAgentProfile { LinkoUserId = agent2, Region = b1 });
        foreach (var (agent, region) in new[] { (agent1, a1), (agent2, b1) })
        {
            var id = Interlocked.Increment(ref _ids);
            var at = Today.ToDateTime(new TimeOnly(8, 0));
            db.LinkoOrders.Add(new LinkoOrder
            {
                Id = id, CreatedAt = at, CreatedDate = Today, AcceptedAt = at, AcceptedDate = Today, Status = "delivered", MarketId = id, BranchId = region.LinkoBranchId,
                BranchName = region.Name, AgentId = agent, TotalPrice = 100_000, TotalWeight = 5,
            });
            db.LinkoOrderLines.Add(new LinkoOrderLine { Id = id, OrderId = id, ProductId = 100, Amount = 5, Price = 20_000, TotalPrice = 100_000, TotalWeight = 5 });
        }

        User Person(string login) => new() { Login = $"{login}-{s}", FullName = $"{login} {s}", IsActive = true };
        var users = new[] { Person("rm-a"), Person("rm-b"), Person("tp-1"), Person("admin") };
        db.Users.AddRange(users);
        db.SalesUserScopes.AddRange(
            new SalesUserScope { UserId = users[0].Id, Level = SalesScopeLevel.Rm, DirectionIds = [dirA.Id] },
            new SalesUserScope { UserId = users[1].Id, Level = SalesScopeLevel.Rm, DirectionIds = [dirB.Id] },
            new SalesUserScope { UserId = users[2].Id, Level = SalesScopeLevel.Agent, AgentId = agent1 });
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<SalesCacheSignal>().Invalidate();
        await SettingsAsync(scope.ServiceProvider, users[3].Id);
        await SyncedAsync(db, Local(Today, 10, 0));
        return new Org(s, a1.Id, b1.Id, agent1, agent2, users[0].Id, users[1].Id, users[2].Id, users[3].Id);
    }

    private static Task<WorkTimeSettingsView> SettingsAsync(IServiceProvider sp, Guid actor, int remindStart = 15) =>
        sp.GetRequiredService<SalesWorkTimeService>().SaveSettingsAsync(actor, new WorkSettingsInput(5, 5, 15, true, true, true, remindStart, 10), default);

    private static async Task SyncedAsync(OneBaseDbContext db, DateTimeOffset at)
    {
        var row = await db.LinkoSyncStates.FirstOrDefaultAsync(s => s.Entity == "visits");
        if (row is null)
        {
            db.LinkoSyncStates.Add(new LinkoSyncState { Entity = "visits", LastSuccessAt = at.ToUniversalTime() });
        }
        else
        {
            row.LastSuccessAt = at.ToUniversalTime();
        }

        await db.SaveChangesAsync();
    }

    private async Task<T> With<T>(Func<IServiceProvider, SalesWorkTimeService, Task<T>> act)
    {
        using var scope = fixture.Services.CreateScope();
        return await act(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<SalesWorkTimeService>());
    }

    private Task<SalesScope> ScopeOf(Guid user) => With((sp, _) => sp.GetRequiredService<SalesAccess>().ScopeAsync(user, default));

    private Task VisitsAsync(long agent, DateOnly day, params (int H, int M)[] times) => With(async (sp, _) =>
    {
        var db = sp.GetRequiredService<OneBaseDbContext>();
        foreach (var (h, m) in times)
        {
            var id = Interlocked.Increment(ref _ids);
            db.LinkoVisits.Add(new LinkoVisit { Id = id, Date = day.ToDateTime(new TimeOnly(h, m)), Day = day, Status = "done", IsInPlan = true, MarketId = id, UserId = agent });
        }

        return await db.SaveChangesAsync();
    });

    private Task<WorkDayRow> RowAsync(long agent) =>
        With(async (_, s) => (await s.DayAsync(SalesScope.Organization, Today, new WorkFilter(AgentId: agent), default)).Rows.Single());

    [PostgresFact]
    public async Task Day_starts_with_the_first_linko_visit_and_a_manager_correction_overrides_it_keeping_the_history()
    {
        var org = await SeedAsync();
        await With((_, s) => s.SetScheduleAsync(org.Admin, SalesScope.Organization, new WorkScheduleInput([org.Agent1], Today, EveryDay(Shift9to18)), default));
        await VisitsAsync(org.Agent1, Today, (9, 20), (9, 50));

        // Сегодня 10:00: начало — первый визит 09:20 (опоздание 20 мин), окончания нет — смена идёт; последний визит — только для сведения.
        var row = await RowAsync(org.Agent1);
        Assert.Equal((WorkDayStatus.Working, "09:20", "linko", 20, null, "09:50"),
            (row.Status, row.Start?.Time, row.Start?.Source, row.LateMinutes, row.End, row.LastLinkoMark));

        await Assert.ThrowsAsync<FieldValidationException>(() =>
            With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(Today, "start", "09:00", " "), default)));
        var first = await With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(Today, "start", "09:00", "Был на складе, визит не отметил"), default));
        Assert.Equal(("start", "09:00"), (first.Kind, first.Time));
        row = await RowAsync(org.Agent1);
        Assert.Equal(("09:00", "correction", 0), (row.Start?.Time, row.Start?.Source, row.LateMinutes)); // исправление сильнее Linko

        // Мимо сервиса база не примет второе действующее исправление того же вида.
        await Assert.ThrowsAsync<DbUpdateException>(() => With(async (sp, _) =>
        {
            var db = sp.GetRequiredService<OneBaseDbContext>();
            db.SalesWorkEvents.Add(new SalesWorkEvent { LinkoUserId = org.Agent1, Date = Today, Kind = SalesWorkEventKind.Start, At = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync();
        }));

        // Новое исправление отменяет прежнее — оба в истории.
        await With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(Today, "start", "08:55", "Уточнил время"), default));
        var view = await With(async (_, s) => await s.AgentAsync((await s.VisibleAgentAsync(SalesScope.Organization, org.Agent1, Today, default))!, Today, Today, false, true, default));
        Assert.Equal(2, view.Events.Count);
        var cancelled = Assert.Single(view.Events, e => e.CancelledAt is not null);
        Assert.Equal("09:00", cancelled.Time);
        Assert.StartsWith("Исправлено: Уточнил время", cancelled.CancelReason);
        Assert.Equal("08:55", view.Today.Start!.Time);

        // Отменили исправление — факт снова из Linko.
        var active = Assert.Single(view.Events, e => e.CancelledAt is null);
        await With(async (_, s) => await s.CancelEventAsync(org.RmA, active.Id, "Ошибся ТП", (_, _) => Task.FromResult(true), default));
        Assert.Equal(("09:20", "linko"), ((await RowAsync(org.Agent1)).Start?.Time, (await RowAsync(org.Agent1)).Start?.Source));
    }

    [PostgresFact]
    public async Task Corrected_end_must_follow_the_first_linko_visit_when_the_start_is_not_corrected()
    {
        var org = await SeedAsync();
        await VisitsAsync(org.Agent2, Today, (9, 30));
        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today, "end", "09:15", "Ушёл раньше"), default)));
        Assert.Contains("первого визита в Linko в 09:30", error.Message);

        var end = await With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today, "end", "09:45", "Ушёл к врачу"), default));
        Assert.Equal(("end", "09:45"), (end.Kind, end.Time));
        var row = await RowAsync(org.Agent2);
        Assert.Equal(("09:30", "linko", "09:45", "correction"), (row.Start?.Time, row.Start?.Source, row.End?.Time, row.End?.Source));
    }

    [PostgresFact]
    public async Task Corrections_are_checked_against_linko_visits_and_a_supervisor_never_changes_his_own_day()
    {
        var org = await SeedAsync();
        await VisitsAsync(org.Agent2, Today, (9, 10), (9, 50));

        // Начало — раньше последнего визита (иначе окончание по визиту отбросилось бы); окончание дня без визитов — только после начала.
        var late = await Assert.ThrowsAsync<FieldValidationException>(() =>
            With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today, "start", "09:50", "Опечатка"), default)));
        Assert.Contains("последнего визита в Linko в 09:50", late.Message);
        var noStart = await Assert.ThrowsAsync<FieldValidationException>(() =>
            With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(Today, "end", "09:30", "Ушёл"), default)));
        Assert.Contains("сначала исправьте начало", noStart.Message);
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today.AddYears(-2), "start", "09:00", "Архив"), default)));
        await Assert.ThrowsAsync<FieldValidationException>(() => With((_, s) => Task.FromResult(s.Period(new DateOnly(1, 1, 1), Today))));

        // Замена исправления с причиной в 500 знаков: «Исправлено: …» у прежней записи — в пределах колонки (не 500 от базы).
        var reason = new string('я', 500);
        await With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today, "start", "09:00", reason), default));
        await With((_, s) => s.CorrectAsync(org.RmB, org.Agent2, new WorkCorrectionInput(Today, "start", "09:05", reason), default));
        var replaced = await With((sp, _) => sp.GetRequiredService<OneBaseDbContext>().SalesWorkEvents
            .SingleAsync(e => e.LinkoUserId == org.Agent2 && e.CancelledAt != null));
        Assert.Equal(500, replaced.CancelReason!.Length);

        // СВР, чей сотрудник Linko — в списке ТП: свои график и отметки меняет вышестоящий.
        var self = new SalesScope(SalesScopeLevel.Supervisor, new HashSet<Guid>(), new HashSet<Guid> { org.B1 }, null, SelfId: org.Agent2);
        await Assert.ThrowsAsync<FieldForbiddenException>(() =>
            With((_, s) => s.SetScheduleAsync(org.RmB, self, new WorkScheduleInput([org.Agent2], Today, EveryDay(Shift9to18)), default)));
    }

    [PostgresFact]
    public async Task Agent_without_activity_this_month_is_taken_from_last_month()
    {
        var org = await SeedAsync();
        var lastMonth = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1).AddDays(4);
        var agent3 = Interlocked.Increment(ref _ids);
        await With(async (sp, _) =>
        {
            // ТП 3 продавал в прошлом месяце, а в этом ещё ничего (1-е число утром или не выходил): в таблице дня он есть — по прошлому месяцу.
            var db = sp.GetRequiredService<OneBaseDbContext>();
            var a1 = await db.SalesRegions.SingleAsync(r => r.Id == org.A1);
            db.LinkoUsers.Add(new LinkoUser { Id = agent3, FirstName = "Вали", SecondName = "Прошлый", IsActive = true, JobName = "Агент" });
            db.SalesAgentProfiles.Add(new SalesAgentProfile { LinkoUserId = agent3, Region = a1 });
            var id = Interlocked.Increment(ref _ids);
            var at = lastMonth.ToDateTime(new TimeOnly(8, 0));
            db.LinkoOrders.Add(new LinkoOrder
            {
                Id = id, CreatedAt = at, CreatedDate = lastMonth, AcceptedAt = at, AcceptedDate = lastMonth, Status = "delivered", MarketId = id,
                BranchId = a1.LinkoBranchId, BranchName = a1.Name, AgentId = agent3, TotalPrice = 100_000, TotalWeight = 5,
            });
            db.LinkoOrderLines.Add(new LinkoOrderLine { Id = id, OrderId = id, ProductId = 100, Amount = 5, Price = 20_000, TotalPrice = 100_000, TotalWeight = 5 });
            var saved = await db.SaveChangesAsync();
            sp.GetRequiredService<SalesCacheSignal>().Invalidate();
            return saved;
        });

        var rmA = await ScopeOf(org.RmA);
        var rmB = await ScopeOf(org.RmB);
        Assert.Contains(agent3, (await With((_, s) => s.DayAsync(rmA, Today, new WorkFilter(), default))).Rows.Select(r => r.AgentId));
        Assert.NotNull(await With((_, s) => s.VisibleAgentAsync(rmA, agent3, Today, default)));
        Assert.Null(await With((_, s) => s.VisibleAgentAsync(rmB, agent3, Today, default)));
        // ТП, который в этом месяце уже есть, по прошлому месяцу не добавляется ни к кому.
        Assert.Null(await With((_, s) => s.VisibleAgentAsync(rmA, org.Agent2, Today, default)));
    }

    [PostgresFact]
    public async Task Schedule_versions_and_day_overrides_keep_history_and_drive_the_plan()
    {
        var org = await SeedAsync();
        var admin = SalesScope.Organization;
        Assert.Equal(2, await With((_, s) => s.SetScheduleAsync(org.Admin, admin, new WorkScheduleInput([org.Agent1, org.Agent2], Today.AddDays(-7), EveryDay(Shift9to18)), default)));
        await With((_, s) => s.SetScheduleAsync(org.Admin, admin,
            new WorkScheduleInput([org.Agent1], Today, EveryDay(new WorkDayInput(true, "10:00", "19:00")), Note: "Летний график"), default));
        await Assert.ThrowsAsync<FieldValidationException>(() => With((_, s) => s.SetScheduleAsync(org.Admin, admin,
            new WorkScheduleInput([org.Agent1], Today, EveryDay(new WorkDayInput(true, "19:00", "10:00"))), default)));

        var view = await With(async (_, s) => await s.AgentAsync((await s.VisibleAgentAsync(admin, org.Agent1, Today, default))!, Today.AddDays(-2), Today, false, true, default));
        Assert.Equal(2, view.History.Count);
        Assert.Equal("Пн–Вс 10:00–19:00", view.Current!.Title);
        Assert.Equal("Летний график", view.Current.Note);
        Assert.Equal("10:00", view.Today.PlanStart);
        Assert.Equal("09:00", view.Days.Single(d => d.Date == Today.AddDays(-1)).PlanStart); // вчера — прежняя версия

        // Разовое изменение: сегодня выходной, потом передумали — 11:00–15:00; прежнее снято, оба в истории.
        await With((_, s) => s.SetOverrideAsync(org.Admin, admin, new WorkOverrideInput([org.Agent1], Today, new WorkDayInput(false, null, null), "Отгул"), default));
        Assert.Equal(WorkDayStatus.DayOff, (await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(AgentId: org.Agent1), default))).Rows.Single().Status);
        await With((_, s) => s.SetOverrideAsync(org.Admin, admin, new WorkOverrideInput([org.Agent1], Today, new WorkDayInput(true, "11:00", "15:00"), "Полдня"), default));
        var day = (await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(AgentId: org.Agent1), default))).Rows.Single();
        Assert.Equal(("override", "11:00", WorkDayStatus.Upcoming), (day.PlanBasis, day.PlanStart, day.Status));
        view = await With(async (_, s) => await s.AgentAsync((await s.VisibleAgentAsync(admin, org.Agent1, Today, default))!, Today, Today, false, true, default));
        Assert.Equal(2, view.Overrides.Count);
        Assert.Single(view.Overrides, o => o.RemovedAt is not null && o.Reason == "Отгул");

        // «Без графика» с завтрашнего дня: сегодня график ещё действует, история — три версии.
        await With((_, s) => s.SetScheduleAsync(org.Admin, admin, new WorkScheduleInput([org.Agent1], Today.AddDays(1), null, Clear: true), default));
        view = await With(async (_, s) => await s.AgentAsync((await s.VisibleAgentAsync(admin, org.Agent1, Today, default))!, Today, Today.AddDays(1), false, true, default));
        Assert.Equal(3, view.History.Count);
        Assert.Equal(WorkDayStatus.NoSchedule, view.Days.Single(d => d.Date == Today.AddDays(1)).Status);
    }

    [PostgresFact]
    public async Task Day_table_and_report_count_lateness_early_leave_and_absence_from_corrections_and_linko()
    {
        var org = await SeedAsync();
        var admin = SalesScope.Organization;
        await With((_, s) => s.SetScheduleAsync(org.Admin, admin, new WorkScheduleInput([org.Agent1, org.Agent2], Today.AddDays(-3), EveryDay(Shift9to18)), default));
        var yesterday = Today.AddDays(-1);
        await With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(yesterday, "start", "09:20", "Отметка по звонку"), default));
        await With((_, s) => s.CorrectAsync(org.RmA, org.Agent1, new WorkCorrectionInput(yesterday, "end", "17:30", "Отметка по звонку"), default));
        await With(async (sp, _) =>
        {
            // ТП 2 — без исправлений: вчера визиты Linko 10:08:57 и 15:25:40 — секунды отбрасываются, считаем от показанных 10:08 и 15:25.
            var db = sp.GetRequiredService<OneBaseDbContext>();
            var v1 = Interlocked.Increment(ref _ids);
            var v2 = Interlocked.Increment(ref _ids);
            db.LinkoVisits.AddRange(
                new LinkoVisit { Id = v1, Date = yesterday.ToDateTime(new TimeOnly(10, 8, 57)), Day = yesterday, Status = "done", IsInPlan = true, MarketId = 1, UserId = org.Agent2 },
                new LinkoVisit { Id = v2, Date = yesterday.ToDateTime(new TimeOnly(15, 25, 40)), Day = yesterday, Status = "done", IsInPlan = true, MarketId = 2, UserId = org.Agent2 });
            return await db.SaveChangesAsync();
        });

        var report = await With((_, s) => s.ReportAsync(admin, Today.AddDays(-3), Today, new WorkFilter(), default));
        var a1 = report.Rows.Single(r => r.AgentId == org.Agent1);
        Assert.Equal((1, 20, 1, 30), (a1.LateCount, a1.LateMinutes, a1.EarlyLeaveCount, a1.EarlyLeaveMinutes));
        Assert.Equal(2, a1.Absences); // −3 и −2: начала нет, данные Linko есть
        Assert.Equal(430, a1.WorkedMinutes); // 09:20–17:30 без перерыва
        var a2 = report.Rows.Single(r => r.AgentId == org.Agent2);
        Assert.Equal((1, 68, 1, 155), (a2.LateCount, a2.LateMinutes, a2.EarlyLeaveCount, a2.EarlyLeaveMinutes)); // не 69: 10:08:57 → 10:08
        Assert.Equal("linko", report.Days.Single(d => d.AgentId == org.Agent2 && d.Date == yesterday).Start!.Source);
        Assert.Equal(0, a1.FullDays);

        // Сегодня 10:00: оба опаздывают (смена с 09:00, визиты Linko загружены по 10:00); фильтр «опоздание» и подразделение.
        var day = await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(Status: "late"), default));
        Assert.Contains(day.Rows, r => r.AgentId == org.Agent1 && r.Status == WorkDayStatus.NotStarted && r.LateNowMinutes == 60);
        var region = await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(RegionId: org.A1), default));
        Assert.Equal([org.Agent1], region.Rows.Select(r => r.AgentId));


        // Визиты загружены только по 08:00 — «не начал» не решается.
        await With(async (sp, _) =>
        {
            await SyncedAsync(sp.GetRequiredService<OneBaseDbContext>(), Local(Today, 8, 0));
            return 0;
        });
        var waiting = await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(AgentId: org.Agent1), default));
        Assert.Equal(WorkDayStatus.WaitingData, waiting.Rows.Single().Status);

        // Сегодня последний визит Linko — окончание, когда смена кончилась и визиты загружены за её окончание: ТП 2 разово 06:00–09:30,
        // визиты 06:10 и 08:40 → завершил в 08:40, ранний уход 50 мин; у ТП 1 (смена до 18:00) окончания по Linko нет.
        await With(async (sp, _) =>
        {
            await SyncedAsync(sp.GetRequiredService<OneBaseDbContext>(), Local(Today, 10, 0));
            return 0;
        });
        await With((_, s) => s.SetOverrideAsync(org.Admin, admin, new WorkOverrideInput([org.Agent2], Today, new WorkDayInput(true, "06:00", "09:30"), "Ранняя смена"), default));
        await With(async (sp, _) =>
        {
            var db = sp.GetRequiredService<OneBaseDbContext>();
            db.LinkoVisits.AddRange(
                new LinkoVisit { Id = Interlocked.Increment(ref _ids), Date = Today.ToDateTime(new TimeOnly(6, 10)), Day = Today, Status = "done", IsInPlan = true, MarketId = 3, UserId = org.Agent2 },
                new LinkoVisit { Id = Interlocked.Increment(ref _ids), Date = Today.ToDateTime(new TimeOnly(8, 40)), Day = Today, Status = "done", IsInPlan = true, MarketId = 4, UserId = org.Agent2 },
                new LinkoVisit { Id = Interlocked.Increment(ref _ids), Date = Today.ToDateTime(new TimeOnly(9, 5)), Day = Today, Status = "done", IsInPlan = true, MarketId = 5, UserId = org.Agent1 },
                new LinkoVisit { Id = Interlocked.Increment(ref _ids), Date = Today.ToDateTime(new TimeOnly(9, 50)), Day = Today, Status = "done", IsInPlan = true, MarketId = 6, UserId = org.Agent1 });
            return await db.SaveChangesAsync();
        });
        var evening = await With((_, s) => s.DayAsync(admin, Today, new WorkFilter(), default));
        var early = evening.Rows.Single(r => r.AgentId == org.Agent2);
        Assert.Equal((WorkDayStatus.Finished, "08:40", "linko", 50), (early.Status, early.End?.Time, early.End?.Source, early.EarlyLeaveMinutes));
        var working = evening.Rows.Single(r => r.AgentId == org.Agent1);
        Assert.Equal((WorkDayStatus.Working, null, "09:50"), (working.Status, working.End, working.LastLinkoMark));

        var excel = WorkTimeWorkbook.Build(report);
        Assert.Equal(["Итоги", "По дням"], excel.Sheets.Select(x => x.Name));
    }

    [PostgresFact]
    public async Task Managers_and_agents_see_and_change_only_their_scope()
    {
        var org = await SeedAsync();
        var rmA = await ScopeOf(org.RmA);
        var tp = await ScopeOf(org.Tp1);

        var rows = (await With((_, s) => s.DayAsync(rmA, Today, new WorkFilter(), default))).Rows.Select(r => r.AgentId).ToList();
        Assert.Contains(org.Agent1, rows);
        Assert.DoesNotContain(org.Agent2, rows);
        Assert.Null(await With((_, s) => s.VisibleAgentAsync(rmA, org.Agent2, Today, default)));
        await Assert.ThrowsAsync<FieldNotFoundException>(() =>
            With((_, s) => s.SetScheduleAsync(org.RmA, rmA, new WorkScheduleInput([org.Agent1, org.Agent2], Today, EveryDay(Shift9to18)), default)));
        Assert.Equal(0, await With((sp, _) => sp.GetRequiredService<OneBaseDbContext>().SalesWorkSchedules.CountAsync(x => x.LinkoUserId == org.Agent1)));
        Assert.Equal(1, await With((_, s) => s.SetScheduleAsync(org.RmA, rmA, new WorkScheduleInput([org.Agent1], Today, EveryDay(Shift9to18)), default)));

        Assert.NotNull(await With((_, s) => s.VisibleAgentAsync(tp, org.Agent1, Today, default)));
        Assert.Null(await With((_, s) => s.VisibleAgentAsync(tp, org.Agent2, Today, default)));
        Assert.Equal([org.Agent1], (await With((_, s) => s.DayAsync(tp, Today, new WorkFilter(), default))).Rows.Select(r => r.AgentId));

        var roles = SystemRoles.All.ToDictionary(r => r.Name);
        Assert.Contains(Permissions.SalesWorkTime, roles[SystemRoles.SalesRm].Permissions);
        Assert.Contains(Permissions.SalesWorkTime, roles[SystemRoles.SalesSupervisor].Permissions);
        Assert.DoesNotContain(Permissions.SalesWorkTime, roles[SystemRoles.SalesAgentRole].Permissions);
        Assert.Equal(SalesScopeLevel.Agent, SalesScopeAdmin.LevelOfRole(SystemRoles.SalesAgentRole));
    }

    [PostgresFact]
    public async Task Notifications_reach_the_agent_and_their_managers_once()
    {
        var org = await SeedAsync();
        await With((_, s) => s.SetScheduleAsync(org.Admin, SalesScope.Organization, new WorkScheduleInput([org.Agent1], Today.AddDays(-1), EveryDay(Shift9to18)), default));
        await With(async (sp, _) =>
        {
            var db = sp.GetRequiredService<OneBaseDbContext>();
            await db.UserNotifications.Where(n => n.RecipientId == org.Tp1 || n.RecipientId == org.RmA || n.RecipientId == org.RmB).ExecuteDeleteAsync();
            return 0;
        });

        fixture.Clock.Now = Local(Today, 8, 50).ToUniversalTime();
        await With((sp, _) => sp.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(default));
        await With((sp, _) => sp.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(default));
        fixture.Clock.Now = Local(Today, 9, 30).ToUniversalTime();
        await With(async (sp, _) =>
        {
            await SyncedAsync(sp.GetRequiredService<OneBaseDbContext>(), Local(Today, 9, 29));
            return 0;
        });
        await With((sp, _) => sp.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(default));
        await With((sp, _) => sp.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(default));

        // Первый визит 09:40, последний 16:30: за 10 минут до конца смены — напоминание ТП; после конца смены (визиты загружены за 18:00) —
        // «ранний уход» руководителю по последнему визиту.
        await VisitsAsync(org.Agent1, Today, (9, 40), (16, 30));
        foreach (var (now, synced) in new[] { ((17, 52), (17, 50)), ((18, 10), (18, 5)), ((18, 20), (18, 15)) })
        {
            fixture.Clock.Now = Local(Today, now.Item1, now.Item2).ToUniversalTime();
            await With(async (sp, _) =>
            {
                await SyncedAsync(sp.GetRequiredService<OneBaseDbContext>(), Local(Today, synced.Item1, synced.Item2));
                return 0;
            });
            await With((sp, _) => sp.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(default));
        }

        var sent = await With((sp, _) => sp.GetRequiredService<OneBaseDbContext>().UserNotifications.AsNoTracking()
            .Where(n => n.RecipientId == org.Tp1 || n.RecipientId == org.RmA || n.RecipientId == org.RmB).ToListAsync());
        Assert.Equal(["Смена заканчивается в 18:00", "Смена начинается в 09:00"], sent.Where(n => n.RecipientId == org.Tp1).Select(n => n.Title).Order());
        Assert.All(sent, n => Assert.Equal(UserNotificationKind.WorkTime, n.Kind));
        Assert.Contains("первому визиту в Linko", sent.Single(n => n.Title == "Смена начинается в 09:00").Body);
        var late = Assert.Single(sent, n => n.RecipientId == org.RmA && n.Title.StartsWith("Не начал рабочий день"));
        Assert.Contains("опаздывает 30 мин", late.Body);
        var early = Assert.Single(sent, n => n.RecipientId == org.RmA && n.Title.StartsWith("Ранний уход"));
        Assert.Contains("Последний визит в 16:30, смена до 18:00 — раньше на 90 мин.", early.Body);
        Assert.DoesNotContain(sent, n => n.RecipientId == org.RmB); // чужой регион
    }

    [PostgresFact]
    public async Task Sales_agent_role_binds_one_linko_agent_and_releases_it_when_the_role_changes()
    {
        var org = await SeedAsync();
        await Assert.ThrowsAsync<FieldValidationException>(() => With(async (sp, _) =>
        {
            await sp.GetRequiredService<SalesScopeAdmin>().ValidateRoleAsync(SystemRoles.SalesAgentRole, null, default);
            return 0;
        }));
        // ТП 1 уже закреплён за пользователем tp-1 — второму не дать.
        await Assert.ThrowsAsync<FieldValidationException>(() => With(async (sp, _) =>
        {
            await sp.GetRequiredService<SalesScopeAdmin>().ValidateRoleAsync(SystemRoles.SalesAgentRole, null, default, org.Agent1, org.RmB);
            return 0;
        }));

        await With(async (sp, _) =>
        {
            await sp.GetRequiredService<SalesScopeAdmin>().ApplyRoleAsync(org.Admin, org.RmB, SystemRoles.SalesAgentRole, null, default, org.Agent2, "РМ");
            return 0;
        });
        var scope = await ScopeOf(org.RmB);
        Assert.Equal((SalesScopeLevel.Agent, (long?)org.Agent2), (scope.Level, scope.AgentId));

        await With(async (sp, _) =>
        {
            await sp.GetRequiredService<SalesScopeAdmin>().ApplyRoleAsync(org.Admin, org.RmB, "Продажи", null, default, null, SystemRoles.SalesAgentRole);
            return 0;
        });
        Assert.True((await ScopeOf(org.RmB)).IsOrganization);
    }
}
