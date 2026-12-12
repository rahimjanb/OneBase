using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Recruitment_OfficeLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OfficeAddress",
                schema: "recruitment",
                table: "Settings",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "OfficeLatitude",
                schema: "recruitment",
                table: "Settings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "OfficeLongitude",
                schema: "recruitment",
                table: "Settings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OfficeMapUrl",
                schema: "recruitment",
                table: "Settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationAddress",
                schema: "telegram",
                table: "OutgoingMessages",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LocationLatitude",
                schema: "telegram",
                table: "OutgoingMessages",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LocationLongitude",
                schema: "telegram",
                table: "OutgoingMessages",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationTitle",
                schema: "telegram",
                table: "OutgoingMessages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                schema: "recruitment",
                table: "InterviewSettings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                schema: "recruitment",
                table: "InterviewSettings",
                type: "double precision",
                nullable: true);

            // Офис компании — ул. Олтинсой, 72 (Алмазарский район): адрес, ссылка Яндекс Карт и точка на карте из неё (41.361023, 69.239582).
            // Только то, что ещё не задано: настройки, которые HR уже ввёл, не трогаем.
            migrationBuilder.Sql(@"UPDATE recruitment.""Settings"" SET ""OfficeAddress"" = 'г. Ташкент, Алмазарский район, ул. Олтинсой, 72' WHERE ""OfficeAddress"" IS NULL;");
            migrationBuilder.Sql(@"UPDATE recruitment.""Settings"" SET ""OfficeMapUrl"" = 'https://yandex.uz/maps/-/CXTeYDKN' WHERE ""OfficeMapUrl"" IS NULL;");
            migrationBuilder.Sql(@"UPDATE recruitment.""Settings"" SET ""OfficeLatitude"" = 41.361023, ""OfficeLongitude"" = 69.239582 WHERE ""OfficeLatitude"" IS NULL AND ""OfficeLongitude"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OfficeAddress",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "OfficeLatitude",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "OfficeLongitude",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "OfficeMapUrl",
                schema: "recruitment",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "LocationAddress",
                schema: "telegram",
                table: "OutgoingMessages");

            migrationBuilder.DropColumn(
                name: "LocationLatitude",
                schema: "telegram",
                table: "OutgoingMessages");

            migrationBuilder.DropColumn(
                name: "LocationLongitude",
                schema: "telegram",
                table: "OutgoingMessages");

            migrationBuilder.DropColumn(
                name: "LocationTitle",
                schema: "telegram",
                table: "OutgoingMessages");

            migrationBuilder.DropColumn(
                name: "Latitude",
                schema: "recruitment",
                table: "InterviewSettings");

            migrationBuilder.DropColumn(
                name: "Longitude",
                schema: "recruitment",
                table: "InterviewSettings");
        }
    }
}
