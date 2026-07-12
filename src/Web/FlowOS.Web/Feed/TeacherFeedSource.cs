using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// «Розклад» — the teacher's own upcoming booking-open slots.
internal sealed class TeacherFeedSource
{
    private readonly GetTeacherFeedHandler _feed;
    private readonly ITenantRepository _tenants;
    private readonly IHallRepository _halls;

    public TeacherFeedSource(GetTeacherFeedHandler feed, ITenantRepository tenants, IHallRepository halls)
    {
        _feed = feed;
        _tenants = tenants;
        _halls = halls;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var slots = await _feed
            .HandleAsync(new GetTeacherFeedQuery(actorId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, _tenants, _halls, CancellationToken.None).ConfigureAwait(false);
    }
}
