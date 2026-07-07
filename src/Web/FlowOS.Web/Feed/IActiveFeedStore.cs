using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Resolves the feed groups (and their load delegates) available to an actor.
public interface IActiveFeedStore
{
    // Legacy single-loader accessor (student source). Retained until FeedPage adopts groups (F1d).
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId);

    // Union of every time-axis event feed the actor owns (student bookings + teacher classes + host
    // studio events), deduped — the calendar's source, so a teacher/host's own created events show
    // up on it (#1985), not only the consumer feed.
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles);

    // The studio's OWN scheduled events over a window — the practitioner calendar's source. Tenant-wide
    // (not actor-scoped): every non-cancelled slot the studio runs, past + future. Reuses the
    // host-commitments projection so the host calendar and the host «Актуальне» share one read model.
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetTenantLoader(TenantId tenantId);

    // The feed-group ring for this actor, derived from their facet roles. Host groups require a
    // tenant context; when absent they are omitted.
    IReadOnlyList<FeedGroup> GetGroups(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles);
}
