// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record AttendanceMarked(
    TenantId TenantId,
    AttendanceId AttendanceId,
    BookingId BookingId,
    ClientId ClientId,
    DateTimeOffset OccurredAtUtc,
    AttendanceStatus Status,
    // D24-A0-4 — the class this mark belongs to, so a mark made from the slot sheet can close the matching ActionItem.
    // Set where the mark comes from an occurrence; null for a per-booking AttendanceRecord, which does not know one.
    // New, optional, with a default: an outbox row written before the field existed has none.
    ActOccurrenceId? OccurrenceId = null) : ICarriesPersonalData
{
    // #4639 — named on the precedent of BookingCreated (#4618): the record is about the client, not
    // the booking. A ClientId of default(Guid) means a row backfilled from before this column existed
    // (see the migration) — PersonalDataSubject.IsUnknown is true for it, so the projector drops it
    // rather than filing an empty-history entry for nobody. Attendance history before that migration's
    // date is absent from exports; there was nowhere truthful to file it.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "attendance.attendance_record")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("status", Status.ToString())
              .Field("occurred_at", OccurredAtUtc);
}
