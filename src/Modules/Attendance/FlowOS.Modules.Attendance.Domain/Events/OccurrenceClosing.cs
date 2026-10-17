// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// #3087 — the class is over and the act is not settled. This is what a closing form is offered from.
///
/// Raised when the occurrence crosses its own <c>ExpectedEndAt</c>, by the composition that owns the clock
/// — never by the aggregate itself, which may not read Scheduling's time (DEC-059).
public sealed record OccurrenceClosing(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    DateTimeOffset OccurredAtUtc);
