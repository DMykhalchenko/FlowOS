// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Entities;

namespace FlowOS.Modules.Attendance.Application.Queries;

public sealed record AttendanceDto(Guid Id, Guid BookingId, string Status)
{
    public static AttendanceDto From(AttendanceRecord r) =>
        new(r.Id.Value, r.BookingId.Value, r.Status.ToString());
}
