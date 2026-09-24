// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// «Розклад» — the teacher's own upcoming booking-open slots.
internal sealed class TeacherFeedSource
{
    // #3574 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. This source loads on the same
    // circuit as the rest of /me/feed, so its handler's read raced the page's own queries on the one
    // Scoped DbContext: «A second operation was started on this context instance» out of
    // StudioInstructorRepository.GetByLinkedActorIdsAsync, and SafeLoadAsync degraded «Розклад» to an
    // empty cell rather than an error the reader could see. Each load runs in its own child scope.
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var feed = scope.ServiceProvider.GetRequiredService<GetTeacherFeedHandler>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var halls = scope.ServiceProvider.GetRequiredService<IHallRepository>();
        // #5565 — resolves its own child scope per operation, so this does not put a
        // circuit-lifetime DbContext back in the load (ADR-0014).
        var personAvatar = scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();

        var slots = await feed
            .HandleAsync(new GetTeacherFeedQuery(actorId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, tenants, halls, personAvatar, CancellationToken.None, taxonomy: taxonomy).ConfigureAwait(false);
    }
}
