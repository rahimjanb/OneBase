using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Application.Field;
using OneBase.Domain.Hr;

namespace OneBase.Application.Production;

/// <summary>
/// Кто работает в производстве по Verifix: подразделения, привязанные к отделу «Производство» («Настройки производства → Работники производства
/// в Verifix») и к отделам цехов (карточка цеха), — с дочерними. В смену мастер ставит только работающих сотрудников Verifix из этих подразделений;
/// пользователь OneBase без сотрудника Verifix в состав не попадает.
/// </summary>
public static class ProductionCrewScope
{
    /// <summary>Сколько людей показывать в подборе состава (свой цех — первым).</summary>
    public const int MaxCandidates = 500;

    public const string NotLinked =
        "Производство не связано с Verifix — начальник производства привязывает подразделения в «Настройки → Отделы → Производство».";

    /// <summary>
    /// Подразделения производства: привязанные к отделу «Производство» и к цехам (действующим и выключенным) — с дочерними. Дочернее
    /// подразделение, привязанное к отделу не из производства (например, бухгалтерия внутри «Администрации»), в производство не входит — вместе
    /// со своими дочерними.
    /// </summary>
    public static async Task<HashSet<long>> DivisionsAsync(IAppDbContext db, CancellationToken ct)
    {
        var codes = (await db.ProductionWorkshops.AsNoTracking().Select(w => w.Department!.Code).ToListAsync(ct)).ToHashSet();
        codes.Add(ProductionOrderService.ProductionDepartment);
        var all = await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Division)
            .Select(r => new { r.VerifixId, r.ParentId, r.DepartmentCode }).ToListAsync(ct);
        var children = all.Where(d => d.ParentId != null).ToLookup(d => d.ParentId!.Value);
        var result = new HashSet<long>();
        var queue = new Queue<long>(all.Where(d => d.DepartmentCode != null && codes.Contains(d.DepartmentCode)).Select(d => d.VerifixId));
        while (queue.TryDequeue(out var id))
        {
            if (!result.Add(id))
            {
                continue;
            }

            foreach (var child in children[id].Where(c => c.DepartmentCode is null || codes.Contains(c.DepartmentCode)))
            {
                queue.Enqueue(child.VerifixId);
            }
        }

        return result;
    }

    /// <summary>Человек для состава смены: работающий сотрудник Verifix из подразделения производства — иначе понятная ошибка.</summary>
    public static void Require(string name, Guid? employeeId, long? divisionId, IReadOnlySet<long> divisions)
    {
        if (divisions.Count == 0)
        {
            throw new FieldValidationException(NotLinked);
        }

        if (employeeId is null)
        {
            throw new FieldValidationException($"{name}: нет среди сотрудников Verifix — в смену ставят работающих сотрудников Verifix из производства.");
        }

        if (divisionId is not { } d || !divisions.Contains(d))
        {
            throw new FieldValidationException($"{name}: по Verifix работает не в производстве — в смену ставят сотрудников подразделений производства.");
        }
    }
}
