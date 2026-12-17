using OneBase.Domain.Production;

namespace OneBase.Application.Production;

/// <summary>Ожидаемая поставка позиции: количество в единице склада, срок (пусто — без срока), отгружена ли поставщиком, просрочена ли.</summary>
public sealed record NeedIncoming(decimal Quantity, DateOnly? Date, bool Shipped, bool Overdue);

/// <summary>Что известно о позиции для расчёта: потребность по дням (осталось обеспечить), годный остаток, на приёмке, поставки, в заявках.</summary>
public sealed record NeedInput(IReadOnlyList<(DateOnly Date, decimal Quantity)> Days, decimal Available, decimal OnSite, IReadOnlyList<NeedIncoming> Incoming,
    decimal InRequests);

/// <summary>Итог расчёта позиции: недостаток на складе, не покрыто ничем, к заявке (не покрыто − уже в заявках), даты, опоздание, статус, приоритет.</summary>
public sealed record NeedResult(decimal Remaining, decimal Shortage, decimal InTransit, decimal Ordered, decimal Uncovered, decimal ToRequest, DateOnly? NeededBy,
    DateOnly? ExpectedDate, bool Late, ProductionNeedStatus Status, ProductionNeedPriority Priority);

/// <summary>
/// Покрытие потребности в сырье (чистые функции — проверяются тестами). Порядок покрытия: годный остаток → на приёмке → в пути → заказано; что
/// не покрыто — «требуется закупка». День потребности — первый день, когда накопленная потребность превышает годный остаток. Поставка,
/// закрывающая недостаток, позже этого дня, просрочена или без срока — опоздание.
/// </summary>
public static class ProductionNeedMath
{
    /// <summary>Сколько дней до потребности считается «горит»: закупка нужна сегодня–завтра.</summary>
    public const int CriticalDays = 2;

    /// <summary>До потребности не больше этого — высокий приоритет.</summary>
    public const int HighDays = 5;

    public static NeedResult Evaluate(NeedInput input, DateOnly today)
    {
        var days = input.Days.Where(d => d.Quantity > 0).OrderBy(d => d.Date).ToList();
        var remaining = days.Sum(d => d.Quantity);
        var available = Math.Max(0, input.Available);
        var onSite = Math.Max(0, input.OnSite);
        var incoming = input.Incoming.Where(i => i.Quantity > 0).ToList();
        var inTransit = incoming.Where(i => i.Shipped).Sum(i => i.Quantity);
        var ordered = incoming.Where(i => !i.Shipped).Sum(i => i.Quantity);
        var shortage = Math.Max(0, remaining - available);
        var uncovered = Math.Max(0, shortage - onSite - inTransit - ordered);
        var toRequest = Math.Max(0, uncovered - Math.Max(0, input.InRequests));
        var neededBy = NeededBy(days, available);

        ProductionNeedStatus status;
        if (shortage <= 0)
        {
            status = ProductionNeedStatus.Ready;
        }
        else if (shortage <= onSite)
        {
            status = ProductionNeedStatus.Arrived;
        }
        else if (shortage <= onSite + inTransit)
        {
            status = ProductionNeedStatus.InTransit;
        }
        else if (uncovered <= 0)
        {
            status = ProductionNeedStatus.Ordered;
        }
        else
        {
            status = ProductionNeedStatus.PurchaseRequired;
        }

        // Какая поставка закрывает недостаток: сначала отгруженные, потом по сроку (без срока — в конце).
        DateOnly? expected = null;
        var late = false;
        if (status is ProductionNeedStatus.InTransit or ProductionNeedStatus.Ordered)
        {
            var left = shortage - onSite;
            foreach (var i in incoming.OrderByDescending(i => i.Shipped).ThenBy(i => i.Date is null).ThenBy(i => i.Date))
            {
                if (left <= 0)
                {
                    break;
                }

                left -= i.Quantity;
                late |= i.Date is null || i.Overdue || (neededBy is { } due && i.Date > due);
                if (i.Date is { } d && (expected is null || d > expected))
                {
                    expected = d;
                }
            }
        }

        return new NeedResult(remaining, shortage, inTransit, ordered, uncovered, toRequest, neededBy, expected, late, status,
            Priority(status, neededBy, late, today));
    }

    /// <summary>Первый день, когда накопленная потребность больше годного остатка (пусто — остатка хватает на всё).</summary>
    public static DateOnly? NeededBy(IReadOnlyList<(DateOnly Date, decimal Quantity)> days, decimal available)
    {
        var total = 0m;
        foreach (var (date, quantity) in days.OrderBy(d => d.Date))
        {
            total += quantity;
            if (total > available)
            {
                return date;
            }
        }

        return null;
    }

    public static ProductionNeedPriority Priority(ProductionNeedStatus status, DateOnly? neededBy, bool late, DateOnly today)
    {
        if (status == ProductionNeedStatus.Ready || neededBy is not { } due)
        {
            return ProductionNeedPriority.None;
        }

        var daysLeft = due.DayNumber - today.DayNumber;
        return status switch
        {
            ProductionNeedStatus.PurchaseRequired => daysLeft <= CriticalDays ? ProductionNeedPriority.Critical
                : daysLeft <= HighDays ? ProductionNeedPriority.High : ProductionNeedPriority.Normal,
            ProductionNeedStatus.Arrived => daysLeft <= 1 ? ProductionNeedPriority.High : ProductionNeedPriority.Normal,
            _ when late => daysLeft <= 1 ? ProductionNeedPriority.Critical : ProductionNeedPriority.High,
            _ => daysLeft <= 1 ? ProductionNeedPriority.High : ProductionNeedPriority.Normal,
        };
    }

    public static string Label(ProductionNeedStatus status) => status switch
    {
        ProductionNeedStatus.PurchaseRequired => "Требуется закупка",
        ProductionNeedStatus.Ordered => "Заказано",
        ProductionNeedStatus.InTransit => "В пути",
        ProductionNeedStatus.Arrived => "Поступило",
        _ => "Готово к производству",
    };

    public static string Label(ProductionNeedPriority priority) => priority switch
    {
        ProductionNeedPriority.Critical => "срочно",
        ProductionNeedPriority.High => "высокий",
        ProductionNeedPriority.Normal => "обычный",
        _ => "—",
    };
}
