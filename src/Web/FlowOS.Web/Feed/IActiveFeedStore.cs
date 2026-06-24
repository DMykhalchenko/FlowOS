using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Resolves the feed groups (and their load delegates) available to an actor.
public interface IActiveFeedStore
{
    // Legacy single-loader accessor (student source). Retained until FeedPage adopts groups (F1d).
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId);

    // The feed-group ring for this actor, derived from their facet roles. Host groups require a
    // tenant context; when absent they are omitted.
    IReadOnlyList<FeedGroup> GetGroups(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles);
}
