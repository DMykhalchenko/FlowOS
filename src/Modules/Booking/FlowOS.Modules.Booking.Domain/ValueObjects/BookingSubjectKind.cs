// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// DEC-119 — WHO a booking is for. Two kinds today: a tenant-scoped CRM client (every booking that
// existed before #5158) and a platform actor booking a venue-less (DEC-107/hoteling) event directly,
// with no tenant CRM to hold a Client at all.
//
// Persisted to the DATABASE as a string (see BookingDbContext), the same choice ScheduleSlot's
// SlotOwnerKind made and for the same reason: two values with no lifecycle ordering, so a string
// sidesteps the append-only-enum renumbering trap (AGENTS.md, #3087) entirely for the column.
//
// That is NOT a general exemption from the append-only rule. The OUTBOX serialises this enum by
// ORDINAL: DomainEventOutboxInterceptor calls JsonSerializer.Serialize(domainEvent, type) with no
// options, so a BookingCreated/BookingConfirmed/BookingCancelled/TrialClassClaimed payload's
// Subject.Kind goes on the wire as a number. Inserting a value ahead of PlatformActor would silently
// relabel every outbox row not yet drained. So: a new kind goes at the END, and this stays true until
// the outbox serialises enums as strings.
public enum BookingSubjectKind
{
    Client,
    PlatformActor,
}
