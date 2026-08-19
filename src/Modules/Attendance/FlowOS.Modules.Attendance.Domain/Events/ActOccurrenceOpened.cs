// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record ActOccurrenceOpened(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId TenantId,
    // #3087 — when the class was meant to END, carried so a subscriber never has to ask Scheduling.
    DateTimeOffset ExpectedEndAt,
    DateTimeOffset OccurredAtUtc);
