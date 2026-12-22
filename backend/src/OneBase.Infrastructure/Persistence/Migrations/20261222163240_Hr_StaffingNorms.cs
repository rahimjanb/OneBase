using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Hr_StaffingNorms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Dealer",
                schema: "hr",
                table: "OrgNodes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TpNorm",
                schema: "hr",
                table: "OrgNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TwizosNorm",
                schema: "hr",
                table: "OrgNodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "OrgNormChanges",
                schema: "hr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    From = table.Column<int>(type: "integer", nullable: false),
                    To = table.Column<int>(type: "integer", nullable: false),
                    ById = table.Column<Guid>(type: "uuid", nullable: true),
                    ByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrOrgNormChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HrOrgNormChanges_Region",
                        column: x => x.RegionId,
                        principalSchema: "hr",
                        principalTable: "OrgNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrgSlots",
                schema: "hr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PersonName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    LinkoUserId = table.Column<long>(type: "bigint", nullable: true),
                    Salary = table.Column<long>(type: "bigint", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsNew = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrOrgSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HrOrgSlots_Region",
                        column: x => x.RegionId,
                        principalSchema: "hr",
                        principalTable: "OrgNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrOrgNodes_Norms",
                schema: "hr",
                table: "OrgNodes",
                sql: "\"TpNorm\" >= 0 AND \"TwizosNorm\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_HrOrgNormChanges_At",
                schema: "hr",
                table: "OrgNormChanges",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_HrOrgNormChanges_RegionId_At",
                schema: "hr",
                table: "OrgNormChanges",
                columns: new[] { "RegionId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_HrOrgSlots_LinkoUserId",
                schema: "hr",
                table: "OrgSlots",
                column: "LinkoUserId");

            migrationBuilder.CreateIndex(
                name: "IX_HrOrgSlots_RegionId_Role_SortOrder",
                schema: "hr",
                table: "OrgSlots",
                columns: new[] { "RegionId", "Role", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "UX_HrOrgSlots_Code",
                schema: "hr",
                table: "OrgSlots",
                column: "Code",
                unique: true);

            // Нормативы, дилеры, ставки штатки и история норматива из артефакта «Полевой контроль» (см. Hr_StaffingNorms.Seed.cs).
            migrationBuilder.Sql(SeedSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrgNormChanges",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "OrgSlots",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrOrgNodes_Norms",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "Dealer",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "TpNorm",
                schema: "hr",
                table: "OrgNodes");

            migrationBuilder.DropColumn(
                name: "TwizosNorm",
                schema: "hr",
                table: "OrgNodes");
        }
    }
}
