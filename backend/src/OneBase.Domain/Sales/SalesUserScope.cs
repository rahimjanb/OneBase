namespace OneBase.Domain.Sales;

/// <summary>Уровень охвата пользователя в разделе «Продажи».</summary>
public enum SalesScopeLevel
{
    /// <summary>РМ: регионы своих направлений (регион, переведённый в другое направление, сразу уходит из охвата).</summary>
    Rm,

    /// <summary>
    /// Супервайзер (СВР): свои регионы и их ТП. В Linko ТП к супервайзеру не привязан: команда СВР — все ТП его регионов, а где в регионе
    /// несколько СВР (Ташкент) — ТП, отмеченные в окне пользователя (TeamAgentIds): тогда он видит только их, регион целиком — нет.
    /// </summary>
    Supervisor,

    /// <summary>Торговый представитель: только он сам — свои продажи, клиенты, план и KPI.</summary>
    Agent,
}

/// <summary>
/// Охват пользователя в «Продажах» (назначает администратор пользователей). Нет записи — вся организация, как было до охватов (директор,
/// аналитики, финансы, производство…). Запись есть — пользователь видит только свою часть оргструктуры, и проверяет это сервер на каждом
/// запросе. Связь с оргструктурой — по её же данным: направления РМ (sales.Directions), регионы (sales.Regions = филиалы Linko), ТП Linko.
/// </summary>
public class SalesUserScope
{
    public Guid UserId { get; set; }

    public SalesScopeLevel Level { get; set; }

    /// <summary>РМ — направления (sales.Directions.Id).</summary>
    public List<Guid> DirectionIds { get; set; } = [];

    /// <summary>Супервайзер — регионы (sales.Regions.Id).</summary>
    public List<Guid> RegionIds { get; set; } = [];

    /// <summary>
    /// Сотрудник Linko — сам пользователь (linko.Users.Id): у ТП — обязательно (его данные), у СВР — необязательно (его KPI супервайзера).
    /// Один сотрудник Linko закреплён только за одним пользователем.
    /// </summary>
    public long? AgentId { get; set; }

    /// <summary>
    /// Супервайзер — ТП его команды (linko.Users.Id), отмеченные в окне пользователя. Пусто — все ТП его регионов (как было). Есть — только эти
    /// ТП: их карточки, продажи, точки и «Моя команда»; страницы регионов, где работают и чужие ТП, закрыты.
    /// </summary>
    public List<long> TeamAgentIds { get; set; } = [];

    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}
