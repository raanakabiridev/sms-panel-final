namespace SmsPanel.Domain;

public interface IScoped { long DepartmentId { get; } }

public sealed class Department
{
    public long Id { get; set; }
    public required string Title { get; set; }
}

public sealed class User : IScoped
{
    public long Id { get; set; }
    public required string Phone { get; set; }
    public required string Name { get; set; }
    public required string Role { get; set; }
    public long DepartmentId { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class RefreshSession
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public required string Hash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class CatalogEntry : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public required string Kind { get; set; }
    public required string Title { get; set; }
    public string? Nature { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class Audience : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public required string Title { get; set; }
    public required string Sql { get; set; }
    public required string PhoneColumn { get; set; }
    public required string KeyColumn { get; set; }
    public required string Columns { get; set; }
    public bool Active { get; set; }
}

public sealed class Template : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public long MessageTypeId { get; set; }
    public required string Title { get; set; }
    public required string Text { get; set; }
    public bool Active { get; set; }
}

public sealed class Provider : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public required string Title { get; set; }
    public required string ProtectedConfiguration { get; set; }
    public bool Active { get; set; }
}

public sealed class SendingPlan : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public required string Title { get; set; }
    public required string Nature { get; set; }
    public required string Source { get; set; }
    public required string Schedule { get; set; }
    public required string Configuration { get; set; }
    public DateTimeOffset? NextAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public bool Active { get; set; }
    public string Status { get; set; } = "Scheduled";
}

public sealed class Spreadsheet
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public required string Name { get; set; }
    public required byte[] Content { get; set; }
}

public sealed class Message : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public long? PlanId { get; set; }
    public long ProviderId { get; set; }
    public required string Nature { get; set; }
    public required string Phone { get; set; }
    public required string Text { get; set; }
    public required string DedupKey { get; set; }
    public string Status { get; set; } = "Queued";
    public string? ProviderReference { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
}

public sealed class PanelActivity : IScoped
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public long? UserId { get; set; }
    public long? EntityId { get; set; }
    public required string Operation { get; set; }
    public required string Outcome { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PlanTag
{
    public long PlanId { get; set; }
    public long TagId { get; set; }
}
