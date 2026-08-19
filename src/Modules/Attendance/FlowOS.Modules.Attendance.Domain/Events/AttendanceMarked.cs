// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record AttendanceMarked(TenantId TenantId, AttendanceId AttendanceId, BookingId BookingId, DateTimeOffset OccurredAtUtc, AttendanceStatus Status);
