using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Domain.Audit;
using OneBase.Domain.Sales;

namespace OneBase.Application.Sales.Access;

/// <summary>
/// Охват пользователя в «Продажах» на этот запрос. Level = null — вся организация. Иначе — только своя часть оргструктуры: РМ — регионы
/// своих направлений, СВР — свои регионы или своя команда (Team — ТП, отмеченные в окне пользователя), ТП — он сам. SelfId — сотрудник
/// Linko самого СВР (его KPI). Строится на сервере из назначения (sales.UserScopes) и оргструктуры, никогда — из параметров запроса;
/// страницы и API проверяют по нему каждый id (чужой — 404, как будто его нет).
/// </summary>
public sealed record SalesScope(SalesScopeLevel? Level, IReadOnlySet<Guid> DirectionIds, IReadOnlySet<Guid> RegionIds, long? AgentId,
    IReadOnlySet<long>? Team = null, long? SelfId = null)
{
    public static readonly SalesScope Organization = new(null, new HashSet<Guid>(), new HashSet<Guid>(), null);

    /// <summary>Вся организация: страна, первичка, экспорт, P&L и т. п.</summary>
    public bool IsOrganization => Level is null;

    /// <summary>Видимость для расчётов списков (Metrics.SalesVisibility): вся организация, регионы, один ТП или команда СВР (с ним самим).</summary>
    public Metrics.SalesVisibility Visibility =>
        IsOrganization ? Metrics.SalesVisibility.All
        : IsAgent ? Metrics.SalesVisibility.OfAgent(AgentId ?? -1)
        : HasTeam ? Metrics.SalesVisibility.OfAgents(SelfId is { } self ? Team!.Append(self) : Team!)
        : Metrics.SalesVisibility.OfRegions(RegionIds);

    public bool IsRm => Level == SalesScopeLevel.Rm;
    public bool IsSupervisor => Level == SalesScopeLevel.Supervisor;
    public bool IsAgent => Level == SalesScopeLevel.Agent;

    /// <summary>СВР со своей командой (ТП отмечены в окне пользователя): видит только их и себя, регион целиком — нет (в нём и чужие ТП).</summary>
    public bool HasTeam => IsSupervisor && Team is { Count: > 0 };

    /// <summary>Страница направления: вся организация или РМ этого направления.</summary>
    public bool CanSeeDirection(Guid? directionId) => IsOrganization || (IsRm && directionId is { } d && DirectionIds.Contains(d));

    /// <summary>Регион: вся организация, РМ или СВР с этим регионом. ТП и СВР со своей командой регион целиком не видят.</summary>
    public bool CanSeeRegion(Guid? regionId) => IsOrganization || (!IsAgent && !HasTeam && regionId is { } r && RegionIds.Contains(r));

    /// <summary>
    /// ТП: вся организация; РМ и СВР — ТП своих регионов (регион ТП — как его считает раздел продаж в этом месяце); СВР со своей командой —
    /// только её ТП, в каком бы регионе они ни работали; СВР — и себя (свой KPI); ТП — только себя.
    /// </summary>
    public bool CanSeeAgent(long agentId, Guid? regionId) =>
        IsOrganization
        || (IsAgent ? AgentId == agentId
            : HasTeam ? Team!.Contains(agentId) || SelfId == agentId
            : CanSeeRegion(regionId) || (IsSupervisor && SelfId == agentId));
}

