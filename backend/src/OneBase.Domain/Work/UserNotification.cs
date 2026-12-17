using OneBase.Domain.Common;
using OneBase.Domain.Identity;

namespace OneBase.Domain.Work;

public enum UserNotificationKind
{
    /// <summary>Поставлена задача отдела.</summary>
    TaskAssigned,

    /// <summary>Задачу отдела изменили (срок, исполнитель) или вернули.</summary>
    TaskChanged,

    /// <summary>Исполнитель выполнил или отменил задачу отдела — автору.</summary>
    TaskDone,

    /// <summary>Агент или супервайзер выполнил полевую задачу, поставленную из OneBase, — автору.</summary>
    FieldTaskDone,

    /// <summary>Исполнитель отложил полевую задачу, поставленную из OneBase, — автору.</summary>
    FieldTaskPostponed,

    /// <summary>Начался месяц, а плана на него (РОП, «Завод», первички) нет, хотя в прошлом месяце был, — тем, кто загружает планы.</summary>
    MonthPlanMissing,

    /// <summary>Обмен с Linko не работает (данные устарели) или восстановился — тем, кто управляет интеграциями.</summary>
    DataSyncProblem,

    /// <summary>Траты на AI дошли до порога предупреждения или исчерпали дневной / месячный бюджет — тем, кто управляет AI.</summary>
    AiBudget,

    /// <summary>Исполнитель отправил задачу на проверку — постановщику.</summary>
    TaskReview,

    /// <summary>Задачу вернули на доработку — исполнителю.</summary>
    TaskReturned,

    /// <summary>Результат принят, задача выполнена — исполнителю.</summary>
    TaskAccepted,

    /// <summary>Перенесён срок задачи — исполнителю.</summary>
    TaskDeadlineChanged,

    /// <summary>Срок задачи — завтра (одно напоминание на срок) — исполнителю.</summary>
    TaskDueSoon,

    /// <summary>Задача просрочена (одно уведомление на срок) — исполнителю и постановщику.</summary>
    TaskOverdue,

    /// <summary>Новый комментарий к задаче — исполнителю и постановщику, кроме автора комментария.</summary>
    TaskComment,

    /// <summary>AI-диспетчер предложил задачи — руководителям отделов (ждут подтверждения).</summary>
    TaskSuggestion,

    /// <summary>Пользователя упомянули через @ в комментарии к задаче, которую он видит.</summary>
    TaskMention,

    /// <summary>Пользователя добавили в событие календаря (встречу, срок отчёта, событие) или событие перенесли.</summary>
    CalendarInvite,

    /// <summary>Заявка на закупку ждёт действия: отправлена (руководителю отдела и снабжению), передана на согласование (директору).</summary>
    ProcurementRequest,

    /// <summary>Статус своей заявки на закупку изменили: передана директору, возвращена на доработку, отменена — инициатору.</summary>
    ProcurementStatus,

    /// <summary>Новая заявка на сотрудника — тем, кто ведёт подбор (HR).</summary>
    HiringRequest,

    /// <summary>По своей заявке на сотрудника приняли решение: одобрена (открыта вакансия) или отклонена — автору.</summary>
    HiringRequestStatus,

    /// <summary>Подбор ждёт человека: исключение (кандидат просит человека, ошибка HH или Telegram, конфликт расписания…) или собеседование подтверждено.</summary>
    RecruitmentAlert,

    /// <summary>ИИ-агент отдела ждёт сотрудника: черновик ответа на проверку, ответ остановлен ограничением, собеседник просит человека.</summary>
    AgentAlert,

    /// <summary>Кадровая заявка отдела ждёт HR: заявка на увольнение подана, руководитель приостановил, возобновил или закрыл вакансию.</summary>
    StaffRequest,

    /// <summary>По своей кадровой заявке (увольнение) HR взял её в работу, согласовал или отклонил — автору.</summary>
    StaffRequestStatus,

    /// <summary>
    /// План производства: утверждён или скорректирован недельный план цеха — мастерам и ответственным; мастер предложил изменение — начальнику
    /// производства; по предложению решили — мастеру.
    /// </summary>
    ProductionPlan,

    /// <summary>Смены производства: назначен мастером смены, смену передали другому мастеру, смена закрыта — начальнику производства.</summary>
    ProductionShift,

    /// <summary>Сырьё под план: снабжению — выросла непокрытая потребность; начальнику производства и мастерам — сырьё готово к производству.</summary>
    MaterialNeed,

    /// <summary>Замена сырья по заданию: технологам и начальнику производства — нужно подтверждение; автору и мастеру — решение.</summary>
    MaterialSubstitution,

    /// <summary>Качество готовой продукции: контролёрам — продукция ждёт проверки; производству — решение (одобрено, на доработку, отклонено).</summary>
    ProductQuality,

    /// <summary>Испарение смены: подтверждающим — ждёт подтверждения или вне нормы; мастеру и ответственному — возвращено на уточнение.</summary>
    ProductionEvaporation,

    /// <summary>Отходы смены выше норматива цеха: начальнику производства и ответственному за категорию — с объяснением мастера.</summary>
    ProductionWaste,
}

/// <summary>
/// Уведомление пользователя OneBase (колокольчик в шапке и push на телефон). Уведомления участников Sales Base —
/// в field.Notifications; push доходит и до них — через пользователя, привязанного к карточке участника.
/// </summary>
public class UserNotification : Entity
{
    public Guid RecipientId { get; set; }
    public User? Recipient { get; set; }

    public UserNotificationKind Kind { get; set; }
    public required string Title { get; set; }
    public string? Body { get; set; }

    /// <summary>Путь внутри OneBase, куда ведёт уведомление (например, /tasks/sales).</summary>
    public string? Link { get; set; }

    public DateTimeOffset? ReadAt { get; set; }
}
