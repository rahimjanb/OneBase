using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production_Waste : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WasteCategories",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkshopId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Norm = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionWasteCategories", x => x.Id);
                    table.CheckConstraint("CK_ProductionWasteCategories_Norm", "\"Norm\" >= 0 AND (\"Basis\" <> 'Percent' OR \"Norm\" <= 100)");
                    table.ForeignKey(
                        name: "FK_ProductionWasteCategories_Users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionWasteCategories_Workshops_WorkshopId",
                        column: x => x.WorkshopId,
                        principalSchema: "production",
                        principalTable: "Workshops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShiftWastes",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Norm = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AllowedQty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    Exceeded = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionShiftWastes", x => x.Id);
                    table.CheckConstraint("CK_ProductionShiftWastes_Values", "\"Quantity\" >= 0 AND \"Norm\" >= 0 AND (\"AllowedQty\" IS NULL OR \"AllowedQty\" >= 0)");
                    table.ForeignKey(
                        name: "FK_ProductionShiftWastes_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalSchema: "production",
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionShiftWastes_Users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionShiftWastes_Users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionShiftWastes_WasteCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "production",
                        principalTable: "WasteCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftWastes_CategoryId",
                schema: "production",
                table: "ShiftWastes",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftWastes_RecordedById",
                schema: "production",
                table: "ShiftWastes",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftWastes_ResponsibleId",
                schema: "production",
                table: "ShiftWastes",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftWastes_ShiftId_CategoryId",
                schema: "production",
                table: "ShiftWastes",
                columns: new[] { "ShiftId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWasteCategories_ResponsibleId",
                schema: "production",
                table: "WasteCategories",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWasteCategories_WorkshopId_Name",
                schema: "production",
                table: "WasteCategories",
                columns: new[] { "WorkshopId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftWastes",
                schema: "production");

            migrationBuilder.DropTable(
                name: "WasteCategories",
                schema: "production");
        }
    }
}
