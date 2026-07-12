using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Host «Актуальне» commitments (#2100): the studio's OWN scheduled events — past held + future
// scheduled, non-cancelled — the host-facet analogue of StudentCommitmentFeedSource. The «Студія»
// lens keeps showing forward booking-open slots; this is the commitment timeline.
internal sealed class HostCommitmentFeedSource
{
    private readonly GetHostCommitmentsHandler _feed;
    private readonly ITenantRepository _tenants;
    private readonly IHallRepository _halls;

    public HostCommitmentFeedSource(GetHostCommitmentsHandler feed, ITenantRepository tenants, IHallRepository halls)
    {
        _feed = feed;
        _tenants = tenants;
        _halls = halls;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var slots = await _feed
            .HandleAsync(new GetHostCommitmentsQuery(tenantId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, _tenants, _halls, CancellationToken.None).ConfigureAwait(false);
    }
}
