using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Telegram_CampaignAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Рассылка с нескольких аккаунтов: дополнительные аккаунты у рассылки, аккаунт отправки у каждой строки получателя; один чат —
            // один раз с каждого аккаунта. Данные не удаляются: прежние рассылки — без дополнительных аккаунтов, их строки уходят (ушли)
            // с аккаунта рассылки, как и было.
            migrationBuilder.DropIndex(
                name: "IX_CampaignRecipients_CampaignId_PeerId",
                schema: "telegram",
                table: "CampaignRecipients");

            migrationBuilder.AddColumn<List<Guid>>(
                name: "ExtraAccountIds",
                schema: "telegram",
                table: "Campaigns",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<Guid>(
                name: "AccountId",
                schema: "telegram",
                table: "CampaignRecipients",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Прежние строки получателей — аккаунт их рассылки. Значение по умолчанию (пустой ID) нужно только на этот шаг: дальше аккаунт
            // строки задаёт OneBase, и строка без него не запишется.
            migrationBuilder.Sql("""
                UPDATE telegram."CampaignRecipients" AS r
                SET "AccountId" = c."AccountId"
                FROM telegram."Campaigns" AS c
                WHERE c."Id" = r."CampaignId";

                ALTER TABLE telegram."CampaignRecipients" ALTER COLUMN "AccountId" DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_AccountId",
                schema: "telegram",
                table: "CampaignRecipients",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_CampaignId_AccountId_PeerId",
                schema: "telegram",
                table: "CampaignRecipients",
                columns: new[] { "CampaignId", "AccountId", "PeerId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CampaignRecipients_Accounts_AccountId",
                schema: "telegram",
                table: "CampaignRecipients",
                column: "AccountId",
                principalSchema: "telegram",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CampaignRecipients_Accounts_AccountId",
                schema: "telegram",
                table: "CampaignRecipients");

            migrationBuilder.DropIndex(
                name: "IX_CampaignRecipients_AccountId",
                schema: "telegram",
                table: "CampaignRecipients");

            migrationBuilder.DropIndex(
                name: "IX_CampaignRecipients_CampaignId_AccountId_PeerId",
                schema: "telegram",
                table: "CampaignRecipients");

            // Прежний ключ — один чат в рассылке: строки дополнительных аккаунтов убираются, строки аккаунта рассылки остаются.
            migrationBuilder.Sql("""
                DELETE FROM telegram."CampaignRecipients" AS r
                USING telegram."Campaigns" AS c
                WHERE c."Id" = r."CampaignId" AND r."AccountId" <> c."AccountId";
                """);

            migrationBuilder.DropColumn(
                name: "ExtraAccountIds",
                schema: "telegram",
                table: "Campaigns");

            migrationBuilder.DropColumn(
                name: "AccountId",
                schema: "telegram",
                table: "CampaignRecipients");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignRecipients_CampaignId_PeerId",
                schema: "telegram",
                table: "CampaignRecipients",
                columns: new[] { "CampaignId", "PeerId" },
                unique: true);
        }
    }
}