/// <summary>Охват пользователя: кэш на минуту на пользователя, сбрасывается при смене назначения и при любой правке оргструктуры продаж.</summary>
public sealed class SalesAccess(IAppDbContext db, IMemoryCache cache, SalesCacheSignal signal)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);

    private sealed record Entry(string Version, SalesScope Scope);

    public async Task<SalesScope> ScopeAsync(Guid userId, CancellationToken ct)
    {
        // Версия данных продаж в записи: регион перевели в другое направление (правка оргструктуры сбрасывает signal) — охват РМ пересчитан.
        if (cache.TryGetValue(Key(userId), out Entry? hit) && hit is not null && hit.Version == signal.Version)
        {
            return hit.Scope;
        }

        var version = signal.Version;
        var scope = await BuildAsync(userId, ct);
        cache.Set(Key(userId), new Entry(version, scope), Ttl);
        return scope;
    }

    /// <summary>Назначение пользователя изменилось — охват пересчитывается на следующем запросе, а не через минуту.</summary>
    public void Invalidate(Guid userId) => cache.Remove(Key(userId));

    private async Task<SalesScope> BuildAsync(Guid userId, CancellationToken ct)
    {
        var row = await db.SalesUserScopes.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (row is null)
        {
            return SalesScope.Organization;
        }

        switch (row.Level)
        {
            case SalesScopeLevel.Rm:
            {
                // РМ — свои регионы (роль «РМ», регионы в окне пользователя) и/или регионы своих направлений. Страница направления открыта, если
                // все его регионы у РМ: иначе через неё видны чужие регионы. Регион перевели в другое направление — пересчёт сразу (signal).
                var regions = await db.SalesRegions.AsNoTracking()
                    .Where(r => row.RegionIds.Contains(r.Id) || (r.DirectionId != null && row.DirectionIds.Contains(r.DirectionId.Value)))
                    .Select(r => r.Id).ToListAsync(ct);
                var set = regions.ToHashSet();
                var byDirection = await db.SalesRegions.AsNoTracking().Where(r => r.DirectionId != null).Select(r => new { r.Id, Direction = r.DirectionId!.Value }).ToListAsync(ct);
                var covered = byDirection.GroupBy(r => r.Direction).Where(g => g.All(r => set.Contains(r.Id))).Select(g => g.Key).ToHashSet();
                return new SalesScope(SalesScopeLevel.Rm, covered, set, null);
            }

            case SalesScopeLevel.Supervisor:
            {
                // Команда (ТП, отмеченные в окне пользователя) — без него самого: свой KPI он видит как SelfId, а не как ТП команды.
                var regions = await db.SalesRegions.AsNoTracking().Where(r => row.RegionIds.Contains(r.Id)).Select(r => r.Id).ToListAsync(ct);
                var team = row.TeamAgentIds.Where(a => a != row.AgentId).ToHashSet();
                return new SalesScope(SalesScopeLevel.Supervisor, new HashSet<Guid>(), regions.ToHashSet(), null, team.Count > 0 ? team : null, row.AgentId);
            }

            default:
                // ТП без сотрудника Linko не видит никого — не всю организацию.
                return new SalesScope(SalesScopeLevel.Agent, new HashSet<Guid>(), new HashSet<Guid>(), row.AgentId ?? -1);
        }
    }

    private static string Key(Guid userId) => $"sales-scope:{userId}";
}

/// <summary>
/// Назначение охвата: уровень и его объекты. Level = null — вся организация (записи нет). AgentId — сам пользователь в Linko (ТП — обязательно,
/// СВР — необязательно), TeamIds — ТП команды СВР (пусто — все ТП его регионов; null — у СВР прежние команда и, если AgentId не передан, он сам).
/// </summary>
public sealed record SalesScopeInput(SalesScopeLevel? Level, IReadOnlyList<Guid>? DirectionIds, IReadOnlyList<Guid>? RegionIds, long? AgentId,
    IReadOnlyList<long>? TeamIds = null);

public sealed record SalesScopeOption(string Id, string Name, string? Hint);

/// <summary>Что можно назначить: направления РМ, регионы (с направлением и СВР), ТП Linko (действующие — сначала).</summary>
public sealed record SalesScopeOptions(IReadOnlyList<SalesScopeOption> Directions, IReadOnlyList<SalesScopeOption> Regions, IReadOnlyList<SalesScopeOption> Agents);

/// <summary>Назначение пользователя и кто его поставил; TeamIds — ТП команды СВР (пусто — все ТП его регионов).</summary>
public sealed record SalesScopeView(SalesScopeLevel? Level, IReadOnlyList<Guid> DirectionIds, IReadOnlyList<Guid> RegionIds, long? AgentId, string Title,
    DateTimeOffset? UpdatedAt, IReadOnlyList<long>? TeamIds = null);

/// <summary>
/// Назначение охвата пользователям (право «Пользователи и роли»). Проверяется, что направления, регионы и ТП существуют; ТП закрепляется
/// только за одним пользователем; свой охват не меняет никто сам себе. Каждое изменение — в журнал аудита («users.sales_scope»).
/// </summary>
public sealed class SalesScopeAdmin(IAppDbContext db, SalesAccess access, IAuditLogger audit, TimeProvider clock)
{
    /// <summary>Больше ТП в команде СВР не бывает: защита от случайной отметки «всех» в окне пользователя.</summary>
    public const int MaxTeam = 200;

