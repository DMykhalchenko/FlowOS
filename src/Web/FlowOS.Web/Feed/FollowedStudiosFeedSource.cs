// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// #2650 (ADR-0016) — the studio leg, read from the ONE follow edge.
//
// It used to read `student_studio_edges`, a second aggregate that differed from FollowEdge in exactly one
// thing: what it pointed at. That divergence is what let #2643 happen — the block filter was added to one
// projection and its near-copy never got it. There is one table now.
//
// It stays its OWN source, and that is deliberate. `DiscoveryFeedSource` ANDs its filters, it does not OR
// them: one call carrying both an instructor filter and a studio filter would return the INTERSECTION —
// classes taught by someone you follow AT a studio you follow, i.e. almost nothing. So the two legs are two
// calls, merged by the caller. Naming that here rather than meeting it at runtime.
internal sealed class FollowedStudiosFeedSource
{
    // #3200 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. This is a tracked leg of the
    // student's «Актуальне»; it lost the race against the ring build on the circuit's shared DbContext(s)
    // and SafeLoadAsync degraded it to empty, so the followed studios' classes vanished silently (#3200).
    // Both the edge repository AND the sub-source (DiscoveryFeedSource, itself circuit-injected) resolve
    // from one fresh child scope per load — resolving DiscoveryFeedSource from this scope gives IT fresh
    // repositories too, so the whole leg is isolated.
    private readonly IServiceScopeFactory _scopeFactory;

    public FollowedStudiosFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken,
        // #5839 / DEC-131 — a host who follows their own studio otherwise sees their own class tagged
        // «· гість» in «Обране»; pass the viewer's currently-operated tenant through so
        // DiscoveryFeedSource can suppress the guest-instructor marker for that row, same as
        // WorkspaceUpcomingSource (#5769, removed in #6368).
        TenantId? viewerTenantId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();
        var discovery = scope.ServiceProvider.GetRequiredService<DiscoveryFeedSource>();

        var studios = await edges.GetFollowedStudiosAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (studios.Count == 0) return [];

        var followed = studios.Select(s => s.Value).ToHashSet();
        return await discovery
            .GetAsync(from, to, cancellationToken, studioFilter: followed, viewerTenantId: viewerTenantId)
            .ConfigureAwait(false);
    }
}
