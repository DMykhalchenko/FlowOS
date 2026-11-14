// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7370 / DEC-233 item 4 — the person moved between the hall and the online room of a hybrid class before it started.
// The modes travel by ordinal (the outbox default), the same numbers as the stored column.
public sealed record BookingAttendanceModeChanged(
    [property: JsonPropertyName("TenantId")] TenantId? TenantIdOrNull,
    BookingId BookingId,
    BookingSubject Subject,
    SlotId SlotId,
    AttendanceMode From,
    AttendanceMode To,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(
                  Subject.ToPersonalDataSubject(TenantIdOrNull),
                  "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("attendance_mode", To.ToString())
              .Field("occurred_at", OccurredAtUtc);
}
