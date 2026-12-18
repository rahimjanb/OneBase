using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Domain.Telegram;

namespace OneBase.Infrastructure.Telegram.Reports;

/// <summary>
/// Через какие аккаунты Telegram и в какие чаты уходят отчёты получателя. Чат принадлежит аккаунту (личный чат или группа в его диалогах), поэтому
/// с другого аккаунта отчёт уходит в его чат с тем же PeerId — тем же человеком или группой. Аккаунт, у которого такого чата нет, в этот чат не
/// пишет (причина — в Missing): добавить аккаунт в группу или написать человеку с этого аккаунта и обновить чаты.
/// </summary>
public static class ReportAccounts
{
    /// <summary>Аккаунты получателя: отмеченные галочками «Отправлять через», без отметок — основной аккаунт автоотчётов (main).</summary>
    public static IReadOnlyList<Guid> Of(TelegramReportSubscription s, Guid? main) => Of(s.AccountIds, main);

    public static IReadOnlyList<Guid> Of(IReadOnlyCollection<Guid> chosen, Guid? main) =>
        chosen.Count > 0 ? chosen.Distinct().ToList() : main is { } m ? [m] : [];

    /// <summary>
    /// Куда уходят отчёты: для каждого аккаунта — по чату на каждого человека или группу из выбранных чатов (по PeerId, без повторов); чего
    /// аккаунт не видит — в Missing. Порядок — аккаунты по порядку, внутри — выбранные чаты по порядку.
    /// </summary>
    public static async Task<ReportTargets> TargetsAsync(IAppDbContext db, IReadOnlyList<Guid> accounts, IReadOnlyList<TelegramChat> chosen, CancellationToken ct)
    {
        var peers = chosen.Select(c => c.PeerId).Distinct().ToArray();
        var known = accounts.Count == 0 || peers.Length == 0
            ? []
            : await db.TelegramChats.AsNoTracking().Where(c => accounts.Contains(c.AccountId) && peers.Contains(c.PeerId)).ToListAsync(ct);
        return Targets(accounts, chosen, known);
    }

    /// <summary>То же по уже загруженным чатам аккаунтов (known — чаты аккаунтов с PeerId выбранных).</summary>
    public static ReportTargets Targets(IReadOnlyList<Guid> accounts, IReadOnlyList<TelegramChat> chosen, IEnumerable<TelegramChat> known)
    {
        var byKey = known.Concat(chosen).GroupBy(c => (c.AccountId, c.PeerId)).ToDictionary(g => g.Key, g => g.First());
        var targets = new List<ReportTarget>();
        var missing = new List<ReportTarget>();
        foreach (var account in accounts)
        {
            foreach (var chat in chosen.DistinctBy(c => c.PeerId))
            {
                if (byKey.TryGetValue((account, chat.PeerId), out var own))
                {
                    targets.Add(new ReportTarget(account, own, chat));
                }
                else
                {
                    missing.Add(new ReportTarget(account, null, chat));
                }
            }
        }

        return new ReportTargets(targets, missing);
    }

    /// <summary>Причина «аккаунт не видит чат» — для журнала, проверки получателя и строки «Требуют внимания».</summary>
    public static string Unseen(string account, string chat) =>
        $"Аккаунт «{account}» не видит чат «{chat}» — добавьте аккаунт в группу или напишите человеку с этого аккаунта и обновите чаты.";
}

/// <summary>Чат отправки: аккаунт, его чат (null — аккаунт этот чат не видит) и выбранный у получателя чат, по которому он найден.</summary>
public sealed record ReportTarget(Guid Account, TelegramChat? Chat, TelegramChat Chosen);

/// <summary>Куда уходят отчёты получателя (Targets) и какие пары «аккаунт — чат» недоступны (Missing).</summary>
public sealed record ReportTargets(IReadOnlyList<ReportTarget> Targets, IReadOnlyList<ReportTarget> Missing);
