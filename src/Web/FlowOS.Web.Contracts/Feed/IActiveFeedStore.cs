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

    // The calendar's «Роль · Стежу» (22m, DEC-377): the public classes of the people and spaces the viewer follows, each stamped CalendarEventRole.Following. Read ONLY when
    // the viewer has the value on — it is off by default — so a calendar that never turns it on never pays for it. The default answers nothing, so a store that does
    // not follow anyone (a test double) needs no opinion.
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetFollowedLoader(PlatformActorId actorId, TenantId? tenantId)
        => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

    // The feed-group ring for this actor, derived from their facet roles. Host groups require a
    // tenant context; when absent they are omitted. Async because a Pro-capability cell (Shop's
    // «Товари»/«Замовлення», #3181; Gamification's «Досягнення», #3182) is omitted for a non-Pro tenant,
    // which needs an IProEntitlementQuery read — so the cell (and thus its nav tab) is absent, not empty.
    Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles);

    // §6a's count half (#5942) — the badge on the cells whose number MOVES and names something
    // outstanding. Keyed by group id; a cell absent from the map carries no badge, which is what §6a
    // says a cell with no count does.
    //
    // It is a SEPARATE call from GetGroupsAsync on purpose, twice over. Group resolution is used as a
    // cheap membership probe (`FeedPage.SwitchToFacetOwningAsync` asks it up to three times, about
    // facets the viewer is not wearing, and discards the result) — counts resolved in there would be
    // three discarded round trips per probe, against the wrong tenant. And a count goes STALE the
    // moment the operator acts inside the cell: accept the three pending payments and the badge must
    // stop saying «3», which means it has to be re-read on reload, not once when the ring is built.
    //
    // The default returns nothing, so a store that does not count renders no badges rather than
    // forcing every test double to answer a question it has no opinion about.
    // #5953 — the ACTOR comes first and the tenant is optional, because the counted set is no longer all
    // tenant-scoped: «Оренда приміщень» counts the offers awaiting this practitioner's own answer, across
    // every venue, and a tenantless facet therefore no longer means "nothing to count".
    Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds)
        => Task.FromResult<IReadOnlyDictionary<string, int?>>(new Dictionary<string, int?>());
}
