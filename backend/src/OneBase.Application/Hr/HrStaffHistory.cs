using OneBase.Application.Abstractions;
using OneBase.Domain.Hr;

namespace OneBase.Application.Hr;

/// <summary>
/// История кадровых заявок отдела (<see cref="HrStaffRequestEvent"/>): строка добавляется в контекст и сохраняется той же записью, что и
/// само изменение заявки или вакансии, — изменения без истории не бывает.
/// </summary>
public static class HrStaffHistory
{
    public const string Created = "created";
    public const string Review = "review";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Cancelled = "cancelled";
    public const string Status = "status";

    public static void Add(IAppDbContext db, string type, Guid requestId, Guid departmentId, string action, string? from, string? to, string? comment,
        Guid? actorId, DateTimeOffset at) =>
        db.HrStaffRequestEvents.Add(new HrStaffRequestEvent
        {
            Type = type,
            RequestId = requestId,
            DepartmentId = departmentId,
            Action = action,
            FromStatus = from,
            ToStatus = to,
            Comment = comment is { Length: > 2000 } c ? c[..2000] : comment,
            ActorId = actorId,
            At = at,
        });
}
