using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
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
    private readonly ISlotAttendanceProjectionClient _attendance;

    public HostCommitmentFeedSource(
        GetHostCommitmentsHandler feed, ITenantRepository tenants, IHallRepository halls,
        ISlotAttendanceProjectionClient attendance)
    {
        _feed = feed;
        _tenants = tenants;
        _halls = halls;
        _attendance = attendance;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        var slots = await _feed
            .HandleAsync(new GetHostCommitmentsQuery(tenantId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        // #3110 — a host's past OWN class carries the attendance count (the one case the roster is the
        // viewer's business, §6c). The host feed is already their own tenant, so standing holds by source.
        var attended = await FeedSlotMapper
            .ResolveAttendedCountsAsync(slots, _attendance, DateTimeOffset.UtcNow, CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, _tenants, _halls, CancellationToken.None, attended).ConfigureAwait(false);
    }
}