    public async Task<SalesScopeView> GetAsync(Guid userId, CancellationToken ct)
    {
        var row = await db.SalesUserScopes.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        return row is null
            ? new SalesScopeView(null, [], [], null, "Вся организация", null, [])
            : new SalesScopeView(row.Level, row.DirectionIds, row.RegionIds, row.AgentId,
                await TitleAsync(row.Level, row.DirectionIds, row.RegionIds, row.AgentId, ct, row.TeamAgentIds.Count), row.UpdatedAt, row.TeamAgentIds);
    }

    public async Task<SalesScopeOptions> OptionsAsync(CancellationToken ct)
    {
        var directions = await db.SalesDirections.AsNoTracking().OrderBy(d => d.SortOrder).ThenBy(d => d.Name)
            .Select(d => new SalesScopeOption(d.Id.ToString(), d.Name, d.ManagerName)).ToListAsync(ct);
        var regions = await db.SalesRegions.AsNoTracking().OrderBy(r => r.Name)
            .Select(r => new SalesScopeOption(r.Id.ToString(), r.Name, r.Direction != null ? r.Direction.Name : null)).ToListAsync(ct);
        var agents = await db.LinkoUsers.AsNoTracking().OrderByDescending(u => u.IsActive).ThenBy(u => u.FirstName).ThenBy(u => u.SecondName)
            .Select(u => new { u.Id, u.FirstName, u.SecondName, u.JobName, u.IsActive }).ToListAsync(ct);
        return new SalesScopeOptions(directions, regions, agents.Select(a => new SalesScopeOption(a.Id.ToString(),
            string.Join(' ', new[] { a.FirstName, a.SecondName }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } n ? n : $"Linko {a.Id}",
            string.Join(" · ", new[] { a.JobName, a.IsActive ? null : "не работает" }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } h ? h : null)).ToList());
    }

    public async Task<SalesScopeView> SetAsync(Guid actorId, Guid userId, SalesScopeInput input, CancellationToken ct)
    {
        if (actorId == userId)
        {
            throw new FieldForbiddenException("Свой охват продаж не меняет никто сам себе — это делает другой администратор.");
        }

        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
        {
            throw new FieldNotFoundException("Пользователь не найден.");
        }

        var row = await db.SalesUserScopes.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var before = row is null ? null : new { Level = row.Level.ToString(), row.DirectionIds, row.RegionIds, row.AgentId, row.TeamAgentIds };
        if (input.Level is null)
        {
            if (row is not null)
            {
                db.SalesUserScopes.Remove(row);
            }
        }
        else
        {
            var (directions, regions, agent, team) = await ValidateAsync(userId, input, row, ct);
            row ??= db.SalesUserScopes.Add(new SalesUserScope { UserId = userId }).Entity;
            row.Level = input.Level.Value;
            row.DirectionIds = directions;
            row.RegionIds = regions;
            row.AgentId = agent;
            row.TeamAgentIds = team;
            row.UpdatedAt = clock.GetUtcNow();
            row.UpdatedById = actorId;
        }

        // Пользователь «изменился»: ключ кэша ответов AI-консультанта (по User.UpdatedAt) не отдаст ответ, собранный с прежним охватом.
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        user.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        access.Invalidate(userId);

        var after = input.Level is null ? null : new { Level = input.Level.Value.ToString(), row!.DirectionIds, row.RegionIds, row.AgentId, row.TeamAgentIds };
        await audit.LogAsync(ActorType.User, actorId.ToString(), "users.sales_scope", "User", userId.ToString(), new { from = before, to = after }, ct);
        return await GetAsync(userId, ct);
    }

