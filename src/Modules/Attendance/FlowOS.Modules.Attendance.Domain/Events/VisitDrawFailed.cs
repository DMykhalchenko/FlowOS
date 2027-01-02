// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// #8656 — a visit that should have been drawn from a membership when the class sealed was not. The seal is already
/// durable and nothing retries the draw, so this event is the studio's only durable trace that a present student
/// was never charged. ReasonCode is the dot-namespaced domain error the draw threw (membership.expired, ...), or
/// attendance.visit_draw_failed when it threw something that is not a domain error. A teacher's own abonement (#14057) is
/// marked as such: its seller is the teacher, and the class may have no studio (DEC-364).
public sealed record VisitDrawFailed(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    Guid AttendanceId,
    Guid MembershipId,
    string ReasonCode,
    DateTimeOffset OccurredAtUtc,
    bool TeachersAbonement = false);
