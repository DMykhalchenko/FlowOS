// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// DEC-377 / #8294 — a QUEUED entry left the queue without being offered the seat (the client left, or the class went away): until now
// that raised nothing, so a consumer keeping "who is queued for what" could never clear it. An offered seat that is declined or expires
// already has its own events; this is the one way out of the queue that was silent.
public sealed record WaitlistEntryRemoved(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    string ReasonCode,
    DateTimeOffset OccurredAtUtc,
    BookingSubjectKind SubjectKind = BookingSubjectKind.Client) : ICarriesPersonalData
{
    // DEC-282 (#8781) — `ClientId` is the wire shape of the subject's id and is kept so a payload already in the outbox still reads;
    // for a PlatformActor subject it carries the ACTOR's id and `SubjectKind` says so. Trails and defaults to Client: every
    // payload written before the column existed was a client's.

    // #4618 — the event names the personal data it carries and the CLIENT it is about. This module knows nothing of accounts.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(new BookingSubject(SubjectKind, ClientId.Value).ToPersonalDataSubject(TenantId), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Removed")
              .Field("reason_code", ReasonCode)
              .Field("occurred_at", OccurredAtUtc);
}
