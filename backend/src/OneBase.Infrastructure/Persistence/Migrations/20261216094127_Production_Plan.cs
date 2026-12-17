using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production_Plan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DayPlanId",
                schema: "production",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WeekPlans",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RevisesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionWeekPlans", x => x.Id);
                    table.CheckConstraint("CK_ProductionWeekPlans_Monday", "EXTRACT(ISODOW FROM \"WeekStart\") = 1");
                    table.CheckConstraint("CK_ProductionWeekPlans_VersionNo", "\"VersionNo\" > 0");
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlans_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlans_Users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlans_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlans_WeekPlans_RevisesId",
                        column: x => x.RevisesId,
                        principalSchema: "production",
                        principalTable: "WeekPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Workshops",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    WorkDays = table.Column<int>(type: "integer", nullable: false),
                    ShiftsPerDay = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionWorkshops", x => x.Id);
                    table.CheckConstraint("CK_ProductionWorkshops_ShiftsPerDay", "\"ShiftsPerDay\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_ProductionWorkshops_WorkDays", "\"WorkDays\" BETWEEN 1 AND 127");
                    table.ForeignKey(
                        name: "FK_ProductionWorkshops_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanProposals",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LineKey = table.Column<Guid>(type: "uuid", nullable: true),
                    DayKey = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: true),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    PreviousQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    RecipeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeciderId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionComment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionPlanProposals", x => x.Id);
                    table.CheckConstraint("CK_ProductionPlanProposals_Quantity", "\"Quantity\" IS NULL OR \"Quantity\" >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionPlanProposals_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionPlanProposals_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "production",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionPlanProposals_Users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionPlanProposals_Users_DeciderId",
                        column: x => x.DeciderId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionPlanProposals_WeekPlans_PlanId",
                        column: x => x.PlanId,
                        principalSchema: "production",
                        principalTable: "WeekPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WeekPlanLines",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    RecipeCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecipeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: true),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionWeekPlanLines", x => x.Id);
                    table.CheckConstraint("CK_ProductionWeekPlanLines_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlanLines_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "production",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlanLines_Users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionWeekPlanLines_WeekPlans_PlanId",
                        column: x => x.PlanId,
                        principalSchema: "production",
                        principalTable: "WeekPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorkshopMembers",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkshopId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionWorkshopMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductionWorkshopMembers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionWorkshopMembers_Workshops_WorkshopId",
                        column: x => x.WorkshopId,
                        principalSchema: "production",
                        principalTable: "Workshops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DayPlans",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    LineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RecipeCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    RecipeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionDayPlans", x => x.Id);
                    table.CheckConstraint("CK_ProductionDayPlans_Product", "(\"LineId\" IS NULL) = (\"RecipeId\" IS NOT NULL)");
                    table.CheckConstraint("CK_ProductionDayPlans_Quantity", "\"Quantity\" >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionDayPlans_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "production",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionDayPlans_WeekPlanLines_LineId",
                        column: x => x.LineId,
                        principalSchema: "production",
                        principalTable: "WeekPlanLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionDayPlans_WeekPlans_PlanId",
                        column: x => x.PlanId,
                        principalSchema: "production",
                        principalTable: "WeekPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DayPlanShifts",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DayPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftNo = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionDayPlanShifts", x => x.Id);
                    table.CheckConstraint("CK_ProductionDayPlanShifts_Quantity", "\"Quantity\" >= 0");
                    table.CheckConstraint("CK_ProductionDayPlanShifts_ShiftNo", "\"ShiftNo\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_ProductionDayPlanShifts_DayPlans_DayPlanId",
                        column: x => x.DayPlanId,
                        principalSchema: "production",
                        principalTable: "DayPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_DayPlanId",
                schema: "production",
                table: "Orders",
                column: "DayPlanId",
                unique: true,
                filter: "\"DayPlanId\" IS NOT NULL AND \"Status\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionDayPlans_LineId",
                schema: "production",
                table: "DayPlans",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionDayPlans_PlanId_Key",
                schema: "production",
                table: "DayPlans",
                columns: new[] { "PlanId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionDayPlans_PlanId_LineId_Date",
                schema: "production",
                table: "DayPlans",
                columns: new[] { "PlanId", "LineId", "Date" },
                unique: true,
                filter: "\"LineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionDayPlans_RecipeId",
                schema: "production",
                table: "DayPlans",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionDayPlanShifts_DayPlanId_ShiftNo",
                schema: "production",
                table: "DayPlanShifts",
                columns: new[] { "DayPlanId", "ShiftNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanProposals_AuthorId",
                schema: "production",
                table: "PlanProposals",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_PlanProposals_DeciderId",
                schema: "production",
                table: "PlanProposals",
                column: "DeciderId");

            migrationBuilder.CreateIndex(
                name: "IX_PlanProposals_RecipeId",
                schema: "production",
                table: "PlanProposals",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanProposals_DepartmentId_WeekStart_Status",
                schema: "production",
                table: "PlanProposals",
                columns: new[] { "DepartmentId", "WeekStart", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanProposals_PlanId",
                schema: "production",
                table: "PlanProposals",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlanLines_PlanId_Key",
                schema: "production",
                table: "WeekPlanLines",
                columns: new[] { "PlanId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlanLines_PlanId_RecipeCode",
                schema: "production",
                table: "WeekPlanLines",
                columns: new[] { "PlanId", "RecipeCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlanLines_RecipeId",
                schema: "production",
                table: "WeekPlanLines",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_WeekPlanLines_ResponsibleId",
                schema: "production",
                table: "WeekPlanLines",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlans_DepartmentId_WeekStart_VersionNo",
                schema: "production",
                table: "WeekPlans",
                columns: new[] { "DepartmentId", "WeekStart", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlans_Number_VersionNo",
                schema: "production",
                table: "WeekPlans",
                columns: new[] { "Number", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlans_OneApproved",
                schema: "production",
                table: "WeekPlans",
                columns: new[] { "DepartmentId", "WeekStart" },
                unique: true,
                filter: "\"Status\" = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlans_OneDraft",
                schema: "production",
                table: "WeekPlans",
                columns: new[] { "DepartmentId", "WeekStart" },
                unique: true,
                filter: "\"Status\" = 'Draft'");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWeekPlans_WeekStart_Status",
                schema: "production",
                table: "WeekPlans",
                columns: new[] { "WeekStart", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WeekPlans_ApprovedById",
                schema: "production",
                table: "WeekPlans",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_WeekPlans_CreatedById",
                schema: "production",
                table: "WeekPlans",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_WeekPlans_RevisesId",
                schema: "production",
                table: "WeekPlans",
                column: "RevisesId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWorkshopMembers_UserId",
                schema: "production",
                table: "WorkshopMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWorkshopMembers_WorkshopId_UserId_Role",
                schema: "production",
                table: "WorkshopMembers",
                columns: new[] { "WorkshopId", "UserId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionWorkshops_DepartmentId",
                schema: "production",
                table: "Workshops",
                column: "DepartmentId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionOrders_DayPlans_DayPlanId",
                schema: "production",
                table: "Orders",
                column: "DayPlanId",
                principalSchema: "production",
                principalTable: "DayPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProductionOrders_DayPlans_DayPlanId",
                schema: "production",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "DayPlanShifts",
                schema: "production");

            migrationBuilder.DropTable(
                name: "PlanProposals",
                schema: "production");

            migrationBuilder.DropTable(
                name: "WorkshopMembers",
                schema: "production");

            migrationBuilder.DropTable(
                name: "DayPlans",
                schema: "production");

            migrationBuilder.DropTable(
                name: "Workshops",
                schema: "production");

            migrationBuilder.DropTable(
                name: "WeekPlanLines",
                schema: "production");

            migrationBuilder.DropTable(
                name: "WeekPlans",
                schema: "production");

            migrationBuilder.DropIndex(
                name: "IX_ProductionOrders_DayPlanId",
                schema: "production",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DayPlanId",
                schema: "production",
                table: "Orders");
        }
    }
}
