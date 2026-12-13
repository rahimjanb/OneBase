using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Npgsql;
using OneBase.Application.Abstractions;

namespace OneBase.Infrastructure.Recruitment;

/// <summary>
/// Блокировка диалога — сессионная advisory-блокировка PostgreSQL на отдельном соединении (pg_try_advisory_lock с двумя ключами:
/// пространство «ход AI» и 32 бита от ID диалога — не пересекается с блокировками одним 64-битным ключом). Снимается при освобождении или
/// закрытии соединения (сервер упал — снята сама).
/// </summary>
internal sealed class ConversationLocks(IConfiguration config) : IConversationLocks
{
    /// <summary>Пространство ключей «ход AI в диалоге» (первый ключ пары).</summary>
    internal const int Space = 0x48524154; // "HRAT"

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(400);

    internal static int Key(Guid conversationId) => BitConverter.ToInt32(SHA256.HashData(conversationId.ToByteArray()), 0);

    public Task<IAsyncDisposable?> TryAcquireAsync(Guid conversationId, CancellationToken ct) => AcquireAsync(conversationId, TimeSpan.Zero, ct);

    public async Task<IAsyncDisposable?> AcquireAsync(Guid conversationId, TimeSpan wait, CancellationToken ct)
    {
        // Без пула: соединение из пула вернулось бы в пул с блокировкой (сброс сессии там — только при следующей выдаче).
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres")) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            var until = DateTimeOffset.UtcNow + wait;
            while (true)
            {
                await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@space, @key)", connection))
                {
                    cmd.Parameters.AddWithValue("space", Space);
                    cmd.Parameters.AddWithValue("key", Key(conversationId));
                    if (await cmd.ExecuteScalarAsync(ct) is true)
                    {
                        return new Held(connection, Key(conversationId));
                    }
                }

                if (DateTimeOffset.UtcNow + Step > until)
                {
                    await connection.DisposeAsync();
                    return null;
                }

                await Task.Delay(Step, ct);
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Held(NpgsqlConnection connection, int key) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@space, @key)", connection);
                cmd.Parameters.AddWithValue("space", Space);
                cmd.Parameters.AddWithValue("key", key);
                await cmd.ExecuteScalarAsync();
            }
            catch (NpgsqlException)
            {
                // соединение уже закрыто — блокировка снята вместе с ним
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
