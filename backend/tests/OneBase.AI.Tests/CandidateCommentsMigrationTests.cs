using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Миграция Recruitment_CandidateComments на настоящем PostgreSQL: у прежних комментариев доски подбора кандидат — кандидат их заявки (лента
/// у человека), комментарий без заявки после миграции возможен; данные не теряются. Откат убирает только комментарии без заявки.
/// </summary>
public class CandidateCommentsMigrationTests
{
    private static async Task<object?> ScalarAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        return await new NpgsqlCommand(sql, c).ExecuteScalarAsync();
    }

    private static async Task ExecAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await new NpgsqlCommand(sql, c).ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Строка по схеме до миграции: заданные значения + заглушки для остальных обязательных колонок без значения по умолчанию. Внешние ключи не
    /// проверяются (session_replication_role = replica) — вакансия, отдел и автор для проверки миграции не нужны.
    /// </summary>
    private static async Task InsertAsync(string connection, string table, IReadOnlyDictionary<string, string> values)
    {
        var columns = new List<(string Name, string Type)>();
        await using (var c = new NpgsqlConnection(connection))
        {
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                SELECT column_name, data_type FROM information_schema.columns
                WHERE table_schema = 'recruitment' AND table_name = @t AND is_nullable = 'NO' AND column_default IS NULL AND is_identity = 'NO'
                """, c);
            cmd.Parameters.AddWithValue("t", table);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        var all = values.ToDictionary(v => v.Key, v => v.Value);
        foreach (var (name, type) in columns.Where(c => !all.ContainsKey(c.Name)))
        {
            all[name] = type switch
            {
                "uuid" => $"'{Guid.NewGuid()}'",
                "boolean" => "false",
                "integer" or "bigint" or "smallint" or "numeric" or "double precision" or "real" => "0",
                "timestamp with time zone" or "timestamp without time zone" => "now()",
                "date" => "current_date",
                "jsonb" or "json" => "'{}'",
                "ARRAY" => "'{}'",
                _ => "'x'",
            };
        }

        await ExecAsync(connection, $"""
            SET session_replication_role = replica;
            INSERT INTO recruitment."{table}" ({string.Join(", ", all.Keys.Select(k => $"\"{k}\""))}) VALUES ({string.Join(", ", all.Values)});
            """);
    }

    [PostgresFact]
    public async Task Board_comments_get_their_candidate_and_rollback_removes_only_comments_without_an_application()
    {
        var admin = Environment.GetEnvironmentVariable(DataManagerDb.Variable)!;
        var database = $"onebase_cmts_{Guid.NewGuid():N}"[..28];
        await ExecAsync(admin, $"CREATE DATABASE \"{database}\"");
        var connection = new NpgsqlConnectionStringBuilder(admin) { Database = database }.ConnectionString;
        var options = new DbContextOptionsBuilder<OneBaseDbContext>().UseNpgsql(connection).Options;
        try
        {
            var (candidate, application, comment) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            string before;
            await using (var db = new OneBaseDbContext(options))
            {
                var all = db.Database.GetMigrations().ToList();
                var mine = all.Single(m => m.EndsWith("_Recruitment_CandidateComments", StringComparison.Ordinal));
                before = all[all.IndexOf(mine) - 1];
                await db.GetService<IMigrator>().MigrateAsync(before);

                // До миграции: кандидат, его заявка и комментарий HR к заявке (по прежней схеме — без кандидата).
                await InsertAsync(connection, "Candidates", new Dictionary<string, string> { ["Id"] = $"'{candidate}'", ["FullName"] = "'Камола Юсупова'" });
                await InsertAsync(connection, "Applications", new Dictionary<string, string> { ["Id"] = $"'{application}'", ["CandidateId"] = $"'{candidate}'" });
                await InsertAsync(connection, "ApplicationComments", new Dictionary<string, string>
                {
                    ["Id"] = $"'{comment}'", ["ApplicationId"] = $"'{application}'", ["Text"] = "'Сильная в переговорах'",
                });

                await db.GetService<IMigrator>().MigrateAsync();
            }

            // Комментарий на месте и теперь в ленте кандидата своей заявки.
            Assert.Equal(candidate, await ScalarAsync(connection, $"""SELECT "CandidateId" FROM recruitment."ApplicationComments" WHERE "Id" = '{comment}'"""));
            Assert.Equal("Сильная в переговорах", await ScalarAsync(connection, $"""SELECT "Text" FROM recruitment."ApplicationComments" WHERE "Id" = '{comment}'"""));

            // Комментарий к кандидату без заявки — можно; без кандидата — нельзя.
            await ExecAsync(connection, $"""
                INSERT INTO recruitment."ApplicationComments" ("Id", "CandidateId", "AuthorId", "Text", "CreatedAt")
                VALUES ('{Guid.NewGuid()}', '{candidate}', '{Guid.NewGuid()}', 'Перезвонить в январе', now())
                """);
            await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
                INSERT INTO recruitment."ApplicationComments" ("Id", "AuthorId", "Text", "CreatedAt") VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}', 'чей?', now())
                """));

            // Откат: прежняя схема хранит только комментарии к заявке — комментарий к заявке остаётся.
            await using (var db = new OneBaseDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync(before);
            }

            Assert.Equal(1L, await ScalarAsync(connection, """SELECT count(*) FROM recruitment."ApplicationComments" """));
            Assert.Equal(application, await ScalarAsync(connection, """SELECT "ApplicationId" FROM recruitment."ApplicationComments" """));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecAsync(admin, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
        }
    }
}
