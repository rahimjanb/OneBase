using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Sales;
using OneBase.Application.Sales.Access;
using OneBase.Application.Sales.Metrics;
using OneBase.Application.Security;
using OneBase.Domain.Audit;
using OneBase.Domain.Hr;
using OneBase.Domain.Sales;

namespace OneBase.Application.Hr;

/// <summary>
/// Кто смотрит «Численность по регионам». Hr — право «HR»: все регионы, правит план и факт. Иначе — региональный менеджер: Regions — его регионы
/// оргструктуры (правит только факт). Visibility — охват «Продаж» для подсказки Linko (null — подсказки нет: нет доступа к «Продажам»).
/// </summary>
public sealed record HrHeadcountAccess(Guid UserId, bool Hr, IReadOnlySet<Guid> Regions, SalesVisibility? Visibility)
{
    public bool Sees(Guid nodeId) => Hr || Regions.Contains(nodeId);
}

/// <summary>
/// Строка региона: план ТП (норматив ТП кондитерки + ТП Twizos из «Штата и норматива») и факт ТП (Filled), нехватка = max(0, план − факт),
/// открытые вакансии ТП; план СВР (норматив СВР) и факт СВР
/// и нехватка СВР. SvrName — кто СВР по оргструктуре. LinkoAgents — сколько ТП работает в филиалах Linko этого региона в текущем месяце
/// (подсказка; null — филиал не сопоставлен или данных Linko нет), LinkoBranches — эти филиалы. CanEditFact — может ввести факт (HR и РМ региона),
/// CanEditPlan — план (только HR).
/// </summary>
public sealed record HrHeadcountRow(
    Guid NodeId,
    string Title,
    Guid? PmId,
    string? PmTitle,
    string? PmPerson,
    string? SvrName,
    int TpPlan,
    int TpFact,
    int TpShortage,
    int TpVacancies,
    int SvrPlan,
    int SvrFact,
    int SvrShortage,
    int? LinkoAgents,
    IReadOnlyList<string> LinkoBranches,
    DateTimeOffset? FactUpdatedAt,
    string? FactUpdatedBy,
    bool CanEditFact,
    bool CanEditPlan);

/// <summary>
/// Итог по показанным регионам. Нехватка — сумма нехваток регионов (лишние люди одного региона не закрывают нехватку другого).
/// RegionsWithShortage — регионов, где не хватает ТП или СВР.
/// </summary>
public sealed record HrHeadcountTotals(
    int Regions,
    int TpPlan,
    int TpFact,
    int TpShortage,
    int TpVacancies,
    int SvrPlan,
    int SvrFact,
    int SvrShortage,
    int RegionsWithShortage,
    int RegionsWithTpShortage,
    int RegionsWithSvrShortage);

/// <summary>Численность по регионам: Scope — all (HR, все регионы) или rm (свои регионы РМ); UpdatedAt — последний ввод факта среди строк.</summary>
public sealed record HrHeadcount(
    string Scope,
    bool CanEditPlan,
    bool LinkoAvailable,
    IReadOnlyList<HrHeadcountRow> Rows,
    HrHeadcountTotals Totals,
    DateTimeOffset? UpdatedAt);

/// <summary>
/// Ввод численности региона: факт ТП и факт СВР (null — не менять). План ТП и план СВР — только HR (РМ — отказ 403). Все числа — от 0 до 999.
/// </summary>
public sealed record HrHeadcountInput(int? TpFact, int? SvrFact, int? TpPlan = null, int? SvrPlan = null);

/// <summary>
/// HR → «Оргструктура» → «Численность по регионам»: план и факт ТП и СВР по каждому региону, нехватка и общий итог. HR видит все регионы и правит
/// план и факт; региональный менеджер — только свои регионы и только факт. РМ региона — PM оргструктуры над регионом (его сотрудник HR связан с
/// пользователем OneBase) или РМ «Продаж» (sales.UserScopes, уровень РМ), чей регион или регион направления совпадает с регионом оргструктуры по
/// названию (как «Агенты на замену»). Каждый ввод — в журнале аудита узла (hr.org.fact; план HR — hr.org.updated) и в истории узла.
/// </summary>
public sealed class HrOrgHeadcountService(IAppDbContext db, SalesDataLoader loader, SalesAccess salesAccess, IAuditLogger audit, TimeProvider time)
{
    /// <summary>Предел численности региона — защита от опечаток («150» вместо «15»).</summary>
    public const int MaxCount = 999;

    /// <summary>Действие журнала аудита: РМ или HR ввёл фактическую численность региона.</summary>
    public const string FactAction = "hr.org.fact";

