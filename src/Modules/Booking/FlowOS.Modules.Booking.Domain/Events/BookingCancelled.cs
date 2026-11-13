// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// ClientId and SlotId are here because of #2559, and their ABSENCE is why nothing could react to a
// cancellation: its sibling BookingCreated has carried both from the start, and this one said only
// "some booking was cancelled, for this reason". AN EVENT THAT DOES NOT SAY WHICH SEAT FREED UP IS AN
// EVENT NOBODY CAN ANSWER — and for as long as it said nothing, the waitlist behind that seat was
// never offered it.
//
// The two events belong to one aggregate and diverged anyway, which is the one thing a class diagram
// shows and reading a file at a time does not.
//
// DEC-119 — TenantIdOrNull/Subject are the CANONICAL, possibly-venue-less state. TenantId/ClientId
// below are a backward-compatible IN-MEMORY view kept at their original names AND types for the many
// existing consumers that only ever see a tenant-scoped booking today; see the DEC-119 addendum and
// Booking.cs's own facade. Both throw only for a venue-less booking's event, a state no consumer
// before #5158 could receive.
//
// #8669 — `ReasonCode` is a system code only. What a person typed as the reason is `ReasonText`: [JsonIgnore], so
// the outbox payload (never edited, never purged) does not hold it, while the personal-data projection is written
// from the live event and so still exports it and loses it with the erased client — the BookingStudentNoteSet design.
//
// This event is never dispatched in-memory (AGENTS.md: outbox consumption only) — every real consumer
// deserializes it back from JSON into its OWN local payload record rather than this type.
// [JsonPropertyName] below keeps "TenantId"/"ClientId" as the serialized keys with their original
// {Value: guid} shape, so every existing local payload record keeps deserializing correctly with zero
// edits. ClientIdOrNull exists ONLY to carry that key; nothing in this codebase reads it as a C# member.
public sealed record BookingCancelled(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    string ReasonCode,
    // DEC-274 item 2 (#7474) — true when the participant cancelled AFTER the window: the payment is kept, so
    // the refund consumer records no obligation. Additive: an event written before it deserializes as false.
    bool WithoutRefund = false,
    [property: JsonIgnore] string? ReasonText = null,
    // DEC-405 (#10302) — what the person who cancelled the class chose for this booking's payment; null for every
    // other cancellation and for an event written before it, which reads as «no choice» = refund.
    ClassCancelOutcome? ClassCancelOutcome = null) : ICarriesPersonalData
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
              .Field("status", "Cancelled")
              .Field("reason_code", ReasonCode)
              .Field("reason", ReasonText ?? ReasonCode)
              .Field("occurred_at", OccurredAtUtc);
}
