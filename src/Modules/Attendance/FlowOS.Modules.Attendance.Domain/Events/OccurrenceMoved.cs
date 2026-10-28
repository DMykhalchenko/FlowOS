// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// #7347 / DEC-385 — the class was moved after an alarm and its act, held at the old time, is closed. Like <see cref="OccurrenceAbandoned"/> it carries no
/// presence proof and republishes nothing: there is nothing here to be true about, and nothing is credited or debited.
public sealed record OccurrenceMoved(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    DateTimeOffset OccurredAtUtc);
