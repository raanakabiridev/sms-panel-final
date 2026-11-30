using SmsPanel.Domain;

namespace SmsPanel.Application;

public sealed record Actor(long Id, long DepartmentId, string Role)
{
    public bool IsAdmin => Role == "Admin";
    public bool CanWrite => Role is "Admin" or "Operator";
    public bool CanAccess(long departmentId) => IsAdmin || departmentId == DepartmentId;
}

public sealed record Scope(Actor Actor, long? DepartmentId, long? Before, int Limit)
{
    public int PageSize => Math.Clamp(Limit, 1, 100);

    public IQueryable<T> Apply<T>(IQueryable<T> query) where T : class, IScoped
    {
        if (!Actor.IsAdmin)
            query = query.Where(row => row.DepartmentId == Actor.DepartmentId);
        if (DepartmentId is long department)
            query = query.Where(row => row.DepartmentId == department);
        return query;
    }
}
