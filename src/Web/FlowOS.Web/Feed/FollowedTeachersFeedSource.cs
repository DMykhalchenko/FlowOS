using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Feed;

// «Мої вчителі» (#2061b) — the followed actors' upcoming public class slots. Follow converged onto the
// generalized FollowEdge (#2191, TRC-FOLLOW-001): there is now a single follow relationship, so this
// lens surfaces the public classes of ANY actor the student follows — from any surface, including the
// generic profile-page toggle — who holds open instructor slots, not only actors followed via a
// teacher-specific gesture (that broadening is the intended effect of retiring StudentTeacherEdge).
// Followees who don't teach contribute no slots. Web-layer join: Relationships yields the followed
// actor ids, DiscoveryFeedSource yields their public slots scoped to that set.
internal sealed class FollowedTeachersFeedSource
{
    private readonly DiscoveryFeedSource _discovery;
    private readonly IEdgeRepository _edges;

    public FollowedTeachersFeedSource(DiscoveryFeedSource discovery, IEdgeRepository edges)
    {
        _discovery = discovery;
        _edges = edges;
    }

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId studentId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var followed = await _edges.GetFollowedActorsAsync(studentId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        var followedSet = followed.Select(t => t.Value).ToHashSet();
        return await _discovery.GetAsync(from, to, cancellationToken, followedSet).ConfigureAwait(false);
    }
}
