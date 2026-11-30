using System.Text.Json;

namespace SmsPanel.Application;

public sealed record Page<T>(IReadOnlyList<T> Items, long? Next);
public sealed record Entry(long Id, long DepartmentId, string Title, bool Active, object Details);
public sealed record EntryInput(long DepartmentId, string Title, bool Active, JsonElement Details);
public sealed record QueryInput(long DepartmentId, string Sql, Dictionary<string, JsonElement> Parameters);
public sealed record QueryResult(string[] Columns, List<Dictionary<string, object?>> Rows);
public sealed record ProviderOperation(string Method, string Url, Dictionary<string,string>? Params = null,
    Dictionary<string,string>? Headers = null, string? Body = null, string? SuccessPath = null, string? ReferencePath = null,
    string? AuthType = null, string? AuthValue = null);
public sealed record ProviderSettings(ProviderOperation SendMessage, ProviderOperation? GetDeliveryStatus,
    ProviderOperation? GetBalance);
public sealed record SheetMap(string Sheet, string PhoneColumn, string TextColumn);
public sealed record PlanInput(long MessageTypeId, string Source, long? AudienceId, long? TemplateId,
    long? SpreadsheetId, SheetMap[]? Sheets, Dictionary<string,JsonElement>? Parameters, long[] ProviderIds,
    string Schedule, DateTimeOffset? StartAt, DateTimeOffset? EndAt, int IntervalSeconds, int[]? Days,
    TimeOnly? From, TimeOnly? Until, int? RecipientLimit, long[]? Tags);
public sealed record SendInput(long DepartmentId, long ProviderId, long MessageTypeId, string Phone, string Text);
public sealed record SheetInfo(string Name, string[] Columns);
public sealed record SpreadsheetInfo(long Id, string Name, IReadOnlyList<SheetInfo> Sheets);

public interface IPanelRepository
{
    Task<Page<Entry>> List(string module, Scope scope, string? search, long? tagId, CancellationToken ct);
    Task<long> Save(string module, long? id, EntryInput input, Actor actor, CancellationToken ct);
    Task<QueryResult> Preview(QueryInput input, Actor actor, CancellationToken ct);
    Task<long> Send(SendInput input, string key, Actor actor, CancellationToken ct);
}
public interface ISpreadsheetService
{
    Task<SpreadsheetInfo> Upload(long departmentId, string name, Stream content, Actor actor, CancellationToken ct);
}

public sealed class PanelException(string code, int status = 400) : Exception(code)
{
    public int Status { get; } = status;
}

public interface IPlanValidation
{
    Task ValidateSpreadsheet(long spreadsheetId, long departmentId, SheetMap[] sheets, CancellationToken ct);
}

public static class PanelRules
{
    public static readonly System.Text.RegularExpressions.Regex Mobile = new(@"^09[0-9]{9}$",
        System.Text.RegularExpressions.RegexOptions.NonBacktracking);
    public static readonly System.Text.RegularExpressions.Regex Variable = new(@"{([A-Za-z_][A-Za-z_0-9]*)}",
        System.Text.RegularExpressions.RegexOptions.NonBacktracking);
    public static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

    public static DateTimeOffset? NextRun(PlanInput plan, string nature, DateTimeOffset now, bool first)
    {
        DateTimeOffset? candidate = plan.Schedule switch
        {
            "Once" => first ? plan.StartAt : null,
            "Poll" => first ? plan.StartAt ?? now : now.AddSeconds(plan.IntervalSeconds),
            "Weekly" => first && plan.StartAt > now ? plan.StartAt : now,
            _ => null
        };
        if (candidate is not { } due) return null;
        var constrained = nature == "Promotional" || plan.Schedule == "Weekly";
        if (!constrained) return plan.EndAt is { } end && due > end ? null : due;
        var local = TimeZoneInfo.ConvertTime(due, Tehran);
        var date = DateOnly.FromDateTime(local.DateTime);
        for (var i = 0; i < 8; i++, date = date.AddDays(1))
        {
            if (plan.Days?.Contains((int)date.DayOfWeek) != true) continue;
            var start = date.ToDateTime(plan.From!.Value);
            var windowStart = new DateTimeOffset(start, Tehran.GetUtcOffset(start));
            var windowEnd = windowStart + (plan.Until!.Value - plan.From.Value);
            var result = due > windowStart ? due : windowStart;
            if (result < windowEnd) return plan.EndAt is { } last && result > last ? null : result;
        }
        return null;
    }
}
