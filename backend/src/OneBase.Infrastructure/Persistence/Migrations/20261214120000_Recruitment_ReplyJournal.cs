using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Журнал ответов AI-рекрутера: этап диалога после ответа (Phase), причина решения (Reason) и данные, на которых основан ответ (Basis).
    /// Только добавляет столбцы (пустые у старых записей).
    /// </summary>
    [DbContext(typeof(OneBaseDbContext))]
    [Migration("20261214120000_Recruitment_ReplyJournal")]
    public partial class Recruitment_ReplyJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Basis",
                schema: "ai",
                table: "DialogAgentReplies",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phase",
                schema: "ai",
                table: "DialogAgentReplies",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "ai",
                table: "DialogAgentReplies",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Basis", schema: "ai", table: "DialogAgentReplies");
            migrationBuilder.DropColumn(name: "Phase", schema: "ai", table: "DialogAgentReplies");
            migrationBuilder.DropColumn(name: "Reason", schema: "ai", table: "DialogAgentReplies");
        }
    }
}
