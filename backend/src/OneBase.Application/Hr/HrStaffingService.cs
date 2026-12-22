using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Sales;
using OneBase.Domain.Audit;
using OneBase.Domain.Hr;

namespace OneBase.Application.Hr;

/// <summary>
/// Должность участка в «Штате и нормативе»: Norm — норматив; Slots — ставок в штатке без замороженных (и без снятых по нормативу); Busy — занято
/// (в наличии, на замену, стажировка); Vacancies — открытые вакансии; Replacing — работают, но ищем замену; Gap — нет ставки до норматива
/// (норматив − ставок); Cut — вакантных ставок снято по нормативу; Over — занятых ставок сверх норматива.
/// </summary>
public sealed record HrStaffingRoleStat(int Norm, int Slots, int Busy, int Vacancies, int Replacing, int Gap, int Cut, int Over);

/// <summary>
/// Агент Linko участка за последние 30 дней: Id пользователя Linko (он же «код CRM» штатки), имя, вид (tp — ТП, svr — супервайзер), заказы
/// (не отменённые), кг за 30 дней и с начала месяца, последний заказ, активен ли в Linko, есть ли в штатке; Job — должность Linko, если она не
/// «агент» (подсказка, почему вид определён так).
/// </summary>
public sealed record HrStaffingAgent(
    long LinkoUserId,
    string Name,
    string Type,
    int Orders,
    decimal Kg,
    decimal KgMonth,
    DateOnly? LastOrder,
    bool Active,
    bool InStaff,
    string? Job);

/// <summary>Ставка ТП «работает» по штатке, но у её человека нет ни одного заказа в Linko за 30 дней.</summary>
public sealed record HrStaffingSilentSlot(string Code, string Role, string? PersonName, long LinkoUserId);

/// <summary>
/// Участок (регион оргструктуры): нормативы и ставки по СВР, ТП кондитерке и ТП Twizos, их сумма; TpBusy — ТП, которые работают по штатке;
/// LinkoTp — ТП по факту (агенты с заказом в Linko за 30 дней; null — филиал Linko не сопоставлен или данных Linko нет); LinkoBranches —
/// филиалы Linko участка; Agents и Silent — подробно «Агенты по факту». CanOpenSlots — пользователь может открыть здесь новую ставку.
/// </summary>
public sealed record HrStaffingRow(
    Guid RegionId,
    string Title,
    string? Dealer,
    Guid? PmId,
    string? PmTitle,
    string? PmPerson,
    HrStaffingRoleStat Svr,
    HrStaffingRoleStat TpCandy,
    HrStaffingRoleStat TpTwizos,
    int Norm,
    int Slots,
    int Busy,
    int Vacancies,
    int Replacing,
    int Gap,
    int TpBusy,
    int? LinkoTp,
    IReadOnlyList<string> LinkoBranches,
    IReadOnlyList<HrStaffingAgent> Agents,
    IReadOnlyList<HrStaffingSilentSlot> Silent,
    bool CanOpenSlots);

/// <summary>Итог по показанным участкам: суммы по должностям и всего; LinkoTp — null, если Linko недоступен.</summary>
public sealed record HrStaffingTotals(
    int Regions,
    HrStaffingRoleStat Svr,
    HrStaffingRoleStat TpCandy,
    HrStaffingRoleStat TpTwizos,
    int Norm,
    int Slots,
    int Busy,
    int Vacancies,
    int Replacing,
    int Gap,
    int TpBusy,
    int? LinkoTp);

/// <summary>Изменение норматива: когда, кто (пользователь OneBase или подпись из артефакта), участок, должность, было → стало.</summary>
public sealed record HrStaffingNormLog(DateTimeOffset At, string? By, Guid RegionId, string Region, string Role, int From, int To);

/// <summary>
/// «Штат и норматив»: Scope — all (HR) или rm (свои участки РМ); CanEditNorm — норматив меняет HR; CanOpenSlots — новую ставку открывают HR и
/// РМ своих участков. LinkoFrom..LinkoTo — окно «по факту» (30 дней по сегодня); History — последние изменения норматива видимых участков.
/// </summary>
public sealed record HrStaffing(
    string Scope,
    bool CanEditNorm,
    bool CanOpenSlots,
    bool LinkoAvailable,
    DateOnly LinkoFrom,
    DateOnly LinkoTo,
    IReadOnlyList<HrStaffingRow> Rows,
    HrStaffingTotals Totals,
    IReadOnlyList<HrStaffingNormLog> History);

