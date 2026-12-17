using Microsoft.EntityFrameworkCore;
using OneBase.Domain.Hr;
using OneBase.Domain.Identity;
using OneBase.Domain.Procurement;
using OneBase.Domain.Production;

namespace OneBase.Infrastructure.Persistence;

/// <summary>
/// Схема "production": рецептуры (версии, этапы, виды брака, строки) и задания на выпуск (строки потребности и расхода, снимок расчёта). Сырьё — позиции склада снабжения
/// (procurement.Items), выдача и возврат — складские документы снабжения со ссылкой на задание.
/// </summary>
internal static class ProductionModel
{
    public const string Schema = "production";

    public static void Configure(ModelBuilder b)
    {
        b.Entity<ProductionRecipe>(e =>
        {
            e.ToTable("Recipes", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionRecipes_OutputQuantity", "\"OutputQuantity\" > 0");
                t.HasCheckConstraint("CK_ProductionRecipes_VersionNo", "\"VersionNo\" > 0");
                t.HasCheckConstraint("CK_ProductionRecipes_Batch",
                    "(\"BatchMinKg\" IS NULL OR \"BatchMinKg\" > 0) AND (\"BatchMaxKg\" IS NULL OR \"BatchMaxKg\" > 0) AND (\"BatchMinKg\" IS NULL OR \"BatchMaxKg\" IS NULL OR \"BatchMinKg\" <= \"BatchMaxKg\")");
                t.HasCheckConstraint("CK_ProductionRecipes_Packaging",
                    "(\"PieceKg\" IS NULL OR \"PieceKg\" > 0) AND (\"PackKg\" IS NULL OR \"PackKg\" > 0) AND (\"PacksPerBox\" IS NULL OR \"PacksPerBox\" > 0)");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipes");
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.OutputName).HasMaxLength(200);
            e.Property(x => x.OutputUnit).HasMaxLength(16);
            e.Property(x => x.OutputQuantity).HasPrecision(18, 3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.TechCardNo).HasMaxLength(32);
            e.Property(x => x.BatchMinKg).HasPrecision(18, 3);
            e.Property(x => x.BatchMaxKg).HasPrecision(18, 3);
            e.Property(x => x.PieceKg).HasPrecision(18, 6);
            e.Property(x => x.PackKg).HasPrecision(18, 6);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.Code, x.VersionNo }).IsUnique().HasDatabaseName("IX_ProductionRecipes_Code_VersionNo");
            // Одна действующая версия и одна неутверждённая (черновик или на утверждении) на код.
            e.HasIndex(x => x.Code).IsUnique().HasFilter("\"Status\" = 'Active'").HasDatabaseName("IX_ProductionRecipes_Code_Active");
            e.HasIndex(x => x.Code).IsUnique().HasFilter("\"Status\" IN ('Draft', 'PendingApproval')").HasDatabaseName("IX_ProductionRecipes_Code_Open");
            e.HasOne(x => x.ActivatedBy).WithMany().HasForeignKey(x => x.ActivatedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipes_Users_ActivatedById");
            e.HasOne(x => x.Technologist).WithMany().HasForeignKey(x => x.TechnologistId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipes_Users_TechnologistId");
            e.HasOne(x => x.SubmittedBy).WithMany().HasForeignKey(x => x.SubmittedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipes_Users_SubmittedById");
            e.HasMany(x => x.Stages).WithOne(x => x.Recipe).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeStages_Recipes_RecipeId");
            e.HasMany(x => x.DefectTypes).WithOne(x => x.Recipe).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionDefectTypes_Recipes_RecipeId");
            e.HasOne(x => x.OutputItem).WithMany().HasForeignKey(x => x.OutputItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipes_Items_OutputItemId");
            e.HasOne<OneBase.Domain.Procurement.ProcurementUnit>().WithMany().HasForeignKey(x => x.OutputUnit)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionRecipes_Units_OutputUnit");
            e.HasMany(x => x.Lines).WithOne(x => x.Recipe).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeLines_Recipes_RecipeId");
        });

        b.Entity<ProductionRecipeLine>(e =>
        {
            e.ToTable("RecipeLines", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionRecipeLines_Quantity", "\"Quantity\" > 0");
                t.HasCheckConstraint("CK_ProductionRecipeLines_LossPercent", "\"LossPercent\" >= 0 AND \"LossPercent\" <= 100");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeLines");
            e.Property(x => x.Quantity).HasPrecision(18, 6);
            e.Property(x => x.LossPercent).HasPrecision(5, 2);
            e.Property(x => x.Comment).HasMaxLength(500);
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(16).HasDefaultValue(ProductionLineBasis.Output);
            e.Property(x => x.GroupName).HasMaxLength(64);
            e.Property(x => x.UnitCode).HasMaxLength(16);
            e.Property(x => x.UnitKg).HasPrecision(18, 6);
            // Позиция — один раз на этап (у рецептуры без этапов — один раз): сахар может быть и в тесте, и в глазури.
            e.HasIndex(x => new { x.RecipeId, x.StageId, x.ItemId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("IX_ProductionRecipeLines_RecipeId_StageId_ItemId");
            e.HasIndex(x => x.ItemId).HasDatabaseName("IX_ProductionRecipeLines_ItemId");
            e.HasIndex(x => x.StageId).HasDatabaseName("IX_ProductionRecipeLines_StageId");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeLines_Items_ItemId");
            e.HasOne(x => x.Stage).WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeLines_Stages_StageId");
            e.HasOne<OneBase.Domain.Procurement.ProcurementUnit>().WithMany().HasForeignKey(x => x.UnitCode).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeLines_Units_UnitCode");
        });

        b.Entity<ProductionRecipeStage>(e =>
        {
            e.ToTable("RecipeStages", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionRecipeStages_StageNo", "\"StageNo\" > 0");
                t.HasCheckConstraint("CK_ProductionRecipeStages_Yield",
                    "\"YieldPercent\" > 0 AND (\"YieldMinPercent\" IS NULL OR \"YieldMinPercent\" <= \"YieldPercent\") AND (\"YieldMaxPercent\" IS NULL OR \"YieldMaxPercent\" >= \"YieldPercent\")");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeStages");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.DefectBase).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Area).HasMaxLength(100);
            e.Property(x => x.YieldPercent).HasPrecision(7, 3);
            e.Property(x => x.YieldMinPercent).HasPrecision(7, 3);
            e.Property(x => x.YieldMaxPercent).HasPrecision(7, 3);
            e.Property(x => x.MoistureNorm).HasPrecision(9, 3);
            e.Property(x => x.MoistureUnit).HasMaxLength(16);
            e.Property(x => x.MoistureTolerance).HasPrecision(9, 3);
            e.Property(x => x.Comment).HasMaxLength(500);
            e.HasIndex(x => new { x.RecipeId, x.StageNo }).IsUnique().HasDatabaseName("IX_ProductionRecipeStages_RecipeId_StageNo");
        });

        b.Entity<ProductionShift>(e =>
        {
            e.ToTable("Shifts", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionShifts_ShiftNo", "\"ShiftNo\" BETWEEN 1 AND 9");
                t.HasCheckConstraint("CK_ProductionShifts_Output",
                    "(\"GoodOutput\" IS NULL OR \"GoodOutput\" >= 0) AND (\"Packs\" IS NULL OR \"Packs\" >= 0) AND (\"Boxes\" IS NULL OR \"Boxes\" >= 0)");
                t.HasCheckConstraint("CK_ProductionShifts_Waste", "\"WasteKg\" IS NULL OR \"WasteKg\" >= 0");
                t.HasCheckConstraint("CK_ProductionShifts_Window", "\"StartsAt\" IS NULL OR \"EndsAt\" IS NULL OR \"EndsAt\" > \"StartsAt\"");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionShifts");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Line).HasMaxLength(100);
            e.Property(x => x.GoodOutput).HasPrecision(18, 3);
            e.Property(x => x.Packs).HasPrecision(18, 3);
            e.Property(x => x.Boxes).HasPrecision(18, 3);
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.WasteKg).HasPrecision(18, 3);
            e.Property(x => x.Report).HasColumnType("jsonb");
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.Number).IsUnique().HasDatabaseName("IX_ProductionShifts_Number");
            // Пересечения состава ищутся по времени смены.
            e.HasIndex(x => new { x.StartsAt, x.EndsAt }).HasFilter("\"StartsAt\" IS NOT NULL").HasDatabaseName("IX_ProductionShifts_StartsAt_EndsAt");
            e.HasIndex(x => new { x.OrderId, x.ShiftDate }).HasDatabaseName("IX_ProductionShifts_OrderId_ShiftDate");
            // Открытая с составом смена по заданию — одна на дату и номер смены (отменённая освобождает номер).
            e.HasIndex(x => new { x.OrderId, x.ShiftDate, x.ShiftNo }, "IX_ProductionShifts_Opened_Slot").IsUnique()
                .HasFilter("\"OpenedAt\" IS NOT NULL AND \"Kind\" = 'Regular' AND \"Status\" IN ('Draft', 'Closed', 'Approved')");
            e.HasIndex(x => new { x.Status, x.ShiftDate }).HasDatabaseName("IX_ProductionShifts_Status_ShiftDate");
            // Открытая корректировка у смены одна.
            e.HasIndex(x => x.CorrectsId).IsUnique().HasFilter("\"CorrectsId\" IS NOT NULL AND \"Status\" IN ('Draft', 'Closed')")
                .HasDatabaseName("IX_ProductionShifts_CorrectsId_Open");
            e.HasIndex(x => new { x.CreatedById, x.ClientKey }).IsUnique().HasFilter("\"ClientKey\" IS NOT NULL").HasDatabaseName("IX_ProductionShifts_CreatedById_ClientKey");
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionShifts_Orders_OrderId");
            e.HasOne<ProductionShift>().WithMany().HasForeignKey(x => x.CorrectsId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionShifts_Shifts_CorrectsId");
            e.HasOne(x => x.Operator).WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionShifts_Users_OperatorId");
            e.HasOne(x => x.Supervisor).WithMany().HasForeignKey(x => x.SupervisorId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_ProductionShifts_Users_SupervisorId");
            e.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_ProductionShifts_Users_ApprovedById");
            e.HasMany(x => x.Batches).WithOne().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ProductionShiftBatches_Shifts_ShiftId");
            e.HasMany(x => x.Stages).WithOne().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ProductionShiftStages_Shifts_ShiftId");
            e.HasMany(x => x.Defects).WithOne().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ProductionShiftDefects_Shifts_ShiftId");
            e.HasMany(x => x.Materials).WithOne().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ProductionShiftMaterials_Shifts_ShiftId");
            e.HasMany(x => x.Crew).WithOne(x => x.Shift).HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_ProductionShiftCrew_Shifts_ShiftId");
            e.HasMany(x => x.Downtimes).WithOne(x => x.Shift).HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionShiftDowntimes_Shifts_ShiftId");
        });

        b.Entity<ProductionShiftCrewMember>(e =>
        {
            e.ToTable("ShiftCrew", Schema, t => t.HasCheckConstraint("CK_ProductionShiftCrew_Person", "\"EmployeeId\" IS NOT NULL OR \"UserId\" IS NOT NULL"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftCrew");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Position).HasMaxLength(200);
            e.Property(x => x.Attendance).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.VerifixDay).HasMaxLength(16);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.Property(x => x.OverlapReason).HasMaxLength(1000);
            // Человек в смене — одной строкой: по сотруднику Verifix, а без него — по пользователю.
            e.HasIndex(x => new { x.ShiftId, x.EmployeeId }, "IX_ProductionShiftCrew_ShiftId_EmployeeId").IsUnique().HasFilter("\"EmployeeId\" IS NOT NULL");
            e.HasIndex(x => new { x.ShiftId, x.UserId }, "IX_ProductionShiftCrew_ShiftId_UserId").IsUnique().HasFilter("\"UserId\" IS NOT NULL");
            e.HasIndex(x => x.EmployeeId, "IX_ProductionShiftCrew_EmployeeId");
            e.HasIndex(x => x.UserId, "IX_ProductionShiftCrew_UserId");
            e.HasIndex(x => x.ReplacesId, "IX_ProductionShiftCrew_ReplacesId");
            e.HasOne<HrEmployee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_ProductionShiftCrew_Employees_EmployeeId");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_ProductionShiftCrew_Users_UserId");
            e.HasOne<ProductionShiftCrewMember>().WithMany().HasForeignKey(x => x.ReplacesId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionShiftCrew_ShiftCrew_ReplacesId");
        });

        b.Entity<ProductionMaterialNeed>(e =>
        {
            e.ToTable("MaterialNeeds", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionMaterialNeeds");
            e.Property(x => x.Unit).HasMaxLength(32);
            foreach (var q in new[] { nameof(ProductionMaterialNeed.PlannedQty), nameof(ProductionMaterialNeed.IssuedQty), nameof(ProductionMaterialNeed.RemainingQty),
                         nameof(ProductionMaterialNeed.AvailableQty), nameof(ProductionMaterialNeed.ReservedQty), nameof(ProductionMaterialNeed.OnSiteQty),
                         nameof(ProductionMaterialNeed.InTransitQty), nameof(ProductionMaterialNeed.OrderedQty), nameof(ProductionMaterialNeed.InRequestsQty),
                         nameof(ProductionMaterialNeed.ShortageQty), nameof(ProductionMaterialNeed.UncoveredQty), nameof(ProductionMaterialNeed.NotifiedUncoveredQty) })
            {
                e.Property<decimal>(q).HasPrecision(18, 3);
            }

            e.Property(x => x.Days).HasColumnType("jsonb");
            e.Property(x => x.Workshops).HasMaxLength(2000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Version).IsRowVersion();
            // Одна строка на неделю и позицию: пересчёт обновляет её, а не создаёт вторую.
            e.HasIndex(x => new { x.WeekStart, x.ItemId }, "IX_ProductionMaterialNeeds_WeekStart_ItemId").IsUnique();
            e.HasIndex(x => x.ItemId, "IX_ProductionMaterialNeeds_ItemId");
            e.HasIndex(x => x.RequestId, "IX_ProductionMaterialNeeds_RequestId");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionMaterialNeeds_Items_ItemId");
            e.HasOne<ProcurementRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionMaterialNeeds_Requests_RequestId");
        });

        b.Entity<ProductionShiftDowntime>(e =>
        {
            e.ToTable("ShiftDowntimes", Schema, t => t.HasCheckConstraint("CK_ProductionShiftDowntimes_Minutes", "\"Minutes\" BETWEEN 1 AND 1440"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftDowntimes");
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasIndex(x => x.ShiftId, "IX_ProductionShiftDowntimes_ShiftId");
        });

        b.Entity<ProductionShiftBatch>(e =>
        {
            e.ToTable("ShiftBatches", Schema, t => t.HasCheckConstraint("CK_ProductionShiftBatches_MassKg", "\"MassKg\" > 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftBatches");
            e.Property(x => x.MassKg).HasPrecision(18, 3);
            e.HasIndex(x => new { x.ShiftId, x.No }).IsUnique().HasDatabaseName("IX_ProductionShiftBatches_ShiftId_No");
        });

        b.Entity<ProductionShiftStage>(e =>
        {
            e.ToTable("ShiftStages", Schema, t => t.HasCheckConstraint("CK_ProductionShiftStages_Kg",
                "(\"InputKg\" IS NULL OR \"InputKg\" >= 0) AND (\"OutputKg\" IS NULL OR \"OutputKg\" >= 0) AND (\"ReworkKg\" IS NULL OR \"ReworkKg\" >= 0)"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftStages");
            e.Property(x => x.InputKg).HasPrecision(18, 3);
            e.Property(x => x.OutputKg).HasPrecision(18, 3);
            e.Property(x => x.Moisture).HasPrecision(9, 3);
            e.Property(x => x.ReworkKg).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasIndex(x => new { x.ShiftId, x.StageNo }).IsUnique().HasDatabaseName("IX_ProductionShiftStages_ShiftId_StageNo");
        });

        b.Entity<ProductionShiftDefect>(e =>
        {
            e.ToTable("ShiftDefects", Schema, t => t.HasCheckConstraint("CK_ProductionShiftDefects_QuantityKg", "\"QuantityKg\" > 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftDefects");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.QuantityKg).HasPrecision(18, 3);
            e.Property(x => x.Rework).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.ShiftId).HasDatabaseName("IX_ProductionShiftDefects_ShiftId");
            e.HasOne<ProductionDefectType>().WithMany().HasForeignKey(x => x.DefectTypeId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionShiftDefects_DefectTypes_DefectTypeId");
        });

        b.Entity<ProductionShiftMaterial>(e =>
        {
            e.ToTable("ShiftMaterials", Schema, t => t.HasCheckConstraint("CK_ProductionShiftMaterials_Quantity", "\"Quantity\" > 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftMaterials");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.HasIndex(x => x.ShiftId).HasDatabaseName("IX_ProductionShiftMaterials_ShiftId");
            e.HasIndex(x => x.ItemId).HasDatabaseName("IX_ProductionShiftMaterials_ItemId");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_ProductionShiftMaterials_Items_ItemId");
        });

        b.Entity<ProductionDefectType>(e =>
        {
            e.ToTable("DefectTypes", Schema, t => t.HasCheckConstraint("CK_ProductionDefectTypes_NormPercent", "\"NormPercent\" >= 0 AND \"NormPercent\" < 100"));
            e.HasKey(x => x.Id).HasName("PK_ProductionDefectTypes");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NormPercent).HasPrecision(5, 2);
            e.Property(x => x.Comment).HasMaxLength(500);
            e.HasIndex(x => new { x.StageId, x.Name }).IsUnique().HasDatabaseName("IX_ProductionDefectTypes_StageId_Name");
            e.HasIndex(x => x.RecipeId).HasDatabaseName("IX_ProductionDefectTypes_RecipeId");
            e.HasOne(x => x.Stage).WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionDefectTypes_Stages_StageId");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionDefectTypes_Items_ItemId");
        });

        b.Entity<ProductionOrder>(e =>
        {
            e.ToTable("Orders", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionOrders_PlannedQty", "\"PlannedQty\" > 0");
                t.HasCheckConstraint("CK_ProductionOrders_OutputQty", "\"OutputQty\" IS NULL OR \"OutputQty\" >= 0");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionOrders");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.PlannedQty).HasPrecision(18, 3);
            e.Property(x => x.OutputQty).HasPrecision(18, 3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.PlanSnapshot).HasColumnType("jsonb");
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.Number).IsUnique().HasDatabaseName("IX_ProductionOrders_Number");
            e.HasIndex(x => new { x.Status, x.PlannedDate }).HasDatabaseName("IX_ProductionOrders_Status_PlannedDate");
            e.HasIndex(x => x.RecipeId).HasDatabaseName("IX_ProductionOrders_RecipeId");
            e.HasIndex(x => new { x.CreatedById, x.ClientKey }).IsUnique().HasFilter("\"ClientKey\" IS NOT NULL")
                .HasDatabaseName("IX_ProductionOrders_CreatedById_ClientKey");
            // Одно действующее (не отменённое) задание на день плана: двойной клик и два окна не создадут второе.
            e.HasIndex(x => x.DayPlanId).IsUnique().HasFilter("\"DayPlanId\" IS NOT NULL AND \"Status\" <> 'Cancelled'")
                .HasDatabaseName("IX_ProductionOrders_DayPlanId");
            e.HasOne<ProductionDayPlan>().WithMany().HasForeignKey(x => x.DayPlanId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionOrders_DayPlans_DayPlanId");
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrders_Recipes_RecipeId");
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrders_Departments_DepartmentId");
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrders_Warehouses_WarehouseId");
            e.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionOrders_Users_ResponsibleId");
            e.HasOne<OneBase.Domain.Identity.User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrders_Users_CreatedById");
            e.HasMany(x => x.Lines).WithOne(x => x.Order).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionOrderLines_Orders_OrderId");
        });

        b.Entity<ProductionOrderLine>(e =>
        {
            e.ToTable("OrderLines", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionOrderLines_Issued", "\"IssuedQty\" >= 0 AND \"ReturnedQty\" >= 0 AND \"ReturnedQty\" <= \"IssuedQty\"");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionOrderLines");
            e.Property(x => x.NormQty).HasPrecision(18, 6);
            e.Property(x => x.LossPercent).HasPrecision(5, 2);
            e.Property(x => x.RequiredQty).HasPrecision(18, 3);
            e.Property(x => x.IssuedQty).HasPrecision(18, 3);
            e.Property(x => x.ReturnedQty).HasPrecision(18, 3);
            e.Property(x => x.ActualNormQty).HasPrecision(18, 3);
            e.HasIndex(x => new { x.OrderId, x.ItemId }).IsUnique().HasDatabaseName("IX_ProductionOrderLines_OrderId_ItemId");
            e.HasIndex(x => x.ItemId).HasDatabaseName("IX_ProductionOrderLines_ItemId");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrderLines_Items_ItemId");
            e.HasOne<ProcurementItem>().WithMany().HasForeignKey(x => x.SubstituteForItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOrderLines_Items_SubstituteForItemId");
            e.HasIndex(x => x.SubstituteForItemId, "IX_ProductionOrderLines_SubstituteForItemId");
        });

        b.Entity<ProductionRecipeAlternative>(e =>
        {
            e.ToTable("RecipeAlternatives", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionRecipeAlternatives_Values",
                    "\"Factor\" > 0 AND \"UnitFactor\" > 0 AND \"MaxPercent\" > 0 AND \"MaxPercent\" <= 100 AND (\"MaxQty\" IS NULL OR \"MaxQty\" > 0) AND \"MainItemId\" <> \"AltItemId\"");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeAlternatives");
            e.Property(x => x.RecipeCode).HasMaxLength(32);
            e.Property(x => x.Factor).HasPrecision(18, 6);
            e.Property(x => x.UnitCode).HasMaxLength(16);
            e.Property(x => x.UnitFactor).HasPrecision(18, 6);
            e.Property(x => x.MaxPercent).HasPrecision(5, 2);
            e.Property(x => x.MaxQty).HasPrecision(18, 3);
            e.Property(x => x.Limits).HasMaxLength(1000);
            e.Property(x => x.Conditions).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            // Одна запись на пару «основное — альтернатива» в карте: повторное добавление правит её, а не создаёт вторую.
            e.HasIndex(x => new { x.RecipeCode, x.MainItemId, x.AltItemId }, "IX_ProductionRecipeAlternatives_Code_Main_Alt").IsUnique();
            e.HasIndex(x => x.MainItemId, "IX_ProductionRecipeAlternatives_MainItemId");
            e.HasIndex(x => x.AltItemId, "IX_ProductionRecipeAlternatives_AltItemId");
            e.HasOne(x => x.MainItem).WithMany().HasForeignKey(x => x.MainItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeAlternatives_Items_MainItemId");
            e.HasOne(x => x.AltItem).WithMany().HasForeignKey(x => x.AltItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeAlternatives_Items_AltItemId");
            e.HasOne<OneBase.Domain.Identity.User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeAlternatives_Users_CreatedById");
            e.HasOne<OneBase.Domain.Identity.User>().WithMany().HasForeignKey(x => x.UpdatedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipeAlternatives_Users_UpdatedById");
        });

        b.Entity<ProductionSubstitution>(e =>
        {
            e.ToTable("Substitutions", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionSubstitutions_Values", "\"MainQty\" > 0 AND \"AltQty\" > 0 AND \"Factor\" > 0");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionSubstitutions");
            e.Property(x => x.Factor).HasPrecision(18, 6);
            e.Property(x => x.MainQty).HasPrecision(18, 3);
            e.Property(x => x.AltQty).HasPrecision(18, 3);
            e.Property(x => x.MainAvailable).HasPrecision(18, 3);
            e.Property(x => x.AltAvailable).HasPrecision(18, 3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.DecisionComment).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.OrderId, x.Status }, "IX_ProductionSubstitutions_OrderId_Status");
            e.HasIndex(x => x.AlternativeId, "IX_ProductionSubstitutions_AlternativeId");
            e.HasIndex(x => x.MainItemId, "IX_ProductionSubstitutions_MainItemId");
            e.HasIndex(x => x.AltItemId, "IX_ProductionSubstitutions_AltItemId");
            e.HasIndex(x => x.RequestedById, "IX_ProductionSubstitutions_RequestedById");
            e.HasIndex(x => x.DecidedById, "IX_ProductionSubstitutions_DecidedById");
            // Повтор запроса (двойной клик, повтор сети) с тем же ключом не создаёт второе предложение.
            e.HasIndex(x => new { x.RequestedById, x.ClientKey }, "IX_ProductionSubstitutions_RequestedById_ClientKey").IsUnique().HasFilter("\"ClientKey\" IS NOT NULL");
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionSubstitutions_Orders_OrderId");
            e.HasOne(x => x.Alternative).WithMany().HasForeignKey(x => x.AlternativeId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionSubstitutions_RecipeAlternatives_AlternativeId");
            e.HasOne(x => x.MainItem).WithMany().HasForeignKey(x => x.MainItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionSubstitutions_Items_MainItemId");
            e.HasOne(x => x.AltItem).WithMany().HasForeignKey(x => x.AltItemId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionSubstitutions_Items_AltItemId");
            e.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionSubstitutions_Users_RequestedById");
            e.HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionSubstitutions_Users_DecidedById");
        });

        // Проверка готовой продукции: круг на задание уникален (два закрытия или две «повторные проверки» не заведут второй).
        b.Entity<ProductionOutputCheck>(e =>
        {
            e.ToTable("OutputChecks", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionOutputChecks_Values",
                    "\"Round\" >= 1 AND \"Quantity\" >= 0 AND (\"WeightValue\" IS NULL OR \"WeightValue\" > 0) AND (\"VolumeQty\" IS NULL OR \"VolumeQty\" >= 0)");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionOutputChecks");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.Property(x => x.WeightValue).HasPrecision(18, 3);
            e.Property(x => x.VolumeQty).HasPrecision(18, 3);
            e.Property(x => x.AppearanceNote).HasMaxLength(1000);
            e.Property(x => x.WeightNote).HasMaxLength(1000);
            e.Property(x => x.QualityNote).HasMaxLength(1000);
            e.Property(x => x.RecipeNote).HasMaxLength(1000);
            e.Property(x => x.VolumeNote).HasMaxLength(1000);
            e.Property(x => x.Remarks).HasMaxLength(2000);
            e.Property(x => x.DecisionComment).HasMaxLength(1000);
            e.Property(x => x.RequestComment).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.Number, "IX_ProductionOutputChecks_Number").IsUnique();
            e.HasIndex(x => new { x.OrderId, x.Round }, "IX_ProductionOutputChecks_OrderId_Round").IsUnique();
            e.HasIndex(x => x.Status, "IX_ProductionOutputChecks_Status");
            e.HasIndex(x => x.CheckedById, "IX_ProductionOutputChecks_CheckedById");
            e.HasIndex(x => x.DecidedById, "IX_ProductionOutputChecks_DecidedById");
            e.HasIndex(x => x.RequestedById, "IX_ProductionOutputChecks_RequestedById");
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionOutputChecks_Orders_OrderId");
            e.HasOne(x => x.CheckedBy).WithMany().HasForeignKey(x => x.CheckedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionOutputChecks_Users_CheckedById");
            e.HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionOutputChecks_Users_DecidedById");
            e.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionOutputChecks_Users_RequestedById");
        });

        b.Entity<ProductionEvaporation>(e =>
        {
            e.ToTable("Evaporations", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionEvaporations_Values",
                    "\"StageNo\" >= 1 AND \"InputKg\" > 0 AND \"OutputKg\" >= 0 AND (\"MinPercent\" IS NULL OR \"MaxPercent\" IS NULL OR \"MinPercent\" <= \"MaxPercent\")");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionEvaporations");
            e.Property(x => x.StageName).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.InputKg).HasPrecision(18, 3);
            e.Property(x => x.OutputKg).HasPrecision(18, 3);
            e.Property(x => x.ActualKg).HasPrecision(18, 3);
            e.Property(x => x.ActualPercent).HasPrecision(9, 2);
            e.Property(x => x.NormPercent).HasPrecision(9, 2);
            e.Property(x => x.MinPercent).HasPrecision(9, 2);
            e.Property(x => x.MaxPercent).HasPrecision(9, 2);
            e.Property(x => x.DeviationPercent).HasPrecision(9, 2);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.Property(x => x.DecisionComment).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.ShiftId, x.StageNo }, "IX_ProductionEvaporations_ShiftId_StageNo").IsUnique();
            e.HasIndex(x => x.Status, "IX_ProductionEvaporations_Status");
            e.HasIndex(x => x.ResponsibleId, "IX_ProductionEvaporations_ResponsibleId");
            e.HasIndex(x => x.RecordedById, "IX_ProductionEvaporations_RecordedById");
            e.HasIndex(x => x.DecidedById, "IX_ProductionEvaporations_DecidedById");
            e.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionEvaporations_Shifts_ShiftId");
            e.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionEvaporations_Users_ResponsibleId");
            e.HasOne(x => x.RecordedBy).WithMany().HasForeignKey(x => x.RecordedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionEvaporations_Users_RecordedById");
            e.HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionEvaporations_Users_DecidedById");
        });

        b.Entity<ProductionWasteCategory>(e =>
        {
            e.ToTable("WasteCategories", Schema, t => t.HasCheckConstraint("CK_ProductionWasteCategories_Norm", "\"Norm\" >= 0 AND (\"Basis\" <> 'Percent' OR \"Norm\" <= 100)"));
            e.HasKey(x => x.Id).HasName("PK_ProductionWasteCategories");
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Norm).HasPrecision(18, 3);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.WorkshopId, x.Name }, "IX_ProductionWasteCategories_WorkshopId_Name").IsUnique();
            e.HasIndex(x => x.ResponsibleId, "IX_ProductionWasteCategories_ResponsibleId");
            e.HasOne(x => x.Workshop).WithMany().HasForeignKey(x => x.WorkshopId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWasteCategories_Workshops_WorkshopId");
            e.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionWasteCategories_Users_ResponsibleId");
        });

        b.Entity<ProductionShiftWaste>(e =>
        {
            e.ToTable("ShiftWastes", Schema, t => t.HasCheckConstraint("CK_ProductionShiftWastes_Values",
                "\"Quantity\" >= 0 AND \"Norm\" >= 0 AND (\"AllowedQty\" IS NULL OR \"AllowedQty\" >= 0)"));
            e.HasKey(x => x.Id).HasName("PK_ProductionShiftWastes");
            e.Property(x => x.CategoryName).HasMaxLength(120);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Norm).HasPrecision(18, 3);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.AllowedQty).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.HasIndex(x => new { x.ShiftId, x.CategoryId }, "IX_ProductionShiftWastes_ShiftId_CategoryId").IsUnique();
            e.HasIndex(x => x.CategoryId, "IX_ProductionShiftWastes_CategoryId");
            e.HasIndex(x => x.ResponsibleId, "IX_ProductionShiftWastes_ResponsibleId");
            e.HasIndex(x => x.RecordedById, "IX_ProductionShiftWastes_RecordedById");
            e.HasOne(x => x.Shift).WithMany(s => s.Wastes).HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionShiftWastes_Shifts_ShiftId");
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionShiftWastes_WasteCategories_CategoryId");
            e.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionShiftWastes_Users_ResponsibleId");
            e.HasOne(x => x.RecordedBy).WithMany().HasForeignKey(x => x.RecordedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionShiftWastes_Users_RecordedById");
        });

        ConfigureImport(b);
        ConfigurePlan(b);
    }

    /// <summary>
    /// План производства: справочник цехов (отдел-цех, рабочие дни, смен в день, мастера), версии недельного плана цеха, строки, дневные планы
    /// с распределением по сменам, предложения мастеров. Только новые таблицы; у заданий на выпуск — ссылка на день плана (необязательная).
    /// Один черновик и один утверждённый план на цех и неделю — уникальными индексами (два окна не создадут второй).
    /// </summary>
    private static void ConfigurePlan(ModelBuilder b)
    {
        b.Entity<ProductionWorkshop>(e =>
        {
            e.ToTable("Workshops", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionWorkshops_WorkDays", "\"WorkDays\" BETWEEN 1 AND 127");
                t.HasCheckConstraint("CK_ProductionWorkshops_ShiftsPerDay", "\"ShiftsPerDay\" BETWEEN 1 AND 4");
                t.HasCheckConstraint("CK_ProductionWorkshops_ShiftHours", "\"ShiftHours\" IS NULL OR \"ShiftHours\" BETWEEN 1 AND 24");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionWorkshops");
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.DepartmentId).IsUnique().HasDatabaseName("IX_ProductionWorkshops_DepartmentId");
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWorkshops_Departments_DepartmentId");
            e.HasMany(x => x.Members).WithOne(x => x.Workshop).HasForeignKey(x => x.WorkshopId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionWorkshopMembers_Workshops_WorkshopId");
        });

        b.Entity<ProductionWorkshopMember>(e =>
        {
            e.ToTable("WorkshopMembers", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionWorkshopMembers");
            e.Property(x => x.Role).HasMaxLength(16);
            e.HasIndex(x => new { x.WorkshopId, x.UserId, x.Role }).IsUnique().HasDatabaseName("IX_ProductionWorkshopMembers_WorkshopId_UserId_Role");
            e.HasIndex(x => x.UserId).HasDatabaseName("IX_ProductionWorkshopMembers_UserId");
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionWorkshopMembers_Users_UserId");
        });

        b.Entity<ProductionWeekPlan>(e =>
        {
            e.ToTable("WeekPlans", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionWeekPlans_VersionNo", "\"VersionNo\" > 0");
                t.HasCheckConstraint("CK_ProductionWeekPlans_Monday", "EXTRACT(ISODOW FROM \"WeekStart\") = 1");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionWeekPlans");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.CancelReason).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.Number, x.VersionNo }).IsUnique().HasDatabaseName("IX_ProductionWeekPlans_Number_VersionNo");
            e.HasIndex(x => new { x.DepartmentId, x.WeekStart, x.VersionNo }).IsUnique().HasDatabaseName("IX_ProductionWeekPlans_DepartmentId_WeekStart_VersionNo");
            // Именованные: два индекса на одних столбцах без имени EF сливает в один (второй перезаписал бы первый).
            e.HasIndex(x => new { x.DepartmentId, x.WeekStart }, "IX_ProductionWeekPlans_OneDraft").IsUnique().HasFilter("\"Status\" = 'Draft'");
            e.HasIndex(x => new { x.DepartmentId, x.WeekStart }, "IX_ProductionWeekPlans_OneApproved").IsUnique().HasFilter("\"Status\" = 'Approved'");
            e.HasIndex(x => new { x.WeekStart, x.Status }).HasDatabaseName("IX_ProductionWeekPlans_WeekStart_Status");
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWeekPlans_Departments_DepartmentId");
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWeekPlans_Users_CreatedById");
            e.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionWeekPlans_Users_ApprovedById");
            e.HasOne<ProductionWeekPlan>().WithMany().HasForeignKey(x => x.RevisesId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWeekPlans_WeekPlans_RevisesId");
            e.HasMany(x => x.Lines).WithOne(x => x.Plan).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionWeekPlanLines_WeekPlans_PlanId");
            e.HasMany(x => x.Days).WithOne(x => x.Plan).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionDayPlans_WeekPlans_PlanId");
        });

        b.Entity<ProductionWeekPlanLine>(e =>
        {
            e.ToTable("WeekPlanLines", Schema, t => t.HasCheckConstraint("CK_ProductionWeekPlanLines_Quantity", "\"Quantity\" > 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionWeekPlanLines");
            e.Property(x => x.RecipeCode).HasMaxLength(32);
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasIndex(x => new { x.PlanId, x.Key }).IsUnique().HasDatabaseName("IX_ProductionWeekPlanLines_PlanId_Key");
            e.HasIndex(x => new { x.PlanId, x.RecipeCode }).IsUnique().HasDatabaseName("IX_ProductionWeekPlanLines_PlanId_RecipeCode");
            e.HasIndex(x => x.RecipeId).HasDatabaseName("IX_ProductionWeekPlanLines_RecipeId");
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionWeekPlanLines_Recipes_RecipeId");
            e.HasOne(x => x.Responsible).WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionWeekPlanLines_Users_ResponsibleId");
        });

        b.Entity<ProductionDayPlan>(e =>
        {
            e.ToTable("DayPlans", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionDayPlans_Quantity", "\"Quantity\" >= 0");
                t.HasCheckConstraint("CK_ProductionDayPlans_Product", "(\"LineId\" IS NULL) = (\"RecipeId\" IS NOT NULL)");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionDayPlans");
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.RecipeCode).HasMaxLength(32);
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasIndex(x => new { x.PlanId, x.Key }).IsUnique().HasDatabaseName("IX_ProductionDayPlans_PlanId_Key");
            e.HasIndex(x => new { x.PlanId, x.LineId, x.Date }).IsUnique().HasFilter("\"LineId\" IS NOT NULL")
                .HasDatabaseName("IX_ProductionDayPlans_PlanId_LineId_Date");
            e.HasIndex(x => x.LineId).HasDatabaseName("IX_ProductionDayPlans_LineId");
            e.HasIndex(x => x.RecipeId).HasDatabaseName("IX_ProductionDayPlans_RecipeId");
            e.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionDayPlans_WeekPlanLines_LineId");
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionDayPlans_Recipes_RecipeId");
            e.HasMany(x => x.Shifts).WithOne(x => x.DayPlan).HasForeignKey(x => x.DayPlanId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionDayPlanShifts_DayPlans_DayPlanId");
        });

        b.Entity<ProductionDayPlanShift>(e =>
        {
            e.ToTable("DayPlanShifts", Schema, t =>
            {
                t.HasCheckConstraint("CK_ProductionDayPlanShifts_Quantity", "\"Quantity\" >= 0");
                t.HasCheckConstraint("CK_ProductionDayPlanShifts_ShiftNo", "\"ShiftNo\" BETWEEN 1 AND 4");
            });
            e.HasKey(x => x.Id).HasName("PK_ProductionDayPlanShifts");
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.HasIndex(x => new { x.DayPlanId, x.ShiftNo }).IsUnique().HasDatabaseName("IX_ProductionDayPlanShifts_DayPlanId_ShiftNo");
        });

        b.Entity<ProductionPlanProposal>(e =>
        {
            e.ToTable("PlanProposals", Schema, t => t.HasCheckConstraint("CK_ProductionPlanProposals_Quantity", "\"Quantity\" IS NULL OR \"Quantity\" >= 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionPlanProposals");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.PreviousQuantity).HasPrecision(18, 3);
            e.Property(x => x.Text).HasMaxLength(1000);
            e.Property(x => x.DecisionComment).HasMaxLength(1000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.DepartmentId, x.WeekStart, x.Status }).HasDatabaseName("IX_ProductionPlanProposals_DepartmentId_WeekStart_Status");
            e.HasIndex(x => x.PlanId).HasDatabaseName("IX_ProductionPlanProposals_PlanId");
            e.HasOne<OneBase.Domain.Identity.Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionPlanProposals_Departments_DepartmentId");
            e.HasOne<ProductionWeekPlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionPlanProposals_WeekPlans_PlanId");
            e.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionPlanProposals_Users_AuthorId");
            e.HasOne(x => x.Decider).WithMany().HasForeignKey(x => x.DeciderId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionPlanProposals_Users_DeciderId");
            e.HasOne<ProductionRecipe>().WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionPlanProposals_Recipes_RecipeId");
        });
    }

    /// <summary>
    /// Импорт техкарт из Excel: загрузка (один файл — одна загрузка по SHA-256), её рецептуры и строки Excel (значения как в файле, точно — numeric
    /// без ограничения разрядов), решения технолога и запомненные сопоставления «артикул и название → позиция склада». Только новые таблицы.
    /// </summary>
    private static void ConfigureImport(ModelBuilder b)
    {
        b.Entity<ProductionRecipeImport>(e =>
        {
            e.ToTable("RecipeImports", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeImports");
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.FileHash).HasMaxLength(64);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Sheets).HasColumnType("jsonb");
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.FileHash).IsUnique().HasDatabaseName("IX_ProductionRecipeImports_FileHash");
            e.HasOne<OneBase.Domain.Identity.User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ProductionRecipeImports_Users_CreatedById");
            e.HasMany(x => x.Recipes).WithOne(x => x.Import).HasForeignKey(x => x.ImportId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeImportRecipes_Imports_ImportId");
        });

        b.Entity<ProductionRecipeImportRecipe>(e =>
        {
            e.ToTable("RecipeImportRecipes", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeImportRecipes");
            e.Property(x => x.SourceKey).HasMaxLength(300);
            e.Property(x => x.Sheet).HasMaxLength(100);
            e.Property(x => x.Column).HasMaxLength(8);
            e.Property(x => x.Article).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(500);
            e.Property(x => x.GroupName).HasMaxLength(200);
            e.Property(x => x.BaseQuantity).HasColumnType("numeric");
            e.Property(x => x.BaseUnit).HasMaxLength(16);
            e.Property(x => x.BaseLabel).HasMaxLength(200);
            e.Property(x => x.TotalCell).HasMaxLength(16);
            e.Property(x => x.TotalRaw).HasMaxLength(100);
            e.Property(x => x.TotalFormula).HasMaxLength(500);
            e.Property(x => x.LossCell).HasMaxLength(16);
            e.Property(x => x.LossRaw).HasMaxLength(100);
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Issues).HasColumnType("jsonb");
            e.Property(x => x.Fingerprint).HasMaxLength(64);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.ImportId, x.SourceKey, x.Column }).IsUnique().HasDatabaseName("IX_ProductionRecipeImportRecipes_ImportId_SourceKey_Column");
            e.HasIndex(x => x.SourceKey).HasDatabaseName("IX_ProductionRecipeImportRecipes_SourceKey");
            e.HasIndex(x => x.RecipeId).HasDatabaseName("IX_ProductionRecipeImportRecipes_RecipeId");
            e.HasOne<ProductionRecipe>().WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipeImportRecipes_Recipes_RecipeId");
            e.HasOne<OneBase.Domain.Procurement.ProcurementItem>().WithMany().HasForeignKey(x => x.OutputItemId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipeImportRecipes_Items_OutputItemId");
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ImportRecipeId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeImportLines_Recipes_ImportRecipeId");
        });

        b.Entity<ProductionRecipeImportLine>(e =>
        {
            e.ToTable("RecipeImportLines", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeImportLines");
            e.Property(x => x.Cell).HasMaxLength(16);
            e.Property(x => x.Article).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(500);
            e.Property(x => x.Unit).HasMaxLength(32);
            e.Property(x => x.Weight).HasMaxLength(32);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Raw).HasMaxLength(100);
            e.Property(x => x.Formula).HasMaxLength(500);
            e.Property(x => x.Value).HasColumnType("numeric");
            e.Property(x => x.Text).HasMaxLength(200);
            e.Property(x => x.Match).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Decision).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ManualValue).HasColumnType("numeric");
            e.Property(x => x.DecisionComment).HasMaxLength(500);
            e.HasIndex(x => new { x.ImportRecipeId, x.Row }).HasDatabaseName("IX_ProductionRecipeImportLines_ImportRecipeId_Row");
            e.HasIndex(x => x.Article).HasDatabaseName("IX_ProductionRecipeImportLines_Article");
            e.HasOne<OneBase.Domain.Procurement.ProcurementItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipeImportLines_Items_ItemId");
        });

        b.Entity<ProductionRecipeImportItemMap>(e =>
        {
            e.ToTable("RecipeImportItemMaps", Schema);
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipeImportItemMaps");
            e.Property(x => x.Article).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(500);
            e.HasIndex(x => new { x.Article, x.Name }).IsUnique().HasDatabaseName("IX_ProductionRecipeImportItemMaps_Article_Name");
            e.HasOne<OneBase.Domain.Procurement.ProcurementItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProductionRecipeImportItemMaps_Items_ItemId");
        });

        // Фото продукта: одно на код техкарты (у всех версий одно фото); адрес картинки — по FileId.
        b.Entity<ProductionRecipePhoto>(e =>
        {
            e.ToTable("RecipePhotos", Schema, t => t.HasCheckConstraint("CK_ProductionRecipePhotos_Size", "\"Width\" > 0 AND \"Height\" > 0 AND \"SizeBytes\" > 0"));
            e.HasKey(x => x.Id).HasName("PK_ProductionRecipePhotos");
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.ObjectKey).HasMaxLength(200);
            e.Property(x => x.ThumbKey).HasMaxLength(200);
            e.Property(x => x.SmallKey).HasMaxLength(200);
            e.Property(x => x.Tint).HasMaxLength(7);
            e.HasIndex(x => x.Code).IsUnique().HasDatabaseName("IX_ProductionRecipePhotos_Code");
            e.HasIndex(x => x.FileId).IsUnique().HasDatabaseName("IX_ProductionRecipePhotos_FileId");
            e.HasOne<OneBase.Domain.Identity.User>().WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_ProductionRecipePhotos_Users_UploadedById");
        });
    }
}
