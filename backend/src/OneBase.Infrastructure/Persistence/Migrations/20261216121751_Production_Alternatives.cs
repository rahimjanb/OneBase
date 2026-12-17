using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production_Alternatives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SubstituteForItemId",
                schema: "production",
                table: "OrderLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RecipeAlternatives",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipeCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MainItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    AltItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UnitFactor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    MaxPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MaxQty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    Limits = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Conditions = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionRecipeAlternatives", x => x.Id);
                    table.CheckConstraint("CK_ProductionRecipeAlternatives_Values", "\"Factor\" > 0 AND \"UnitFactor\" > 0 AND \"MaxPercent\" > 0 AND \"MaxPercent\" <= 100 AND (\"MaxQty\" IS NULL OR \"MaxQty\" > 0) AND \"MainItemId\" <> \"AltItemId\"");
                    table.ForeignKey(
                        name: "FK_ProductionRecipeAlternatives_Items_AltItemId",
                        column: x => x.AltItemId,
                        principalSchema: "procurement",
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionRecipeAlternatives_Items_MainItemId",
                        column: x => x.MainItemId,
                        principalSchema: "procurement",
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionRecipeAlternatives_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionRecipeAlternatives_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Substitutions",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    AlternativeId = table.Column<Guid>(type: "uuid", nullable: false),
                    MainItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    AltItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    MainQty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AltQty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    MainAvailable = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AltAvailable = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionComment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ClientKey = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionSubstitutions", x => x.Id);
                    table.CheckConstraint("CK_ProductionSubstitutions_Values", "\"MainQty\" > 0 AND \"AltQty\" > 0 AND \"Factor\" > 0");
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_Items_AltItemId",
                        column: x => x.AltItemId,
                        principalSchema: "procurement",
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_Items_MainItemId",
                        column: x => x.MainItemId,
                        principalSchema: "procurement",
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "production",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_RecipeAlternatives_AlternativeId",
                        column: x => x.AlternativeId,
                        principalSchema: "production",
                        principalTable: "RecipeAlternatives",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProductionSubstitutions_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrderLines_SubstituteForItemId",
                schema: "production",
                table: "OrderLines",
                column: "SubstituteForItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecipeAlternatives_AltItemId",
                schema: "production",
                table: "RecipeAlternatives",
                column: "AltItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecipeAlternatives_Code_Main_Alt",
                schema: "production",
                table: "RecipeAlternatives",
                columns: new[] { "RecipeCode", "MainItemId", "AltItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecipeAlternatives_MainItemId",
                schema: "production",
                table: "RecipeAlternatives",
                column: "MainItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAlternatives_CreatedById",
                schema: "production",
                table: "RecipeAlternatives",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAlternatives_UpdatedById",
                schema: "production",
                table: "RecipeAlternatives",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_AlternativeId",
                schema: "production",
                table: "Substitutions",
                column: "AlternativeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_AltItemId",
                schema: "production",
                table: "Substitutions",
                column: "AltItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_DecidedById",
                schema: "production",
                table: "Substitutions",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_MainItemId",
                schema: "production",
                table: "Substitutions",
                column: "MainItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_OrderId_Status",
                schema: "production",
                table: "Substitutions",
                columns: new[] { "OrderId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_RequestedById",
                schema: "production",
                table: "Substitutions",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionSubstitutions_RequestedById_ClientKey",
                schema: "production",
                table: "Substitutions",
                columns: new[] { "RequestedById", "ClientKey" },
                unique: true,
                filter: "\"ClientKey\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionOrderLines_Items_SubstituteForItemId",
                schema: "production",
                table: "OrderLines",
                column: "SubstituteForItemId",
                principalSchema: "procurement",
                principalTable: "Items",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProductionOrderLines_Items_SubstituteForItemId",
                schema: "production",
                table: "OrderLines");

            migrationBuilder.DropTable(
                name: "Substitutions",
                schema: "production");

            migrationBuilder.DropTable(
                name: "RecipeAlternatives",
                schema: "production");

            migrationBuilder.DropIndex(
                name: "IX_ProductionOrderLines_SubstituteForItemId",
                schema: "production",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "SubstituteForItemId",
                schema: "production",
                table: "OrderLines");
        }
    }
}
