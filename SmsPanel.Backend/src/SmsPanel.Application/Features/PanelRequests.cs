using MediatR;

namespace SmsPanel.Application;

public sealed record ListEntries(string Module, Scope Scope, string? Search, long? TagId) : IRequest<Page<Entry>>;
public sealed record SaveEntry(string Module, long? Id, EntryInput Input, Actor Actor) : IRequest<long>;
public sealed record PreviewAudience(QueryInput Input, Actor Actor) : IRequest<QueryResult>;
public sealed record SendMessage(SendInput Input, string Key, Actor Actor) : IRequest<long>;

public sealed class PanelHandlers(IPanelRepository repository) :
    IRequestHandler<ListEntries, Page<Entry>>, IRequestHandler<SaveEntry, long>,
    IRequestHandler<PreviewAudience, QueryResult>, IRequestHandler<SendMessage, long>
{
    public Task<Page<Entry>> Handle(ListEntries r, CancellationToken ct) => repository.List(r.Module, r.Scope, r.Search, r.TagId, ct);
    public Task<long> Handle(SaveEntry r, CancellationToken ct) => repository.Save(r.Module, r.Id, r.Input, r.Actor, ct);
    public Task<QueryResult> Handle(PreviewAudience r, CancellationToken ct) => repository.Preview(r.Input, r.Actor, ct);
    public Task<long> Handle(SendMessage r, CancellationToken ct) => repository.Send(r.Input, r.Key, r.Actor, ct);
}
