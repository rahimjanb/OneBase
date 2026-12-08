using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OneBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Hr_OrgStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrgNodes",
                schema: "hr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Tag = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    PersonName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Meta = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Tone = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Positions = table.Column<int>(type: "integer", nullable: false),
                    Filled = table.Column<int>(type: "integer", nullable: false),
                    Vacancies = table.Column<int>(type: "integer", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrOrgNodes", x => x.Id);
                    table.CheckConstraint("CK_HrOrgNodes_Counts", "\"Positions\" >= 0 AND \"Filled\" >= 0 AND \"Vacancies\" >= 0");
                    table.ForeignKey(
                        name: "FK_HrOrgNodes_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_HrOrgNodes_HrEmployees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalSchema: "hr",
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_HrOrgNodes_Parent",
                        column: x => x.ParentId,
                        principalSchema: "hr",
                        principalTable: "OrgNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HrOrgNodes_ParentId_SortOrder",
                schema: "hr",
                table: "OrgNodes",
                columns: new[] { "ParentId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_OrgNodes_DepartmentId",
                schema: "hr",
                table: "OrgNodes",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_OrgNodes_EmployeeId",
                schema: "hr",
                table: "OrgNodes",
                column: "EmployeeId");

            // Стартовое штатное расписание — схема коммерческого блока на декабрь 2026 (данные HR, согласовано 07.12.2026). Свои ставки
            // каждого узла; итоги считает сервер: коммерческий директор 228 / 145 / 31, РОП 224 / 141 / 31. Дальше расписание ведёт HR.
            migrationBuilder.Sql(@"
INSERT INTO hr.""OrgNodes"" (""Id"", ""ParentId"", ""Kind"", ""Title"", ""Tag"", ""PersonName"", ""Meta"", ""Tone"", ""Positions"", ""Filled"", ""Vacancies"", ""SortOrder"", ""DepartmentId"", ""CreatedAt"") VALUES
('66edf542-12c3-5c09-878b-6e94b702ce3c', NULL, 'director', 'Финансовый директор', NULL, 'Аятулла', NULL, NULL, 0, 0, 0, 10, (SELECT ""Id"" FROM public.""Departments"" WHERE ""Code"" = 'finance'), now()),
('f79bacb7-ea38-5866-a513-d3f80c86ff2c', NULL, 'director', 'Директор маркетинга', NULL, 'Джафар', NULL, NULL, 0, 0, 0, 20, (SELECT ""Id"" FROM public.""Departments"" WHERE ""Code"" = 'marketing'), now()),
('828fed4d-d4aa-5633-bbeb-d5f06687d3b0', NULL, 'director', 'Коммерческий директор', NULL, 'Улугбек', 'Продажи · аналитика · экспорт', NULL, 0, 0, 0, 30, (SELECT ""Id"" FROM public.""Departments"" WHERE ""Code"" = 'sales'), now()),
('755dc5be-dae9-5358-966f-5d6d5d6fcdcd', NULL, 'director', 'Директор производства', NULL, 'Boburxon', NULL, NULL, 0, 0, 0, 40, (SELECT ""Id"" FROM public.""Departments"" WHERE ""Code"" = 'production'), now()),
('82989a96-4404-58f5-ad42-6f8d4a40a788', NULL, 'director', 'HR-директор', NULL, 'Муниса', NULL, NULL, 0, 0, 0, 50, (SELECT ""Id"" FROM public.""Departments"" WHERE ""Code"" = 'hr'), now()),
('6377abfd-6df8-59b7-ae2b-ae00325f0eeb', '828fed4d-d4aa-5633-bbeb-d5f06687d3b0', 'head', 'РОП · руководитель отдела продаж', NULL, 'Asomxonov Xafizulloh', 'сети, логистика, RITM', NULL, 1, 1, 0, 10, NULL, now()),
('5501fc9c-2a34-55c8-b184-3cca98fadbb5', '828fed4d-d4aa-5633-bbeb-d5f06687d3b0', 'role', 'Аналитик-сверщик', NULL, 'Санъат', 'Скрипт, оплаты, сверка', 'success', 1, 1, 0, 20, NULL, now()),
('1e79ae89-8e34-5896-960c-4da2c61b66f4', '828fed4d-d4aa-5633-bbeb-d5f06687d3b0', 'head', 'РОП экспорта', NULL, 'Нигматилла', 'Экспортные продажи', 'violet', 1, 1, 0, 30, NULL, now()),
('80068aab-c4c6-5a99-a820-6a45701466d4', '1e79ae89-8e34-5896-960c-4da2c61b66f4', 'role', 'Менеджер экспорта', NULL, 'Камрон', NULL, 'violet', 1, 1, 0, 10, NULL, now()),
('f9c7e668-1ed2-57d7-bfc2-f6ba74a78b11', '1e79ae89-8e34-5896-960c-4da2c61b66f4', 'role', 'Менеджер экспорта', NULL, 'Абдурахмон', NULL, 'violet', 1, 1, 0, 20, NULL, now()),
('0300c686-23d9-548d-a68d-7018ca24d4cc', '6377abfd-6df8-59b7-ae2b-ae00325f0eeb', 'pm', 'PM 1', 'PM1', 'Аваз', 'Ташкент · Ташобласть · Сырдарья', NULL, 1, 1, 0, 10, NULL, now()),
('7fdd7d3e-e9c1-5873-a1f9-5685e6cde82a', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Ташкент город', NULL, 'Мухлиса Мирзахматова', NULL, NULL, 27, 14, 4, 10, NULL, now()),
('bd1a8022-398d-515a-8094-c6347de33586', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Чирчик', NULL, NULL, NULL, NULL, 8, 0, 6, 20, NULL, now()),
('fd8a0844-c7eb-5d46-8d7d-657a7b6d8090', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Кибрай', NULL, NULL, NULL, NULL, 1, 1, 0, 30, NULL, now()),
('d34b1ea3-41f8-5f99-9fd9-f7045198987e', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Алмалык · Ахангаран · Ангрен', NULL, NULL, NULL, NULL, 7, 2, 3, 40, NULL, now()),
('26b264a1-2620-5bd1-bc99-46bcff268661', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Пискент · Бука · Нурафшон', NULL, NULL, NULL, NULL, 4, 1, 2, 50, NULL, now()),
('33db257e-26d0-589b-9ec3-479afca0b98c', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Бекабад · Зафар · Ширин', NULL, NULL, NULL, NULL, 4, 3, 1, 60, NULL, now()),
('03060e13-288a-5900-9f6f-69fc45bd7adb', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Янгиюль · Зангиота · Назарбек · Килес', NULL, NULL, NULL, NULL, 13, 0, 6, 70, NULL, now()),
('353d3929-8b79-5827-aafe-5734e5c54062', '0300c686-23d9-548d-a68d-7018ca24d4cc', 'region', 'Сырдарья', NULL, 'Комил Рўзибоев', NULL, NULL, 4, 4, 0, 80, NULL, now()),
('4ced1017-3184-5b58-8a9a-eda53dac3b55', '6377abfd-6df8-59b7-ae2b-ae00325f0eeb', 'pm', 'PM 2', 'PM2', 'Бунёд', 'Долина', NULL, 1, 1, 0, 20, NULL, now()),
('469421b1-6110-5043-9a79-d7606bf973f0', '4ced1017-3184-5b58-8a9a-eda53dac3b55', 'region', 'Коканд', NULL, 'Илёсхон Собиров', NULL, NULL, 11, 7, 1, 10, NULL, now()),
('257aeb23-2278-5e8b-b5c5-5f4e4f6b5c3b', '4ced1017-3184-5b58-8a9a-eda53dac3b55', 'region', 'Фергана · Маргилан', NULL, 'Абдуллох Мадаминов', NULL, NULL, 11, 7, 0, 20, NULL, now()),
('b75a3551-c787-5b77-b8d9-4c694e0edb83', '4ced1017-3184-5b58-8a9a-eda53dac3b55', 'region', 'Наманган', NULL, 'Дмитрий Семикин', NULL, NULL, 11, 9, 0, 30, NULL, now()),
('caa4a0c6-4dc3-55e1-ab85-9f8824a65108', '4ced1017-3184-5b58-8a9a-eda53dac3b55', 'region', 'Андижан', NULL, 'Мухторов Фарохиддин', NULL, NULL, 7, 7, 0, 40, NULL, now()),
('a56ada18-1549-5fda-969e-5f2b8de3fcb3', '6377abfd-6df8-59b7-ae2b-ae00325f0eeb', 'pm', 'PM 3', 'PM3', NULL, 'Юг', NULL, 1, 1, 0, 30, NULL, now()),
('848607f3-1cd7-5049-bee9-98c4a95e8998', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Термез', NULL, NULL, NULL, NULL, 13, 9, 2, 10, NULL, now()),
('3bb12a91-3c4b-50f4-87cf-7d75d7767ff1', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Денау', NULL, 'Дилноза Хайдарова', NULL, NULL, 9, 7, 0, 20, NULL, now()),
('d7a59c4d-b342-55e0-aa87-15c5882a7653', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Карши', NULL, 'Ахрор Назаров', NULL, NULL, 8, 6, 0, 30, NULL, now()),
('39f3b9e9-fed6-5b52-9121-5e010beea651', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Шахрисабз', NULL, 'Жавохир Худойбердиев', NULL, NULL, 7, 5, 0, 40, NULL, now()),
('0a90d9f5-a401-5111-9c8f-b68578e18f7e', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Самарканд', NULL, 'Улугбек (Азам), Фарход (Алам)', NULL, NULL, 18, 14, 0, 50, NULL, now()),
('5d0dc822-3b7d-57d9-bde0-8f2b13ff609a', 'a56ada18-1549-5fda-969e-5f2b8de3fcb3', 'region', 'Джизак', NULL, 'Shahina Super', NULL, NULL, 6, 6, 0, 60, NULL, now()),
('3728dc5a-79cd-58b3-a8f0-e8730498d280', '6377abfd-6df8-59b7-ae2b-ae00325f0eeb', 'pm', 'PM 4', 'PM4', 'Дилшод Нурметов', 'Запад', NULL, 1, 1, 0, 40, NULL, now()),
('302ae2d1-bbea-5710-9f4d-81143bd2969b', '3728dc5a-79cd-58b3-a8f0-e8730498d280', 'region', 'Нукус', NULL, 'Жавлон Жалгасов', NULL, NULL, 9, 5, 2, 10, NULL, now()),
('6fc2f8fb-a420-556e-96da-45e736244e5f', '3728dc5a-79cd-58b3-a8f0-e8730498d280', 'region', 'Хорезм', NULL, 'Аброр Бекбергенов', NULL, NULL, 12, 9, 0, 20, NULL, now()),
('4c1edb05-0f72-5f31-b05b-849795e5def1', '3728dc5a-79cd-58b3-a8f0-e8730498d280', 'region', 'Бухара', NULL, 'Нозим Камолов', NULL, NULL, 12, 9, 0, 30, NULL, now()),
('9c7c3f91-b18f-5af4-985e-f50451574406', '3728dc5a-79cd-58b3-a8f0-e8730498d280', 'region', 'Навои', NULL, 'Шахзод Кувондиков', NULL, NULL, 10, 8, 0, 40, NULL, now()),
('d297d984-958c-5f95-81fd-613462b6336b', '6377abfd-6df8-59b7-ae2b-ae00325f0eeb', 'group', 'Сети и операции', NULL, NULL, 'Прямое подчинение РОП', 'warning', 0, 0, 0, 50, NULL, now()),
('6530dba8-28f6-52f6-857c-bc07a8f03e91', 'd297d984-958c-5f95-81fd-613462b6336b', 'role', 'КАМ — сети', NULL, NULL, 'Корзинка, Макро, Хавас', 'warning', 1, 1, 0, 10, NULL, now()),
('c13f8917-16d4-5571-b039-0e1a26f0aa77', '6530dba8-28f6-52f6-857c-bc07a8f03e91', 'role', 'Мерчендайзеры', NULL, NULL, NULL, 'warning', 4, 0, 4, 10, NULL, now()),
('40ec6dcf-2268-589d-94ca-ce4c9b77940d', 'd297d984-958c-5f95-81fd-613462b6336b', 'role', 'Логист-байер', NULL, 'Озод', 'Отгрузка, первичка', 'success', 1, 1, 0, 20, NULL, now()),
('aafda246-43f8-5650-a8f6-19ecb791f022', 'd297d984-958c-5f95-81fd-613462b6336b', 'role', 'Администратор RITM', NULL, 'Акбар', 'Операторы, акции', 'success', 1, 1, 0, 30, NULL, now());
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrgNodes",
                schema: "hr");
        }
    }
}
