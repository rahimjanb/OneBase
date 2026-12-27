using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Recruitment_CandidateComments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ApplicationId",
                schema: "recruitment",
                table: "ApplicationComments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            // Лента комментариев — у кандидата: колонка сначала необязательная, существующим комментариям (все — с доски подбора, к заявке)
            // проставляется кандидат их заявки, затем колонка становится обязательной. Данные не удаляются.
            migrationBuilder.AddColumn<Guid>(
                name: "CandidateId",
                schema: "recruitment",
                table: "ApplicationComments",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE recruitment."ApplicationComments" AS c
                SET "CandidateId" = a."CandidateId"
                FROM recruitment."Applications" AS a
                WHERE a."Id" = c."ApplicationId" AND c."CandidateId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "CandidateId",
                schema: "recruitment",
                table: "ApplicationComments",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationComments_CandidateId_CreatedAt",
                schema: "recruitment",
                table: "ApplicationComments",
                columns: new[] { "CandidateId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_ApplicationComments_Candidates_CandidateId",
                schema: "recruitment",
                table: "ApplicationComments",
                column: "CandidateId",
                principalSchema: "recruitment",
                principalTable: "Candidates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ApplicationComments_Candidates_CandidateId",
                schema: "recruitment",
                table: "ApplicationComments");

            migrationBuilder.DropIndex(
                name: "IX_ApplicationComments_CandidateId_CreatedAt",
                schema: "recruitment",
                table: "ApplicationComments");

            // Откат: у прежней схемы комментарий есть только у заявки — комментарии к кандидату без заявки в ней не помещаются.
            migrationBuilder.Sql("""DELETE FROM recruitment."ApplicationComments" WHERE "ApplicationId" IS NULL;""");

            migrationBuilder.DropColumn(
                name: "CandidateId",
                schema: "recruitment",
                table: "ApplicationComments");

            migrationBuilder.AlterColumn<Guid>(
                name: "ApplicationId",
                schema: "recruitment",
                table: "ApplicationComments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
