using System.Diagnostics;
using System.Diagnostics.Metrics;
using MediatR;

namespace SmsPanel.Application;

public sealed class RequestMetrics<TRequest,TResponse> : IPipelineBehavior<TRequest,TResponse> where TRequest : notnull
{
    private static readonly Meter Meter = new("SmsPanel.Application");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("sms.panel.request.duration","ms");

    public async Task<TResponse> Handle(TRequest request,RequestHandlerDelegate<TResponse> next,CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        try { return await next(ct); }
        finally
        {
            Duration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string,object?>("request",typeof(TRequest).Name));
        }
    }
}
