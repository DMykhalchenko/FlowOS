using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

internal sealed class StudentFeedSource
{
    // #3200 / ADR-0014 — this is «Актуальне»'s followed-teachers leg (DefaultActiveFeedStore's
    // `actual:followed-teachers`). IStudentClient (StudentClient) is not yet scope-isolated, so injecting it
    // binds its circuit DbContext here; loading this leg while the ring build reads the same context raced and
    // SafeLoadAsync degraded it to empty — the followed teachers' slots vanished silently (#3200). Resolving
    // the client from a fresh child scope per load gives it a fresh context, isolating this leg without
    // waiting on the full StudentClient migration.
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<IStudentClient>();
        // IReadOnlyList<out T> is covariant — StudentFeedItemDto : IEventFeedItem is a valid upcast.
        IReadOnlyList<IEventFeedItem> items = await client.GetFeedAsync(actorId, from, to, CancellationToken.None);
        return items;
    }
}
