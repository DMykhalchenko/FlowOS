// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

public readonly record struct BookingId(Guid Value) { public static BookingId New() => new(Guid.NewGuid()); }
