// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7368 (DEC-232 item 3, DEC-233) — a confirmed participant joined an online class THROUGH FlowOS: the
// dock key ran this before the browser opened the link, so the platform learns a person actually went in.
// Attendance (#7369) consumes it to write a self-attested presence; the host room counter (#7376) counts
// these joins. Raised at most once per (participant, slot) — Booking.MarkOnlineJoined guards the dedupe,
// so outbox at-least-once redelivery and a double-tap are both no-ops.
//
// NO MEETING LINK (DEC-163 item 4): the link is never printed, sent, or carried in an event — it stays the
// hidden href in the browser. A dedicated leak-guard test asserts this record carries no MeetingLink.
//
// Scope mirrors BookingConfirmed: TenantIdOrNull is null for a venue-less (studio-less) online class whose
// Subject is a PlatformActor, non-null for a studio booking whose Subject is a Client. Serialized under the
// key "TenantId" for parity with the other Booking events a consumer deserializes into its own payload.
public sealed record OnlineJoined(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    DateTimeOffset JoinedAtUtc) : ICarriesPersonalData
{
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("booking.tenant_id_not_applicable_for_platform_subject");

    public void Describe(IPersonalDataWriter writer) =>
        writer.About(
                  TenantIdOrNull.HasValue
                      ? PersonalDataSubject.Client(TenantIdOrNull.Value, Subject.Id)
                      : PersonalDataSubject.Actor(Subject.AsPlatformActorId()),
                  "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "OnlineJoined")
              .Field("joined_at", JoinedAtUtc);
}
