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
    AttendanceStatus Status) : ICarriesPersonalData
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
