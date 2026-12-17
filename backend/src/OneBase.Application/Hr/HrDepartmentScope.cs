using Microsoft.EntityFrameworkCore;
using OneBase.Application.Abstractions;
using OneBase.Domain.Hr;

namespace OneBase.Application.Hr;

/// <summary>Сотрудники Verifix отдела OneBase: подразделения, привязанные кодом отдела (с дочерними), и код дня табеля для экранов отделов и смен.</summary>
public static class HrDepartmentScope
{
    /// <summary>Подразделения Verifix отдела: привязанные кодом отдела — с дочерними.</summary>
    public static async Task<HashSet<long>> DivisionsAsync(IAppDbContext db, string departmentCode, CancellationToken ct)
    {
        var all = await db.HrReferences.AsNoTracking().Where(r => r.Kind == HrReferenceKinds.Division)
            .Select(r => new { r.VerifixId, r.ParentId, r.DepartmentCode }).ToListAsync(ct);
        var children = all.Where(d => d.ParentId != null).ToLookup(d => d.ParentId!.Value, d => d.VerifixId);
        var result = new HashSet<long>();
        var queue = new Queue<long>(all.Where(d => d.DepartmentCode == departmentCode).Select(d => d.VerifixId));
        while (queue.TryDequeue(out var id))
        {
            if (result.Add(id))
            {
                foreach (var child in children[id])
                {
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }

    /// <summary>Код дня: present, late, absent, leave, dayoff, expected, noschedule, unknown.</summary>
    public static string DayCode(HrDayResult day) => day.Status switch
    {
        HrDayStatus.Present => day.Late ? "late" : "present",
        HrDayStatus.Absent => "absent",
        HrDayStatus.OnLeave => "leave",
        HrDayStatus.DayOff => "dayoff",
        HrDayStatus.Expected => "expected",
        HrDayStatus.NoSchedule => "noschedule",
        _ => "unknown",
    };
}
