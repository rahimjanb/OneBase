using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Hr;
using OneBase.Application.Security;
using OneBase.Application.Work;
using OneBase.Domain.Audit;
using OneBase.Domain.Hr;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Work;

namespace OneBase.Application.Recruitment;

/// <summary>
/// Подбор персонала: заявки на сотрудников, вакансии, единая база кандидатов (RecruitmentService.Candidates.cs), настройки и срок
/// хранения. Права проверяются здесь (<see cref="RecruitmentContext"/>): нет права — 403, чужое или удалённое — 404. Изменения — в аудит
/// (<c>recruitment.*</c>, без персональных данных кандидата).
/// </summary>
public sealed partial class RecruitmentService(
    IAppDbContext db,
    IFileStorage storage,
    IEnumerable<IDocumentVisionReader> vision,
    Documents.ResumeDocumentProcessor documents,
    LanguageDetectionService languages,
    UserNotifier notifier,
    RecruitmentExceptions exceptions,
    IAuditLogger audit,
    TimeProvider clock,
    ILogger<RecruitmentService> logger)
{
    public async Task<RecruitmentContext> ContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct)
    {
        var heads = await db.WorkDepartmentHeads.AsNoTracking().Where(h => h.UserId == userId).Select(h => h.DepartmentId).ToListAsync(ct);
        return new RecruitmentContext(userId, permissions.Contains(Permissions.HrRecruitmentRead), permissions.Contains(Permissions.HrRecruitmentManage), heads,
            permissions.Contains(Permissions.HrRecruitmentHhContacts), permissions.Contains(Permissions.HrRecruitmentOffers));
    }

    public async Task<RecruitmentContextView> ContextViewAsync(RecruitmentContext ctx, CancellationToken ct)
    {
        if (!ctx.SeesRequests)
        {
            throw new FieldForbiddenException("Нет доступа к подбору персонала.");
        }

        var departments = await db.Departments.AsNoTracking().OrderBy(d => d.Name).Select(d => new RecruitmentOption(d.Id, d.Name, d.Code)).ToListAsync(ct);
        var recruiters = ctx.SeesCandidates ? await RecruitersAsync(ct) : [];
        return new RecruitmentContextView(ctx.CanRead || ctx.CanManage, ctx.CanManage, ctx.CanRequest,
            ctx.CanManage ? departments : departments.Where(d => ctx.HeadOf.Contains(d.Id)).ToList(),
            ctx.SeesCandidates ? departments : [], recruiters, (await SettingsRowAsync(ct)).RetentionDays);
    }

    private async Task<List<RecruitmentOption>> RecruitersAsync(CancellationToken ct)
    {
        var ids = await db.ActiveUsersWithAsync(Permissions.HrRecruitmentManage, ct);
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName)
            .Select(u => new RecruitmentOption(u.Id, u.FullName)).ToListAsync(ct);
    }

    private static void RequireRead(RecruitmentContext ctx)
    {
        if (!ctx.SeesCandidates)
        {
            throw new FieldForbiddenException("Нет доступа к подбору: нужно право «Подбор персонала: просмотр».");
        }
    }

    private static void RequireManage(RecruitmentContext ctx)
    {
        if (!ctx.CanManage)
        {
            throw new FieldForbiddenException("Менять данные подбора может только HR (право «Подбор персонала: управление»).");
        }
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var set = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return set.Count == 0 ? [] : await db.Users.AsNoTracking().Where(u => set.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    private static string? Clean(string? value, int max)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length <= max ? v : v[..max];
    }

    private static string Required(string? value, int max, string what) =>
        Clean(value, max) ?? throw new FieldValidationException($"Укажите {what}.");

    private static (decimal? From, decimal? To) Salary(decimal? from, decimal? to)
    {
        if (from is < 0 || to is < 0)
        {
            throw new FieldValidationException("Зарплата не может быть отрицательной.");
        }

        if (from is { } f && to is { } t && f > t)
        {
            throw new FieldValidationException("Зарплата «от» больше, чем «до».");
        }

        return (from, to);
    }

    /// <summary>Фиксированная часть не больше верха итоговой вилки; суммы не отрицательные.</summary>
    private static (decimal? Fixed, decimal? VariableMax) Pay(decimal? fixedPart, decimal? variableMax, decimal? from, decimal? to)
    {
        if (fixedPart is < 0 || variableMax is < 0)
        {
            throw new FieldValidationException("Фиксированная и переменная части не могут быть отрицательными.");
        }

        if (fixedPart is { } f && (to ?? from) is { } top && f > top)
        {
            throw new FieldValidationException("Фиксированная часть (оклад) больше итогового заработка «до» — проверьте суммы.");
        }

        return (fixedPart is 0 ? null : fixedPart, variableMax is 0 ? null : variableMax);
    }

    /// <summary>Районы работы: без пустых и повторов, до 30 штук, каждый до 100 символов.</summary>
    public static List<string> Districts(IEnumerable<string> input)
    {
        var list = input.Select(d => (d ?? string.Empty).Trim()).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count > 30)
        {
            throw new FieldValidationException("Районов работы — не больше 30.");
        }

        return list.Select(d => d.Length <= 100 ? d : throw new FieldValidationException("Название района — до 100 символов.")).ToList();
    }

    /// <summary>Ссылка на обучение: http(s), до 500 символов; пусто — null.</summary>
    public static string? TrainingLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var u = url.Trim();
        return u.Length <= 500 && Uri.TryCreate(u, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https"
            ? u
            : throw new FieldValidationException("Ссылка на обучающие материалы — адрес вида https://…, до 500 символов.");
    }

    private static int Headcount(int value) =>
        value is >= 1 and <= 100 ? value : throw new FieldValidationException("Количество — от 1 до 100 человек.");

    private Task AuditAsync(RecruitmentContext ctx, string action, string entityType, Guid id, object? data, CancellationToken ct) =>
        audit.LogAsync(ActorType.User, ctx.UserId.ToString(), action, entityType, id.ToString(), data, ct);

    // ---------- Настройки и согласие ----------

    private async Task<RecruitmentSettings> SettingsRowAsync(CancellationToken ct)
    {
        var settings = await db.RecruitmentSettings.FirstOrDefaultAsync(s => s.Id == 1, ct);
        if (settings is null)
        {
            settings = new RecruitmentSettings();
            db.RecruitmentSettings.Add(settings);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.RecruitmentSettings.Remove(settings);
                settings = await db.RecruitmentSettings.FirstAsync(s => s.Id == 1, ct);
            }
        }

        return settings;
    }

    /// <summary>Действующий текст согласия (последняя версия); нет ни одной — создаётся версия 1 по умолчанию.</summary>
    private async Task<RecruitmentConsentText> ConsentTextAsync(CancellationToken ct)
    {
        var text = await db.RecruitmentConsentTexts.OrderByDescending(t => t.Version).FirstOrDefaultAsync(ct);
        if (text is not null)
        {
            return text;
        }

        text = new RecruitmentConsentText { Version = 1, Text = RecruitmentRules.DefaultConsentText, CreatedAt = clock.GetUtcNow() };
        db.RecruitmentConsentTexts.Add(text);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.RecruitmentConsentTexts.Remove(text);
            text = await db.RecruitmentConsentTexts.OrderByDescending(t => t.Version).FirstAsync(ct);
        }

        return text;
    }

    public async Task<int> RetentionDaysAsync(CancellationToken ct) => (await SettingsRowAsync(ct)).RetentionDays;

    public async Task<RecruitmentSettingsView> SettingsAsync(RecruitmentContext ctx, CancellationToken ct)
    {
        RequireRead(ctx);
        var settings = await SettingsRowAsync(ct);
        var text = await ConsentTextAsync(ct);
        return new RecruitmentSettingsView(settings.RetentionDays, text.Version, text.Text, settings.UpdatedAt);
    }

    /// <summary>Срок хранения и текст согласия. Новый текст — новая версия (у данных согласий остаётся версия, на которую согласились).</summary>
    public async Task<RecruitmentSettingsView> SaveSettingsAsync(RecruitmentContext ctx, RecruitmentSettingsInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        if (input.RetentionDays is < RecruitmentRules.MinRetentionDays or > RecruitmentRules.MaxRetentionDays)
        {
            throw new FieldValidationException($"Срок хранения — от {RecruitmentRules.MinRetentionDays} до {RecruitmentRules.MaxRetentionDays} дней.");
        }

        var consent = Required(input.ConsentText, 8000, "текст согласия");
        var settings = await SettingsRowAsync(ct);
        var current = await ConsentTextAsync(ct);
        var before = settings.RetentionDays;
        settings.RetentionDays = input.RetentionDays;
        settings.UpdatedAt = clock.GetUtcNow();
        settings.UpdatedById = ctx.UserId;
        var newVersion = consent != current.Text;
        if (newVersion)
        {
            db.RecruitmentConsentTexts.Add(new RecruitmentConsentText { Version = current.Version + 1, Text = consent, CreatedAt = clock.GetUtcNow(), CreatedById = ctx.UserId });
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, ctx.UserId.ToString(), "recruitment.settings.saved", nameof(RecruitmentSettings), "1",
            new { retentionBefore = before, retentionAfter = input.RetentionDays, consentVersion = newVersion ? current.Version + 1 : current.Version }, ct);
        return await SettingsAsync(ctx, ct);
    }

    // ---------- Заявки на сотрудника ----------

    public async Task<IReadOnlyList<HiringRequestView>> RequestsAsync(RecruitmentContext ctx, HiringRequestStatus? status, CancellationToken ct,
        HiringRequestKind? kind = null)
    {
        if (!ctx.SeesRequests)
        {
            throw new FieldForbiddenException("Нет доступа к заявкам на сотрудников.");
        }

        var query = db.HiringRequests.AsNoTracking().Include(r => r.Department).AsQueryable();
        if (!ctx.SeesCandidates)
        {
            query = query.Where(r => ctx.HeadOf.Contains(r.DepartmentId) || r.CreatedById == ctx.UserId);
        }

        if (status is { } s)
        {
            query = query.Where(r => r.Status == s);
        }

        if (kind is { } k)
        {
            query = query.Where(r => r.Kind == k);
        }

        var rows = await query.OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync(ct);
        return await RequestViewsAsync(ctx, rows, ct);
    }

    private async Task<List<HiringRequestView>> RequestViewsAsync(RecruitmentContext ctx, List<HiringRequest> rows, CancellationToken ct)
    {
        var names = await NamesAsync(rows.SelectMany(r => new[] { (Guid?)r.CreatedById, r.DecidedById }), ct);
        var vacancyIds = rows.Where(r => r.VacancyId != null).Select(r => r.VacancyId!.Value).ToList();
        var codes = vacancyIds.Count == 0 ? [] : await db.Vacancies.AsNoTracking().Where(v => vacancyIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => (Code: $"V{v.Number}", v.Title, Status: v.Status.ToString()), ct);
        var nodeIds = rows.Where(r => r.OrgNodeId != null).Select(r => r.OrgNodeId!.Value).Distinct().ToList();
        var nodes = nodeIds.Count == 0 ? [] : await db.HrOrgNodes.AsNoTracking().Where(n => nodeIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, n => n.Title, ct);
        return rows.Select(r => new HiringRequestView(r.Id, r.Number, r.DepartmentId, r.Department?.Name ?? "—", r.Position, r.Headcount, r.Reason,
            r.Requirements, r.SalaryFrom, r.SalaryTo, r.DesiredStart, r.Status.ToString(), names.GetValueOrDefault(r.CreatedById), r.CreatedAt,
            r.DecidedById is { } d ? names.GetValueOrDefault(d) : null, r.DecidedAt, r.DecisionComment, r.VacancyId,
            r.VacancyId is { } v && codes.TryGetValue(v, out var cv) ? cv.Code : null,
            r.VacancyId is { } v2 && codes.TryGetValue(v2, out var tv) ? tv.Title : null,
            r.Status == HiringRequestStatus.Submitted && (r.CreatedById == ctx.UserId || ctx.CanManage),
            r.Status == HiringRequestStatus.Submitted && ctx.CanManage,
            r.Kind.ToString(), r.ReplacedName, r.ReplacedLinkoUserId, r.OrgNodeId, r.Source,
            r.VacancyId is { } v3 && codes.TryGetValue(v3, out var sv) ? sv.Status : null,
            r.OrgNodeId is { } n && nodes.TryGetValue(n, out var title) ? title : null, r.OrgVacancyAdded, r.ManagerComment)).ToList();
    }

    private async Task<HiringRequest> RequestAsync(RecruitmentContext ctx, Guid id, CancellationToken ct)
    {
        var request = await db.HiringRequests.Include(r => r.Department).FirstOrDefaultAsync(r => r.Id == id, ct)
                      ?? throw new FieldNotFoundException("Заявка не найдена.");
        if (!ctx.SeesCandidates && !ctx.HeadOf.Contains(request.DepartmentId) && request.CreatedById != ctx.UserId)
        {
            throw new FieldNotFoundException("Заявка не найдена.");
        }

        return request;
    }

    /// <summary>Подать заявку: руководитель — за свой отдел, HR — за любой. HR получает уведомление.</summary>
    public Task<HiringRequestView> CreateRequestAsync(RecruitmentContext ctx, HiringRequestInput input, CancellationToken ct) =>
        CreateRequestCoreAsync(ctx, input, null, ct);

    /// <summary>
    /// Заявка на замену: руководитель — за свой отдел (выдвинул своего сотрудника), HR — за любой; «system» (предложение OneBase по плану ТП)
    /// подтверждает только HR. По одному человеку — одна действующая заявка: поданная или одобренная с незакрытой вакансией.
    /// </summary>
    public async Task<HiringRequestView> CreateReplacementRequestAsync(RecruitmentContext ctx, HiringRequestInput input, HiringReplacement who, CancellationToken ct)
    {
        var (request, department) = await PrepareReplacementAsync(ctx, input, who, ct);
        db.HiringRequests.Add(request);
        await db.SaveChangesAsync(ct);
        await AnnounceRequestAsync(ctx, request, department, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    /// <summary>
    /// Заявка на замену без сохранения — те же проверки (права, «одна действующая заявка на человека»): «Мой отдел» сохраняет её одной записью
    /// с заявкой на увольнение, затем вызывает <see cref="AnnounceRequestAsync"/>. История «подана» уже добавлена в контекст.
    /// </summary>
    public async Task<(HiringRequest Request, OneBase.Domain.Identity.Department Department)> PrepareReplacementAsync(RecruitmentContext ctx, HiringRequestInput input,
        HiringReplacement who, CancellationToken ct)
    {
        if (who.Source == "system" && !ctx.CanManage)
        {
            throw new FieldForbiddenException("Подтвердить предложение OneBase о замене может HR с правом «Подбор: управление».");
        }

        var name = Required(who.Name, 300, "кого заменить");
        var existing = await db.HiringRequests.AsNoTracking()
            .Where(r => r.Kind == HiringRequestKind.Replacement && (r.Status == HiringRequestStatus.Submitted || r.Status == HiringRequestStatus.Approved))
            .Where(r => who.LinkoUserId != null ? r.ReplacedLinkoUserId == who.LinkoUserId : r.OrgNodeId == who.OrgNodeId && r.ReplacedName == name)
            .Select(r => new { r.Number, r.Status, Vacancy = db.Vacancies.Where(v => v.Id == r.VacancyId).Select(v => (VacancyStatus?)v.Status).FirstOrDefault() })
            .ToListAsync(ct);
        if (existing.FirstOrDefault(r => r.Status == HiringRequestStatus.Submitted || r.Vacancy is not VacancyStatus.Closed) is { } open)
        {
            throw new FieldConflictException($"Заявка на замену уже есть: № {open.Number}.");
        }

        return await BuildRequestAsync(ctx, input, r =>
        {
            r.Kind = HiringRequestKind.Replacement;
            r.ReplacedName = name;
            r.ReplacedLinkoUserId = who.LinkoUserId;
            r.OrgNodeId = who.OrgNodeId;
            r.Source = who.Source is "system" ? "system" : "manager";
        }, ct);
    }

    /// <summary>
    /// Заявка на свободную ставку оргструктуры (вид «новый», источник «org»): руководитель — за свой отдел, HR — за любой. Сколько ставок
    /// свободно, проверяет HrOrgVacancyService; заявка закрывает ставку узла, пока она подана или вакансия не закрыта.
    /// </summary>
    public Task<HiringRequestView> CreateOrgRequestAsync(RecruitmentContext ctx, HiringRequestInput input, Guid orgNodeId, CancellationToken ct) =>
        CreateRequestCoreAsync(ctx, input, r =>
        {
            r.OrgNodeId = orgNodeId;
            r.OrgVacancyAdded = true;
            r.Source = "org";
        }, ct);

    /// <summary>Замена: HR добавил +1 вакансию в узел заявки — теперь заявка закрывает эту ставку в «Вакансиях оргструктуры».</summary>
    public async Task MarkOrgVacancyAddedAsync(Guid requestId, CancellationToken ct) =>
        await db.HiringRequests.Where(r => r.Id == requestId).ExecuteUpdateAsync(u => u.SetProperty(r => r.OrgVacancyAdded, true), ct);

    private async Task<HiringRequestView> CreateRequestCoreAsync(RecruitmentContext ctx, HiringRequestInput input, Action<HiringRequest>? extra, CancellationToken ct)
    {
        var (request, department) = await BuildRequestAsync(ctx, input, extra, ct);
        db.HiringRequests.Add(request);
        await db.SaveChangesAsync(ct);
        await AnnounceRequestAsync(ctx, request, department, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    /// <summary>Заявка из формы — проверки и сборка без сохранения; в контекст добавлена только строка истории «подана».</summary>
    private async Task<(HiringRequest Request, OneBase.Domain.Identity.Department Department)> BuildRequestAsync(RecruitmentContext ctx, HiringRequestInput input,
        Action<HiringRequest>? extra, CancellationToken ct)
    {
        if (!ctx.CanRequest)
        {
            throw new FieldForbiddenException("Заявку на сотрудника подаёт руководитель отдела или HR.");
        }

        if (!ctx.CanManage && !ctx.HeadOf.Contains(input.DepartmentId))
        {
            throw new FieldForbiddenException("Заявку можно подать только за свой отдел.");
        }

        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == input.DepartmentId, ct)
                         ?? throw new FieldValidationException("Выберите отдел.");
        var (from, to) = Salary(input.SalaryFrom, input.SalaryTo);
        var request = new HiringRequest
        {
            DepartmentId = department.Id,
            Position = Required(input.Position, 200, "должность"),
            Headcount = Headcount(input.Headcount),
            Reason = Clean(input.Reason, 1000),
            Requirements = Clean(input.Requirements, 4000),
            SalaryFrom = from,
            SalaryTo = to,
            DesiredStart = input.DesiredStart,
            ManagerComment = Clean(input.ManagerComment, 2000),
            CreatedById = ctx.UserId,
        };
        extra?.Invoke(request);
        HrStaffHistory.Add(db, HrStaffRequestTypes.Hiring, request.Id, request.DepartmentId, HrStaffHistory.Created, null, nameof(HiringRequestStatus.Submitted),
            request.ManagerComment, ctx.UserId, clock.GetUtcNow());
        return (request, department);
    }

    /// <summary>После сохранения новой заявки: уведомление тем, кто ведёт подбор (кроме автора), и запись в аудит.</summary>
    public async Task AnnounceRequestAsync(RecruitmentContext ctx, HiringRequest request, OneBase.Domain.Identity.Department department, CancellationToken ct)
    {
        foreach (var recipient in (await db.ActiveUsersWithAsync(Permissions.HrRecruitmentManage, ct)).Where(u => u != ctx.UserId))
        {
            var replacement = request.Kind == HiringRequestKind.Replacement;
            notifier.Notify(recipient, UserNotificationKind.HiringRequest,
                replacement ? $"Заявка на замену № {request.Number}: {request.ReplacedName}" : $"Заявка на сотрудника № {request.Number}: {request.Position}",
                $"{department.Name}, {request.Position}", replacement ? "/hr/replacements" : "/hr/recruitment/requests?tab=requests");
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.request.created", nameof(HiringRequest), request.Id,
            new { request.Number, department = department.Code, request.Position, request.Headcount, kind = request.Kind.ToString(), request.ReplacedName,
                request.ReplacedLinkoUserId, request.Source, orgNode = request.OrgNodeId }, ct);
    }

    public async Task<HiringRequestView> CancelRequestAsync(RecruitmentContext ctx, Guid id, CancellationToken ct)
    {
        var request = await RequestAsync(ctx, id, ct);
        if (request.CreatedById != ctx.UserId && !ctx.CanManage)
        {
            throw new FieldForbiddenException("Отозвать заявку может её автор или HR.");
        }

        EnsureSubmitted(request);
        request.Status = HiringRequestStatus.Cancelled;
        request.UpdatedAt = clock.GetUtcNow();
        HrStaffHistory.Add(db, HrStaffRequestTypes.Hiring, request.Id, request.DepartmentId, HrStaffHistory.Cancelled, nameof(HiringRequestStatus.Submitted),
            nameof(HiringRequestStatus.Cancelled), null, ctx.UserId, request.UpdatedAt.Value);
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.request.cancelled", nameof(HiringRequest), request.Id, new { request.Number }, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    /// <summary>Одобрить: открывается черновик вакансии с данными заявки (HR дополняет и публикует), автор получает уведомление.</summary>
    public async Task<HiringRequestView> ApproveRequestAsync(RecruitmentContext ctx, Guid id, DecisionInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        var request = await RequestAsync(ctx, id, ct);
        EnsureSubmitted(request);
        var vacancy = new Vacancy
        {
            Title = request.Position,
            DepartmentId = request.DepartmentId,
            HiringRequestId = request.Id,
            Requirements = request.Requirements,
            SalaryFrom = request.SalaryFrom,
            SalaryTo = request.SalaryTo,
            Headcount = request.Headcount,
            RecruiterId = ctx.UserId,
            CreatedById = ctx.UserId,
            Districts = await VacancyRegions.OrgDistrictsAsync(db, request.OrgNodeId, ct), // районы — из региона ставки, HR поправит
        };
        db.Vacancies.Add(vacancy);
        request.Status = HiringRequestStatus.Approved;
        request.DecidedById = ctx.UserId;
        request.DecidedAt = clock.GetUtcNow();
        request.DecisionComment = Clean(input.Comment, 1000);
        request.VacancyId = vacancy.Id;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Hiring, request.Id, request.DepartmentId, HrStaffHistory.Approved, nameof(HiringRequestStatus.Submitted),
            nameof(HiringRequestStatus.Approved), request.DecisionComment, ctx.UserId, request.DecidedAt.Value);
        await db.SaveChangesAsync(ct);
        notifier.Notify(request.CreatedById, UserNotificationKind.HiringRequestStatus, $"Заявка № {request.Number} одобрена: {request.Position}",
            $"Открыта вакансия V{vacancy.Number}." + (request.DecisionComment is { } c ? $" {c}" : string.Empty), "/hr/recruitment/requests?tab=requests");
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.request.approved", nameof(HiringRequest), request.Id, new { request.Number, vacancy = vacancy.Code }, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    /// <summary>
    /// Одобрить с готовой вакансией (заявки на замену): HR заполняет поля вакансии (те же проверки, что у «Новой вакансии»), вакансия связана
    /// с заявкой и сразу открыта (Open) или остаётся черновиком; автор заявки получает уведомление.
    /// </summary>
    public async Task<HiringRequestView> ApproveWithVacancyAsync(RecruitmentContext ctx, Guid id, ApproveWithVacancyInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        var request = await RequestAsync(ctx, id, ct);
        EnsureSubmitted(request);
        var vacancy = new Vacancy { Title = "—", DepartmentId = input.Vacancy.DepartmentId, CreatedById = ctx.UserId, HiringRequestId = request.Id };
        await ApplyAsync(vacancy, input.Vacancy, ct);
        vacancy.RecruiterId ??= ctx.UserId;
        if (vacancy.Districts.Count == 0)
        {
            vacancy.Districts = await VacancyRegions.OrgDistrictsAsync(db, request.OrgNodeId, ct);
        }

        db.Vacancies.Add(vacancy);
        request.Status = HiringRequestStatus.Approved;
        request.DecidedById = ctx.UserId;
        request.DecidedAt = clock.GetUtcNow();
        request.DecisionComment = Clean(input.Comment, 1000);
        request.VacancyId = vacancy.Id;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Hiring, request.Id, request.DepartmentId, HrStaffHistory.Approved, nameof(HiringRequestStatus.Submitted),
            nameof(HiringRequestStatus.Approved), request.DecisionComment, ctx.UserId, request.DecidedAt.Value);
        await db.SaveChangesAsync(ct);
        if (input.Open)
        {
            await SetVacancyStatusAsync(ctx, vacancy.Id, VacancyStatus.Open, ct);
        }

        notifier.Notify(request.CreatedById, UserNotificationKind.HiringRequestStatus, $"Заявка № {request.Number} одобрена: {request.Position}",
            $"{(input.Open ? "Открыта" : "Создана")} вакансия V{vacancy.Number}." + (request.DecisionComment is { } c ? $" {c}" : string.Empty),
            request.Kind == HiringRequestKind.Replacement ? "/hr/replacements" : "/hr/recruitment/requests?tab=requests");
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.request.approved", nameof(HiringRequest), request.Id, new { request.Number, vacancy = vacancy.Code, open = input.Open }, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    public async Task<HiringRequestView> RejectRequestAsync(RecruitmentContext ctx, Guid id, DecisionInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        var comment = Required(input.Comment, 1000, "причину отказа");
        var request = await RequestAsync(ctx, id, ct);
        EnsureSubmitted(request);
        request.Status = HiringRequestStatus.Rejected;
        request.DecidedById = ctx.UserId;
        request.DecidedAt = clock.GetUtcNow();
        request.DecisionComment = comment;
        HrStaffHistory.Add(db, HrStaffRequestTypes.Hiring, request.Id, request.DepartmentId, HrStaffHistory.Rejected, nameof(HiringRequestStatus.Submitted),
            nameof(HiringRequestStatus.Rejected), comment, ctx.UserId, request.DecidedAt.Value);
        await db.SaveChangesAsync(ct);
        notifier.Notify(request.CreatedById, UserNotificationKind.HiringRequestStatus, $"Заявка № {request.Number} отклонена: {request.Position}",
            request.DecisionComment, request.Kind == HiringRequestKind.Replacement ? "/hr/replacements" : "/hr/recruitment/requests?tab=requests");
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.request.rejected", nameof(HiringRequest), request.Id, new { request.Number }, ct);
        return (await RequestViewsAsync(ctx, [request], ct))[0];
    }

    private static void EnsureSubmitted(HiringRequest request)
    {
        if (request.Status != HiringRequestStatus.Submitted)
        {
            throw new FieldConflictException("По заявке уже принято решение или она отозвана — обновите страницу.");
        }
    }

    // ---------- Вакансии ----------

    public async Task<IReadOnlyList<VacancyRow>> VacanciesAsync(RecruitmentContext ctx, VacancyStatus? status, string? search, CancellationToken ct)
    {
        RequireRead(ctx);
        var query = db.Vacancies.AsNoTracking().Include(v => v.Department).AsQueryable();
        if (status is { } s)
        {
            query = query.Where(v => v.Status == s);
        }

        if (Clean(search, 100) is { } q)
        {
            var lower = q.ToLower();
            query = query.Where(v => v.Title.ToLower().Contains(lower) || (v.City != null && v.City.ToLower().Contains(lower)));
        }

        var rows = await query.OrderBy(v => v.ArchivedAt != null ? 4 : v.Status == VacancyStatus.Open ? 0 : v.Status == VacancyStatus.Draft ? 1 : v.Status == VacancyStatus.Paused ? 2 : 3)
            .ThenByDescending(v => v.CreatedAt).Take(1000).ToListAsync(ct);
        var ids = rows.Select(v => v.Id).ToList();
        var stages = await db.CandidateApplications.AsNoTracking().Where(a => ids.Contains(a.VacancyId))
            .GroupBy(a => new { a.VacancyId, a.Stage }).Select(g => new { g.Key.VacancyId, g.Key.Stage, Count = g.Count() }).ToListAsync(ct);
        var names = await NamesAsync(rows.Select(v => v.RecruiterId), ct);
        var telegram = (await db.VacancyPublications.AsNoTracking().Where(p => ids.Contains(p.VacancyId) && p.Status == PublicationStatus.Sent)
            .Select(p => p.VacancyId).Distinct().ToListAsync(ct)).ToHashSet();
        return rows.Select(v => new VacancyRow(v.Id, v.Code, v.Title, v.Department?.Name ?? "—", v.Status.ToString(), v.Headcount, v.SalaryFrom, v.SalaryTo, v.City,
            v.RecruiterId is { } r ? names.GetValueOrDefault(r) : null,
            stages.Where(x => x.VacancyId == v.Id && !RecruitmentRules.IsClosed(x.Stage)).Sum(x => x.Count),
            stages.Where(x => x.VacancyId == v.Id && x.Stage == ApplicationStage.Hired).Sum(x => x.Count),
            v.CreatedAt, v.OpenedAt, v.DepartmentId, v.UpdatedAt ?? v.CreatedAt, v.HhVacancyId != null, telegram.Contains(v.Id), v.Source.ToString(), v.HhState,
            v.HhSyncedAt, v.HhSyncError, v.ArchivedAt, stages.Where(x => x.VacancyId == v.Id).Sum(x => x.Count), v.HhVacancyId)).ToList();
    }

    /// <summary>
    /// Счётчики кнопок разделов (кроме собеседований сегодня и непрочитанных диалогов — их считают InterviewService и HrDialogService):
    /// открытые вакансии, кандидаты с незакрытым откликом, действующие публикации открытых вакансий, открытые исключения, HH подключён и включён.
    /// </summary>
    public async Task<RecruitmentNavView> NavAsync(RecruitmentContext ctx, CancellationToken ct)
    {
        RequireRead(ctx);
        var open = await db.Vacancies.CountAsync(v => v.Status == VacancyStatus.Open, ct);
        var inWork = await db.CandidateApplications
            .Where(a => a.Stage != ApplicationStage.Hired && a.Stage != ApplicationStage.Rejected && a.Stage != ApplicationStage.Withdrawn)
            .Select(a => a.CandidateId).Distinct().CountAsync(ct);
        var publications = await db.VacancyPublications.CountAsync(p =>
            (p.Status == PublicationStatus.Scheduled || p.Status == PublicationStatus.Sending || p.Status == PublicationStatus.Sent)
            && db.Vacancies.Any(v => v.Id == p.VacancyId && v.Status == VacancyStatus.Open), ct);
        var exceptionsOpen = await db.RecruitmentExceptions.CountAsync(e => e.Status == RecruitmentExceptionStatus.Open, ct);
        var hh = await db.HhConnections.AnyAsync(h => h.Enabled && h.ProtectedAccessToken != null, ct);
        return new RecruitmentNavView(open, inWork, 0, publications, 0, exceptionsOpen, hh);
    }

    public async Task<VacancyView> VacancyAsync(RecruitmentContext ctx, Guid id, CancellationToken ct)
    {
        RequireRead(ctx);
        var v = await db.Vacancies.AsNoTracking().Include(x => x.Department).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new FieldNotFoundException("Вакансия не найдена.");
        var applications = await db.CandidateApplications.AsNoTracking().Where(a => a.VacancyId == id).Include(a => a.Candidate)
            .OrderBy(a => a.Stage).ThenByDescending(a => a.StageChangedAt).ToListAsync(ct);
        var candidateIds = applications.Select(a => a.CandidateId).ToList();
        var phones = await db.CandidateContacts.AsNoTracking().Where(c => candidateIds.Contains(c.CandidateId) && c.Kind == CandidateContactKind.Phone)
            .GroupBy(c => c.CandidateId).Select(g => new { g.Key, Value = g.OrderByDescending(c => c.Verified).Select(c => c.Value).First() })
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        var names = await NamesAsync([v.RecruiterId], ct);
        var request = v.HiringRequestId is { } rid ? await db.HiringRequests.AsNoTracking().Where(r => r.Id == rid).Select(r => (int?)r.Number).FirstOrDefaultAsync(ct) : null;
        return new VacancyView(v.Id, v.Code, v.Title, v.DepartmentId, v.Department?.Name ?? "—", v.Description, v.Requirements, v.Conditions, v.SalaryFrom,
            v.SalaryTo, v.City, v.EmploymentType, v.Headcount, v.Status.ToString(), v.RecruiterId, v.RecruiterId is { } r ? names.GetValueOrDefault(r) : null,
            v.HiringRequestId, request, v.CreatedAt, v.OpenedAt, v.ClosedAt,
            Enum.GetValues<ApplicationStage>().ToDictionary(s => s.ToString(), s => applications.Count(a => a.Stage == s)),
            applications.Select(a => new VacancyApplicationRow(a.Id, a.CandidateId, a.Candidate?.FullName ?? "—", a.Stage.ToString(), a.Source, a.StageChangedAt,
                phones.GetValueOrDefault(a.CandidateId))).ToList(), v.AiRecruiter, v.Criteria, v.HhVacancyId, v.AgentId,
            v.ScreeningQuestions, v.Source.ToString(), v.HhState, v.HhSyncedAt, v.HhSyncError, v.ArchivedAt, v.SalaryFixed, v.SalaryVariableMax,
            v.SalaryVariableNote, v.Districts, v.TrainingUrl);
    }

    public async Task<VacancyView> CreateVacancyAsync(RecruitmentContext ctx, VacancyInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        var vacancy = new Vacancy { Title = "—", DepartmentId = input.DepartmentId, CreatedById = ctx.UserId };
        await ApplyAsync(vacancy, input, ct);
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.vacancy.created", nameof(Vacancy), vacancy.Id, new { vacancy.Code, vacancy.Title }, ct);
        await AiQuestionsService.RequestAutoAsync(db, clock, vacancy.Id, ct); // AI-вопросы: анализ описания и набор — в фоне
        return await VacancyAsync(ctx, vacancy.Id, ct);
    }

    public async Task<VacancyView> UpdateVacancyAsync(RecruitmentContext ctx, Guid id, VacancyInput input, CancellationToken ct)
    {
        RequireManage(ctx);
        var vacancy = await db.Vacancies.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new FieldNotFoundException("Вакансия не найдена.");
        await ApplyAsync(vacancy, input, ct);
        vacancy.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, "recruitment.vacancy.updated", nameof(Vacancy), vacancy.Id, new { vacancy.Code, vacancy.Title }, ct);
        await AiQuestionsService.RequestAutoAsync(db, clock, vacancy.Id, ct); // набора ещё нет — теперь есть описание; есть — только «устарел»
        return await VacancyAsync(ctx, vacancy.Id, ct);
    }

    /// <summary>Проверить поля вакансии заранее (те же правила, что у «Новой вакансии»), ничего не сохраняя.</summary>
    public Task CheckVacancyAsync(VacancyInput input, CancellationToken ct) =>
        ApplyAsync(new Vacancy { Title = "—", DepartmentId = input.DepartmentId }, input, ct);

    private async Task ApplyAsync(Vacancy vacancy, VacancyInput input, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == input.DepartmentId, ct))
        {
            throw new FieldValidationException("Выберите отдел.");
        }

        var employment = Clean(input.EmploymentType, 16);
        if (employment is not null && !RecruitmentRules.EmploymentTypes.Contains(employment))
        {
            throw new FieldValidationException("Тип занятости: полная, частичная, сменная, удалённая или временная.");
        }

        if (input.RecruiterId is { } recruiter && !(await db.ActiveUsersWithAsync(Permissions.HrRecruitmentManage, ct)).Contains(recruiter))
        {
            throw new FieldValidationException("Рекрутер — сотрудник с правом «Подбор персонала: управление».");
        }

        var (from, to) = Salary(input.SalaryFrom, input.SalaryTo);
        vacancy.Title = Required(input.Title, 200, "название вакансии");
        vacancy.DepartmentId = input.DepartmentId;
        vacancy.Description = Clean(input.Description, 8000);
        vacancy.Requirements = Clean(input.Requirements, 4000);
        vacancy.Conditions = Clean(input.Conditions, 4000);
        vacancy.SalaryFrom = from;
        vacancy.SalaryTo = to;
        (vacancy.SalaryFixed, vacancy.SalaryVariableMax) = Pay(input.SalaryFixed, input.SalaryVariableMax, from, to);
        vacancy.SalaryVariableNote = Clean(input.SalaryVariableNote, 1000);
        if (input.Districts is { } districts)
        {
            vacancy.Districts = Districts(districts);
        }

        vacancy.TrainingUrl = TrainingLink(input.TrainingUrl);
        vacancy.City = Clean(input.City, 100);
        vacancy.EmploymentType = employment;
        vacancy.Headcount = Headcount(input.Headcount);
        vacancy.RecruiterId = input.RecruiterId;
    }

    /// <summary>
    /// Открыть, приостановить, закрыть вакансию. Закрытие: кандидаты, у которых подбор по ней ещё идёт, получают отказ «вакансия закрыта» —
    /// иначе их данные хранились бы бессрочно.
    /// </summary>
    /// <summary>
    /// «В архив» / «Из архива»: в архив — только закрытая вакансия (убирается из рабочих списков, кандидаты и история остаются); из архива —
    /// остаётся закрытой. Вакансии из HH попадают в архив сами, когда их закрыли или удалили на HH.
    /// </summary>
    public async Task<VacancyView> ArchiveVacancyAsync(RecruitmentContext ctx, Guid id, bool archive, CancellationToken ct)
    {
        RequireManage(ctx);
        var vacancy = await db.Vacancies.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new FieldNotFoundException("Вакансия не найдена.");
        if (archive && vacancy.Status != VacancyStatus.Closed)
        {
            throw new FieldValidationException("В архив — только закрытую вакансию: сначала закройте её.");
        }

        if ((vacancy.ArchivedAt is not null) == archive)
        {
            return await VacancyAsync(ctx, id, ct);
        }

        var now = clock.GetUtcNow();
        (vacancy.ArchivedAt, vacancy.UpdatedAt) = (archive ? now : null, now);
        await db.SaveChangesAsync(ct);
        await AuditAsync(ctx, archive ? "recruitment.vacancy.archived" : "recruitment.vacancy.unarchived", nameof(Vacancy), vacancy.Id, new { vacancy.Code }, ct);
        return await VacancyAsync(ctx, id, ct);
    }

    public async Task<VacancyView> SetVacancyStatusAsync(RecruitmentContext ctx, Guid id, VacancyStatus status, CancellationToken ct)
    {
        RequireManage(ctx);
        var vacancy = await db.Vacancies.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new FieldNotFoundException("Вакансия не найдена.");
        await ApplyVacancyStatusAsync(ctx, vacancy, status, null, ct);
        return await VacancyAsync(ctx, id, ct);
    }

    /// <summary>Что руководитель может сделать с вакансией своего отдела: приостановить открытую, возобновить приостановленную, закрыть.</summary>
    public static bool HeadCan(VacancyStatus from, VacancyStatus to) => (from, to) switch
    {
        (VacancyStatus.Open, VacancyStatus.Paused) => true,
        (VacancyStatus.Paused, VacancyStatus.Open) => true,
        (VacancyStatus.Draft or VacancyStatus.Open or VacancyStatus.Paused, VacancyStatus.Closed) => true,
        _ => false,
    };

    /// <summary>
    /// «Мой отдел»: руководитель приостанавливает, возобновляет или закрывает вакансию своего отдела (HR — любую). Закрыть — с причиной:
    /// незакрытые отклики закрываются, как при закрытии в HR. Опубликовать черновик руководитель не может — это решение HR. Рекрутер вакансии
    /// и HR получают уведомление; изменение — в истории заявок отдела.
    /// </summary>
    public async Task SetVacancyStatusByHeadAsync(RecruitmentContext ctx, Guid id, VacancyStatus status, string? reason, CancellationToken ct)
    {
        var vacancy = await db.Vacancies.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new FieldNotFoundException("Вакансия не найдена.");
        if (!ctx.CanManage && !ctx.HeadOf.Contains(vacancy.DepartmentId))
        {
            throw new FieldNotFoundException("Вакансия не найдена.");
        }

        if (vacancy.Status == status)
        {
            return;
        }

        if (!HeadCan(vacancy.Status, status))
        {
            throw new FieldValidationException(vacancy.Status == VacancyStatus.Closed
                ? "Вакансия уже закрыта — открыть её снова может HR."
                : status == VacancyStatus.Open ? "Возобновить можно только приостановленную вакансию; черновик публикует HR." : "Так изменить вакансию нельзя.");
        }

        var comment = Clean(reason, 1000);
        if (status == VacancyStatus.Closed && comment is null)
        {
            throw new FieldValidationException("Укажите, почему закрываете вакансию: отклики кандидатов будут закрыты.");
        }

        var before = vacancy.Status;
        await ApplyVacancyStatusAsync(ctx, vacancy, status, comment, ct);
        var verb = status switch { VacancyStatus.Paused => "приостановил", VacancyStatus.Open => "возобновил", _ => "закрыл" };
        var actor = await db.Users.AsNoTracking().Where(u => u.Id == ctx.UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "Руководитель";
        var recipients = (await db.ActiveUsersWithAsync(Permissions.HrRecruitmentManage, ct)).ToHashSet();
        if (vacancy.RecruiterId is { } recruiter)
        {
            recipients.Add(recruiter);
        }

        recipients.Remove(ctx.UserId);
        foreach (var recipient in recipients)
        {
            notifier.Notify(recipient, UserNotificationKind.StaffRequest, $"{actor} {verb} вакансию {vacancy.Code}: {vacancy.Title}",
                comment ?? (before == VacancyStatus.Paused ? "Подбор снова идёт." : null), $"/hr/recruitment/vacancies/{vacancy.Id}");
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Смена статуса вакансии: даты, архив, закрытие откликов, история заявок отдела и аудит. Права проверяет вызывающий.</summary>
    private async Task ApplyVacancyStatusAsync(RecruitmentContext ctx, Vacancy vacancy, VacancyStatus status, string? comment, CancellationToken ct)
    {
        var id = vacancy.Id;
        if (vacancy.Status == status)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var before = vacancy.Status;
        vacancy.Status = status;
        vacancy.UpdatedAt = now;
        if (status == VacancyStatus.Open)
        {
            vacancy.OpenedAt ??= now;
            vacancy.ClosedAt = null;
        }

        if (status != VacancyStatus.Closed)
        {
            vacancy.ArchivedAt = null; // открыли или поставили на паузу — из архива
        }

        var closed = 0;
        if (status == VacancyStatus.Closed)
        {
            vacancy.ClosedAt = now;
            var open = await db.CandidateApplications.Where(a => a.VacancyId == id).ToListAsync(ct);
            foreach (var application in open.Where(a => !RecruitmentRules.IsClosed(a.Stage)))
            {
                Stage(application, ApplicationStage.Rejected, "Вакансия закрыта", "Вакансия закрыта", ctx.UserId, now);
                closed++;
            }
        }

        HrStaffHistory.Add(db, HrStaffRequestTypes.Vacancy, vacancy.Id, vacancy.DepartmentId, HrStaffHistory.Status, before.ToString(), status.ToString(),
            comment, ctx.UserId, now);
        await db.SaveChangesAsync(ct);
        foreach (var candidateId in await db.CandidateApplications.AsNoTracking().Where(a => a.VacancyId == id).Select(a => a.CandidateId).Distinct().ToListAsync(ct))
        {
            await RefreshRetentionAsync(candidateId, touch: false, ct);
        }

        await AuditAsync(ctx, "recruitment.vacancy.status", nameof(Vacancy), vacancy.Id, new { vacancy.Code, from = before.ToString(), to = status.ToString(), closed }, ct);
        if (status == VacancyStatus.Open)
        {
            await AiQuestionsService.RequestAutoAsync(db, clock, vacancy.Id, ct); // открыли без набора вопросов — сделать
        }
    }
}
