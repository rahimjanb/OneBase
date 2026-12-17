using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production_OutputChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OutputChecks",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AppearanceOk = table.Column<bool>(type: "boolean", nullable: true),
                    AppearanceNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    WeightOk = table.Column<bool>(type: "boolean", nullable: true),
                    WeightValue = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    WeightNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    QualityOk = table.Column<bool>(type: "boolean", nullable: true),
                    QualityNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecipeOk = table.Column<bool>(type: "boolean", nullable: true),
                    RecipeNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    VolumeOk = table.Column<bool>(type: "boolean", nullable: true),
                    VolumeQty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    VolumeNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CheckedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionComment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestComment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionOutputChecks", x => x.Id);
                    table.CheckConstraint("CK_ProductionOutputChecks_Values", "\"Round\" >= 1 AND \"Quantity\" >= 0 AND (\"WeightValue\" IS NULL OR \"WeightValue\" > 0) AND (\"VolumeQty\" IS NULL OR \"VolumeQty\" >= 0)");
                    table.ForeignKey(
                        name: "FK_ProductionOutputChecks_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "production",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOutputChecks_Users_CheckedById",
                        column: x => x.CheckedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionOutputChecks_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionOutputChecks_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_CheckedById",
                schema: "production",
                table: "OutputChecks",
                column: "CheckedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_DecidedById",
                schema: "production",
                table: "OutputChecks",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_Number",
                schema: "production",
                table: "OutputChecks",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_OrderId_Round",
                schema: "production",
                table: "OutputChecks",
                columns: new[] { "OrderId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_RequestedById",
                schema: "production",
                table: "OutputChecks",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOutputChecks_Status",
                schema: "production",
                table: "OutputChecks",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutputChecks",
                schema: "production");
        }
    }
}
