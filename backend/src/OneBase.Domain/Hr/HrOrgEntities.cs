namespace OneBase.Domain.Hr;

/// <summary>Вид узла оргструктуры: директор, руководитель направления, PM, регион, роль (должность), группа ролей.</summary>
public static class HrOrgKinds
{
    public const string Director = "director";
    public const string Head = "head";
    public const string Pm = "pm";
    public const string Region = "region";
    public const string Role = "role";
    public const string Group = "group";

    public static readonly IReadOnlyList<string> All = [Director, Head, Pm, Region, Role, Group];
}

/// <summary>Цвет роли на схеме: управление (accent), поддержка (success), сети и операции (warning), экспорт (violet).</summary>
public static class HrOrgTones
{
    public const string Accent = "accent";
    public const string Success = "success";
    public const string Warning = "warning";
    public const string Violet = "violet";

    public static readonly IReadOnlyList<string> All = [Accent, Success, Warning, Violet];
}

/// <summary>
/// Узел оргструктуры HR — штатное расписание OneBase (в Verifix полевых ТП и СВР нет, поэтому расписание ведёт HR здесь).
/// Positions / Filled / Vacancies — только СВОИ ставки узла (ставка самого руководителя или ставки региона), без подчинённых: итоги узла
/// считает сервер как свои + сумма детей, поэтому суммы всегда сходятся. Vacancies — открытые вакансии из HR как есть (не «ставок − занято»).
/// PersonName — кто занимает: у региона это СВР (нет — «СВР вакансия · общий»), у остальных — сотрудник (нет — «ФИО не указано»).
/// </summary>
public class HrOrgNode
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Руководитель (родительский узел); null — управляющая команда.</summary>
    public Guid? ParentId { get; set; }

    /// <summary><see cref="HrOrgKinds"/>.</summary>
    public required string Kind { get; set; }

    /// <summary>Роль или название: «Коммерческий директор», «PM 1», «Ташкент город», «КАМ — сети».</summary>
    public required string Title { get; set; }

    /// <summary>Короткая метка на карточке: «PM1».</summary>
    public string? Tag { get; set; }

    public string? PersonName { get; set; }

    /// <summary>Территория или обязанности одной строкой: «Ташкент · Ташобласть · Сырдарья», «Скрипт, оплаты, сверка».</summary>
    public string? Meta { get; set; }

    /// <summary><see cref="HrOrgTones"/>; null — по виду узла.</summary>
    public string? Tone { get; set; }

    public int Positions { get; set; }
    public int Filled { get; set; }
    public int Vacancies { get; set; }

    /// <summary>
    /// СВР региона по штатному расписанию: сколько положено (план, задаёт HR) и сколько работает (факт, вводят РМ региона и HR). Только у
    /// региона; у остальных узлов — 0. У региона Positions / Filled / Vacancies — ставки ТП (план, факт, открытые вакансии).
    /// </summary>
    public int SvrPlan { get; set; }

    public int SvrFilled { get; set; }

    /// <summary>Когда и кто последним менял фактическую численность региона (факт ТП — Filled, факт СВР — SvrFilled).</summary>
    public DateTimeOffset? FactUpdatedAt { get; set; }

    public Guid? FactUpdatedById { get; set; }

    /// <summary>
    /// Норматив ТП региона («Штат и норматив»): сколько ТП кондитерки и ТП Twizos положено по штату. Норматив СВР — <see cref="SvrPlan"/>.
    /// «План ТП» в «Численности по регионам» = TpNorm + TwizosNorm. Только у региона; у остальных узлов — 0.
    /// </summary>
    public int TpNorm { get; set; }

    public int TwizosNorm { get; set; }

    /// <summary>Дилер участка («Александр Шахар») — подпись в «Штате и нормативе» и сопоставление с филиалом Linko, когда название не совпадает.</summary>
    public string? Dealer { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Отдел OneBase, которым руководит директор (для директоров управляющей команды).</summary>
    public Guid? DepartmentId { get; set; }

    /// <summary>Сотрудник HR (Verifix), если человек назначен из списка сотрудников.</summary>
    public Guid? EmployeeId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>Решение по агенту на замену: оставить (с причиной) или поставить задачу СВР / PM. Подбор на замену — заявка на сотрудника (HiringRequest, вид «замена»).</summary>
public static class HrReplacementActions
{
    public const string Kept = "kept";
    public const string Task = "task";

    public static readonly IReadOnlyList<string> All = [Kept, Task];
}

/// <summary>
/// Решение по ТП, которого «Оргструктура» предлагает заменить (3 закрытых месяца подряд выполнение плана ниже 30%). Year / Month — последний
/// закрытый месяц проверки, на которой принято решение: «оставить» действует до следующего закрытого месяца, потом агент снова в списке,
/// если всё ещё не выполняет план. Задача — ссылка (удалили задачу — ссылка снимается, запись остаётся).
/// </summary>
public class HrReplacementDecision
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>ТП — сотрудник Linko.</summary>
    public long LinkoUserId { get; set; }

    /// <summary>ФИО на момент решения (Linko может переименовать).</summary>
    public required string AgentName { get; set; }

    /// <summary><see cref="HrReplacementActions"/>.</summary>
    public required string Action { get; set; }

    public string? Reason { get; set; }
    public Guid? TaskId { get; set; }

    public int Year { get; set; }
    public int Month { get; set; }
    public Guid CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Должность ставки штатки участка: СВР, ТП кондитерка, ТП Twizos.</summary>
public static class HrSlotRoles
{
    public const string Svr = "svr";
    public const string TpCandy = "tp_candy";
    public const string TpTwizos = "tp_twizos";

    public static readonly IReadOnlyList<string> All = [Svr, TpCandy, TpTwizos];

    /// <summary>ТП — кондитерка и Twizos: их сверяют с агентами Linko.</summary>
    public static bool IsTp(string role) => role is TpCandy or TpTwizos;
}

/// <summary>
/// Статус ставки: в наличии (работает), на замену (работает, но ищем замену), стажировка, вакансия новая, вакансия на замену (человек ушёл),
/// заморожена (пока не ищем). Занята — в наличии, на замену, стажировка.
/// </summary>
public static class HrSlotStatuses
{
    public const string Active = "active";
    public const string Replacing = "replacing";
    public const string Trainee = "trainee";
    public const string VacancyNew = "vacancy_new";
    public const string VacancyReplace = "vacancy_replace";
    public const string Frozen = "frozen";

    public static readonly IReadOnlyList<string> All = [Active, Replacing, Trainee, VacancyNew, VacancyReplace, Frozen];

    public static bool IsBusy(string status) => status is Active or Replacing or Trainee;

    public static bool IsVacancy(string status) => status is VacancyNew or VacancyReplace;
}

/// <summary>
/// Ставка штатки участка («Штат и норматив»): код (U01-K03), должность, статус, кто занимает и его код в Linko (Id пользователя Linko — по нему
/// ставка сверяется с агентами, делающими заказы). Регион — узел оргструктуры вида «регион» (участок СВР). IsNew — ставка открыта кнопкой
/// «+ ставка» (а не пришла из штатки); Note — территория или районы новой ставки. Salary — оклад ставки, сум.
/// </summary>
public class HrOrgSlot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RegionId { get; set; }

    public required string Code { get; set; }

    /// <summary><see cref="HrSlotRoles"/>.</summary>
    public required string Role { get; set; }

    /// <summary><see cref="HrSlotStatuses"/>.</summary>
    public required string Status { get; set; }

    public string? PersonName { get; set; }

    public long? LinkoUserId { get; set; }

    public long? Salary { get; set; }

    public string? Note { get; set; }

    public bool IsNew { get; set; }

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedById { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>
/// Изменение норматива участка: должность (<see cref="HrSlotRoles"/>), было → стало, кто и когда. ByName — подпись, если автора нет среди
/// пользователей OneBase (история перенесена из артефакта «Полевой контроль»).
/// </summary>
public class HrOrgNormChange
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RegionId { get; set; }

    public required string Role { get; set; }

    public int From { get; set; }

    public int To { get; set; }

    public Guid? ById { get; set; }

    public string? ByName { get; set; }

    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
