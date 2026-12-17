using OneBase.Domain.Common;
using OneBase.Domain.Identity;

namespace OneBase.Domain.Production;

/// <summary>
/// Статус проверки готовой продукции: ожидает проверки, проверяется (результаты записаны, решения нет), одобрено, на доработку, отклонено.
/// Решение неизменяемо; после доработки — новый круг проверки (следующая запись с Round + 1).
/// </summary>
public enum ProductionOutputCheckStatus
{
    Pending,
    InProgress,
    Approved,
    Rework,
    Rejected,
}

/// <summary>
/// Проверка готовой продукции (OQC-год-NNNNN): заводится закрытием задания на выпуск с выходом больше нуля. Контролёр качества проверяет внешний
/// вид, вес (образца, г), качество, соответствие технологической карте, объём (в единице выхода карты), прикладывает фото (документы
/// снабжения с владельцем output-check) и пишет замечания; решает: одобрено, на доработку, отклонено. Выход задания приходуется на склад
/// как готовая продукция только после одобрения. После доработки производство отправляет продукцию на повторную проверку — новый круг.
/// Version — xmin: двойное нажатие не принимает второе решение.
/// </summary>
public class ProductionOutputCheck : Entity
{
    public required string Number { get; set; }

    public Guid OrderId { get; set; }
    public ProductionOrder? Order { get; set; }

    /// <summary>Круг проверки: 1 — после закрытия задания, дальше — после каждой доработки.</summary>
    public int Round { get; set; } = 1;

    public ProductionOutputCheckStatus Status { get; set; } = ProductionOutputCheckStatus.Pending;

    /// <summary>Выход задания на момент проверки и его единица (единица выхода карты).</summary>
    public decimal Quantity { get; set; }

    public required string Unit { get; set; }

    public bool? AppearanceOk { get; set; }
    public string? AppearanceNote { get; set; }

    public bool? WeightOk { get; set; }

    /// <summary>Вес образца, г.</summary>
    public decimal? WeightValue { get; set; }

    public string? WeightNote { get; set; }

    public bool? QualityOk { get; set; }
    public string? QualityNote { get; set; }

    public bool? RecipeOk { get; set; }
    public string? RecipeNote { get; set; }

    public bool? VolumeOk { get; set; }

    /// <summary>Проверенный объём в единице выхода.</summary>
    public decimal? VolumeQty { get; set; }

    public string? VolumeNote { get; set; }

    public string? Remarks { get; set; }

    public Guid? CheckedById { get; set; }
    public User? CheckedBy { get; set; }
    public DateTimeOffset? CheckedAt { get; set; }

    public Guid? DecidedById { get; set; }
    public User? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }

    /// <summary>Кто отправил на повторную проверку (для круга после доработки) и что доработали.</summary>
    public Guid? RequestedById { get; set; }
    public User? RequestedBy { get; set; }
    public string? RequestComment { get; set; }

    public uint Version { get; set; }
}