/// <summary>Новый норматив участка по должности (<see cref="HrSlotRoles"/>), от 0 до 999.</summary>
public sealed record HrStaffingNormInput(string Role, int Value);

/// <summary>Открыть ставки участка: должность, сколько (1–10), территория или районы (необязательно).</summary>
public sealed record HrStaffingSlotsInput(string Role, int Count, string? Note);

/// <summary>Результат «+ ставка»: коды открытых ставок и обновлённый экран.</summary>
public sealed record HrStaffingOpened(IReadOnlyList<string> Codes, HrStaffing Staffing);

/// <summary>
/// HR → «Оргструктура» → «Штат и норматив» (перенос вкладки HR-блока «Полевого контроля»): по каждому участку СВР — норматив СВР, ТП кондитерки
/// и ТП Twizos, ставки штатки и их статусы, вакансии, «не хватает ставок» и ТП по факту из Linko. Видят HR (все участки) и РМ своих участков —
/// как «Численность по регионам» (доступ общий, <see cref="HrOrgHeadcountService"/>). Норматив меняет HR (норматив СВР — тот же «План СВР»,
/// норматив ТП в сумме — «План ТП» «Численности»), каждое изменение — в истории; новую ставку («+ ставка») открывают HR и РМ своих участков.
/// Если норматив меньше ставок, лишние ВАКАНТНЫЕ ставки считаются замороженными («снято по нормативу»): сначала открытые через «+ ставку»,
/// потом с конца штатки; занятые не трогаются — их видно как «сверх норматива».
/// </summary>
public sealed partial class HrStaffingService(IAppDbContext db, HrOrgHeadcountService headcount, IAuditLogger audit, TimeProvider time)
{
    /// <summary>Предел норматива участка — защита от опечаток.</summary>
    public const int MaxNorm = HrOrgHeadcountService.MaxCount;

    /// <summary>Сколько ставок можно открыть за раз.</summary>
    public const int MaxOpen = 10;

    /// <summary>Окно «по факту»: заказы в Linko за последние 30 дней.</summary>
    public const int FactDays = 30;

    public const string NormAction = "hr.org.norm";
    public const string OpenedAction = "hr.org.slots.opened";

    /// <summary>Подписи должностей — для журнала и ошибок.</summary>
    public static string RoleLabel(string role) => role switch
    {
        HrSlotRoles.Svr => "СВР",
        HrSlotRoles.TpCandy => "ТП кондитерка",
        HrSlotRoles.TpTwizos => "ТП Twizos",
        _ => role,
    };

