// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// Host «Актуальне» commitments (#2100): the studio's OWN scheduled events — past held + future
// scheduled, non-cancelled — the host-facet analogue of StudentCommitmentFeedSource. The «Студія»
// lens keeps showing forward booking-open slots; this is the commitment timeline.
internal sealed class HostCommitmentFeedSource
{
    // #3200 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. Every EF DbContext is Scoped and
    // in Blazor Server one DI scope is the CIRCUIT, so a constructor-injected handler/repository shares its
    // context with every component on screen. This source loads «Актуальне» for the host facet WHILE the
    // ring build runs GetGroupsAsync (which reads the studio's Pro entitlement off the same PlatformDbContext
    // since #3181) — two operations on one context → ObjectDisposedException, which SafeLoadAsync catches and
    // "degrades to empty", so the host's own events vanished silently rather than crashing (#3200). Each load
    // now runs in its own child scope.
    private readonly IServiceScopeFactory _scopeFactory;

    public HostCommitmentFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014): the handler, the two
        // repositories and the attendance projection client all resolve fresh from it and never escape it
        // (the DTOs returned are plain records holding no tracked entity).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var feed = scope.ServiceProvider.GetRequiredService<GetHostCommitmentsHandler>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var halls = scope.ServiceProvider.GetRequiredService<IHallRepository>();
        // #5565 — resolves its own child scope per operation, so this does not put a
        // circuit-lifetime DbContext back in the load (ADR-0014).
        var personAvatar = scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>();
        var attendance = scope.ServiceProvider.GetRequiredService<ISlotAttendanceProjectionClient>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();

        var slots = await feed
            .HandleAsync(new GetHostCommitmentsQuery(tenantId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        // #3110 — a host's past OWN class carries the attendance count (the one case the roster is the
        // viewer's business, §6c). The host feed is already their own tenant, so standing holds by source.
        var attended = await FeedSlotMapper
            .ResolveAttendedCountsAsync(slots, attendance, DateTimeOffset.UtcNow, CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, tenants, halls, personAvatar, CancellationToken.None, attended, taxonomy).ConfigureAwait(false);
    }
}
