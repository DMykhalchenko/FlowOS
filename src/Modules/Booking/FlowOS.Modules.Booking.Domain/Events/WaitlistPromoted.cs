// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #4143 — PromotionExpiresAtUtc rides on the event rather than being re-read from the entry at handler
// time: WaitlistEntry.TryPromote already computes it (now + PromotionWindow), and the Web layer's
// notification handler has no other reason to hold a WaitlistEntry repository. The event is the last
// place the value is known before the notification's copy is written, so it is carried here.
public sealed record WaitlistPromoted(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset PromotionExpiresAtUtc,
    BookingSubjectKind SubjectKind = BookingSubjectKind.Client) : ICarriesPersonalData
{
    // DEC-282 (#8781) — `ClientId` is the wire shape of the subject's id and is kept so a payload already in the outbox still reads;
    // for a PlatformActor subject it carries the ACTOR's id and `SubjectKind` says so. Trails and defaults to Client: every
    // payload written before the column existed was a client's.

    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(new BookingSubject(SubjectKind, ClientId.Value).ToPersonalDataSubject(TenantId), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Promoted")
              .Field("occurred_at", OccurredAtUtc);
}