    public Task<HrHeadcountAccess> ContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct) =>
        headcount.ContextAsync(userId, permissions, ct);

    public async Task<HrStaffing> ListAsync(HrHeadcountAccess access, CancellationToken ct)
    {
        var nodes = await db.HrOrgNodes.AsNoTracking().ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        var children = nodes.Where(n => n.ParentId != null).ToLookup(n => n.ParentId!.Value);
        var regions = new List<HrOrgNode>();

        void Walk(IEnumerable<HrOrgNode> level, int depth)
        {
            if (depth > 64)
            {
                throw new InvalidOperationException("Оргструктура: цикл в подчинении.");
            }

            foreach (var n in level.OrderBy(x => x.SortOrder).ThenBy(x => x.Title, StringComparer.CurrentCulture))
            {
                if (n.Kind == HrOrgKinds.Region && access.Sees(n.Id))
                {
                    regions.Add(n);
                }

                Walk(children[n.Id], depth + 1);
            }
        }

        Walk(nodes.Where(n => n.ParentId == null || !byId.ContainsKey(n.ParentId.Value)), 0);

        var ids = regions.Select(r => r.Id).ToList();
        var slots = await db.HrOrgSlots.AsNoTracking().Where(s => ids.Contains(s.RegionId)).ToListAsync(ct);
        var cut = CutSlots(slots, regions.ToDictionary(r => r.Id));
        var today = SecondarySales.Today(time.GetUtcNow());
        var from = today.AddDays(-(FactDays - 1));
        var linko = access.Visibility is null ? null : await LinkoAsync(nodes.Where(n => n.Kind == HrOrgKinds.Region).ToList(), from, today, ct);

        var rows = regions.Select(n =>
        {
            var mine = slots.Where(s => s.RegionId == n.Id).ToList();
            var svr = Stat(mine, HrSlotRoles.Svr, n.SvrPlan, cut);
            var candy = Stat(mine, HrSlotRoles.TpCandy, n.TpNorm, cut);
            var twizos = Stat(mine, HrSlotRoles.TpTwizos, n.TwizosNorm, cut);
            var tpBusy = mine.Count(s => HrSlotRoles.IsTp(s.Role) && HrSlotStatuses.IsBusy(EffectiveStatus(s, cut)));
            var fact = linko?.Regions.GetValueOrDefault(n.Id);
            var agents = fact?.Agents ?? [];
            var silent = linko is null ? [] : mine
                .Where(s => HrSlotRoles.IsTp(s.Role) && HrSlotStatuses.IsBusy(EffectiveStatus(s, cut)) && s.LinkoUserId is { } u && !linko.Ordered.Contains(u))
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Code, StringComparer.Ordinal)
                .Select(s => new HrStaffingSilentSlot(s.Code, s.Role, s.PersonName, s.LinkoUserId!.Value)).ToList();
            var pm = HrOrgHeadcountService.PmOf(byId, n);
            return new HrStaffingRow(
                n.Id,
                n.Title,
                n.Dealer,
                pm?.Id,
                pm?.Title,
                pm?.PersonName,
                svr,
                candy,
                twizos,
                svr.Norm + candy.Norm + twizos.Norm,
                svr.Slots + candy.Slots + twizos.Slots,
                svr.Busy + candy.Busy + twizos.Busy,
                svr.Vacancies + candy.Vacancies + twizos.Vacancies,
                svr.Replacing + candy.Replacing + twizos.Replacing,
                svr.Gap + candy.Gap + twizos.Gap,
                tpBusy,
                linko is null || fact is null ? null : agents.Count(a => a.Type == AgentTp),
                fact?.Branches ?? [],
                agents,
                silent,
                access.Sees(n.Id));
        }).ToList();

        var history = await HistoryAsync(regions, ct);
        return new HrStaffing(
            access.Hr ? "all" : "rm",
            access.Hr,
            rows.Any(r => r.CanOpenSlots),
            linko is not null,
            from,
            today,
            rows,
            TotalsOf(rows, linko is not null),
            history);
    }

    /// <summary>Новый норматив участка по должности: только HR; число 0…999; без изменений — без записи в историю.</summary>
    public async Task<HrStaffing> SetNormAsync(HrHeadcountAccess access, Guid regionId, HrStaffingNormInput input, CancellationToken ct)
    {
        if (!access.Hr)
        {
            throw new FieldForbiddenException("Норматив штата меняет HR — РМ видит норматив своих участков и открывает новые ставки.");
        }

        var role = Role(input.Role);
        if (input.Value is < 0 or > MaxNorm)
        {
            throw new FieldValidationException($"Норматив — целое число от 0 до {MaxNorm}.");
        }

        var node = await RegionAsync(regionId, ct);
        var before = NormOf(node, role);
        if (before == input.Value)
        {
            return await ListAsync(access, ct);
        }

        var now = time.GetUtcNow();
        SetNorm(node, role, input.Value);
        node.UpdatedAt = now;
        node.UpdatedById = access.UserId;
        db.HrOrgNormChanges.Add(new HrOrgNormChange { RegionId = node.Id, Role = role, From = before, To = input.Value, ById = access.UserId, At = now });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, access.UserId.ToString(), NormAction, nameof(HrOrgNode), node.Id.ToString(),
            new { role, from = before, to = input.Value }, ct);
        return await ListAsync(access, ct);
    }

    /// <summary>
    /// «+ ставка»: открыть на участке Count ставок должности со статусом «вакансия — новая» (HR — на любом участке, РМ — на своём). Код — по
    /// штатке участка (U01-K17, U01-SV3, U01-T07); у участка без ставок — следующий номер участка. Оклад — как у такой же ставки участка,
    /// иначе медиана по должности.
    /// </summary>
    public async Task<HrStaffingOpened> OpenSlotsAsync(HrHeadcountAccess access, Guid regionId, HrStaffingSlotsInput input, CancellationToken ct)
    {
        var role = Role(input.Role);
        if (input.Count is < 1 or > MaxOpen)
        {
            throw new FieldValidationException($"Сколько ставок открыть — от 1 до {MaxOpen}.");
        }

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > 300 })
        {
            throw new FieldValidationException("Территория / районы — не длиннее 300 символов.");
        }

        var node = await RegionAsync(regionId, ct);
        if (!access.Sees(node.Id))
        {
            throw new FieldForbiddenException("Это не ваш участок: ставку открывает РМ участка или HR.");
        }

        var all = await db.HrOrgSlots.AsNoTracking().Select(s => new { s.RegionId, s.Code, s.Role, s.Salary, s.SortOrder }).ToListAsync(ct);
        var mine = all.Where(s => s.RegionId == node.Id).ToList();
        var prefix = PrefixOf(mine.Select(s => s.Code), all.Select(s => s.Code));
        var letter = LetterOf(role);
        var taken = all.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var next = mine.Select(s => NumberOf(s.Code, prefix, letter)).DefaultIfEmpty(0).Max() + 1;
        var salary = mine.Where(s => s.Role == role && s.Salary > 0).Select(s => s.Salary).FirstOrDefault() ?? Median(all.Where(s => s.Role == role).Select(s => s.Salary));
        var order = mine.Select(s => s.SortOrder).DefaultIfEmpty(0).Max();
        var now = time.GetUtcNow();
        var codes = new List<string>();
        for (var i = 0; i < input.Count; i++)
        {
            string code;
            do
            {
                code = letter == "SV" ? $"{prefix}-SV{next}" : $"{prefix}-{letter}{next:00}";
                next++;
            }
            while (!taken.Add(code));

            codes.Add(code);
            db.HrOrgSlots.Add(new HrOrgSlot
            {
                RegionId = node.Id,
                Code = code,
                Role = role,
                Status = HrSlotStatuses.VacancyNew,
                Salary = salary,
                Note = note,
                IsNew = true,
                SortOrder = ++order,
                CreatedAt = now,
                CreatedById = access.UserId,
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new FieldValidationException("Такой код ставки уже заняли — повторите.");
        }

        await audit.LogAsync(ActorType.User, access.UserId.ToString(), OpenedAction, nameof(HrOrgNode), node.Id.ToString(),
            new { role, count = input.Count, codes, note }, ct);
        return new HrStaffingOpened(codes, await ListAsync(access, ct));
    }

    /// <summary>Норматив участка по должности: СВР — SvrPlan (он же «План СВР» «Численности»), ТП — TpNorm и TwizosNorm.</summary>
    public static int NormOf(HrOrgNode node, string role) => role switch
    {
        HrSlotRoles.Svr => node.SvrPlan,
        HrSlotRoles.TpCandy => node.TpNorm,
        HrSlotRoles.TpTwizos => node.TwizosNorm,
        _ => 0,
    };

    private static void SetNorm(HrOrgNode node, string role, int value)
    {
        switch (role)
        {
            case HrSlotRoles.Svr:
                node.SvrPlan = value;
                break;
            case HrSlotRoles.TpCandy:
                node.TpNorm = value;
                break;
            case HrSlotRoles.TpTwizos:
                node.TwizosNorm = value;
                break;
        }
    }

    /// <summary>
    /// Ставки, снятые по нормативу: по участку и должности, если живых ставок (не замороженных) больше норматива, лишние вакантные считаются
    /// замороженными — сначала открытые через «+ ставку», потом с конца штатки (по коду). Занятые не снимаются.
    /// </summary>
    public static HashSet<Guid> CutSlots(IEnumerable<HrOrgSlot> slots, IReadOnlyDictionary<Guid, HrOrgNode> regions)
    {
        var result = new HashSet<Guid>();
        foreach (var group in slots.GroupBy(s => (s.RegionId, s.Role)))
        {
            if (!regions.TryGetValue(group.Key.RegionId, out var region))
            {
                continue;
            }

            var live = group.Where(s => s.Status != HrSlotStatuses.Frozen).ToList();
            var extra = live.Count - NormOf(region, group.Key.Role);
            if (extra <= 0)
            {
                continue;
            }

            foreach (var s in live.Where(s => HrSlotStatuses.IsVacancy(s.Status))
                         .OrderByDescending(s => s.IsNew).ThenByDescending(s => s.Code, StringComparer.Ordinal).Take(extra))
            {
                result.Add(s.Id);
            }
        }

        return result;
    }

    /// <summary>Статус с учётом норматива: снятая по нормативу ставка — «заморожена».</summary>
    public static string EffectiveStatus(HrOrgSlot slot, IReadOnlySet<Guid> cut) => cut.Contains(slot.Id) ? HrSlotStatuses.Frozen : slot.Status;

    public static HrStaffingRoleStat Stat(IEnumerable<HrOrgSlot> slots, string role, int norm, IReadOnlySet<Guid> cut)
    {
        var list = slots.Where(s => s.Role == role).ToList();
        var statuses = list.Select(s => EffectiveStatus(s, cut)).ToList();
        var live = statuses.Count(s => s != HrSlotStatuses.Frozen);
        return new HrStaffingRoleStat(
            norm,
            live,
            statuses.Count(HrSlotStatuses.IsBusy),
            statuses.Count(HrSlotStatuses.IsVacancy),
            statuses.Count(s => s == HrSlotStatuses.Replacing),
            Math.Max(0, norm - live),
            list.Count(s => cut.Contains(s.Id)),
            Math.Max(0, live - norm));
    }

    public static HrStaffingTotals TotalsOf(IReadOnlyCollection<HrStaffingRow> rows, bool linko)
    {
        static HrStaffingRoleStat Sum(IEnumerable<HrStaffingRoleStat> s)
        {
            var l = s.ToList();
            return new HrStaffingRoleStat(l.Sum(x => x.Norm), l.Sum(x => x.Slots), l.Sum(x => x.Busy), l.Sum(x => x.Vacancies), l.Sum(x => x.Replacing),
                l.Sum(x => x.Gap), l.Sum(x => x.Cut), l.Sum(x => x.Over));
        }

        return new HrStaffingTotals(
            rows.Count,
            Sum(rows.Select(r => r.Svr)),
            Sum(rows.Select(r => r.TpCandy)),
            Sum(rows.Select(r => r.TpTwizos)),
            rows.Sum(r => r.Norm),
            rows.Sum(r => r.Slots),
            rows.Sum(r => r.Busy),
            rows.Sum(r => r.Vacancies),
            rows.Sum(r => r.Replacing),
            rows.Sum(r => r.Gap),
            rows.Sum(r => r.TpBusy),
            linko ? rows.Sum(r => r.LinkoTp ?? 0) : null);
    }

    private static string Role(string? role) => role is { } r && HrSlotRoles.All.Contains(r)
        ? r
        : throw new FieldValidationException("Должность — СВР, ТП кондитерка или ТП Twizos.");

    private async Task<HrOrgNode> RegionAsync(Guid id, CancellationToken ct)
    {
        var node = await db.HrOrgNodes.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new FieldNotFoundException("Участок оргструктуры не найден.");
        return node.Kind == HrOrgKinds.Region ? node : throw new FieldValidationException("Норматив и ставки — только у участка (региона) оргструктуры.");
    }

    private async Task<List<HrStaffingNormLog>> HistoryAsync(IReadOnlyList<HrOrgNode> regions, CancellationToken ct)
    {
        var ids = regions.Select(r => r.Id).ToList();
        var log = await db.HrOrgNormChanges.AsNoTracking().Where(c => ids.Contains(c.RegionId))
            .OrderByDescending(c => c.At).ThenByDescending(c => c.Id).Take(12).ToListAsync(ct);
        var users = log.Where(l => l.ById != null).Select(l => l.ById!.Value).Distinct().ToList();
        var names = users.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => users.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var titles = regions.ToDictionary(r => r.Id, r => r.Title);
        return log.Select(l => new HrStaffingNormLog(l.At, l.ById is { } u ? names.GetValueOrDefault(u) ?? l.ByName : l.ByName, l.RegionId,
            titles.GetValueOrDefault(l.RegionId, ""), l.Role, l.From, l.To)).ToList();
    }

    // ---- коды ставок ----

    private static string LetterOf(string role) => role switch
    {
        HrSlotRoles.Svr => "SV",
        HrSlotRoles.TpTwizos => "T",
        _ => "K",
    };

    [GeneratedRegex(@"^(U\d+)-", RegexOptions.CultureInvariant)]
    private static partial Regex RegionPrefix();

    /// <summary>Префикс кодов участка («U01») — по его ставкам; у участка без ставок — следующий свободный номер.</summary>
    public static string PrefixOf(IEnumerable<string> regionCodes, IEnumerable<string> allCodes)
    {
        var own = regionCodes.Select(c => RegionPrefix().Match(c)).Where(m => m.Success).GroupBy(m => m.Groups[1].Value)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        if (own is not null)
        {
            return own;
        }

        var max = allCodes.Select(c => RegionPrefix().Match(c)).Where(m => m.Success)
            .Select(m => int.TryParse(m.Groups[1].Value[1..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"U{max + 1:00}";
    }

    private static int NumberOf(string code, string prefix, string letter) =>
        code.StartsWith($"{prefix}-{letter}", StringComparison.OrdinalIgnoreCase) && int.TryParse(code[(prefix.Length + 1 + letter.Length)..], out var n) ? n : 0;

    private static long? Median(IEnumerable<long?> values)
    {
        var v = values.Where(x => x > 0).Select(x => x!.Value).Order().ToList();
        return v.Count == 0 ? null : v[v.Count / 2];
    }

    // ---- Linko: агенты по факту ----

    public const string AgentTp = "tp";
    public const string AgentSvr = "svr";

    private sealed record RegionFact(IReadOnlyList<string> Branches, IReadOnlyList<HrStaffingAgent> Agents);

    private sealed record LinkoFact(Dictionary<Guid, RegionFact> Regions, HashSet<long> Ordered, HashSet<long> StaffCodes);

    [GeneratedRegex(@"^\s*\d+\s*[.)]?\s*", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingCode();

    /// <summary>
    /// Агенты Linko по участкам: не отменённые заказы за окно; агент — участок по филиалу Linko, где у него больше заказов (филиал → участок
    /// по названию, как «Агенты на замену», иначе по дилеру участка). ТП — должность «агент…» или код в имени, СВР — «супервайзер»; операторы и
    /// админы не считаются. Ошибка Linko — null: экран работает без блока «по факту».
    /// </summary>
    private async Task<LinkoFact?> LinkoAsync(IReadOnlyList<HrOrgNode> regions, DateOnly from, DateOnly to, CancellationToken ct)
    {
        try
        {
            var month = new DateOnly(to.Year, to.Month, 1);
            var orders = await db.LinkoOrders.AsNoTracking()
                .Where(o => o.CreatedDate >= from && o.CreatedDate <= to && o.Status != "cancelled" && o.AgentId != null && o.BranchId != null)
                .GroupBy(o => new { Agent = o.AgentId!.Value, Branch = o.BranchId!.Value })
                .Select(g => new
                {
                    g.Key.Agent,
                    g.Key.Branch,
                    Orders = g.Count(),
                    Kg = g.Sum(o => o.TotalWeight),
                    KgMonth = g.Sum(o => o.CreatedDate >= month ? o.TotalWeight : 0m),
                    Last = g.Max(o => o.CreatedDate),
                })
                .ToListAsync(ct);
            var staffCodes = (await db.HrOrgSlots.AsNoTracking().Where(s => s.LinkoUserId != null).Select(s => s.LinkoUserId!.Value).ToListAsync(ct)).ToHashSet();
            var branches = await db.SalesRegions.AsNoTracking().Select(r => new { r.LinkoBranchId, r.Name, r.DealerName, r.DealerAliases }).ToListAsync(ct);
            var regionOfBranch = new Dictionary<long, Guid>();
            foreach (var b in branches)
            {
                if (MatchBranch(b.Name, [b.DealerName, .. b.DealerAliases ?? []], regions) is { } hit)
                {
                    regionOfBranch[b.LinkoBranchId] = hit;
                }
            }

            var agentIds = orders.Select(o => o.Agent).Distinct().ToList();
            var users = await db.LinkoUsers.AsNoTracking().Where(u => agentIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
            var ordered = new HashSet<long>();
            var perRegion = new Dictionary<Guid, List<HrStaffingAgent>>();
            foreach (var group in orders.GroupBy(o => o.Agent))
            {
                var user = users.GetValueOrDefault(group.Key);
                var type = AgentType(user);
                if (type is null)
                {
                    continue;
                }

                ordered.Add(group.Key);
                var main = group.OrderByDescending(o => o.Orders).ThenBy(o => o.Branch).First();
                if (!regionOfBranch.TryGetValue(main.Branch, out var region))
                {
                    continue;
                }

                var job = user?.PositionName ?? user?.JobName;
                var agent = new HrStaffingAgent(
                    group.Key,
                    AgentName(user, group.Key),
                    type,
                    group.Sum(o => o.Orders),
                    Math.Round(group.Sum(o => o.Kg)),
                    Math.Round(group.Sum(o => o.KgMonth)),
                    group.Max(o => o.Last),
                    user?.IsActive ?? false,
                    staffCodes.Contains(group.Key),
                    type == AgentTp && job is not null && !IsAgentJob(job) ? job : null);
                (perRegion.TryGetValue(region, out var l) ? l : perRegion[region] = []).Add(agent);
            }

            var names = branches.Where(b => regionOfBranch.ContainsKey(b.LinkoBranchId)).GroupBy(b => regionOfBranch[b.LinkoBranchId])
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(b => b.Name).Order(StringComparer.CurrentCulture).ToList());
            var result = new Dictionary<Guid, RegionFact>();
            foreach (var region in regions)
            {
                var agents = perRegion.GetValueOrDefault(region.Id);
                var own = names.GetValueOrDefault(region.Id);
                if (agents is null && own is null)
                {
                    continue;
                }

                result[region.Id] = new RegionFact(own ?? [],
                    (agents ?? []).OrderBy(a => a.Type == AgentSvr).ThenByDescending(a => a.Orders).ThenBy(a => a.Name, StringComparer.CurrentCulture).ToList());
            }

            return new LinkoFact(result, ordered, staffCodes);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>ТП, СВР или null (оператор, админ, прочие) — по должности Linko и коду в имени.</summary>
    public static string? AgentType(OneBase.Domain.Sales.LinkoUser? user)
    {
        if (user is null)
        {
            return null;
        }

        var job = $"{user.PositionName} {user.JobName}";
        if (job.Contains("супервайзер", StringComparison.OrdinalIgnoreCase) || job.Contains("supervayzer", StringComparison.OrdinalIgnoreCase)
            || job.Contains("supervisor", StringComparison.OrdinalIgnoreCase))
        {
            return AgentSvr;
        }

        return IsAgentJob(job) || LeadingCode().IsMatch(user.FirstName ?? "") ? AgentTp : null;
    }

    private static bool IsAgentJob(string job) => job.Contains("агент", StringComparison.OrdinalIgnoreCase) || job.Contains("agent", StringComparison.OrdinalIgnoreCase);

    /// <summary>Имя агента без кода в начале («234 Fatxullo» → «Fatxullo Abduqayumov»); пусто — «Агент 234».</summary>
    public static string AgentName(OneBase.Domain.Sales.LinkoUser? user, long id)
    {
        var first = LeadingCode().Replace(user?.FirstName ?? "", "").Trim();
        var second = (user?.SecondName ?? "").Trim().Trim(',', '.', ' ');
        var name = string.Join(' ', new[] { first, second }.Where(x => x.Length > 0));
        return name.Length > 0 ? name : $"Агент {id}";
    }

    /// <summary>
    /// Участок филиала Linko: по названию (как «Агенты на замену»: «Бухоро» = «Бухара», «Пскент» → «Пискент · Бука · Нурафшон»); не нашлось —
    /// по дилеру: дилер филиала из «Настроек продаж» совпадает с началом дилера участка («Алламберди ААА» → «Алламберди ААА (новый дилер)»), или
    /// название филиала — слово в дилере участка («Жиззах» → «Жахонгир Жиззах»).
    /// </summary>
    public static Guid? MatchBranch(string branch, IEnumerable<string?> dealers, IReadOnlyList<HrOrgNode> regions)
    {
        if (HrReplacementService.MatchRegion(branch, regions.Select(r => (r.Id, r.Title))) is { } hit)
        {
            return hit.Id;
        }

        static string Norm(string s) => s.ToLowerInvariant().Replace('ё', 'е').Trim();
        foreach (var dealer in dealers.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => Norm(d!)))
        {
            if (regions.FirstOrDefault(r => r.Dealer is { } own && (Norm(own).StartsWith(dealer, StringComparison.Ordinal) || dealer.StartsWith(Norm(own), StringComparison.Ordinal)))
                is { } byDealer)
            {
                return byDealer.Id;
            }
        }

        var word = Norm(branch);
        return word.Length < 4 ? null
            : regions.FirstOrDefault(r => r.Dealer is { } own && Norm(own).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(word))?.Id;
    }
}