    private async Task<(List<Guid> Directions, List<Guid> Regions, long? Agent, List<long> Team)> ValidateAsync(Guid userId, SalesScopeInput input,
        SalesUserScope? row, CancellationToken ct)
    {
        switch (input.Level)
        {
            case SalesScopeLevel.Rm:
            {
                var ids = (input.DirectionIds ?? []).Distinct().ToList();
                var regions = (input.RegionIds ?? []).Distinct().ToList();
                if (ids.Count == 0 && regions.Count == 0)
                {
                    throw new FieldValidationException("Выберите регионы РМ.");
                }

                if (await db.SalesDirections.CountAsync(d => ids.Contains(d.Id), ct) != ids.Count)
                {
                    throw new FieldValidationException("Направление не найдено — обновите страницу.");
                }

                if (await db.SalesRegions.CountAsync(r => regions.Contains(r.Id), ct) != regions.Count)
                {
                    throw new FieldValidationException("Регион не найден — обновите страницу.");
                }

                return (ids, regions, null, []);
            }

            case SalesScopeLevel.Supervisor:
            {
                var ids = (input.RegionIds ?? []).Distinct().ToList();
                if (ids.Count == 0)
                {
                    throw new FieldValidationException("Выберите регионы супервайзера.");
                }

                if (await db.SalesRegions.CountAsync(r => ids.Contains(r.Id), ct) != ids.Count)
                {
                    throw new FieldValidationException("Регион не найден — обновите страницу.");
                }

                // Команда не передана (TeamIds = null) — у СВР остаются прежние команда и он сам в Linko, как в /api/users (null — «не трогать»);
                // переданный AgentId меняет только его самого. Прежние уже проверены при назначении. Был не СВР — команды нет.
                if (input.TeamIds is null && row is { Level: SalesScopeLevel.Supervisor })
                {
                    var kept = input.AgentId is null ? row.AgentId : await SelfAsync(userId, input.AgentId, conflict: true, ct);
                    return ([], ids, kept, row.TeamAgentIds.Where(a => a != kept).ToList());
                }

                var self = await SelfAsync(userId, input.AgentId, conflict: true, ct);
                return ([], ids, self, await TeamAsync(input.TeamIds, self, ct));
            }

            default:
            {
                if (input.AgentId is not { } agent || !await db.LinkoUsers.AnyAsync(u => u.Id == agent, ct))
                {
                    throw new FieldValidationException("Выберите торгового представителя Linko.");
                }

                var taken = await db.SalesUserScopes.AsNoTracking().Where(s => s.AgentId == agent && s.UserId != userId).Select(s => s.UserId).FirstOrDefaultAsync(ct);
                if (taken != Guid.Empty)
                {
                    var name = await db.Users.Where(u => u.Id == taken).Select(u => u.FullName).FirstOrDefaultAsync(ct);
                    throw new FieldConflictException($"Этот ТП уже закреплён за пользователем «{name}».");
                }

                return ([], [], agent, []);
            }
        }
    }

    /// <summary>
    /// Сам СВР в Linko — необязательно (его KPI супервайзера): сотрудник есть в Linko и не закреплён за другим пользователем — один сотрудник
    /// Linko у одного пользователя, как у ТП. conflict — из окна охвата (409), иначе — ошибка формы пользователя (400).
    /// </summary>
    private async Task<long?> SelfAsync(Guid? userId, long? agentId, bool conflict, CancellationToken ct)
    {
        if (agentId is not { } id)
        {
            return null;
        }

        if (!await db.LinkoUsers.AnyAsync(u => u.Id == id, ct))
        {
            throw new FieldValidationException("Сотрудник Linko не найден — обновите страницу.");
        }

        var taken = await db.SalesUserScopes.AsNoTracking().Where(s => s.AgentId == id && (userId == null || s.UserId != userId)).Select(s => s.UserId)
            .FirstOrDefaultAsync(ct);
        if (taken == Guid.Empty)
        {
            return id;
        }

        var name = await db.Users.Where(u => u.Id == taken).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var message = $"Этот сотрудник Linko уже закреплён за пользователем «{name}».";
        throw conflict ? new FieldConflictException(message) : new FieldValidationException(message);
    }

    /// <summary>ТП команды СВР: есть в Linko, без повторов, сам СВР в команду не входит. Пусто — все ТП его регионов.</summary>
    private async Task<List<long>> TeamAsync(IReadOnlyList<long>? ids, long? self, CancellationToken ct)
    {
        var team = (ids ?? []).Where(a => a != self).Distinct().Order().ToList();
        if (team.Count > MaxTeam)
        {
            throw new FieldValidationException($"В команде супервайзера — не больше {MaxTeam} ТП.");
        }

        if (team.Count > 0 && await db.LinkoUsers.CountAsync(u => team.Contains(u.Id), ct) != team.Count)
        {
            throw new FieldValidationException("ТП команды не найден в Linko — обновите страницу.");
        }

        return team;
    }

