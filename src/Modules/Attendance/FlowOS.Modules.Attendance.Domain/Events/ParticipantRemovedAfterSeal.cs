// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// DEC-390 (#9161) — a walk-in the host added by mistake, removed from a SEALED roster inside the correction window.
// WalkInPartRemoved is the pre-seal twin; this one carries the tenant (null for a class with no studio, DEC-364) because
// the consumer that tells the removed person is tenant-scoped, and a seal has already told everyone the class happened.
public sealed record ParticipantRemovedAfterSeal(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    TrustSubjectRef Subject,
    TrustSubjectRef RemovedBy,
    DateTimeOffset OccurredAtUtc,
    // The removed part, which is the attendance a visit was drawn for (DEC-459). Empty on a message written before it was carried.
    Guid AttendanceId = default);
