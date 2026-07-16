using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Feed;

// «Відстежувані» — the followed actors' upcoming public Intents (#2188, TRC-FOLLOW-001 §7). Uses the
// generalized, type-agnostic FollowEdge (#2187), distinct from the student→teacher edge that drives
// FollowedPeopleFeedSource (the #2820 person-first Обране leg) — a follower may follow any actor. Web-layer join: Relationships yields the
// followed actor ids, DiscoveryFeedSource yields their public open slots (the interim Намір surface until
// a first-class Intent read model lands — #452) scoped to that set. Non-practitioner followees simply
// contribute no slots.
internal sealed class FollowedActorsIntentFeedSource
{
    private readonly DiscoveryFeedSource _discovery;
    private readonly IEdgeRepository _edges;

    public FollowedActorsIntentFeedSource(DiscoveryFeedSource discovery, IEdgeRepository edges)
    {
        _discovery = discovery;
        _edges = edges;
    }

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        // Safety valve (#2190 §4, #2643): `GetFollowedActorsAsync` now subtracts the blockers itself — this
        // source used to do it by hand, and the two projections that did NOT copy the hand-written subtraction
        // showed a blocked follower the blocker's classes. One place, one answer.
        var followed = await _edges.GetFollowedActorsAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        var followedSet = followed.Select(a => a.Value).ToHashSet();

        return await _discovery.GetAsync(from, to, cancellationToken, followedSet).ConfigureAwait(false);
    }
}
