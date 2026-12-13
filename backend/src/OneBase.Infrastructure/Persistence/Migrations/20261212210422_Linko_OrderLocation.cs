using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Linko_OrderLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // GPS телефона ТП при оформлении заказа (orders.location Linko) — для «Маршрута ТП». Необязательные колонки, существующие строки
            // не меняются: координаты прошлых заказов дозагружает синхронизация (шаг order_locations). IF NOT EXISTS — повтор безопасен.
            migrationBuilder.Sql("""ALTER TABLE linko."Orders" ADD COLUMN IF NOT EXISTS "Lat" double precision;""");
            migrationBuilder.Sql("""ALTER TABLE linko."Orders" ADD COLUMN IF NOT EXISTS "Lon" double precision;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Lat",
                schema: "linko",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Lon",
                schema: "linko",
                table: "Orders");
        }
    }
}
