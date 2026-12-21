// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #8147 — a class a person WAITS for, with their real place in the line: the data of the student's own «у черзі · N» row. A person waiting has no booking, so
// StudentCommitmentFeedSource (confirmed bookings only) had nothing to show; this is the read it needs, ready before the row (the row is drawn from the approved board).
public sealed record StudentQueuedEntryDto(
    Guid EntryId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Place,
    string InstructorDisplayName = "");

// #7353 (board TakeSeat) — a seat OFFERED to the person: they were next in the queue when one was released, and have until
// ExpiresAtUtc to take it. A promotion holds no seat, so taking it is booking the class in the ordinary way.
public sealed record StudentSeatOfferDto(Guid EntryId, Guid TenantId, Guid SlotId, DateTimeOffset ExpiresAtUtc);

public interface IStudentWaitlistClient
{
    // Every queue the person is in, across the studios they belong to, still ahead of «зараз» (a class that has begun is no longer one to wait for), earliest first.
    Task<IReadOnlyList<StudentQueuedEntryDto>> GetQueuedAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #8762 layer 9 — leaves one of the person's OWN queues. The entry is looked up among the person's own queued entries first, so an id that is not theirs leaves nothing (false).
    Task<bool> LeaveAsync(PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken);

    // #7353 — the seat offered to the person for this class and still open, or null. Read through the person's own CRM clients, so an
    // offer made to somebody else is never returned.
    // A default member (nobody is offered anything) so a test double that knows nothing of offers stays valid.
    Task<StudentSeatOfferDto?> GetOfferAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
        => Task.FromResult<StudentSeatOfferDto?>(null);

    // #7353 — «Відмовитись»: the person refuses the offered seat. The offer is looked up among the person's own first, so an id that is not
    // theirs refuses nothing (false); the freed seat is offered to the next person in the queue.
    Task<bool> DeclineOfferAsync(PlatformActorId actorId, Guid slotId, Guid entryId, CancellationToken cancellationToken)
        => Task.FromResult(false);

    // #7353 layer 2 — «Взяти місце»: the person took the offered seat (they booked the class), so the offer is answered. A promotion holds no seat, so the
    // booking itself is made elsewhere; this closes the entry (AcceptWaitlistPromotionHandler) so the expiry job does not return it to the queue and
    // offer the same seat again. False when the offer is not theirs, has run out, or was already answered.
    Task<bool> AcceptOfferAsync(PlatformActorId actorId, Guid slotId, Guid entryId, CancellationToken cancellationToken)
        => Task.FromResult(false);
}
