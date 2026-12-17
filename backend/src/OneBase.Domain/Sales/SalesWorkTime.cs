using OneBase.Domain.Common;

namespace OneBase.Domain.Sales;

/// <summary>
/// Версия графика работы ТП (sales.WorkSchedules): с даты ValidFrom действует недельная сетка DaysJson. Версии не меняются и не удаляются —
/// новая запись поверх старой; это и есть история графика. Действует на дату последняя по ValidFrom (при равных — последняя созданная).
/// Cleared — «без графика» с этой даты. BatchId — одно массовое назначение (одна сетка нескольким ТП).
/// </summary>
public class SalesWorkSchedule : Entity
{
    /// <summary>ТП — сотрудник Linko (linko.Users.Id), без внешнего ключа: зеркало Linko перезагружается.</summary>
    public long LinkoUserId { get; set; }

    public DateOnly ValidFrom { get; set; }

    /// <summary>
    /// Неделя пн…вс — массив из 7 элементов: null — выходной, иначе {"start":"09:00","end":"18:00","breakStart":"13:00","breakEnd":"14:00"}
    /// (перерыв необязателен). Разбор и проверка — SalesWorkWeek в Application.
    /// </summary>
    public required string DaysJson { get; set; }

    public bool Cleared { get; set; }
    public string? Note { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? CreatedById { get; set; }
}

/// <summary>
/// Разовое изменение графика ТП на дату (sales.WorkOverrides): рабочий день с другим временем или выходной вместо рабочего. На дату действует
/// одно — неснятое (RemovedAt = null); новое изменение снимает прежнее, обе записи остаются в истории.
/// </summary>
public class SalesWorkOverride : Entity
{
    public long LinkoUserId { get; set; }
    public DateOnly Date { get; set; }
    public bool Works { get; set; }
    public TimeOnly? Start { get; set; }
    public TimeOnly? End { get; set; }
    public TimeOnly? BreakStart { get; set; }
    public TimeOnly? BreakEnd { get; set; }
    public string? Reason { get; set; }
    public Guid? CreatedById { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public Guid? RemovedById { get; set; }
}

public enum SalesWorkEventKind
{
    /// <summary>Начало рабочего дня.</summary>
    Start,

    /// <summary>Окончание рабочего дня.</summary>
    End,
}

/// <summary>
/// Исправление руководителя — начало или окончание рабочего дня ТП с причиной (sales.WorkEvents). Факт дня берётся из Linko (первый и последний
/// визит), исправление сильнее него. На ТП, дату и вид — одно действующее исправление (частичный уникальный индекс без отменённых). Записи не
/// удаляются: новое исправление отменяет прежнее (CancelledAt, причина) — история остаётся.
/// </summary>
public class SalesWorkEvent : Entity
{
    public long LinkoUserId { get; set; }

    /// <summary>Рабочая дата — по часам организации (Ташкент).</summary>
    public DateOnly Date { get; set; }

    public SalesWorkEventKind Kind { get; set; }

    /// <summary>Время, которое указал руководитель (UTC).</summary>
    public DateTimeOffset At { get; set; }

    /// <summary>Кто исправил.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Причина исправления.</summary>
    public string? Reason { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    public string? CancelReason { get; set; }
}

/// <summary>Настройки контроля рабочего времени ТП (sales.WorkSettings) — одна строка Id = 1; нет строки — значения по умолчанию.</summary>
public class SalesWorkSettings
{
    public int Id { get; set; } = 1;

    /// <summary>Допуск опоздания, минут: пришёл позже начала больше чем на допуск — опоздание (в минутах от начала смены).</summary>
    public int LateGraceMinutes { get; set; } = 5;

    /// <summary>Допуск раннего ухода, минут.</summary>
    public int EarlyLeaveGraceMinutes { get; set; } = 5;

    /// <summary>Переработка считается, если ушёл позже окончания смены не меньше чем на столько минут.</summary>
    public int OvertimeMinMinutes { get; set; } = 15;

    /// <summary>Праздники справочника продаж (sales.Holidays) — выходные по всем графикам (разовое изменение на дату сильнее).</summary>
    public bool HolidaysOff { get; set; } = true;

    /// <summary>Руководителю: ТП не начал день вовремя (после допуска).</summary>
    public bool NotifyManagersLate { get; set; } = true;

    /// <summary>Руководителю: последний визит Linko раньше окончания смены (больше допуска) — после окончания смены.</summary>
    public bool NotifyManagersEarlyLeave { get; set; } = true;

    /// <summary>ТП: напомнить за столько минут до начала смены (0 — не напоминать).</summary>
    public int RemindBeforeStartMinutes { get; set; } = 15;

    /// <summary>ТП: напомнить за столько минут до окончания смены, если день начат (0 — не напоминать).</summary>
    public int RemindBeforeEndMinutes { get; set; } = 10;

    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>
/// Отправленное уведомление о рабочем времени (sales.WorkNotices): ключ — ТП, дата и вид. Запись делается вместе с уведомлением, поэтому
/// перезапуск службы и частые проверки не присылают его повторно.
/// </summary>
public class SalesWorkNotice
{
    public long LinkoUserId { get; set; }
    public DateOnly Date { get; set; }

    /// <summary>start_reminder, end_reminder, not_started, early_leave.</summary>
    public required string Kind { get; set; }

    public DateTimeOffset SentAt { get; set; }
}
