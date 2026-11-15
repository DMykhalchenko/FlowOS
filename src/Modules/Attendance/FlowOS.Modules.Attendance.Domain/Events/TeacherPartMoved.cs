// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// DEC-255 D21-K9 (#7428) — the host moved the Teacher part of an open class to the person who actually leads. `From` is null when the class had no
/// teacher part and no conductor (the host conducted).
public sealed record TeacherPartMoved(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    TrustSubjectRef? From,
    TrustSubjectRef To,
    TrustSubjectRef MovedBy,
    DateTimeOffset OccurredAtUtc);
