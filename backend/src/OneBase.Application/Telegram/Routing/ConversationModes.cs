using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Domain.Telegram;

namespace OneBase.Application.Telegram.Routing;

/// <summary>
/// Единственная точка смены режима диалога (AI ↔ человек): режим, причина, кто и когда — в строке диалога и в журнале
/// <see cref="TelegramConversationModeChange"/>. Правила:
/// <list type="bullet">
/// <item>пауза, которую держит человек (написал, взял диалог, запрет связи — <see cref="TelegramConversationModeReasons.Holds"/>), не
///   сменяется передачей AI → HR: передача не «ослабляет» паузу до часового возврата;</item>
/// <item>переход только из ожидаемого режима (<c>onlyFrom</c>) — гонка с другим переключением не затирает его;</item>
/// <item>то же состояние с той же причиной — ничего не пишется.</item>
/// </list>
/// </summary>
public static class ConversationModes
{
    /// <summary>Сменить режим; true — сменился (или сменилась причина).</summary>
    public static async Task<bool> SetAsync(IAppDbContext db, Guid conversationId, TelegramConversationMode to, string reason, Guid? actorId,
        DateTimeOffset now, CancellationToken ct, TelegramConversationMode? onlyFrom = null, string? note = null, bool clearAssignee = false)
    {
        var current = await db.TelegramConversations.AsNoTracking().Where(c => c.Id == conversationId)
            .Select(c => new { c.Mode, c.ModeReason }).FirstOrDefaultAsync(ct);
        if (current is null || onlyFrom is { } from && current.Mode != from || !Changes(current.Mode, current.ModeReason, to, reason))
        {
            return false;
        }

        var query = db.TelegramConversations.Where(c => c.Id == conversationId && c.Mode == current.Mode
                                                        && (c.ModeReason == current.ModeReason || c.ModeReason == null && current.ModeReason == null));
        var updated = clearAssignee
            ? await query.ExecuteUpdateAsync(u => u.SetProperty(c => c.Mode, to).SetProperty(c => c.ModeReason, reason).SetProperty(c => c.ModeChangedAt, now)
                .SetProperty(c => c.ModeChangedById, actorId).SetProperty(c => c.UpdatedAt, now).SetProperty(c => c.AssignedUserId, (Guid?)null), ct)
            : await query.ExecuteUpdateAsync(u => u.SetProperty(c => c.Mode, to).SetProperty(c => c.ModeReason, reason).SetProperty(c => c.ModeChangedAt, now)
                .SetProperty(c => c.ModeChangedById, actorId).SetProperty(c => c.UpdatedAt, now), ct);
        if (updated == 0)
        {
            return false; // режим успели сменить — их переключение важнее
        }

        db.TelegramConversationModeChanges.Add(Entry(conversationId, current.Mode, to, reason, actorId, now, note));
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Та же смена для уже загруженной (отслеживаемой) строки: поля и запись журнала сохранит вызывающий.</summary>
    public static bool Apply(IAppDbContext db, TelegramConversation conversation, TelegramConversationMode to, string reason, Guid? actorId, DateTimeOffset now,
        string? note = null)
    {
        if (!Changes(conversation.Mode, conversation.ModeReason, to, reason))
        {
            return false;
        }

        db.TelegramConversationModeChanges.Add(Entry(conversation.Id, conversation.Mode, to, reason, actorId, now, note));
        conversation.Mode = to;
        conversation.ModeReason = reason;
        conversation.ModeChangedAt = now;
        conversation.ModeChangedById = actorId;
        return true;
    }

    /// <summary>
    /// Меняет ли переход что-то: другой режим — да; тот же — только другой причиной, и передача AI (<c>handoff</c>) не заменяет паузу,
    /// которую держит человек.
    /// </summary>
    public static bool Changes(TelegramConversationMode mode, string? reason, TelegramConversationMode to, string toReason)
    {
        if (mode != to)
        {
            return true;
        }

        if (reason == toReason || to == TelegramConversationMode.Manual && TelegramConversationModeReasons.ByHuman(reason) && TelegramConversationModeReasons.ByHuman(toReason))
        {
            return false; // человек уже ведёт диалог — его следующее сообщение режим не меняет
        }

        return !(to == TelegramConversationMode.Manual && toReason == TelegramConversationModeReasons.Handoff && TelegramConversationModeReasons.Holds(reason));
    }

    private static TelegramConversationModeChange Entry(Guid conversationId, TelegramConversationMode from, TelegramConversationMode to, string reason, Guid? actorId,
        DateTimeOffset now, string? note) => new()
    {
        ConversationId = conversationId,
        FromMode = from,
        ToMode = to,
        Reason = reason,
        ActorId = actorId,
        At = now,
        Note = note is { Length: > 500 } ? note[..500] : note,
    };
}
