using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Recruitment_AiRecruiterQualification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AvatarCheckedAt",
                schema: "recruitment",
                table: "Candidates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AvatarKey",
                schema: "recruitment",
                table: "Candidates",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AvatarPhotoId",
                schema: "recruitment",
                table: "Candidates",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AvatarUpdatedAt",
                schema: "recruitment",
                table: "Candidates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DialogResume",
                schema: "recruitment",
                table: "Candidates",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DialogResumeAt",
                schema: "recruitment",
                table: "Candidates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CandidateFacts",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MessageId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateFacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateFacts_Applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "recruitment",
                        principalTable: "Applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CandidateFacts_Candidates_CandidateId",
                        column: x => x.CandidateId,
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DialogStates",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    FocusVacancyId = table.Column<Guid>(type: "uuid", nullable: true),
                    FocusApplicationId = table.Column<Guid>(type: "uuid", nullable: true),
                    SessionStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SessionKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    GapDays = table.Column<int>(type: "integer", nullable: false),
                    LastInboundAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    GreetedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    AskedTimeApplicationId = table.Column<Guid>(type: "uuid", nullable: true),
                    AskedTimeAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DialogStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DialogStates_Candidates_CandidateId",
                        column: x => x.CandidateId,
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VoiceMessages",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationMessageId = table.Column<long>(type: "bigint", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeerId = table.Column<long>(type: "bigint", nullable: false),
                    TelegramMessageId = table.Column<int>(type: "integer", nullable: false),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: true),
                    MimeType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Transcript = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AutoReply = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoiceMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VoiceMessages_Candidates_CandidateId",
                        column: x => x.CandidateId,
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateFacts_ApplicationId_Key",
                schema: "recruitment",
                table: "CandidateFacts",
                columns: new[] { "ApplicationId", "Key" },
                unique: true,
                filter: "\"ApplicationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateFacts_CandidateId_Key",
                schema: "recruitment",
                table: "CandidateFacts",
                columns: new[] { "CandidateId", "Key" },
                unique: true,
                filter: "\"ApplicationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DialogStates_CandidateId",
                schema: "recruitment",
                table: "DialogStates",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_DialogStates_ConversationId",
                schema: "recruitment",
                table: "DialogStates",
                column: "ConversationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoiceMessages_AccountId_PeerId_TelegramMessageId",
                schema: "recruitment",
                table: "VoiceMessages",
                columns: new[] { "AccountId", "PeerId", "TelegramMessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoiceMessages_CandidateId",
                schema: "recruitment",
                table: "VoiceMessages",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_VoiceMessages_ConversationMessageId",
                schema: "recruitment",
                table: "VoiceMessages",
                column: "ConversationMessageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CandidateFacts",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "DialogStates",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "VoiceMessages",
                schema: "recruitment");

            migrationBuilder.DropColumn(
                name: "AvatarCheckedAt",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "AvatarKey",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "AvatarPhotoId",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "AvatarUpdatedAt",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "DialogResume",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "DialogResumeAt",
                schema: "recruitment",
                table: "Candidates");
        }
    }
}
