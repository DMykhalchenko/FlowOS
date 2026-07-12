using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// «Студія» — the studio's (tenant's) own upcoming booking-open slots.
internal sealed class HostFeedSource
{
    private readonly GetHostFeedHandler _feed;
    private readonly ITenantRepository _tenants;
    private readonly IHallRepository _halls;

    public HostFeedSource(GetHostFeedHandler feed, ITenantRepository tenants, IHallRepository halls)
    {
        _feed = feed;
        _tenants = tenants;
        _halls = halls;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var slots = await _feed
            .HandleAsync(new GetHostFeedQuery(tenantId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, _tenants, _halls, CancellationToken.None).ConfigureAwait(false);
    }
}
