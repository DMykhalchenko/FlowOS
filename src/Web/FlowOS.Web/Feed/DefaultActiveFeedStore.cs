using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

internal sealed class DefaultActiveFeedStore : IActiveFeedStore
{
    private readonly StudentFeedSource _student;

    public DefaultActiveFeedStore(StudentFeedSource student) => _student = student;

    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
        => (from, to) => _student.GetAsync(actorId, from, to);
}
