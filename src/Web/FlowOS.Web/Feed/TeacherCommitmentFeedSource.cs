using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Teacher «Актуальне» commitments (#2100): the teacher's OWN led classes — past attended + future
// scheduled, non-cancelled — the practitioner-facet analogue of StudentCommitmentFeedSource. The
// «Розклад» lens keeps showing forward booking-open slots; this is the commitment timeline.
internal sealed class TeacherCommitmentFeedSource
{
    private readonly GetTeacherCommitmentsHandler _feed;
    private readonly ITenantRepository _tenants;
    private readonly IHallRepository _halls;

    public TeacherCommitmentFeedSource(GetTeacherCommitmentsHandler feed, ITenantRepository tenants, IHallRepository halls)
    {
        _feed = feed;
        _tenants = tenants;
        _halls = halls;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var slots = await _feed
            .HandleAsync(new GetTeacherCommitmentsQuery(actorId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, _tenants, _halls, CancellationToken.None).ConfigureAwait(false);
    }
}
