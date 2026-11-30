using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmsPanel.Application;

namespace SmsPanel.Api;

[ApiController,Authorize,Route("api")]
public sealed class PanelController(ISender sender,ISpreadsheetService sheets) : ControllerBase
{
    private Actor Actor => new(long.Parse(User.FindFirst("sub")!.Value),
        long.Parse(User.FindFirst("department")!.Value),User.FindFirst("role")!.Value);

    [HttpGet("modules/{module}")]
    public Task<Page<Entry>> List(string module,[FromQuery] long? departmentId,[FromQuery] long? before,[FromQuery] long? tagId,
        [FromQuery] int limit = 25,[FromQuery] string? search = null,CancellationToken ct = default) =>
        sender.Send(new ListEntries(module,new(Actor,departmentId,before,limit),search,tagId),ct);

    [HttpPost("modules/{module}")]
    public async Task<IActionResult> Create(string module,EntryInput input,CancellationToken ct)
    {
        var id = await sender.Send(new SaveEntry(module,null,input,Actor),ct);
        return StatusCode(201,new { id });
    }

    [HttpPut("modules/{module}/{id:long}")]
    public async Task<IActionResult> Update(string module,long id,EntryInput input,CancellationToken ct)
    {
        await sender.Send(new SaveEntry(module,id,input,Actor),ct);
        return NoContent();
    }

    [HttpPost("audiences/preview")]
    public Task<QueryResult> Preview(QueryInput input,CancellationToken ct) => sender.Send(new PreviewAudience(input,Actor),ct);

    [HttpPost("spreadsheets"),RequestSizeLimit(8_100_000)]
    public async Task<SpreadsheetInfo> Upload([FromForm] long departmentId,IFormFile file,CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await sheets.Upload(departmentId,file.FileName,stream,Actor,ct);
    }

    [HttpPost("messages/send")]
    public async Task<IActionResult> Send(SendInput input,[FromHeader(Name="Idempotency-Key")] string key,CancellationToken ct) =>
        Accepted(new { id = await sender.Send(new SendMessage(input,key,Actor),ct) });
}
