// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #3249 — raised when a booking is created as a trial (Feature A #3238 free, Feature B #3643 discounted).
// A trust "first touch" still seals through the existing attendance pipeline; this event records the claim
// itself. IsDiscountedTrial (#3643) is audit-only here — the field that actually drives billing is on
// BookingConfirmed, since this event fires at REQUEST, before the booking is even confirmed.
//
// DEC-119 — TenantIdOrNull/Subject are the CANONICAL, possibly-venue-less state, matching the sibling
// booking events; a trial has no venue-less counterpart in this feature's scope (CreateForVenuelessEvent
// never raises this event), so TenantIdOrNull is always set today — the nullable shape is kept only for
// consistency with its siblings, not because a venue-less trial exists yet.
public sealed record TrialClassClaimed(
    TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    bool IsDiscountedTrial = false) : ICarriesPersonalData
{
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("booking.tenant_id_not_applicable_for_platform_subject");

    [JsonIgnore]
    public ClientId ClientId => Subject.AsClientId();

    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, Subject.Id), "booking.trial")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("is_discounted", IsDiscountedTrial ? "true" : "false")
              .Field("occurred_at", OccurredAtUtc);
}
