// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

public readonly record struct AttendanceId(Guid Value) { public static AttendanceId New() => new(Guid.NewGuid()); }
