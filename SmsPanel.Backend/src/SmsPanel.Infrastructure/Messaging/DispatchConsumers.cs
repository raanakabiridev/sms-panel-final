using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SmsPanel.Application;
using SmsPanel.Persistence;
using StackExchange.Redis;

namespace SmsPanel.Infrastructure;

public sealed class TransactionalConsumer(DispatchService dispatch) : IConsumer<TransactionalDispatch>
{
    public Task Consume(ConsumeContext<TransactionalDispatch> context) => dispatch.Run(context.Message.MessageId,context.CancellationToken);
}

public sealed class PromotionalConsumer(DispatchService dispatch) : IConsumer<PromotionalDispatch>
{
    public Task Consume(ConsumeContext<PromotionalDispatch> context) => dispatch.Run(context.Message.MessageId,context.CancellationToken);
}

public sealed class DispatchService(PanelDb db,ProviderClient http,IDataProtectionProvider protection,
    IConnectionMultiplexer redis,IConfiguration config,ActivityBuffer activities)
{
    public async Task Run(long id,CancellationToken ct)
    {
        var message = await db.Messages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Status == "Queued",ct);
        if (message is null) return;
        var now = DateTimeOffset.UtcNow;
        PlanInput? plan = null;
        if (message.PlanId is long planId)
        {
            var saved = await db.Plans.AsNoTracking().SingleAsync(x => x.Id == planId,ct);
            plan = JsonSerializer.Deserialize<PlanInput>(saved.Configuration,PlanJobs.Json);
        }
        if (message.Nature == "Promotional")
        {
            var policy = plan! with { Schedule = "Weekly", StartAt = now };
            var allowed = PanelRules.NextRun(policy,message.Nature,now,true);
            if (allowed is null || allowed > now)
            {
                await db.Messages.Where(x => x.Id == id && x.Status == "Queued").ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status,allowed == null ? "Failed" : "Deferred").SetProperty(x => x.StartedAt,allowed),ct);
                return;
            }
        }
        if (await db.Messages.Where(x => x.Id == id && x.Status == "Queued").ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status,"Sending").SetProperty(x => x.StartedAt,now),ct) != 1) return;

        var ids = plan?.ProviderIds ?? [message.ProviderId];
        var outcome = new Delivery("Failed");
        var used = message.ProviderId;
        foreach (var providerId in ids)
        {
            var protectedConfig = await db.Providers.Where(x => x.Id == providerId && x.DepartmentId == message.DepartmentId && x.Active)
                .Select(x => x.ProtectedConfiguration).SingleOrDefaultAsync(ct);
            if (string.IsNullOrEmpty(protectedConfig)) continue;
            ProviderSettings settings;
            try
            {
                var data = protection.CreateProtector("SMS.Provider.v1").Unprotect(protectedConfig);
                settings = JsonSerializer.Deserialize<ProviderSettings>(data,PlanJobs.Json)!;
            }
            catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException) { continue; }
            var max = Math.Clamp(config.GetValue("Sms:ProviderPerSecond",20),1,1000);
            try
            {
                var bucket = await redis.GetDatabase().ScriptEvaluateAsync("""
                    local n = redis.call('INCR',KEYS[1])
                    if n == 1 then redis.call('EXPIRE',KEYS[1],3) end
                    return n
                    """,[$"ml:provider:{providerId}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"],[]);
                if ((long)bucket > max)
                {
                    await db.Messages.Where(x => x.Id == id && x.Status == "Sending")
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status,"Deferred").SetProperty(x => x.StartedAt,now.AddSeconds(2)),ct);
                    return;
                }
            }
            catch (RedisException)
            {
                await db.Messages.Where(x => x.Id == id && x.Status == "Sending")
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status,"Deferred").SetProperty(x => x.StartedAt,now.AddMinutes(1)),ct);
                return;
            }
            used = providerId;
            outcome = await http.Send(settings.SendMessage,message.Phone,message.Text,ct);
            if (outcome.Status != "Failed") break;
        }
        await db.Messages.Where(x => x.Id == id && x.Status == "Sending").ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status,outcome.Status).SetProperty(x => x.ProviderReference,outcome.Reference)
            .SetProperty(x => x.ProviderId,used),CancellationToken.None);
        activities.TryWrite(PanelRepository.Audit(null,"messages.dispatch",id,message.DepartmentId,outcome.Status));
    }
}
