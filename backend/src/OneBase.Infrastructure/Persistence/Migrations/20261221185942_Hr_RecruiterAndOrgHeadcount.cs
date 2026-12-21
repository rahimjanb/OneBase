using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Hr_RecruiterAndOrgHeadcount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "Districts",
                schema: "recruitment",
                table: "Vacancies",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<decimal>(
                name: "SalaryFixed",
                schema: "recruitment",
                table: "Vacancies",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SalaryVariableMax",
                schema: "recruitment",
                table: "Vacancies",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalaryVariableNote",
                schema: "recruitment",
                table: "Vacancies",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrainingUrl",
                schema: "recruitment",
                table: "Vacancies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrainingMessage",
                schema: "recruitment",
                table: "Settings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TrainingSince",
                schema: "recruitment",
                table: "Settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrainingUrl",
                schema: "recruitment",
                table: "Settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FactUpdatedAt",
                schema: "hr",
                table: "OrgNodes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FactUpdatedById",
                schema: "hr",
                table: "OrgNodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SvrFilled",
                schema: "hr",
                table: "OrgNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SvrPlan",
                schema: "hr",
                table: "OrgNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ModeChangedAt",
                schema: "telegram",
                table: "Conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModeChangedById",
                schema: "telegram",
                table: "Conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModeReason",
                schema: "telegram",
                table: "Conversations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "District",
                schema: "recruitment",
                table: "Candidates",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NotesUpdatedAt",
                schema: "recruitment",
                table: "Candidates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "NotesUpdatedById",
                schema: "recruitment",
                table: "Candidates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SavedAt",
                schema: "recruitment",
                table: "Candidates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SavedById",
                schema: "recruitment",
                table: "Candidates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConversationModeChanges",
                schema: "telegram",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ToMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversationModeChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConversationModeChanges_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalSchema: "telegram",
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrainingDeliveries",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: true),
                    OutgoingMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    Error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingDeliveries_Applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "recruitment",
                        principalTable: "Applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrOrgNodes_SvrCounts",
                schema: "hr",
                table: "OrgNodes",
                sql: "\"SvrPlan\" >= 0 AND \"SvrFilled\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_SavedAt",
                schema: "recruitment",
                table: "Candidates",
                column: "SavedAt",
                filter: "\"SavedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ConversationModeChanges_ConversationId_At",
                schema: "telegram",
                table: "ConversationModeChanges",
                columns: new[] { "ConversationId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingDeliveries_ApplicationId",
                schema: "recruitment",
                table: "TrainingDeliveries",
                column: "ApplicationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingDeliveries_Status",
                schema: "recruitment",
                table: "TrainingDeliveries",
                column: "Status");

            // Численность СВР: у каждого региона оргструктуры один СВР по плану; факт — 1, если СВР указан в узле.
            migrationBuilder.Sql("""
                UPDATE hr."OrgNodes"
                SET "SvrPlan" = 1, "SvrFilled" = CASE WHEN "PersonName" IS NOT NULL THEN 1 ELSE 0 END
                WHERE "Kind" = 'region';
                """);

            // Диалоги, уже переданные людям, получают причину паузы: взял сотрудник — takeover; AI сам передал вопрос (открыто исключение) и после
            // этого никто из людей не писал — handoff (как раньше, вернётся к AI через час молчания HR); иначе — manual: пауза до «Передать AI».
            migrationBuilder.Sql("""
                UPDATE telegram."Conversations" c
                SET "ModeReason" = CASE
                        WHEN c."AssignedUserId" IS NOT NULL THEN 'takeover'
                        WHEN EXISTS (SELECT 1 FROM recruitment."Exceptions" e WHERE e."ConversationId" = c."Id" AND e."Status" = 'Open')
                             AND NOT EXISTS (SELECT 1 FROM telegram."ConversationMessages" m
                                             WHERE m."ConversationId" = c."Id" AND m."Direction" = 'Out' AND m."Author" IN ('user', 'phone')
                                               AND m."SentAt" >= (SELECT max(e2."CreatedAt") FROM recruitment."Exceptions" e2 WHERE e2."ConversationId" = c."Id"))
                             AND NOT EXISTS (SELECT 1 FROM telegram."OutgoingMessages" o
                                             WHERE o."ConversationId" = c."Id" AND o."Author" = 'user'
                                               AND o."CreatedAt" >= (SELECT max(e3."CreatedAt") FROM recruitment."Exceptions" e3 WHERE e3."ConversationId" = c."Id"))
                             THEN 'handoff'
                        ELSE 'manual' END,
                    "ModeChangedAt" = COALESCE(c."UpdatedAt", c."CreatedAt")
                WHERE c."Mode" = 'Manual' AND c."ModeReason" IS NULL;
                """);

            // Обучающие материалы уходят только стажёрам, ставшим стажёрами после миграции: прежним ссылка сама не отправляется.
            migrationBuilder.Sql("""
                UPDATE recruitment."Settings" SET "TrainingSince" = now() WHERE "TrainingSince" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConversationModeChanges",
                schema: "telegram");

            migrationBuilder.DropTable(
                name: "TrainingDeliveries",
                schema: "recruitment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrOrgNodes_SvrCounts",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_SavedAt",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "Districts",
                schema: "recruitment",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "SalaryFixed",
                schema: "recruitment",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "SalaryVariableMax",
                schema: "recruitment",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "SalaryVariableNote",
                schema: "recruitment",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "TrainingUrl",
                schema: "recruitment",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "TrainingMessage",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "TrainingSince",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "TrainingUrl",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "FactUpdatedAt",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "FactUpdatedById",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "SvrFilled",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "SvrPlan",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "ModeChangedAt",
                schema: "telegram",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "ModeChangedById",
                schema: "telegram",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "ModeReason",
                schema: "telegram",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "District",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "NotesUpdatedAt",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "NotesUpdatedById",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "SavedAt",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "SavedById",
                schema: "recruitment",
                table: "Candidates");
        }
    }
}
