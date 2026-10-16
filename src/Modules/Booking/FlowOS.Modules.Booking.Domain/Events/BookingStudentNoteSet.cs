// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7675 — the student wrote, changed or cleared the note the leader of the class reads.
//
// The TEXT is carried in memory only, and that is the design: `Note` is [JsonIgnore], so the outbox payload
// (a log that outlives the booking and is never edited) names THAT a note exists (`HasNote`) and not what it
// says. The personal-data projection is written from the LIVE event at SaveChanges (see
// DomainEventOutboxInterceptor.Project), so the person's export still reads the text; and erasing the client
// removes those projection records. A note in the log would have been a second, unerasable copy.
//
// Same wire shape as BookingCancelled/BookingCreated (DEC-119): TenantId/ClientId serialise under their
// original keys so a consumer's local payload record needs nothing special.
public sealed record BookingStudentNoteSet(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    bool HasNote,
    [property: JsonIgnore] string? Note = null) : ICarriesPersonalData
{
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("booking.tenant_id_not_applicable_for_platform_subject");

    [JsonPropertyName("ClientId")]
    public ClientId? ClientIdOrNull => Subject.Kind == BookingSubjectKind.Client ? Subject.AsClientId() : null;

    // The export reads the text (right of access); a clearing says «cleared».
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(
                  TenantIdOrNull.HasValue
                      ? PersonalDataSubject.Client(TenantIdOrNull.Value, Subject.Id)
                      : PersonalDataSubject.Actor(Subject.AsPlatformActorId()),
                  "booking.student_note")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("note", Note ?? (HasNote ? "set" : "cleared"))
              .Field("occurred_at", OccurredAtUtc);
}
