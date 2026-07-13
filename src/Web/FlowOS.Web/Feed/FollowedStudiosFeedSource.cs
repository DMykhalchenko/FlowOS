using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;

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
    private readonly IEdgeRepository _edges;
    private readonly DiscoveryFeedSource _discovery;

    public FollowedStudiosFeedSource(IEdgeRepository edges, DiscoveryFeedSource discovery)
    {
        _edges = edges;
        _discovery = discovery;
    }

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var studios = await _edges.GetFollowedStudiosAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (studios.Count == 0) return [];

        var followed = studios.Select(s => s.Value).ToHashSet();
        return await _discovery.GetAsync(from, to, cancellationToken, studioFilter: followed).ConfigureAwait(false);
    }
}
