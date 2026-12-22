using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Field;
using OneBase.Application.Hr;
using OneBase.Application.Recruitment;
using OneBase.Application.Security;
using OneBase.Domain.Hr;
using OneBase.Domain.Identity;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Work;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// «Мой отдел» на настоящем PostgreSQL (ONEBASE_TEST_POSTGRES, иначе пропускается): руководитель видит людей отдела (Verifix и OneBase,
/// сведённых по привязке), должности и графики; подаёт заявку на увольнение (с заменой — одной записью), на замену, приостанавливает,
/// возобновляет и закрывает вакансию; HR берёт в работу, отклоняет только с причиной, согласует — сотрудник при этом не увольняется; дубли,
/// чужой отдел, «на себя», дата в прошлом — отказ; история решений пишется по каждому шагу.
/// </summary>
public class MyDepartmentDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private static readonly IReadOnlySet<string> HeadPerms = new HashSet<string> { Permissions.FilesRead, Permissions.WorkTasks };
    private static readonly IReadOnlySet<string> HrPerms = new HashSet<string> { Permissions.HrRead, Permissions.HrRecruitmentRead, Permissions.HrRecruitmentManage };

    [PostgresFact]
    public async Task Head_files_staff_requests_and_hr_decides_without_dismissing_anyone()
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var service = sp.GetRequiredService<MyDepartmentService>();
        var recruitment = sp.GetRequiredService<RecruitmentService>();
        var tag = Guid.NewGuid().ToString("N")[..8];

        var shop = new Department { Code = $"tseh-{tag}", Name = $"Цех Тест {tag}" };
        var other = new Department { Code = $"other-{tag}", Name = $"Другой {tag}" };
        db.Departments.AddRange(shop, other);
        var division = 900_000_000L + Random.Shared.Next(1, 90_000_000);
        db.HrReferences.AddRange(
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division, Name = "Цех тест", DepartmentCode = shop.Code },
            new HrReference { Kind = HrReferenceKinds.Division, VerifixId = division + 1, Name = "Участок упаковки", ParentId = division },
            new HrReference { Kind = HrReferenceKinds.Job, VerifixId = division, Name = "Пекарь" },
            new HrReference { Kind = HrReferenceKinds.Schedule, VerifixId = division, Name = "2/2 день" });
        var worker = new User { Login = $"worker-{tag}", FullName = "Олим Каримов", Position = "Упаковщик", DepartmentId = shop.Id };
        var outsider = new User { Login = $"outsider-{tag}", FullName = "Чужой Человек", DepartmentId = other.Id };
        db.Users.AddRange(worker, outsider);
        var baker = new HrEmployee
        {
            VerifixId = division, FirstName = "Алишер", FullName = "Алишеров Алишер", Status = HrEmployeeStatus.Working, DivisionId = division, JobId = division,
            ScheduleId = division,
        };
        var packer = new HrEmployee
        {
            VerifixId = division + 1, FirstName = "Олим", FullName = "Каримов Олим", Status = HrEmployeeStatus.Working, DivisionId = division + 1, UserId = worker.Id,
        };
        var gone = new HrEmployee { VerifixId = division + 2, FirstName = "Уволен", FullName = "Уволенный Ранее", Status = HrEmployeeStatus.Dismissed, DivisionId = division };
        db.HrEmployees.AddRange(baker, packer, gone);
        db.WorkDepartmentHeads.Add(new WorkDepartmentHead { DepartmentId = shop.Id, UserId = fixture.ViewerId });
        var vacancy = new Vacancy { Title = "Пекарь", DepartmentId = shop.Id, CreatedById = fixture.AdminId, Status = VacancyStatus.Open, Headcount = 2 };
        var foreign = new Vacancy { Title = "Чужая", DepartmentId = other.Id, CreatedById = fixture.AdminId, Status = VacancyStatus.Open };
        db.Vacancies.AddRange(vacancy, foreign);
        await db.SaveChangesAsync();

        try
        {
            var head = await service.ContextAsync(fixture.ViewerId, HeadPerms, default);
            var hr = await service.ContextAsync(fixture.AdminId, HrPerms, default);

            // Не руководитель — нет «Моего отдела»; чужой отдел — не найден.
            await Assert.ThrowsAsync<FieldForbiddenException>(() => service.ViewAsync(hr, null, default));
            await Assert.ThrowsAsync<FieldNotFoundException>(() => service.ViewAsync(head, other.Id, default));
            Assert.Contains(await service.DepartmentsAsync(head, default), d => d.Id == shop.Id);

            // Люди: два сотрудника Verifix (дочернее подразделение — тоже), уволенного нет; упаковщик сведён с пользователем; должность и график из Verifix.
            var view = await service.ViewAsync(head, shop.Id, default);
            Assert.True(view.HrLinked);
            Assert.Equal(2, view.People.Count);
            var bakerRow = view.People.Single(p => p.EmployeeId == baker.Id);
            Assert.Equal(("Пекарь", "2/2 день", "verifix"), (bakerRow.Position, bakerRow.Schedule, bakerRow.Source));
            var packerRow = view.People.Single(p => p.EmployeeId == packer.Id);
            Assert.Equal((worker.Id, "both", "Упаковщик"), (packerRow.UserId!.Value, packerRow.Source, packerRow.Position));
            Assert.Contains(view.Heads, h => h.UserId == fixture.ViewerId);
            Assert.Equal(2, view.Stats.People);
            Assert.False(view.AllDepartments);
            Assert.Equal(["Closed", "Paused"], view.Vacancies.Single(v => v.Id == vacancy.Id).Actions.Order());

            // Увольнение: причина обязательна, дата не в прошлом, чужой сотрудник и «на себя» — отказ.
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                service.CreateDismissalAsync(head, shop.Id, new DismissalInput(baker.Id, null, "own", "", null, null, false), default));
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                service.CreateDismissalAsync(head, shop.Id, new DismissalInput(baker.Id, null, "own", "Уходит", null, new DateOnly(2020, 1, 1), false), default));
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                service.CreateDismissalAsync(head, shop.Id, new DismissalInput(null, outsider.Id, "own", "Уходит", null, null, false), default));
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                service.CreateDismissalAsync(head, shop.Id, new DismissalInput(null, fixture.ViewerId, "own", "Сам", null, null, false), default));
            await Assert.ThrowsAsync<FieldNotFoundException>(() =>
                service.CreateDismissalAsync(head, other.Id, new DismissalInput(null, outsider.Id, "own", "Уходит", null, null, false), default));

            // С заменой — заявка на увольнение и заявка на замену одной записью, связаны.
            var dismissal = await service.CreateDismissalAsync(head, shop.Id,
                new DismissalInput(baker.Id, null, "performance", "Третий месяц брак выше нормы", "Предупреждали дважды", null, true), default);
            Assert.Equal(("dismissal", "Submitted", "Алишеров Алишер", "Пекарь", true), (dismissal.Type, dismissal.Status, dismissal.Person, dismissal.Title, dismissal.NeedReplacement));
            Assert.NotNull(dismissal.ReplacementNumber);
            var replacement = await db.HiringRequests.AsNoTracking().SingleAsync(r => r.Number == dismissal.ReplacementNumber);
            Assert.Equal((HiringRequestKind.Replacement, "Алишеров Алишер", "manager", "Предупреждали дважды", shop.Id),
                (replacement.Kind, replacement.ReplacedName, replacement.Source, replacement.ManagerComment, replacement.DepartmentId));
            Assert.Single(dismissal.History);

            // Повторно на того же — отказ; на упаковщика можно подать по пользователю, отозвать, второй раз отозвать нельзя.
            await Assert.ThrowsAsync<FieldConflictException>(() =>
                service.CreateDismissalAsync(head, shop.Id, new DismissalInput(baker.Id, null, "own", "Ещё раз", null, null, false), default));
            var second = await service.CreateDismissalAsync(head, shop.Id, new DismissalInput(null, worker.Id, "own", "По собственному", null, null, false), default);
            var cancelled = await service.CancelDismissalAsync(head, second.Id, default);
            Assert.Equal("Cancelled", cancelled.Status);
            await Assert.ThrowsAsync<FieldConflictException>(() => service.CancelDismissalAsync(head, second.Id, default));
            Assert.Equal(1, (await db.HrDismissalRequests.AsNoTracking().SingleAsync(d => d.Id == second.Id)).EmployeeId == packer.Id ? 1 : 0);

            // HR: руководитель решения не принимает; HR берёт в работу, отказ без причины — нельзя, согласование не увольняет.
            await Assert.ThrowsAsync<FieldForbiddenException>(() => service.ReviewDismissalAsync(head, dismissal.Id, default));
            var listed = await service.DismissalsAsync(hr, "open", default);
            Assert.True(listed.CanDecide);
            Assert.Contains(listed.Rows, r => r.Id == dismissal.Id && r.CanReview && r.EmployeeStatus == HrEmployeeStatus.Working);
            var reviewing = await service.ReviewDismissalAsync(hr, dismissal.Id, default);
            Assert.Equal("InReview", reviewing.Status);
            await Assert.ThrowsAsync<FieldConflictException>(() => service.ReviewDismissalAsync(hr, dismissal.Id, default));
            await Assert.ThrowsAsync<FieldValidationException>(() => service.DecideDismissalAsync(hr, dismissal.Id, false, new DismissalDecisionInput(" "), default));
            var approved = await service.DecideDismissalAsync(hr, dismissal.Id, true, new DismissalDecisionInput("Оформим с 1-го числа"), default);
            Assert.Equal("Approved", approved.Status);
            Assert.Equal(["created", "review", "approved"], approved.History.Select(h => h.Action));
            Assert.Equal(HrEmployeeStatus.Working, (await db.HrEmployees.AsNoTracking().SingleAsync(e => e.Id == baker.Id)).Status);
            await Assert.ThrowsAsync<FieldConflictException>(() => service.DecideDismissalAsync(hr, dismissal.Id, false, new DismissalDecisionInput("Поздно"), default));
            Assert.Contains(await db.UserNotifications.AsNoTracking().Where(n => n.RecipientId == fixture.ViewerId).ToListAsync(),
                n => n.Kind == UserNotificationKind.StaffRequestStatus && n.Title.Contains("согласована"));

            // Замена из «Моего отдела»: причина обязательна, комментарий руководителя сохраняется; повтор — отказ.
            await Assert.ThrowsAsync<FieldValidationException>(() =>
                service.CreateReplacementAsync(head, shop.Id, new ReplacementInput(packer.Id, null, " ", null, null, null), default));
            var swap = await service.CreateReplacementAsync(head, shop.Id, new ReplacementInput(packer.Id, null, "Не успевает за линией", "Переводим на склад", "Опыт упаковки", null), default);
            Assert.Equal(("replacement", "Submitted", "Каримов Олим", "Переводим на склад", "Упаковщик"), (swap.Type, swap.Status, swap.Person, swap.Comment, swap.Title));
            await Assert.ThrowsAsync<FieldConflictException>(() =>
                service.CreateReplacementAsync(head, shop.Id, new ReplacementInput(packer.Id, null, "Ещё раз", null, null, null), default));

            // Вакансия: пауза → возобновить → закрыть только с причиной; закрытую руководитель не открывает; чужую — не видит.
            var paused = await service.SetVacancyStatusAsync(head, vacancy.Id, new HeadVacancyStatusInput("Paused", null), default);
            Assert.Equal("Paused", paused.Status);
            Assert.Equal(["Closed", "Open"], paused.Actions.Order());
            Assert.Equal("Open", (await service.SetVacancyStatusAsync(head, vacancy.Id, new HeadVacancyStatusInput("Open", null), default)).Status);
            await Assert.ThrowsAsync<FieldValidationException>(() => service.SetVacancyStatusAsync(head, vacancy.Id, new HeadVacancyStatusInput("Closed", ""), default));
            var closed = await service.SetVacancyStatusAsync(head, vacancy.Id, new HeadVacancyStatusInput("Closed", "Взяли двоих по рекомендации"), default);
            Assert.Equal("Closed", closed.Status);
            Assert.Empty(closed.Actions);
            Assert.Equal(["Paused", "Open", "Closed"], closed.History.Select(h => h.To));
            Assert.Equal("Взяли двоих по рекомендации", closed.History[^1].Comment);
            await Assert.ThrowsAsync<FieldValidationException>(() => service.SetVacancyStatusAsync(head, vacancy.Id, new HeadVacancyStatusInput("Open", null), default));
            await Assert.ThrowsAsync<FieldNotFoundException>(() => service.SetVacancyStatusAsync(head, foreign.Id, new HeadVacancyStatusInput("Paused", null), default));

            // Заявка на вакансию — через «Подбор»: история «подана» и решение HR видны в «Моём отделе».
            var recruitmentHead = await recruitment.ContextAsync(fixture.ViewerId, HeadPerms, default);
            var hiring = await recruitment.CreateRequestAsync(recruitmentHead,
                new HiringRequestInput(shop.Id, "Технолог", 1, "Расширяем линию", "Опыт от года", null, null, null, "Нужен к запуску"), default);
            await recruitment.RejectRequestAsync(await recruitment.ContextAsync(fixture.AdminId, HrPerms, default), hiring.Id, new DecisionInput("Ставки нет"), default);
            var after = await service.ViewAsync(head, shop.Id, default);
            var hiringRow = after.Requests.Single(r => r.Id == hiring.Id);
            Assert.Equal(("hiring", "Rejected", "Нужен к запуску"), (hiringRow.Type, hiringRow.Status, hiringRow.Comment));
            Assert.Equal(["created", "rejected"], hiringRow.History.Select(h => h.Action));
            Assert.Equal(1, after.People.Single(p => p.EmployeeId == packer.Id).OpenDismissal is null ? 1 : 0);
            Assert.Equal(4, after.Requests.Count(r => r.Type is "dismissal" or "replacement"));
        }
        finally
        {
            await db.WorkDepartmentHeads.Where(h => h.UserId == fixture.ViewerId).ExecuteDeleteAsync();
        }
    }

    /// <summary>
    /// Администратор (роль «Администратор») открывает «Мой отдел» без назначения руководителем: все отделы, первым — свой отдел, а если он
    /// где-то руководитель — этот отдел; заявки подаёт в любом отделе. «Админ 2» и прочие роли с «админ» в названии — не администратор.
    /// </summary>
    [PostgresFact]
    public async Task Administrator_sees_every_department_and_starts_with_own()
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<OneBaseDbContext>();
        var service = sp.GetRequiredService<MyDepartmentService>();
        var tag = Guid.NewGuid().ToString("N")[..8];

        var own = new Department { Code = $"adm-own-{tag}", Name = $"Свой {tag}" };
        var shop = new Department { Code = $"adm-shop-{tag}", Name = $"Цех админа {tag}" };
        db.Departments.AddRange(own, shop);
        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == SystemRoles.Admin) ?? new Role { Name = SystemRoles.Admin };
        var admin = new User { Login = $"adm-{tag}", FullName = "Админ Отделов", DepartmentId = own.Id };
        admin.Roles.Add(new UserRole { Role = adminRole });
        var worker = new User { Login = $"adm-worker-{tag}", FullName = "Рабочий Цеха", Position = "Пекарь", DepartmentId = shop.Id };
        db.Users.AddRange(admin, worker);
        await db.SaveChangesAsync();

        try
        {
            var ctx = await service.ContextAsync(admin.Id, HrPerms, default);
            Assert.True(ctx.Admin);
            var departments = await service.DepartmentsAsync(ctx, default);
            Assert.Equal(await db.Departments.CountAsync(), departments.Count);
            Assert.Contains(departments, d => d.Id == shop.Id);

            // Без ?department= — свой отдел; любой другой открывается; заявка на увольнение — в отделе, которым он не руководит.
            var view = await service.ViewAsync(ctx, null, default);
            Assert.Equal((own.Id, true), (view.Department.Id, view.AllDepartments));
            Assert.Equal(shop.Id, (await service.ViewAsync(ctx, shop.Id, default)).Department.Id);
            var dismissal = await service.CreateDismissalAsync(ctx, shop.Id, new DismissalInput(null, worker.Id, "own", "Уходит", null, null, false), default);
            Assert.Equal(("dismissal", "Submitted", "Рабочий Цеха"), (dismissal.Type, dismissal.Status, dismissal.Person));

            // Руководит цехом — первым открывается цех.
            db.WorkDepartmentHeads.Add(new WorkDepartmentHead { DepartmentId = shop.Id, UserId = admin.Id });
            await db.SaveChangesAsync();
            Assert.Equal(shop.Id, (await service.ViewAsync(await service.ContextAsync(admin.Id, HrPerms, default), null, default)).Department.Id);

            // «Админ 2» не администратор и не руководитель — «Моего отдела» нет.
            var dataAdmin = await service.ContextAsync(fixture.DataAdminId, HrPerms, default);
            Assert.False(dataAdmin.Admin);
            Assert.Empty(await service.DepartmentsAsync(dataAdmin, default));
            await Assert.ThrowsAsync<FieldForbiddenException>(() => service.ViewAsync(dataAdmin, null, default));
        }
        finally
        {
            await db.WorkDepartmentHeads.Where(h => h.UserId == admin.Id).ExecuteDeleteAsync();
        }
    }
}
