// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// «Інтерес» (#6236) — the session-interest signals students have sent this practitioner and not yet
// answered, the third sub-view of «Бронювання» (owner ruling 2026-09-30).
//
// ACTOR-scoped and unwindowed, like «Оренда приміщень»/«Запити»: the request is platform-owned (DEC-011 (only its InstructorAssignment part is DEC-031's)), the
// query is keyed on the actor alone, and a practitioner holds a handful of open signals rather than an
// unbounded span, so the whole set loads and the feed's own search filters it. Only Open rows come back —
// an answered or expired one leaves the cell, which is why its dock never has to offer an answer twice.
internal sealed class SessionInterestFeedSource
{
    private readonly ISessionInterestClient _interest;
    private readonly StudioTime _studioTime;

    public SessionInterestFeedSource(ISessionInterestClient interest, StudioTime studioTime)
    {
        _interest = interest;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var inbox = await _interest.GetInboxAsync(actorId, cancellationToken).ConfigureAwait(false);

        return inbox
            .OrderByDescending(r => r.Request.RequestedAtUtc)
            .Select(r => (IEventFeedItem)new SessionInterestFeedItem(r, _studioTime))
            .ToList();
    }
}
