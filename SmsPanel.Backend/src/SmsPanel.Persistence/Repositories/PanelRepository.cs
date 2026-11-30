using System.Diagnostics;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmsPanel.Application;
using SmsPanel.Domain;

namespace SmsPanel.Persistence;

public sealed record TransactionalDispatch(long MessageId);
public sealed record PromotionalDispatch(long MessageId);

public sealed class PanelRepository(PanelDb db, AudienceReader reader, IPublishEndpoint bus,
    IDataProtectionProvider protection, IPlanValidation planValidation) : IPanelRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] CatalogKinds = ["message-types", "sending-methods", "tags"];

    public Task<Page<Entry>> List(string module, Scope scope, string? search, long? tagId, CancellationToken ct)
    {
        var q = (search ?? "").Trim();
        var before = scope.Before ?? long.MaxValue;
        return module switch
        {
            "departments" => Page(db.Departments.Where(x => x.Id < before && (scope.Actor.IsAdmin || x.Id == scope.Actor.DepartmentId)
                && (q == "" || x.Title.Contains(q))).OrderByDescending(x => x.Id),
                x => new Entry(x.Id, x.Id, x.Title, true, new { }), scope, ct),
            "users" when scope.Actor.IsAdmin => Page(scope.Apply(db.Users).Where(x => x.Id < before && (q == "" || x.Name.Contains(q)))
                .OrderByDescending(x => x.Id), x => new Entry(x.Id,x.DepartmentId,x.Name,x.Active,new { x.Phone,x.Role }),scope,ct),
            "audiences" => Page(scope.Apply(db.Audiences).Where(x => x.Id < before && (q == "" || x.Title.Contains(q)))
                .OrderByDescending(x => x.Id), x => new Entry(x.Id,x.DepartmentId,x.Title,x.Active,
                    new { x.Sql,x.PhoneColumn,x.KeyColumn,x.Columns }),scope,ct),
            "templates" => Page(scope.Apply(db.Templates).Where(x => x.Id < before && (q == "" || x.Title.Contains(q)))
                .OrderByDescending(x => x.Id), x => new Entry(x.Id,x.DepartmentId,x.Title,x.Active,new { x.Text,x.MessageTypeId }),scope,ct),
            "providers" or "provider-api" => Page(scope.Apply(db.Providers).Where(x => x.Id < before && (q == "" || x.Title.Contains(q)))
                .OrderByDescending(x => x.Id),x => new Entry(x.Id,x.DepartmentId,x.Title,x.Active,new { Configured = x.ProtectedConfiguration != "" }),scope,ct),
            "plans" or "plan-reports" => Page(scope.Apply(db.Plans).Where(x => x.Id < before && (q == "" || x.Title.Contains(q)) &&
                    (tagId == null || db.PlanTags.Any(t => t.PlanId == x.Id && t.TagId == tagId)))
                .OrderByDescending(x => x.Id),x => new Entry(x.Id,x.DepartmentId,x.Title,x.Active,
                    new { x.Source,x.Nature,x.Schedule,x.NextAt,x.Status }),scope,ct),
            "messages" or "failed" => Page(scope.Apply(db.Messages).Where(x => x.Id < before &&
                    (module != "failed" || x.Status == "Failed" || x.Status == "Unknown") &&
                    (q == "" || x.Phone == q)).OrderByDescending(x => x.Id),
                x => new Entry(x.Id,x.DepartmentId,x.Phone,true,new { x.Status,x.CreatedAt,x.ProviderReference,x.PlanId }),scope,ct),
            "activities" => Page(scope.Apply(db.Activities).Where(x => x.Id < before && (q == "" || x.Operation == q))
                .OrderByDescending(x => x.Id), x => new Entry(x.Id,x.DepartmentId,x.Operation,true,
                    new { x.UserId,x.EntityId,x.Outcome,x.CreatedAt,x.CorrelationId }),scope,ct),
            _ when CatalogKinds.Contains(module) => Page(scope.Apply(db.Catalog).Where(x => x.Kind == module &&
                    x.Id < before && (q == "" || x.Title.Contains(q))).OrderByDescending(x => x.Id),
                x => new Entry(x.Id,x.DepartmentId,x.Title,x.Active,new { x.Nature }),scope,ct),
            _ => throw new PanelException("NotFound",404)
        };
    }

    private static async Task<Page<Entry>> Page<T>(IQueryable<T> query, Expression<Func<T, Entry>> project,
        Scope scope, CancellationToken ct) where T : class
    {
        var items = await query.AsNoTracking().Take(scope.PageSize + 1).Select(project).ToListAsync(ct);
        if (items.Count <= scope.PageSize) return new(items, null);
        items.RemoveAt(scope.PageSize);
        return new(items, items[^1].Id);
    }

    public async Task<QueryResult> Preview(QueryInput input, Actor actor, CancellationToken ct)
    {
        DemandWrite(actor, input.DepartmentId);
        try
        {
            var rows = new List<Dictionary<string,object?>>(20);
            await foreach (var row in reader.Read(input, 20, ct)) rows.Add(row);
            return new(rows.FirstOrDefault()?.Keys.ToArray() ?? [], rows);
        }
        catch (SqlException) { throw new PanelException("InvalidQuery"); }
    }

    public async Task<long> Save(string module, long? id, EntryInput input, Actor actor, CancellationToken ct)
    {
        DemandWrite(actor, input.DepartmentId);
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > 160)
            throw new PanelException("InvalidInput");
        var title = input.Title.Trim();
        if (module is "users" or "departments" or "providers" or "provider-api" && !actor.IsAdmin)
            throw new PanelException("Forbidden",403);
        if (module != "departments" && !await db.Departments.AnyAsync(x => x.Id == input.DepartmentId, ct))
            throw new PanelException("NotFound",404);
        Func<long> result;
        long[]? tags = null;
        switch (module)
        {
            case "departments":
                var dep = await Find(db.Departments,id,ct);
                if (dep is null) db.Add(dep = new Department { Title = title });
                dep.Title = title;
                result = () => dep.Id;
                break;
            case "users":
                var userInfo = Details<UserInput>(input);
                if (userInfo.Phone is null || !PanelRules.Mobile.IsMatch(userInfo.Phone) || userInfo.Role is not ("Admin" or "Operator" or "Viewer"))
                    throw new PanelException("InvalidInput");
                var user = await ScopedFind(db.Users,id,input.DepartmentId,ct);
                if (user?.Id == actor.Id && (!input.Active || userInfo.Role != "Admin" || userInfo.Phone != user.Phone))
                    throw new PanelException("InvalidInput");
                if (user is null) db.Add(user = new User { Name = title, Phone = userInfo.Phone, Role = userInfo.Role, DepartmentId = input.DepartmentId });
                user.Name = title; user.Phone = userInfo.Phone; user.Role = userInfo.Role; user.Active = input.Active;
                result = () => user.Id;
                break;
            case "audiences":
                var a = Details<AudienceInput>(input);
                var preview = await Preview(new(input.DepartmentId,a.Sql,a.Parameters),actor,ct);
                if (preview.Rows.Count == 0 || string.IsNullOrWhiteSpace(a.PhoneColumn) || string.IsNullOrWhiteSpace(a.KeyColumn) ||
                    !preview.Columns.Contains(a.PhoneColumn,StringComparer.OrdinalIgnoreCase) ||
                    !preview.Columns.Contains(a.KeyColumn,StringComparer.OrdinalIgnoreCase))
                    throw new PanelException("InvalidQuery");
                var aud = await ScopedFind(db.Audiences,id,input.DepartmentId,ct);
                if (aud is null) db.Add(aud = new Audience { DepartmentId = input.DepartmentId, Title = title, Sql = a.Sql,
                    KeyColumn = a.KeyColumn, PhoneColumn = a.PhoneColumn, Columns = "" });
                aud.Title = title; aud.Sql = a.Sql; aud.KeyColumn = a.KeyColumn; aud.PhoneColumn = a.PhoneColumn;
                aud.Columns = JsonSerializer.Serialize(preview.Columns,Json); aud.Active = input.Active;
                result = () => aud.Id;
                break;
            case "templates":
                var t = Details<TemplateInput>(input);
                if (string.IsNullOrWhiteSpace(t.Text) || t.Text.Length > 1600) throw new PanelException("InvalidInput");
                await GetType(t.MessageTypeId,input.DepartmentId,ct);
                var tpl = await ScopedFind(db.Templates,id,input.DepartmentId,ct);
                if (tpl is null) db.Add(tpl = new Template { DepartmentId = input.DepartmentId, Title = title, Text = t.Text });
                tpl.Title = title; tpl.Text = t.Text; tpl.MessageTypeId = t.MessageTypeId; tpl.Active = input.Active;
                result = () => tpl.Id;
                break;
            case "providers":
            case "provider-api":
                var provider = await ScopedFind(db.Providers,id,input.DepartmentId,ct);
                if (provider is null)
                    db.Add(provider = new Provider { DepartmentId = input.DepartmentId, Title = title, ProtectedConfiguration = "" });
                if (input.Details.ValueKind == JsonValueKind.Object && input.Details.TryGetProperty("sendMessage",out _))
                {
                    var settings = Details<ProviderSettings>(input);
                    if (settings.SendMessage is null) throw new PanelException("InvalidInput");
                    foreach (var op in new[] { settings.SendMessage,settings.GetBalance,settings.GetDeliveryStatus }.OfType<ProviderOperation>())
                        if (op.Method is not ("GET" or "POST" or "PUT") ||
                            !Uri.TryCreate(op.Url,UriKind.Absolute,out var url) || url.Scheme != "https" || url.UserInfo.Length != 0)
                            throw new PanelException("InvalidInput");
                    provider.ProtectedConfiguration = protection.CreateProtector("SMS.Provider.v1")
                        .Protect(JsonSerializer.Serialize(settings,Json));
                }
                provider.Title = title; provider.Active = input.Active;
                result = () => provider.Id;
                break;
            case "plans":
                if (id.HasValue) throw new PanelException("InvalidInput");
                var p = Details<PlanInput>(input);
                var plan = await BuildPlan(p,input,title,ct);
                db.Add(plan); result = () => plan.Id; tags = p.Tags;
                break;
            default:
                if (!CatalogKinds.Contains(module)) throw new PanelException("NotFound",404);
                var item = await ScopedFind(db.Catalog,id,input.DepartmentId,ct);
                if (item is not null && item.Kind != module) throw new PanelException("NotFound",404);
                var nature = module == "message-types" ? Details<CatalogInput>(input).Nature : null;
                if (module == "message-types" && nature is not ("Transactional" or "Promotional"))
                    throw new PanelException("InvalidInput");
                if (item is null) db.Add(item = new CatalogEntry { DepartmentId = input.DepartmentId, Kind = module, Title = title });
                item.Title = title; item.Active = input.Active; item.Nature = nature;
                result = () => item.Id;
                break;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        if (tags is not null)
            db.PlanTags.AddRange(tags.Distinct().Select(tag => new PlanTag { PlanId = result(), TagId = tag }));
        db.Activities.Add(Audit(actor, module + (id.HasValue ? ".update" : ".create"),result(),
            module == "departments" ? result() : input.DepartmentId));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result();
    }

    private async Task<SendingPlan> BuildPlan(PlanInput p, EntryInput input, string title, CancellationToken ct)
    {
        var dep = input.DepartmentId;
        var nature = await GetType(p.MessageTypeId,dep,ct);
        var now = DateTimeOffset.UtcNow;
        if (p.ProviderIds is not { Length: > 0 and <= 10 } || p.ProviderIds.Distinct().Count() != p.ProviderIds.Length ||
            await db.Providers.CountAsync(x => p.ProviderIds.Contains(x.Id) && x.DepartmentId == dep &&
                x.Active && x.ProtectedConfiguration != "",ct) != p.ProviderIds.Length ||
            p.Source is not ("SQL" or "Excel") || p.Schedule is not ("Once" or "Weekly" or "Poll") ||
            (p.Schedule == "Poll" && (p.Source != "SQL" || p.IntervalSeconds is < 30 or > 86400)) ||
            (p.Schedule == "Once" && (p.StartAt is null || p.StartAt < now.AddMinutes(-1))) ||
            (p.EndAt.HasValue && (p.EndAt <= now || p.EndAt < p.StartAt)))
            throw new PanelException("InvalidPlan");
        if ((nature == "Promotional" || p.Schedule == "Weekly") &&
            (p.Days is not { Length: > 0 and <= 7 } || p.Days.Any(d => d is < 0 or > 6) ||
             p.From is null || p.Until is null || p.Until <= p.From))
            throw new PanelException("InvalidPlan");
        if (nature == "Promotional" && (p.StartAt is null || p.EndAt is null || p.RecipientLimit is null or < 1 or > 100))
            throw new PanelException("InvalidPlan");
        if (p.Tags is { Length: > 0 } && (
            p.Tags.Length > 30 || await db.Catalog.CountAsync(x => x.DepartmentId == dep && x.Active &&
                x.Kind == "tags" && p.Tags.Contains(x.Id),ct) != p.Tags.Distinct().Count()))
            throw new PanelException("InvalidPlan");
        if (p.Source == "SQL")
        {
            var aud = await db.Audiences.AsNoTracking().SingleOrDefaultAsync(x => x.Id == p.AudienceId && x.DepartmentId == dep && x.Active,ct);
            var tpl = await db.Templates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == p.TemplateId && x.DepartmentId == dep &&
                x.MessageTypeId == p.MessageTypeId && x.Active,ct);
            if (aud is null || tpl is null) throw new PanelException("InvalidPlan");
            var columns = JsonSerializer.Deserialize<string[]>(aud.Columns,Json)!;
            if (PanelRules.Variable.Matches(tpl.Text).Any(x => !columns.Contains(x.Groups[1].Value,StringComparer.OrdinalIgnoreCase)))
                throw new PanelException("InvalidPlan");
            await using var rows = reader.Read(new(dep,aud.Sql,p.Parameters ?? []),1,ct).GetAsyncEnumerator(ct);
            if (!await rows.MoveNextAsync()) throw new PanelException("InvalidPlan");
        }
        else
        {
            if (p.SpreadsheetId is not long spreadsheet || p.Sheets is not { Length: > 0 and <= 30 })
                throw new PanelException("InvalidPlan");
            await planValidation.ValidateSpreadsheet(spreadsheet,dep,p.Sheets,ct);
        }
        var due = PanelRules.NextRun(p,nature,now,true);
        if (due is null) throw new PanelException("InvalidPlan");
        return new SendingPlan { DepartmentId = dep, Title = title, Nature = nature, Source = p.Source,
            Schedule = p.Schedule, Configuration = JsonSerializer.Serialize(p,Json), Active = input.Active,
            NextAt = due };
    }

    public async Task<long> Send(SendInput input, string key, Actor actor, CancellationToken ct)
    {
        DemandWrite(actor,input.DepartmentId);
        if (string.IsNullOrWhiteSpace(key) || key.Length > 160 || input.Phone is null ||
            !PanelRules.Mobile.IsMatch(input.Phone) || string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 1600)
            throw new PanelException("InvalidInput");
        var nature = await GetType(input.MessageTypeId,input.DepartmentId,ct);
        if (nature != "Transactional") throw new PanelException("InvalidPlan");
        if (!await db.Providers.AnyAsync(x => x.Id == input.ProviderId && x.DepartmentId == input.DepartmentId &&
                x.Active && x.ProtectedConfiguration != "",ct)) throw new PanelException("NotFound",404);
        var hash = Hash("direct:" + key);
        var existing = await db.Messages.AsNoTracking().SingleOrDefaultAsync(x => x.DepartmentId == input.DepartmentId && x.DedupKey == hash,ct);
        if (existing is not null) return Match(existing,input);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var message = new Message { DepartmentId = input.DepartmentId, ProviderId = input.ProviderId, Nature = nature,
            Phone = input.Phone, Text = input.Text, DedupKey = hash };
        db.Messages.Add(message);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await tx.RollbackAsync(ct);
            db.Entry(message).State = EntityState.Detached;
            existing = await db.Messages.AsNoTracking().SingleAsync(x => x.DepartmentId == input.DepartmentId && x.DedupKey == hash,ct);
            return Match(existing,input);
        }
        await bus.Publish(new TransactionalDispatch(message.Id),ct);
        db.Activities.Add(Audit(actor,"messages.enqueue",message.Id,message.DepartmentId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return message.Id;
    }

    private static long Match(Message existing, SendInput input) =>
        existing.Phone == input.Phone && existing.Text == input.Text && existing.ProviderId == input.ProviderId
            ? existing.Id : throw new PanelException("Conflict",409);

    public static PanelActivity Audit(Actor? actor,string operation,long entityId,long department,string outcome = "Success") => new()
    {
        UserId = actor?.Id, DepartmentId = department, EntityId = entityId, Operation = operation, Outcome = outcome,
        CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N")
    };
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static void DemandWrite(Actor actor,long department)
    {
        if (!actor.CanWrite || !actor.CanAccess(department)) throw new PanelException("Forbidden",403);
    }
    private async Task<string> GetType(long id,long dep,CancellationToken ct) =>
        await db.Catalog.Where(x => x.Id == id && x.DepartmentId == dep && x.Kind == "message-types" && x.Active)
            .Select(x => x.Nature).SingleOrDefaultAsync(ct) ?? throw new PanelException("NotFound",404);
    private static async Task<T?> Find<T>(DbSet<T> set,long? id,CancellationToken ct) where T : class =>
        id is long key ? await set.FindAsync([key],ct) ?? throw new PanelException("NotFound",404) : null;
    private static async Task<T?> ScopedFind<T>(DbSet<T> set,long? id,long department,CancellationToken ct) where T : class, IScoped
    {
        var item = await Find(set,id,ct);
        if (item is not null && item.DepartmentId != department) throw new PanelException("NotFound",404);
        return item;
    }
    private static T Details<T>(EntryInput input)
    {
        if (input.Details.ValueKind != JsonValueKind.Object) throw new PanelException("InvalidInput");
        try { return input.Details.Deserialize<T>(Json) ?? throw new PanelException("InvalidInput"); }
        catch (JsonException) { throw new PanelException("InvalidInput"); }
    }
    private sealed record UserInput(string Phone,string Role);
    private sealed record AudienceInput(string Sql,string PhoneColumn,string KeyColumn,Dictionary<string,JsonElement> Parameters);
    private sealed record TemplateInput(string Text,long MessageTypeId);
    private sealed record CatalogInput(string Nature);
}
