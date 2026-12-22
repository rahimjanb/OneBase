using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Application.Security;
using OneBase.Domain.Audit;
using OneBase.Domain.Hr;

namespace OneBase.Application.Hr;

/// <summary>Доступ к оргструктуре: видят HR (право «HR», в том числе директор и администратор) и руководители отделов; правит только HR.</summary>
public sealed record HrOrgAccess(Guid UserId, bool CanEdit);

/// <summary>Ставки: сколько положено по штатному расписанию, сколько занято, сколько открытых вакансий (из HR как есть).</summary>
public sealed record HrOrgStaffing(int Positions, int Filled, int Vacancies);

/// <summary>СВР регионов: сколько положено по плану и сколько работает (факт вводят РМ региона и HR).</summary>
public sealed record HrOrgSvr(int Plan, int Filled);

/// <summary>
/// Узел дерева. Own — свои ставки узла, Total — свои + все подчинённые. Regions / RegionsWithoutSvr / Pms — регионы, регионы без СВР
/// и PM среди подчинённых (с самим узлом). Tone — цвет роли (по виду узла, если не задан). Svr / SvrTotal — план и факт СВР (свои — только
/// у региона; итог — с подчинёнными); FactUpdatedAt — когда последний раз меняли фактическую численность региона.
/// </summary>
public sealed record HrOrgNodeView(
    Guid Id,
    Guid? ParentId,
    string Kind,
    string Title,
    string? Tag,
    string? PersonName,
    string? Meta,
    string Tone,
    HrOrgStaffing Own,
    HrOrgStaffing Total,
    int Regions,
    int RegionsWithoutSvr,
    int Pms,
    int SortOrder,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? EmployeeId,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<HrOrgNodeView> Children,
    HrOrgSvr Svr,
    HrOrgSvr SvrTotal,
    DateTimeOffset? FactUpdatedAt);

/// <summary>Оргструктура целиком: Root — управляющая команда (узлы без руководителя), Totals — итог по всем узлам, SvrTotals — СВР всех регионов.</summary>
public sealed record HrOrgTree(
    IReadOnlyList<HrOrgNodeView> Root,
    HrOrgStaffing Totals,
    int Regions,
    int RegionsWithoutSvr,
    DateTimeOffset? UpdatedAt,
    bool CanEdit,
    HrOrgSvr SvrTotals);

/// <summary>Изменение поля в истории узла: field — ключ (positions, filled, person…), значения — как текст.</summary>
public sealed record HrOrgChange(string Field, string? From, string? To);

/// <summary>Запись истории узла: action — created | updated | deleted | fact (РМ или HR ввёл фактическую численность), actor — ФИО пользователя.</summary>
public sealed record HrOrgHistoryEntry(DateTimeOffset At, string Action, string? Actor, IReadOnlyList<HrOrgChange> Changes);

/// <summary>
/// Поля узла при создании и правке. ParentId = null — управляющая команда (только директор). SvrPlan / SvrFilled — план и факт СВР региона:
/// null — не менять (новый регион — план 1, факт 1, если СВР указан); у остальных видов узлов — 0.
/// </summary>
public sealed record HrOrgNodeInput(
    Guid? ParentId,
    string Kind,
    string Title,
    string? Tag,
    string? PersonName,
    string? Meta,
    string? Tone,
    int Positions,
    int Filled,
    int Vacancies,
    int? SortOrder,
    Guid? DepartmentId,
    Guid? EmployeeId,
    int? SvrPlan = null,
    int? SvrFilled = null);

/// <summary>
/// Оргструктура HR — штатное расписание OneBase: кто кому подчиняется, сколько ставок, занято и открытых вакансий на каждом уровне.
/// Итоги уровня — свои ставки узла + сумма подчинённых (считаются здесь, не хранятся), поэтому всегда сходятся. Каждое изменение — в журнале
/// аудита (hr.org.*) с прежними и новыми значениями.
/// </summary>
public sealed class HrOrgService(IAppDbContext db, IAuditLogger audit, TimeProvider time)
{
    /// <summary>Предел чисел ставок на одном узле — защита от опечаток («2288» вместо «228»).</summary>
    public const int MaxCount = 10_000;

