// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7322 — the promoted client refused the held seat. `FreedBookingId` is the seat that is unanswered again,
// carried for the same reason as on WaitlistPromotionExpired: it must now be offered to the next person.
public sealed record WaitlistPromotionDeclined(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    BookingId FreedBookingId,
    DateTimeOffset OccurredAtUtc,
    BookingSubjectKind SubjectKind = BookingSubjectKind.Client) : ICarriesPersonalData
{
    // DEC-282 (#8781) — `ClientId` is the wire shape of the subject's id and is kept so a payload already in the outbox still reads;
    // for a PlatformActor subject it carries the ACTOR's id and `SubjectKind` says so. Trails and defaults to Client: every
    // payload written before the column existed was a client's.

    public void Describe(IPersonalDataWriter writer) =>
        writer.About(new BookingSubject(SubjectKind, ClientId.Value).ToPersonalDataSubject(TenantId), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "PromotionDeclined")
              .Field("occurred_at", OccurredAtUtc);
}