    /// <summary>
    /// Домашняя страница раздела «Продажи» по охвату: вся организация — «/sales», СВР — «/sales/team» («Моя команда»: его ТП, их продажи и
    /// точки, свой KPI, регионы), РМ с несколькими регионами — «/sales/my» («Мои регионы»), с одним — его регион (если этот регион — всё
    /// направление, — страница направления), ТП — его карточка. Нет ни одного объекта — «/sales» (сервер всё равно отдаст 403/404).
    /// </summary>
    public async Task<string> HomeAsync(SalesScope scope, CancellationToken ct)
    {
        if (scope.IsAgent)
        {
            return $"/sales/agents/{scope.AgentId}";
        }

        if (scope.IsSupervisor)
        {
            return "/sales/team";
        }

        // РМ и СВР с несколькими регионами — «Мои регионы»: все свои регионы одним экраном (раньше — первое направление или первый регион).
        if ((scope.IsRm || scope.IsSupervisor) && scope.RegionIds.Count > 1)
        {
            return "/sales/my";
        }

        if (scope.IsRm && await db.SalesDirections.AsNoTracking().Where(d => scope.DirectionIds.Contains(d.Id)).OrderBy(d => d.SortOrder).ThenBy(d => d.Name)
                .Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct) is { } direction)
        {
            return $"/sales/directions/{direction}";
        }

