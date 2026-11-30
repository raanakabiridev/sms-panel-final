using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmsPanel.Domain;
using SmsPanel.Persistence;

namespace SmsPanel.Infrastructure;

public sealed class ActivityBuffer(IServiceScopeFactory scopes, ILogger<ActivityBuffer> logger) : BackgroundService
{
    private readonly Channel<PanelActivity> channel = Channel.CreateBounded<PanelActivity>(
        new BoundedChannelOptions(8192) { SingleReader = true });
    private long dropped;

    public void TryWrite(PanelActivity activity)
    {
        if (!channel.Writer.TryWrite(activity)) Interlocked.Increment(ref dropped);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<PanelActivity>(250);
        while (await channel.Reader.WaitToReadAsync(stoppingToken))
        {
            await Task.Delay(100,stoppingToken);
            while (batch.Count < 250 && channel.Reader.TryRead(out var activity)) batch.Add(activity);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<PanelDb>();
                await BulkWrite(db,batch,stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                Interlocked.Add(ref dropped,batch.Count);
                logger.LogWarning("Activity batch could not be stored. {ErrorType}",e.GetType().Name);
            }
            batch.Clear();
            var lost = Interlocked.Exchange(ref dropped,0);
            if (lost > 0) logger.LogWarning("Dropped {Count} non-audit activities",lost);
        }
    }
    private static async Task BulkWrite(PanelDb db,List<PanelActivity> batch,CancellationToken ct)
    {
        using var rows = new DataTable();
        rows.Columns.Add(nameof(PanelActivity.DepartmentId),typeof(long));
        rows.Columns.Add(nameof(PanelActivity.UserId),typeof(long));
        rows.Columns.Add(nameof(PanelActivity.EntityId),typeof(long));
        rows.Columns.Add(nameof(PanelActivity.Operation),typeof(string));
        rows.Columns.Add(nameof(PanelActivity.Outcome),typeof(string));
        rows.Columns.Add(nameof(PanelActivity.CorrelationId),typeof(string));
        rows.Columns.Add(nameof(PanelActivity.CreatedAt),typeof(DateTimeOffset));
        foreach (var item in batch)
            rows.Rows.Add(item.DepartmentId,item.UserId,item.EntityId,item.Operation,item.Outcome,item.CorrelationId,item.CreatedAt);
        await db.Database.OpenConnectionAsync(ct);
        using var writer = new SqlBulkCopy((SqlConnection)db.Database.GetDbConnection(),SqlBulkCopyOptions.CheckConstraints,null)
        {
            DestinationTableName = "dbo.ML_Activities",
            BatchSize = 250,
            BulkCopyTimeout = 10
        };
        foreach (DataColumn column in rows.Columns) writer.ColumnMappings.Add(column.ColumnName,column.ColumnName);
        await writer.WriteToServerAsync(rows,ct);
    }
}
