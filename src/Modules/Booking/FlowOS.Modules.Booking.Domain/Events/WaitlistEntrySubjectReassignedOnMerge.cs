// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #12078 — a merge (the host's of two clients, #7486, or the operator's of two accounts, #6092) moved a queue place of the retired subject onto the
// survivor. The ids are opaque; the event carries no personal data, the same as BookingSubjectReassignedOnClientMerge.
public sealed record WaitlistEntrySubjectReassignedOnMerge(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    BookingSubjectKind SubjectKind,
    Guid SurvivorSubjectId,
    Guid RetiredSubjectId,
    DateTimeOffset OccurredAtUtc);
