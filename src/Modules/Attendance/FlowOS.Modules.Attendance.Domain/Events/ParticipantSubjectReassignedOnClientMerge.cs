// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: a part the retired client holds on a still-open
// (Open or Closing) occurrence moves onto the survivor. Scoped to unsealed occurrences for the reason
// ParticipantSubjectReassignedOnMerge gives: a Sealed one is a published record, and its signals were issued about the retired subject.
public sealed record ParticipantSubjectReassignedOnClientMerge(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    ClientId SurvivorClientId,
    ClientId RetiredClientId,
    DateTimeOffset OccurredAtUtc);
