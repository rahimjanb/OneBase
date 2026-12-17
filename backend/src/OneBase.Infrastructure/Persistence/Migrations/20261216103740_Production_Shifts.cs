using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production_Shifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "FirstShiftStart",
                schema: "production",
                table: "Workshops",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShiftHours",
                schema: "production",
                table: "Workshops",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndsAt",
                schema: "production",
                table: "Shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NoDowntime",
                schema: "production",
                table: "Shifts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OpenedAt",
                schema: "production",
                table: "Shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OpenedById",
                schema: "production",
                table: "Shifts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Report",
                schema: "production",
                table: "Shifts",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartsAt",
                schema: "production",
                table: "Shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WasteKg",
                schema: "production",
                table: "Shifts",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShiftCrew",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Position = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Attendance = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VerifixDay = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ReplacesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Auto = table.Column<bool>(type: "boolean", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OverlapReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OverlapApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    AddedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionShiftCrew", x => x.Id);
                    table.CheckConstraint("CK_ProductionShiftCrew_Person", "\"EmployeeId\" IS NOT NULL OR \"UserId\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_ProductionShiftCrew_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalSchema: "hr",
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionShiftCrew_ShiftCrew_ReplacesId",
                        column: x => x.ReplacesId,
                        principalSchema: "production",
                        principalTable: "ShiftCrew",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionShiftCrew_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalSchema: "production",
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionShiftCrew_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ShiftDowntimes",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionShiftDowntimes", x => x.Id);
                    table.CheckConstraint("CK_ProductionShiftDowntimes_Minutes", "\"Minutes\" BETWEEN 1 AND 1440");
                    table.ForeignKey(
                        name: "FK_ProductionShiftDowntimes_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalSchema: "production",
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductionWorkshops_ShiftHours",
                schema: "production",
                table: "Workshops",
                sql: "\"ShiftHours\" IS NULL OR \"ShiftHours\" BETWEEN 1 AND 24");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShifts_Opened_Slot",
                schema: "production",
                table: "Shifts",
                columns: new[] { "OrderId", "ShiftDate", "ShiftNo" },
                unique: true,
                filter: "\"OpenedAt\" IS NOT NULL AND \"Kind\" = 'Regular' AND \"Status\" IN ('Draft', 'Closed', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShifts_StartsAt_EndsAt",
                schema: "production",
                table: "Shifts",
                columns: new[] { "StartsAt", "EndsAt" },
                filter: "\"StartsAt\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductionShifts_Waste",
                schema: "production",
                table: "Shifts",
                sql: "\"WasteKg\" IS NULL OR \"WasteKg\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductionShifts_Window",
                schema: "production",
                table: "Shifts",
                sql: "\"StartsAt\" IS NULL OR \"EndsAt\" IS NULL OR \"EndsAt\" > \"StartsAt\"");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftCrew_EmployeeId",
                schema: "production",
                table: "ShiftCrew",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftCrew_ReplacesId",
                schema: "production",
                table: "ShiftCrew",
                column: "ReplacesId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftCrew_ShiftId_EmployeeId",
                schema: "production",
                table: "ShiftCrew",
                columns: new[] { "ShiftId", "EmployeeId" },
                unique: true,
                filter: "\"EmployeeId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftCrew_ShiftId_UserId",
                schema: "production",
                table: "ShiftCrew",
                columns: new[] { "ShiftId", "UserId" },
                unique: true,
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftCrew_UserId",
                schema: "production",
                table: "ShiftCrew",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionShiftDowntimes_ShiftId",
                schema: "production",
                table: "ShiftDowntimes",
                column: "ShiftId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftCrew",
                schema: "production");

            migrationBuilder.DropTable(
                name: "ShiftDowntimes",
                schema: "production");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductionWorkshops_ShiftHours",
                schema: "production",
                table: "Workshops");

            migrationBuilder.DropIndex(
                name: "IX_ProductionShifts_Opened_Slot",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_ProductionShifts_StartsAt_EndsAt",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductionShifts_Waste",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductionShifts_Window",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "FirstShiftStart",
                schema: "production",
                table: "Workshops");

            migrationBuilder.DropColumn(
                name: "ShiftHours",
                schema: "production",
                table: "Workshops");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "NoDowntime",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "OpenedAt",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "OpenedById",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "Report",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "StartsAt",
                schema: "production",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "WasteKg",
                schema: "production",
                table: "Shifts");
        }
    }
}
