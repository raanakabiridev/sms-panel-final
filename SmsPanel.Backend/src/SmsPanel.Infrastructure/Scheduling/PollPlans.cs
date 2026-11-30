using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmsPanel.Persistence;

namespace SmsPanel.Infrastructure;

public sealed class PollPlans(IServiceScopeFactory scopes,ILogger<PollPlans> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                var now = DateTimeOffset.UtcNow;
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<PanelDb>();
                var plans = await db.Plans.Where(x => x.Schedule == "Poll" && x.Active && x.NextAt <= now &&
                    (x.LeaseUntil == null || x.LeaseUntil < now)).OrderBy(x => x.NextAt).Select(x => x.Id).Take(24).ToListAsync(ct);
                await Parallel.ForEachAsync(plans,new ParallelOptions { MaxDegreeOfParallelism = 4,CancellationToken = ct },
                    async (id,token) =>
                    {
                        await using var planScope = scopes.CreateAsyncScope();
                        await planScope.ServiceProvider.GetRequiredService<PlanJobs>().Run(id,token);
                    });
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Polling cycle failed with {ErrorType}",e.GetType().Name);
            }
        }
    }
}
