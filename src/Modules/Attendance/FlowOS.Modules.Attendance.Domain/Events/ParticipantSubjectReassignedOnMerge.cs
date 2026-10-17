// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// #6092, DEC-137 §4/§6 — this module's step of the orchestrated account merge (#5975): every
// ParticipantPart the retired account holds on a still-open (Open or Closing) occurrence moves onto
// the survivor. Deliberately scoped to unsealed occurrences only — a Sealed ActOccurrence is a
// published record (see ActOccurrence's own EnsureOpen/HostResolvePresence comments), and rewriting
// participant identity under it would change what a trust signal was issued about, after the fact.
public sealed record ParticipantSubjectReassignedOnMerge(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    PlatformActorId SurvivorActorId,
    PlatformActorId RetiredActorId,
    DateTimeOffset OccurredAtUtc);