    public async Task<HrOrgAccess> ContextAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct)
    {
        if (permissions.Contains(Permissions.HrRead))
        {
            return new HrOrgAccess(userId, true);
        }

        if (await db.WorkDepartmentHeads.AsNoTracking().AnyAsync(h => h.UserId == userId, ct))
        {
            return new HrOrgAccess(userId, false);
        }

        throw new FieldForbiddenException("Оргструктуру видят HR и руководители отделов.");
    }

    /// <summary>Видна ли вкладка «Оргструктура» (для меню; данные всё равно проверяет ContextAsync).</summary>
    public async Task<bool> CanSeeAsync(Guid userId, IReadOnlySet<string> permissions, CancellationToken ct) =>
        permissions.Contains(Permissions.HrRead) || await db.WorkDepartmentHeads.AsNoTracking().AnyAsync(h => h.UserId == userId, ct);

    public async Task<HrOrgTree> TreeAsync(HrOrgAccess access, CancellationToken ct)
    {
        var nodes = await db.HrOrgNodes.AsNoTracking().ToListAsync(ct);
        var departments = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var children = nodes.Where(n => n.ParentId != null).ToLookup(n => n.ParentId!.Value);

        HrOrgNodeView Build(HrOrgNode n, int depth)
        {
            if (depth > 64)
            {
                throw new InvalidOperationException("Оргструктура: цикл в подчинении.");
            }

            var kids = Order(children[n.Id]).Select(c => Build(c, depth + 1)).ToList();
            var own = new HrOrgStaffing(n.Positions, n.Filled, n.Vacancies);
            var total = new HrOrgStaffing(
                own.Positions + kids.Sum(k => k.Total.Positions),
                own.Filled + kids.Sum(k => k.Total.Filled),
                own.Vacancies + kids.Sum(k => k.Total.Vacancies));
            var region = n.Kind == HrOrgKinds.Region;
            var svr = region ? new HrOrgSvr(n.SvrPlan, n.SvrFilled) : new HrOrgSvr(0, 0);
            var svrTotal = new HrOrgSvr(svr.Plan + kids.Sum(k => k.SvrTotal.Plan), svr.Filled + kids.Sum(k => k.SvrTotal.Filled));
            return new HrOrgNodeView(
                n.Id, n.ParentId, n.Kind, n.Title, n.Tag, n.PersonName, n.Meta, n.Tone ?? DefaultTone(n.Kind), own, total,
                (region ? 1 : 0) + kids.Sum(k => k.Regions),
                (region && n.PersonName is null ? 1 : 0) + kids.Sum(k => k.RegionsWithoutSvr),
                (n.Kind == HrOrgKinds.Pm ? 1 : 0) + kids.Sum(k => k.Pms),
                n.SortOrder,
                n.DepartmentId,
                n.DepartmentId is { } d && departments.TryGetValue(d, out var name) ? name : null,
                n.EmployeeId,
                n.UpdatedAt ?? n.CreatedAt,
                kids,
                svr,
                svrTotal,
                n.FactUpdatedAt);
        }

        var root = Order(nodes.Where(n => n.ParentId == null)).Select(n => Build(n, 0)).ToList();
        return new HrOrgTree(
            root,
            new HrOrgStaffing(root.Sum(r => r.Total.Positions), root.Sum(r => r.Total.Filled), root.Sum(r => r.Total.Vacancies)),
            root.Sum(r => r.Regions),
            root.Sum(r => r.RegionsWithoutSvr),
            nodes.Count == 0 ? null : nodes.Max(n => n.UpdatedAt ?? n.CreatedAt),
            access.CanEdit,
            new HrOrgSvr(root.Sum(r => r.SvrTotal.Plan), root.Sum(r => r.SvrTotal.Filled)));
    }

    public async Task<HrOrgNodeView> CreateAsync(HrOrgAccess access, HrOrgNodeInput input, CancellationToken ct)
    {
        Edit(access);
        var node = new HrOrgNode { Kind = HrOrgKinds.Role, Title = "" };
        await ApplyAsync(node, input, true, ct);
        node.SortOrder = input.SortOrder ?? (await db.HrOrgNodes.Where(n => n.ParentId == node.ParentId).MaxAsync(n => (int?)n.SortOrder, ct) ?? 0) + 10;
        node.CreatedAt = time.GetUtcNow();
        node.UpdatedById = access.UserId;
        db.HrOrgNodes.Add(node);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, access.UserId.ToString(), "hr.org.created", nameof(HrOrgNode), node.Id.ToString(), Snapshot(node), ct);
        return await ViewAsync(access, node.Id, ct);
    }

    public async Task<HrOrgNodeView> UpdateAsync(HrOrgAccess access, Guid id, HrOrgNodeInput input, CancellationToken ct)
    {
        Edit(access);
        var node = await db.HrOrgNodes.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new FieldNotFoundException("Узел оргструктуры не найден.");
        var before = Snapshot(node);
        await ApplyAsync(node, input, false, ct);
        if (input.SortOrder is { } order)
        {
            node.SortOrder = order;
        }

        var after = Snapshot(node);
        if (Same(before, after))
        {
            return await ViewAsync(access, id, ct);
        }

        node.UpdatedAt = time.GetUtcNow();
        node.UpdatedById = access.UserId;
        // Факт численности (ТП — занято, СВР) поменял HR — это тоже ввод факта: «Численность по регионам» показывает, кто и когда.
        if (!Equals(before["filled"], after["filled"]) || !Equals(before["svrFilled"], after["svrFilled"]))
        {
            node.FactUpdatedAt = node.UpdatedAt;
            node.FactUpdatedById = access.UserId;
        }

        // План СВР и норматив ТП — нормативы «Штата и норматива»: их изменение — и в его истории (кроме узла, который перестал быть регионом).
        if (node.Kind == HrOrgKinds.Region)
        {
            foreach (var (key, role) in new[] { ("svrPlan", HrSlotRoles.Svr), ("tpNorm", HrSlotRoles.TpCandy), ("twizosNorm", HrSlotRoles.TpTwizos) })
            {
                if (!Equals(before[key], after[key]))
                {
                    db.HrOrgNormChanges.Add(new HrOrgNormChange
                    {
                        RegionId = node.Id, Role = role, From = (int)before[key]!, To = (int)after[key]!, ById = access.UserId, At = node.UpdatedAt.Value,
                    });
                }
            }
        }

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, access.UserId.ToString(), "hr.org.updated", nameof(HrOrgNode), id.ToString(), new { before, after }, ct);
        return await ViewAsync(access, id, ct);
    }

    /// <summary>История узла из журнала аудита (последние 30 записей): кто, когда и что поменял.</summary>
    public async Task<IReadOnlyList<HrOrgHistoryEntry>> HistoryAsync(HrOrgAccess access, Guid id, CancellationToken ct)
    {
        _ = access;
        var key = id.ToString();
        var logs = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(HrOrgNode) && a.EntityId == key)
            .OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).Take(30).ToListAsync(ct);
        var actors = logs.Select(l => Guid.TryParse(l.ActorId, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => actors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return logs.Select(l => new HrOrgHistoryEntry(
            l.Timestamp,
            l.Action.Replace("hr.org.", ""),
            Guid.TryParse(l.ActorId, out var g) && names.TryGetValue(g, out var name) ? name : null,
            Changes(l.Action, l.Data))).ToList();
    }

    private static readonly string[] HiddenFields = ["sortOrder", "departmentId", "employeeId", "parentId", "kind", "tone"];

    private static IReadOnlyList<HrOrgChange> Changes(string action, string? data)
    {
        if (string.IsNullOrEmpty(data))
        {
            return [];
        }

        static string? Text(System.Text.Json.JsonElement? e) => e is not { } v || v.ValueKind == System.Text.Json.JsonValueKind.Null ? null
            : v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : v.GetRawText();

        using var doc = System.Text.Json.JsonDocument.Parse(data);
        var root = doc.RootElement;
        // «Штат и норматив»: норматив — как поле плана узла (svrPlan / tpNorm / twizosNorm); «+ ставка» — должность и коды открытых ставок.
        if (action == HrStaffingService.NormAction && root.TryGetProperty("role", out var normRole))
        {
            var field = normRole.GetString() switch { HrSlotRoles.Svr => "svrPlan", HrSlotRoles.TpTwizos => "twizosNorm", _ => "tpNorm" };
            return [new HrOrgChange(field, Text(root.TryGetProperty("from", out var f) ? f : null), Text(root.TryGetProperty("to", out var t) ? t : null))];
        }

        if (action == HrStaffingService.OpenedAction && root.TryGetProperty("role", out var openedRole))
        {
            var codes = root.TryGetProperty("codes", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.Array
                ? string.Join(", ", c.EnumerateArray().Select(x => x.GetString())) : null;
            return [new HrOrgChange("slotsOpened", HrStaffingService.RoleLabel(openedRole.GetString() ?? ""), codes)];
        }

        if (action is "hr.org.updated" or HrOrgHeadcountService.FactAction && root.TryGetProperty("before", out var before) && root.TryGetProperty("after", out var after))
        {
            return after.EnumerateObject()
                .Select(p => new HrOrgChange(p.Name, Text(before.TryGetProperty(p.Name, out var b) ? b : null), Text(p.Value)))
                .Where(c => c.From != c.To && (!HiddenFields.Contains(c.Field) || c.Field == "parentId"))
                .ToList();
        }

        return root.ValueKind != System.Text.Json.JsonValueKind.Object ? []
            : root.EnumerateObject().Where(p => !HiddenFields.Contains(p.Name)).Select(p => new HrOrgChange(p.Name, null, Text(p.Value))).Where(c => c.To is not null).ToList();
    }

    /// <summary>Удалить можно только узел без подчинённых: дерево не теряет ветки случайно.</summary>
    public async Task DeleteAsync(HrOrgAccess access, Guid id, CancellationToken ct)
    {
        Edit(access);
        var node = await db.HrOrgNodes.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new FieldNotFoundException("Узел оргструктуры не найден.");
        if (await db.HrOrgNodes.AnyAsync(n => n.ParentId == id, ct))
        {
            throw new FieldValidationException("Сначала удалите или переподчините подчинённых.");
        }

        if (await db.HrOrgSlots.AnyAsync(s => s.RegionId == id, ct))
        {
            throw new FieldValidationException("У региона есть ставки штатки («Штат и норматив») — регион со ставками удалить нельзя.");
        }

        db.HrOrgNodes.Remove(node);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(ActorType.User, access.UserId.ToString(), "hr.org.deleted", nameof(HrOrgNode), id.ToString(), Snapshot(node), ct);
    }

    private async Task<HrOrgNodeView> ViewAsync(HrOrgAccess access, Guid id, CancellationToken ct)
    {
        var tree = await TreeAsync(access, ct);
        return Find(tree.Root, id) ?? throw new FieldNotFoundException("Узел оргструктуры не найден.");
    }

    public static HrOrgNodeView? Find(IEnumerable<HrOrgNodeView> nodes, Guid id)
    {
        foreach (var n in nodes)
        {
            if (n.Id == id)
            {
                return n;
            }

            if (Find(n.Children, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static void Edit(HrOrgAccess access)
    {
        if (!access.CanEdit)
        {
            throw new FieldForbiddenException("Оргструктуру правит HR.");
        }
    }

    private async Task ApplyAsync(HrOrgNode node, HrOrgNodeInput input, bool isNew, CancellationToken ct)
    {
        var kind = (input.Kind ?? "").Trim().ToLowerInvariant();
        if (!HrOrgKinds.All.Contains(kind))
        {
            throw new FieldValidationException("Неизвестный вид узла.");
        }

        var title = Clean(input.Title, 200) ?? throw new FieldValidationException("Укажите роль или название.");
        var tone = Clean(input.Tone, 16)?.ToLowerInvariant();
        if (tone is not null && !HrOrgTones.All.Contains(tone))
        {
            throw new FieldValidationException("Неизвестный цвет роли.");
        }

        foreach (var (value, label) in new[] { (input.Positions, "Ставок"), (input.Filled, "Занято"), (input.Vacancies, "Вакансий") })
        {
            if (value is < 0 or > MaxCount)
            {
                throw new FieldValidationException($"{label} — от 0 до {MaxCount}.");
            }
        }

        // Занято больше ставок — опечатка HR. Но факт ТП региона вводит и РМ, и людей бывает больше плана: если HR не меняет ни ставки, ни занято
        // (правит название, СВР, вакансии), уже введённый факт не мешает сохранить узел.
        if (input.Filled > input.Positions && (isNew || input.Filled != node.Filled || input.Positions != node.Positions))
        {
            throw new FieldValidationException("Занято не может быть больше ставок.");
        }

        foreach (var (value, label) in new[] { (input.SvrPlan, "План СВР"), (input.SvrFilled, "Факт СВР") })
        {
            if (value is < 0 or > HrOrgHeadcountService.MaxCount)
            {
                throw new FieldValidationException($"{label} — от 0 до {HrOrgHeadcountService.MaxCount}.");
            }

            if (value > 0 && kind != HrOrgKinds.Region)
            {
                throw new FieldValidationException("План и факт СВР — только у региона.");
            }
        }

        if (input.ParentId is null && kind != HrOrgKinds.Director)
        {
            throw new FieldValidationException("Без руководителя — только директор управляющей команды.");
        }

        if (input.ParentId is { } parentId)
        {
            if (!await db.HrOrgNodes.AnyAsync(n => n.Id == parentId, ct))
            {
                throw new FieldValidationException("Руководитель не найден.");
            }

            if (await IsSelfOrDescendantAsync(node.Id, parentId, ct))
            {
                throw new FieldValidationException("Нельзя подчинить узел самому себе или своему подчинённому.");
            }
        }

        if (input.DepartmentId is { } departmentId && !await db.Departments.AnyAsync(d => d.Id == departmentId, ct))
        {
            throw new FieldValidationException("Отдел не найден.");
        }

        var person = Clean(input.PersonName, 300);
        if (input.EmployeeId is { } employeeId)
        {
            var employee = await db.HrEmployees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.FullName).FirstOrDefaultAsync(ct)
                ?? throw new FieldValidationException("Сотрудник не найден.");
            person ??= employee;
        }

        var becameRegion = kind == HrOrgKinds.Region && (isNew || node.Kind != HrOrgKinds.Region);
        if (!isNew && node.Kind == HrOrgKinds.Region && kind != HrOrgKinds.Region && await db.HrOrgSlots.AnyAsync(s => s.RegionId == node.Id, ct))
        {
            throw new FieldValidationException("У региона есть ставки штатки («Штат и норматив») — сделать его другим узлом нельзя.");
        }

        node.ParentId = input.ParentId;
        node.Kind = kind;
        node.Title = title;
        node.Tag = Clean(input.Tag, 16);
        node.PersonName = person;
        node.Meta = Clean(input.Meta, 300);
        node.Tone = tone == DefaultTone(kind) ? null : tone;
        node.Positions = input.Positions;
        node.Filled = input.Filled;
        node.Vacancies = input.Vacancies;
        node.DepartmentId = input.DepartmentId;
        node.EmployeeId = input.EmployeeId;

        // СВР — только у региона. Новый регион (или узел стал регионом) без значений — один СВР по плану, работает, если он указан.
        // Норматив ТП («Штат и норматив», он же «План ТП» «Численности») — тоже только у региона; новый регион — по его ставкам.
        if (kind != HrOrgKinds.Region)
        {
            node.SvrPlan = 0;
            node.SvrFilled = 0;
            node.TpNorm = 0;
            node.TwizosNorm = 0;
        }
        else
        {
            node.SvrPlan = input.SvrPlan ?? (becameRegion ? 1 : node.SvrPlan);
            node.SvrFilled = input.SvrFilled ?? (becameRegion ? (person is null ? 0 : 1) : node.SvrFilled);
            if (becameRegion && node.TpNorm + node.TwizosNorm == 0)
            {
                node.TpNorm = input.Positions;
            }
        }
    }

    /// <summary>Новый руководитель — сам узел или его подчинённый (на любой глубине)?</summary>
    private async Task<bool> IsSelfOrDescendantAsync(Guid nodeId, Guid candidate, CancellationToken ct)
    {
        var parents = await db.HrOrgNodes.AsNoTracking().ToDictionaryAsync(n => n.Id, n => n.ParentId, ct);
        Guid? current = candidate;
        for (var guard = 0; current is { } c && guard <= parents.Count; guard++)
        {
            if (c == nodeId)
            {
                return true;
            }

            current = parents.GetValueOrDefault(c);
        }

        return false;
    }

    private static string? Clean(string? value, int max)
    {
        var text = string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length > max ? throw new FieldValidationException($"Не длиннее {max} символов: «{text[..Math.Min(40, text.Length)]}…».") : text;
    }

    private static IEnumerable<HrOrgNode> Order(IEnumerable<HrOrgNode> nodes) => nodes.OrderBy(n => n.SortOrder).ThenBy(n => n.Title, StringComparer.CurrentCulture);

    public static string DefaultTone(string kind) => kind switch
    {
        HrOrgKinds.Group => HrOrgTones.Warning,
        _ => HrOrgTones.Accent,
    };

    private static Dictionary<string, object?> Snapshot(HrOrgNode n) => new()
    {
        ["parentId"] = n.ParentId,
        ["kind"] = n.Kind,
        ["title"] = n.Title,
        ["tag"] = n.Tag,
        ["person"] = n.PersonName,
        ["meta"] = n.Meta,
        ["tone"] = n.Tone,
        ["positions"] = n.Positions,
        ["filled"] = n.Filled,
        ["vacancies"] = n.Vacancies,
        ["svrPlan"] = n.SvrPlan,
        ["svrFilled"] = n.SvrFilled,
        ["tpNorm"] = n.TpNorm,
        ["twizosNorm"] = n.TwizosNorm,
        ["sortOrder"] = n.SortOrder,
        ["departmentId"] = n.DepartmentId,
        ["employeeId"] = n.EmployeeId,
    };

    private static bool Same(Dictionary<string, object?> a, Dictionary<string, object?> b) => a.All(kv => Equals(kv.Value, b[kv.Key]));
}
