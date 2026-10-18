// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// «Інтерес» on the STUDENT's «Обране» (#6237, owner ruling 2026-09-30) — this student's own session-interest
// requests, every status, newest-sent first. The same aggregate as SessionInterestFeedSource reads from the other
// side; a resolved request stays here because the practitioner's answer is the very thing the student is
// waiting to read.
//
// ACTOR-scoped and unwindowed, for the same reasons as the practitioner's sub-view: the request is
// platform-owned (DEC-011 (only its InstructorAssignment part is DEC-031's)), and a student has a handful of requests, not an unbounded span.
internal sealed class StudentSessionInterestFeedSource
{
    private readonly ISessionInterestClient _interest;
    private readonly StudioTime _studioTime;

    public StudentSessionInterestFeedSource(ISessionInterestClient interest, StudioTime studioTime)
    {
        _interest = interest;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var own = await _interest.GetOwnAsync(actorId, cancellationToken).ConfigureAwait(false);

        return own
            .OrderByDescending(r => r.Request.RequestedAtUtc)
            .Select(r => (IEventFeedItem)new SessionInterestFeedItem(r, _studioTime, SessionInterestSide.Student))
            .ToList();
    }
}
