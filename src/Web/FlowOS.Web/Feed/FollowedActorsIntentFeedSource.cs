using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Feed;

// «Відстежувані» — the followed actors' upcoming public Intents (#2188, TRC-FOLLOW-001 §7). Uses the
// generalized, type-agnostic FollowEdge (#2187), distinct from the student→teacher edge that drives
// FollowedTeachersFeedSource — a follower may follow any actor. Web-layer join: Relationships yields the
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
        var followed = await _edges.GetFollowedActorsAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        // Safety valve (#2190, §4): a followed actor who has blocked this follower is suppressed —
        // their Intents no longer surface in the follower's feed. Block is owned by the blocker.
        var blockers = await _edges.GetActorsBlockingAsync(followerId, cancellationToken).ConfigureAwait(false);
        var blockedBy = blockers.Select(a => a.Value).ToHashSet();

        var followedSet = followed.Select(a => a.Value).Where(id => !blockedBy.Contains(id)).ToHashSet();
        if (followedSet.Count == 0) return [];

        return await _discovery.GetAsync(from, to, cancellationToken, followedSet).ConfigureAwait(false);
    }
}
