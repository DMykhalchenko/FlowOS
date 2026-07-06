using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Feed;

// «Мої вчителі» (#2061b) — the followed teachers' upcoming public slots. Follow is the student→teacher
// edge (Smith's call, not booking history). Web-layer join: Relationships yields the followed teacher
// ids, DiscoveryFeedSource yields their public slots scoped to that set.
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
        var teachers = await _edges.GetTeachersForStudentAsync(studentId, cancellationToken).ConfigureAwait(false);
        if (teachers.Count == 0) return [];

        var followed = teachers.Select(t => t.Value).ToHashSet();
        return await _discovery.GetAsync(from, to, cancellationToken, followed).ConfigureAwait(false);
    }
}
