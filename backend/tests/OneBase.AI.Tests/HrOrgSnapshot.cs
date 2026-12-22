using Microsoft.EntityFrameworkCore;
using OneBase.Domain.Hr;
using OneBase.Infrastructure.Persistence;

namespace OneBase.AI.Tests;

/// <summary>
/// Снимок оргструктуры для DB-тестов: узлы, ставки «Штата и норматива» и история норматива. Restore возвращает всё как было: ставки ссылаются
/// на регион с RESTRICT, поэтому сначала удаляются они, потом узлы (история норматива уходит вместе с узлами — CASCADE), затем всё
/// добавляется обратно в порядке «руководитель раньше подчинённых».
/// </summary>
internal sealed class HrOrgSnapshot
{
    private readonly List<HrOrgNode> _nodes;
    private readonly List<HrOrgSlot> _slots;
    private readonly List<HrOrgNormChange> _norms;

    private HrOrgSnapshot(List<HrOrgNode> nodes, List<HrOrgSlot> slots, List<HrOrgNormChange> norms) =>
        (_nodes, _slots, _norms) = (nodes, slots, norms);

    public static async Task<HrOrgSnapshot> TakeAsync(OneBaseDbContext db) => new(
        await db.HrOrgNodes.AsNoTracking().ToListAsync(),
        await db.HrOrgSlots.AsNoTracking().ToListAsync(),
        await db.HrOrgNormChanges.AsNoTracking().ToListAsync());

    /// <summary>Удалить текущие ставки, историю норматива и узлы (без возврата) — дальше <see cref="AddBackAsync"/>.</summary>
    public static async Task ClearAsync(OneBaseDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("DELETE FROM hr.\"OrgSlots\"");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM hr.\"OrgNormChanges\"");
        await db.Database.ExecuteSqlRawAsync("UPDATE hr.\"OrgNodes\" SET \"ParentId\" = NULL");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM hr.\"OrgNodes\"");
    }

    /// <summary>Вернуть сохранённые узлы, ставки и историю норматива (после <see cref="ClearAsync"/>).</summary>
    public async Task AddBackAsync(OneBaseDbContext db)
    {
        db.ChangeTracker.Clear();
        var ids = _nodes.Select(n => n.Id).ToHashSet();
        var added = new HashSet<Guid>();
        while (added.Count < _nodes.Count)
        {
            foreach (var n in _nodes.Where(n => !added.Contains(n.Id) && (n.ParentId is null || added.Contains(n.ParentId.Value) || !ids.Contains(n.ParentId.Value))))
            {
                db.HrOrgNodes.Add(n);
                await db.SaveChangesAsync();
                added.Add(n.Id);
            }
        }

        db.HrOrgSlots.AddRange(_slots);
        db.HrOrgNormChanges.AddRange(_norms);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }
}
