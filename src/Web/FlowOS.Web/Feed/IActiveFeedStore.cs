// SPDX-License-Identifier: Apache-2.0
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

    // The feed-group ring for this actor, derived from their facet roles. Host groups require a
    // tenant context; when absent they are omitted. Async because a Pro-capability cell (Shop's
    // «Товари»/«Замовлення», #3181; Gamification's «Досягнення», #3182) is omitted for a non-Pro tenant,
    // which needs an IProEntitlementQuery read — so the cell (and thus its nav tab) is absent, not empty.
    Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles);
}
