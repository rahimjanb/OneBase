using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Recruitment;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Audit;
using OneBase.Domain.Hr;
using OneBase.Domain.Production;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Work;

namespace OneBase.Application.Hr;

public sealed record MyDepartmentRef(Guid Id, string Code, string Name);

public sealed record MyDepartmentHead(Guid UserId, string Name, string? Position);

/// <summary>
/// Человек отдела: сотрудник Verifix (подразделения отдела) и / или пользователь OneBase отдела — сводятся по привязке «пользователь ↔
/// сотрудник». Source — verifix, onebase или both. Today — итог дня по посещаемости HR (present, late, absent, leave, expected, dayoff,
/// noschedule, unknown; null — сотрудника нет в Verifix). OpenDismissal — номер действующей заявки на увольнение.
/// </summary>
public sealed record MyDepartmentPerson(
    string Key,
    Guid? EmployeeId,
    Guid? UserId,
    string Name,
    string? Position,
    string? Schedule,
    string? Phone,
    DateOnly? HiringDate,
    bool IsHead,
    string Source,
    string? Today,
    string? TodayNote,
    DateTime? FirstIn,
    DateTime? LastOut,
    int? LateMinutes,
    int? OpenDismissal);

public sealed record MyDepartmentCount(string Name, int People);

public sealed record MyDepartmentShift(
    Guid Id,
    string Number,
    DateOnly Date,
    int ShiftNo,
    string? Line,
    string Status,
    string Kind,
    Guid OrderId,
    string OrderNumber,
    string Product,
    string Unit,
    string? Operator,
    string? Supervisor,
    decimal? GoodOutput);

public sealed record MyDepartmentOrder(
    Guid Id,
    string Number,
    string Product,
    DateOnly PlannedDate,
    decimal PlannedQty,
    decimal? OutputQty,
    string Unit,
    string Status,
    string? Responsible);

public sealed record MyDepartmentTask(Guid Id, string Title, string Status, string Priority, string? Assignee, DateOnly? Due, bool Overdue);

public sealed record MyDepartmentStats(
    int People,
    int Present,
    int Late,
    int Absent,
    int OnLeave,
    int NotYet,
    int OpenVacancies,
    int VacancyHeadcount,
    int RequestsWaiting,
    int OpenTasks,
    int OverdueTasks,
    int OpenOrders,
    int ShiftsWeek);

public sealed record MyDepartmentEvent(DateTimeOffset At, string Action, string? From, string? To, string? Comment, string? Actor);

/// <summary>Вакансия отдела: что может руководитель (Actions — Paused, Open, Closed), активные кандидаты, рекрутер, история статусов.</summary>
public sealed record MyDepartmentVacancy(
    Guid Id,
    string Code,
    string Title,
    string Status,
    int Headcount,
    int ActiveCandidates,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    string? Recruiter,
    IReadOnlyList<string> Actions,
    IReadOnlyList<MyDepartmentEvent> History);

/// <summary>Кадровая заявка отдела одной строкой: hiring (заявка на вакансию), replacement (замена), dismissal (увольнение) — с историей.</summary>
public sealed record MyDepartmentRequest(
    Guid Id,
    string Type,
    int Number,
    string Title,
    string? Person,
    string Status,
    int Headcount,
    string? Reason,
    string? ReasonKind,
    string? Comment,
    string? Requirements,
    DateOnly? DesiredDate,
    string? CreatedBy,
    DateTimeOffset CreatedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionComment,
    Guid? VacancyId,
    string? VacancyCode,
    bool NeedReplacement,
    int? ReplacementNumber,
    bool CanCancel,
    IReadOnlyList<MyDepartmentEvent> History);

public sealed record MyDepartmentView(
    MyDepartmentRef Department,
    IReadOnlyList<MyDepartmentRef> Departments,
    IReadOnlyList<MyDepartmentHead> Heads,
    DateOnly Today,
    bool HrLinked,
    MyDepartmentStats Stats,
    IReadOnlyList<MyDepartmentPerson> People,
    IReadOnlyList<MyDepartmentCount> Positions,
    IReadOnlyList<MyDepartmentCount> Schedules,
    IReadOnlyList<MyDepartmentShift> Shifts,
    IReadOnlyList<MyDepartmentOrder> Orders,
    IReadOnlyList<MyDepartmentTask> Tasks,
    IReadOnlyList<MyDepartmentVacancy> Vacancies,
    IReadOnlyList<MyDepartmentRequest> Requests,
    bool AllDepartments = false);

/// <summary>Заявка на увольнение из формы: кто (сотрудник Verifix или пользователь), причина (код и текст), комментарий, дата, нужна ли замена.</summary>
public sealed record DismissalInput(Guid? EmployeeId, Guid? UserId, string? ReasonKind, string? Reason, string? Comment, DateOnly? DesiredDate, bool NeedReplacement);

/// <summary>Заявка на замену из «Моего отдела»: кого заменить, причина, комментарий руководителя, требования к кандидату, когда нужен.</summary>
public sealed record ReplacementInput(Guid? EmployeeId, Guid? UserId, string? Reason, string? Comment, string? Requirements, DateOnly? DesiredStart);

public sealed record HeadVacancyStatusInput(string? Status, string? Reason);

public sealed record DismissalDecisionInput(string? Comment);

/// <summary>Заявка на увольнение для HR: где сейчас сотрудник в Verifix (EmployeeStatus: W, D, U), что можно сделать, история.</summary>
public sealed record DismissalRow(
    Guid Id,
    int Number,
    Guid DepartmentId,
    string Department,
    string EmployeeName,
    string? Position,
    string? EmployeeStatus,
    string ReasonKind,
    string Reason,
    string? Comment,
    DateOnly? DesiredDate,
    bool NeedReplacement,
    int? ReplacementNumber,
    string Status,
    string? CreatedBy,
    DateTimeOffset CreatedAt,
    string? Reviewer,
    DateTimeOffset? ReviewStartedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionComment,
    bool CanReview,
    bool CanDecide,
    bool CanCancel,
    IReadOnlyList<MyDepartmentEvent> History);

