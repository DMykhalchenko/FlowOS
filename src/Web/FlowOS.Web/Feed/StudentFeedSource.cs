using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;

namespace FlowOS.Web.Feed;

internal sealed class StudentFeedSource
{
    private readonly IStudentClient _client;

    public StudentFeedSource(IStudentClient client) => _client = client;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // IReadOnlyList<out T> is covariant — StudentFeedItemDto : IEventFeedItem is a valid upcast.
        IReadOnlyList<IEventFeedItem> items = await _client.GetFeedAsync(actorId, from, to, CancellationToken.None);
        return items;
    }
}
