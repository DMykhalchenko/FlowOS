// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #3478 — carries the facts a consumer of a CONFIRMED booking needs, all of them Booking's own: who
// booked, what they booked, and whether a membership already covers it. Before this the event held only
// the booking id, so any consumer had to load the booking back to learn anything about it — and a
// consumer that must re-read the aggregate to understand its own event is an event that did not say
// what happened. The class PRICE is deliberately not here: it belongs to Scheduling, and an event must
// not carry another module's state.
//
// #3674 — IsTrial added for the same reason MembershipId is here: a consumer deciding whether this
// booking owes money cannot see the aggregate's own trial marker unless the event carries it.
// OrderOnBookingConfirmedHandler had two commented guards (membership, zero price) and no way to
// express a third — the field did not exist in the payload, so a free trial on a priced class passed
// both guards and got billed in full.
//
// #3643 (Feature B) — IsDiscountedTrial is a DISTINCT signal from IsTrial, deliberately. IsTrial means
// "claimed as a trial" (provenance) and must keep meaning only that — the two happened to coincide with
// "owes nothing" only because Free was the sole mode this event could carry until now. A consumer that
// billed on `if (payload.IsTrial) return;` would silently stop charging the discounted price the moment a
// Discounted-mode claim also set IsTrial (needed so the once-per-newcomer/discipline guards keep applying
// in Discounted mode too) — the same failure class #3674 fixed, mirrored onto the mode this feature adds.
// The amount itself is NOT carried here, for the same reason the class price already isn't (see the class
// comment above): it belongs to Payments, and OrderOnBookingConfirmedHandler resolves it fresh from
// TenantTrialPolicy at drain time, exactly as it already resolves a priced class's amount from the slot at
// drain time rather than trusting a value baked in at booking time.
//
// DEC-119 — TenantIdOrNull/Subject are the CANONICAL, possibly-venue-less state. TenantId/ClientId
// below are a backward-compatible IN-MEMORY view kept at their original names AND types for the many
// existing consumers (Payments/Web notification handlers) that only ever see a tenant-scoped booking
// today; see the DEC-119 addendum and Booking.cs's own facade. Both throw only for a venue-less
// booking's event, a state no consumer before #5158 could receive.
//
// This event is never dispatched in-memory (AGENTS.md: outbox consumption only) — every real consumer
// (OrderOnBookingConfirmedHandler among them) deserializes it back from JSON into its OWN local
// payload record rather than this type. [JsonPropertyName] below keeps "TenantId"/"ClientId" as the
// serialized keys with their original {Value: guid} shape, so every existing local payload record
// keeps deserializing correctly with zero edits. ClientIdOrNull exists ONLY to carry that key; nothing
// in this codebase reads it as a C# member.
public sealed record BookingConfirmed(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    Guid? MembershipId,
    bool IsTrial,
    DateTimeOffset OccurredAtUtc,
    bool IsDiscountedTrial = false,
    // #7370 — how the person attends; trailing and defaulted so a payload from before it reads back as InPerson.
    AttendanceMode AttendanceMode = AttendanceMode.InPerson,
    // #12666 — the teacher's own abonement the booking was made against (Booking.TeacherMembershipId); trailing and null-defaulted so an older payload reads back as none.
    Guid? TeacherMembershipId = null) : ICarriesPersonalData
{
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("booking.tenant_id_not_applicable_for_platform_subject");

    [JsonIgnore]
    public ClientId ClientId => Subject.AsClientId();

    [JsonPropertyName("ClientId")]
    public ClientId? ClientIdOrNull => Subject.Kind == BookingSubjectKind.Client ? Subject.AsClientId() : null;

    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(
                  Subject.ToPersonalDataSubject(TenantIdOrNull),
                  "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Confirmed")
              .Field("is_trial", IsTrial ? "true" : "false")
              .Field("occurred_at", OccurredAtUtc);
}
