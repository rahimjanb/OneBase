namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// Кого видно в списках раздела (охват пользователя, Access.SalesScope): вся организация; регионы (РМ — регионы своих направлений, СВР — свои);
/// один ТП; команда СВР — отмеченные ТП и он сам. Списки «Агенты», «Планы», «KPI», «Проблемные агенты» считаются сразу по видимым людям —
/// итоги совпадают с тем, что на странице, и чужие цифры в них не попадают. Key — часть ключа кэша представления.
/// </summary>
public sealed record SalesVisibility(string Key, IReadOnlySet<Guid>? Regions, long? Agent, IReadOnlySet<long>? Agents = null)
{
    public static readonly SalesVisibility All = new("all", null, null);

    public bool IsAll => Regions is null && Agent is null && Agents is null;

    /// <summary>Регион целиком: вся организация или регион из охвата; ТП и команда СВР регион целиком не видят (в нём есть и чужие ТП).</summary>
    public bool Region(Guid regionId) => Agent is null && Agents is null && (Regions is null || Regions.Contains(regionId));

    /// <summary>Человек (ТП, СВР) с регионом месяца: ТП — только себя, команда СВР — своих, РМ и СВР по регионам — людей своих регионов.</summary>
    public bool Sees(long agentId, Guid regionId) =>
        Agent is { } a ? a == agentId : Agents is { } team ? team.Contains(agentId) : Regions is null || Regions.Contains(regionId);

    public static SalesVisibility OfRegions(IEnumerable<Guid> regions)
    {
        var set = regions.ToHashSet();
        return new SalesVisibility($"r:{string.Join(',', set.Order())}", set, null);
    }

    public static SalesVisibility OfAgent(long agentId) => new($"a:{agentId}", null, agentId);

    /// <summary>Команда СВР: только эти люди (ТП команды и сам СВР), регионов целиком нет.</summary>
    public static SalesVisibility OfAgents(IEnumerable<long> agents)
    {
        var set = agents.ToHashSet();
        return new SalesVisibility($"t:{string.Join(',', set.Order())}", null, null, set);
    }
}
