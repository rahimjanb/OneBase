using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OneBase.Application.Sales.WorkTime;

namespace OneBase.Infrastructure.Sales;

/// <summary>
/// Уведомления рабочего времени ТП (SalesWorkTimeNotifier) — раз в 2 минуты: напоминания ТП перед началом и окончанием смены, руководителям —
/// «не начал день» и «ранний уход». Повторов нет: отправленное отмечено в sales.WorkNotices. Выключается Sales:WorkTime:Notifications = false.
/// </summary>
internal sealed class SalesWorkTimeWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<SalesWorkTimeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Sales:WorkTime:Notifications", true))
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(90), stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var result = await scope.ServiceProvider.GetRequiredService<SalesWorkTimeNotifier>().RunAsync(stoppingToken);
                    if (result.StartReminders + result.EndReminders + result.NotStarted + result.EarlyLeave > 0)
                    {
                        logger.LogInformation("Рабочее время ТП: напоминаний о начале {Start}, об окончании {End}; руководителям «не начал» {Late}, «ранний уход» {Early}",
                            result.StartReminders, result.EndReminders, result.NotStarted, result.EarlyLeave);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Рабочее время ТП: уведомления не отправлены");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
