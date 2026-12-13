using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Sales_LedgerProductWeight : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Kg",
                schema: "sales",
                table: "DealerLedger",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductCode",
                schema: "sales",
                table: "DealerLedger",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductName",
                schema: "sales",
                table: "DealerLedger",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SaleType",
                schema: "sales",
                table: "DealerLedger",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kg",
                schema: "sales",
                table: "DealerLedger");

            migrationBuilder.DropColumn(
                name: "ProductCode",
                schema: "sales",
                table: "DealerLedger");

            migrationBuilder.DropColumn(
                name: "ProductName",
                schema: "sales",
                table: "DealerLedger");

            migrationBuilder.DropColumn(
                name: "SaleType",
                schema: "sales",
                table: "DealerLedger");
        }
    }
}
