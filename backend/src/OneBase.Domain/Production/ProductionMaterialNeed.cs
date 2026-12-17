using OneBase.Domain.Common;
using OneBase.Domain.Procurement;

namespace OneBase.Domain.Production;

/// <summary>
/// Чем закрыта потребность в сырье на неделю (по порядку покрытия): готово к производству (хватает годного остатка), поступило (привезено и
/// ждёт проверки или приёмки), в пути (поставщик отгрузил), заказано (договор или покупка «Куплено», ещё не отгружено), требуется закупка
/// (не хватает даже с заказанным).
/// </summary>
public enum ProductionNeedStatus
{
    PurchaseRequired,
    Ordered,
    InTransit,
    Arrived,
    Ready,
}

/// <summary>Срочность закупки: по дню, когда сырьё понадобится, и тому, успевает ли поставка.</summary>
public enum ProductionNeedPriority
{
    None,
    Normal,
    High,
    Critical,
}

/// <summary>
/// Потребность в сырье на неделю — одна строка на неделю (понедельник) и позицию склада. Считается одним механизмом из утверждённых недельных
/// планов всех цехов (норма техкарты × объём): сколько нужно по плану, сколько уже выдано по заданиям, сколько осталось обеспечить и по дням,
/// годный остаток, резерв, на приёмке, в пути, заказано, в заявках на закупку; недостаток, к какой дате нужно, приоритет и статус. Строка не
/// удаляется: потребность пропала — «не нужна» (IsActive = false), история смены статусов — в журнале. Version — xmin.
/// </summary>
public class ProductionMaterialNeed : Entity
{
    public DateOnly WeekStart { get; set; }
    public Guid ItemId { get; set; }
    public ProcurementItem? Item { get; set; }

    /// <summary>Единица склада (снимок): в ней все количества строки.</summary>
    public required string Unit { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Нужно по утверждённым планам недели (все строки и дополнительные задания).</summary>
    public decimal PlannedQty { get; set; }

    /// <summary>Выдано в производство по заданиям этой недели (за вычетом возвратов).</summary>
    public decimal IssuedQty { get; set; }

    /// <summary>Осталось обеспечить: невыданное по заданиям, дни без задания с сегодняшнего, нераспределённый по дням остаток недели.</summary>
    public decimal RemainingQty { get; set; }

    public decimal AvailableQty { get; set; }
    public decimal ReservedQty { get; set; }
    public decimal OnSiteQty { get; set; }
    public decimal InTransitQty { get; set; }
    public decimal OrderedQty { get; set; }
    public decimal InRequestsQty { get; set; }

    /// <summary>Не хватает на складе: осталось обеспечить − годный остаток.</summary>
    public decimal ShortageQty { get; set; }

    /// <summary>Не покрыто ничем: осталось − остаток − на приёмке − в пути − заказано.</summary>
    public decimal UncoveredQty { get; set; }

    /// <summary>Потребность по дням: [{"date":"2026-12-14","qty":12.5}] (нераспределённый остаток — на первый день с сегодняшнего).</summary>
    public required string Days { get; set; }

    /// <summary>Цеха недели, которым нужно сырьё (снимок для снабженца).</summary>
    public required string Workshops { get; set; }

    /// <summary>С какого дня не хватает годного остатка (пусто — остатка хватает).</summary>
    public DateOnly? NeededBy { get; set; }

    /// <summary>Когда придёт поставка, закрывающая недостаток (пусто — без срока или не нужна).</summary>
    public DateOnly? ExpectedDate { get; set; }

    /// <summary>Поставка не успевает к дню потребности, просрочена или без срока.</summary>
    public bool Late { get; set; }

    public ProductionNeedStatus Status { get; set; }
    public ProductionNeedPriority Priority { get; set; }
    public DateTimeOffset StatusChangedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CalculatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>О каком непокрытом количестве уже сообщили снабжению: уведомление — только когда непокрытое выросло.</summary>
    public decimal NotifiedUncoveredQty { get; set; }

    /// <summary>Последняя заявка на закупку, созданная из реестра (PR-).</summary>
    public Guid? RequestId { get; set; }

    public uint Version { get; set; }
}
