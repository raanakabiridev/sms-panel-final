using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using SmsPanel.Application;

namespace SmsPanel.Api;

public sealed class PanelErrors(ILogger<PanelErrors> logger,IStringLocalizer<PanelErrors> strings) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context,Exception error,CancellationToken ct)
    {
        var (code,status) = error switch
        {
            PanelException p => (p.Message,p.Status),
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => ("Conflict",409),
            _ => ("Unexpected",500)
        };
        if (status >= 500) logger.LogError("Request {Trace} failed with {ErrorType}",context.TraceIdentifier,error.GetType().Name);
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,Title = strings[code],Type = $"urn:sms-panel:{code}",Extensions = { ["traceId"] = context.TraceIdentifier }
        },options:null,contentType:"application/problem+json",cancellationToken:ct);
        return true;
    }
}
