using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Sales_DealerSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DealerSchedules",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Counterparty = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Slots = table.Column<List<int>>(type: "integer[]", nullable: false),
                    TruckMinKg = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    TruckMaxKg = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    Car = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DealerSchedules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DealerSchedules_Counterparty",
                schema: "sales",
                table: "DealerSchedules",
                column: "Counterparty",
                unique: true);

            // График «Полевого контроля» от 25.11.2026 (build_dealer_schedule.py, цикл с 23.11.2026): дилер → контрагент первички (регион, прямой
            // клиент или склад «AAA»), дни 4-недельного цикла Пн–Сб и машина из журнала логистики. Дальше график ведут в «Первичка → График отгрузок».
            migrationBuilder.Sql("""
                INSERT INTO sales."DealerSchedules" ("Id", "Name", "Counterparty", "Slots", "TruckMinKg", "TruckMaxKg", "Car", "IsActive", "SortOrder", "UpdatedAt")
                VALUES
                (gen_random_uuid(), 'Азизбек Хоразм', 'Хоразм', ARRAY[2,5,8,11,14,17,20,23]::integer[], NULL, NULL, 'Исузу 9 т', true, 0, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Актам Шахрисабз', 'Шахрисабз', ARRAY[0,3,6,9,12,15,18,21]::integer[], NULL, NULL, 'Исузу 5 т', true, 1, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Александр Шахар', 'Ташкент', ARRAY[1,4,7,10,13,16,19,22]::integer[], NULL, NULL, NULL, true, 2, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Алламберди ААА', 'AAA', ARRAY[1,7,13,19]::integer[], NULL, NULL, NULL, true, 3, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Афзал Бекобод', 'Бекобод', ARRAY[1,7,13,19]::integer[], NULL, NULL, NULL, true, 4, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Бахтиёр Наманган', 'Наманган', ARRAY[2,8,14,20]::integer[], NULL, NULL, 'Исузу 5 т', true, 5, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Бобур Самарканд', 'Самарканд', ARRAY[1,3,5,7,9,11,13,15,17,19,21,23]::integer[], NULL, NULL, 'Исузу 9 т', true, 6, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Жасур Карши', 'Карши', ARRAY[3,9,15,21]::integer[], NULL, NULL, 'Исузу 9 т', true, 7, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Жахонгир Жиззах', 'Жиззах', ARRAY[2,8,14,20]::integer[], NULL, NULL, 'Исузу 5 т', true, 8, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Исомиддин Андижон', 'Андижон', ARRAY[0,6,12,18]::integer[], NULL, NULL, 'Исузу 5 т', true, 9, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Кахрамон Кукон', 'Коканд', ARRAY[2,5,8,11,14,17,20,23]::integer[], NULL, NULL, 'Исузу 5 т', true, 10, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Кибрай Шухрат', 'Кибрай', ARRAY[1,4,7,10,13,16,19,22]::integer[], NULL, NULL, NULL, true, 11, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Мехриддин Бухоро', 'Бухоро', ARRAY[0,6,12,18]::integer[], NULL, NULL, 'Исузу 9 т', true, 12, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Мурод бозор/Д63', 'Мурод бозор/Д63', ARRAY[0,2,4,6,8,10,12,14,16,18,20,22]::integer[], NULL, NULL, NULL, true, 13, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Муса Нукус', 'Нукус', ARRAY[3,15]::integer[], NULL, NULL, 'Исузу 13 т', true, 14, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Мухайё Пискент', 'Пскент', ARRAY[1,7,13,19]::integer[], NULL, NULL, NULL, true, 15, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Низомиддин', 'Низомиддин', ARRAY[1,7,13,19]::integer[], NULL, NULL, NULL, true, 16, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Нурулло Фаргона', 'Фаргона', ARRAY[1,4,7,10,13,16,19,22]::integer[], NULL, NULL, 'Исузу 5 т', true, 17, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Саша Навоий', 'Навои', ARRAY[0,6,12,18]::integer[], NULL, NULL, 'Исузу 9 т', true, 18, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Сирдарё', 'Сырдарья', ARRAY[2,8,14,20]::integer[], NULL, NULL, 'Исузу 5 т', true, 19, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Сохиб Термиз', 'Термез', ARRAY[4,10,16,22]::integer[], NULL, NULL, 'Исузу 13 т', true, 20, '2026-11-25T00:00:00+05:00'),
                (gen_random_uuid(), 'Хабиб Денов', 'Денов', ARRAY[5,11,17,23]::integer[], NULL, NULL, 'Исузу 8.2 т', true, 21, '2026-11-25T00:00:00+05:00')
                ON CONFLICT ("Counterparty") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DealerSchedules",
                schema: "sales");
        }
    }
}
