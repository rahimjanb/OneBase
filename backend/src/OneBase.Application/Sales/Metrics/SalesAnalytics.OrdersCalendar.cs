namespace OneBase.Application.Sales.Metrics;

/// <summary>
/// Календарь месяца «по заявкам» (фильтр календаря «Доставлено / Заявки»): те же строки, столбцы и показатели (кг, деньги, АКБ, АКБ по
/// категории), что у календаря по доставленному, но по заказам, которые ТП ввели в этот день (MonthData.Ordered: дата ввода, статусы
/// Sales:OrderedStatuses — без отменённых, без возвратов). Строится поверх готового календаря продаж: из него берутся строки (регионы,
/// подписи супервайзеров, ТП региона), метрика и категория.
/// </summary>
public sealed partial class SalesAnalytics
{
    /// <summary>Календарь по доставленному (продажи по дате приёмки, Sales:SoldStatuses) — как было; basis по умолчанию.</summary>
    public const string DeliveredBasis = "delivered";

    /// <summary>Календарь по заявкам — по дате ввода заказа.</summary>
    public const string OrdersBasis = "orders";

    private ILookup<Guid, SaleLine>? _orderedByRegion;

    private ILookup<Guid, SaleLine> OrderedByRegion => _orderedByRegion ??= _d.Ordered.ToLookup(RegionOf);

    private IEnumerable<SaleLine> OrderedLines(IReadOnlySet<Guid>? scope) =>
        scope is null ? _d.Ordered : scope.SelectMany(r => OrderedByRegion[r]);

    /// <summary>
    /// Страница группы (страна, направление, «Мои регионы») с календарём по basis: «orders» — по заявкам, иначе — как есть. wholeCountry —
    /// итог по всем заявкам страны (как итог календаря продаж страны — по всем продажам), иначе — по регионам строк календаря.
    /// </summary>
    public GroupView WithCalendarBasis(GroupView view, string? basis, bool wholeCountry = false) =>
        basis != OrdersBasis
            ? view
            : view with
            {
                Calendar = OrdersGroupCalendar(view.Calendar, wholeCountry ? null : view.Calendar.Rows.Select(r => Guid.Parse(r.Id)).ToHashSet()),
            };

    /// <summary>Страница региона с календарём по basis: «orders» — по заявкам, иначе — как есть.</summary>
    public RegionView WithCalendarBasis(RegionView view, Guid region, string? basis) =>
        basis != OrdersBasis ? view : view with { Calendar = OrdersRegionCalendar(view.Calendar, region) };

    /// <summary>
    /// Календарь регионов по заявкам: строки — регионы календаря продаж (с теми же подписями), под каждым — ТП региона и «Прочие заявки»
    /// (без ТП и не ТП) без строк из одних «·». ТП — команда региона по продажам и ТП справочника, у кого в месяце пока только заявки (ничего не доставлено):
    /// иначе их заявки ушли бы в «прочие».
    /// </summary>
    public MonthCalendar OrdersGroupCalendar(MonthCalendar shown, IReadOnlySet<Guid>? scope) =>
        View($"orders-calendar:group:{OrdersScopeKey(scope)}:{shown.Metric}:{shown.CategoryId}", () =>
        {
            var keys = shown.Rows.Select(r => (r.Id, r.Name)).ToList();
            var calendar = CalendarOf(OrderedLines(scope).ToList(), keys, l => RegionOf(l).ToString(), shown.Metric, shown.CategoryId);
            var subtitles = shown.Rows.ToDictionary(r => r.Id, r => r.Subtitle);
            var rows = calendar.Rows.Select(row =>
            {
                var region = Guid.Parse(row.Id);
                var team = OrdersTeamOf(region, TeamOf(region));
                var inTeam = team.ToHashSet();
                var agentKeys = team.Select(a => (a.ToString(), AgentName(a))).Append((MonthCalendarRow.OtherId, "Прочие заявки")).ToList();
                var children = CalendarOf(OrderedByRegion[region].ToList(), agentKeys,
                        l => l.AgentId is { } a && inTeam.Contains(a) ? a.ToString() : MonthCalendarRow.OtherId, shown.Metric, shown.CategoryId)
                    .Rows.Where(r => r.Days.Any(d => d != null))
                    .ToList();
                return row with { Subtitle = subtitles.GetValueOrDefault(row.Id), Children = children };
            }).ToList();
            return calendar with { Rows = rows };
        });

    /// <summary>
    /// Календарь региона по заявкам: строки — ТП календаря продаж региона (в том же порядке) и ТП, у кого пока только заявки; итог — все
    /// заявки региона, как итог календаря продаж — все продажи региона.
    /// </summary>
    public MonthCalendar OrdersRegionCalendar(MonthCalendar shown, Guid region) =>
        View($"orders-calendar:region:{region}:{shown.Metric}:{shown.CategoryId}", () =>
        {
            var team = OrdersTeamOf(region, shown.Rows.Select(r => long.Parse(r.Id)).ToList());
            return CalendarOf(OrderedByRegion[region].ToList(), team.Select(a => (a.ToString(), AgentName(a))).ToList(), l => l.AgentId?.ToString(),
                shown.Metric, shown.CategoryId);
        });

    /// <summary>Команда региона для заявок: team и ТП справочника (и вакансии) с заявками в регионе — в конце, без повторов.</summary>
    private List<long> OrdersTeamOf(Guid region, IReadOnlyList<long> team) =>
        team.Concat(OrderedByRegion[region].Where(l => l.AgentId != null).Select(l => l.AgentId!.Value).Where(InTeam).Order())
            .Distinct()
            .ToList();

    private static string OrdersScopeKey(IReadOnlySet<Guid>? scope) => scope is null ? "all" : string.Join(",", scope.Order());
}
