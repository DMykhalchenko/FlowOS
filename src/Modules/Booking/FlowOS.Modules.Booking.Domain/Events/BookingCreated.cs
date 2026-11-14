// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// DEC-119 — TenantIdOrNull/Subject are the CANONICAL, possibly-venue-less state. TenantId/ClientId
// below are a backward-compatible IN-MEMORY view for the many existing consumers (Payments/Web
// notification handlers) that only ever see a tenant-scoped booking today, kept at their original
// names AND types so none of them need to change — see the DEC-119 addendum and Booking.cs's own
// facade for the full reasoning. Both throw only for a venue-less booking's event, a state no
// consumer before #5158 could receive.
//
// This event is never dispatched in-memory (AGENTS.md: outbox consumption only) — every real
// consumer deserializes it back from JSON, each into its OWN local payload record rather than this
// type (measured: seven Web-layer handlers, none of which reference BookingCreated directly). So the
// backward-compatible contract that actually matters is the WIRE shape, not the C# one:
// [JsonPropertyName] below keeps "TenantId"/"ClientId" as the serialized keys, with TenantId/ClientId's
// own {Value: guid} shape preserved, so every existing local payload record — which expects exactly
// that — keeps deserializing correctly with zero edits. ClientIdOrNull exists ONLY to carry that key;
// nothing in this codebase reads it as a C# member.
public sealed record BookingCreated(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    // #7328 — trailing and defaulted: a payload written before this field read back as SelfService. Serialised as its NAME, so a
    // consumer's own payload record can say "WalkIn" without sharing this enum's numbers.
    [property: JsonConverter(typeof(JsonStringEnumConverter))] BookingSource Source = BookingSource.SelfService,
    // #7370 — trailing and defaulted: a payload written before this field read back as InPerson. By ordinal, like the stored column.
    AttendanceMode AttendanceMode = AttendanceMode.InPerson) : ICarriesPersonalData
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
              .Field("status", "Created")
              .Field("occurred_at", OccurredAtUtc);
}