public sealed record DismissalList(IReadOnlyList<DismissalRow> Rows, bool CanDecide);

/// <summary>
/// Кто открывает «Мой отдел»: руководитель — отделы, которыми руководит (work.DepartmentHeads); администратор (роль «Администратор») — все
/// отделы, без ?department= открывается Home (отдел, которым он руководит, иначе его отдел). Права — для решений HR по увольнениям.
/// </summary>
public sealed record MyDepartmentContext(Guid UserId, IReadOnlyList<Guid> HeadOf, IReadOnlySet<string> Permissions, bool Admin = false, Guid? Home = null)
{
    /// <summary>Решения по заявкам на увольнение — HR (право «HR»).</summary>
    public bool DecidesDismissals => Permissions.Contains(Security.Permissions.HrRead);
}

/// <summary>
/// «Мой отдел» — рабочее место руководителя подразделения (work.DepartmentHeads; администратору — все отделы): люди отдела (Verifix и пользователи OneBase), должности,
/// руководители, графики и сменные отчёты, задания на выпуск, задачи отдела, статистика дня и кадровые заявки. Кадровые действия идут через
/// HR: заявка на вакансию и на замену — HiringRequest «Подбора», вакансии — те же Vacancy (руководитель приостанавливает, возобновляет и
/// закрывает вакансии своего отдела), заявка на увольнение — <see cref="HrDismissalRequest"/>: решение HR сотрудника не увольняет.
/// Права проверяются здесь: чужой отдел — 404, не руководитель и не администратор — 403. Все изменения — с историей (hr.StaffRequestEvents) и в аудите.
/// </summary>
public sealed class MyDepartmentService(
    IAppDbContext db,
    HrService hr,
    RecruitmentService recruitment,
    UserNotifier notifier,
    IAuditLogger audit,
    TimeProvider clock)
{
    private static readonly TimeSpan CompanyOffset = TimeSpan.FromHours(5);
    private const int RequestTake = 100;

    public async Task<MyDepartmentContext> ContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct)
    {
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.UserId == userId).Select(h => h.DepartmentId).ToListAsync(ct);
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.DepartmentId, Admin = u.Roles.Any(r => r.Role.Name == SystemRoles.Admin) }).FirstOrDefaultAsync(ct);
        if (user is not { Admin: true })
        {
            return new MyDepartmentContext(userId, heads, permissions);
        }

        // Администратор — все отделы; первым открывается тот, которым он руководит (первый по названию), иначе его отдел.
        var all = await db.Departments.AsNoTracking().OrderBy(d => d.Name).Select(d => d.Id).ToListAsync(ct);
        var home = all.FirstOrDefault(heads.Contains) is var own && own != Guid.Empty ? own : user.DepartmentId;
        return new MyDepartmentContext(userId, all, permissions, true, home);
    }

    /// <summary>Отделы «Моего отдела»: руководителя — свои, администратора — все (кнопка «Мой отдел» видна, если список не пуст).</summary>
    public async Task<IReadOnlyList<MyDepartmentRef>> DepartmentsAsync(MyDepartmentContext ctx, CancellationToken ct) =>
        ctx.HeadOf.Count == 0
            ? []
            : await db.Departments.AsNoTracking().Where(d => ctx.HeadOf.Contains(d.Id)).OrderBy(d => d.Name)
                .Select(d => new MyDepartmentRef(d.Id, d.Code, d.Name)).ToListAsync(ct);

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(CompanyOffset).DateTime);

    private static void RequireHead(MyDepartmentContext ctx, Guid departmentId)
    {
        if (ctx.HeadOf.Count == 0)
        {
            throw new FieldForbiddenException("«Мой отдел» открывает руководитель подразделения или администратор.");
        }

        if (!ctx.HeadOf.Contains(departmentId))
        {
            throw new FieldNotFoundException("Отдел не найден среди ваших.");
        }
    }

    // ---------- Экран ----------

    public async Task<MyDepartmentView> ViewAsync(MyDepartmentContext ctx, Guid? departmentId, CancellationToken ct)
    {
        var departments = await DepartmentsAsync(ctx, ct);
        if (departments.Count == 0)
        {
            throw new FieldForbiddenException("«Мой отдел» открывает руководитель подразделения или администратор.");
        }

        var department = departmentId is { } wanted
            ? departments.FirstOrDefault(d => d.Id == wanted) ?? throw new FieldNotFoundException("Отдел не найден среди ваших.")
            : departments.FirstOrDefault(d => d.Id == ctx.Home) ?? departments[0];
        var today = Today();
        var now = clock.GetUtcNow();

        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.DepartmentId == department.Id && h.User!.IsActive)
            .OrderBy(h => h.User!.FullName).Select(h => new MyDepartmentHead(h.UserId, h.User!.FullName, h.User.Position)).ToListAsync(ct);
        var headIds = heads.Select(h => h.UserId).ToHashSet();

        var divisions = await DivisionsOfAsync(department.Code, ct);
        var people = await PeopleAsync(ctx, department, divisions, headIds, ct);
        var positions = people.GroupBy(p => p.Position ?? "Без должности").Select(g => new MyDepartmentCount(g.Key, g.Count()))
            .OrderByDescending(c => c.People).ThenBy(c => c.Name).ToList();
        var schedules = people.Where(p => p.Schedule is not null).GroupBy(p => p.Schedule!).Select(g => new MyDepartmentCount(g.Key, g.Count()))
            .OrderByDescending(c => c.People).ThenBy(c => c.Name).ToList();

        var (orders, openOrders) = await OrdersAsync(department.Id, today, ct);
        var shifts = await ShiftsAsync(department.Id, today, ct);
        var (tasks, openTasks, overdueTasks) = await TasksAsync(department.Id, now, ct);
        var vacancies = await VacanciesAsync(department.Id, now, ct);
        var requests = await RequestsAsync(ctx, department.Id, ct);

        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var stats = new MyDepartmentStats(
            people.Count,
            people.Count(p => p.Today is "present" or "late"),
            people.Count(p => p.Today == "late"),
            people.Count(p => p.Today == "absent"),
            people.Count(p => p.Today == "leave"),
            people.Count(p => p.Today == "expected"),
            vacancies.Count(v => v.Status is nameof(VacancyStatus.Open) or nameof(VacancyStatus.Paused) or nameof(VacancyStatus.Draft)),
            vacancies.Where(v => v.Status is nameof(VacancyStatus.Open) or nameof(VacancyStatus.Paused) or nameof(VacancyStatus.Draft)).Sum(v => v.Headcount),
            requests.Count(r => r.Status is nameof(HiringRequestStatus.Submitted) or nameof(HrDismissalStatus.InReview)),
            openTasks,
            overdueTasks,
            openOrders,
            shifts.Count(s => s.Date >= weekStart && s.Status != nameof(ProductionShiftStatus.Cancelled)));

        return new MyDepartmentView(department, departments, heads, today, divisions.Count > 0, stats, people, positions, schedules, shifts, orders, tasks,
            vacancies, requests, ctx.Admin);
    }

    private Task<HashSet<long>> DivisionsOfAsync(string departmentCode, CancellationToken ct) => HrDepartmentScope.DivisionsAsync(db, departmentCode, ct);

    private static string DayCode(HrDayResult day) => HrDepartmentScope.DayCode(day);

    private async Task<List<MyDepartmentPerson>> PeopleAsync(MyDepartmentContext ctx, MyDepartmentRef department, HashSet<long> divisions, HashSet<Guid> heads,
        CancellationToken ct)
    {
        var divisionList = divisions.ToList();
        var employees = divisionList.Count == 0
            ? []
            : await db.HrEmployees.AsNoTracking()
                .Where(e => e.DivisionId != null && divisionList.Contains(e.DivisionId.Value) && e.Status == HrEmployeeStatus.Working && e.MissingSince == null)
                .ToListAsync(ct);
        var refIds = employees.SelectMany(e => new[] { e.JobId, e.ScheduleId }).Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        var refs = refIds.Count == 0
            ? []
            : await db.HrReferences.AsNoTracking().Where(r => (r.Kind == HrReferenceKinds.Job || r.Kind == HrReferenceKinds.Schedule) && refIds.Contains(r.VerifixId))
                .Select(r => new { r.Kind, r.VerifixId, r.Name }).ToListAsync(ct);
        string? Ref(string kind, long? id) => id is { } v ? refs.FirstOrDefault(r => r.Kind == kind && r.VerifixId == v)?.Name : null;

        var days = new Dictionary<Guid, HrDayResult>();
        if (divisions.Count > 0)
        {
            var scope = new HrContext(ctx.UserId, false, false, divisions, [department.Code]);
            foreach (var row in await hr.DayAsync(scope, null, null, null, null, ct))
            {
                days[row.EmployeeId] = row.Day;
            }
        }

        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.DepartmentId == department.Id || u.Roles.Any(r => r.Role.DepartmentId == department.Id)))
            .Select(u => new { u.Id, u.FullName, u.Position, u.Phone }).ToListAsync(ct);
        var userIds = users.Select(u => u.Id).ToHashSet();
        var employeeIds = employees.Select(e => e.Id).ToList();
        var dismissals = await db.HrDismissalRequests.AsNoTracking()
            .Where(d => d.Status == HrDismissalStatus.Submitted || d.Status == HrDismissalStatus.InReview)
            .Where(d => (d.EmployeeId != null && employeeIds.Contains(d.EmployeeId.Value)) || (d.UserId != null && userIds.Contains(d.UserId.Value)))
            .Select(d => new { d.EmployeeId, d.UserId, d.Number }).ToListAsync(ct);
        int? Dismissal(Guid? employeeId, Guid? userId) =>
            dismissals.FirstOrDefault(d => (employeeId != null && d.EmployeeId == employeeId) || (userId != null && d.UserId == userId))?.Number;

        var result = new List<MyDepartmentPerson>();
        var linked = new HashSet<Guid>();
        foreach (var e in employees)
        {
            var user = e.UserId is { } uid ? users.FirstOrDefault(u => u.Id == uid) : null;
            if (user is not null)
            {
                linked.Add(user.Id);
            }

            var day = days.GetValueOrDefault(e.Id);
            result.Add(new MyDepartmentPerson($"e:{e.Id}", e.Id, user?.Id ?? e.UserId, e.FullName, Ref(HrReferenceKinds.Job, e.JobId) ?? user?.Position,
                Ref(HrReferenceKinds.Schedule, e.ScheduleId), e.Phone ?? user?.Phone, e.HiringDate, e.UserId is { } h && heads.Contains(h),
                user is null ? "verifix" : "both", day is null ? null : DayCode(day), day?.Reason, day?.FirstIn, day?.LastOut, day?.LateMinutes,
                Dismissal(e.Id, e.UserId)));
        }

        foreach (var u in users.Where(u => !linked.Contains(u.Id)))
        {
            result.Add(new MyDepartmentPerson($"u:{u.Id}", null, u.Id, u.FullName, u.Position, null, u.Phone, null, heads.Contains(u.Id), "onebase",
                null, null, null, null, null, Dismissal(null, u.Id)));
        }

        return result.OrderByDescending(p => p.IsHead).ThenBy(p => p.Name).ToList();
    }

    private async Task<(List<MyDepartmentOrder> Rows, int Open)> OrdersAsync(Guid departmentId, DateOnly today, CancellationToken ct)
    {
        var since = today.AddDays(-14);
        var open = new[] { ProductionOrderStatus.Draft, ProductionOrderStatus.Released, ProductionOrderStatus.InProgress };
        var rows = await db.ProductionOrders.AsNoTracking()
            .Where(o => o.DepartmentId == departmentId && (open.Contains(o.Status) || o.PlannedDate >= since))
            .OrderByDescending(o => o.PlannedDate).ThenByDescending(o => o.CreatedAt).Take(50)
            .Select(o => new MyDepartmentOrder(o.Id, o.Number, o.Recipe!.Name, o.PlannedDate, o.PlannedQty, o.OutputQty, o.Recipe.OutputUnit, o.Status.ToString(),
                o.Responsible != null ? o.Responsible.FullName : null))
            .ToListAsync(ct);
        var openCount = await db.ProductionOrders.CountAsync(o => o.DepartmentId == departmentId && open.Contains(o.Status), ct);
        return (rows, openCount);
    }

    private async Task<List<MyDepartmentShift>> ShiftsAsync(Guid departmentId, DateOnly today, CancellationToken ct)
    {
        var since = today.AddDays(-14);
        return await db.ProductionShifts.AsNoTracking()
            .Where(s => s.Order!.DepartmentId == departmentId && s.ShiftDate >= since && s.Status != ProductionShiftStatus.Superseded)
            .OrderByDescending(s => s.ShiftDate).ThenByDescending(s => s.ShiftNo).Take(50)
            .Select(s => new MyDepartmentShift(s.Id, s.Number, s.ShiftDate, s.ShiftNo, s.Line, s.Status.ToString(), s.Kind.ToString(), s.OrderId, s.Order!.Number,
                s.Order.Recipe!.Name, s.Order.Recipe.OutputUnit, s.Operator != null ? s.Operator.FullName : null,
                s.Supervisor != null ? s.Supervisor.FullName : null, s.GoodOutput))
            .ToListAsync(ct);
    }

    private async Task<(List<MyDepartmentTask> Rows, int Open, int Overdue)> TasksAsync(Guid departmentId, DateTimeOffset now, CancellationToken ct)
    {
        var local = now.ToOffset(CompanyOffset);
        var (today, time) = (DateOnly.FromDateTime(local.DateTime), TimeOnly.FromDateTime(local.DateTime));
        var open = new[] { WorkTaskStatus.New, WorkTaskStatus.InProgress, WorkTaskStatus.Review };
        var all = await db.WorkTasks.AsNoTracking().Where(t => t.DepartmentId == departmentId && open.Contains(t.Status))
            .Select(t => new { t.Id, t.Title, t.Status, t.Priority, Assignee = t.Assignee != null ? t.Assignee.FullName : null, t.DueDate, t.DueTime, t.CreatedAt })
            .ToListAsync(ct);
        var rows = all.Select(t => new MyDepartmentTask(t.Id, t.Title, t.Status.ToString(), t.Priority.ToString(), t.Assignee, t.DueDate,
                WorkTaskService.IsOverdue(t.Status, t.DueDate, t.DueTime, today, time)))
            .ToList();
        return (rows.OrderByDescending(t => t.Overdue).ThenBy(t => t.Due ?? DateOnly.MaxValue).ThenBy(t => t.Title).Take(50).ToList(), rows.Count,
            rows.Count(t => t.Overdue));
    }

    private async Task<List<MyDepartmentVacancy>> VacanciesAsync(Guid departmentId, DateTimeOffset now, CancellationToken ct)
    {
        var closedSince = now.AddDays(-30);
        var vacancies = await db.Vacancies.AsNoTracking()
            .Where(v => v.DepartmentId == departmentId && v.ArchivedAt == null && (v.Status != VacancyStatus.Closed || v.ClosedAt >= closedSince))
            .OrderBy(v => v.Status == VacancyStatus.Closed).ThenByDescending(v => v.CreatedAt).Take(50)
            .Select(v => new { v.Id, v.Number, v.Title, v.Status, v.Headcount, v.OpenedAt, v.ClosedAt, v.RecruiterId })
            .ToListAsync(ct);
        var ids = vacancies.Select(v => v.Id).ToList();
        var stages = ids.Count == 0
            ? []
            : await db.CandidateApplications.AsNoTracking().Where(a => ids.Contains(a.VacancyId)).Select(a => new { a.VacancyId, a.Stage }).ToListAsync(ct);
        var events = await EventsAsync(HrStaffRequestTypes.Vacancy, ids, ct);
        var names = await NamesAsync(vacancies.Select(v => v.RecruiterId), ct);
        return vacancies.Select(v => new MyDepartmentVacancy(v.Id, $"V{v.Number}", v.Title, v.Status.ToString(), v.Headcount,
                stages.Count(s => s.VacancyId == v.Id && !RecruitmentRules.IsClosed(s.Stage)), v.OpenedAt, v.ClosedAt,
                v.RecruiterId is { } r ? names.GetValueOrDefault(r) : null,
                new[] { VacancyStatus.Paused, VacancyStatus.Open, VacancyStatus.Closed }.Where(to => RecruitmentService.HeadCan(v.Status, to)).Select(to => to.ToString())
                    .ToList(),
                events.GetValueOrDefault(v.Id) ?? []))
            .ToList();
    }

    private async Task<List<MyDepartmentRequest>> RequestsAsync(MyDepartmentContext ctx, Guid departmentId, CancellationToken ct)
    {
        var hiring = await db.HiringRequests.AsNoTracking().Where(r => r.DepartmentId == departmentId).OrderByDescending(r => r.CreatedAt).Take(RequestTake)
            .ToListAsync(ct);
        var dismissals = await db.HrDismissalRequests.AsNoTracking().Where(r => r.DepartmentId == departmentId).OrderByDescending(r => r.CreatedAt).Take(RequestTake)
            .ToListAsync(ct);
        var names = await NamesAsync(hiring.SelectMany(r => new[] { (Guid?)r.CreatedById, r.DecidedById })
            .Concat(dismissals.SelectMany(r => new[] { (Guid?)r.CreatedById, r.DecidedById })), ct);
        var vacancyIds = hiring.Where(r => r.VacancyId != null).Select(r => r.VacancyId!.Value).ToList();
        var codes = vacancyIds.Count == 0 ? [] : await db.Vacancies.AsNoTracking().Where(v => vacancyIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => $"V{v.Number}", ct);
        var replacementIds = dismissals.Where(d => d.ReplacementRequestId != null).Select(d => d.ReplacementRequestId!.Value).ToList();
        var replacementNumbers = replacementIds.Count == 0
            ? []
            : await db.HiringRequests.AsNoTracking().Where(r => replacementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct);
        var hiringEvents = await EventsAsync(HrStaffRequestTypes.Hiring, hiring.Select(r => r.Id).ToList(), ct);
        var dismissalEvents = await EventsAsync(HrStaffRequestTypes.Dismissal, dismissals.Select(r => r.Id).ToList(), ct);

        var rows = hiring.Select(r => new MyDepartmentRequest(r.Id, r.Kind == HiringRequestKind.Replacement ? "replacement" : "hiring", r.Number, r.Position,
            r.ReplacedName, r.Status.ToString(), r.Headcount, r.Reason, null, r.ManagerComment, r.Requirements, r.DesiredStart,
            names.GetValueOrDefault(r.CreatedById), r.CreatedAt, r.DecidedById is { } d ? names.GetValueOrDefault(d) : null, r.DecidedAt, r.DecisionComment,
            r.VacancyId, r.VacancyId is { } v ? codes.GetValueOrDefault(v) : null, false, null,
            r.Status == HiringRequestStatus.Submitted && r.CreatedById == ctx.UserId,
            hiringEvents.GetValueOrDefault(r.Id) ?? Synthetic(r, names)));
        rows = rows.Concat(dismissals.Select(r => new MyDepartmentRequest(r.Id, "dismissal", r.Number, r.Position ?? "—", r.EmployeeName, r.Status.ToString(), 1,
            r.Reason, r.ReasonKind, r.ManagerComment, null, r.DesiredDate, names.GetValueOrDefault(r.CreatedById), r.CreatedAt,
            r.DecidedById is { } d ? names.GetValueOrDefault(d) : null, r.DecidedAt, r.DecisionComment, null, null, r.NeedReplacement,
            r.ReplacementRequestId is { } rep ? replacementNumbers.GetValueOrDefault(rep) : null,
            r.Status is HrDismissalStatus.Submitted or HrDismissalStatus.InReview, dismissalEvents.GetValueOrDefault(r.Id) ?? [])));
        return rows.OrderByDescending(r => r.CreatedAt).ToList();
    }

    /// <summary>История заявки на сотрудника, поданной до журнала: «подана» и решение — из полей самой заявки.</summary>
    private static List<MyDepartmentEvent> Synthetic(HiringRequest r, Dictionary<Guid, string> names)
    {
        var list = new List<MyDepartmentEvent> { new(r.CreatedAt, HrStaffHistory.Created, null, nameof(HiringRequestStatus.Submitted), null, names.GetValueOrDefault(r.CreatedById)) };
        if (r.DecidedAt is { } at)
        {
            list.Add(new MyDepartmentEvent(at, r.Status == HiringRequestStatus.Approved ? HrStaffHistory.Approved : HrStaffHistory.Rejected,
                nameof(HiringRequestStatus.Submitted), r.Status.ToString(), r.DecisionComment, r.DecidedById is { } d ? names.GetValueOrDefault(d) : null));
        }
        else if (r.Status == HiringRequestStatus.Cancelled)
        {
            list.Add(new MyDepartmentEvent(r.UpdatedAt ?? r.CreatedAt, HrStaffHistory.Cancelled, nameof(HiringRequestStatus.Submitted), r.Status.ToString(), null,
                names.GetValueOrDefault(r.CreatedById)));
        }

        return list;
    }

    private async Task<Dictionary<Guid, List<MyDepartmentEvent>>> EventsAsync(string type, List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await db.HrStaffRequestEvents.AsNoTracking().Where(e => e.Type == type && ids.Contains(e.RequestId)).OrderBy(e => e.At).ToListAsync(ct);
        var names = await NamesAsync(rows.Select(r => r.ActorId), ct);
        return rows.GroupBy(r => r.RequestId).ToDictionary(g => g.Key,
            g => g.Select(e => new MyDepartmentEvent(e.At, e.Action, e.FromStatus, e.ToStatus, e.Comment, e.ActorId is { } a ? names.GetValueOrDefault(a) : null))
                .ToList());
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var set = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return set.Count == 0 ? [] : await db.Users.AsNoTracking().Where(u => set.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    // ---------- Кадровые заявки руководителя ----------

    private sealed record Person(Guid? EmployeeId, Guid? UserId, string Name, string? Position);

    /// <summary>Кто: сотрудник Verifix из подразделений отдела (работает) или активный пользователь отдела; на себя заявку не подают.</summary>
    private async Task<Person> PersonAsync(MyDepartmentContext ctx, MyDepartmentRef department, Guid? employeeId, Guid? userId, CancellationToken ct)
    {
        if (employeeId is { } eid)
        {
            var divisions = (await DivisionsOfAsync(department.Code, ct)).ToList();
            var employee = await db.HrEmployees.AsNoTracking()
                               .FirstOrDefaultAsync(e => e.Id == eid && e.DivisionId != null && divisions.Contains(e.DivisionId.Value) && e.Status == HrEmployeeStatus.Working, ct)
                           ?? throw new FieldValidationException("Сотрудник не найден в отделе — обновите страницу.");
            if (employee.UserId == ctx.UserId)
            {
                throw new FieldValidationException("Заявку на себя подать нельзя.");
            }

            var job = employee.JobId is { } jobId
                ? await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Job && r.VerifixId == jobId).Select(r => r.Name).FirstOrDefaultAsync(ct)
                : null;
            // Должность — из Verifix, нет её — из карточки привязанного пользователя (как в списке людей отдела).
            var linked = employee.UserId is { } lu
                ? await db.Users.AsNoTracking().Where(u => u.Id == lu && u.IsActive).Select(u => new { u.Id, u.Position }).FirstOrDefaultAsync(ct)
                : null;
            return new Person(employee.Id, linked?.Id, employee.FullName, job ?? linked?.Position);
        }

        if (userId is { } uid)
        {
            if (uid == ctx.UserId)
            {
                throw new FieldValidationException("Заявку на себя подать нельзя.");
            }

            var user = await db.Users.AsNoTracking()
                           .Where(u => u.Id == uid && u.IsActive && (u.DepartmentId == department.Id || u.Roles.Any(r => r.Role.DepartmentId == department.Id)))
                           .Select(u => new { u.Id, u.FullName, u.Position }).FirstOrDefaultAsync(ct)
                       ?? throw new FieldValidationException("Сотрудник не найден в отделе — обновите страницу.");
            var employee = await db.HrEmployees.AsNoTracking().Where(e => e.UserId == uid && e.Status == HrEmployeeStatus.Working).Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(ct);
            return new Person(employee, user.Id, user.FullName, user.Position);
        }

        throw new FieldValidationException("Выберите сотрудника.");
    }

    private async Task<MyDepartmentRef> DepartmentAsync(MyDepartmentContext ctx, Guid departmentId, CancellationToken ct)
    {
        RequireHead(ctx, departmentId);
        return await db.Departments.AsNoTracking().Where(d => d.Id == departmentId).Select(d => new MyDepartmentRef(d.Id, d.Code, d.Name)).FirstOrDefaultAsync(ct)
               ?? throw new FieldNotFoundException("Отдел не найден.");
    }

    private static string? Clean(string? value, int max)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length <= max ? v : v[..max];
    }

    /// <summary>
    /// Заявка на увольнение: руководитель — за сотрудника своего отдела; причина обязательна; дата — не в прошлом. С «нужна замена» той же
    /// записью подаётся заявка на замену (HiringRequest вида «замена» — проверки «Подбора»). HR получает уведомление. Сотрудник не увольняется.
    /// </summary>
    public async Task<MyDepartmentRequest> CreateDismissalAsync(MyDepartmentContext ctx, Guid departmentId, DismissalInput input, CancellationToken ct)
    {
        var department = await DepartmentAsync(ctx, departmentId, ct);
        var kind = input.ReasonKind?.Trim().ToLowerInvariant();
        if (kind is null || !HrDismissalReasons.All.Contains(kind))
        {
            throw new FieldValidationException("Выберите причину увольнения.");
        }

        var reason = Clean(input.Reason, 1000) ?? throw new FieldValidationException("Опишите причину увольнения.");
        if (input.DesiredDate is { } date && date < Today())
        {
            throw new FieldValidationException("Желаемая дата увольнения — не в прошлом.");
        }

        var person = await PersonAsync(ctx, department, input.EmployeeId, input.UserId, ct);
        var active = await db.HrDismissalRequests.AsNoTracking()
            .Where(d => d.Status == HrDismissalStatus.Submitted || d.Status == HrDismissalStatus.InReview)
            .Where(d => (person.EmployeeId != null && d.EmployeeId == person.EmployeeId) || (person.UserId != null && d.UserId == person.UserId))
            .Select(d => (int?)d.Number).FirstOrDefaultAsync(ct);
        if (active is { } number)
        {
            throw new FieldConflictException($"На этого сотрудника уже есть заявка на увольнение: № {number}.");
        }

        var now = clock.GetUtcNow();
        var request = new HrDismissalRequest
        {
            DepartmentId = department.Id,
            EmployeeId = person.EmployeeId,
            UserId = person.UserId,
            EmployeeName = person.Name,
            Position = person.Position,
            ReasonKind = kind,
            Reason = reason,
            ManagerComment = Clean(input.Comment, 2000),
            DesiredDate = input.DesiredDate,
            NeedReplacement = input.NeedReplacement,
            CreatedById = ctx.UserId,
            CreatedAt = now,
        };
        db.HrDismissalRequests.Add(request);
        HrStaffHistory.Add(db, HrStaffRequestTypes.Dismissal, request.Id, department.Id, HrStaffHistory.Created, null, nameof(HrDismissalStatus.Submitted),
            request.ManagerComment, ctx.UserId, now);

        HiringRequest? replacement = null;
        OneBase.Domain.Identity.Department? replacementDepartment = null;
        var recruitmentCtx = await recruitment.ContextAsync(ctx.UserId, ctx.Permissions, ct);
        if (input.NeedReplacement)
        {
            (replacement, replacementDepartment) = await recruitment.PrepareReplacementAsync(recruitmentCtx,
                new HiringRequestInput(department.Id, person.Position ?? "Сотрудник", 1, $"Увольнение: {reason}", null, null, null,
                    input.DesiredDate, request.ManagerComment),
                new HiringReplacement(person.Name, null, null, "manager"), ct);
            db.HiringRequests.Add(replacement);
            request.ReplacementRequestId = replacement.Id;
        }

        await db.SaveChangesAsync(ct);

        foreach (var recipient in (await db.ActiveUsersWithAsync(Permissions.HrRead, ct, withoutAdmin: true)).Where(u => u != ctx.UserId))
        {
            notifier.Notify(recipient, UserNotificationKind.StaffRequest, $"Заявка на увольнение № {request.Number}: {request.EmployeeName}",
                $"{department.Name}" + (request.Position is { } p ? $", {p}" : string.Empty) + $". {reason}", "/hr/dismissals");
        }

        await db.SaveChangesAsync(ct);
        if (replacement is not null)
        {
            await recruitment.AnnounceRequestAsync(recruitmentCtx, replacement, replacementDepartment!, ct);
        }

        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "hr.dismissal.created", nameof(HrDismissalRequest), request.Id.ToString(),
            new { request.Number, department = department.Code, employee = request.EmployeeId, user = request.UserId, request.ReasonKind, replacement = replacement?.Number },
            ct);
        return (await RequestsAsync(ctx, department.Id, ct)).First(r => r.Id == request.Id);
    }

    /// <summary>Заявка на замену из «Моего отдела»: кого заменить — сотрудник отдела; дальше — как заявка на замену «Подбора» (решает HR).</summary>
    public async Task<MyDepartmentRequest> CreateReplacementAsync(MyDepartmentContext ctx, Guid departmentId, ReplacementInput input, CancellationToken ct)
    {
        var department = await DepartmentAsync(ctx, departmentId, ct);
        var reason = Clean(input.Reason, 1000) ?? throw new FieldValidationException("Укажите причину замены.");
        if (input.DesiredStart is { } date && date < Today())
        {
            throw new FieldValidationException("Дата «когда нужен» — не в прошлом.");
        }

        var person = await PersonAsync(ctx, department, input.EmployeeId, input.UserId, ct);
        var recruitmentCtx = await recruitment.ContextAsync(ctx.UserId, ctx.Permissions, ct);
        var created = await recruitment.CreateReplacementRequestAsync(recruitmentCtx,
            new HiringRequestInput(department.Id, person.Position ?? "Сотрудник", 1, reason, Clean(input.Requirements, 4000), null, null, input.DesiredStart,
                Clean(input.Comment, 2000)),
            new HiringReplacement(person.Name, null, null, "manager"), ct);
        return (await RequestsAsync(ctx, department.Id, ct)).First(r => r.Id == created.Id);
    }

    /// <summary>Руководитель приостанавливает, возобновляет или закрывает вакансию своего отдела (проверки — RecruitmentService).</summary>
    public async Task<MyDepartmentVacancy> SetVacancyStatusAsync(MyDepartmentContext ctx, Guid vacancyId, HeadVacancyStatusInput input, CancellationToken ct)
    {
        if (!Enum.TryParse<VacancyStatus>(input.Status, true, out var status) || status is not (VacancyStatus.Paused or VacancyStatus.Open or VacancyStatus.Closed))
        {
            throw new FieldValidationException("Статус вакансии: Paused, Open или Closed.");
        }

        var departmentId = await db.Vacancies.AsNoTracking().Where(v => v.Id == vacancyId).Select(v => (Guid?)v.DepartmentId).FirstOrDefaultAsync(ct)
                           ?? throw new FieldNotFoundException("Вакансия не найдена.");
        RequireHead(ctx, departmentId);
        var recruitmentCtx = await recruitment.ContextAsync(ctx.UserId, ctx.Permissions, ct);
        await recruitment.SetVacancyStatusByHeadAsync(recruitmentCtx, vacancyId, status, input.Reason, ct);
        return (await VacanciesAsync(departmentId, clock.GetUtcNow(), ct)).FirstOrDefault(v => v.Id == vacancyId)
               ?? throw new FieldNotFoundException("Вакансия не найдена.");
    }

    /// <summary>Отозвать заявку на увольнение до решения HR: автор или руководитель того же отдела.</summary>
    public async Task<MyDepartmentRequest> CancelDismissalAsync(MyDepartmentContext ctx, Guid id, CancellationToken ct)
    {
        var request = await db.HrDismissalRequests.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new FieldNotFoundException("Заявка не найдена.");
        if (!ctx.HeadOf.Contains(request.DepartmentId) && request.CreatedById != ctx.UserId)
        {
            throw new FieldNotFoundException("Заявка не найдена.");
        }

        if (request.Status is not (HrDismissalStatus.Submitted or HrDismissalStatus.InReview))
        {
            throw new FieldConflictException("По заявке уже принято решение или она отозвана — обновите страницу.");
        }

        var now = clock.GetUtcNow();
        var before = request.Status;
        request.Status = HrDismissalStatus.Cancelled;
        request.UpdatedAt = now;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Dismissal, request.Id, request.DepartmentId, HrStaffHistory.Cancelled, before.ToString(),
            nameof(HrDismissalStatus.Cancelled), null, ctx.UserId, now);
        if (request.ReviewerId is { } reviewer && reviewer != ctx.UserId)
        {
            notifier.Notify(reviewer, UserNotificationKind.StaffRequest, $"Заявка на увольнение № {request.Number} отозвана", request.EmployeeName, "/hr/dismissals");
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "hr.dismissal.cancelled", nameof(HrDismissalRequest), request.Id.ToString(),
            new { request.Number }, ct);
        return (await RequestsAsync(ctx, request.DepartmentId, ct)).First(r => r.Id == request.Id);
    }

    // ---------- HR: заявки на увольнение ----------

    /// <summary>HR (право «HR») видит все заявки на увольнение; руководитель — заявки своих отделов (только чтение и отзыв).</summary>
    public async Task<DismissalList> DismissalsAsync(MyDepartmentContext ctx, string? status, CancellationToken ct)
    {
        if (!ctx.DecidesDismissals && ctx.HeadOf.Count == 0)
        {
            throw new FieldForbiddenException("Заявки на увольнение видят HR и руководители отделов.");
        }

        var query = db.HrDismissalRequests.AsNoTracking();
        if (!ctx.DecidesDismissals)
        {
            query = query.Where(r => ctx.HeadOf.Contains(r.DepartmentId));
        }

        query = status switch
        {
            "open" => query.Where(r => r.Status == HrDismissalStatus.Submitted || r.Status == HrDismissalStatus.InReview),
            "closed" => query.Where(r => r.Status == HrDismissalStatus.Approved || r.Status == HrDismissalStatus.Rejected || r.Status == HrDismissalStatus.Cancelled),
            _ => query,
        };
        var rows = await query.OrderByDescending(r => r.CreatedAt).Take(300).ToListAsync(ct);
        return new DismissalList(await DismissalRowsAsync(ctx, rows, ct), ctx.DecidesDismissals);
    }

    private async Task<List<DismissalRow>> DismissalRowsAsync(MyDepartmentContext ctx, List<HrDismissalRequest> rows, CancellationToken ct)
    {
        var departmentIds = rows.Select(r => r.DepartmentId).Distinct().ToList();
        var departments = await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var names = await NamesAsync(rows.SelectMany(r => new[] { (Guid?)r.CreatedById, r.ReviewerId, r.DecidedById }), ct);
        var employeeIds = rows.Where(r => r.EmployeeId != null).Select(r => r.EmployeeId!.Value).Distinct().ToList();
        var statuses = employeeIds.Count == 0 ? [] : await db.HrEmployees.AsNoTracking().Where(e => employeeIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Status, ct);
        var replacementIds = rows.Where(d => d.ReplacementRequestId != null).Select(d => d.ReplacementRequestId!.Value).ToList();
        var replacementNumbers = replacementIds.Count == 0
            ? []
            : await db.HiringRequests.AsNoTracking().Where(r => replacementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct);
        var events = await EventsAsync(HrStaffRequestTypes.Dismissal, rows.Select(r => r.Id).ToList(), ct);
        return rows.Select(r =>
        {
            var open = r.Status is HrDismissalStatus.Submitted or HrDismissalStatus.InReview;
            return new DismissalRow(r.Id, r.Number, r.DepartmentId, departments.GetValueOrDefault(r.DepartmentId) ?? "—", r.EmployeeName, r.Position,
                r.EmployeeId is { } e ? statuses.GetValueOrDefault(e) : null, r.ReasonKind, r.Reason, r.ManagerComment, r.DesiredDate, r.NeedReplacement,
                r.ReplacementRequestId is { } rep ? replacementNumbers.GetValueOrDefault(rep) : null, r.Status.ToString(), names.GetValueOrDefault(r.CreatedById),
                r.CreatedAt, r.ReviewerId is { } rv ? names.GetValueOrDefault(rv) : null, r.ReviewStartedAt, r.DecidedById is { } d ? names.GetValueOrDefault(d) : null,
                r.DecidedAt, r.DecisionComment, ctx.DecidesDismissals && r.Status == HrDismissalStatus.Submitted, ctx.DecidesDismissals && open,
                open && (ctx.HeadOf.Contains(r.DepartmentId) || r.CreatedById == ctx.UserId), events.GetValueOrDefault(r.Id) ?? []);
        }).ToList();
    }

    private async Task<HrDismissalRequest> ForDecisionAsync(MyDepartmentContext ctx, Guid id, CancellationToken ct)
    {
        if (!ctx.DecidesDismissals)
        {
            throw new FieldForbiddenException("Решение по заявке на увольнение принимает HR (право «HR»).");
        }

        return await db.HrDismissalRequests.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new FieldNotFoundException("Заявка не найдена.");
    }

    /// <summary>HR берёт заявку в работу: автор видит, кто рассматривает.</summary>
    public async Task<DismissalRow> ReviewDismissalAsync(MyDepartmentContext ctx, Guid id, CancellationToken ct)
    {
        var request = await ForDecisionAsync(ctx, id, ct);
        if (request.Status != HrDismissalStatus.Submitted)
        {
            throw new FieldConflictException("Заявка уже в работе или по ней принято решение — обновите страницу.");
        }

        var now = clock.GetUtcNow();
        request.Status = HrDismissalStatus.InReview;
        request.ReviewerId = ctx.UserId;
        request.ReviewStartedAt = now;
        request.UpdatedAt = now;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Dismissal, request.Id, request.DepartmentId, HrStaffHistory.Review, nameof(HrDismissalStatus.Submitted),
            nameof(HrDismissalStatus.InReview), null, ctx.UserId, now);
        if (request.CreatedById != ctx.UserId)
        {
            notifier.Notify(request.CreatedById, UserNotificationKind.StaffRequestStatus, $"Заявка на увольнение № {request.Number} взята в работу HR",
                request.EmployeeName, "/my-department?tab=requests");
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "hr.dismissal.review", nameof(HrDismissalRequest), request.Id.ToString(), new { request.Number }, ct);
        return (await DismissalRowsAsync(ctx, [request], ct))[0];
    }

    /// <summary>
    /// Решение HR: согласовать (комментарий по желанию) или отклонить (причина обязательна). Согласование не увольняет сотрудника — его
    /// оформляют в кадровой системе; автор получает уведомление.
    /// </summary>
    public async Task<DismissalRow> DecideDismissalAsync(MyDepartmentContext ctx, Guid id, bool approve, DismissalDecisionInput input, CancellationToken ct)
    {
        var request = await ForDecisionAsync(ctx, id, ct);
        if (request.Status is not (HrDismissalStatus.Submitted or HrDismissalStatus.InReview))
        {
            throw new FieldConflictException("По заявке уже принято решение или она отозвана — обновите страницу.");
        }

        var comment = Clean(input.Comment, 1000);
        if (!approve && comment is null)
        {
            throw new FieldValidationException("Укажите причину отказа.");
        }

        var now = clock.GetUtcNow();
        var before = request.Status;
        request.Status = approve ? HrDismissalStatus.Approved : HrDismissalStatus.Rejected;
        request.DecidedById = ctx.UserId;
        request.DecidedAt = now;
        request.DecisionComment = comment;
        request.UpdatedAt = now;
        request.ReviewerId ??= ctx.UserId;
        request.ReviewStartedAt ??= now;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Dismissal, request.Id, request.DepartmentId, approve ? HrStaffHistory.Approved : HrStaffHistory.Rejected,
            before.ToString(), request.Status.ToString(), comment, ctx.UserId, now);
        if (request.CreatedById != ctx.UserId)
        {
            notifier.Notify(request.CreatedById, UserNotificationKind.StaffRequestStatus,
                approve ? $"Заявка на увольнение № {request.Number} согласована HR" : $"Заявка на увольнение № {request.Number} отклонена HR",
                approve ? $"{request.EmployeeName}. Увольнение оформляет HR." + (comment is { } c ? $" {c}" : string.Empty) : $"{request.EmployeeName}. {comment}",
                "/my-department?tab=requests");
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), approve ? "hr.dismissal.approved" : "hr.dismissal.rejected", nameof(HrDismissalRequest),
            request.Id.ToString(), new { request.Number }, ct);
        return (await DismissalRowsAsync(ctx, [request], ct))[0];
    }
}