    public const string Forbidden = "Численность по регионам видят HR и региональные менеджеры своих регионов.";

    /// <summary>Доступ или null: не HR и не РМ ни одного региона оргструктуры.</summary>
    public async Task<HrHeadcountAccess?> TryContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct)
    {
        var hr = permissions.Contains(Permissions.HrRead);
        var regions = hr ? new HashSet<Guid>() : await RegionsOfAsync(userId, ct);
        if (!hr && regions.Count == 0)
        {
            return null;
        }

        var visibility = hr ? SalesVisibility.All
            : permissions.Contains(Permissions.SalesRead) ? (await salesAccess.ScopeAsync(userId, ct)).Visibility
            : null;
        return new HrHeadcountAccess(userId, hr, regions, visibility);
    }

    public async Task<HrHeadcountAccess> ContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct) =>
        await TryContextAsync(userId, permissions, ct) ?? throw new FieldForbiddenException(Forbidden);

    /// <summary>Видна ли страница (признак hrHeadcount в /api/auth/me): HR или РМ хотя бы одного региона оргструктуры.</summary>
    public async Task<bool> CanSeeAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct) =>
        permissions.Contains(Permissions.HrRead) || (await RegionsOfAsync(userId, ct)).Count > 0;

    /// <summary>
    /// Регионы оргструктуры, РМ которых — пользователь: (а) под PM, назначенным из сотрудников HR, связанных с этим пользователем; (б) РМ «Продаж»:
    /// его регионы и регионы его направлений, сопоставленные с регионами оргструктуры по названию.
    /// </summary>
    public async Task<HashSet<Guid>> RegionsOfAsync(Guid userId, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        var employees = await db.HrEmployees.AsNoTracking().Where(e => e.UserId == userId).Select(e => e.Id).ToListAsync(ct);
        var scope = await db.SalesUserScopes.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId && s.Level == SalesScopeLevel.Rm, ct);
        if (employees.Count == 0 && scope is null)
        {
            return result;
        }

        var nodes = await db.HrOrgNodes.AsNoTracking().Select(n => new { n.Id, n.ParentId, n.Kind, n.Title, n.EmployeeId }).ToListAsync(ct);
        var regions = nodes.Where(n => n.Kind == HrOrgKinds.Region).ToList();
        var pms = nodes.Where(n => n.Kind == HrOrgKinds.Pm && n.EmployeeId is { } e && employees.Contains(e)).Select(n => n.Id).ToHashSet();
        if (pms.Count > 0)
        {
            var parents = nodes.ToDictionary(n => n.Id, n => n.ParentId);
            foreach (var region in regions)
            {
                var current = region.ParentId;
                for (var guard = 0; current is { } c && guard <= nodes.Count; guard++)
                {
                    if (pms.Contains(c))
                    {
                        result.Add(region.Id);
                        break;
                    }

                    current = parents.GetValueOrDefault(c);
                }
            }
        }

        if (scope is not null)
        {
            var names = await db.SalesRegions.AsNoTracking()
                .Where(r => scope.RegionIds.Contains(r.Id) || (r.DirectionId != null && scope.DirectionIds.Contains(r.DirectionId.Value)))
                .Select(r => r.Name).ToListAsync(ct);
            var candidates = regions.Select(r => (r.Id, r.Title)).ToList();
            foreach (var name in names)
            {
                if (HrReplacementService.MatchRegion(name, candidates) is { } hit)
                {
                    result.Add(hit.Id);
                }
            }
        }

        return result;
    }

    public async Task<HrHeadcount> ListAsync(HrHeadcountAccess access, CancellationToken ct)
    {
        var nodes = await db.HrOrgNodes.AsNoTracking().ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        var children = nodes.Where(n => n.ParentId != null).ToLookup(n => n.ParentId!.Value);
        var ordered = new List<HrOrgNode>();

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
                    ordered.Add(n);
                }

                Walk(children[n.Id], depth + 1);
            }
        }

        Walk(nodes.Where(n => n.ParentId == null || !byId.ContainsKey(n.ParentId.Value)), 0);

        var actorIds = ordered.Where(n => n.FactUpdatedById != null).Select(n => n.FactUpdatedById!.Value).Distinct().ToList();
        var actors = actorIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => actorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var linko = await LinkoAsync(access, nodes.Where(n => n.Kind == HrOrgKinds.Region).ToList(), ct);

        var rows = ordered.Select(n =>
        {
            var pm = PmOf(byId, n);
            var hint = linko?.GetValueOrDefault(n.Id);
            return new HrHeadcountRow(
                n.Id,
                n.Title,
                pm?.Id,
                pm?.Title,
                pm?.PersonName,
                n.PersonName,
                TpPlanOf(n),
                n.Filled,
                Shortage(TpPlanOf(n), n.Filled),
                n.Vacancies,
                n.SvrPlan,
                n.SvrFilled,
                Shortage(n.SvrPlan, n.SvrFilled),
                hint?.Agents,
                hint?.Branches ?? [],
                n.FactUpdatedAt,
                n.FactUpdatedById is { } a ? actors.GetValueOrDefault(a) : null,
                access.Sees(n.Id),
                access.Hr);
        }).ToList();

        return new HrHeadcount(
            access.Hr ? "all" : "rm",
            access.Hr,
            linko is not null,
            rows,
            TotalsOf(rows),
            rows.Max(r => r.FactUpdatedAt));
    }

    /// <summary>
    /// Ввод численности региона: РМ — факт ТП и СВР своего региона; HR — и план. Чужой регион, план от РМ — отказ (403); не регион, число вне
    /// 0…999 — ошибка ввода. Без изменений — без записи в журнал.
    /// </summary>
    public async Task<HrHeadcount> SaveAsync(HrHeadcountAccess access, Guid nodeId, HrHeadcountInput input, CancellationToken ct)
    {
        var node = await db.HrOrgNodes.FirstOrDefaultAsync(n => n.Id == nodeId, ct) ?? throw new FieldNotFoundException("Регион оргструктуры не найден.");
        if (node.Kind != HrOrgKinds.Region)
        {
            throw new FieldValidationException("Численность вводится только для региона.");
        }

        if (!access.Sees(node.Id))
        {
            throw new FieldForbiddenException("Это не ваш регион: факт численности вводит РМ региона или HR.");
        }

        if (!access.Hr && (input.TpPlan is not null || input.SvrPlan is not null))
        {
            throw new FieldForbiddenException("План численности меняет HR — РМ вводит только факт.");
        }

        if (input.TpFact is null && input.SvrFact is null && input.TpPlan is null && input.SvrPlan is null)
        {
            throw new FieldValidationException("Укажите факт ТП или СВР.");
        }

        foreach (var (value, label) in new[] { (input.TpFact, "Факт ТП"), (input.SvrFact, "Факт СВР"), (input.TpPlan, "План ТП"), (input.SvrPlan, "План СВР") })
        {
            if (value is < 0 or > MaxCount)
            {
                throw new FieldValidationException($"{label} — целое число от 0 до {MaxCount}.");
            }
        }

        var before = Snapshot(node);
        node.Filled = input.TpFact ?? node.Filled;
        node.SvrFilled = input.SvrFact ?? node.SvrFilled;
        if (input.TpPlan is { } tpPlan && tpPlan != TpPlanOf(node))
        {
            // План ТП = норматив ТП кондитерки + ТП Twizos («Штат и норматив»): меняется кондитерка, Twizos — только если план меньше его норматива.
            node.TwizosNorm = Math.Min(node.TwizosNorm, tpPlan);
            node.TpNorm = tpPlan - node.TwizosNorm;
        }

        node.SvrPlan = input.SvrPlan ?? node.SvrPlan;
        var after = Snapshot(node);
        var changed = after.Where(kv => !Equals(before[kv.Key], kv.Value)).Select(kv => kv.Key).ToList();
        if (changed.Count == 0)
        {
            return await ListAsync(access, ct);
        }

        var now = time.GetUtcNow();
        node.UpdatedAt = now;
        node.UpdatedById = access.UserId;
        if (changed.Contains("filled") || changed.Contains("svrFilled"))
        {
            node.FactUpdatedAt = now;
            node.FactUpdatedById = access.UserId;
        }

        // План — это норматив «Штата и норматива»: изменение попадает и в его историю.
        foreach (var (key, role) in new[] { ("svrPlan", HrSlotRoles.Svr), ("tpNorm", HrSlotRoles.TpCandy), ("twizosNorm", HrSlotRoles.TpTwizos) })
        {
            if (changed.Contains(key))
            {
                db.HrOrgNormChanges.Add(new HrOrgNormChange
                {
                    RegionId = node.Id, Role = role, From = (int)before[key]!, To = (int)after[key]!, ById = access.UserId, At = now,
                });
            }
        }

        await db.SaveChangesAsync(ct);
        // Только факт — «hr.org.fact» (ввод РМ или HR); с планом (только HR) — обычная правка узла «hr.org.updated». Оба — в истории узла.
        var plan = changed.Contains("tpNorm") || changed.Contains("twizosNorm") || changed.Contains("svrPlan");
        await audit.LogAsync(ActorType.User, access.UserId.ToString(), plan ? "hr.org.updated" : FactAction, nameof(HrOrgNode), node.Id.ToString(),
            new { before, after, rm = !access.Hr }, ct);
        return await ListAsync(access, ct);
    }

    /// <summary>План ТП региона — норматив ТП кондитерки + ТП Twizos («Штат и норматив»).</summary>
    public static int TpPlanOf(HrOrgNode n) => n.TpNorm + n.TwizosNorm;

    /// <summary>Нехватка: сколько людей не хватает до плана; больше плана — 0 (лишние не закрывают нехватку других регионов).</summary>
    public static int Shortage(int plan, int fact) => Math.Max(0, plan - fact);

    public static HrHeadcountTotals TotalsOf(IReadOnlyCollection<HrHeadcountRow> rows) => new(
        rows.Count,
        rows.Sum(r => r.TpPlan),
        rows.Sum(r => r.TpFact),
        rows.Sum(r => r.TpShortage),
        rows.Sum(r => r.TpVacancies),
        rows.Sum(r => r.SvrPlan),
        rows.Sum(r => r.SvrFact),
        rows.Sum(r => r.SvrShortage),
        rows.Count(r => r.TpShortage > 0 || r.SvrShortage > 0),
        rows.Count(r => r.TpShortage > 0),
        rows.Count(r => r.SvrShortage > 0));

    /// <summary>PM региона — ближайший руководитель вида «PM»; нет — непосредственный руководитель.</summary>
    internal static HrOrgNode? PmOf(IReadOnlyDictionary<Guid, HrOrgNode> byId, HrOrgNode node)
    {
        var parent = node.ParentId is { } p ? byId.GetValueOrDefault(p) : null;
        var current = parent;
        for (var guard = 0; current is not null && guard <= byId.Count; guard++)
        {
            if (current.Kind == HrOrgKinds.Pm)
            {
                return current;
            }

            current = current.ParentId is { } next ? byId.GetValueOrDefault(next) : null;
        }

        return parent;
    }

    private sealed record LinkoHint(int Agents, IReadOnlyList<string> Branches);

    /// <summary>
    /// Подсказка из Linko: сколько ТП (без вакансий) работает в текущем месяце в филиалах региона (филиал → регион оргструктуры по названию, как
    /// «Агенты на замену»); в начале месяца, пока данных нет, — в прошлом. Нет доступа к «Продажам» или Linko недоступен — null, страница работает
    /// без подсказки.
    /// </summary>
    private async Task<Dictionary<Guid, LinkoHint>?> LinkoAsync(HrHeadcountAccess access, IReadOnlyList<HrOrgNode> regions, CancellationToken ct)
    {
        if (access.Visibility is not { } visibility)
        {
            return null;
        }

        try
        {
            var candidates = regions.Select(r => (r.Id, r.Title)).ToList();
            var branches = (await db.SalesRegions.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync(ct))
                .Select(b => (b.Id, b.Name, Node: HrReplacementService.MatchRegion(b.Name, candidates)?.Id))
                .Where(b => b.Node is not null && access.Sees(b.Node.Value))
                .ToList();
            if (branches.Count == 0)
            {
                return new Dictionary<Guid, LinkoHint>();
            }

            var today = SecondarySales.Today(time.GetUtcNow());
            var agents = (await loader.LoadAsync(today.Year, today.Month, ct)).AgentExecutions(visibility);
            if (agents.Count == 0)
            {
                var previous = today.AddMonths(-1);
                agents = (await loader.LoadAsync(previous.Year, previous.Month, ct)).AgentExecutions(visibility);
            }

            var nodeOf = branches.ToDictionary(b => b.Id, b => b.Node!.Value);
            var counts = agents.Where(a => !a.IsVacancy && a.RegionId is { } r && nodeOf.ContainsKey(r))
                .GroupBy(a => nodeOf[a.RegionId!.Value]).ToDictionary(g => g.Key, g => g.Select(a => a.AgentId).Distinct().Count());
            return branches.GroupBy(b => b.Node!.Value).ToDictionary(
                g => g.Key,
                g => new LinkoHint(counts.GetValueOrDefault(g.Key), g.Select(b => b.Name).Order(StringComparer.CurrentCulture).ToList()));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    private static Dictionary<string, object?> Snapshot(HrOrgNode n) => new()
    {
        ["tpNorm"] = n.TpNorm,
        ["twizosNorm"] = n.TwizosNorm,
        ["filled"] = n.Filled,
        ["svrPlan"] = n.SvrPlan,
        ["svrFilled"] = n.SvrFilled,
    };
}
