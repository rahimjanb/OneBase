namespace OneBase.Application.Abstractions;

/// <summary>
/// Блокировка диалога на время хода AI: один диалог в каждый момент ведёт один ход (ответ на сообщения кандидата, продолжение после
/// разбора резюме, возврат диалога от HR) — на любом сервере. Держится на своём соединении с базой, не в транзакции хода: модель думает
/// десятки секунд, а записи хода идут обычным порядком. Сервер упал посреди хода — соединение закрылось, блокировка снята сама.
/// </summary>
public interface IConversationLocks
{
    /// <summary>Взять сразу; занято — null (ход идёт — повторить позже).</summary>
    Task<IAsyncDisposable?> TryAcquireAsync(Guid conversationId, CancellationToken ct);

    /// <summary>Ждать до wait; не дождались — null.</summary>
    Task<IAsyncDisposable?> AcquireAsync(Guid conversationId, TimeSpan wait, CancellationToken ct);
}
