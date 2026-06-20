using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Resolves the feed-load delegate for the active actor.
// Phase 5: student source only. Additional role sources registered in later phases.
public interface IActiveFeedStore
{
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId);
}
