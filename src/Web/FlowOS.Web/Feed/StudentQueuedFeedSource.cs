// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// #8147 — the student's own «у черзі · N» rows: a class a person WAITS for has no booking, so StudentCommitmentFeedSource (confirmed bookings only) never lists it. This is the other half of
// «свої»: one cross-studio read of the person's queued entries (IStudentWaitlistClient), each projected as a class row carrying the person's real place. Read only while
// `Release.Feed.ClassRow` is on — the store asks, the source does not.
internal sealed class StudentQueuedFeedSource
{
    private readonly IStudentWaitlistClient _waitlist;

    public StudentQueuedFeedSource(IStudentWaitlistClient waitlist) => _waitlist = waitlist;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var entries = await _waitlist.GetQueuedAsync(actorId, CancellationToken.None).ConfigureAwait(false);

        return [.. entries
            .Where(e => e.StartUtc >= from && e.StartUtc < to)
            .OrderBy(e => e.StartUtc)
            .Select(e => new FeedEventItemDto(
                SlotId: e.SlotId,
                Title: e.SlotTitle,
                StartUtc: e.StartUtc,
                EndUtc: e.EndUtc,
                StudioName: e.TenantName,
                InstructorDisplayName: e.InstructorDisplayName,
                QueuePlace: e.Place,
                QueueEntryId: e.EntryId))];
    }
}
