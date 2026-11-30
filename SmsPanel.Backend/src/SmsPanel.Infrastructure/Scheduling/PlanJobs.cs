using System.Globalization;
using System.Text.Json;
using Hangfire;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmsPanel.Application;
using SmsPanel.Domain;
using SmsPanel.Persistence;

namespace SmsPanel.Infrastructure;

public sealed class PlanJobs(PanelDb db, AudienceReader reader, SpreadsheetService spreadsheets, IPublishEndpoint bus,
    IBackgroundJobClient jobs, ILogger<PlanJobs> logger)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Queue("scheduler")]
    public async Task FindDue(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var due = await db.Plans.AsNoTracking().Where(x => x.Active && x.Schedule != "Poll" && x.NextAt <= now &&
            (x.LeaseUntil == null || x.LeaseUntil < now)).OrderBy(x => x.NextAt).Select(x => x.Id).Take(100).ToListAsync(ct);
        foreach (var id in due) jobs.Enqueue<PlanJobs>(x => x.Run(id,CancellationToken.None));
        await db.Sessions.Where(x => x.ExpiresAt < now).ExecuteDeleteAsync(ct);
        await db.Messages.Where(x => x.Status == "Sending" && x.StartedAt < now.AddMinutes(-5))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status,"Unknown"),ct);
        var deferred = await db.Messages.Where(x => x.Status == "Deferred" && x.StartedAt <= now).OrderBy(x => x.StartedAt)
            .Select(x => new { x.Id, x.Nature }).Take(500).ToListAsync(ct);
        foreach (var item in deferred)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (await db.Messages.Where(x => x.Id == item.Id && x.Status == "Deferred")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status,"Queued"),ct) != 0)
            {
                if (item.Nature == "Promotional") await bus.Publish(new PromotionalDispatch(item.Id),ct);
                else await bus.Publish(new TransactionalDispatch(item.Id),ct);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        }
    }

    [Queue("plans"),AutomaticRetry(Attempts = 0)]
    public async Task Run(long id,CancellationToken stopping)
    {
        var start = DateTimeOffset.UtcNow;
        var lease = start.AddMinutes(10);
        if (await db.Plans.Where(x => x.Id == id && x.Active && x.NextAt <= start && (x.LeaseUntil == null || x.LeaseUntil < start))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntil,lease).SetProperty(x => x.Status,"Preparing"),stopping) != 1) return;

        var plan = await db.Plans.AsNoTracking().SingleAsync(x => x.Id == id,stopping);
        var config = JsonSerializer.Deserialize<PlanInput>(plan.Configuration,Json)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));
        var ct = timeout.Token;
        var status = "Prepared";
        try
        {
            var batch = new List<Message>(200);
            var slot = plan.Schedule == "Poll" ? "poll" : plan.NextAt!.Value.UtcTicks.ToString(CultureInfo.InvariantCulture);
            await foreach (var item in Recipients(plan,config,ct))
            {
                if (string.IsNullOrEmpty(item.Key) || !PanelRules.Mobile.IsMatch(item.Phone) || string.IsNullOrWhiteSpace(item.Text) ||
                    item.Text.Length > 1600) continue;
                batch.Add(new Message { DepartmentId = plan.DepartmentId, PlanId = plan.Id, ProviderId = config.ProviderIds[0],
                    Nature = plan.Nature, Phone = item.Phone, Text = item.Text, DedupKey = PanelRepository.Hash($"plan:{id}:{slot}:{item.Key}") });
                if (batch.Count < 200) continue;
                await Flush(plan,config,batch,ct);
                batch.Clear();
            }
            if (batch.Count > 0) await Flush(plan,config,batch,ct);
        }
        catch (Exception e) when (!stopping.IsCancellationRequested)
        {
            logger.LogWarning("Plan {PlanId} preparation failed with {Type}",id,e.GetType().Name);
            status = "Failed";
        }
        var now = DateTimeOffset.UtcNow;
        var next = PanelRules.NextRun(config,plan.Nature,plan.Schedule == "Weekly" ? NextLocalDate(now) : now,false);
        await db.Plans.Where(x => x.Id == id && x.LeaseUntil == lease)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAt,next).SetProperty(x => x.LeaseUntil,(DateTimeOffset?)null)
                .SetProperty(x => x.Status,status),stopping);
    }

    private static DateTimeOffset NextLocalDate(DateTimeOffset now)
    {
        var next = TimeZoneInfo.ConvertTime(now,PanelRules.Tehran).Date.AddDays(1);
        return new DateTimeOffset(next,PanelRules.Tehran.GetUtcOffset(next));
    }

    private async Task Flush(SendingPlan plan,PlanInput config,List<Message> batch,CancellationToken ct)
    {
        var keys = batch.Select(x => x.DedupKey).ToArray();
        var existing = (await db.Messages.Where(x => x.DepartmentId == plan.DepartmentId && keys.Contains(x.DedupKey))
            .Select(x => x.DedupKey).ToListAsync(ct)).ToHashSet();
        var counts = new Dictionary<string,int>();
        if (config.RecipientLimit.HasValue)
        {
            var phones = batch.Select(x => x.Phone).Distinct().ToArray();
            counts = await db.Messages.Where(x => x.PlanId == plan.Id && phones.Contains(x.Phone) && x.Status != "Failed")
                .GroupBy(x => x.Phone).Select(g => new { Phone = g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Phone,x => x.Total,ct);
        }
        var fresh = new List<Message>();
        foreach (var message in batch)
        {
            if (!existing.Add(message.DedupKey)) continue;
            if (config.RecipientLimit is int cap)
            {
                var count = counts.GetValueOrDefault(message.Phone);
                if (count >= cap) continue;
                counts[message.Phone] = count + 1;
            }
            fresh.Add(message);
        }
        if (fresh.Count == 0) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Messages.AddRange(fresh);
        await db.SaveChangesAsync(ct);
        foreach (var message in fresh)
        {
            if (plan.Nature == "Promotional") await bus.Publish(new PromotionalDispatch(message.Id),ct);
            else await bus.Publish(new TransactionalDispatch(message.Id),ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async IAsyncEnumerable<(string Key,string Phone,string Text)> Recipients(SendingPlan plan,PlanInput config,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        if (plan.Source == "Excel")
        {
            using var book = SpreadsheetService.Open(await spreadsheets.Load(config.SpreadsheetId!.Value,plan.DepartmentId,ct));
            foreach (var sheet in config.Sheets!)
                foreach (var row in SpreadsheetService.ReadSheet(book,sheet))
                {
                    ct.ThrowIfCancellationRequested();
                    yield return row;
                }
            yield break;
        }
        var aud = await db.Audiences.AsNoTracking().SingleAsync(x => x.Id == config.AudienceId && x.Active && x.DepartmentId == plan.DepartmentId,ct);
        var tpl = await db.Templates.AsNoTracking().SingleAsync(x => x.Id == config.TemplateId && x.Active &&
            x.DepartmentId == plan.DepartmentId && x.MessageTypeId == config.MessageTypeId,ct);
        await foreach (var row in reader.Read(new(plan.DepartmentId,aud.Sql,config.Parameters ?? []),250001,ct))
        {
            if (!row.TryGetValue(aud.KeyColumn,out var key) || !row.TryGetValue(aud.PhoneColumn,out var phone) ||
                PanelRules.Variable.Matches(tpl.Text).Any(x => !row.ContainsKey(x.Groups[1].Value)))
                throw new PanelException("InvalidPlan");
            yield return (Convert.ToString(key,CultureInfo.InvariantCulture) ?? "",
                Convert.ToString(phone,CultureInfo.InvariantCulture)?.Trim() ?? "",
                PanelRules.Variable.Replace(tpl.Text,m => Convert.ToString(row[m.Groups[1].Value],CultureInfo.InvariantCulture) ?? ""));
        }
    }
}
