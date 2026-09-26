// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// «Відстежувані» — the followed actors' upcoming public Intents (#2188, TRC-FOLLOW-001 §7). Uses the
// generalized, type-agnostic FollowEdge (#2187), distinct from the student→teacher edge that drives
// FollowedPeopleFeedSource (the #2820 person-first Обране leg) — a follower may follow any actor. Web-layer join: Relationships yields the
// followed actor ids, DiscoveryFeedSource yields their public open slots (the interim Намір surface until
// a first-class Intent read model lands — #452) scoped to that set. Non-practitioner followees simply
// contribute no slots.
internal sealed class FollowedActorsIntentFeedSource
{
    // #3200 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here (see FollowedStudiosFeedSource for
    // the full reasoning): another tracked leg of the student's «Актуальне» that lost the circuit-DbContext
    // race and degraded to empty silently (#3200). The edge repository AND DiscoveryFeedSource resolve from
    // one fresh child scope per load.
    private readonly IServiceScopeFactory _scopeFactory;

    public FollowedActorsIntentFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken,
        // #5839 / DEC-131 — a viewer tracking an actor who teaches at the viewer's own operated studio
        // otherwise sees that class tagged «· гість»; pass the viewer's currently-operated tenant
        // through so DiscoveryFeedSource can suppress the marker for that row, same as
        // WorkspaceUpcomingSource (#5769, removed in #6368).
        TenantId? viewerTenantId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();
        var discovery = scope.ServiceProvider.GetRequiredService<DiscoveryFeedSource>();

        // Safety valve (#2190 §4, #2643): `GetFollowedActorsAsync` now subtracts the blockers itself — this
        // source used to do it by hand, and the two projections that did NOT copy the hand-written subtraction
        // showed a blocked follower the blocker's classes. One place, one answer.
        var followed = await edges.GetFollowedActorsAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        var followedSet = followed.Select(a => a.Value).ToHashSet();

        return await discovery
            .GetAsync(from, to, cancellationToken, followedSet, viewerTenantId: viewerTenantId)
            .ConfigureAwait(false);
    }
}