        if ((scope.IsSupervisor || scope.IsRm) && await db.SalesRegions.AsNoTracking().Where(r => scope.RegionIds.Contains(r.Id)).OrderBy(r => r.Name)
                .Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct) is { } region)
        {
            return $"/sales/regions/{region}";
        }

        return "/sales";
    }

    /// <summary>Уровень охвата по роли: «РМ» — РМ, «Супервайзер продаж» — супервайзер; другие роли охвата по регионам не дают.</summary>
    public static SalesScopeLevel? LevelOfRole(string? roleName) => roleName switch
    {
        Security.SystemRoles.SalesRm => SalesScopeLevel.Rm,
        Security.SystemRoles.SalesSupervisor => SalesScopeLevel.Supervisor,
        Security.SystemRoles.SalesAgentRole => SalesScopeLevel.Agent,
        _ => null,
    };

    /// <summary>
    /// Регионы для роли из окна пользователя — до сохранения: РМ и супервайзеру продаж нужен хотя бы один существующий регион, торговому
    /// представителю — сотрудник Linko, не закреплённый за другим пользователем (userId — сам пользователь, при создании null). Другим ролям
    /// регионы и ТП не нужны (передали — не ошибка, они не сохраняются).
    /// </summary>
    public async Task ValidateRoleAsync(string? roleName, IReadOnlyList<Guid>? regionIds, CancellationToken ct, long? agentId = null, Guid? userId = null,
        IReadOnlyList<long>? teamIds = null)
    {
        var level = LevelOfRole(roleName);
        if (level is null)
        {
            return;
        }

        if (level == SalesScopeLevel.Agent)
        {
            if (agentId is not { } agent || !await db.LinkoUsers.AnyAsync(u => u.Id == agent, ct))
            {
                throw new FieldValidationException("Выберите торгового представителя Linko.");
            }

            var taken = await db.SalesUserScopes.AsNoTracking().Where(s => s.AgentId == agent && (userId == null || s.UserId != userId)).Select(s => s.UserId)
                .FirstOrDefaultAsync(ct);
            if (taken != Guid.Empty)
            {
                var name = await db.Users.Where(u => u.Id == taken).Select(u => u.FullName).FirstOrDefaultAsync(ct);
                throw new FieldValidationException($"Этот ТП уже закреплён за пользователем «{name}».");
            }

            return;
        }

        var ids = (regionIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new FieldValidationException(roleName == Security.SystemRoles.SalesRm ? "Выберите регионы РМ." : "Выберите регионы супервайзера.");
        }

        if (await db.SalesRegions.CountAsync(r => ids.Contains(r.Id), ct) != ids.Count)
        {
            throw new FieldValidationException("Регион не найден — обновите страницу.");
        }

        // Супервайзер: он сам в Linko и ТП команды — когда окно их прислало (teamIds = null — не менялись).
        if (level == SalesScopeLevel.Supervisor && teamIds is not null)
        {
            await TeamAsync(teamIds, await SelfAsync(userId, agentId, conflict: false, ct), ct);
        }
    }

    /// <summary>
    /// Охват по роли — после сохранения пользователя: роль «РМ» / «Супервайзер продаж» — эти регионы, «Торговый представитель» — этот ТП Linko;
    /// роль сменили на другую — охват по регионам снимается, охват ТП — если сняли роль «Торговый представитель» (previousRoleName; охват ТП,
    /// назначенный отдельно, у других ролей остаётся). Без изменений — ничего не пишется. Изменение — в аудит, действует сразу.
    /// </summary>
    public async Task ApplyRoleAsync(Guid actorId, Guid userId, string? roleName, IReadOnlyList<Guid>? regionIds, CancellationToken ct, long? agentId = null,
        string? previousRoleName = null, IReadOnlyList<long>? teamIds = null)
    {
        var level = LevelOfRole(roleName);
        var row = await db.SalesUserScopes.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (level is null)
        {
            if (row is { Level: SalesScopeLevel.Rm or SalesScopeLevel.Supervisor }
                || (row is { Level: SalesScopeLevel.Agent } && previousRoleName == Security.SystemRoles.SalesAgentRole))
            {
                await SetAsync(actorId, userId, new SalesScopeInput(null, null, null, null), ct);
            }

            return;
        }

        if (level == SalesScopeLevel.Agent)
        {
            if (row is { Level: SalesScopeLevel.Agent } && row.AgentId == agentId)
            {
                return;
            }

            await SetAsync(actorId, userId, new SalesScopeInput(SalesScopeLevel.Agent, [], [], agentId), ct);
            return;
        }

        // Супервайзер: он сам в Linko (agentId) и ТП команды — из окна; teamIds = null (окно их не прислало) — прежние. У РМ их нет.
        var regions = (regionIds ?? []).Distinct().Order().ToList();
        var keep = level == SalesScopeLevel.Supervisor && teamIds is null && row is { Level: SalesScopeLevel.Supervisor };
        var self = level != SalesScopeLevel.Supervisor ? null : keep ? row!.AgentId : teamIds is null ? null : agentId;
        var team = level != SalesScopeLevel.Supervisor ? [] : keep ? row!.TeamAgentIds : (teamIds ?? []).Where(a => a != self).Distinct().Order().ToList();
        if (row is not null && row.Level == level && row.DirectionIds.Count == 0 && row.RegionIds.Order().SequenceEqual(regions) && row.AgentId == self
            && row.TeamAgentIds.Order().SequenceEqual(team.Order()))
        {
            return;
        }

        await SetAsync(actorId, userId, new SalesScopeInput(level, [], regions, self, team), ct);
    }

    /// <summary>Подпись охвата: «РМ: Ташкент, Восток», «СВР: Бухара», «СВР: Ташкент · команда 8 ТП», «ТП: Азиз Каримов», «Вся организация».</summary>
    public async Task<string> TitleAsync(SalesScopeLevel? level, IReadOnlyCollection<Guid> directions, IReadOnlyCollection<Guid> regions, long? agent, CancellationToken ct,
        int team = 0)
    {
        switch (level)
        {
            case null:
                return "Вся организация";
            case SalesScopeLevel.Rm:
                var d = await db.SalesRegions.AsNoTracking()
                    .Where(x => regions.Contains(x.Id) || (x.DirectionId != null && directions.Contains(x.DirectionId.Value))).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync(ct);
                return $"РМ: {(d.Count > 0 ? string.Join(", ", d) : "—")}";
            case SalesScopeLevel.Supervisor:
                var r = await db.SalesRegions.AsNoTracking().Where(x => regions.Contains(x.Id)).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync(ct);
                return $"СВР: {(r.Count > 0 ? string.Join(", ", r) : "—")}{(team > 0 ? $" · команда {team} ТП" : "")}";
            default:
                var u = await db.LinkoUsers.AsNoTracking().Where(x => x.Id == agent).Select(x => new { x.FirstName, x.SecondName }).FirstOrDefaultAsync(ct);
                return $"ТП: {(u is null ? "—" : string.Join(' ', new[] { u.FirstName, u.SecondName }.Where(s => !string.IsNullOrWhiteSpace(s))))}";
        }
    }
}
