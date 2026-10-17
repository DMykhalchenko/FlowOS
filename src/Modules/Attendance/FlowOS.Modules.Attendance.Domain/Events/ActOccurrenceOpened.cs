// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record ActOccurrenceOpened(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    // #3087 — when the class was meant to END, carried so a subscriber never has to ask Scheduling.
    DateTimeOffset ExpectedEndAt,
    DateTimeOffset OccurredAtUtc,
    // D24-A0-4 — who leads the class, so a subscriber addresses «mark attendance» to a person without asking Scheduling.
    // Null when no single person is named and the host conducts (see ActOccurrence.Conductor). New, optional, with a
    // default: an outbox row written before the field existed has none.
    TrustSubjectRef? Conductor = null);
