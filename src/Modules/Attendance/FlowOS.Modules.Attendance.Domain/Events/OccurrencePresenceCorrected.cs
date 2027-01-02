// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// DEC-390 (#9161) — the conductor or the studio owner flipped a person's presence on a SEALED roster inside the correction
// window, while that person has not answered about the class (DEC-459). What the ledger already took stays as history.
// Unlike PresenceDisputed it is not about the person's own word: that case is locked.
public sealed record OccurrencePresenceCorrected(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    ActRole Role,
    TrustSubjectRef Subject,
    TrustSubjectRef CorrectedBy,
    PartFulfilment Was,
    PartFulfilment Now,
    DateTimeOffset OccurredAtUtc,
    // The participant part, which is the attendance a visit is drawn for (DEC-459). Empty on a message written before it was carried.
    Guid AttendanceId = default);
