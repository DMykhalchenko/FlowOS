using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Feed;

// «Мої студії» (#2061b2) — the followed studios' upcoming public slots. Follow is the student→studio
// edge (studio = TenantId). Web-layer join: Relationships yields the followed studio tenant ids,
// DiscoveryFeedSource yields their public slots scoped to that set.
internal sealed class FollowedStudiosFeedSource
{
    private readonly DiscoveryFeedSource _discovery;
    private readonly IEdgeRepository _edges;

    public FollowedStudiosFeedSource(DiscoveryFeedSource discovery, IEdgeRepository edges)
    {
        _discovery = discovery;
        _edges = edges;
    }

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId studentId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var studios = await _edges.GetStudiosForStudentAsync(studentId, cancellationToken).ConfigureAwait(false);
        if (studios.Count == 0) return [];

        var followed = studios.Select(s => s.Value).ToHashSet();
        return await _discovery.GetAsync(from, to, cancellationToken, studioFilter: followed).ConfigureAwait(false);
    }
}
