using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Sales_SupervisorTeam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Команда СВР (ТП, отмеченные в окне пользователя). Существующие охваты — пустая команда: все ТП регионов, как было.
            migrationBuilder.AddColumn<List<long>>(
                name: "TeamAgentIds",
                schema: "sales",
                table: "UserScopes",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'::bigint[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TeamAgentIds",
                schema: "sales",
                table: "UserScopes");
        }
    }
}
