// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

internal sealed class StudentFeedSource
{
    // #3200 / ADR-0014 — this is «Актуальне»'s followed-teachers leg (DefaultActiveFeedStore's
    // `actual:followed-teachers`). It predates StudentClient's own migration (#3455): back then injecting
    // the client bound its circuit DbContext here, loading this leg while the ring build read the same
    // context raced, and SafeLoadAsync degraded it to empty — the followed teachers' slots vanished
    // silently (#3200). The client now scopes each operation itself, so this scope is no longer what
    // isolates the leg; it is kept because resolving per load also keeps THIS source free of any
    // circuit-lifetime field, which is the property the guard asserts.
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
