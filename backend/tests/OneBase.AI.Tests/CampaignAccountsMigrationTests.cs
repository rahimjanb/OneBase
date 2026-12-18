using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Миграция Telegram_CampaignAccounts на настоящем PostgreSQL: у прежних строк получателей аккаунт отправки — аккаунт их рассылки, у
/// рассылок дополнительных аккаунтов нет (всё как было); один чат теперь может быть в рассылке с каждого аккаунта. Откат убирает строки
/// дополнительных аккаунтов и возвращает прежний ключ «рассылка × чат».
/// </summary>
public class CampaignAccountsMigrationTests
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

    [PostgresFact]
    public async Task Existing_recipients_get_the_campaign_account_and_rollback_restores_the_old_key()
    {
        var admin = Environment.GetEnvironmentVariable(DataManagerDb.Variable)!;
        var database = $"onebase_tgcamp_{Guid.NewGuid():N}"[..28];
        await ExecAsync(admin, $"CREATE DATABASE \"{database}\"");
        var connection = new NpgsqlConnectionStringBuilder(admin) { Database = database }.ConnectionString;
        var options = new DbContextOptionsBuilder<OneBaseDbContext>().UseNpgsql(connection).Options;
        try
        {
            var (first, second, campaign, user) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            string before;
            await using (var db = new OneBaseDbContext(options))
            {
                var all = db.Database.GetMigrations().ToList();
                var mine = all.Single(m => m.EndsWith("_Telegram_CampaignAccounts", StringComparison.Ordinal));
                before = all[all.IndexOf(mine) - 1];
                await db.GetService<IMigrator>().MigrateAsync(before);

                // Прежняя рассылка с одного аккаунта: два получателя (один уже отправлен). SQL — по схеме до миграции.
                await ExecAsync(connection, $"""
                    INSERT INTO telegram."Accounts" ("Id", "Name", "Status", "CreatedById", "CreatedAt")
                    VALUES ('{first}', 'Продажи', 'Connected', '{user}', now()), ('{second}', 'Продажи 2', 'Connected', '{user}', now());
                    INSERT INTO telegram."Campaigns" ("Id", "AccountId", "Name", "Status", "Formatted", "TimeZone", "DelaySeconds", "CreatedById", "CreatedAt")
                    VALUES ('{campaign}', '{first}', 'Акция', 'Sending', false, 'Asia/Tashkent', 5, '{user}', now());
                    INSERT INTO telegram."CampaignRecipients" ("Id", "CampaignId", "ChatId", "PeerId", "Title", "Type", "Status", "Attempts", "CreatedAt")
                    VALUES ('{Guid.NewGuid()}', '{campaign}', '{Guid.NewGuid()}', 5001, 'Иван', 'Private', 'Sent', 1, now()),
                           ('{Guid.NewGuid()}', '{campaign}', '{Guid.NewGuid()}', 5002, 'Дилер', 'Private', 'Pending', 0, now());
                    """);

                await db.GetService<IMigrator>().MigrateAsync();
            }

            // Аккаунт отправки — аккаунт рассылки; дополнительных аккаунтов нет; строки и статусы на месте.
            Assert.Equal(2L, await ScalarAsync(connection, $"""SELECT count(*) FROM telegram."CampaignRecipients" WHERE "AccountId" = '{first}'"""));
            Assert.Equal("Pending,Sent", await ScalarAsync(connection, """SELECT string_agg("Status", ',' ORDER BY "Status") FROM telegram."CampaignRecipients" """));
            Assert.Equal(0, await ScalarAsync(connection, $"""SELECT cardinality("ExtraAccountIds") FROM telegram."Campaigns" WHERE "Id" = '{campaign}'"""));

            // Тот же чат со второго аккаунта — можно; второй раз с того же аккаунта — нет (ключ рассылка × аккаунт × чат).
            var extra = $"""
                INSERT INTO telegram."CampaignRecipients" ("Id", "CampaignId", "AccountId", "ChatId", "PeerId", "Title", "Type", "Status", "Attempts", "CreatedAt")
                VALUES ('{Guid.NewGuid()}', '{campaign}', '{second}', '{Guid.NewGuid()}', 5001, 'Иван', 'Private', 'Pending', 0, now())
                """;
            await ExecAsync(connection, extra);
            await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, extra));
            // Аккаунт отправки должен существовать.
            await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
                INSERT INTO telegram."CampaignRecipients" ("Id", "CampaignId", "AccountId", "ChatId", "PeerId", "Title", "Type", "Status", "Attempts", "CreatedAt")
                VALUES ('{Guid.NewGuid()}', '{campaign}', '{Guid.NewGuid()}', '{Guid.NewGuid()}', 5003, 'Ольга', 'Private', 'Pending', 0, now())
                """));

            // Откат: строки второго аккаунта убраны (прежний ключ — один чат в рассылке), строки основного — на месте.
            await using (var db = new OneBaseDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync(before);
            }

            Assert.Equal(2L, await ScalarAsync(connection, """SELECT count(*) FROM telegram."CampaignRecipients" """));
            Assert.Equal(0L, await ScalarAsync(connection, """
                SELECT count(*) FROM information_schema.columns
                WHERE table_schema = 'telegram' AND ((table_name = 'CampaignRecipients' AND column_name = 'AccountId') OR (table_name = 'Campaigns' AND column_name = 'ExtraAccountIds'))
                """));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecAsync(admin, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
        }
    }
}
