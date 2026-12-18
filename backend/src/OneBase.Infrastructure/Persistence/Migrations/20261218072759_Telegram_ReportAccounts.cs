using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Telegram_ReportAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // «Отправлять через» у получателя автоотчётов. Существующие получатели — пусто: основной аккаунт автоотчётов, как было.
            migrationBuilder.AddColumn<List<Guid>>(
                name: "AccountIds",
                schema: "telegram",
                table: "ReportSubscriptions",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccountIds",
                schema: "telegram",
                table: "ReportSubscriptions");
        }
    }
}
